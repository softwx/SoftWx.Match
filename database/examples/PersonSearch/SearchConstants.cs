// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match.PersonSearch {
    /// <summary>Provides constants shared by the search and the example apps.</summary>
    public static class SearchConstants {
        /// <summary>ISO-8601 calendar date format used to store, parse, and display birthdates.</summary>
        public const string IsoDateFormat = "yyyy-MM-dd";

        /// <summary>Decimal precision used when rounding normalized scores to prevent IEEE-754 drift.</summary>
        public const int ScoreRoundingDecimals = 12;
    }
}
