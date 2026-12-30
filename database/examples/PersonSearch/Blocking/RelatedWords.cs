// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;

namespace SoftWx.Match.PersonSearch {
    // The stored words related to the words of a search (Query 2), for BirthdateBlocker and NameBlocker. Looks up and
    // returns only what WordMatchingRules allows for both words. Name-group links too weak to match when scored are
    // kept, because the two words may be spelled alike enough to match anyway (Ian and Ivan).
    internal sealed class RelatedWords {
        private readonly ExpandedWords expanded;
        private readonly double amphonePenalty;

        private RelatedWords(ExpandedWords expanded, double amphonePenalty) {
            this.expanded = expanded;
            this.amphonePenalty = amphonePenalty;
        }

        // Finds the stored words related to 'tokens' by simplified key, name group, or sound, and those related to
        // 'fusedTokens' by simplified key or name group. Joined words match in the same ways when they are scored.
        public static RelatedWords LookUp(
            ISearchDatabase database,
            IEnumerable<QueryToken> tokens,
            IEnumerable<FusedQueryToken> fusedTokens,
            SearchParameters parameters) {
            var simplifiedKeys = new HashSet<string>(StringComparer.Ordinal);
            var groupKeys = new HashSet<string>(StringComparer.Ordinal);
            var phoneticQueries = new HashSet<(string Code, string Simplified)>();
            List<string> groupReasons = parameters.GetEnabledGroupReasons();

            foreach (QueryToken tok in tokens) {
                if (WordMatchingRules.CanUseSimplified(tok.Word)) simplifiedKeys.Add(tok.Simplified);
                if (WordMatchingRules.CanUseNameGroup(tok.Word) && groupReasons.Count > 0) groupKeys.Add(tok.Simplified);
                if (parameters.UseAmphoneBlocking && tok.PhoneticCode != null) {
                    phoneticQueries.Add((tok.PhoneticCode, tok.Simplified));
                }
            }
            foreach (FusedQueryToken fused in fusedTokens) {
                simplifiedKeys.Add(fused.Simplified);
                if (groupReasons.Count > 0) groupKeys.Add(fused.Simplified);
            }

            // There are no phonetic queries without simplified keys, because words need more letters for those.
            ExpandedWords expanded = simplifiedKeys.Count > 0 || groupKeys.Count > 0
                ? database.ExpandWords(simplifiedKeys, groupKeys, groupReasons, phoneticQueries)
                : new ExpandedWords([], [], []);
            return new RelatedWords(expanded, parameters.AmphonePenalty);
        }

        // The rules are checked again for the token here, because another word of the search can have the same simplified
        // key but be longer ("An Ann").
        public List<NameWordRow> WithSameKey(QueryToken tok) => WordMatchingRules.CanUseSimplified(tok.Word)
            ? WithSameKey(tok.Simplified)
            : [];

        // For two words of the search joined into one, which are always long enough.
        public List<NameWordRow> WithSameKey(string fusedKey) =>
            (expanded.BySimplified.GetValueOrDefault(fusedKey) ?? [])
                .Where(row => WordMatchingRules.CanUseSimplified(row.Word))
                .ToList();

        public List<(NameWordRow Row, double GroupSim)> InSameNameGroup(QueryToken tok) => WordMatchingRules.CanUseNameGroup(tok.Word)
            ? InSameNameGroup(tok.Simplified)
            : [];

        // For two words of the search joined into one, which are always long enough.
        public List<(NameWordRow Row, double GroupSim)> InSameNameGroup(string fusedKey) =>
            (expanded.ByGroupKey.GetValueOrDefault(fusedKey) ?? [])
                .Where(linked => WordMatchingRules.CanUseNameGroup(linked.Row.Word))
                .ToList();

        // Leaves out words with the same simplified key. The similarity is the one scoring gives, after the penalty. The
        // caller must leave out words below SearchParameters.MinWordMatchSimilarity, because scoring won't match them.
        public List<(NameWordRow Row, double Similarity)> ThatSoundAlike(QueryToken tok) => tok.PhoneticCode != null
            ? (expanded.ByPhoneticQuery.GetValueOrDefault((tok.PhoneticCode, tok.Simplified)) ?? [])
                .Where(row => WordMatchingRules.CanUseAmphone(row.Word))
                .Select(row => (row, AmphoneComparer.SameCodeSimilarity(tok.Word, row.Word, amphonePenalty)))
                .ToList()
            : [];
    }
}
