// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using SoftWx.Match.PersonSearch.Sqlite;

namespace SoftWx.Match.SearchVisualizer.Sqlite {
    // Adds the app's own queries to a SQLite search database.
    internal sealed class SqliteVisualizerDatabase(string dbPath) : SqliteSearchDatabase(dbPath), IVisualizerDatabase {
        public DatabaseSummary GetSummary() {
            return new DatabaseSummary(
                Count("SELECT COUNT(*) FROM Person"),
                Count("SELECT COUNT(*) FROM PersonName"),
                Count("SELECT COUNT(*) FROM NameWord"),
                Count("SELECT COUNT(*) FROM SimplifiedNameGroup WHERE Reviewed IS NOT NULL"));

            long Count(string sql) {
                using SqliteCommand cmd = CreateCommand(sql);
                return (long)cmd.ExecuteScalar()!;
            }
        }

        // O(log N) random Person lookup using MIN(PersonId)..MAX(PersonId) without ORDER BY RANDOM() table scans.
        // Note: rows immediately following deleted-ID gaps have slightly higher pick probability, acceptable for example use.
        public RandomPerson PickRandomPerson(Random random) {
            using SqliteCommand bounds = CreateCommand("SELECT MIN(PersonId), MAX(PersonId) FROM Person");
            int minId, maxId;
            using (SqliteDataReader r = bounds.ExecuteReader()) {
                if (!r.Read() || r.IsDBNull(0) || r.IsDBNull(1)) {
                    throw new InvalidOperationException("The database contains no Person rows.");
                }
                minId = r.GetInt32(0);
                maxId = r.GetInt32(1);
            }

            // Wrap around if nobody from the probed ID up has a birthdate.
            return FirstPersonFrom(random.Next(minId, maxId + 1))
                ?? FirstPersonFrom(minId)
                ?? throw new InvalidOperationException("The database contains no named people with a birthdate.");
        }

        private RandomPerson? FirstPersonFrom(int personId) {
            using SqliteCommand cmd = CreateCommand("""
                SELECT p.PersonId, p.Birthdate, pn.GivenNames, pn.FamilyNames
                FROM Person p
                JOIN PersonName pn ON pn.PersonId = p.PersonId
                WHERE p.PersonId >= @PersonId AND p.Birthdate IS NOT NULL
                ORDER BY p.PersonId ASC, pn.PersonNameId ASC
                LIMIT 1
                """,
                ("@PersonId", personId));
            using SqliteDataReader r = cmd.ExecuteReader();
            return r.Read()
                ? new RandomPerson(r.GetInt32(0), ParseDate(r.GetString(1)), r.GetString(2), r.GetString(3))
                : null;
        }

        public List<string> GetSpellingVariants(string simplified, string word, int limit) {
            var hits = new List<string>();
            using SqliteCommand cmd = CreateCommand("""
                SELECT Word
                FROM NameWord
                WHERE Simplified = @Simp
                  AND Word <> @Std
                  AND LENGTH(Word) >= 2
                ORDER BY Frequency DESC, NameWordId ASC
                LIMIT @Limit
                """,
                ("@Simp", simplified),
                ("@Std", word),
                ("@Limit", limit));
            using SqliteDataReader r = cmd.ExecuteReader();
            while (r.Read()) hits.Add(r.GetString(0));
            return hits;
        }

        public List<(string Word, string Reason)> GetGroupVariants(
            string simplified, string word, IReadOnlyCollection<string> groupReasons, int limit) {
            var hits = new List<(string Word, string Reason)>();
            using SqliteCommand cmd = CreateCommand("""
                SELECT DISTINCT nw.Word, l.Reason1
                FROM ReviewedSimplifiedNameGroupLink l
                JOIN NameWord nw ON nw.Simplified = l.TargetSimplified
                WHERE l.QuerySimplified = @Simp
                  AND l.Reason1 IN (SELECT value FROM json_each(@ReasonsJson))
                  AND (l.Reason2 IS NULL OR l.Reason2 IN (SELECT value FROM json_each(@ReasonsJson)))
                  AND nw.Word <> @Std
                  AND LENGTH(nw.Word) >= 2
                ORDER BY nw.Frequency DESC, nw.NameWordId ASC
                LIMIT @Limit
                """,
                ("@Simp", simplified),
                ("@Std", word),
                ("@ReasonsJson", ToJson(groupReasons)),
                ("@Limit", limit));
            using SqliteDataReader r = cmd.ExecuteReader();
            while (r.Read()) hits.Add((r.GetString(0), r.GetString(1)));
            return hits;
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

