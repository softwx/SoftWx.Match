// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Selects a random person from the database and applies one or more realistic data-entry manglings
    /// (missing/added name word, spelling/nickname variant or typo, birthdate variant, partial or rare full
    /// field transposition) to drive ad-hoc testing in <c>SearchVisualizer</c>.</summary>
    public static class RandomSearchGenerator {
        private static readonly string[] ExtraMiddleWords = [
            "A.", "B.", "C.", "D.", "E.", "J.", "L.", "M.", "R.", "S.",
            "Marie", "Ann", "Lee", "Lynn", "Michael", "James", "David", "Rose", "Grace", "Ray"
        ];

        // Weighted name-mangling categories (missing/added word most common, then spelling/nickname/typo, rare full swap).
        private enum NameMangleKind {
            WordCount = 0,
            SpellingOrNickname = 1,
            PartialTranspose = 2,
            FullTranspose = 3
        }

        /// <summary>Picks a random person from <paramref name="dbPath"/> and applies one or more realistic manglings.</summary>
        /// <param name="dbPath">Path to the SQLite database.</param>
        /// <param name="parameters">Active search parameters (used for birthdate variant generation and group reasons).</param>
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

            SearchSql.EnsureViewsAvailable(conn);
            (int personId, DateOnly? origDob, string origGiven, string origFamily) = PickRandomPerson(conn, random);
            return MangleCore(
                personId,
                origGiven,
                origFamily,
                origDob,
                parameters,
                random,
                (word, rng) => TryLookupDatabaseVariant(conn, word, parameters, rng));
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
            return MangleCore(personId, origGiven, origFamily, origDob, parameters, random, dbVariantLookup: null);
        }

        // Weighted mangling pipeline: favors name mangling over birthdate mangling, never runs cancelling add+drop
        // edits on the same sample, and guarantees the output differs from the source person.
        private static RandomSearchSample MangleCore(
            int personId,
            string origGiven,
            string origFamily,
            DateOnly? origDob,
            SearchParameters parameters,
            Random random,
            Func<string, Random, (string Variant, string Label)?>? dbVariantLookup) {
            string given = origGiven ?? "";
            string family = origFamily ?? "";
            DateOnly? dob = origDob;
            var applied = new List<string>(4);

            // Name mangling is much more common than birthdate mangling (~90% name, ~35% birthdate when DOB exists).
            bool mangleName;
            bool mangleDob;
            if (origDob.HasValue) {
                double roll = random.NextDouble();
                if (roll < 0.65) {
                    mangleName = true;
                    mangleDob = false;
                } else if (roll < 0.90) {
                    mangleName = true;
                    mangleDob = true;
                } else {
                    mangleName = false;
                    mangleDob = true;
                }
            } else {
                mangleName = true;
                mangleDob = false;
            }

            if (mangleName) {
                // Usually 1 name edit (~65%), occasionally 2 distinct non-cancelling edits (~35%).
                int targetNameEdits = random.NextDouble() < 0.65 ? 1 : 2;
                ApplyNameMangles(ref given, ref family, targetNameEdits, random, dbVariantLookup, applied);
            }

            if (mangleDob && dob is DateOnly d) {
                TryMangleBirthdate(d, parameters, random, out dob, out string? dobLabel);
                if (dobLabel != null) applied.Add(dobLabel);
            }

            // Strictly guarantee the returned query is never an exact match to the source record.
            if (IsExactMatch(origGiven ?? "", origFamily ?? "", origDob, given, family, dob)) {
                applied.Clear();
                if (TryApplySpellingOrTypo(given, family, random, dbVariantLookup, out string fbG1, out string fbF1, out string? fbLabel)) {
                    given = fbG1;
                    family = fbF1;
                    applied.Add(fbLabel!);
                } else if (TryAddWord(given, random, out string fbAdded)) {
                    given = fbAdded;
                    applied.Add("added middle word");
                } else if (TryDropWord(given, family, random, out string fbDropG, out string fbDropF)) {
                    given = fbDropG;
                    family = fbDropF;
                    applied.Add("dropped word");
                } else if (origDob is DateOnly fbDob && TryMangleBirthdate(fbDob, parameters, random, out DateOnly? newDob, out string? newDobLabel) && newDobLabel != null) {
                    dob = newDob;
                    applied.Add(newDobLabel);
                } else {
                    // Last-resort guarantee for degenerate 1-char / symbol names with no DOB.
                    given = string.IsNullOrWhiteSpace(given) ? "A." : $"{given} A.";
                    applied.Add("added middle word");
                }
            }

            return new RandomSearchSample(
                personId,
                origGiven ?? "",
                origFamily ?? "",
                origDob,
                new SearchQuery(given, family, dob),
                applied);
        }

        // Draws up to targetEdits distinct name-mangling categories using weighted sampling without replacement.
        private static void ApplyNameMangles(
            ref string given,
            ref string family,
            int targetEdits,
            Random random,
            Func<string, Random, (string Variant, string Label)?>? dbVariantLookup,
            List<string> applied) {
            var pool = new List<(NameMangleKind Kind, int Weight)> {
                (NameMangleKind.WordCount, 45),
                (NameMangleKind.SpellingOrNickname, 40),
                (NameMangleKind.PartialTranspose, 10),
                (NameMangleKind.FullTranspose, 5)
            };

            int nameEdits = 0;
            while (nameEdits < targetEdits && pool.Count > 0) {
                int idx = PickWeightedIndex(pool, random);
                NameMangleKind kind = pool[idx].Kind;
                pool.RemoveAt(idx);

                switch (kind) {
                    case NameMangleKind.WordCount:
                        if (TryApplyWordCountEdit(given, family, random, out string wcGiven, out string wcFamily, out string wcLabel)) {
                            given = wcGiven;
                            family = wcFamily;
                            applied.Add(wcLabel);
                            nameEdits++;
                        }
                        break;

                    case NameMangleKind.SpellingOrNickname:
                        if (TryApplySpellingOrTypo(given, family, random, dbVariantLookup, out string spGiven, out string spFamily, out string? spLabel)) {
                            given = spGiven;
                            family = spFamily;
                            applied.Add(spLabel!);
                            nameEdits++;
                        }
                        break;

                    case NameMangleKind.PartialTranspose:
                        if (TryPartialTranspose(given, family, out string ptGiven, out string ptFamily)) {
                            given = ptGiven;
                            family = ptFamily;
                            applied.Add("partial transpose");
                            nameEdits++;
                        }
                        break;

                    case NameMangleKind.FullTranspose:
                        if (!string.IsNullOrWhiteSpace(given)
                            && !string.IsNullOrWhiteSpace(family)
                            && !string.Equals(given.Trim(), family.Trim(), StringComparison.OrdinalIgnoreCase)) {
                            (given, family) = (family, given);
                            applied.Add("transposed given/family");
                            nameEdits++;
                        }
                        break;
                }
            }
        }

        // Picks an index from a weighted list proportionally to each entry's positive weight.
        private static int PickWeightedIndex(List<(NameMangleKind Kind, int Weight)> pool, Random random) {
            int total = 0;
            for (int i = 0; i < pool.Count; i++) total += pool[i].Weight;
            int roll = random.Next(total);
            int acc = 0;
            for (int i = 0; i < pool.Count; i++) {
                acc += pool[i].Weight;
                if (roll < acc) return i;
            }
            return pool.Count - 1;
        }

        // Mutually exclusive missing-or-added word edit so add+drop can never cancel out in the same search.
        private static bool TryApplyWordCountEdit(
            string given,
            string family,
            Random random,
            out string outGiven,
            out string outFamily,
            out string label) {
            outGiven = given;
            outFamily = family;
            label = "";

            string[] gWords = given.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] fWords = family.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            bool canDrop = gWords.Length >= 2 || fWords.Length >= 2;
            bool canAdd = gWords.Length == 1;

            if (canDrop && (!canAdd || random.NextDouble() < 0.70)) {
                if (TryDropWord(given, family, random, out outGiven, out outFamily)) {
                    label = "dropped word";
                    return true;
                }
            }
            if (canAdd && TryAddWord(given, random, out outGiven)) {
                label = "added middle word";
                return true;
            }
            return false;
        }

        // Applies a database-backed spelling/nickname variant (when available) or a realistic character typo.
        private static bool TryApplySpellingOrTypo(
            string given,
            string family,
            Random random,
            Func<string, Random, (string Variant, string Label)?>? dbVariantLookup,
            out string outGiven,
            out string outFamily,
            out string? label) {
            outGiven = given;
            outFamily = family;
            label = null;

            // Prefer real DB spelling/nickname variants ~65% of the time when connected to a database.
            if (dbVariantLookup != null && random.NextDouble() < 0.65) {
                if (TryApplyDatabaseVariant(given, family, random, dbVariantLookup, out outGiven, out outFamily, out label)) {
                    return true;
                }
            }

            // Realistic character-level spelling typo (adjacent swap, dropped letter, or doubled letter).
            int typoRoll = random.Next(100);
            if (typoRoll < 50) {
                if (TrySwapAdjacentLetters(given, family, random, out outGiven, out outFamily)) {
                    label = "swapped letters";
                    return true;
                }
            } else if (typoRoll < 78) {
                if (TryDropInteriorLetter(given, family, random, out outGiven, out outFamily)) {
                    label = "dropped letter";
                    return true;
                }
            } else {
                if (TryDoubleInteriorLetter(given, family, random, out outGiven, out outFamily)) {
                    label = "doubled letter";
                    return true;
                }
            }

            // Fallback chain across typo variants and DB variant lookup if the first pick wasn't eligible.
            if (TrySwapAdjacentLetters(given, family, random, out outGiven, out outFamily)) {
                label = "swapped letters";
                return true;
            }
            if (TryDoubleInteriorLetter(given, family, random, out outGiven, out outFamily)) {
                label = "doubled letter";
                return true;
            }
            if (dbVariantLookup != null
                && TryApplyDatabaseVariant(given, family, random, dbVariantLookup, out outGiven, out outFamily, out label)) {
                return true;
            }
            return false;
        }

        // Replaces one eligible word in GivenNames or FamilyNames with a real DB spelling or reviewed-group variant.
        private static bool TryApplyDatabaseVariant(
            string given,
            string family,
            Random random,
            Func<string, Random, (string Variant, string Label)?> dbVariantLookup,
            out string outGiven,
            out string outFamily,
            out string? label) {
            outGiven = given;
            outFamily = family;
            label = null;

            string[] gWords = given.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] fWords = family.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // Collect eligible word positions (preferring given names slightly since nicknames live there).
            var candidates = new List<(bool IsGiven, int Index)>(gWords.Length + fWords.Length);
            for (int i = 0; i < gWords.Length; i++) {
                if (gWords[i].Length >= 3) candidates.Add((true, i));
            }
            for (int i = 0; i < fWords.Length; i++) {
                if (fWords[i].Length >= 3) candidates.Add((false, i));
            }
            if (candidates.Count == 0) return false;

            random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(candidates));
            foreach ((bool isGiven, int idx) in candidates) {
                string[] arr = isGiven ? gWords : fWords;
                string original = arr[idx];
                (string Variant, string Label)? hit = dbVariantLookup(original, random);
                if (hit is not { } found) continue;
                string cased = MatchCasing(original, found.Variant);
                if (string.Equals(cased, original, StringComparison.OrdinalIgnoreCase)) continue;

                arr[idx] = cased;
                if (isGiven) outGiven = string.Join(' ', arr);
                else outFamily = string.Join(' ', arr);
                label = found.Label;
                return true;
            }
            return false;
        }

        // Queries the open database for real same-Simplified spelling variants and reviewed SimplifiedNameGroup variants.
        private static (string Variant, string Label)? TryLookupDatabaseVariant(
            SqliteConnection conn,
            string rawWord,
            SearchParameters parameters,
            Random random) {
            string std = PersonNameDatabase.Standardize(rawWord);
            if (std.Length < 3 || std.Contains(' ', StringComparison.Ordinal)) return null;
            string simp = PersonNameDatabase.SimplifiedKey(std);
            if (simp.Length < 2) return null;

            List<string> enabledReasons = parameters.GetEnabledGroupReasons();
            var groupHits = new List<(string Word, string Reason)>();
            var spellingHits = new List<string>();

            using (SqliteCommand cmd = conn.CreateCommand()) {
                cmd.CommandText = """
                    SELECT Word
                    FROM NameWord
                    WHERE Simplified = @Simp
                      AND Word <> @Std
                      AND LENGTH(Word) >= 2
                    ORDER BY Frequency DESC, NameWordId ASC
                    LIMIT 12
                    """;
                cmd.Parameters.AddWithValue("@Simp", simp);
                cmd.Parameters.AddWithValue("@Std", std);
                using SqliteDataReader r = cmd.ExecuteReader();
                while (r.Read()) spellingHits.Add(r.GetString(0));
            }

            if (enabledReasons.Count > 0) {
                string reasonsJson = SerializeStringArray(enabledReasons);
                using SqliteCommand cmd = conn.CreateCommand();
                cmd.CommandText = """
                    SELECT DISTINCT nw.Word, l.Reason1
                    FROM ReviewedSimplifiedNameGroupLink l
                    JOIN NameWord nw ON nw.Simplified = l.TargetSimplified
                    WHERE l.QuerySimplified = @Simp
                      AND l.Reason1 IN (SELECT value FROM json_each(@ReasonsJson))
                      AND (l.Reason2 IS NULL OR l.Reason2 IN (SELECT value FROM json_each(@ReasonsJson)))
                      AND nw.Word <> @Std
                      AND LENGTH(nw.Word) >= 2
                    ORDER BY nw.Frequency DESC, nw.NameWordId ASC
                    LIMIT 12
                    """;
                cmd.Parameters.AddWithValue("@Simp", simp);
                cmd.Parameters.AddWithValue("@Std", std);
                cmd.Parameters.AddWithValue("@ReasonsJson", reasonsJson);
                using SqliteDataReader r = cmd.ExecuteReader();
                while (r.Read()) groupHits.Add((r.GetString(0), r.GetString(1)));
            }

            if (groupHits.Count == 0 && spellingHits.Count == 0) return null;

            // Favor reviewed group (nickname/spelling/cultural) variants when both exist so nicknames surface naturally.
            bool useGroup = groupHits.Count > 0 && (spellingHits.Count == 0 || random.NextDouble() < 0.65);
            if (useGroup) {
                (string word, string reason) = groupHits[random.Next(groupHits.Count)];
                string label = reason switch {
                    "Nickname" => "nickname variant",
                    "Spelling" => "spelling variant",
                    "Abbreviation" => "abbreviation variant",
                    "Cultural" => "cultural variant",
                    _ => "group variant"
                };
                return (word, label);
            }

            return (spellingHits[random.Next(spellingHits.Count)], "spelling variant");
        }

        // Applies a fuzzy birthdate variant (80%) or omits the birthdate (20%) to exercise Name-only blocking.
        private static bool TryMangleBirthdate(
            DateOnly origDob,
            SearchParameters parameters,
            Random random,
            out DateOnly? resultDob,
            out string? label) {
            if (random.NextDouble() < 0.20) {
                resultDob = null;
                label = "omitted DOB";
                return true;
            }
            var fuzzy = BirthdateVariants.GetVariants(origDob, parameters)
                .Where(v => v.Kind != BirthdateMatchKind.Exact)
                .ToList();
            if (fuzzy.Count > 0) {
                BirthdateVariant pick = fuzzy[random.Next(fuzzy.Count)];
                resultDob = pick.Date;
                label = pick.DisplayLabel;
                return true;
            }
            resultDob = origDob;
            label = null;
            return false;
        }

        // Returns true if the mangled query is unchanged from the source record (case-insensitive on name text).
        private static bool IsExactMatch(
            string origGiven,
            string origFamily,
            DateOnly? origDob,
            string given,
            string family,
            DateOnly? dob) =>
            dob == origDob
            && string.Equals(origGiven.Trim(), given.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(origFamily.Trim(), family.Trim(), StringComparison.OrdinalIgnoreCase);

        // Serializes a list of strings to a JSON array without reflection (trim-safe).
        private static string SerializeStringArray(List<string> values) {
            var buffer = new ArrayBufferWriter<byte>(64);
            using (var writer = new Utf8JsonWriter(buffer)) {
                writer.WriteStartArray();
                for (int i = 0; i < values.Count; i++) writer.WriteStringValue(values[i]);
                writer.WriteEndArray();
            }
            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }

        // Formats a lowercase database word to match the original word's casing (Title Case or ALL CAPS).
        private static string MatchCasing(string original, string replacement) {
            if (string.IsNullOrEmpty(replacement)) return replacement;
            if (original.Length > 1 && original.All(c => !char.IsLetter(c) || char.IsUpper(c))) {
                return replacement.ToUpperInvariant();
            }
            if (original.Length > 0 && char.IsUpper(original[0])) {
                return char.ToUpperInvariant(replacement[0]) + replacement[1..];
            }
            return replacement;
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
            if (random.Next(2) == 0) {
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

        // Drops one interior letter from a word of length >= 5 (simulating a missed keystroke).
        private static bool TryDropInteriorLetter(string given, string family, Random random, out string outGiven, out string outFamily) {
            outGiven = given;
            outFamily = family;
            if (random.Next(2) == 0) {
                if (TryDropLetterInField(given, random, out outGiven)) return true;
                if (TryDropLetterInField(family, random, out outFamily)) return true;
            } else {
                if (TryDropLetterInField(family, random, out outFamily)) return true;
                if (TryDropLetterInField(given, random, out outGiven)) return true;
            }
            return false;
        }

        // Removes a random interior letter (index 1..Length-2) from a word of length >= 5.
        private static bool TryDropLetterInField(string field, Random random, out string result) {
            result = field;
            string[] words = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var eligible = new List<(int WordIdx, List<int> Positions)>();
            for (int i = 0; i < words.Length; i++) {
                if (words[i].Length < 5) continue;
                var positions = new List<int>();
                for (int j = 1; j < words[i].Length - 1; j++) {
                    if (char.IsLetter(words[i][j])) positions.Add(j);
                }
                if (positions.Count > 0) eligible.Add((i, positions));
            }
            if (eligible.Count == 0) return false;
            (int wordIdx, List<int> posList) = eligible[random.Next(eligible.Count)];
            int pos = posList[random.Next(posList.Count)];
            words[wordIdx] = words[wordIdx].Remove(pos, 1);
            result = string.Join(' ', words);
            return true;
        }

        // Doubles one interior letter in a word of length >= 4 (simulating a common spelling/typing slip).
        private static bool TryDoubleInteriorLetter(string given, string family, Random random, out string outGiven, out string outFamily) {
            outGiven = given;
            outFamily = family;
            if (random.Next(2) == 0) {
                if (TryDoubleLetterInField(given, random, out outGiven)) return true;
                if (TryDoubleLetterInField(family, random, out outFamily)) return true;
            } else {
                if (TryDoubleLetterInField(family, random, out outFamily)) return true;
                if (TryDoubleLetterInField(given, random, out outGiven)) return true;
            }
            return false;
        }

        // Duplicates a random interior letter in a word of length >= 4.
        private static bool TryDoubleLetterInField(string field, Random random, out string result) {
            result = field;
            string[] words = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var eligible = new List<(int WordIdx, List<int> Positions)>();
            for (int i = 0; i < words.Length; i++) {
                if (words[i].Length < 4) continue;
                var positions = new List<int>();
                for (int j = 1; j < words[i].Length - 1; j++) {
                    if (char.IsLetter(words[i][j])) positions.Add(j);
                }
                if (positions.Count > 0) eligible.Add((i, positions));
            }
            if (eligible.Count == 0) return false;
            (int wordIdx, List<int> posList) = eligible[random.Next(eligible.Count)];
            int pos = posList[random.Next(posList.Count)];
            words[wordIdx] = words[wordIdx].Insert(pos, words[wordIdx][pos].ToString());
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
