// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Collections.Generic;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words linked by a reviewed name group, such as Bill and William. Initials and generation suffixes
    /// never match (see <see cref="WordMatchingRules.CanUseNameGroup"/>).</summary>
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
            return new WordPairScore(
                SearchParameters.ApplyPenalty(link.Similarity, penalty), WordMatchMethod.NameGroup, link.Reason);
        }
    }
}
