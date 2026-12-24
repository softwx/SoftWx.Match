// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that sound alike, meaning they have the same <c>Amphone</c> code.</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    public sealed class AmphoneComparer(double penalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            return !string.IsNullOrEmpty(query.PhoneticCode)
                && string.Equals(query.PhoneticCode, candidate.PhoneticCode, StringComparison.Ordinal)
                ? new WordPairScore(SearchParameters.ApplyPenalty(1.0, penalty), WordMatchMethod.Amphone)
                : WordPairScore.None;
        }
    }
}
