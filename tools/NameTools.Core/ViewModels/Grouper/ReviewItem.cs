// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match {
    /// <summary>One mapping in the Grouper's review list.</summary>
    /// <param name="Row">The mapping.</param>
    public sealed record ReviewItem(GroupingRow Row) {
        /// <summary>The example words, such as <c>michael → mike</c> (the keys when a row has none).</summary>
        public string Names => $"{(Row.MainExample.Length > 0 ? Row.MainExample : Row.Main)} → {(Row.Example.Length > 0 ? Row.Example : Row.Simplified)}";

        /// <summary>The keys, reason and similarity, and the review date if any, such as
        /// <c>michel → mike · Nickname 0.90 · reviewed 2026-12-10</c>.</summary>
        public string Details => $"{Row.Main} → {Row.Simplified} · {Row.Reason} {GroupingRow.FormatSimilarity(Row.Similarity)}"
            + (Row.Reviewed is { } d ? $" · reviewed {GroupingRow.FormatReviewed(d)}" : "");

        /// <summary>Whether the mapping has been reviewed.</summary>
        public bool IsReviewed => Row.Reviewed != null;
    }
}
