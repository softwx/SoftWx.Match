// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>How similar every method finds the selected match, ready to show.</summary>
    public sealed class MatchDetailView {
        /// <summary>Creates the view from a <see cref="MatchDetail"/>.</summary>
        /// <param name="detail">The similarities.</param>
        public MatchDetailView(MatchDetail detail) {
            ArgumentNullException.ThrowIfNull(detail);
            var c = detail.Candidate;
            Heading = $"{detail.Input} → {c.Word}";
            Keys = $"Simplified: {Show(detail.InputKey)} → {Show(c.Key)}";
            Counts = $"{c.Word}: {c.Given:N0} given / {c.Family:N0} family";
            Methods = [.. detail.Methods.Select(m => new MethodLine(m, m == detail.Best))];
            Best = detail.Best is { } best ? $"Best: {best.Method.DisplayName()} {MatchRow.FormatSimilarity(best.Similarity)}"
                : "Best: none (every method is unchecked)";
        }

        /// <summary>The two words, such as <c>william → bill</c>.</summary>
        public string Heading { get; }

        /// <summary>Both simplified keys.</summary>
        public string Keys { get; }

        /// <summary>The matching word's counts.</summary>
        public string Counts { get; }

        /// <summary>Each method's similarity and explanation.</summary>
        public IReadOnlyList<MethodLine> Methods { get; }

        /// <summary>The winning method and similarity.</summary>
        public string Best { get; }

        private static string Show(string key) => key.Length > 0 ? key : "{none}";
    }

    /// <summary>One method's line in the detail panel.</summary>
    /// <param name="Result">The method's result.</param>
    /// <param name="IsBest">Whether this method gave the match's similarity.</param>
    public sealed record MethodLine(MethodSimilarity Result, bool IsBest) {
        /// <summary>The method's name.</summary>
        public string Name => Result.Method.DisplayName();

        /// <summary>The calculation, such as <c>0.9000 − 0.15 = 0.7500</c>, marked <c>(not in list)</c> if the
        /// method is unchecked.</summary>
        public string Calculation => $"{MatchRow.FormatSimilarity(Result.RawSimilarity)} − {MatchAdjustments.Format(Result.Penalty)} = {MatchRow.FormatSimilarity(Result.Similarity)}"
            + (Result.Included ? "" : " (not in list)");

        /// <summary>Whether the method is included in the list.</summary>
        public bool IsIncluded => Result.Included;

        /// <summary>How the raw similarity was reached.</summary>
        public string Explanation => Result.Explanation;
    }
}
