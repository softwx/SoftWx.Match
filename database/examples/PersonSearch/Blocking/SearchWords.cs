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
        // A word repeated in a field is one token, but Neighbors has every two neighbors of the full name. So Van Dyke Van Horn
        // has only one Van, and it is a neighbor of both Dyke and Horn.
        public static (
            List<QueryToken> Tokens,
            List<(QueryToken Left, QueryToken Right)> Neighbors,
            Dictionary<string, NameWordRow> ExactRows) LookUp(
            ISearchDatabase database,
            string stdGiven,
            string stdFamily,
            SearchParameters parameters) {
            string[] rawGiven = PersonNameDatabase.SplitWords(stdGiven);
            string[] rawFamily = PersonNameDatabase.SplitWords(stdFamily);
            if (rawGiven.Length == 0 && rawFamily.Length == 0) return ([], [], []);

            HashSet<string> exactProbe = CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = database.FindWords(exactProbe);
            var tokens = new List<QueryToken>(rawGiven.Length + rawFamily.Length);
            var neighbors = new List<(QueryToken Left, QueryToken Right)>(rawGiven.Length + rawFamily.Length);
            AddFieldWords(rawGiven, NameType.Given, exactRows, tokens, neighbors);
            AddFieldWords(rawFamily, NameType.Family, exactRows, tokens, neighbors);
            return (tokens, neighbors, exactRows);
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

        // Adds the words of one name field to 'tokens', keeping only the first copy of a repeated word, and every two
        // neighbors to 'neighbors'. A word not in the database counts as an ordinary full-weight word. PhoneticCode is null
        // for words that aren't looked up by sound. A generation suffix is never substantive, even if the database was made
        // without a low weight for it.
        private static void AddFieldWords(
            string[] fieldWords,
            NameType nameType,
            Dictionary<string, NameWordRow> exactRows,
            List<QueryToken> tokens,
            List<(QueryToken Left, QueryToken Right)> neighbors) {
            var tokenByWord = new Dictionary<string, QueryToken>(fieldWords.Length, StringComparer.Ordinal);
            QueryToken? previous = null;
            for (int i = 0; i < fieldWords.Length; i++) {
                string word = fieldWords[i];
                if (!tokenByWord.TryGetValue(word, out QueryToken? token)) {
                    double weight = exactRows.TryGetValue(word, out NameWordRow? row) ? row.Weight : SearchConstants.FullWordWeight;
                    bool isSubstantive = word.Length > 1
                        && weight >= SearchConstants.FullWordWeight
                        && !WordMatchingRules.IsGenerationSuffix(word);
                    string simplified = PersonNameDatabase.SimplifiedKey(word);
                    string? phonetic = WordMatchingRules.CanUseAmphone(word) ? PersonNameDatabase.PhoneticCode(word) : null;
                    token = new QueryToken(tokens.Count, word, simplified, phonetic, nameType, i + 1, weight, isSubstantive);
                    tokens.Add(token);
                    tokenByWord.Add(word, token);
                }
                if (previous != null) neighbors.Add((previous, token));
                previous = token;
            }
        }

        // Joins each two neighbors where at least one is an anchor (a substantive word, or a word filling a slot).
        public static List<FusedQueryToken> JoinNeighbors(List<(QueryToken Left, QueryToken Right)> neighbors, Func<QueryToken, bool> isAnchor) {
            var result = new List<FusedQueryToken>();
            foreach ((QueryToken left, QueryToken right) in neighbors) {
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
