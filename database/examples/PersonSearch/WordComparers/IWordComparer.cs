// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match.PersonSearch {
    /// <summary>One way to compare two full name words, such as by spelling or by sound.</summary>
    /// <remarks>Each comparer is given its own settings when it is created. <see cref="WordSimilarityScorer"/> tries every
    /// comparer in its list and keeps the best result.</remarks>
    public interface IWordComparer {
        /// <summary>Compares two different words of two or more letters.</summary>
        /// <param name="query">The word from the search.</param>
        /// <param name="candidate">The word from the stored name.</param>
        /// <param name="mustBeat">The best similarity found so far. A slow comparer can stop early when it can't beat
        /// it; others can ignore it.</param>
        /// <returns>The similarity after this comparer's penalty, or <see cref="WordPairScore.None"/> if the words don't
        /// match.</returns>
        WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat);
    }
}
