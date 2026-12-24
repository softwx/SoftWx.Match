// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using SoftWx.Match.Examples;

namespace SoftWx.Match.SearchVisualizer {
    // The random-search errors that drop, add or move whole words of a name. Each returns false and changes nothing if the
    // name doesn't have the words it needs. "van der Berg" counts as one word.
    internal static class NameWordErrors {
        private static readonly string[] ExtraMiddleNames = [
            "A.", "B.", "C.", "D.", "E.", "J.", "L.", "M.", "R.", "S.",
            "Marie", "Ann", "Lee", "Lynn", "Michael", "James", "David", "Rose", "Grace", "Ray"
        ];

        // Drops the last given or family name, but never the only one.
        public static bool TryDropWord(ref string given, ref string family, Random random) {
            string[] givenNames = SplitGiven(given), familyNames = SplitFamily(family);
            if (givenNames.Length >= 2 && (familyNames.Length < 2 || random.Next(2) == 0)) {
                given = string.Join(' ', givenNames[..^1]);
                return true;
            }
            if (familyNames.Length < 2) return false;
            family = string.Join(' ', familyNames[..^1]);
            return true;
        }

        // Adds a middle name or initial to a single given name.
        public static bool TryAddMiddleName(ref string given, Random random) {
            if (SplitGiven(given).Length != 1) return false;
            given = $"{given} {ExtraMiddleNames[random.Next(ExtraMiddleNames.Length)]}";
            return true;
        }

        // Moves a suffix from the given names to the family names: "John Jr. | Smith" becomes "John | Smith Jr."
        public static bool TryMoveSuffix(ref string given, ref string family) {
            string[] givenNames = SplitGiven(given);
            if (givenNames.Length < 2 || !NameUnits.IsSuffix(givenNames[^1])) return false;
            given = string.Join(' ', givenNames[..^1]);
            family = $"{family} {givenNames[^1]}";
            return true;
        }

        // Moves the first of two family names to the given names: "Ana | Garcia Lopez" becomes "Ana Garcia | Lopez".
        public static bool TryMoveFirstSurname(ref string given, ref string family) {
            string[] familyNames = SplitFamily(family);
            if (familyNames.Length < 2) return false;
            given = $"{given} {familyNames[0]}";
            family = string.Join(' ', familyNames[1..]);
            return true;
        }

        // Swaps the first two given names, or the first two family names.
        public static bool TrySwapWords(ref string given, ref string family, Random random) =>
            random.Next(2) == 0
                ? TrySwapFirstTwo(ref given, SplitGiven(given)) || TrySwapFirstTwo(ref family, SplitFamily(family))
                : TrySwapFirstTwo(ref family, SplitFamily(family)) || TrySwapFirstTwo(ref given, SplitGiven(given));

        // Swaps the given names and the family names.
        public static bool TrySwapFields(ref string given, ref string family) {
            if (string.IsNullOrWhiteSpace(given) || string.IsNullOrWhiteSpace(family) || IsSame(given, family)) return false;
            (given, family) = (family, given);
            return true;
        }

        private static bool TrySwapFirstTwo(ref string field, string[] names) {
            if (names.Length < 2 || NameUnits.IsSuffix(names[1]) || IsSame(names[0], names[1])) return false;
            (names[0], names[1]) = (names[1], names[0]);
            field = string.Join(' ', names);
            return true;
        }

        private static bool IsSame(string name1, string name2) =>
            string.Equals(name1.Trim(), name2.Trim(), StringComparison.OrdinalIgnoreCase);

        private static string[] SplitGiven(string given) => NameUnits.Split(given, splitHyphens: false);

        private static string[] SplitFamily(string family) => NameUnits.Split(family, splitHyphens: true);
    }
}
