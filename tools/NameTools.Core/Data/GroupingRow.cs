// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Globalization;

namespace SoftWx.Match {
    /// <summary>Why one simplified key is grouped to another.</summary>
    public enum GroupingReason {
        /// <summary>A spelling variant, such as Catherine and Kathryn.</summary>
        Spelling,
        /// <summary>A nickname, such as Bill for William.</summary>
        Nickname,
        /// <summary>The same name in another language, such as Miguel for Michael.</summary>
        Cultural,
        /// <summary>An abbreviation, such as Wm for William.</summary>
        Abbreviation,
    }

    /// <summary>One row of a groupings file: links the <see cref="Simplified"/> key to the
    /// <see cref="Main"/> key, the key of the name's canonical spelling.</summary>
    /// <param name="Main">The main (canonical) simplified key.</param>
    /// <param name="Simplified">The member simplified key.</param>
    /// <param name="Similarity">How alike the two names are: above 0 and up to 1, with two decimals.</param>
    /// <param name="Reason">Why the two are linked.</param>
    /// <param name="MainExample">A common word with the main key, such as <c>michael</c> for <c>michel</c>.</param>
    /// <param name="Example">A common word with the member key.</param>
    /// <param name="Note">An optional note.</param>
    /// <param name="Reviewed">The day a person last reviewed the row (saving it in the Grouper counts), or
    /// <see langword="null"/> if it has not been reviewed since it was added or last changed by ingesting.</param>
    public sealed record GroupingRow(string Main, string Simplified, decimal Similarity, GroupingReason Reason,
            string MainExample, string Example, string Note, DateOnly? Reviewed = null) {

        /// <summary>The format of a review date in the file, such as <c>2026-12-10</c>.</summary>
        public const string ReviewedFormat = "yyyy-MM-dd";

        /// <summary>The reasons, in the order the apps list them.</summary>
        public static GroupingReason[] Reasons { get; } = Enum.GetValues<GroupingReason>();

        /// <summary>Gets the default similarity for a reason: Spelling 0.95, Nickname 0.90, Cultural 0.85,
        /// Abbreviation 0.85.</summary>
        /// <param name="reason">The reason.</param>
        /// <returns>The reason's default similarity.</returns>
        public static decimal DefaultSimilarity(GroupingReason reason) => reason switch {
            GroupingReason.Spelling => 0.95m,
            GroupingReason.Nickname => 0.90m,
            _ => 0.85m,
        };

        /// <summary>Parses a reason name, ignoring case and surrounding spaces.</summary>
        /// <param name="text">The reason name.</param>
        /// <param name="reason">The parsed reason.</param>
        /// <returns><see langword="true"/> if <paramref name="text"/> names a reason.</returns>
        public static bool TryParseReason(string? text, out GroupingReason reason) {
            string trimmed = text?.Trim() ?? "";
            foreach (var candidate in Reasons) {
                if (string.Equals(trimmed, candidate.ToString(), StringComparison.OrdinalIgnoreCase)) {
                    reason = candidate;
                    return true;
                }
            }
            reason = default;
            return false;
        }

        /// <summary>Whether a similarity is valid: above 0 and up to 1, with at most two decimals.</summary>
        /// <param name="similarity">The similarity.</param>
        /// <returns><see langword="true"/> if valid.</returns>
        public static bool IsValidSimilarity(decimal similarity) =>
            similarity > 0m && similarity <= 1m && similarity == Math.Round(similarity, 2);

        /// <summary>Parses a similarity written with <c>.</c> as the decimal point: above 0 and up to 1,
        /// with at most two decimals.</summary>
        /// <param name="text">The similarity text, such as <c>0.85</c>.</param>
        /// <param name="similarity">The parsed similarity.</param>
        /// <returns><see langword="true"/> if <paramref name="text"/> is a valid similarity.</returns>
        public static bool TryParseSimilarity(string? text, out decimal similarity) {
            if (decimal.TryParse(text?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out similarity)
                && IsValidSimilarity(similarity)) {
                return true;
            }
            similarity = 0m;
            return false;
        }

        /// <summary>Formats a similarity as written in the file: two decimals with <c>.</c>.</summary>
        /// <param name="similarity">The similarity.</param>
        /// <returns>The similarity text, such as <c>0.85</c>.</returns>
        public static string FormatSimilarity(decimal similarity) => similarity.ToString("0.00", CultureInfo.InvariantCulture);

        /// <summary>Formats a review date as written in the file: <c>yyyy-MM-dd</c>, or empty if none.</summary>
        /// <param name="reviewed">The date, or <see langword="null"/>.</param>
        /// <returns>The text, such as <c>2026-12-10</c>.</returns>
        public static string FormatReviewed(DateOnly? reviewed) =>
            reviewed?.ToString(ReviewedFormat, CultureInfo.InvariantCulture) ?? "";

        /// <summary>Parses a review date written as <c>yyyy-MM-dd</c>. Empty text means not reviewed.</summary>
        /// <param name="text">The text.</param>
        /// <param name="reviewed">The date, or <see langword="null"/> if the text is empty.</param>
        /// <returns><see langword="true"/> if the text is empty or a valid date.</returns>
        public static bool TryParseReviewed(string? text, out DateOnly? reviewed) {
            reviewed = null;
            string trimmed = text?.Trim() ?? "";
            if (trimmed.Length == 0) return true;
            if (!DateOnly.TryParseExact(trimmed, ReviewedFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return false;
            reviewed = date;
            return true;
        }

        /// <summary>Whether another row says the same thing as this one: the same keys, similarity, reason,
        /// examples and note. The review date is not compared.</summary>
        /// <param name="other">The other row.</param>
        /// <returns><see langword="true"/> if only the review dates (if anything) differ.</returns>
        public bool SameContent(GroupingRow other) => this with { Reviewed = null } == other with { Reviewed = null };

        /// <summary>Whether this row links the given keys.</summary>
        /// <param name="main">The main key.</param>
        /// <param name="simplified">The member key.</param>
        /// <returns><see langword="true"/> if both keys match.</returns>
        public bool HasKeys(string main, string simplified) =>
            string.Equals(Main, main, StringComparison.Ordinal) && string.Equals(Simplified, simplified, StringComparison.Ordinal);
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
