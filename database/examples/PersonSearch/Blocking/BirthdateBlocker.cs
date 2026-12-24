// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    // Finds the people to score in a search with a birthdate: everyone born on that date, and people born on a near-miss
    // date who share a name word with the search.
    internal static class BirthdateBlocker {
        // Finds the stored words that count as shared with the search: the same word, or one related to it by simplified
        // key, name group, or sound. People born on a near-miss date need at least one of them.
        public static HashSet<int> FindSharedNameWords(
            ISearchDatabase database,
            string stdGiven,
            string stdFamily,
            SearchParameters parameters) {
            string[] rawGiven = SearchWords.DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdGiven));
            string[] rawFamily = SearchWords.DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdFamily));
            if (rawGiven.Length == 0 && rawFamily.Length == 0) return [];

            // Query 1: fetch exact NameWord rows for all raw words, candidate fused pairs, and candidate split halves in one shot.
            HashSet<string> exactProbe = SearchWords.CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = database.FindWords(exactProbe);

            List<QueryToken> tokens = SearchWords.BuildTokens(rawGiven, rawFamily, exactRows);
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
                if (parameters.UseAmphoneBlocking && tok.PhoneticCode != null) {
                    phoneticQueries.Add((tok.PhoneticCode, tok.Simplified));
                }
            }

            if (parameters.UseSpacedFusedBlocking) {
                // Fused pairs expand via Exact + Simplified only (never Name Groups).
                foreach (FusedQueryToken ft in SearchWords.CollectAdjacentFusedTokens(tokens, t => t.IsSubstantive)) {
                    if (exactRows.TryGetValue(ft.Word, out NameWordRow? row)) matchedIds.Add(row.Id);
                    simplifiedKeys.Add(ft.Simplified);
                }
                // For particle-prefixed fused words (e.g. "Vanderberg"), include only the non-particle stem (never the particle alone).
                foreach (QueryToken tok in activeTokens) {
                    if (tok.Word.Length < SearchWords.MinSplitWordLength) continue;
                    foreach ((string left, string right) in SearchWords.EnumerateCandidateSplits(tok.Word)) {
                        if (!exactRows.TryGetValue(left, out NameWordRow? leftRow)) continue;
                        if (!exactRows.TryGetValue(right, out NameWordRow? rightRow)) continue;
                        if (leftRow.Weight < 1.0) matchedIds.Add(rightRow.Id);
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
        public static List<CandidatePerson> FindPeople(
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
    }
}
