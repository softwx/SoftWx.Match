// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Selects a random person from the database and applies one or more realistic data-entry manglings
    /// (birthdate variant, letter swap, dropped/added word, full or partial field transposition) to drive ad-hoc
    /// testing in <c>SearchVisualizer</c>.</summary>
    public static class RandomSearchGenerator {
        private static readonly string[] ExtraMiddleWords = [
            "A.", "B.", "C.", "D.", "E.", "J.", "L.", "M.", "R.", "S.",
            "Marie", "Ann", "Lee", "Lynn", "Michael", "James", "David", "Rose", "Grace", "Ray"
        ];

        /// <summary>Picks a random person from <paramref name="dbPath"/> and applies one or more realistic manglings.</summary>
        /// <param name="dbPath">Path to the SQLite database.</param>
        /// <param name="parameters">Active search parameters (used for birthdate variant generation).</param>
        /// <param name="random">Optional random source for deterministic tests.</param>
        /// <returns>The mangled search sample along with its source person details.</returns>
        public static RandomSearchSample Generate(string dbPath, SearchParameters parameters, Random? random = null) {
            ArgumentNullException.ThrowIfNull(parameters);
            using SqliteConnection conn = CandidateBlocker.OpenReadOnly(dbPath);
            return Generate(conn, parameters, random);
        }

        /// <summary>Picks a random person from an open SQLite connection and applies one or more realistic manglings.</summary>
        internal static RandomSearchSample Generate(SqliteConnection conn, SearchParameters parameters, Random? random = null) {
            ArgumentNullException.ThrowIfNull(conn);
            ArgumentNullException.ThrowIfNull(parameters);
            random ??= Random.Shared;

            (int personId, DateOnly? origDob, string origGiven, string origFamily) = PickRandomPerson(conn, random);
            return Mangle(personId, origGiven, origFamily, origDob, parameters, random);
        }

        /// <summary>Applies one or more realistic manglings to a concrete person record (exposed for deterministic unit tests).</summary>
        public static RandomSearchSample Mangle(
            int personId,
            string origGiven,
            string origFamily,
            DateOnly? origDob,
            SearchParameters parameters,
            Random random) {
            ArgumentNullException.ThrowIfNull(parameters);
            ArgumentNullException.ThrowIfNull(random);

            string given = origGiven ?? "";
            string family = origFamily ?? "";
            DateOnly? dob = origDob;
            var applied = new List<string>(4);

            // Decide how many manglings to attempt (1..3, weighted toward 1-2).
            int targetMangles = random.NextDouble() switch {
                < 0.50 => 1,
                < 0.85 => 2,
                _ => 3
            };

            // Candidate mangling operations shuffled so combinations vary naturally.
            var ops = new List<int> { 0, 1, 2, 3, 4, 5 };
            random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ops));

            foreach (int op in ops) {
                if (applied.Count >= targetMangles) break;
                switch (op) {
                    case 0: // Birthdate variant (or occasional DOB omission to exercise Name-only blocking)
                        if (dob is DateOnly d) {
                            if (random.NextDouble() < 0.18) {
                                dob = null;
                                applied.Add("omitted DOB");
                            } else {
                                var fuzzy = BirthdateVariants.GetVariants(d, parameters)
                                    .Where(v => v.Kind != BirthdateMatchKind.Exact)
                                    .ToList();
                                if (fuzzy.Count > 0) {
                                    BirthdateVariant pick = fuzzy[random.Next(fuzzy.Count)];
                                    dob = pick.Date;
                                    applied.Add(pick.DisplayLabel);
                                }
                            }
                        }
                        break;

                    case 1: // Swap two adjacent distinct letters inside a word
                        if (TrySwapAdjacentLetters(given, family, random, out string swappedGiven, out string swappedFamily)) {
                            given = swappedGiven;
                            family = swappedFamily;
                            applied.Add("swapped letters");
                        }
                        break;

                    case 2: // Drop a word if multi-word (preferring middle word or second surname)
                        if (TryDropWord(given, family, random, out string droppedGiven, out string droppedFamily)) {
                            given = droppedGiven;
                            family = droppedFamily;
                            applied.Add("dropped word");
                        }
                        break;

                    case 3: // Add a middle name/initial if given name is single-word
                        if (TryAddWord(given, random, out string addedGiven)) {
                            given = addedGiven;
                            applied.Add("added middle word");
                        }
                        break;

                    case 4: // Move first word of a multi-word family name to the end of given names
                        if (TryPartialTranspose(given, family, out string ptGiven, out string ptFamily)) {
                            given = ptGiven;
                            family = ptFamily;
                            applied.Add("partial transpose");
                        }
                        break;

                    case 5: // Full given/family transposition
                        if (!string.IsNullOrWhiteSpace(given) && !string.IsNullOrWhiteSpace(family)) {
                            (given, family) = (family, given);
                            applied.Add("transposed given/family");
                        }
                        break;
                }
            }

            // Guarantee at least one mangling occurred if the original had usable data.
            if (applied.Count == 0 && origDob is DateOnly fallbackDob) {
                var fuzzy = BirthdateVariants.GetVariants(fallbackDob, parameters)
                    .Where(v => v.Kind != BirthdateMatchKind.Exact)
                    .ToList();
                if (fuzzy.Count > 0) {
                    BirthdateVariant pick = fuzzy[random.Next(fuzzy.Count)];
                    dob = pick.Date;
                    applied.Add(pick.DisplayLabel);
                }
            }
            if (applied.Count == 0 && TryAddWord(given, random, out string fallbackGiven)) {
                given = fallbackGiven;
                applied.Add("added middle word");
            }
            if (applied.Count == 0 && TrySwapAdjacentLetters(given, family, random, out string fbSwapG, out string fbSwapF)) {
                given = fbSwapG;
                family = fbSwapF;
                applied.Add("swapped letters");
            }

            return new RandomSearchSample(
                personId,
                origGiven ?? "",
                origFamily ?? "",
                origDob,
                new SearchQuery(given, family, dob),
                applied);
        }

        // O(log N) random Person lookup using MIN(PersonId)..MAX(PersonId) without ORDER BY RANDOM() table scans.
        // Note: rows immediately following deleted-ID gaps have slightly higher pick probability, acceptable for example use.
        private static (int PersonId, DateOnly? Birthdate, string GivenNames, string FamilyNames) PickRandomPerson(
            SqliteConnection conn,
            Random random) {
            using SqliteCommand bounds = conn.CreateCommand();
            bounds.CommandText = "SELECT MIN(PersonId), MAX(PersonId) FROM Person";
            int minId, maxId;
            using (SqliteDataReader r = bounds.ExecuteReader()) {
                if (!r.Read() || r.IsDBNull(0) || r.IsDBNull(1)) {
                    throw new InvalidOperationException("The database contains no Person rows.");
                }
                minId = r.GetInt32(0);
                maxId = r.GetInt32(1);
            }

            int probeId = random.Next(minId, maxId + 1);
            using SqliteCommand pick = conn.CreateCommand();
            pick.CommandText = """
                SELECT p.PersonId, p.Birthdate, pn.GivenNames, pn.FamilyNames
                FROM Person p
                JOIN PersonName pn ON pn.PersonId = p.PersonId
                WHERE p.PersonId >= @ProbeId
                ORDER BY p.PersonId ASC, pn.PersonNameId ASC
                LIMIT 1
                """;
            pick.Parameters.AddWithValue("@ProbeId", probeId);
            using (SqliteDataReader reader = pick.ExecuteReader()) {
                if (reader.Read()) return ReadPersonRow(reader);
            }

            // Wrap around if deleted IDs left a gap at the top end.
            pick.CommandText = """
                SELECT p.PersonId, p.Birthdate, pn.GivenNames, pn.FamilyNames
                FROM Person p
                JOIN PersonName pn ON pn.PersonId = p.PersonId
                ORDER BY p.PersonId ASC, pn.PersonNameId ASC
                LIMIT 1
                """;
            using SqliteDataReader fallback = pick.ExecuteReader();
            if (!fallback.Read()) {
                throw new InvalidOperationException("The database contains no PersonName rows.");
            }
            return ReadPersonRow(fallback);
        }

        // Reads a joined Person + PersonName row from PickRandomPerson.
        private static (int PersonId, DateOnly? Birthdate, string GivenNames, string FamilyNames) ReadPersonRow(SqliteDataReader reader) {
            int personId = reader.GetInt32(0);
            DateOnly? dob = reader.IsDBNull(1)
                ? null
                : DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            return (personId, dob, reader.GetString(2), reader.GetString(3));
        }

        // Attempts an adjacent distinct-letter transposition in either given or family name.
        private static bool TrySwapAdjacentLetters(string given, string family, Random random, out string outGiven, out string outFamily) {
            outGiven = given;
            outFamily = family;
            bool tryGivenFirst = random.Next(2) == 0;
            if (tryGivenFirst) {
                if (TrySwapInField(given, random, out outGiven)) return true;
                if (TrySwapInField(family, random, out outFamily)) return true;
            } else {
                if (TrySwapInField(family, random, out outFamily)) return true;
                if (TrySwapInField(given, random, out outGiven)) return true;
            }
            return false;
        }

        // Swaps two adjacent distinct letters inside a randomly chosen word of length >= 4.
        private static bool TrySwapInField(string field, Random random, out string result) {
            result = field;
            string[] words = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var eligible = new List<(int WordIdx, List<int> Pairs)>();
            for (int i = 0; i < words.Length; i++) {
                if (words[i].Length < 4) continue;
                var pairs = new List<int>();
                for (int j = 0; j < words[i].Length - 1; j++) {
                    if (char.IsLetter(words[i][j]) && char.IsLetter(words[i][j + 1])
                        && char.ToLowerInvariant(words[i][j]) != char.ToLowerInvariant(words[i][j + 1])) {
                        pairs.Add(j);
                    }
                }
                if (pairs.Count > 0) eligible.Add((i, pairs));
            }
            if (eligible.Count == 0) return false;
            (int wordIdx, List<int> chosenPairs) = eligible[random.Next(eligible.Count)];
            char[] chars = words[wordIdx].ToCharArray();
            int pos = chosenPairs[random.Next(chosenPairs.Count)];
            (chars[pos], chars[pos + 1]) = (chars[pos + 1], chars[pos]);
            words[wordIdx] = new string(chars);
            result = string.Join(' ', words);
            return true;
        }

        // Drops the last token of a multi-word given or family name.
        private static bool TryDropWord(string given, string family, Random random, out string outGiven, out string outFamily) {
            outGiven = given;
            outFamily = family;
            string[] gWords = given.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] fWords = family.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);

            if (gWords.Length >= 2 && (fWords.Length < 2 || random.Next(2) == 0)) {
                outGiven = string.Join(' ', gWords[..^1]);
                return true;
            }
            if (fWords.Length >= 2) {
                outFamily = string.Join(' ', fWords[..^1]);
                return true;
            }
            return false;
        }

        // Appends a realistic middle name or initial when GivenNames currently has a single word.
        private static bool TryAddWord(string given, Random random, out string outGiven) {
            outGiven = given;
            string[] gWords = given.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (gWords.Length != 1) return false;
            string extra = ExtraMiddleWords[random.Next(ExtraMiddleWords.Length)];
            outGiven = $"{given} {extra}";
            return true;
        }

        // Moves the first word of a multi-word family name to the end of GivenNames.
        private static bool TryPartialTranspose(string given, string family, out string outGiven, out string outFamily) {
            outGiven = given;
            outFamily = family;
            string[] fWords = family.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (fWords.Length < 2 || string.IsNullOrWhiteSpace(given)) return false;
            outGiven = $"{given} {fWords[0]}";
            outFamily = string.Join(' ', fWords[1..]);
            return true;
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

