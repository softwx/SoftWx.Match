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
        // Finds the stored words that count as shared with the search: the same word, one related to it by simplified key,
        // name group, or sound, or part of it when it may be two words joined. People born on a near-miss date need at least
        // one of them.
        public static HashSet<int> FindSharedNameWords(
            ISearchDatabase database,
            string stdGiven,
            string stdFamily,
            SearchParameters parameters) {
            (List<QueryToken> tokens, Dictionary<string, NameWordRow> exactRows) =
                SearchWords.LookUp(database, stdGiven, stdFamily, parameters);
            if (tokens.Count == 0) return [];

            var substantive = tokens.Where(t => t.IsSubstantive).ToList();
            // When a user enters only an initial or particle alongside a birthdate (e.g., "J." + DOB), keep exact token matching.
            List<QueryToken> activeTokens = substantive.Count > 0 ? substantive : tokens;

            // Fused pairs match by the same word, simplified key, or name group, but never by sound.
            List<FusedQueryToken> fusedTokens = parameters.UseSpacedFusedBlocking
                ? SearchWords.CollectAdjacentFusedTokens(tokens, t => t.IsSubstantive)
                : [];

            // Query 2: find the stored words related to these by simplified key, name group, or sound.
            RelatedWords related = RelatedWords.LookUp(database, activeTokens, fusedTokens, parameters);

            var matchedIds = new HashSet<int>();
            foreach (QueryToken tok in activeTokens) {
                if (exactRows.TryGetValue(tok.Word, out NameWordRow? exactRow)) matchedIds.Add(exactRow.Id);
                foreach (NameWordRow row in related.WithSameKey(tok)) matchedIds.Add(row.Id);
                foreach ((NameWordRow row, _) in related.InSameNameGroup(tok)) matchedIds.Add(row.Id);
                foreach ((NameWordRow row, double similarity) in related.ThatSoundAlike(tok)) {
                    if (similarity >= parameters.MinWordMatchSimilarity) matchedIds.Add(row.Id);
                }
            }
            foreach (FusedQueryToken fused in fusedTokens) {
                if (exactRows.TryGetValue(fused.Word, out NameWordRow? exactRow)) matchedIds.Add(exactRow.Id);
                foreach (NameWordRow row in related.WithSameKey(fused.Simplified)) matchedIds.Add(row.Id);
                foreach ((NameWordRow row, _) in related.InSameNameGroup(fused.Simplified)) matchedIds.Add(row.Id);
            }

            if (parameters.UseSpacedFusedBlocking) {
                // For a word that may be two joined, such as "kathleenjoseph", include only the rarer of the two. Everyone with
                // both has it, and it brings in the fewest others. After a particle, as in "vanderberg", include the other part.
                foreach (QueryToken tok in activeTokens) {
                    foreach ((NameWordRow left, NameWordRow right) in SearchWords.FindStoredSplits(tok.Word, exactRows)) {
                        bool useRight = left.Weight < SearchConstants.FullWordWeight || right.Frequency < left.Frequency;
                        matchedIds.Add(useRight ? right.Id : left.Id);
                    }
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
