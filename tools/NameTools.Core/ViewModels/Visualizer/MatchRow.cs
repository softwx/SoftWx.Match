// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Globalization;

namespace SoftWx.Match {
    /// <summary>One line of the results list.</summary>
    /// <param name="Rank">The 1-based rank.</param>
    /// <param name="NameWord">The matching word, with its key and counts.</param>
    /// <param name="SimilarityValue">The similarity after penalties.</param>
    /// <param name="Method">The name of the method that gave the similarity, or <c>Exact</c> for the typed word itself.</param>
    public sealed record MatchRow(int Rank, NameWord NameWord, double SimilarityValue, string Method) {
        /// <summary>The matching word.</summary>
        public string Word => NameWord.Word;

        /// <summary>The word's simplified key.</summary>
        public string Key => NameWord.Key;

        /// <summary>The similarity after penalties, such as <c>0.9600</c>.</summary>
        public string Similarity => FormatSimilarity(SimilarityValue);

        /// <summary>The word's popularity (given plus family count).</summary>
        public string Popularity => NameWord.Popularity.ToString("N0", CultureInfo.CurrentCulture);

        // A similarity as the results list and the detail pane show it, such as 0.9600.
        internal static string FormatSimilarity(double value) => value.ToString("0.0000", CultureInfo.InvariantCulture);
    }
}
