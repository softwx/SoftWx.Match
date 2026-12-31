// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;

namespace SoftWx.Match.PersonSearch {
    /// <summary>How a candidate birthdate matches a search birthdate. Enum order breaks ties among equal-scoring variants.</summary>
    public enum BirthdateMatchKind {
        /// <summary>Exact match on year, month, and day.</summary>
        Exact = 0,
        /// <summary>Day and month are transposed (e.g., 1990-04-12 vs. 1990-12-04).</summary>
        TransposedDayMonth = 1,
        /// <summary>Two-digit day digits are transposed without zero-padded swaps (e.g., 12 vs. 21, 13 vs. 31).</summary>
        TransposedDayDigits = 2,
        /// <summary>Last two digits of the year are transposed (e.g., 1978 vs. 1987).</summary>
        TransposedYearDigits = 3,
        /// <summary>Day is off by 1 within the same month and year (no boundary crossing).</summary>
        DayOffByOne = 4,
        /// <summary>Month is off by 1 within the same year (no boundary crossing).</summary>
        MonthOffByOne = 5,
        /// <summary>Year is off by 1 with the same month and day.</summary>
        YearOffByOne = 6,
        /// <summary>Year is off by 10 in the same century, with the same month and day (a typo in the decade digit,
        /// e.g., 1975 vs. 1985).</summary>
        YearOffByTen = 7,
        /// <summary>The search birthdate is in the future, and the candidate's is 100 years earlier (e.g., 2030 entered for 1930).</summary>
        CenturyOff = 8
    }

    /// <summary>One valid birthdate variant generated from a search birthdate.</summary>
    /// <param name="Date">The variant calendar date.</param>
    /// <param name="Kind">Which rule produced this variant.</param>
    /// <param name="Score">Configured score (0..1) for this variant.</param>
    public sealed record BirthdateVariant(DateOnly Date, BirthdateMatchKind Kind, double Score);

    /// <summary>Reads the birthdate entered for a search, and lists the dates to look for: that one, and those it could have
    /// been if it was mistyped. A day or month that is off by 1 never moves into another month or year.</summary>
    public static class BirthdateVariants {
        private static readonly string[] AcceptedDateFormats = [SearchConstants.IsoDateFormat, "M/d/yyyy"];

        /// <summary>Parses a birthdate entered in <c>YYYY-MM-DD</c> or <c>M/d/yyyy</c> format.</summary>
        /// <param name="text">The raw user input.</param>
        /// <param name="date">The parsed date on success.</param>
        /// <returns><see langword="true"/> if parsed cleanly.</returns>
        public static bool TryParseInput(string? text, out DateOnly date) {
            if (string.IsNullOrWhiteSpace(text)) {
                date = default;
                return false;
            }
            return DateOnly.TryParseExact(
                text.Trim(),
                AcceptedDateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out date);
        }

        /// <summary>Generates all enabled, valid, distinct birthdate variants for <paramref name="birthdate"/>,
        /// keeping the highest-scoring (and highest-priority enum order on ties) rule when two rules yield the same date.</summary>
        /// <param name="birthdate">The search birthdate.</param>
        /// <param name="parameters">The active search parameters.</param>
        /// <param name="today">The date that decides whether <paramref name="birthdate"/> is in the future
        /// (for <see cref="BirthdateMatchKind.CenturyOff"/>); defaults to the current date.</param>
        /// <returns>The deduplicated list of variants (always starting with <see cref="BirthdateMatchKind.Exact"/>).</returns>
        public static IReadOnlyList<BirthdateVariant> GetVariants(DateOnly birthdate, SearchParameters parameters, DateOnly? today = null) {
            ArgumentNullException.ThrowIfNull(parameters);
            var byDate = new Dictionary<DateOnly, BirthdateVariant>(12);

            // Adds a date, unless its rule is turned off (a score of 0) or there is no such date.
            void Offer(int y, int m, int d, BirthdateMatchKind kind, double score) {
                if (score <= 0.0 || y is < 1 or > 9999 || m is < 1 or > 12 || d < 1 || d > DateTime.DaysInMonth(y, m)) return;
                var candidate = new DateOnly(y, m, d);
                if (!byDate.TryGetValue(candidate, out BirthdateVariant? existing)
                    || score > existing.Score
                    || (score == existing.Score && kind < existing.Kind)) {
                    byDate[candidate] = new BirthdateVariant(candidate, kind, score);
                }
            }

            (int year, int month, int day) = birthdate;
            Offer(year, month, day, BirthdateMatchKind.Exact, 1.0);
            Offer(year, day, month, BirthdateMatchKind.TransposedDayMonth, parameters.BirthdateTransposedDayMonthScore);

            // Strictly two non-zero digits (no zero-padded swaps like 01 <-> 10 or 20 <-> 02).
            if (day >= 10 && day % 10 != 0) {
                Offer(year, month, SwapDigits(day), BirthdateMatchKind.TransposedDayDigits, parameters.BirthdateTransposedDayDigitsScore);
            }

            // Swaps last two year digits, keeping century intact (e.g. 1978 ↔ 1987).
            int yearInCentury = year % 100;
            Offer(year - yearInCentury + SwapDigits(yearInCentury), month, day,
                BirthdateMatchKind.TransposedYearDigits, parameters.BirthdateTransposedYearDigitsScore);

            // Off by 1 (no boundary crossing: models adjacent-key typing mistakes on the top row)
            double offByOneScore = parameters.BirthdateOffByOneScore;
            Offer(year, month, day - 1, BirthdateMatchKind.DayOffByOne, offByOneScore);
            Offer(year, month, day + 1, BirthdateMatchKind.DayOffByOne, offByOneScore);
            Offer(year, month - 1, day, BirthdateMatchKind.MonthOffByOne, offByOneScore);
            Offer(year, month + 1, day, BirthdateMatchKind.MonthOffByOne, offByOneScore);
            Offer(year - 1, month, day, BirthdateMatchKind.YearOffByOne, offByOneScore);
            Offer(year + 1, month, day, BirthdateMatchKind.YearOffByOne, offByOneScore);

            // Off by 10: a typo in the decade digit of the year. The century must stay the same, because 1995 and 2005
            // differ in three digits.
            double offByTenScore = parameters.BirthdateYearOffByTenScore;
            if (yearInCentury >= 10) Offer(year - 10, month, day, BirthdateMatchKind.YearOffByTen, offByTenScore);
            if (yearInCentury < 90) Offer(year + 10, month, day, BirthdateMatchKind.YearOffByTen, offByTenScore);

            // A birthdate in the future is certainly wrong; the likeliest reading is the wrong century (2030 for 1930).
            if (birthdate > (today ?? DateOnly.FromDateTime(DateTime.Today))) {
                Offer(year - 100, month, day, BirthdateMatchKind.CenturyOff, parameters.BirthdateCenturyScore);
            }

            var result = new List<BirthdateVariant>(byDate.Values);
            result.Sort((a, b) => {
                int byScore = b.Score.CompareTo(a.Score);
                if (byScore != 0) return byScore;
                int byKind = a.Kind.CompareTo(b.Kind);
                return byKind != 0 ? byKind : a.Date.CompareTo(b.Date);
            });
            return result;
        }

        private static int SwapDigits(int twoDigits) => twoDigits % 10 * 10 + twoDigits / 10;
    }
}
