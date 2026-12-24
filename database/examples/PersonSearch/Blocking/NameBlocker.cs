// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    // Finds the people to score in a search by name alone. Each substantive word of the search is a slot, and a person
    // must match two slots, or one if it is the only slot or is rare enough.
    internal static class NameBlocker {
        // How many of the search's words a person must match, if it has that many. block_by_name.sql is written for 2.
        private const int MinMatchedSlots = 2;

        // Small priority bonus favoring same-field matches (Given<->Given, Family<->Family) on equal scores.
        private const double SameNameTypeTiebreaker = 1e-6;

        // Ranks a word stored as two ("mary ann" for "maryann") just below the same word stored as one.
        private const double SplitWordScore = 0.98;

        // The least a sound-alike word can count when ranking people, however high the Amphone penalty is set.
        private const double MinPhoneticScore = 0.05;

        // The first part of a split word must be at least this long, unless it is a low-weight word such as "de".
        private const int MinOrdinaryLeftPartLength = 3;

        // Name-only blocking: Query 1 here, then BlockBySlots for the slot words.
        public static NameBlockOutput FindPeople(ISearchDatabase database, string stdGiven, string stdFamily, SearchParameters parameters) {
            string[] rawGiven = SearchWords.DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdGiven));
            string[] rawFamily = SearchWords.DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdFamily));
            if (rawGiven.Length == 0 && rawFamily.Length == 0) {
                return NameBlockOutput.Empty("Enter a name or birthdate to search.");
            }

            // Query 1: single exact lookup covering raw query words (for weights & exact hits), fused pairs, and split halves.
            HashSet<string> exactProbe = SearchWords.CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = database.FindWords(exactProbe);

            List<QueryToken> tokens = SearchWords.BuildTokens(rawGiven, rawFamily, exactRows);
            var substantiveTokens = tokens.Where(t => t.IsSubstantive).ToList();
            // Low-weight words (particles, suffixes) of 2+ letters, heaviest first, that can stand in for missing slots.
            List<QueryToken> lowWeightTokens = tokens
                .Where(t => !t.IsSubstantive && t.Word.Length > 1)
                .OrderByDescending(t => t.Weight)
                .ThenBy(t => t.TokenIndex)
                .ToList();

            if (substantiveTokens.Count == 0) {
                // A search made only of low-weight words ("Al Bin") uses its two heaviest as the two slots.
                if (lowWeightTokens.Count < MinMatchedSlots) {
                    return NameBlockOutput.Empty("Enter at least one non-particle name word or two particles (2+ letters), or a birthdate.");
                }
                return BlockBySlots(database, tokens, lowWeightTokens.GetRange(0, MinMatchedSlots), exactRows, parameters);
            }

            NameBlockOutput output = BlockBySlots(database, tokens, substantiveTokens, exactRows, parameters);
            if (output.Truncated && substantiveTokens.Count == 1 && lowWeightTokens.Count > 0) {
                // The one-word search hit the candidate cap, so narrow it by also requiring the heaviest low-weight word
                // ("Bin Vander"). Searches under the cap keep people stored without that word.
                output = BlockBySlots(database, tokens, [substantiveTokens[0], lowWeightTokens[0]], exactRows, parameters);
            }
            return output;
        }

        // Finds the people for the given slot words: the search's substantive words, or low-weight words standing in for
        // missing ones. It looks up the related words (Query 2), rates them, and then finds the people (Query 3).
        private static NameBlockOutput BlockBySlots(
            ISearchDatabase database,
            List<QueryToken> tokens,
            List<QueryToken> slotTokens,
            Dictionary<string, NameWordRow> exactRows,
            SearchParameters parameters) {
            slotTokens = slotTokens.OrderBy(t => t.TokenIndex).ToList();
            var slotByTokenIndex = new Dictionary<int, int>(slotTokens.Count);
            for (int i = 0; i < slotTokens.Count; i++) {
                slotByTokenIndex[slotTokens[i].TokenIndex] = i;
            }

            List<FusedQueryToken> fusedTokens = parameters.UseSpacedFusedBlocking
                ? SearchWords.CollectAdjacentFusedTokens(tokens, t => slotByTokenIndex.ContainsKey(t.TokenIndex))
                : [];
            List<ResolvedFusedToken> resolvedFused = ResolveFusedTokens(slotTokens, fusedTokens, slotByTokenIndex);
            int minRequiredSlots = Math.Min(slotTokens.Count, MinMatchedSlots);

            // Query 2: single combined Pass-1 expansion (Simplified + Reviewed Groups + Amphone).
            ExpandedWords expanded = ExpandPass1Words(database, slotTokens, resolvedFused, parameters);

            // Work out how well each related word matches its slot.
            var matches = new SlotMatches();
            int filteredPhoneticCount = 0;
            for (int slotId = 0; slotId < slotTokens.Count; slotId++) {
                filteredPhoneticCount += AddSlotMatches(matches, slotTokens[slotId], slotId, exactRows, expanded, parameters);
            }
            foreach (ResolvedFusedToken fused in resolvedFused) {
                AddFusedMatches(matches, fused, exactRows, expanded, parameters);
            }

            // Build split pairs directly from the exactRows already fetched in Query 1.
            List<SplitWordMatch> splitPairs = parameters.UseSpacedFusedBlocking
                ? BuildSplitPairs(exactRows, slotTokens, slotByTokenIndex)
                : [];

            if (matches.All.Count == 0 && splitPairs.Count == 0) {
                return new NameBlockOutput([], false, 0, filteredPhoneticCount, Notice: null);
            }

            // Query 3 (Pass 2): find the people whose names contain these words.
            (List<CandidatePerson> candidates, bool truncated) = FindNameCandidates(
                database,
                matches.All,
                splitPairs,
                minRequiredSlots,
                parameters.MaxNameCandidates);

            int expandedDistinctWords = matches.All.Select(m => m.NameWordId).Distinct().Count();
            return new NameBlockOutput(candidates, truncated, expandedDistinctWords, filteredPhoneticCount, Notice: null);
        }

        // Adds the stored words that match one slot. Returns how many words that sound alike were left out for being spelled
        // too differently.
        private static int AddSlotMatches(
            SlotMatches matches,
            QueryToken tok,
            int slotId,
            Dictionary<string, NameWordRow> exactRows,
            ExpandedWords expanded,
            SearchParameters parameters) {
            exactRows.TryGetValue(tok.Word, out NameWordRow? exactRow);
            List<NameWordRow> simplifiedRows = expanded.BySimplified.GetValueOrDefault(tok.Simplified) ?? [];
            List<(NameWordRow Row, double GroupSim)> groupRows = expanded.ByGroupKey.GetValueOrDefault(tok.Simplified) ?? [];

            // The slot is rare if all these words together are. Words that only sound alike don't count.
            var frequencyById = new Dictionary<int, int>();
            if (exactRow != null) frequencyById[exactRow.Id] = exactRow.Frequency;
            foreach (NameWordRow row in simplifiedRows) frequencyById[row.Id] = row.Frequency;
            foreach ((NameWordRow row, _) in groupRows) frequencyById[row.Id] = row.Frequency;
            // A low-weight word standing in for a slot is never rare enough to qualify a person on its own.
            bool isRare = tok.IsSubstantive && IsRare(frequencyById.Values, parameters);

            // A match's score counts only as much as the slot word's weight.
            if (exactRow != null) matches.Add(exactRow.Id, slotId, tok.Weight, tok.NameType, isRare);

            double simplifiedScore = tok.Weight * SimplifiedScore(tok.Simplified, parameters);
            foreach (NameWordRow row in simplifiedRows) {
                if (row.Id != exactRow?.Id) matches.Add(row.Id, slotId, simplifiedScore, tok.NameType, isRare);
            }

            foreach ((NameWordRow row, double groupSim) in groupRows) {
                double penalty = parameters.NameGroupPenalty
                    + parameters.ShortKeyPenalty(tok.Simplified.Length)
                    + parameters.ShortKeyPenalty(row.Simplified.Length);
                matches.Add(row.Id, slotId, tok.Weight * SearchParameters.ApplyPenalty(groupSim, penalty), tok.NameType, isRare);
            }

            if (!parameters.UseAmphoneBlocking || tok.PhoneticCode == null) return 0;
            int filteredCount = 0;
            foreach (NameWordRow row in expanded.ByPhoneticQuery.GetValueOrDefault((tok.PhoneticCode, tok.Simplified)) ?? []) {
                // Skips words the slot already matched above.
                if (frequencyById.ContainsKey(row.Id)) continue;
                double similarity = Similarity.DamerauOSA(tok.Word, row.Word);
                if (similarity < parameters.PhoneticBlockingMinDamerau) {
                    filteredCount++;
                    continue;
                }
                double score = Math.Max(MinPhoneticScore, SearchParameters.ApplyPenalty(similarity, parameters.AmphonePenalty));
                matches.Add(row.Id, slotId, tok.Weight * score, tok.NameType, isRareSlot: false);
            }
            return filteredCount;
        }

        // Adds the stored words that match two neighboring words of the search joined into one ("maryann" for "mary ann").
        private static void AddFusedMatches(
            SlotMatches matches,
            ResolvedFusedToken fused,
            Dictionary<string, NameWordRow> exactRows,
            ExpandedWords expanded,
            SearchParameters parameters) {
            exactRows.TryGetValue(fused.Word, out NameWordRow? exactRow);
            List<NameWordRow> otherRows = (expanded.BySimplified.GetValueOrDefault(fused.Simplified) ?? [])
                .Where(row => row.Id != exactRow?.Id)
                .ToList();

            IEnumerable<int> frequencies = otherRows.Select(row => row.Frequency);
            if (exactRow != null) frequencies = frequencies.Append(exactRow.Frequency);
            bool isRare = IsRare(frequencies, parameters);

            if (exactRow != null) matches.Add(exactRow.Id, fused.PrimarySlot, 1.0, fused.NameType, isRare, fused.IsFullFused);
            double simplifiedScore = SimplifiedScore(fused.Simplified, parameters);
            foreach (NameWordRow row in otherRows) {
                matches.Add(row.Id, fused.PrimarySlot, simplifiedScore, fused.NameType, isRare, fused.IsFullFused);
            }
        }

        // Whether words with these frequencies are, all together, rare enough that matching one of them is enough.
        private static bool IsRare(IEnumerable<int> frequencies, SearchParameters parameters) {
            long total = frequencies.Sum(frequency => (long)frequency);
            return total > 0 && total <= parameters.RareWordMaxFrequency;
        }

        private static double SimplifiedScore(string simplified, SearchParameters parameters) =>
            SearchParameters.ApplyPenalty(1.0, parameters.SimplifiedNamePenalty + parameters.ShortKeyPenalty(simplified.Length));

        // Maps each fused pair to its primary slot (-1 avoids leading particles colliding with slot 0).
        private static List<ResolvedFusedToken> ResolveFusedTokens(
            List<QueryToken> slotTokens,
            List<FusedQueryToken> fusedTokens,
            Dictionary<int, int> slotByTokenIndex) {
            var resolvedFused = new List<ResolvedFusedToken>(fusedTokens.Count);
            foreach (FusedQueryToken ft in fusedTokens) {
                int leftSlot = slotByTokenIndex.TryGetValue(ft.LeftTokenIndex, out int l) ? l : -1;
                int rightSlot = slotByTokenIndex.TryGetValue(ft.RightTokenIndex, out int r) ? r : -1;
                int primarySlot = leftSlot >= 0 ? leftSlot : rightSlot;
                if (primarySlot < 0) continue;
                bool isFullFused = slotTokens.Count == 2 && leftSlot >= 0 && rightSlot >= 0;
                resolvedFused.Add(new ResolvedFusedToken(ft.Word, ft.Simplified, ft.NameType, primarySlot, isFullFused));
            }
            return resolvedFused;
        }

        private static ExpandedWords ExpandPass1Words(
            ISearchDatabase database,
            List<QueryToken> slotTokens,
            List<ResolvedFusedToken> resolvedFused,
            SearchParameters parameters) {
            var allSimplifiedKeys = new HashSet<string>(StringComparer.Ordinal);
            var groupQueryKeys = new HashSet<string>(StringComparer.Ordinal);
            var phoneticQueries = new HashSet<(string Code, string Simplified)>();

            foreach (QueryToken tok in slotTokens) {
                allSimplifiedKeys.Add(tok.Simplified);
                groupQueryKeys.Add(tok.Simplified);
                if (parameters.UseAmphoneBlocking && tok.PhoneticCode != null) {
                    phoneticQueries.Add((tok.PhoneticCode, tok.Simplified));
                }
            }
            foreach (ResolvedFusedToken ft in resolvedFused) {
                allSimplifiedKeys.Add(ft.Simplified);
            }

            List<string> enabledReasons = parameters.GetEnabledGroupReasons();
            return database.ExpandWords(
                allSimplifiedKeys,
                groupKeys: enabledReasons.Count > 0 ? groupQueryKeys : [],
                enabledReasons,
                phoneticQueries);
        }

        // Finds the people matching the slots, best first, up to maxNameCandidates. Asking for one more than that shows
        // whether there were more.
        private static (List<CandidatePerson> Candidates, bool Truncated) FindNameCandidates(
            ISearchDatabase database,
            IReadOnlyCollection<NameWordMatch> wordMatches,
            List<SplitWordMatch> splitMatches,
            int minRequiredSlots,
            int maxNameCandidates) {
            List<NameMatchPerson> people = database.FindPeopleByNameWords(
                wordMatches, splitMatches, minRequiredSlots, SameNameTypeTiebreaker, maxNameCandidates + 1);
            bool truncated = people.Count > maxNameCandidates;
            int returnCount = Math.Min(people.Count, maxNameCandidates);
            var candidates = new List<CandidatePerson>(returnCount);
            for (int i = 0; i < returnCount; i++) {
                NameMatchPerson person = people[i];
                candidates.Add(new CandidatePerson(
                    person.PersonId,
                    person.Birthdate,
                    person.Names[0],
                    person.Names,
                    BlockingSources.Name,
                    BirthdateMatch: null,
                    person.MatchedSlots,
                    person.UsedRareWord,
                    person.Priority));
            }
            return (candidates, truncated);
        }

        private static List<SplitWordMatch> BuildSplitPairs(
            Dictionary<string, NameWordRow> exactRows,
            List<QueryToken> slotTokens,
            Dictionary<int, int> slotByTokenIndex) {
            var pairs = new List<SplitWordMatch>();
            var dedupe = new HashSet<(int LeftId, int RightId, int SlotId)>();
            foreach (QueryToken tok in slotTokens) {
                if (tok.Word.Length < SearchWords.MinSplitWordLength) continue;
                int slotId = slotByTokenIndex[tok.TokenIndex];
                foreach ((string left, string right) in SearchWords.EnumerateCandidateSplits(tok.Word)) {
                    if (!exactRows.TryGetValue(left, out NameWordRow? leftRow)) continue;
                    if (!exactRows.TryGetValue(right, out NameWordRow? rightRow)) continue;
                    if (left.Length < MinOrdinaryLeftPartLength && leftRow.Weight >= SearchConstants.FullWordWeight) continue;
                    if (dedupe.Add((leftRow.Id, rightRow.Id, slotId))) {
                        pairs.Add(new SplitWordMatch(leftRow.Id, rightRow.Id, slotId, SplitWordScore * tok.Weight, tok.NameType));
                    }
                }
            }
            return pairs;
        }

        // The stored words that match each slot. A word that matches a slot in several ways is kept once, with its best score.
        private sealed class SlotMatches {
            private readonly Dictionary<(int NameWordId, int SlotId), NameWordMatch> byWordAndSlot = [];

            public Dictionary<(int NameWordId, int SlotId), NameWordMatch>.ValueCollection All => byWordAndSlot.Values;

            public void Add(int nameWordId, int slotId, double score, NameType queryNameType, bool isRareSlot, bool isFullFused = false) {
                var match = new NameWordMatch(nameWordId, slotId, score, queryNameType, isRareSlot, isFullFused);
                if (byWordAndSlot.TryGetValue((nameWordId, slotId), out NameWordMatch existing)) {
                    match = existing with {
                        Weight = Math.Max(existing.Weight, score),
                        IsRareSlot = existing.IsRareSlot || isRareSlot,
                        IsFullFused = existing.IsFullFused || isFullFused
                    };
                }
                byWordAndSlot[(nameWordId, slotId)] = match;
            }
        }

        private sealed record ResolvedFusedToken(
            string Word,
            string Simplified,
            NameType NameType,
            int PrimarySlot,
            bool IsFullFused);
    }

    // The people a name-only search found, or a notice for the user when it could not be run.
    internal sealed record NameBlockOutput(
        List<CandidatePerson> Candidates,
        bool Truncated,
        int ExpandedWordCount,
        int FilteredPhoneticWordCount,
        string? Notice) {
        public static NameBlockOutput Empty(string notice) => new([], false, 0, 0, notice);
    }
}
