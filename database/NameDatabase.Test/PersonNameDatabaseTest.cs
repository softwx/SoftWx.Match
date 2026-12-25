// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>The tests, run on SQLite and SQL Server by the two classes below.</summary>
    public abstract class PersonNameDatabaseTest {
        // The contents of the tables, with words in place of their IDs, which depend on the order they were added.
        private static readonly string[] Contents = [
            "SELECT * FROM DatabaseInfo",
            "SELECT * FROM Person",
            "SELECT * FROM PersonName",
            "SELECT Word, Weight, Simplified, PhoneticCode, Frequency FROM NameWord",
            "SELECT nw.PersonNameId, nw.NameType, nw.Position, w.Word FROM PersonNameToNameWord nw JOIN NameWord w ON w.NameWordId = nw.NameWordId",
        ];

        private DbConnection connection = null!;

        protected abstract DatabaseKind Kind { get; }
        protected abstract DbConnection CreateDatabase();
        protected abstract DbConnection OpenAnother();
        protected abstract void DropDatabase();

        [TestInitialize]
        public void Initialize() {
            connection = CreateDatabase();
            RunScript(DialectScript("schema.sql"));
        }

        [TestCleanup]
        public void Cleanup() {
            if (connection == null) return;
            connection.Dispose();
            DropDatabase();
        }

        [TestMethod]
        public void BuildsTheSameDataAsTheExampleScript() {
            RunScript("lowweightwords.sql");
            PersonNameDatabase names = NewNames();
            names.AddPerson(new DateOnly(1985, 3, 12), "María de los Ángeles", "Portillo-Gómez");
            names.AddPerson(new DateOnly(1992, 7, 25), "Abdelrahman", "Al-Omari");
            names.UpdateFrequencies();
            List<string> actual = AllContents();

            connection.Dispose();
            DropDatabase();
            Initialize();
            RunScript("lowweightwords.sql");
            RunScript(DialectScript("example.sql"));

            CollectionAssert.AreEqual(AllContents(), actual);
        }

        [TestMethod]
        public void LowWeightWordsMatchTheLibrary() {
            RunScript("lowweightwords.sql");
            List<string> script = Rows(Contents[3]);
            List<string> words = Rows("SELECT Word, Weight FROM NameWord");
            Execute("DELETE FROM NameWord");
            PersonNameDatabase names = NewNames();
            foreach (string[] word in words.Select(row => row.Split('|'))) {
                names.SetWordWeight(word[0], double.Parse(word[1], CultureInfo.InvariantCulture));
            }
            CollectionAssert.AreEqual(script, Rows(Contents[3]));
        }

        [TestMethod]
        public void AddPersonAllowsNullBirthdate() {
            PersonNameDatabase names = NewNames();
            (int personId, _) = names.AddPerson(null, "Mary", "Smith");
            CollectionAssert.AreEqual(new[] { $"{personId}|" }, Rows($"SELECT PersonId, Birthdate FROM Person WHERE PersonId = {personId}"));
        }

        [TestMethod]
        public void AddNameLinksWordsInOrder() {
            PersonNameDatabase names = NewNames();
            (int personId, int nameId) = names.AddPerson(new DateOnly(1970, 1, 2), "Mary Ann Mary", "");
            CollectionAssert.AreEqual(new[] { "1|1|mary", "1|2|ann", "1|3|mary" }.Order().ToList(), Links(nameId));
            Assert.AreEqual(3, TotalWeight(nameId)); // a repeated word counts each time
            int secondId = names.AddName(personId, "", "Smith Mary");
            CollectionAssert.AreEqual(new[] { "2|1|smith", "2|2|mary" }, Links(secondId));
            Assert.AreEqual(3, Count("NameWord"));
            names.UpdateFrequencies();
            CollectionAssert.AreEqual(new[] { "1" }, Rows("SELECT Frequency FROM NameWord WHERE Word = 'mary'")); // one person
        }

        [TestMethod]
        public void UpdateNameReplacesWords() {
            PersonNameDatabase names = NewNames();
            int nameId = names.AddPerson(new DateOnly(1970, 1, 2), "Mary Ann", "Smith").PersonNameId;
            Assert.IsTrue(names.UpdateName(nameId, "Mary", "O'Brien"));
            CollectionAssert.AreEqual(new[] { "1|1|mary", "2|1|obrien" }, Links(nameId));
            CollectionAssert.AreEqual(new[] { "Mary|O'Brien|mary|obrien|2|0" },
                Rows("SELECT GivenNames, FamilyNames, StandardizedGivenNames, StandardizedFamilyNames, TotalWeight, NeedsUpdate FROM PersonName"));
            Assert.AreEqual(4, Count("NameWord"));
            Assert.IsFalse(names.UpdateName(nameId + 1, "A", "B"));
        }

        [TestMethod]
        public void DeleteNameKeepsWords() {
            PersonNameDatabase names = NewNames();
            int nameId = names.AddPerson(new DateOnly(1970, 1, 2), "Mary", "Smith").PersonNameId;
            Assert.IsTrue(names.DeleteName(nameId));
            Assert.IsFalse(names.DeleteName(nameId));
            Assert.AreEqual(0, Count("PersonNameToNameWord"));
            Assert.AreEqual(2, Count("NameWord"));
        }

        [TestMethod]
        public void NamesWithoutLetters() {
            PersonNameDatabase names = NewNames();
            int nameId = names.AddPerson(new DateOnly(1970, 1, 2), "-", "").PersonNameId;
            Assert.AreEqual(0, Links(nameId).Count);
            Assert.AreEqual(0, TotalWeight(nameId));
        }

        [TestMethod]
        public void LongWordsAndSimplifiedKeysAreCapped() {
            PersonNameDatabase names = NewNames();
            // 256 'ﬃ' ligatures expand 3x to 768 chars in StandardizedGivenNames; the NameWord token caps at 256.
            string expanded = new('\uFB03', 256);
            // Non-initial 'x' expands to "ks" in SimplifiedWord, pushing a 100-char word past 128 chars.
            string xWord = string.Concat(Enumerable.Repeat("ax", 100));
            int nameId = names.AddPerson(null, expanded, xWord).PersonNameId;

            string expectedStandardizedGiven = string.Concat(Enumerable.Repeat("ffi", 256));
            CollectionAssert.AreEqual(new[] { $"{expectedStandardizedGiven}|{xWord}" },
                Rows($"SELECT StandardizedGivenNames, StandardizedFamilyNames FROM PersonName WHERE PersonNameId = {nameId}"));

            string expectedCappedWord = expectedStandardizedGiven[..PersonNameDatabase.MaxWordLength];
            CollectionAssert.AreEqual(new[] { $"1|1|{expectedCappedWord}", $"2|1|{xWord}" }, Links(nameId));
            CollectionAssert.AreEqual(new[] { $"{PersonNameDatabase.MaxSimplifiedLength}" },
                Rows($"SELECT LENGTH(Simplified) FROM NameWord WHERE Word = '{xWord}'".Replace("LENGTH", Kind == DatabaseKind.SqlServer ? "LEN" : "LENGTH")));

            Assert.ThrowsException<ArgumentException>(() => names.SetWordWeight(new string('a', PersonNameDatabase.MaxWordLength + 1), 0.5));

            // Capping never splits a UTF-16 surrogate pair in either NameWord.Word (256) or NameWord.Simplified (128).
            string surrogateWord = "a" + new string('\uFB03', 60) + string.Concat(Enumerable.Repeat("\U00010428\U00010429", 20));
            string surrogateSimplified = "a" + string.Concat(Enumerable.Repeat("\U00010428\U00010429", 35));
            int surrogateNameId = names.AddPerson(null, surrogateWord, surrogateSimplified).PersonNameId;
            List<string> surrogateRows = Rows($"""
                SELECT nw.NameType, w.Word, w.Simplified FROM PersonNameToNameWord nw
                JOIN NameWord w ON w.NameWordId = nw.NameWordId WHERE nw.PersonNameId = {surrogateNameId}
                """);
            string[] givenRow = surrogateRows[0].Split('|'), familyRow = surrogateRows[1].Split('|');
            Assert.AreEqual(PersonNameDatabase.MaxWordLength - 1, givenRow[1].Length);
            Assert.AreEqual(PersonNameDatabase.MaxSimplifiedLength - 1, familyRow[2].Length);
            foreach (string part in new[] { givenRow[1], givenRow[2], familyRow[1], familyRow[2] }) {
                Assert.IsFalse(char.IsHighSurrogate(part[^1]), $"Dangling high surrogate in length-{part.Length} value.");
            }
        }

        [TestMethod]
        public void NonLatinScriptsWithoutLegacySortWeightsAreAccepted() {
            PersonNameDatabase names = NewNames();
            foreach (string text in new[] { "አበበ", "ᏣᎳᎩ", "សុខា", "བསྟན་འཛིན", "ᠪᠠᠲᠤ" }) {
                int nameId = names.AddPerson(null, text, "").PersonNameId;
                Assert.AreEqual(1, Links(nameId).Count, text);
            }
            Assert.AreEqual(0, Rows("SELECT 1 FROM NameWord WHERE PhoneticCode IS NOT NULL").Count);
        }

        [TestMethod]
        public void RejectsNamesOver256Characters() {
            PersonNameDatabase names = NewNames();
            Assert.ThrowsException<AggregateException>(() => Wrap(() => names.AddPerson(null, new string('a', 257), "")));
            Assert.ThrowsException<AggregateException>(() => Wrap(() => names.AddPerson(null, "", new string('a', 257))));
        }

        [TestMethod]
        public void FailedAddChangesNothing() {
            PersonNameDatabase names = NewNames();
            Assert.ThrowsException<AggregateException>(() => Wrap(() => names.AddPerson(new DateOnly(1970, 1, 2), "", "")));
            Assert.ThrowsException<AggregateException>(() => Wrap(() => names.AddName(99, "Mary", "Smith")));
            foreach (string table in new[] { "Person", "PersonName", "NameWord" }) Assert.AreEqual(0, Count(table), table);
        }

        [TestMethod]
        public void AddsNamesAfterAFailedAdd() {
            PersonNameDatabase names = NewNames();
            int personId = names.AddPerson(new DateOnly(1970, 1, 2), "Mary", "Smith").PersonId;
            Assert.ThrowsException<AggregateException>(() => Wrap(() => names.AddName(personId + 1, "Ann", "Lee")));
            CollectionAssert.AreEqual(new[] { "1|1|mary", "2|1|jones" }, Links(names.AddName(personId, "Mary", "Jones")));
        }

        [TestMethod]
        public void TextThatLooksLikeSqlIsOnlyText() {
            string[] texts = [
                "Robert'); DROP TABLE PersonName; --", "' OR '1'='1", "'' ; DELETE FROM NameWord", "\"; DROP TABLE Person; /*",
                "@PersonId", "%_[a]", "\u2019; DROP TABLE Person; --", "\uFF07 OR 1=1", "a\0'; DROP TABLE Person; --"
            ];
            PersonNameDatabase names = NewNames();
            int nameId = names.AddPerson(new DateOnly(1970, 1, 2), "Mary", "Smith").PersonNameId;
            foreach (string text in texts) {
                names.AddPerson(new DateOnly(1970, 1, 2), text, text);
                names.AddName(1, text, "");
                names.UpdateName(nameId, "", text);
                Execute($"UPDATE PersonName SET NeedsUpdate = 1 WHERE PersonNameId = {nameId}");
                Assert.AreEqual(1, names.UpdatePendingNames()); // reads the text back from the database
                Assert.IsFalse(names.DeleteWord(text));
                if (text != "@PersonId") Assert.ThrowsException<ArgumentException>(() => names.SetWordWeight(text, 0.5));
                CollectionAssert.Contains(Rows($"SELECT FamilyNames FROM PersonName WHERE PersonNameId = {nameId}"), text);
            }
            names.UpdateFrequencies();
            Assert.AreEqual(1 + texts.Length, Count("Person"));
            Assert.AreEqual(1 + 2 * texts.Length, Count("PersonName"));
        }

        [TestMethod]
        public void UpdatePendingNamesBuildsNamesFromOtherPrograms() {
            PersonNameDatabase names = NewNames();
            int nameId = names.AddPerson(new DateOnly(1970, 1, 2), "Mary", "Smith").PersonNameId;
            Execute("INSERT INTO PersonName (PersonId, GivenNames, FamilyNames) VALUES (1, 'Mary', 'Jones'), (1, 'Ann', ''), (1, '', 'Lee')");
            Execute($"UPDATE PersonName SET FamilyNames = 'Van Der Meer', NeedsUpdate = 1 WHERE PersonNameId = {nameId}");
            Assert.AreEqual(4, names.UpdatePendingNames(batchSize: 3));
            Assert.AreEqual(0, names.UpdatePendingNames());
            CollectionAssert.AreEqual(new[] { "1|1|mary", "2|1|vander", "2|2|meer" }, Links(nameId));
            CollectionAssert.AreEqual(new[] { "1|1|mary", "2|1|jones" }, Links(nameId + 1));
            CollectionAssert.AreEqual(new[] { "2|1|lee" }, Links(nameId + 3));
        }

        [TestMethod]
        public void NamesBuiltTogetherMatchNamesAddedOneByOne() {
            PersonNameDatabase names = NewNames();
            // The word without a phonetic code is between words that have one.
            foreach (string family in new[] { "Garcia Lopez", "\u674E", "Smith", "Al-Omari" }) names.AddPerson(null, "Mary Ann", family);
            List<string> expected = AllContents();
            Execute("DELETE FROM PersonNameToNameWord");
            Execute("DELETE FROM NameWord");
            Execute("UPDATE PersonName SET StandardizedGivenNames = '', StandardizedFamilyNames = '', TotalWeight = 0, NeedsUpdate = 1");
            Assert.AreEqual(4, names.UpdatePendingNames());
            CollectionAssert.AreEqual(expected, AllContents());
            Assert.AreEqual(1, Rows("SELECT Word FROM NameWord WHERE PhoneticCode IS NULL").Count);
        }

        [TestMethod]
        public void SetWordWeightUpdatesNames() {
            PersonNameDatabase names = NewNames();
            int nameId = names.AddPerson(new DateOnly(1970, 1, 2), "Mary", "Smith Jr").PersonNameId;
            int otherId = names.AddName(1, "Mary", "Smith");
            names.SetWordWeight("jr", 0.25);
            Assert.AreEqual(2.25, TotalWeight(nameId));
            Assert.AreEqual(2, TotalWeight(otherId));
            foreach (string word in new[] { "", "two words", "Mary", "123", "john0", "abdelrahman" }) {
                Assert.ThrowsException<ArgumentException>(() => names.SetWordWeight(word, 0.5));
            }
            foreach (double weight in new[] { 0, -0.1, 1.1, double.NaN, double.PositiveInfinity }) {
                Assert.ThrowsException<ArgumentOutOfRangeException>(() => names.SetWordWeight("jr", weight));
            }
        }

        [TestMethod]
        public void ValidatesNullAndInvalidArguments() {
            Assert.ThrowsException<ArgumentNullException>(() => new PersonNameDatabase(null!, Kind));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new PersonNameDatabase(connection, (DatabaseKind)99));
            Assert.ThrowsException<ArgumentNullException>(() => PersonNameDatabase.RebuildAll(null!, Kind));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => PersonNameDatabase.RebuildAll(connection, (DatabaseKind)99));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => PersonNameDatabase.RebuildAll(connection, Kind, batchSize: 0));
            PersonNameDatabase names = NewNames();
            Assert.ThrowsException<ArgumentNullException>(() => names.AddPerson(null, null!, "Smith"));
            Assert.ThrowsException<ArgumentNullException>(() => names.AddPerson(null, "Mary", null!));
            Assert.ThrowsException<ArgumentNullException>(() => names.AddName(1, null!, "Smith"));
            Assert.ThrowsException<ArgumentNullException>(() => names.AddName(1, "Mary", null!));
            Assert.ThrowsException<ArgumentNullException>(() => names.UpdateName(1, null!, "Smith"));
            Assert.ThrowsException<ArgumentNullException>(() => names.UpdateName(1, "Mary", null!));
            Assert.ThrowsException<ArgumentNullException>(() => names.DeleteWord(null!));
        }

        [TestMethod]
        public void DeleteWordDeletesUnusedWordAndRefusesInUse() {
            PersonNameDatabase names = NewNames();
            int nameId = names.AddPerson(new DateOnly(1970, 1, 2), "Maria", "Mariah").PersonNameId;
            Assert.ThrowsException<AggregateException>(() => Wrap(() => names.DeleteWord("maria")));
            names.DeleteName(nameId);
            Assert.IsTrue(names.DeleteWord("maria"));
            Assert.IsFalse(names.DeleteWord("maria"));
        }

        [TestMethod]
        public void SimplifiedNameGroupKeyExposesReviewedForFiltering() {
            Execute("""
                INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed) VALUES
                    ('mary', 'maria', 0.85, 'Cultural', '2026-12-10'),
                    ('mary', 'moly',  0.70, 'Nickname', NULL),
                    ('robert', 'bob', 0.90, 'Nickname', NULL)
                """);

            // Unfiltered: returns both reviewed and unreviewed links.
            CollectionAssert.AreEqual(new[] { "maria|0.85", "moly|0.7" }, GroupMatches("mary", reviewedOnly: false));
            CollectionAssert.AreEqual(new[] { "bob|0.9" }, GroupMatches("robert", reviewedOnly: false));

            // Reviewed only: main <-> reviewed member still matches; unreviewed members and groups are excluded.
            CollectionAssert.AreEqual(new[] { "maria|0.85" }, GroupMatches("mary", reviewedOnly: true));
            CollectionAssert.AreEqual(new[] { "mary|0.85" }, GroupMatches("maria", reviewedOnly: true));
            CollectionAssert.AreEqual(Array.Empty<string>(), GroupMatches("robert", reviewedOnly: true));

            List<string> GroupMatches(string key, bool reviewedOnly) => Rows($"""
                SELECT k2.MemberSimplified, MAX(k1.Similarity * k2.Similarity)
                FROM SimplifiedNameGroupKey k1
                JOIN SimplifiedNameGroupKey k2 ON k2.MainSimplified = k1.MainSimplified AND k2.MemberSimplified <> k1.MemberSimplified
                WHERE k1.MemberSimplified = '{key}'
                    {(reviewedOnly ? "AND k1.Reviewed IS NOT NULL AND k2.Reviewed IS NOT NULL" : "")}
                GROUP BY k2.MemberSimplified
                """);
        }

        [TestMethod]
        public void ExampleSearchQueryFindsCandidatePeople() {
            RunScript("lowweightwords.sql");
            RunScript(DialectScript("example.sql"));

            const string CandidatePeopleSql = """
                WITH MatchedWord AS (
                    SELECT w.NameWordId FROM NameWord w WHERE w.Simplified = @Simplified
                    UNION
                    SELECT w.NameWordId
                    FROM SimplifiedNameGroupKey k1
                    JOIN SimplifiedNameGroupKey k2 ON k2.MainSimplified = k1.MainSimplified AND k2.MemberSimplified <> k1.MemberSimplified
                    JOIN NameWord w ON w.Simplified = k2.MemberSimplified
                    WHERE k1.MemberSimplified = @Simplified
                    UNION
                    SELECT w.NameWordId FROM NameWord w WHERE w.PhoneticCode = @PhoneticCode
                )
                SELECT DISTINCT p.PersonId, p.Birthdate, n.PersonNameId,
                    n.StandardizedGivenNames, n.StandardizedFamilyNames, n.TotalWeight
                FROM MatchedWord mw
                JOIN PersonNameToNameWord nw ON nw.NameWordId = mw.NameWordId
                JOIN PersonName n ON n.PersonNameId = nw.PersonNameId
                JOIN Person p ON p.PersonId = n.PersonId
                """;
            CollectionAssert.AreEqual(new[] { "1|1985-03-12|1|maria delos angeles|portillo gomez|4.3" },
                QueryWithParams(CandidatePeopleSql, ("@Simplified", "mary".SimplifiedWord()), ("@PhoneticCode", Amphone.Encode("mary"))));
        }

        [TestMethod]
        public void RebuildAllRecomputesWordsNamesAndUpdatesDatabaseInfoLast() {
            RunScript("lowweightwords.sql");
            PersonNameDatabase names = NewNames();
            names.AddPerson(new DateOnly(1985, 3, 12), "María de los Ángeles", "Portillo-Gómez");
            names.AddPerson(new DateOnly(1992, 7, 25), "Abdelrahman", "Al-Omari");
            names.UpdateFrequencies();
            List<string> expected = AllContents();

            // Simulate an older database with stale word keys/codes, stale standardized names, and old DatabaseInfo.
            Execute("UPDATE DatabaseInfo SET TransformOutputVersion = 4, DigitHandling = 'Keep', PhoneticAlgorithm = 'Old'");
            Execute("UPDATE NameWord SET Simplified = 'stale', PhoneticCode = 'OLD', Frequency = 99");
            Execute("UPDATE PersonName SET StandardizedGivenNames = 'stale', StandardizedFamilyNames = 'stale', TotalWeight = 0");
            Assert.ThrowsException<InvalidOperationException>(() => NewNames());

            PersonNameDatabase.RebuildAll(connection, Kind, batchSize: 2);

            _ = NewNames(); // DatabaseInfo now matches again
            CollectionAssert.AreEqual(expected, AllContents());
        }

        [TestMethod]
        public void RefusesDatabaseBuiltWithOtherSettings() {
            Execute("UPDATE DatabaseInfo SET TransformOutputVersion = 4");
            Assert.ThrowsException<InvalidOperationException>(() => NewNames());
            Execute("UPDATE DatabaseInfo SET TransformOutputVersion = 5, DigitHandling = 'Keep'");
            Assert.ThrowsException<InvalidOperationException>(() => NewNames());
            Execute("UPDATE DatabaseInfo SET DigitHandling = 'CommonTypos', PhoneticAlgorithm = 'Other'");
            Assert.ThrowsException<InvalidOperationException>(() => NewNames());
        }

        [TestMethod]
        public void SeveralConnectionsAddTheSameWords() {
            const int Programs = 4, NamesEach = 50;
            NewNames().AddPerson(new DateOnly(1970, 1, 2), "Start", "");
            // Pending names use shuffled words so a multi-name batch would invert lock order if words weren't sorted batch-wide.
            string[] pendingWords = Enumerable.Range(0, NamesEach).Select(Word).ToArray();
            new Random(42).Shuffle(pendingWords);
            for (int i = 0; i < NamesEach; i++) Execute($"INSERT INTO PersonName (PersonId, GivenNames, FamilyNames) VALUES (1, '{pendingWords[i]}', 'pending')");
            int built = 0;
            Task[] tasks = Enumerable.Range(0, Programs).Select(program => Task.Factory.StartNew(() => {
                using DbConnection own = OpenAnother();
                var names = new PersonNameDatabase(own, Kind);
                if (program == 0) {
                    Interlocked.Add(ref built, names.UpdatePendingNames());
                }
                for (int i = 0; i < NamesEach; i++) {
                    names.AddName(1, $"{Word(i)} {Word(i + 1)}", program % 2 == 0 ? $"{Word(i + 2)} zed" : $"abc {Word(i + 2)}");
                }
                Interlocked.Add(ref built, names.UpdatePendingNames());
            }, TaskCreationOptions.LongRunning)).ToArray();
            Task.WaitAll(tasks);

            Assert.AreEqual(NamesEach, built);
            Assert.AreEqual(1 + NamesEach * (Programs + 1), Count("PersonName"));
            Assert.AreEqual(1 + NamesEach * (Programs * 4 + 2), Count("PersonNameToNameWord"));
            Assert.AreEqual(NamesEach + 2 + 4, Count("NameWord")); // the numbered words, start, pending, abc and zed

            // Letters only, as digits are read as typing mistakes.
            static string Word(int i) => $"w{(char)('a' + i / 26)}{(char)('a' + i % 26)}n";
        }

        [TestMethod]
        public void SeveralConnectionsAddTheSameWordsAtOnce() {
            const int Programs = 6, Rounds = 30, WordsEach = 40;
            NewNames().AddPerson(new DateOnly(1970, 1, 2), "Start", "");
            using var start = new Barrier(Programs);
            Task[] tasks = Enumerable.Range(0, Programs).Select(program => Task.Factory.StartNew(() => {
                using DbConnection own = OpenAnother();
                var names = new PersonNameDatabase(own, Kind);
                var random = new Random(program);
                for (int round = 0; round < Rounds; round++) {
                    string[] words = Enumerable.Range(round * WordsEach, WordsEach).Select(Word).ToArray();
                    random.Shuffle(words);
                    if (!start.SignalAndWait(TimeSpan.FromSeconds(30))) throw new TimeoutException("Another program stopped.");
                    names.AddName(1, string.Join(' ', words), "");
                }
            }, TaskCreationOptions.LongRunning)).ToArray();
            Task.WaitAll(tasks);

            Assert.AreEqual(1 + Programs * Rounds * WordsEach, Count("PersonNameToNameWord"));
            Assert.AreEqual(1 + Rounds * WordsEach, Count("NameWord"));
            Assert.AreEqual(WordsEach, TotalWeight(2));

            // Letters only, as digits are read as typing mistakes.
            static string Word(int i) => $"w{(char)('a' + i / 676)}{(char)('a' + i / 26 % 26)}{(char)('a' + i % 26)}n";
        }

        private PersonNameDatabase NewNames() => new(connection, Kind);

        private string DialectScript(string file) => Path.Combine(Kind == DatabaseKind.SqlServer ? "sqlserver" : "sqlite", file);

        private List<string> AllContents() => Contents.SelectMany(Rows).ToList();

        private List<string> Links(int personNameId) =>
            Rows($"""
                SELECT nw.NameType, nw.Position, w.Word FROM PersonNameToNameWord nw JOIN NameWord w ON w.NameWordId = nw.NameWordId
                WHERE nw.PersonNameId = {personNameId}
                """);

        private double TotalWeight(int personNameId) {
            using DbCommand command = connection.CreateCommand();
            command.CommandText = $"SELECT TotalWeight FROM PersonName WHERE PersonNameId = {personNameId}";
            return Convert.ToDouble(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        private int Count(string table) => int.Parse(Rows($"SELECT COUNT(*) FROM {table}").Single(), CultureInfo.InvariantCulture);

        // The rows as text, sorted.
        private List<string> Rows(string sql) => QueryWithParams(sql);

        private List<string> QueryWithParams(string sql, params (string Name, object? Value)[] parameters) {
            using DbCommand command = connection.CreateCommand();
            command.CommandText = sql;
            foreach ((string name, object? value) in parameters) {
                DbParameter parameter = command.CreateParameter();
                parameter.ParameterName = name;
                parameter.Value = value ?? DBNull.Value;
                command.Parameters.Add(parameter);
            }
            using DbDataReader reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read()) {
                rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i) switch {
                    double number => number.ToString("G15", CultureInfo.InvariantCulture),
                    bool flag => flag ? "1" : "0",
                    DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    object value => Convert.ToString(value, CultureInfo.InvariantCulture)
                })));
            }
            rows.Sort(StringComparer.Ordinal);
            return rows;
        }

        private void RunScript(string file) => Script.Run(connection, Script.Read(file));

        private void Execute(string sql) => Script.Run(connection, sql);

        // The two databases throw different exceptions, so wrap them in the same one.
        private static void Wrap(Action action) {
            try {
                action();
            } catch (DbException e) {
                throw new AggregateException(e);
            }
        }
    }

    [TestClass]
    public sealed class SqlitePersonNameDatabaseTest : PersonNameDatabaseTest {
        private string path = "";

        protected override DatabaseKind Kind => DatabaseKind.Sqlite;

        protected override DbConnection CreateDatabase() {
            path = Path.Combine(Path.GetTempPath(), $"SoftWxNames{Guid.NewGuid():N}.db");
            return OpenAnother();
        }

        protected override DbConnection OpenAnother() {
            var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            return connection;
        }

        protected override void DropDatabase() {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    /// <summary>Needs a SQL Server. See <see cref="SqlServerDatabase"/>.</summary>
    [TestClass]
    public sealed class SqlServerPersonNameDatabaseTest : PersonNameDatabaseTest {
        private SqlServerDatabase database = null!;

        protected override DatabaseKind Kind => DatabaseKind.SqlServer;

        protected override DbConnection CreateDatabase() {
            database = new SqlServerDatabase();
            return database.Open();
        }

        protected override DbConnection OpenAnother() => database.Open();

        protected override void DropDatabase() => database.Drop();
    }
}
