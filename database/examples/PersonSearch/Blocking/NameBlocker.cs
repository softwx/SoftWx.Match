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
                if (lowWeightTokens.Count < 2) {
                    return NameBlockOutput.Empty("Enter at least one non-particle name word or two particles (2+ letters), or a birthdate.");
                }
                return BlockBySlots(database, tokens, [lowWeightTokens[0], lowWeightTokens[1]], exactRows, parameters);
            }

            NameBlockOutput output = BlockBySlots(database, tokens, substantiveTokens, exactRows, parameters);
            if (output.Truncated && substantiveTokens.Count == 1 && lowWeightTokens.Count > 0) {
                // The one-word search hit the candidate cap, so narrow it by also requiring the heaviest low-weight word
                // ("Bin Vander"). Searches under the cap keep people stored without that word.
                output = BlockBySlots(database, tokens, [substantiveTokens[0], lowWeightTokens[0]], exactRows, parameters);
            }
            return output;
        }

        // Runs Query 2, the between-query C# step, and Query 3 for the given slot words: the search's substantive words,
        // or low-weight words standing in for missing ones.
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

            // --- BETWEEN PASSES (C#): DamerauOSA filter on Amphone-only hits, priority scoring, and query-slot rarity ---
            var matchByKey = new Dictionary<(int NameWordId, int SlotId), NameWordMatch>();
            int filteredPhoneticCount = 0;

            void OfferMatch(int nameWordId, int slotId, NameBlockingChannels channel, double weight, NameType queryNameType, bool isRareSlot, bool isFullFused = false) {
                var key = (nameWordId, slotId);
                if (!matchByKey.TryGetValue(key, out NameWordMatch existing)) {
                    matchByKey[key] = new NameWordMatch(nameWordId, slotId, channel, weight, queryNameType, isRareSlot, isFullFused);
                    return;
                }
                matchByKey[key] = new NameWordMatch(
                    nameWordId,
                    slotId,
                    existing.Channels | channel,
                    Math.Max(existing.Weight, weight),
                    existing.QueryNameType,
                    existing.IsRareSlot || isRareSlot,
                    existing.IsFullFused || isFullFused);
            }

            foreach (QueryToken tok in slotTokens) {
                int slotId = slotByTokenIndex[tok.TokenIndex];
                var slotStrongFreqById = new Dictionary<int, int>();

                exactRows.TryGetValue(tok.Word, out NameWordRow? exactRow);
                if (exactRow != null) {
                    slotStrongFreqById[exactRow.Id] = exactRow.Frequency;
                }

                if (expanded.BySimplified.TryGetValue(tok.Simplified, out List<NameWordRow>? simpList)) {
                    foreach (NameWordRow row in simpList) {
                        slotStrongFreqById[row.Id] = row.Frequency;
                    }
                }

                expanded.ByGroupKey.TryGetValue(tok.Simplified, out List<(NameWordRow Row, double GroupSim)>? groupHits);
                if (groupHits != null) {
                    foreach ((NameWordRow row, _) in groupHits) {
                        slotStrongFreqById[row.Id] = row.Frequency;
                    }
                }

                long slotTotalFreq = 0;
                foreach (int freq in slotStrongFreqById.Values) slotTotalFreq += freq;
                // A low-weight word standing in for a slot is never rare enough to qualify a person on its own.
                bool isRareSlot = tok.IsSubstantive
                    && parameters.RareWordMaxFrequency > 0
                    && slotTotalFreq > 0
                    && slotTotalFreq <= parameters.RareWordMaxFrequency;

                // Channel scores count only as much as the slot word's weight (1.0 for substantive words).
                double tokWeight = tok.Weight;
                if (exactRow != null) {
                    OfferMatch(exactRow.Id, slotId, NameBlockingChannels.Exact, tokWeight, tok.NameType, isRareSlot);
                }

                if (simpList != null) {
                    double simpScore = tokWeight * SearchParameters.ApplyPenalty(1.0, parameters.SimplifiedNamePenalty + parameters.ShortKeyPenalty(tok.Simplified.Length));
                    foreach (NameWordRow row in simpList) {
                        if (exactRow != null && row.Id == exactRow.Id) continue;
                        OfferMatch(row.Id, slotId, NameBlockingChannels.Simplified, simpScore, tok.NameType, isRareSlot);
                    }
                }

                if (groupHits != null) {
                    double qShortPen = parameters.ShortKeyPenalty(tok.Simplified.Length);
                    foreach ((NameWordRow row, double groupSim) in groupHits) {
                        double grpScore = tokWeight * SearchParameters.ApplyPenalty(
                            groupSim,
                            parameters.NameGroupPenalty + qShortPen + parameters.ShortKeyPenalty(row.Simplified.Length));
                        OfferMatch(row.Id, slotId, NameBlockingChannels.Group, grpScore, tok.NameType, isRareSlot);
                    }
                }

                if (parameters.UseAmphoneBlocking && tok.PhoneticCode != null
                    && expanded.ByPhoneticQuery.TryGetValue((tok.PhoneticCode, tok.Simplified), out List<NameWordRow>? phoneList)) {
                    foreach (NameWordRow row in phoneList) {
                        // Skips words this slot already matched by exact word or reviewed group (ExpandWords already left
                        // out words with the slot's own simplified key).
                        if (slotStrongFreqById.ContainsKey(row.Id)) continue;
                        double damSim = Similarity.DamerauOSA(tok.Word, row.Word);
                        if (damSim < parameters.PhoneticBlockingMinDamerau) {
                            filteredPhoneticCount++;
                            continue;
                        }
                        double phoneScore = SearchParameters.ApplyPenalty(damSim, parameters.AmphonePenalty);
                        OfferMatch(row.Id, slotId, NameBlockingChannels.Phonetic, tokWeight * Math.Max(MinPhoneticScore, phoneScore), tok.NameType, isRareSlot: false);
                    }
                }
            }

            foreach (ResolvedFusedToken ft in resolvedFused) {
                var fusedRows = new Dictionary<int, (NameWordRow Row, bool IsExact)>();
                if (exactRows.TryGetValue(ft.Word, out NameWordRow? exRow)) {
                    fusedRows[exRow.Id] = (exRow, true);
                }
                if (expanded.BySimplified.TryGetValue(ft.Simplified, out List<NameWordRow>? simpList)) {
                    foreach (NameWordRow row in simpList) {
                        if (!fusedRows.ContainsKey(row.Id)) fusedRows[row.Id] = (row, false);
                    }
                }
                if (fusedRows.Count == 0) continue;

                long fusedFreq = fusedRows.Values.Sum(v => (long)v.Row.Frequency);
                bool isRareFused = parameters.RareWordMaxFrequency > 0
                    && fusedFreq > 0
                    && fusedFreq <= parameters.RareWordMaxFrequency;
                double simpScore = SearchParameters.ApplyPenalty(1.0, parameters.SimplifiedNamePenalty + parameters.ShortKeyPenalty(ft.Simplified.Length));

                foreach ((NameWordRow row, bool isExact) in fusedRows.Values) {
                    NameBlockingChannels ch = (isExact ? NameBlockingChannels.Exact : NameBlockingChannels.Simplified) | NameBlockingChannels.SpacedFused;
                    double score = isExact ? 1.0 : simpScore;
                    OfferMatch(row.Id, ft.PrimarySlot, ch, score, ft.NameType, isRareFused, ft.IsFullFused);
                }
            }

            // Build split pairs directly from the exactRows already fetched in Query 1.
            List<SplitWordMatch> splitPairs = parameters.UseSpacedFusedBlocking
                ? BuildSplitPairs(exactRows, slotTokens, slotByTokenIndex)
                : [];

            if (matchByKey.Count == 0 && splitPairs.Count == 0) {
                return new NameBlockOutput([], false, 0, filteredPhoneticCount, Notice: null);
            }

            // Query 3 (Pass 2): find the people whose names contain these words.
            (List<CandidatePerson> candidates, bool truncated) = FindNameCandidates(
                database,
                matchByKey.Values,
                splitPairs,
                minRequiredSlots,
                parameters.MaxNameCandidates);

            int expandedDistinctWords = matchByKey.Keys.Select(k => k.NameWordId).Distinct().Count();
            return new NameBlockOutput(candidates, truncated, expandedDistinctWords, filteredPhoneticCount, Notice: null);
        }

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
                    person.Channels,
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
                    if (left.Length < MinOrdinaryLeftPartLength && leftRow.Weight >= 1.0) continue;
                    if (dedupe.Add((leftRow.Id, rightRow.Id, slotId))) {
                        pairs.Add(new SplitWordMatch(leftRow.Id, rightRow.Id, slotId, SplitWordScore * tok.Weight, tok.NameType));
                    }
                }
            }
            return pairs;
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
