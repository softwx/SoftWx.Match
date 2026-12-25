// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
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

    // Picks a random person from the database and applies one or more realistic data-entry manglings for the Random
    // Search button. The most common are a different spelling, nickname or typo, and a missing or added name word, then a
    // birthdate variant. Now and then words of the name are in the wrong place, or an o is a 0. The search always has a
    // birthdate, so it's never name-only.
    internal static class RandomSearchGenerator {
        private const int DbVariantLimit = 12;

        // What is mangled: the name, the birthdate, or both.
        private const double NameOnlyChance = 0.65;
        private const double BirthdateOnlyChance = 0.10;

        private const double SecondNameErrorChance = 0.35;

        // How often a missing word is chosen over an added one, for a name that allows either.
        private const double DroppedWordChance = 0.70;

        // Chances of the rare name errors, for a name that allows them. About 1 person in 16 has a suffix, and 1 in 5 has
        // two family names.
        private const double MovedSuffixChance = 0.75;
        private const double MovedFirstSurnameChance = 0.15;
        private const double SwappedWordsChance = 0.01;
        private const double SwappedFieldsChance = 0.01;

        private const double ZeroForOChance = 0.02;

        // How often a different spelling is looked up in the database before trying a typo, and how often it comes from a name
        // group when the database has both kinds, so that nicknames turn up often enough.
        private const double DatabaseVariantChance = 0.65;
        private const double GroupVariantChance = 0.65;

        // Percentages of the typos. The rest are doubled letters.
        private const int SwappedLettersPercent = 50;
        private const int DroppedLetterPercent = 28;

        // Shorter words are not changed in these ways.
        private const int MinVariantWordLength = 3;
        private const int MinSwapWordLength = 4;
        private const int MinDropWordLength = 5;
        private const int MinDoubleWordLength = 4;

        private const string LabelAddedMiddleWord = "added middle word";
        private const string LabelDroppedWord = "dropped word";
        private const string LabelSwappedLetters = "swapped letters";
        private const string LabelDoubledLetter = "doubled letter";
        private const string LabelSpellingVariant = "spelling variant";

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

            double roll = random.NextDouble();
            bool mangleName = roll < 1 - BirthdateOnlyChance;
            bool mangleDob = roll >= NameOnlyChance;

            if (mangleName) MangleName(ref given, ref family, random, dbVariantLookup, applied);

            if (mangleDob && TryMangleBirthdate(origDob, parameters, random, out dob, out string? dobLabel)) {
                applied.Add(dobLabel);
            }

            // Strictly guarantee the returned query is never an exact match to the source record.
            if (IsExactMatch(origGiven ?? "", origFamily ?? "", origDob, given, family, dob)) {
                applied.Clear();
                if (TryApplySpellingOrTypo(given, family, random, dbVariantLookup, out given, out family, out string? spellingLabel)) {
                    applied.Add(spellingLabel);
                } else if (TryDropOrAddWord(ref given, ref family, random, out string? wordLabel)) {
                    applied.Add(wordLabel);
                } else if (TryMangleBirthdate(origDob, parameters, random, out DateOnly newDob, out string? newDobLabel)) {
                    dob = newDob;
                    applied.Add(newDobLabel);
                } else {
                    // Last-resort guarantee for degenerate 1-char / symbol names with no DOB variants.
                    given = string.IsNullOrWhiteSpace(given) ? "A." : $"{given} A.";
                    applied.Add(LabelAddedMiddleWord);
                }
            }

            // Always on top of another change, because matching reads 0 as o.
            if (random.NextDouble() < ZeroForOChance && TryEditEitherField(given, family, random, TryTypeZeroForO, out given, out family)) {
                applied.Add("0 for o");
            }

            return new RandomSearchSample(
                personId,
                origGiven ?? "",
                origFamily ?? "",
                origDob,
                new SearchQuery(given, family, dob),
                applied);
        }

        // Makes one or two name errors: at most one rare one, and otherwise a missing or added word and a different spelling,
        // which are equally likely.
        private static void MangleName(
            ref string given,
            ref string family,
            Random random,
            Func<string, Random, (string Variant, string Label)?>? dbVariantLookup,
            List<string> applied) {
            bool twoErrors = random.NextDouble() < SecondNameErrorChance;
            bool changeSpelling;
            if (TryMisplaceWords(ref given, ref family, random, out string? misplacedLabel)) {
                applied.Add(misplacedLabel);
                changeSpelling = twoErrors; // never a missing word, which could be the misplaced one
            } else if ((twoErrors || random.Next(2) == 0) && TryDropOrAddWord(ref given, ref family, random, out string? wordLabel)) {
                applied.Add(wordLabel);
                changeSpelling = twoErrors;
            } else {
                changeSpelling = true;
            }

            // Last, so that a misspelled word can't then be dropped.
            if (changeSpelling && TryApplySpellingOrTypo(given, family, random, dbVariantLookup, out given, out family, out string? spellingLabel)) {
                applied.Add(spellingLabel);
            }
        }

        // Makes at most one of the rare errors, each at its own chance.
        private static bool TryMisplaceWords(ref string given, ref string family, Random random, [NotNullWhen(true)] out string? label) {
            label = null;
            if (random.NextDouble() < MovedSuffixChance && NameWordErrors.TryMoveSuffix(ref given, ref family)) {
                label = "suffix on family name";
            } else if (random.NextDouble() < MovedFirstSurnameChance && NameWordErrors.TryMoveFirstSurname(ref given, ref family)) {
                label = "partial transpose";
            } else if (random.NextDouble() < SwappedWordsChance && NameWordErrors.TrySwapWords(ref given, ref family, random)) {
                label = "swapped words";
            } else if (random.NextDouble() < SwappedFieldsChance && NameWordErrors.TrySwapFields(ref given, ref family)) {
                label = "transposed given/family";
            }
            return label != null;
        }

        // Never does both, so that they can't cancel out.
        private static bool TryDropOrAddWord(ref string given, ref string family, Random random, [NotNullWhen(true)] out string? label) {
            label = null;
            if (random.NextDouble() < DroppedWordChance && NameWordErrors.TryDropWord(ref given, ref family, random)) {
                label = LabelDroppedWord;
            } else if (NameWordErrors.TryAddMiddleName(ref given, random)) {
                label = LabelAddedMiddleWord;
            } else if (NameWordErrors.TryDropWord(ref given, ref family, random)) {
                label = LabelDroppedWord;
            }
            return label != null;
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

            if (dbVariantLookup != null && random.NextDouble() < DatabaseVariantChance) {
                if (TryApplyDatabaseVariant(given, family, random, dbVariantLookup, out outGiven, out outFamily, out label)) {
                    return true;
                }
            }

            int typoRoll = random.Next(100);
            if (typoRoll < SwappedLettersPercent) {
                if (TrySwapAdjacentLetters(given, family, random, out outGiven, out outFamily)) {
                    label = LabelSwappedLetters;
                    return true;
                }
            } else if (typoRoll < SwappedLettersPercent + DroppedLetterPercent) {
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
                if (gWords[i].Length >= MinVariantWordLength) candidates.Add((true, i));
            }
            for (int i = 0; i < fWords.Length; i++) {
                if (fWords[i].Length >= MinVariantWordLength) candidates.Add((false, i));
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
            if (std.Length < MinVariantWordLength || std.Contains(' ', StringComparison.Ordinal)) return null;
            string simp = PersonNameDatabase.SimplifiedKey(std);
            if (simp.Length < 2) return null;

            List<string> enabledReasons = parameters.GetEnabledGroupReasons();
            List<string> spellingHits = database.GetSpellingVariants(simp, std, DbVariantLimit);
            List<(string Word, string Reason)> groupHits = enabledReasons.Count > 0
                ? database.GetGroupVariants(simp, std, enabledReasons, DbVariantLimit)
                : [];

            if (groupHits.Count == 0 && spellingHits.Count == 0) return null;

            bool useGroup = groupHits.Count > 0 && (spellingHits.Count == 0 || random.NextDouble() < GroupVariantChance);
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

        // Swaps two adjacent distinct letters inside a randomly chosen word.
        private static bool TrySwapInField(string field, Random random, out string result) {
            result = field;
            string[] words = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var eligible = new List<(int WordIdx, List<int> Pairs)>();
            for (int i = 0; i < words.Length; i++) {
                if (words[i].Length < MinSwapWordLength) continue;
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

        private static bool TryDropLetterInField(string field, Random random, out string result) =>
            TryEditInteriorLetter(field, MinDropWordLength, random, (word, pos) => word.Remove(pos, 1), out result);

        private static bool TryDoubleInteriorLetter(string given, string family, Random random, out string outGiven, out string outFamily) =>
            TryEditEitherField(given, family, random, TryDoubleLetterInField, out outGiven, out outFamily);

        private static bool TryDoubleLetterInField(string field, Random random, out string result) =>
            TryEditInteriorLetter(field, MinDoubleWordLength, random, (word, pos) => word.Insert(pos, word[pos].ToString()), out result);

        // Makes an edit at a randomly chosen letter of a randomly chosen word, but never at the word's first or last letter.
        private static bool TryEditInteriorLetter(
            string field,
            int minWordLength,
            Random random,
            Func<string, int, string> edit,
            out string result) {
            result = field;
            string[] words = field.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var eligible = new List<(int WordIdx, List<int> Positions)>();
            for (int i = 0; i < words.Length; i++) {
                if (words[i].Length < minWordLength) continue;
                var positions = new List<int>();
                for (int j = 1; j < words[i].Length - 1; j++) {
                    if (char.IsLetter(words[i][j])) positions.Add(j);
                }
                if (positions.Count > 0) eligible.Add((i, positions));
            }
            if (eligible.Count == 0) return false;
            (int wordIdx, List<int> posList) = eligible[random.Next(eligible.Count)];
            int pos = posList[random.Next(posList.Count)];
            words[wordIdx] = edit(words[wordIdx], pos);
            result = string.Join(' ', words);
            return true;
        }

        // Replaces one randomly chosen letter o with the digit 0.
        private static bool TryTypeZeroForO(string field, Random random, out string result) {
            result = field;
            int[] positions = Enumerable.Range(0, field.Length).Where(i => field[i] is 'o' or 'O').ToArray();
            if (positions.Length == 0) return false;
            int pos = positions[random.Next(positions.Length)];
            result = $"{field[..pos]}0{field[(pos + 1)..]}";
            return true;
        }
    }
}
