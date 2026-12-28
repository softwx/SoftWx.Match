// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Collections.Generic;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words linked by a reviewed name group, such as Bill and William. The similarity is the link's, a little
    /// lower for spelling links when the words are spelled differently. Initials and generation suffixes never match (see
    /// <see cref="WordMatchingRules.CanUseNameGroup"/>).</summary>
    /// <param name="groupLinks">The links, keyed by the query word's and candidate word's simplified keys, or
    /// <see langword="null"/> for none.</param>
    /// <param name="penalty">The amount subtracted from every link's similarity.</param>
    public sealed class NameGroupComparer(
        IReadOnlyDictionary<(string QuerySimplified, string CandidateSimplified), GroupLink>? groupLinks,
        double penalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (groupLinks == null
                || !WordMatchingRules.CanUseNameGroup(query.Word)
                || !WordMatchingRules.CanUseNameGroup(candidate.Word)
                || !groupLinks.TryGetValue((query.Simplified, candidate.Simplified), out GroupLink link)) {
                return WordPairScore.None;
            }

            // A spelling link means that two keys hold spellings of one name, so its words lose as much for being spelled
            // differently as words with the same key do. Otherwise, a word could match one with a linked key better than a closer
            // spelling with its own key. The other kinds of link aren't about spelling, such as Bill and William.
            double similarity = link.Reason == SearchParameters.GroupReasonSpelling
                ? link.Similarity * SimplifiedNameComparer.SameKeySimilarity(query.Word, candidate.Word)
                : link.Similarity;
            return new WordPairScore(SearchParameters.ApplyPenalty(similarity, penalty), WordMatchMethod.NameGroup, link.Reason);
        }
    }
}
