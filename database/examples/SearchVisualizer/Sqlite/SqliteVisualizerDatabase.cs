// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using SoftWx.Match.PersonSearch;
using SoftWx.Match.PersonSearch.Sqlite;

namespace SoftWx.Match.SearchVisualizer.Sqlite {
    // Adds the app's own queries to a SQLite search database.
    internal sealed class SqliteVisualizerDatabase(string dbPath, int? peopleCount)
        : SqliteSearchDatabase(dbPath, peopleCount), IVisualizerDatabase {
        public DatabaseSummary GetSummary() {
            return new DatabaseSummary(
                CountPeople(),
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
            // Separate subqueries, because SQLite reads the whole table to get both in one.
            using SqliteCommand bounds = CreateCommand(
                "SELECT (SELECT MIN(PersonId) FROM Person), (SELECT MAX(PersonId) FROM Person)");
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

        // Sorts by pn.PersonId, not p.PersonId, so that SQLite can stop at the first row instead of sorting everyone after it.
        private RandomPerson? FirstPersonFrom(int personId) {
            using SqliteCommand cmd = CreateCommand("""
                SELECT p.PersonId, p.Birthdate, pn.GivenNames, pn.FamilyNames
                FROM Person p
                JOIN PersonName pn ON pn.PersonId = p.PersonId
                WHERE p.PersonId >= @PersonId AND p.Birthdate IS NOT NULL
                ORDER BY pn.PersonId ASC, pn.PersonNameId ASC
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
                  AND LENGTH(Word) >= @MinLength
                ORDER BY Frequency DESC, NameWordId ASC
                LIMIT @Limit
                """,
                ("@Simp", simplified),
                ("@Std", word),
                ("@MinLength", WordMatchingRules.MinSimplifiedWordLength),
                ("@Limit", limit));
            using SqliteDataReader r = cmd.ExecuteReader();
            while (r.Read()) hits.Add(r.GetString(0));
            return hits;
        }

        public List<(string Word, string Reason)> GetGroupVariants(
            string simplified, string word, IReadOnlyCollection<string> groupReasons, int limit) {
            var hits = new List<(string Word, string Reason)>();
            Dictionary<(string QuerySimplified, string CandidateSimplified), GroupLink> links = GetGroupLinks([simplified], groupReasons);
            if (links.Count == 0) return hits;

            using SqliteCommand cmd = CreateCommand("""
                SELECT Word, Simplified
                FROM NameWord
                WHERE Simplified IN (SELECT value FROM json_each(@LinkedJson))
                  AND Word <> @Std
                  AND LENGTH(Word) >= 2
                ORDER BY Frequency DESC, NameWordId ASC
                LIMIT @Limit
                """,
                ("@LinkedJson", ToJson(links.Keys.Select(link => link.CandidateSimplified))),
                ("@Std", word),
                ("@Limit", limit));
            using SqliteDataReader r = cmd.ExecuteReader();
            while (r.Read()) hits.Add((r.GetString(0), links[(simplified, r.GetString(1))].Reason));
            return hits;
        }
    }
}
