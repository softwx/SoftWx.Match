// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
/*
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
*/
