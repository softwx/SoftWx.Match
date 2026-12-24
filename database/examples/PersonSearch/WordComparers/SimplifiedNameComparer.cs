// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that have the same simplified key, such as Catherine and Katherine.</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    /// <param name="shortKeyPenalty">Gives the extra penalty for a simplified key's length, because short keys match more
    /// unrelated words.</param>
    public sealed class SimplifiedNameComparer(double penalty, Func<int, double> shortKeyPenalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (query.Simplified.Length == 0
                || !string.Equals(query.Simplified, candidate.Simplified, StringComparison.Ordinal)) {
                return WordPairScore.None;
            }
            double totalPenalty = penalty + shortKeyPenalty(query.Simplified.Length);
            return new WordPairScore(SearchParameters.ApplyPenalty(1.0, totalPenalty), WordMatchMethod.SimplifiedName);
        }
    }
}
