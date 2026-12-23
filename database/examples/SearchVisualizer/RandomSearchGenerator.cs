// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using SoftWx.Match.NameDatabase;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    // A random person from the database and the mangled search made from them by RandomSearchGenerator.
    internal sealed record RandomSearchSample(
        int SourcePersonId,
        string OriginalGivenNames,
        string OriginalFamilyNames,
        DateOnly OriginalBirthdate,
        SearchQuery MangledQuery,
        IReadOnlyList<string> AppliedManglings) {
        // One line naming the source person and the manglings, shown above the results.
        public string Description {
            get {
                string dob = OriginalBirthdate.ToString(SearchConstants.IsoDateFormat, CultureInfo.InvariantCulture);
                string mangles = AppliedManglings.Count > 0 ? string.Join(", ", AppliedManglings) : "none";
                return $"Random from #{SourcePersonId} ('{OriginalGivenNames} | {OriginalFamilyNames}', {dob}) — {mangles}";
            }
        }
    }

    // Picks a random person from the database and applies one or more realistic data-entry manglings (missing or
    // added name word, spelling or nickname variant, typo, birthdate variant, partial or rare full field
    // transposition) for the Random Search button. The search always has a birthdate, so it's never name-only.
    internal static class RandomSearchGenerator {
        private const int DbVariantLimit = 12;
        private const string LabelAddedMiddleWord = "added middle word";
        private const string LabelDroppedWord = "dropped word";
        private const string LabelSwappedLetters = "swapped letters";
        private const string LabelDoubledLetter = "doubled letter";
        private const string LabelSpellingVariant = "spelling variant";

        private static readonly string[] ExtraMiddleWords = [
            "A.", "B.", "C.", "D.", "E.", "J.", "L.", "M.", "R.", "S.",
            "Marie", "Ann", "Lee", "Lynn", "Michael", "James", "David", "Rose", "Grace", "Ray"
        ];

        private enum NameMangleKind {
            WordCount = 0,
            SpellingOrNickname = 1,
            PartialTranspose = 2,
            FullTranspose = 3
        }

        // Picks a random person with a birthdate from the database and mangles their name and/or birthdate.
        public static RandomSearchSample Generate(IVisualizerDatabase database, SearchParameters parameters, Random? random = null) {
            ArgumentNullException.ThrowIfNull(parameters);
            random ??= Random.Shared;
            (int personId, DateOnly origDob, string origGiven, string origFamily) = database.PickRandomPerson(random);
            return MangleCore(
                personId,
                origGiven,
                origFamily,
                origDob,
                parameters,
                random,
                (word, rng) => TryLookupDatabaseVariant(database, word, parameters, rng));
        }

        // Avoids cancelling add+drop edits on one sample and guarantees output differs from the source person.
        private static RandomSearchSample MangleCore(
            int personId,
            string origGiven,
            string origFamily,
            DateOnly origDob,
            SearchParameters parameters,
            Random random,
            Func<string, Random, (string Variant, string Label)?>? dbVariantLookup) {
            string given = origGiven ?? "";
            string family = origFamily ?? "";
            DateOnly dob = origDob;
            var applied = new List<string>(4);

            // Mangle 65% name only, 25% name + DOB, 10% DOB only.
            double roll = random.NextDouble();
            bool mangleName = roll < 0.90;
            bool mangleDob = roll >= 0.65;

            if (mangleName) {
                int targetNameEdits = random.NextDouble() < 0.65 ? 1 : 2;
                ApplyNameMangles(ref given, ref family, targetNameEdits, random, dbVariantLookup, applied);
            }

            if (mangleDob && TryMangleBirthdate(origDob, parameters, random, out dob, out string? dobLabel)) {
                applied.Add(dobLabel);
            }

            // Strictly guarantee the returned query is never an exact match to the source record.
            if (IsExactMatch(origGiven ?? "", origFamily ?? "", origDob, given, family, dob)) {
                applied.Clear();
                if (TryApplySpellingOrTypo(given, family, random, dbVariantLookup, out string fbG1, out string fbF1, out string? fbLabel)) {
                    given = fbG1;
                    family = fbF1;
                    applied.Add(fbLabel);
                } else if (TryAddWord(given, random, out string fbAdded)) {
                    given = fbAdded;
                    applied.Add(LabelAddedMiddleWord);
                } else if (TryDropWord(given, family, random, out string fbDropG, out string fbDropF)) {
                    given = fbDropG;
                    family = fbDropF;
                    applied.Add(LabelDroppedWord);
                } else if (TryMangleBirthdate(origDob, parameters, random, out DateOnly newDob, out string? newDobLabel)) {
                    dob = newDob;
                    applied.Add(newDobLabel);
                } else {
                    // Last-resort guarantee for degenerate 1-char / symbol names with no DOB variants.
                    given = string.IsNullOrWhiteSpace(given) ? "A." : $"{given} A.";
                    applied.Add(LabelAddedMiddleWord);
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
                            applied.Add(spLabel);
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
                    label = LabelDroppedWord;
                    return true;
                }
            }
            if (canAdd && TryAddWord(given, random, out outGiven)) {
                label = LabelAddedMiddleWord;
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
            [NotNullWhen(true)] out string? label) {
            outGiven = given;
            outFamily = family;
            label = null;

            if (dbVariantLookup != null && random.NextDouble() < 0.65) {
                if (TryApplyDatabaseVariant(given, family, random, dbVariantLookup, out outGiven, out outFamily, out label)) {
                    return true;
                }
            }

            int typoRoll = random.Next(100);
            if (typoRoll < 50) {
                if (TrySwapAdjacentLetters(given, family, random, out outGiven, out outFamily)) {
                    label = LabelSwappedLetters;
                    return true;
                }
            } else if (typoRoll < 78) {
                if (TryDropInteriorLetter(given, family, random, out outGiven, out outFamily)) {
                    label = "dropped letter";
                    return true;
                }
            } else {
                if (TryDoubleInteriorLetter(given, family, random, out outGiven, out outFamily)) {
                    label = LabelDoubledLetter;
                    return true;
                }
            }

            if (TrySwapAdjacentLetters(given, family, random, out outGiven, out outFamily)) {
                label = LabelSwappedLetters;
                return true;
            }
            if (TryDoubleInteriorLetter(given, family, random, out outGiven, out outFamily)) {
                label = LabelDoubledLetter;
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
            [NotNullWhen(true)] out string? label) {
            outGiven = given;
            outFamily = family;
            label = null;

            string[] gWords = given.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] fWords = family.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            var candidates = new List<(bool IsGiven, int Index)>(gWords.Length + fWords.Length);
            for (int i = 0; i < gWords.Length; i++) {
                if (gWords[i].Length >= 3) candidates.Add((true, i));
            }
            for (int i = 0; i < fWords.Length; i++) {
                if (fWords[i].Length >= 3) candidates.Add((false, i));
            }
            if (candidates.Count == 0) return false;

            random.Shuffle(CollectionsMarshal.AsSpan(candidates));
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

        // Asks the database for real same-Simplified spelling variants and reviewed SimplifiedNameGroup variants.
        private static (string Variant, string Label)? TryLookupDatabaseVariant(
            IVisualizerDatabase database,
            string rawWord,
            SearchParameters parameters,
            Random random) {
            string std = PersonNameDatabase.Standardize(rawWord);
            if (std.Length < 3 || std.Contains(' ', StringComparison.Ordinal)) return null;
            string simp = PersonNameDatabase.SimplifiedKey(std);
            if (simp.Length < 2) return null;

            List<string> enabledReasons = parameters.GetEnabledGroupReasons();
            List<string> spellingHits = database.GetSpellingVariants(simp, std, DbVariantLimit);
            List<(string Word, string Reason)> groupHits = enabledReasons.Count > 0
                ? database.GetGroupVariants(simp, std, enabledReasons, DbVariantLimit)
                : [];

            if (groupHits.Count == 0 && spellingHits.Count == 0) return null;

            // Favor reviewed group variants when both exist so nicknames surface naturally.
            bool useGroup = groupHits.Count > 0 && (spellingHits.Count == 0 || random.NextDouble() < 0.65);
            if (useGroup) {
                (string word, string reason) = groupHits[random.Next(groupHits.Count)];
                return (word, FormatGroupReasonLabel(reason));
            }

            return (spellingHits[random.Next(spellingHits.Count)], LabelSpellingVariant);
        }

        private static string FormatGroupReasonLabel(string reason) => reason switch {
            SearchParameters.GroupReasonNickname => "nickname variant",
            SearchParameters.GroupReasonSpelling => LabelSpellingVariant,
            SearchParameters.GroupReasonAbbreviation => "abbreviation variant",
            SearchParameters.GroupReasonCultural => "cultural variant",
            _ => "group variant"
        };

        // Replaces the birthdate with one of its fuzzy variants; false if the parameters allow none.
        private static bool TryMangleBirthdate(
            DateOnly origDob,
            SearchParameters parameters,
            Random random,
            out DateOnly resultDob,
            [NotNullWhen(true)] out string? label) {
            var fuzzy = BirthdateVariants.GetVariants(origDob, parameters)
                .Where(v => v.Kind != BirthdateMatchKind.Exact)
                .ToList();
            if (fuzzy.Count > 0) {
                BirthdateVariant pick = fuzzy[random.Next(fuzzy.Count)];
                resultDob = pick.Date;
                label = DisplayText.BirthdateMatch(pick);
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
            DateOnly origDob,
            string given,
            string family,
            DateOnly dob) =>
            dob == origDob
            && string.Equals(origGiven.Trim(), given.Trim(), StringComparison.OrdinalIgnoreCase)
            && string.Equals(origFamily.Trim(), family.Trim(), StringComparison.OrdinalIgnoreCase);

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

        private delegate bool FieldEditAction(string field, Random random, out string result);

        // Applies a single-field character edit to GivenNames or FamilyNames (50/50 first choice, falling back to the other).
        private static bool TryEditEitherField(
            string given,
            string family,
            Random random,
            FieldEditAction editField,
            out string outGiven,
            out string outFamily) {
            outGiven = given;
            outFamily = family;
            if (random.Next(2) == 0) {
                return editField(given, random, out outGiven) || editField(family, random, out outFamily);
            }
            return editField(family, random, out outFamily) || editField(given, random, out outGiven);
        }

        private static bool TrySwapAdjacentLetters(string given, string family, Random random, out string outGiven, out string outFamily) =>
            TryEditEitherField(given, family, random, TrySwapInField, out outGiven, out outFamily);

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

        private static bool TryDropInteriorLetter(string given, string family, Random random, out string outGiven, out string outFamily) =>
            TryEditEitherField(given, family, random, TryDropLetterInField, out outGiven, out outFamily);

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

        private static bool TryDoubleInteriorLetter(string given, string family, Random random, out string outGiven, out string outFamily) =>
            TryEditEitherField(given, family, random, TryDoubleLetterInField, out outGiven, out outFamily);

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

        private static bool TryAddWord(string given, Random random, out string outGiven) {
            outGiven = given;
            string[] gWords = given.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (gWords.Length != 1) return false;
            string extra = ExtraMiddleWords[random.Next(ExtraMiddleWords.Length)];
            outGiven = $"{given} {extra}";
            return true;
        }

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
