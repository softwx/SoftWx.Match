// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match {
    /// <summary>The simplified key shown under a name, with its bucket's counts.</summary>
    /// <param name="Key">The key, or <c>{none}</c>.</param>
    /// <param name="HasKey">Whether there is a key (the view emphasizes it).</param>
    /// <param name="Counts">The bucket's counts, such as <c>(1,234: 1,000g / 234f)</c>, or empty.</param>
    public sealed record NameHeader(string Key, bool HasKey, string Counts) {
        /// <summary>No key.</summary>
        public static NameHeader None { get; } = new("{none}", false, "");

        /// <summary>Builds a header for <paramref name="key"/> using bucket counts from <paramref name="counts"/>.</summary>
        /// <param name="counts">The loaded word counts.</param>
        /// <param name="key">The simplified key.</param>
        /// <returns>The header, or <see cref="None"/> when <paramref name="key"/> is empty.</returns>
        public static NameHeader ForKey(WordCounts counts, string key) {
            ArgumentNullException.ThrowIfNull(counts);
            if (string.IsNullOrEmpty(key)) return None;
            var totals = counts.GetTotals(key);
            string bucketCounts = !counts.IsLoaded ? ""
                : totals.Total == 0 ? "(no count)"
                : $"({totals.Total:N0}: {totals.Given:N0}g / {totals.Family:N0}f)";
            return new NameHeader(key, true, bucketCounts);
        }
    }
}
