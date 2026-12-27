// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that sound alike and are spelled alike, such as Stephen and Steven: they have the same
    /// <c>Amphone</c> code, and their <c>DamerauOSA</c> similarity is high enough. Without the second check, Dawn would match
    /// Tony. Words too short for that, and generation suffixes, never match (see
    /// <see cref="WordMatchingRules.CanUseAmphone"/>).</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    /// <param name="minDamerau">The lowest <c>DamerauOSA</c> similarity (0..1) that counts as spelled alike.</param>
    public sealed class AmphoneComparer(double penalty, double minDamerau) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (string.IsNullOrEmpty(query.PhoneticCode)
                || !string.Equals(query.PhoneticCode, candidate.PhoneticCode, StringComparison.Ordinal)
                || !WordMatchingRules.CanUseAmphone(query.Word)
                || !WordMatchingRules.CanUseAmphone(candidate.Word)) {
                return WordPairScore.None;
            }
            double score = SearchParameters.ApplyPenalty(1.0, penalty);
            return score > mustBeat && Similarity.DamerauOSA(query.Word, candidate.Word) >= minDamerau
                ? new WordPairScore(score, WordMatchMethod.Amphone)
                : WordPairScore.None;
        }
    }
}
