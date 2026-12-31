// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace SoftWx.Match.NameDatabase {
    /// <summary>The kinds of database that <see cref="PersonNameDatabase"/> works with.</summary>
    public enum DatabaseKind {
        /// <summary>SQLite, with the tables of sqlite/schema.sql.</summary>
        Sqlite,
        /// <summary>SQL Server or Azure SQL Database, with the tables of sqlserver/schema.sql.</summary>
        SqlServer
    }

    /// <summary>Which field of a person name a word comes from. The values are those stored in
    /// <c>PersonNameToNameWord.NameType</c>, and must match the CHECK constraint on that column in both schemas.</summary>
    public enum NameType : byte {
        /// <summary>A word of <c>PersonName.GivenNames</c>.</summary>
        Given = 1,
        /// <summary>A word of <c>PersonName.FamilyNames</c>.</summary>
        Family = 2
    }

    /// <summary>Adds, changes, and deletes person names in the example database, and keeps everything that is
    /// built from them up to date: the standardized names, their words, links, and weights.</summary>
    /// <remarks>
    /// <para>Each method is one transaction (<see cref="UpdatePendingNames"/> and <see cref="RebuildAll"/> use
    /// several), so a name and its words are always changed together, or not at all. An instance uses its
    /// connection, which must be open, and like the connection, can't be used by two threads at once.</para>
    /// <para>Names can also be added without this class, by inserting rows into PersonName. They wait, marked by
    /// the NeedsUpdate column, until <see cref="UpdatePendingNames"/> builds the rest. That is also the fastest
    /// way to load many names.</para>
    /// <para>Names can contain any text without risk of SQL injection. All values are passed as parameters, and the
    /// compiler refuses SQL text that isn't constant. Individual tokens stored in <c>NameWord.Word</c> are capped
    /// at <see cref="MaxWordLength"/> characters and <c>NameWord.Simplified</c> keys at
    /// <see cref="MaxSimplifiedLength"/> characters, while the full standardized names remain intact in
    /// <c>PersonName</c>.</para>
    /// </remarks>
    public sealed class PersonNameDatabase {
        /// <summary>Maximum length of a word stored in <c>NameWord.Word</c>.</summary>
        public const int MaxWordLength = 256;

        /// <summary>Maximum length of a simplified key stored in <c>NameWord.Simplified</c>.</summary>
        public const int MaxSimplifiedLength = 128;

        private const DigitHandling NameDigitHandling = DigitHandling.CommonTypos;
        private const int PhoneticVersion = 1;
        private const int PhoneticMaxLength = Amphone.DefaultMaxLength;
        private static readonly string NameDigitHandlingName = NameDigitHandling.ToString();
        private static readonly string PhoneticAlgorithm = $"Amphone v{PhoneticVersion}, maxLength {PhoneticMaxLength}";

        private readonly DbConnection connection;
        private readonly bool isSqlServer;
        // The commands of the transaction in progress by their SQL text. Reusing them saves SQLite from compiling the same
        // SQL again for every name, which was about half the time it took to load names.
        private readonly Dictionary<string, DbCommand> commands = new(StringComparer.Ordinal);

        /// <summary>Initializes a new instance of <see cref="PersonNameDatabase"/>.</summary>
        /// <param name="connection">An open connection to the database.</param>
        /// <param name="kind">The kind of database.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a valid <see cref="DatabaseKind"/>.</exception>
        /// <exception cref="InvalidOperationException">The database was built with another transform version,
        /// digit handling, or phonetic algorithm, so new values would not match the stored ones.</exception>
        public PersonNameDatabase(DbConnection connection, DatabaseKind kind)
            : this(connection, kind, validateDatabaseInfo: true) {
        }

        private PersonNameDatabase(DbConnection connection, DatabaseKind kind, bool validateDatabaseInfo) {
            ArgumentNullException.ThrowIfNull(connection);
            if (kind is not (DatabaseKind.Sqlite or DatabaseKind.SqlServer)) {
                throw new ArgumentOutOfRangeException(nameof(kind));
            }
            this.connection = connection;
            isSqlServer = kind == DatabaseKind.SqlServer;
            // SQLite enforces foreign keys, and deletes a name's links with it, only on connections that ask for it.
            if (!isSqlServer) Execute(null, "PRAGMA foreign_keys = ON");

            if (!validateDatabaseInfo) return;
            ValidateDatabaseInfo(connection);
        }

        /// <summary>Verifies that an open database's <c>DatabaseInfo</c> settings match this library's transform
        /// version, digit handling, and phonetic algorithm, without writing to the database.</summary>
        /// <param name="connection">An open connection to the database.</param>
        /// <exception cref="InvalidOperationException">The database was built with another transform version,
        /// digit handling, or phonetic algorithm, or <c>DatabaseInfo</c> does not contain exactly one row.</exception>
        public static void ValidateDatabaseInfo(DbConnection connection) {
            ArgumentNullException.ThrowIfNull(connection);
            using DbCommand command = connection.CreateCommand();
            command.CommandText = "SELECT TransformOutputVersion, DigitHandling, PhoneticAlgorithm FROM DatabaseInfo";
            using DbDataReader reader = command.ExecuteReader();
            if (!reader.Read()) {
                throw new InvalidOperationException("DatabaseInfo table is empty.");
            }
            int version = reader.GetInt32(0);
            string digitHandling = reader.GetString(1);
            string phonetics = reader.GetString(2);
            if (reader.Read()) {
                throw new InvalidOperationException("DatabaseInfo table contains more than one row.");
            }
            if (version != Transform.OutputVersion || digitHandling != NameDigitHandlingName || phonetics != PhoneticAlgorithm) {
                throw new InvalidOperationException(
                    $"The database was built with transform version {version}, digit handling '{digitHandling}', and phonetic " +
                    $"algorithm '{phonetics}', but this program uses {Transform.OutputVersion}, '{NameDigitHandlingName}', " +
                    $"and '{PhoneticAlgorithm}'. Call PersonNameDatabase.RebuildAll to rebuild the stored values first.");
            }
        }

        /// <summary>Rebuilds all derived values in the database after a change to transform rules, digit handling,
        /// or the phonetic algorithm, preserving every word's weight and updating <c>DatabaseInfo</c> last.</summary>
        /// <remarks>Run this while no other writers are active. If interrupted, <c>DatabaseInfo</c> still holds the
        /// previous settings so normal writers remain blocked until <see cref="RebuildAll"/> is re-run to completion.</remarks>
        /// <param name="connection">An open connection to the database.</param>
        /// <param name="kind">The kind of database.</param>
        /// <param name="batchSize">The number of words or names to rebuild in each transaction.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is invalid or
        /// <paramref name="batchSize"/> is less than 1.</exception>
        public static void RebuildAll(DbConnection connection, DatabaseKind kind, int batchSize = 100) {
            ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
            var db = new PersonNameDatabase(connection, kind, validateDatabaseInfo: false);

            // 1. Mark all names pending before changing words so DatabaseInfo stays old until everything is rebuilt.
            db.InTransaction(transaction => db.Execute(transaction, "UPDATE PersonName SET NeedsUpdate = 1"));

            // 2. Recompute Simplified and PhoneticCode on all existing NameWord rows, preserving their IDs and weights.
            List<(int Id, string Word)> existingWords = db.Query(null, "SELECT NameWordId, Word FROM NameWord ORDER BY NameWordId",
                row => (row.GetInt32(0), row.GetString(1)));
            foreach ((int Id, string Word)[] batch in existingWords.Chunk(batchSize)) {
                db.InTransaction(transaction => {
                    foreach ((int id, string word) in batch) {
                        db.Execute(transaction, "UPDATE NameWord SET Simplified = @Simplified, PhoneticCode = @Code WHERE NameWordId = @Id",
                            ("@Simplified", SimplifiedKey(word)), ("@Code", PhoneticCode(word)), ("@Id", id));
                    }
                    return 0;
                });
            }

            // 3. Rebuild all standardized names, word links, and total weights in batches.
            db.UpdatePendingNames(batchSize);

            // 4. Recount distinct-person frequencies in case tokenization changed.
            db.UpdateFrequencies();

            // 5. Update DatabaseInfo last so the version guard stays up until the rebuild finishes.
            db.InTransaction(transaction => db.Execute(transaction, """
                UPDATE DatabaseInfo
                SET TransformOutputVersion = @Version, DigitHandling = @DigitHandling, PhoneticAlgorithm = @PhoneticAlgorithm
                """, ("@Version", Transform.OutputVersion), ("@DigitHandling", NameDigitHandlingName), ("@PhoneticAlgorithm", PhoneticAlgorithm)));
        }

        /// <summary>Adds a person with one name.</summary>
        /// <param name="birthdate">The person's birthdate, or <see langword="null"/> if unknown.</param>
        /// <param name="givenNames">The given names as entered, or an empty string.</param>
        /// <param name="familyNames">The family names as entered, or an empty string.</param>
        /// <returns>The IDs of the new person and name.</returns>
        public (int PersonId, int PersonNameId) AddPerson(DateOnly? birthdate, string givenNames, string familyNames) {
            ArgumentNullException.ThrowIfNull(givenNames);
            ArgumentNullException.ThrowIfNull(familyNames);
            return InTransaction(transaction => {
                int personId = Insert(transaction, "INSERT INTO Person (Birthdate) VALUES (@Birthdate)", ("@Birthdate", birthdate));
                return (personId, AddName(transaction, personId, givenNames, familyNames));
            });
        }

        /// <summary>Adds another name to a person.</summary>
        /// <param name="personId">The person.</param>
        /// <param name="givenNames">The given names as entered, or an empty string.</param>
        /// <param name="familyNames">The family names as entered, or an empty string.</param>
        /// <returns>The ID of the new name.</returns>
        public int AddName(int personId, string givenNames, string familyNames) {
            ArgumentNullException.ThrowIfNull(givenNames);
            ArgumentNullException.ThrowIfNull(familyNames);
            return InTransaction(transaction => AddName(transaction, personId, givenNames, familyNames));
        }

        /// <summary>Changes a name.</summary>
        /// <param name="personNameId">The name to change.</param>
        /// <param name="givenNames">The new given names as entered, or an empty string.</param>
        /// <param name="familyNames">The new family names as entered, or an empty string.</param>
        /// <returns><see langword="false"/> if there is no such name.</returns>
        public bool UpdateName(int personNameId, string givenNames, string familyNames) {
            ArgumentNullException.ThrowIfNull(givenNames);
            ArgumentNullException.ThrowIfNull(familyNames);
            return InTransaction(transaction => {
                bool found = Execute(transaction, """
                    UPDATE PersonName SET GivenNames = @GivenNames, FamilyNames = @FamilyNames, NeedsUpdate = 1
                    WHERE PersonNameId = @PersonNameId
                    """, ("@GivenNames", givenNames), ("@FamilyNames", familyNames), ("@PersonNameId", personNameId)) > 0;
                if (found) BuildNames(transaction, [personNameId]);
                return found;
            });
        }

        /// <summary>Deletes a name and its links to words. The words stay, as other names may use them.</summary>
        /// <param name="personNameId">The name to delete.</param>
        /// <returns><see langword="false"/> if there is no such name.</returns>
        public bool DeleteName(int personNameId) =>
            InTransaction(transaction => Execute(transaction,
                "DELETE FROM PersonName WHERE PersonNameId = @PersonNameId", ("@PersonNameId", personNameId)) > 0);

        /// <summary>Builds the standardized names, words, and links of all names that were added or marked with
        /// NeedsUpdate by other programs.</summary>
        /// <param name="batchSize">The number of names in each transaction. Larger is faster, but makes other
        /// programs wait longer.</param>
        /// <returns>The number of names built.</returns>
        public int UpdatePendingNames(int batchSize = 100) {
            ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
            List<int> pending = Query(null, "SELECT PersonNameId FROM PersonName WHERE NeedsUpdate = 1 ORDER BY PersonNameId",
                row => row.GetInt32(0));
            return pending.Chunk(batchSize).Sum(batch =>
                InTransaction(transaction => BuildNames(transaction, batch)));
        }

        /// <summary>Sets how much a word counts, and recalculates the total weight of the names that have it. Adds
        /// the word if it is new, so that common words can be given low weights before any names are added.</summary>
        /// <param name="word">The word as it is in standardized names, such as <c>"delos"</c>.</param>
        /// <param name="weight">The weight, more than 0 and at most 1.</param>
        /// <exception cref="ArgumentException"><paramref name="word"/> is not a single standardized word within
        /// <see cref="MaxWordLength"/> characters.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="weight"/> is not greater than 0 and at most 1.</exception>
        public void SetWordWeight(string word, double weight) {
            if (string.IsNullOrEmpty(word) || word.Length > MaxWordLength || word.Contains(' ') || word != Standardize(word)) {
                throw new ArgumentException($"Must be a single standardized word of at most {MaxWordLength} characters.", nameof(word));
            }
            if (!(weight > 0 && weight <= 1)) {
                throw new ArgumentOutOfRangeException(nameof(weight), "Weight must be greater than 0 and at most 1.");
            }
            InTransaction(transaction => {
                int wordId = GetOrAddWord(transaction, word).Id;
                Execute(transaction, "UPDATE NameWord SET Weight = @Weight WHERE NameWordId = @Id", ("@Weight", weight), ("@Id", wordId));
                return Execute(transaction, """
                    UPDATE PersonName SET TotalWeight = (
                        SELECT COALESCE(SUM(w.Weight), 0)
                        FROM PersonNameToNameWord nw
                        JOIN NameWord w ON w.NameWordId = nw.NameWordId
                        WHERE nw.PersonNameId = PersonName.PersonNameId)
                    WHERE PersonNameId IN (SELECT PersonNameId FROM PersonNameToNameWord WHERE NameWordId = @Id)
                    """, ("@Id", wordId));
            });
        }

        /// <summary>Deletes a word. The database refuses to delete a word that a name has.</summary>
        /// <param name="word">The word to delete.</param>
        /// <returns><see langword="false"/> if there is no such word.</returns>
        public bool DeleteWord(string word) {
            ArgumentNullException.ThrowIfNull(word);
            return InTransaction(transaction => Execute(transaction, "DELETE FROM NameWord WHERE Word = @Word", ("@Word", word)) > 0);
        }

        /// <summary>Recounts the people who have each word. Nothing depends on the counts being exact, so a few
        /// times a year is enough.</summary>
        public void UpdateFrequencies() =>
            InTransaction(transaction => Execute(transaction, """
                UPDATE NameWord SET Frequency = (
                    SELECT COUNT(DISTINCT n.PersonId)
                    FROM PersonNameToNameWord nw
                    JOIN PersonName n ON n.PersonNameId = nw.PersonNameId
                    WHERE nw.NameWordId = NameWord.NameWordId)
                """));

        /// <summary>Computes a word's <see cref="Transform.SimplifiedWord(string)"/> key, capped at
        /// <see cref="MaxSimplifiedLength"/> characters without splitting surrogate pairs.</summary>
        /// <param name="word">A standardized name word.</param>
        /// <returns>The simplified key.</returns>
        public static string SimplifiedKey(string word) {
            ArgumentNullException.ThrowIfNull(word);
            return Truncate(word.SimplifiedWord()!, MaxSimplifiedLength);
        }

        /// <summary>Computes a word's stored phonetic code using the database's configured algorithm
        /// (<see cref="Amphone"/> with default max length), or <see langword="null"/> if the word has no code.</summary>
        /// <param name="word">A standardized name word.</param>
        /// <returns>The phonetic code, or <see langword="null"/> when empty.</returns>
        public static string? PhoneticCode(string word) {
            ArgumentNullException.ThrowIfNull(word);
            string code = Amphone.Encode(word, PhoneticMaxLength);
            return code.Length > 0 ? code : null;
        }

        /// <summary>Normalizes and standardizes a raw name string using the database's configured digit handling.</summary>
        /// <param name="name">The raw name text.</param>
        /// <returns>The standardized name.</returns>
        public static string Standardize(string name) {
            ArgumentNullException.ThrowIfNull(name);
            return name.NormalizeString(digitHandling: NameDigitHandling).StandardizeName();
        }

        private int AddName(DbTransaction transaction, int personId, string givenNames, string familyNames) {
            int personNameId = Insert(transaction,
                "INSERT INTO PersonName (PersonId, GivenNames, FamilyNames) VALUES (@PersonId, @GivenNames, @FamilyNames)",
                ("@PersonId", personId), ("@GivenNames", givenNames), ("@FamilyNames", familyNames));
            BuildNames(transaction, [personNameId]);
            return personNameId;
        }

        // Fills in everything built from each pending name in the batch. All new words across the whole batch are
        // inserted in deterministic ordinal order so concurrent writers acquire NameWord locks in the same order.
        private int BuildNames(DbTransaction transaction, int[] personNameIds) {
            var pending = new List<(int Id, string Given, string Family, string[] GivenWords, string[] FamilyWords)>(personNameIds.Length);
            foreach (int personNameId in personNameIds) {
                // Clearing the mark first locks the row, so two programs can't build the same name at once.
                if (Execute(transaction, "UPDATE PersonName SET NeedsUpdate = 0 WHERE PersonNameId = @Id AND NeedsUpdate = 1",
                        ("@Id", personNameId)) == 0) {
                    continue;
                }
                (string given, string family) = Query(transaction, "SELECT GivenNames, FamilyNames FROM PersonName WHERE PersonNameId = @Id",
                    row => (Standardize(row.GetString(0)), Standardize(row.GetString(1))), ("@Id", personNameId)).Single();
                pending.Add((personNameId, given, family, SplitWords(given), SplitWords(family)));
            }
            if (pending.Count == 0) return 0;

            Dictionary<string, (int Id, double Weight)> words = pending
                .SelectMany(name => name.GivenWords.Concat(name.FamilyWords))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToDictionary(word => word, word => GetOrAddWord(transaction, word), StringComparer.Ordinal);

            foreach ((int personNameId, string given, string family, string[] givenWords, string[] familyWords) in pending) {
                Execute(transaction, "DELETE FROM PersonNameToNameWord WHERE PersonNameId = @Id", ("@Id", personNameId));
                AddLinks(personNameId, NameType.Given, givenWords);
                AddLinks(personNameId, NameType.Family, familyWords);
                // A word that is in the name twice counts twice. Adding the weights up here rather than in SQL avoids reading
                // PersonNameToNameWord, where SQL Server might wait for the rows of another program that waits for this one.
                double totalWeight = givenWords.Concat(familyWords).Sum(word => words[word].Weight);
                Execute(transaction, """
                    UPDATE PersonName SET StandardizedGivenNames = @Given, StandardizedFamilyNames = @Family, TotalWeight = @TotalWeight
                    WHERE PersonNameId = @Id
                    """, ("@Given", given), ("@Family", family), ("@TotalWeight", totalWeight), ("@Id", personNameId));
            }
            return pending.Count;

            void AddLinks(int personNameId, NameType nameType, string[] nameWords) {
                for (int i = 0; i < nameWords.Length; i++) {
                    Execute(transaction, """
                        INSERT INTO PersonNameToNameWord (PersonNameId, NameType, Position, NameWordId)
                        VALUES (@Id, @NameType, @Position, @NameWordId)
                        """, ("@Id", personNameId), ("@NameType", (int)nameType), ("@Position", i + 1), ("@NameWordId", words[nameWords[i]].Id));
                }
            }
        }

        /// <summary>Splits a standardized name into space-delimited words, capping any token exceeding
        /// <see cref="MaxWordLength"/> characters without splitting surrogate pairs.</summary>
        /// <param name="standardizedName">The standardized name.</param>
        /// <returns>The array of words.</returns>
        public static string[] SplitWords(string standardizedName) {
            ArgumentNullException.ThrowIfNull(standardizedName);
            string[] words = standardizedName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < words.Length; i++) {
                words[i] = Truncate(words[i], MaxWordLength);
            }
            return words;
        }

        // Caps text to at most maxLength UTF-16 code units without splitting a surrogate pair.
        private static string Truncate(string text, int maxLength) {
            if (text.Length <= maxLength) return text;
            int length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
            return text[..length];
        }

        // Returns the existing word's ID and weight, or inserts the word safely under concurrent writers.
        private (int Id, double Weight) GetOrAddWord(DbTransaction transaction, string word) {
            if (FindWord(transaction, word) is (int, double) existing) return existing;
            (string, object?)[] values = [("@Word", word), ("@Simplified", SimplifiedKey(word)), ("@Code", PhoneticCode(word))];
            if (isSqlServer) {
                // Another program may be adding the same word. The lock makes one of them wait, then find it.
                Execute(transaction, """
                    INSERT INTO NameWord (Word, Simplified, PhoneticCode)
                    SELECT @Word, @Simplified, @Code
                    WHERE NOT EXISTS (SELECT 1 FROM NameWord WITH (UPDLOCK, HOLDLOCK) WHERE Word = @Word)
                    """, values);
            } else {
                // ON CONFLICT ignores only duplicate Word values and still surfaces CHECK / NOT NULL failures.
                Execute(transaction, "INSERT INTO NameWord (Word, Simplified, PhoneticCode) VALUES (@Word, @Simplified, @Code) ON CONFLICT (Word) DO NOTHING", values);
            }
            return FindWord(transaction, word)!.Value;
        }

        private (int Id, double Weight)? FindWord(DbTransaction transaction, string word) =>
            Query(transaction, "SELECT NameWordId, Weight FROM NameWord WHERE Word = @Word",
                row => ((int, double)?)(row.GetInt32(0), row.GetDouble(1)), ("@Word", word)).SingleOrDefault();

        // Runs an action in a transaction, which is undone if the action throws.
        private T InTransaction<T>(Func<DbTransaction, T> action) {
            using DbTransaction transaction = connection.BeginTransaction();
            try {
                T result = action(transaction);
                transaction.Commit();
                return result;
            } finally {
                foreach (DbCommand command in commands.Values) command.Dispose();
                commands.Clear();
            }
        }

        // ConstantExpected on the SQL text below makes it a build error to put a value into it. Values must be passed
        // as parameters, which the database never reads as SQL.

        // Inserts a row and returns its ID.
        private int Insert(DbTransaction transaction, [ConstantExpected] string sql, params (string Name, object? Value)[] parameters) {
            string newId = isSqlServer ? "; SELECT CAST(SCOPE_IDENTITY() AS int)" : "; SELECT last_insert_rowid()";
#pragma warning disable CA1857 // not a constant, but made of two
            return Query(transaction, sql + newId, row => row.GetInt32(0), parameters).Single();
#pragma warning restore CA1857
        }

        private int Execute(DbTransaction? transaction, [ConstantExpected] string sql, params (string Name, object? Value)[] parameters) =>
            Run(transaction, sql, parameters, command => command.ExecuteNonQuery());

        private List<T> Query<T>(DbTransaction? transaction, [ConstantExpected] string sql, Func<DbDataReader, T> readRow,
                params (string Name, object? Value)[] parameters) =>
            Run(transaction, sql, parameters, command => {
                using DbDataReader reader = command.ExecuteReader();
                var rows = new List<T>();
                while (reader.Read()) rows.Add(readRow(reader));
                return rows;
            });

        // Runs a command, reusing the one with the same SQL if the transaction already has it.
        private T Run<T>(DbTransaction? transaction, [ConstantExpected] string sql, (string Name, object? Value)[] parameters,
                Func<DbCommand, T> run) {
            if (transaction == null) {
                using DbCommand single = CreateCommand(null, sql, parameters);
                return run(single);
            }
            if (commands.TryGetValue(sql, out DbCommand? command)) {
                foreach ((string name, object? value) in parameters) command.Parameters[name].Value = value ?? DBNull.Value;
            } else {
                commands[sql] = command = CreateCommand(transaction, sql, parameters);
            }
            return run(command);
        }

        private DbCommand CreateCommand(DbTransaction? transaction, [ConstantExpected] string sql, (string Name, object? Value)[] parameters) {
            DbCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            foreach ((string name, object? value) in parameters) {
                DbParameter parameter = command.CreateParameter();
                parameter.ParameterName = name;
                parameter.Value = value ?? DBNull.Value;
                command.Parameters.Add(parameter);
            }
            return command;
        }
    }
}
