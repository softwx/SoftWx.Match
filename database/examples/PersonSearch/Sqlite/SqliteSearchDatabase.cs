// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch.Sqlite {
    /// <summary>Searches a SQLite person-matching database, using the scripts in this folder (<c>Sqlite/*.sql</c>).</summary>
    /// <remarks>Lists are passed to the scripts as JSON text and read with SQLite's <c>json_each</c>, so the SQL never has
    /// to be built at run time. An instance has one connection, so it can't be used by two threads at once.</remarks>
    public class SqliteSearchDatabase : ISearchDatabase, IDisposable {
        /// <summary>Opens a database read-only for searching.</summary>
        /// <remarks>The connection is not pooled, so the file is released as soon as this instance is disposed. If the
        /// database lacks the helper views in <c>Sqlite/views.sql</c>, they are added as temporary views for this
        /// connection.</remarks>
        /// <param name="dbPath">The path of the database file.</param>
        /// <exception cref="ArgumentException"><paramref name="dbPath"/> is empty.</exception>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="InvalidOperationException">The file can't be opened, or its <c>DatabaseInfo</c> was built
        /// with other settings (see <see cref="PersonNameDatabase.ValidateDatabaseInfo"/>).</exception>
        public SqliteSearchDatabase(string dbPath) {
            if (string.IsNullOrWhiteSpace(dbPath)) {
                throw new ArgumentException("Database path must not be empty.", nameof(dbPath));
            }
            string fullPath = Path.GetFullPath(dbPath);
            if (!File.Exists(fullPath)) {
                throw new FileNotFoundException($"Database file not found: '{fullPath}'.", fullPath);
            }
            var conn = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            try {
                conn.Open();
            } catch (SqliteException ex) {
                conn.Dispose();
                throw new InvalidOperationException(
                    $"Could not open '{fullPath}' read-only ({ex.Message}). " +
                    "If a previous write was interrupted, ensure no leftover journal file is locking the database.", ex);
            }
            try {
                PersonNameDatabase.ValidateDatabaseInfo(conn);
                SearchSql.EnsureViewsAvailable(conn);
            } catch {
                conn.Dispose();
                throw;
            }
            Connection = conn;
        }

        /// <summary>Gets the open connection, for classes that add queries of their own.</summary>
        protected internal SqliteConnection Connection { get; }

        /// <summary>Closes the database.</summary>
        public void Dispose() {
            Connection.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <inheritdoc/>
        public Dictionary<string, NameWordRow> FindWords(IReadOnlyCollection<string> words) {
            ArgumentNullException.ThrowIfNull(words);
            var result = new Dictionary<string, NameWordRow>(StringComparer.Ordinal);
            if (words.Count == 0) return result;
            using SqliteCommand cmd = CreateCommand(SearchSql.FetchWordsByExactSql, ("@WordsJson", ToJson(words)));
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                string? phonetic = reader.IsDBNull(5) ? null : reader.GetString(5);
                var row = new NameWordRow(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetDouble(3), reader.GetInt32(4), phonetic);
                result[row.Word] = row;
            }
            return result;
        }

        /// <inheritdoc/>
        public ExpandedWords ExpandWords(
            IReadOnlyCollection<string> simplifiedKeys,
            IReadOnlyCollection<string> groupKeys,
            IReadOnlyCollection<string> groupReasons,
            IReadOnlyCollection<(string Code, string Simplified)> phoneticQueries) {
            ArgumentNullException.ThrowIfNull(simplifiedKeys);
            ArgumentNullException.ThrowIfNull(groupKeys);
            ArgumentNullException.ThrowIfNull(groupReasons);
            ArgumentNullException.ThrowIfNull(phoneticQueries);
            var bySimplified = new Dictionary<string, List<NameWordRow>>(StringComparer.Ordinal);
            var byGroupKey = new Dictionary<string, List<(NameWordRow Row, double GroupSim)>>(StringComparer.Ordinal);
            var byPhoneticQuery = new Dictionary<(string Code, string Simplified), List<NameWordRow>>();

            using SqliteCommand cmd = CreateCommand(SearchSql.ExpandNameWordsSql,
                ("@SimplifiedKeysJson", ToJson(simplifiedKeys)),
                ("@GroupQueryKeysJson", ToJson(groupKeys)),
                ("@ReasonsJson", ToJson(groupReasons)),
                ("@PhoneticPairsJson", ToJson(phoneticQueries)));
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                int sourceKind = reader.GetInt32(0);
                string queryKey = reader.GetString(1);
                double groupSim = reader.GetDouble(3);
                var row = new NameWordRow(reader.GetInt32(4), reader.GetString(5), reader.GetString(6), reader.GetDouble(7), reader.GetInt32(8));
                switch (sourceKind) {
                    case 2:
                        AddToList(bySimplified, queryKey, row);
                        break;
                    case 3:
                        AddToList(byGroupKey, queryKey, (row, groupSim));
                        break;
                    case 4:
                        AddToList(byPhoneticQuery, (reader.GetString(2), queryKey), row);
                        break;
                }
            }
            return new ExpandedWords(bySimplified, byGroupKey, byPhoneticQuery);
        }

        /// <inheritdoc/>
        public List<BirthdatePerson> FindPeopleByBirthdate(
            IReadOnlyCollection<DateOnly> birthdates,
            IReadOnlyCollection<int>? nameWordIds,
            DateOnly exactBirthdate) {
            ArgumentNullException.ThrowIfNull(birthdates);
            var people = new List<BirthdatePerson>();
            if (birthdates.Count == 0) return people;

            using SqliteCommand cmd = CreateCommand(SearchSql.BlockByBirthdateSql,
                ("@DatesJson", ToJson(birthdates.Select(FormatDate))),
                ("@ExactDate", FormatDate(exactBirthdate)),
                ("@MatchWordIdsJson", nameWordIds == null ? DBNull.Value : ToJson(nameWordIds)));
            using SqliteDataReader reader = cmd.ExecuteReader();
            // Rows arrive in (PersonId, PersonNameId) order, so a person's names are next to each other.
            while (reader.Read()) {
                int personId = reader.GetInt32(0);
                if (people.Count == 0 || people[^1].PersonId != personId) {
                    people.Add(new BirthdatePerson(personId, ParseDate(reader.GetString(1)), new List<CandidateName>(2)));
                }
                people[^1].Names.Add(ReadName(reader, 2));
            }
            return people;
        }

        /// <inheritdoc/>
        public List<NameMatchPerson> FindPeopleByNameWords(
            IReadOnlyCollection<NameWordMatch> wordMatches,
            IReadOnlyCollection<SplitWordMatch> splitMatches,
            int minSlots,
            double sameFieldBonus,
            int maxPeople) {
            ArgumentNullException.ThrowIfNull(wordMatches);
            ArgumentNullException.ThrowIfNull(splitMatches);
            // With one slot, a simpler and faster script gives the same results.
            using SqliteCommand cmd = CreateCommand(
                minSlots == 1 ? SearchSql.BlockByNameSingleSql : SearchSql.BlockByNameSql,
                ("@MatchWordsJson", ToJson(wordMatches)),
                ("@SplitPairsJson", ToJson(splitMatches)),
                ("@Tie", sameFieldBonus),
                ("@LimitPlusOne", maxPeople));
            if (minSlots > 1) cmd.Parameters.AddWithValue("@MinSlots", minSlots);

            var people = new List<NameMatchPerson>();
            using SqliteDataReader reader = cmd.ExecuteReader();
            // A person's names are next to each other, with the best one first.
            while (reader.Read()) {
                int personId = reader.GetInt32(0);
                if (people.Count == 0 || people[^1].PersonId != personId) {
                    people.Add(new NameMatchPerson(
                        personId,
                        reader.IsDBNull(1) ? null : ParseDate(reader.GetString(1)),
                        new List<CandidateName>(2),
                        reader.GetInt32(3),
                        (NameBlockingChannels)reader.GetInt32(4),
                        reader.GetInt32(5) != 0,
                        reader.GetDouble(6)));
                }
                people[^1].Names.Add(ReadName(reader, 7));
            }
            return people;
        }

        /// <inheritdoc/>
        public Dictionary<int, (List<NameWord> Given, List<NameWord> Family)> GetNameWords(IReadOnlyCollection<int> personNameIds) {
            ArgumentNullException.ThrowIfNull(personNameIds);
            var map = new Dictionary<int, (List<NameWord> Given, List<NameWord> Family)>(personNameIds.Count);
            if (personNameIds.Count == 0) return map;

            // Rows arrive in (PersonNameId, NameType, Position) order, so appending keeps each field's words in order.
            // Words are cached by NameWordId to skip decoding repeats.
            var wordCache = new Dictionary<int, NameWord>(256);
            using SqliteCommand cmd = CreateCommand(SearchSql.FetchCandidateWordsSql, ("@PersonNameIdsJson", ToJson(personNameIds)));
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                int personNameId = reader.GetInt32(0);
                var nameType = (NameType)reader.GetInt32(1);
                int nameWordId = reader.GetInt32(3);
                if (!wordCache.TryGetValue(nameWordId, out NameWord word)) {
                    word = new NameWord(
                        reader.GetString(4),
                        reader.GetString(5),
                        reader.IsDBNull(6) ? null : reader.GetString(6),
                        reader.GetDouble(7));
                    wordCache[nameWordId] = word;
                }
                if (!map.TryGetValue(personNameId, out var fields)) {
                    fields = (new List<NameWord>(3), new List<NameWord>(2));
                    map[personNameId] = fields;
                }
                (nameType == NameType.Given ? fields.Given : fields.Family).Add(word);
            }
            return map;
        }

        /// <inheritdoc/>
        public Dictionary<(string QuerySimplified, string CandidateSimplified), GroupLink> GetGroupLinks(
            IReadOnlyCollection<string> querySimplifiedKeys,
            IReadOnlyCollection<string> groupReasons) {
            ArgumentNullException.ThrowIfNull(querySimplifiedKeys);
            ArgumentNullException.ThrowIfNull(groupReasons);
            var map = new Dictionary<(string QuerySimplified, string CandidateSimplified), GroupLink>();
            if (querySimplifiedKeys.Count == 0 || groupReasons.Count == 0) return map;

            using SqliteCommand cmd = CreateCommand(SearchSql.FetchGroupLinksSql,
                ("@QueryKeysJson", ToJson(querySimplifiedKeys)),
                ("@ReasonsJson", ToJson(groupReasons)));
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                map[(reader.GetString(0), reader.GetString(1))] = new GroupLink(reader.GetDouble(2), reader.GetString(3));
            }
            return map;
        }

        /// <summary>Creates a command with its parameters, ready to run.</summary>
        /// <param name="sql">The SQL text, which must be constant; pass all values as parameters.</param>
        /// <param name="parameters">The parameter names and values.</param>
        /// <returns>The command, which the caller disposes.</returns>
        protected SqliteCommand CreateCommand(string sql, params ReadOnlySpan<(string Name, object Value)> parameters) {
            SqliteCommand cmd = Connection.CreateCommand();
            cmd.CommandText = sql;
            foreach ((string name, object value) in parameters) {
                cmd.Parameters.AddWithValue(name, value);
            }
            return cmd;
        }

        /// <summary>Parses a date stored in a <c>Birthdate</c> column.</summary>
        /// <param name="text">The date as <c>YYYY-MM-DD</c>.</param>
        /// <returns>The date.</returns>
        protected static DateOnly ParseDate(string text) =>
            DateOnly.ParseExact(text, SearchConstants.IsoDateFormat, CultureInfo.InvariantCulture);

        private static string FormatDate(DateOnly date) =>
            date.ToString(SearchConstants.IsoDateFormat, CultureInfo.InvariantCulture);

        /// <summary>Writes strings as a JSON array, to pass a list as one parameter.</summary>
        /// <param name="values">The strings.</param>
        /// <returns>The JSON text.</returns>
        protected static string ToJson(IEnumerable<string> values) =>
            ToJson(values, static (writer, value) => writer.WriteStringValue(value));

        private static string ToJson(IEnumerable<int> values) =>
            ToJson(values, static (writer, value) => writer.WriteNumberValue(value));

        private static string ToJson(IEnumerable<(string Code, string Simplified)> phoneticQueries) =>
            ToJson(phoneticQueries, static (writer, query) => {
                writer.WriteStartObject();
                writer.WriteString("code", query.Code);
                writer.WriteString("key", query.Simplified);
                writer.WriteEndObject();
            });

        private static string ToJson(IEnumerable<NameWordMatch> matches) => ToJson(matches, static (writer, match) => {
            writer.WriteStartObject();
            writer.WriteNumber("id", match.NameWordId);
            writer.WriteNumber("slot", match.SlotId);
            writer.WriteNumber("mask", (int)match.Channels);
            writer.WriteNumber("weight", match.Weight);
            writer.WriteNumber("type", (int)match.QueryNameType);
            writer.WriteNumber("rare", match.IsRareSlot ? 1 : 0);
            writer.WriteNumber("fullFused", match.IsFullFused ? 1 : 0);
            writer.WriteEndObject();
        });

        private static string ToJson(IEnumerable<SplitWordMatch> matches) => ToJson(matches, static (writer, match) => {
            writer.WriteStartObject();
            writer.WriteNumber("left", match.LeftWordId);
            writer.WriteNumber("right", match.RightWordId);
            writer.WriteNumber("slot", match.SlotId);
            writer.WriteNumber("weight", match.Weight);
            writer.WriteNumber("type", (int)match.QueryNameType);
            writer.WriteEndObject();
        });

        // Writes a JSON array directly instead of with JsonSerializer, which needs reflection and so breaks when trimmed.
        private static string ToJson<T>(IEnumerable<T> items, Action<Utf8JsonWriter, T> writeItem) {
            var buffer = new ArrayBufferWriter<byte>(256);
            using (var writer = new Utf8JsonWriter(buffer)) {
                writer.WriteStartArray();
                foreach (T item in items) writeItem(writer, item);
                writer.WriteEndArray();
            }
            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }

        // Reads the PersonName columns that both blocking scripts return together, starting at the given column.
        private static CandidateName ReadName(SqliteDataReader reader, int firstColumn) => new(
            reader.GetInt32(firstColumn),
            reader.GetString(firstColumn + 1),
            reader.GetString(firstColumn + 2),
            reader.GetString(firstColumn + 3),
            reader.GetString(firstColumn + 4),
            reader.GetDouble(firstColumn + 5));

        private static void AddToList<TKey, T>(Dictionary<TKey, List<T>> map, TKey key, T value) where TKey : notnull {
            if (!map.TryGetValue(key, out List<T>? list)) {
                list = [];
                map[key] = list;
            }
            list.Add(value);
        }
    }
}
/*
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
*/

