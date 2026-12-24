// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Collections.Generic;

namespace SoftWx.Match {
    /// <summary>How similar one method finds a pair of words.</summary>
    /// <param name="Method">The method.</param>
    /// <param name="RawSimilarity">The method's own similarity, 0 to 1, before its penalty.</param>
    /// <param name="Penalty">The method's confidence penalty.</param>
    /// <param name="Explanation">How the raw similarity was reached.</param>
    /// <param name="Included">Whether the method is included in searches; an excluded method is still worked out
    /// here, to show what it would give, but cannot be <see cref="MatchDetail.Best"/>.</param>
    public sealed record MethodSimilarity(MatchMethod Method, double RawSimilarity, double Penalty, string Explanation, bool Included = true) {
        /// <summary>The similarity after the penalty: <see cref="RawSimilarity"/> − <see cref="Penalty"/>, or 0 if that is below 0.</summary>
        public double Similarity => MatchAdjustments.Apply(RawSimilarity, Penalty);
    }

    /// <summary>How similar every method finds a pair of words.</summary>
    /// <param name="Input">The normalized search word.</param>
    /// <param name="InputKey">The search word's simplified key.</param>
    /// <param name="Candidate">The word it was compared with.</param>
    /// <param name="Methods">Each method's similarity, in <see cref="MatchMethod"/> order.</param>
    /// <param name="Best">The included method with the highest similarity after penalties, or <see langword="null"/>
    /// if every method is excluded.</param>
    public sealed record MatchDetail(string Input, string InputKey, NameWord Candidate,
        IReadOnlyList<MethodSimilarity> Methods, MethodSimilarity? Best);
}
