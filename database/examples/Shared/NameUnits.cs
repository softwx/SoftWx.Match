// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.Examples {
    /// <summary>Splits names into the parts that can be added, dropped or replaced without leaving half a name
    /// behind: "Abd al-Karim", "bin Rashid" and "van der Berg" are one part each. This file is compiled into both
    /// PersonBuilder and SearchVisualizer.</summary>
    internal static class NameUnits {
        // Words that belong to the word after them, as PersonNameDatabase.Standardize spells them.
        private static readonly HashSet<string> Particles = new(StringComparer.Ordinal) {
            "de", "la", "le", "las", "los", "del", "da", "di", "du", "dos", "della", "san", "santa",
            "van", "von", "der", "den", "ter", "ten", "mc", "st",
            "delos", "delas", "dela", "vander", "vanden", "vande", "vonder",
            "al", "el", "bin", "ibn", "bint", "abu", "umm", "abd", "abdul", "abdush"
        };

        // Forms of the Arabic article seen only between "Abd" and a name ("Abd ar-Rahman").
        private static readonly HashSet<string> ArticlesAfterAbd = new(StringComparer.Ordinal) {
            "ar", "as", "ash", "an", "az", "ad", "at"
        };

        /// <summary>True for a standardized word that isn't a name by itself, such as "van" or "abdul".</summary>
        public static bool IsParticle(string standardizedWord) => Particles.Contains(standardizedWord);

        /// <summary>True for a generational suffix, such as "Jr." or "III".</summary>
        public static bool IsSuffix(string word) =>
            WordMatchingRules.IsGenerationSuffix(word.TrimEnd('.').ToLowerInvariant());

        /// <summary>Splits a name field into its parts, each written as it was. Names joined by a hyphen are one part
        /// unless <paramref name="splitHyphens"/> is set.</summary>
        public static string[] Split(string field, bool splitHyphens) {
            var units = new List<string>();
            int unitStart = 0, wordStart = 0;
            string previousWord = "";
            for (int i = 0; i <= field.Length; i++) {
                bool atEnd = i == field.Length;
                if (!atEnd && field[i] is not (' ' or '-')) continue;

                string word = PersonNameDatabase.Standardize(field[wordStart..i]);
                bool joinsNext = IsParticle(word) || (previousWord == "abd" && ArticlesAfterAbd.Contains(word));
                if (atEnd || (!joinsNext && (splitHyphens || field[i] == ' '))) {
                    if (i > unitStart) units.Add(field[unitStart..i]);
                    unitStart = i + 1;
                }
                wordStart = i + 1;
                previousWord = word;
            }
            return units.ToArray();
        }
    }
}
