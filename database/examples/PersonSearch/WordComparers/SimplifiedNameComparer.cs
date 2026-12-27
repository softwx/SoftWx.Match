// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that have the same simplified key, such as Catherine and Katherine. Words too short for that,
    /// and generation suffixes, never match (see <see cref="WordMatchingRules.CanUseSimplified"/>).</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    public sealed class SimplifiedNameComparer(double penalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            return query.Simplified.Length > 0
                && string.Equals(query.Simplified, candidate.Simplified, StringComparison.Ordinal)
                && WordMatchingRules.CanUseSimplified(query.Word)
                && WordMatchingRules.CanUseSimplified(candidate.Word)
                ? new WordPairScore(SearchParameters.ApplyPenalty(1.0, penalty), WordMatchMethod.SimplifiedName)
                : WordPairScore.None;
        }
    }
}
