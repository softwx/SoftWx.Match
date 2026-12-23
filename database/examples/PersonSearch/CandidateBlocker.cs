// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Finds the people worth scoring for a search (Stage 1): decides which words and dates to look for, asks the
    /// database for them through <see cref="ISearchDatabase"/>, and turns the answers into candidates.</summary>
    public static class CandidateBlocker {
        private const int MinSplitWordLength = 6;
        private const int MinAmphoneWordLength = 3;
        // Small priority bonus favoring same-field matches (Given<->Given, Family<->Family) on equal scores.
        private const double SameNameTypeTiebreaker = 1e-6;

        /// <summary>Determines which blocking mode applies: <see cref="BlockingMode.Birthdate"/> whenever a birthdate
        /// is provided, <see cref="BlockingMode.NameOnly"/> when searching by name alone, or <see cref="BlockingMode.None"/>
        /// when both are blank.</summary>
        public static BlockingMode SelectBlockingMode(SearchQuery query) {
            ArgumentNullException.ThrowIfNull(query);
            if (query.Birthdate.HasValue) return BlockingMode.Birthdate;
            string stdGiven = PersonNameDatabase.Standardize(query.GivenNames ?? "");
            string stdFamily = PersonNameDatabase.Standardize(query.FamilyNames ?? "");
            return (stdGiven.Length > 0 || stdFamily.Length > 0) ? BlockingMode.NameOnly : BlockingMode.None;
        }

        /// <summary>Finds the candidate people for a search (Stage 1).</summary>
        /// <remarks>
        /// <para>With a birthdate, finds everyone born on that date or one of its likely typo forms (see
        /// <see cref="BirthdateVariants"/>). When a name was entered, people born on a typo form are kept only if they share
        /// at least one name word with the query. Everyone born on the exact date is kept, because their name can be
        /// badly misspelled and still score high enough to be a possible match.</para>
        /// <para>With only a name, finds people whose names match at least two of the query's words, or one word that
        /// is rare enough, through exact words, simplified keys, reviewed name groups, phonetic codes, and spaced/fused
        /// forms as the parameters allow, keeping at most <see cref="SearchParameters.MaxNameCandidates"/> people.</para>
        /// </remarks>
        /// <param name="database">The database to search.</param>
        /// <param name="query">The search.</param>
        /// <param name="parameters">The blocking settings.</param>
        /// <returns>The candidates, with the mode used and timing.</returns>
        /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="parameters"/> are not valid.</exception>
        public static BlockingResult Block(ISearchDatabase database, SearchQuery query, SearchParameters parameters) {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(parameters);
            parameters.EnsureValid();

            var watch = Stopwatch.StartNew();
            string stdGiven = PersonNameDatabase.Standardize(query.GivenNames ?? "");
            string stdFamily = PersonNameDatabase.Standardize(query.FamilyNames ?? "");
            bool hasName = stdGiven.Length > 0 || stdFamily.Length > 0;

            BlockingMode mode = query.Birthdate.HasValue
                ? BlockingMode.Birthdate
                : (hasName ? BlockingMode.NameOnly : BlockingMode.None);

            if (mode == BlockingMode.None) {
                watch.Stop();
                return new BlockingResult([], BlockingMode.None, watch.Elapsed, false, 0, 0, 0, stdGiven, stdFamily,
                    "Enter a name, a birthdate, or both to search.");
            }

            if (mode == BlockingMode.Birthdate) {
                IReadOnlyList<BirthdateVariant> variants = BirthdateVariants.GetVariants(query.Birthdate!.Value, parameters);
                HashSet<int>? nameWordIds = hasName
                    ? ExpandNameWordsForBirthdateFilter(database, stdGiven, stdFamily, parameters)
                    : null;
                List<CandidatePerson> dobCandidates = BlockByBirthdate(database, query.Birthdate.Value, variants, nameWordIds);
                watch.Stop();
                return new BlockingResult(
                    dobCandidates,
                    mode,
                    watch.Elapsed,
                    Truncated: false,
                    variants.Count,
                    ExpandedWordCount: nameWordIds?.Count ?? 0,
                    FilteredPhoneticWordCount: 0,
                    stdGiven,
                    stdFamily);
            }

            NameBlockOutput nameOutput = BlockByName(database, stdGiven, stdFamily, parameters);
            watch.Stop();
            return new BlockingResult(
                nameOutput.Candidates,
                mode,
                watch.Elapsed,
                nameOutput.Truncated,
                BirthdateVariantCount: 0,
                nameOutput.ExpandedWordCount,
                nameOutput.FilteredPhoneticWordCount,
                stdGiven,
                stdFamily,
                nameOutput.Notice);
        }

        // Single-exact + single-expansion Pass-1 lookup for the >= 1 name-word overlap check during birthdate blocking.
        private static HashSet<int> ExpandNameWordsForBirthdateFilter(
            ISearchDatabase database,
            string stdGiven,
            string stdFamily,
            SearchParameters parameters) {
            string[] rawGiven = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdGiven));
            string[] rawFamily = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdFamily));
            if (rawGiven.Length == 0 && rawFamily.Length == 0) return [];

            // Query 1: fetch exact NameWord rows for all raw words, candidate fused pairs, and candidate split halves in one shot.
            HashSet<string> exactProbe = CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = database.FindWords(exactProbe);

            List<QueryToken> tokens = BuildTokens(rawGiven, rawFamily, exactRows);
            var substantive = tokens.Where(t => t.IsSubstantive).ToList();
            // When a user enters only an initial or particle alongside a birthdate (e.g., "J." + DOB), keep exact token matching.
            List<QueryToken> activeTokens = substantive.Count > 0 ? substantive : tokens;

            var matchedIds = new HashSet<int>();
            var simplifiedKeys = new HashSet<string>(StringComparer.Ordinal);
            var groupQueryKeys = new HashSet<string>(StringComparer.Ordinal);
            var phoneticQueries = new HashSet<(string Code, string Simplified)>();

            foreach (QueryToken tok in activeTokens) {
                if (exactRows.TryGetValue(tok.Word, out NameWordRow? row)) matchedIds.Add(row.Id);
                if (tok.Word.Length > 1) {
                    simplifiedKeys.Add(tok.Simplified);
                    groupQueryKeys.Add(tok.Simplified);
                }
                if (parameters.UseAmphoneBlocking && tok.Word.Length >= MinAmphoneWordLength && tok.PhoneticCode != null) {
                    phoneticQueries.Add((tok.PhoneticCode, tok.Simplified));
                }
            }

            if (parameters.UseSpacedFusedBlocking) {
                // Fused pairs expand via Exact + Simplified only (never Name Groups).
                foreach (FusedQueryToken ft in CollectAdjacentFusedTokens(tokens, t => t.IsSubstantive)) {
                    if (exactRows.TryGetValue(ft.Word, out NameWordRow? row)) matchedIds.Add(row.Id);
                    simplifiedKeys.Add(ft.Simplified);
                }
                // For particle-prefixed fused words (e.g. "Vanderberg"), include only the non-particle stem (never the particle alone).
                foreach (QueryToken tok in activeTokens) {
                    if (tok.Word.Length < MinSplitWordLength) continue;
                    foreach ((string left, string right) in EnumerateCandidateSplits(tok.Word)) {
                        if (!exactRows.TryGetValue(left, out NameWordRow? leftRow)) continue;
                        if (!exactRows.TryGetValue(right, out NameWordRow? rightRow)) continue;
                        if (leftRow.Weight < 1.0 && right.Length >= 3) {
                            matchedIds.Add(rightRow.Id);
                        }
                    }
                }
            }

            // Query 2: single combined Pass-1 expansion (Simplified + Reviewed Groups + broad Amphone, no Damerau cutoff).
            if (simplifiedKeys.Count > 0 || phoneticQueries.Count > 0) {
                List<string> enabledReasons = parameters.GetEnabledGroupReasons();
                ExpandedWords expanded = database.ExpandWords(
                    simplifiedKeys,
                    groupKeys: enabledReasons.Count > 0 ? groupQueryKeys : [],
                    enabledReasons,
                    phoneticQueries);

                foreach (List<NameWordRow> list in expanded.BySimplified.Values) {
                    foreach (NameWordRow row in list) matchedIds.Add(row.Id);
                }
                foreach (var list in expanded.ByGroupKey.Values) {
                    foreach ((NameWordRow row, _) in list) matchedIds.Add(row.Id);
                }
                foreach (List<NameWordRow> list in expanded.ByPhoneticQuery.Values) {
                    foreach (NameWordRow row in list) matchedIds.Add(row.Id);
                }
            }

            return matchedIds;
        }

        // Finds the people born on any of the variant dates, best variant first.
        private static List<CandidatePerson> BlockByBirthdate(
            ISearchDatabase database,
            DateOnly exactBirthdate,
            IReadOnlyList<BirthdateVariant> variants,
            HashSet<int>? nameWordIds) {
            var variantByDate = new Dictionary<DateOnly, BirthdateVariant>(variants.Count);
            foreach (BirthdateVariant v in variants) variantByDate[v.Date] = v;

            List<BirthdatePerson> people = database.FindPeopleByBirthdate(variantByDate.Keys, nameWordIds, exactBirthdate);
            var candidates = new List<CandidatePerson>(people.Count);
            foreach (BirthdatePerson person in people) {
                BirthdateVariant variant = variantByDate[person.Birthdate];
                BlockingSources sources = nameWordIds != null && person.Birthdate != exactBirthdate
                    ? BlockingSources.Both
                    : BlockingSources.Birthdate;
                candidates.Add(new CandidatePerson(
                    person.PersonId,
                    person.Birthdate,
                    person.Names[0],
                    person.Names,
                    sources,
                    variant,
                    MatchedNameSlots: 0,
                    NameBlockingChannels.None,
                    UsedRareWordRescue: false,
                    BlockingPriority: variant.Score));
            }
            candidates.Sort((a, b) => {
                int byScore = b.BlockingPriority.CompareTo(a.BlockingPriority);
                return byScore != 0 ? byScore : a.PersonId.CompareTo(b.PersonId);
            });
            return candidates;
        }

        // Name-only blocking: Query 1 here, then BlockBySlots for the slot words.
        private static NameBlockOutput BlockByName(ISearchDatabase database, string stdGiven, string stdFamily, SearchParameters parameters) {
            string[] rawGiven = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdGiven));
            string[] rawFamily = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdFamily));
            if (rawGiven.Length == 0 && rawFamily.Length == 0) {
                return NameBlockOutput.Empty("Enter a name or birthdate to search.");
            }

            // Query 1: single exact lookup covering raw query words (for weights & exact hits), fused pairs, and split halves.
            HashSet<string> exactProbe = CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = database.FindWords(exactProbe);

            List<QueryToken> tokens = BuildTokens(rawGiven, rawFamily, exactRows);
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
                ? CollectAdjacentFusedTokens(tokens, t => slotByTokenIndex.ContainsKey(t.TokenIndex))
                : [];
            List<ResolvedFusedToken> resolvedFused = ResolveFusedTokens(slotTokens, fusedTokens, slotByTokenIndex);
            int minRequiredSlots = slotTokens.Count >= 2 ? 2 : 1;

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

                if (parameters.UseAmphoneBlocking && tok.Word.Length >= MinAmphoneWordLength && tok.PhoneticCode != null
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
                        OfferMatch(row.Id, slotId, NameBlockingChannels.Phonetic, tokWeight * Math.Max(0.05, phoneScore), tok.NameType, isRareSlot: false);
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
                if (parameters.UseAmphoneBlocking && tok.Word.Length >= MinAmphoneWordLength && tok.PhoneticCode != null) {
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

        // Collects raw query words, within-field adjacent fused pairs, and candidate split halves for a single exact lookup.
        private static HashSet<string> CollectExactProbeWords(string[] rawGiven, string[] rawFamily, bool includeSpacedFused) {
            var probe = new HashSet<string>(StringComparer.Ordinal);
            void CollectField(string[] field) {
                for (int i = 0; i < field.Length; i++) {
                    string w = field[i];
                    probe.Add(w);
                    if (!includeSpacedFused) continue;
                    if (i + 1 < field.Length && w.Length > 1 && field[i + 1].Length > 1) {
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

        // Generates candidate 2-part splits of a word (len >= 6) with left >= 2 and right >= 3.
        private static IEnumerable<(string Left, string Right)> EnumerateCandidateSplits(string word) {
            for (int splitAt = 2; splitAt <= word.Length - 3; splitAt++) {
                yield return (word[..splitAt], word[splitAt..]);
            }
        }

        // Qualifies a split pair: either both halves are at least 3 letters, or left is a known low-weight particle.
        private static bool IsQualifyingSplit(string left, NameWordRow leftRow, string right) =>
            (left.Length >= 3 && right.Length >= 3) || (leftRow.Weight < 1.0 && right.Length >= 2);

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

        // Appends classified tokens for one name field (unseen words default to substantive Weight = 1.0).
        private static void AddFieldTokens(string[] fieldWords, NameType nameType, Dictionary<string, NameWordRow> exactRows, List<QueryToken> target) {
            for (int i = 0; i < fieldWords.Length; i++) {
                string word = fieldWords[i];
                double weight = exactRows.TryGetValue(word, out NameWordRow? row) ? row.Weight : 1.0;
                bool isSubstantive = word.Length > 1 && weight >= 1.0;
                string simplified = PersonNameDatabase.SimplifiedKey(word);
                string? phonetic = word.Length >= MinAmphoneWordLength ? PersonNameDatabase.PhoneticCode(word) : null;
                target.Add(new QueryToken(target.Count, word, simplified, phonetic, nameType, i + 1, weight, isSubstantive));
            }
        }

        // Generates adjacent 2-word fused tokens strictly within one NameType (never crossing Given/Family), where at least
        // one of the two words is an anchor (a substantive word, or a word filling a slot).
        private static List<FusedQueryToken> CollectAdjacentFusedTokens(List<QueryToken> allTokens, Func<QueryToken, bool> isAnchor) {
            var result = new List<FusedQueryToken>();
            for (int i = 0; i < allTokens.Count - 1; i++) {
                QueryToken left = allTokens[i];
                QueryToken right = allTokens[i + 1];
                if (left.NameType != right.NameType) continue;
                if (left.Word.Length == 1 || right.Word.Length == 1) continue;
                if (!isAnchor(left) && !isAnchor(right)) continue;
                string fused = left.Word + right.Word;
                if (fused.Length > PersonNameDatabase.MaxWordLength) continue;
                result.Add(new FusedQueryToken(fused, PersonNameDatabase.SimplifiedKey(fused), left.NameType, left.TokenIndex, right.TokenIndex));
            }
            return result;
        }

        private static List<SplitWordMatch> BuildSplitPairs(
            Dictionary<string, NameWordRow> exactRows,
            List<QueryToken> slotTokens,
            Dictionary<int, int> slotByTokenIndex) {
            var pairs = new List<SplitWordMatch>();
            var dedupe = new HashSet<(int LeftId, int RightId, int SlotId)>();
            foreach (QueryToken tok in slotTokens) {
                if (tok.Word.Length < MinSplitWordLength) continue;
                int slotId = slotByTokenIndex[tok.TokenIndex];
                foreach ((string left, string right) in EnumerateCandidateSplits(tok.Word)) {
                    if (!exactRows.TryGetValue(left, out NameWordRow? leftRow)) continue;
                    if (!exactRows.TryGetValue(right, out NameWordRow? rightRow)) continue;
                    if (!IsQualifyingSplit(left, leftRow, right)) continue;
                    if (dedupe.Add((leftRow.Id, rightRow.Id, slotId))) {
                        pairs.Add(new SplitWordMatch(leftRow.Id, rightRow.Id, slotId, 0.98 * tok.Weight, tok.NameType));
                    }
                }
            }
            return pairs;
        }

        private sealed record QueryToken(
            int TokenIndex,
            string Word,
            string Simplified,
            string? PhoneticCode,
            NameType NameType,
            int Position,
            double Weight,
            bool IsSubstantive);

        private sealed record FusedQueryToken(
            string Word,
            string Simplified,
            NameType NameType,
            int LeftTokenIndex,
            int RightTokenIndex);

        private sealed record ResolvedFusedToken(
            string Word,
            string Simplified,
            NameType NameType,
            int PrimarySlot,
            bool IsFullFused);

        private sealed record NameBlockOutput(
            List<CandidatePerson> Candidates,
            bool Truncated,
            int ExpandedWordCount,
            int FilteredPhoneticWordCount,
            string? Notice) {
            public static NameBlockOutput Empty(string notice) => new([], false, 0, 0, notice);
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
