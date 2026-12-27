// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match.PersonSearch {
    /// <summary>Says which ways of matching are reliable enough for a word. A short word has so little to compare that many
    /// unrelated names share its simplified key or sound alike.</summary>
    /// <remarks>Two words match in one of these ways only if it is allowed for both, so the shorter word decides. The same
    /// rules apply to finding candidates and to scoring them. Any word can still match exactly.</remarks>
    public static class WordMatchingRules {
        /// <summary>The fewest letters a word needs to match through a name group, such as Ed and Edward.</summary>
        public const int MinNameGroupWordLength = 2;

        /// <summary>The fewest letters a word needs to match by its simplified key, such as Jon and John.</summary>
        public const int MinSimplifiedWordLength = 3;

        /// <summary>The fewest letters a word needs to match by its <c>Amphone</c> code, such as Stephen and Steven.</summary>
        public const int MinAmphoneWordLength = 4;

        /// <summary>Whether a word is a suffix that tells generations apart, such as <c>jr</c> or <c>iii</c>. These match only
        /// exactly, because II and III are different people.</summary>
        /// <remarks><c>v</c> and <c>vi</c> aren't included, because they are more often an initial and the name Vi.</remarks>
        /// <param name="word">A standardized word.</param>
        /// <returns><see langword="true"/> if it is a generation suffix.</returns>
        public static bool IsGenerationSuffix(string word) => word is "jr" or "sr" or "ii" or "iii" or "iv";

        /// <summary>Whether a word can be joined with its neighbor to match one longer word, as Mary Ann matches Maryann. An
        /// initial or a generation suffix can't: <c>dailyii</c> has the same simplified key as <c>daily</c>.</summary>
        /// <param name="word">A standardized word.</param>
        /// <returns><see langword="true"/> if it can.</returns>
        public static bool CanBeJoined(string word) => word.Length > 1 && !IsGenerationSuffix(word);

        /// <summary>Whether a word can match through a name group.</summary>
        /// <param name="word">A standardized word.</param>
        /// <returns><see langword="true"/> if it can.</returns>
        public static bool CanUseNameGroup(string word) => word.Length >= MinNameGroupWordLength && !IsGenerationSuffix(word);

        /// <summary>Whether a word can match by its simplified key.</summary>
        /// <param name="word">A standardized word.</param>
        /// <returns><see langword="true"/> if it can.</returns>
        public static bool CanUseSimplified(string word) => word.Length >= MinSimplifiedWordLength && !IsGenerationSuffix(word);

        /// <summary>Whether a word can match by its <c>Amphone</c> code. The two words must also be spelled alike (see
        /// <see cref="SearchParameters.AmphoneMinDamerau"/>).</summary>
        /// <param name="word">A standardized word.</param>
        /// <returns><see langword="true"/> if it can.</returns>
        public static bool CanUseAmphone(string word) => word.Length >= MinAmphoneWordLength && !IsGenerationSuffix(word);
    }
}
