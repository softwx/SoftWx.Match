// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Compares the spelling of two words with a <c>SoftWx.Match</c> similarity function, such as
    /// <c>Similarity.DamerauOSA</c>, <c>Similarity.JaroWinkler</c>, or <c>Similarity.Editex</c>.</summary>
    /// <param name="method">The method to report for a match.</param>
    /// <param name="similarity">The function, given the two words and the lowest similarity worth finding. It returns -1
    /// when the similarity is below that.</param>
    /// <param name="penalty">The amount subtracted from every similarity.</param>
    public sealed class SimilarityComparer(
        WordMatchMethod method,
        Func<string, string, double, double> similarity,
        double penalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (1.0 - penalty <= mustBeat) return WordPairScore.None;
            double raw = similarity(query.Word, candidate.Word, Math.Min(1.0, mustBeat + penalty));
            return raw > 0.0
                ? new WordPairScore(SearchParameters.ApplyPenalty(raw, penalty), method)
                : WordPairScore.None;
        }
    }
}
