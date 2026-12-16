// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Checks that sqlite/example.db is what the SQLite scripts build, so that the two can't drift apart.</summary>
    [TestClass]
    public sealed class ExampleDatabaseTest {
        [TestMethod]
        public void ExampleDbMatchesTheScripts() {
            string path = Path.Combine(Path.GetTempPath(), $"SoftWxExample{Guid.NewGuid():N}.db");
            try {
                List<string> built;
                using (var connection = Open(path, SqliteOpenMode.ReadWriteCreate)) {
                    foreach (string file in new[] { Path.Combine("sqlite", "schema.sql"), "lowweightwords.sql", Path.Combine("sqlite", "example.sql") }) {
                        Script.Run(connection, Script.Read(file));
                    }
                    built = Contents(connection);
                }
                using var example = Open(FindExampleDb(), SqliteOpenMode.ReadOnly);
                List<string> committed = Contents(example);
                CollectionAssert.AreEqual(built, committed,
                    "Rebuild sqlite/example.db from sqlite/schema.sql, lowweightwords.sql and sqlite/example.sql (see database/README.md).");
                CollectionAssert.Contains(committed, "PersonName|1|1|María de los Ángeles|Portillo-Gómez|maria delos angeles|portillo gomez|4.3|0");
            } finally {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void ExampleSearchQueryFindsCandidatePeople() {
            using var example = Open(FindExampleDb(), SqliteOpenMode.ReadOnly);
            const string SearchSql = """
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

            using SqliteCommand command = example.CreateCommand();
            command.CommandText = SearchSql;
            command.Parameters.AddWithValue("@Simplified", "mary".SimplifiedWord());
            command.Parameters.AddWithValue("@PhoneticCode", Amphone.Encode("mary"));
            using SqliteDataReader reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read()) {
                rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount)
                    .Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
            }
            CollectionAssert.AreEqual(new[] { "1|1985-03-12|1|maria delos angeles|portillo gomez|4.3" }, rows);
        }

        private static SqliteConnection Open(string path, SqliteOpenMode mode) {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
            connection.Open();
            return connection;
        }

        // The definitions of the tables, indexes, views and triggers, and the rows of every table, as text.
        private static List<string> Contents(SqliteConnection connection) {
            List<string> rows = Query(connection, "SELECT type, name, sql FROM sqlite_schema WHERE name NOT LIKE 'sqlite_%' ORDER BY type, name");
            foreach (string table in Query(connection, "SELECT name FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name")) {
                rows.AddRange(Query(connection, $"SELECT * FROM \"{table}\"").Order(StringComparer.Ordinal).Select(row => $"{table}|{row}"));
            }
            return rows;
        }

        private static List<string> Query(SqliteConnection connection, string sql) {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            using SqliteDataReader reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read()) {
                rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount)
                    .Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
            }
            return rows;
        }

        private static string FindExampleDb() {
            for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder != null; folder = folder.Parent) {
                string path = Path.Combine(folder.FullName, "database", "sqlite", "example.db");
                if (File.Exists(path)) return path;
            }
            throw new FileNotFoundException("database/sqlite/example.db was not found.");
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
