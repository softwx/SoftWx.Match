// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    // Turns the words of a search into the forms that BirthdateBlocker and NameBlocker look up: the words themselves,
    // neighboring words joined ("mary ann" as "maryann"), and long words split in two ("maryann" as "mary" and "ann").
    internal static class SearchWords {
        // Only words at least this long are split, into parts at least this long.
        private const int MinSplitWordLength = 6;
        private const int MinLeftPartLength = 2;
        private const int MinRightPartLength = 3;

        // The first part must be at least this long, unless it is a low-weight word such as "de".
        private const int MinOrdinaryLeftPartLength = 3;

        // Splits a search into its words and looks them up (Query 1). The same query looks up the neighboring words joined and
        // the long words split, if the parameters allow those. There are no tokens if the search has no name.
        public static (List<QueryToken> Tokens, Dictionary<string, NameWordRow> ExactRows) LookUp(
            ISearchDatabase database,
            string stdGiven,
            string stdFamily,
            SearchParameters parameters) {
            string[] rawGiven = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdGiven));
            string[] rawFamily = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdFamily));
            if (rawGiven.Length == 0 && rawFamily.Length == 0) return ([], []);

            HashSet<string> exactProbe = CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = database.FindWords(exactProbe);
            return (BuildTokens(rawGiven, rawFamily, exactRows), exactRows);
        }

        // Collects raw query words, within-field adjacent fused pairs, and candidate split halves for a single exact lookup.
        private static HashSet<string> CollectExactProbeWords(string[] rawGiven, string[] rawFamily, bool includeSpacedFused) {
            var probe = new HashSet<string>(StringComparer.Ordinal);
            void CollectField(string[] field) {
                for (int i = 0; i < field.Length; i++) {
                    string w = field[i];
                    probe.Add(w);
                    if (!includeSpacedFused) continue;
                    if (i + 1 < field.Length && WordMatchingRules.CanBeJoined(w) && WordMatchingRules.CanBeJoined(field[i + 1])) {
                        string fused = w + field[i + 1];
                        if (fused.Length <= PersonNameDatabase.MaxWordLength) probe.Add(fused);
                    }
                    if (w.Length >= MinSplitWordLength) {
                        foreach ((string left, string right) in EnumerateCandidateSplits(w)) {
                            probe.Add(left);
                            probe.Add(right);
                        }
                    }
                }
            }
            CollectField(rawGiven);
            CollectField(rawFamily);
            return probe;
        }

        // Finds the ways to split a word into two stored words, such as "maryann" into "mary" and "ann". Neither can be a
        // generation suffix, or "ivanna" would be "iv" and "anna".
        public static IEnumerable<(NameWordRow Left, NameWordRow Right)> FindStoredSplits(string word, Dictionary<string, NameWordRow> storedWords) {
            if (word.Length < MinSplitWordLength) yield break;
            foreach ((string left, string right) in EnumerateCandidateSplits(word)) {
                if (!storedWords.TryGetValue(left, out NameWordRow? leftRow)) continue;
                if (!storedWords.TryGetValue(right, out NameWordRow? rightRow)) continue;
                if (!WordMatchingRules.CanBeJoined(left) || !WordMatchingRules.CanBeJoined(right)) continue;
                if (left.Length < MinOrdinaryLeftPartLength && leftRow.Weight >= SearchConstants.FullWordWeight) continue;
                yield return (leftRow, rightRow);
            }
        }

        // Lists the ways to split a word in two, except into very short parts.
        private static IEnumerable<(string Left, string Right)> EnumerateCandidateSplits(string word) {
            for (int splitAt = MinLeftPartLength; splitAt <= word.Length - MinRightPartLength; splitAt++) {
                yield return (word[..splitAt], word[splitAt..]);
            }
        }

        // Removes duplicate tokens within a single name field while keeping first-occurrence order.
        private static string[] DeduplicateFieldWords(string[] words) {
            if (words.Length <= 1) return words;
            var seen = new HashSet<string>(words.Length, StringComparer.Ordinal);
            var unique = new List<string>(words.Length);
            foreach (string w in words) {
                if (seen.Add(w)) unique.Add(w);
            }
            return unique.ToArray();
        }

        private static List<QueryToken> BuildTokens(string[] rawGiven, string[] rawFamily, Dictionary<string, NameWordRow> exactRows) {
            var tokens = new List<QueryToken>(rawGiven.Length + rawFamily.Length);
            AddFieldTokens(rawGiven, NameType.Given, exactRows, tokens);
            AddFieldTokens(rawFamily, NameType.Family, exactRows, tokens);
            return tokens;
        }

        // Appends classified tokens for one name field (unseen words count as ordinary full-weight words). PhoneticCode is
        // null for words that aren't looked up by sound. A generation suffix is never substantive, even if the database was
        // made without a low weight for it.
        private static void AddFieldTokens(string[] fieldWords, NameType nameType, Dictionary<string, NameWordRow> exactRows, List<QueryToken> target) {
            for (int i = 0; i < fieldWords.Length; i++) {
                string word = fieldWords[i];
                double weight = exactRows.TryGetValue(word, out NameWordRow? row) ? row.Weight : SearchConstants.FullWordWeight;
                bool isSubstantive = word.Length > 1
                    && weight >= SearchConstants.FullWordWeight
                    && !WordMatchingRules.IsGenerationSuffix(word);
                string simplified = PersonNameDatabase.SimplifiedKey(word);
                string? phonetic = WordMatchingRules.CanUseAmphone(word) ? PersonNameDatabase.PhoneticCode(word) : null;
                target.Add(new QueryToken(target.Count, word, simplified, phonetic, nameType, i + 1, weight, isSubstantive));
            }
        }

        // Generates adjacent 2-word fused tokens strictly within one NameType (never crossing Given/Family), where at least
        // one of the two words is an anchor (a substantive word, or a word filling a slot).
        public static List<FusedQueryToken> CollectAdjacentFusedTokens(List<QueryToken> allTokens, Func<QueryToken, bool> isAnchor) {
            var result = new List<FusedQueryToken>();
            for (int i = 0; i < allTokens.Count - 1; i++) {
                QueryToken left = allTokens[i];
                QueryToken right = allTokens[i + 1];
                if (left.NameType != right.NameType) continue;
                if (!WordMatchingRules.CanBeJoined(left.Word) || !WordMatchingRules.CanBeJoined(right.Word)) continue;
                if (!isAnchor(left) && !isAnchor(right)) continue;
                string fused = left.Word + right.Word;
                if (fused.Length > PersonNameDatabase.MaxWordLength) continue;
                result.Add(new FusedQueryToken(fused, PersonNameDatabase.SimplifiedKey(fused), left.NameType, left.TokenIndex, right.TokenIndex));
            }
            return result;
        }
    }

    // One word of the search. IsSubstantive is false for initials, low-weight words such as "de", and generation suffixes.
    internal sealed record QueryToken(
        int TokenIndex,
        string Word,
        string Simplified,
        string? PhoneticCode,
        NameType NameType,
        int Position,
        double Weight,
        bool IsSubstantive);

    // Two neighboring words of the search joined into one.
    internal sealed record FusedQueryToken(
        string Word,
        string Simplified,
        NameType NameType,
        int LeftTokenIndex,
        int RightTokenIndex);
}
