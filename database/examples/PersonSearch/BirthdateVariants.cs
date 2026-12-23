// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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

    /// <summary>Generates valid exact and fuzzy birthdate variants without crossing month or year boundaries on
    /// off-by-1 edits, and parses user birthdate inputs in ISO (<c>YYYY-MM-DD</c>) or US (<c>M/d/yyyy</c>) format.</summary>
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

            void Offer(DateOnly candidate, BirthdateMatchKind kind, double score) {
                if (score <= 0.0) return;
                if (!byDate.TryGetValue(candidate, out BirthdateVariant? existing)
                    || score > existing.Score
                    || (score == existing.Score && kind < existing.Kind)) {
                    byDate[candidate] = new BirthdateVariant(candidate, kind, score);
                }
            }

            int year = birthdate.Year;
            int month = birthdate.Month;
            int day = birthdate.Day;

            Offer(birthdate, BirthdateMatchKind.Exact, 1.0);

            if (parameters.BirthdateTransposedDayMonthScore > 0.0
                && month != day && day <= 12 && month <= DateTime.DaysInMonth(year, day)) {
                Offer(new DateOnly(year, day, month), BirthdateMatchKind.TransposedDayMonth, parameters.BirthdateTransposedDayMonthScore);
            }

            // Strictly two non-zero digits (no zero-padded swaps like 01 <-> 10 or 20 <-> 02).
            if (parameters.BirthdateTransposedDayDigitsScore > 0.0 && day >= 10 && day % 10 != 0) {
                int swappedDay = (day % 10) * 10 + (day / 10);
                if (swappedDay != day && swappedDay <= DateTime.DaysInMonth(year, month)) {
                    Offer(new DateOnly(year, month, swappedDay), BirthdateMatchKind.TransposedDayDigits, parameters.BirthdateTransposedDayDigitsScore);
                }
            }

            // Swaps last two year digits, keeping century intact (e.g. 1978 ↔ 1987).
            if (parameters.BirthdateTransposedYearDigitsScore > 0.0) {
                int century = (year / 100) * 100;
                int yy = year % 100;
                int swappedYear = century + (yy % 10) * 10 + (yy / 10);
                if (swappedYear != year && swappedYear is >= 1 and <= 9999 && day <= DateTime.DaysInMonth(swappedYear, month)) {
                    Offer(new DateOnly(swappedYear, month, day), BirthdateMatchKind.TransposedYearDigits, parameters.BirthdateTransposedYearDigitsScore);
                }
            }

            // Off by 1 (no boundary crossing: models adjacent-key typing mistakes on the top row)
            if (parameters.BirthdateOffByOneScore > 0.0) {
                double offScore = parameters.BirthdateOffByOneScore;
                int daysInMonth = DateTime.DaysInMonth(year, month);
                if (day > 1) {
                    Offer(new DateOnly(year, month, day - 1), BirthdateMatchKind.DayOffByOne, offScore);
                }
                if (day < daysInMonth) {
                    Offer(new DateOnly(year, month, day + 1), BirthdateMatchKind.DayOffByOne, offScore);
                }
                if (month > 1 && day <= DateTime.DaysInMonth(year, month - 1)) {
                    Offer(new DateOnly(year, month - 1, day), BirthdateMatchKind.MonthOffByOne, offScore);
                }
                if (month < 12 && day <= DateTime.DaysInMonth(year, month + 1)) {
                    Offer(new DateOnly(year, month + 1, day), BirthdateMatchKind.MonthOffByOne, offScore);
                }
                if (year > 1 && day <= DateTime.DaysInMonth(year - 1, month)) {
                    Offer(new DateOnly(year - 1, month, day), BirthdateMatchKind.YearOffByOne, offScore);
                }
                if (year < 9999 && day <= DateTime.DaysInMonth(year + 1, month)) {
                    Offer(new DateOnly(year + 1, month, day), BirthdateMatchKind.YearOffByOne, offScore);
                }
            }

            // Off by 10: a typo in the decade digit of the year. The century must stay the same, because 1995 and 2005
            // differ in three digits.
            if (parameters.BirthdateYearOffByTenScore > 0.0) {
                double tenScore = parameters.BirthdateYearOffByTenScore;
                if (year % 100 >= 10 && day <= DateTime.DaysInMonth(year - 10, month)) {
                    Offer(new DateOnly(year - 10, month, day), BirthdateMatchKind.YearOffByTen, tenScore);
                }
                if (year % 100 < 90 && day <= DateTime.DaysInMonth(year + 10, month)) {
                    Offer(new DateOnly(year + 10, month, day), BirthdateMatchKind.YearOffByTen, tenScore);
                }
            }

            // A birthdate in the future is certainly wrong; the likeliest reading is the wrong century (2030 for 1930).
            if (parameters.BirthdateCenturyScore > 0.0
                && birthdate > (today ?? DateOnly.FromDateTime(DateTime.Today))
                && year > 100 && day <= DateTime.DaysInMonth(year - 100, month)) {
                Offer(new DateOnly(year - 100, month, day), BirthdateMatchKind.CenturyOff, parameters.BirthdateCenturyScore);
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

