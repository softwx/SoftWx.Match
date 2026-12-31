// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>Writes theophoric "abdul" names, such as Abdul Aziz, in their many spellings, and checks that a
    /// name uses "abdul" properly.</summary>
    internal static class AbdulNames {
        /// <summary>"Abdul" as a given name by itself, the only form of the word used that way.</summary>
        public const string AloneWord = "abdul";

        private const string AloneName = "Abdul";
        private const string AbdulPrefix = AloneWord + " ";
        private const string RootWithoutArticle = "rabbo"; // "Abd Rabbo", servant of his Lord

        /// <summary>The names of God that complete an "abdul" name, each with its common spellings.</summary>
        internal static readonly string[][] TheophoricRoots = [
            ["Rahman", "Rehman", "Rahmaan", "Rahmane"], ["Rahim", "Raheem", "Rahiem"], ["Aziz", "Azeez"],
            ["Karim", "Kareem", "Karem", "Kerim"], ["Malik", "Malek", "Maleek"], ["Hamid", "Hameed", "Hamed", "Hamit"],
            ["Latif", "Lateef"], ["Majid", "Majeed", "Mageed", "Magid", "Maajid"],
            ["Qadir", "Kadir", "Qader", "Kader", "Quadir"], ["Salam", "Salaam"], ["Wahab", "Wahhab"], ["Hakim", "Hakeem"],
            ["Rashid", "Rasheed", "Rachid"], ["Razzaq", "Razaq", "Razak", "Razzak"], ["Jabbar", "Jabar"],
            ["Ghani", "Gani"], ["Ghafur", "Ghafoor"], ["Ghaffar", "Gaffar"], ["Halim", "Haleem"], ["Hadi", "Haadi"],
            ["Haq", "Haqq", "Hak"], ["Hafiz", "Hafeez", "Hafidh"], ["Jalil", "Jaleel", "Galil", "Jelil"],
            ["Khaliq", "Khalek", "Khaleq"], ["Nasser", "Nasir", "Naser"], ["Nur", "Noor", "Nour"], ["Qayyum", "Qayum"],
            ["Rauf", "Raouf"], ["Samad", "Samed"], ["Sami", "Samee"], ["Shakur", "Shakoor"], ["Wadud", "Wadood"],
            ["Wahid", "Waheed"], ["Basit", "Baset", "Basset", "Baasit"], ["Fattah", "Fatah"], ["Mumin", "Momin"],
            ["Azim", "Azeem"], ["Mannan", "Manan"], ["Mughni", "Moghni"], ["Qawi", "Qawiy"], ["Shahid", "Shaheed"],
            ["Shafi", "Shafee"], ["Hasib", "Hassib", "Haseeb"], ["Ahad", "Ahed"]
        ];

        // Other religious names, never used along with "Abdul" alone, which would make them its second half.
        private static readonly HashSet<string> ReligiousNames = new[] {
            "Jesus", "Isa", "Messiah", "Mary", "Maria", "Marie", "Mariam", "Maryam", "Joseph", "Angel", "Angela", "Angeles",
            "Guadalupe", "Trinidad", "Trinity", "Cruz", "Santos", "Santiago", "Salvador", "Church", "Bishop", "Pope", "Priest",
            "Deacon", "Abbott", "Parson", "Parsons", "Lord", "Prophet", "Moses", "Moises", "Musa", "Abraham", "Ibrahim",
            "Israel", "Zion", "Cohen", "Levi", "David", "Solomon", "Nabi", "Rasul", "Muhammad", "Mohamed", "Mohammed",
            "Ahmad", "Ahmed", "Mustafa", "Ali", "Hassan", "Hasan", "Hussein", "Hussain", "Fatima", "Krishna", "Shiva",
            "Rama", "Vishnu", "Ganesh", "Lakshmi", "Buddha"
        }.Select(name => name.ToLowerInvariant().SimplifiedWord()!).ToHashSet(StringComparer.Ordinal);

        // Starts of names such as Christ, Christian, Christopher and Cristina.
        private static readonly string[] ChristianStarts = ["christ", "crist", "krist"];

        // Other spellings of "abdul" found alone in the name data.
        private static readonly HashSet<string> OtherAloneSpellings = new(StringComparer.Ordinal) {
            "abd", "abdull", "abdell", "abdall", "abdule", "abdual", "abdhul", "abduel", "abdaul", "abduhl", "abdeel",
            "abdue", "abdela", "abdjul", "abdlel"
        };

        private static readonly Dictionary<string, string[]> SpellingsByRoot = TheophoricRoots
            .SelectMany(spellings => spellings, (spellings, root) => (Root: root.ToLowerInvariant(), spellings))
            .ToDictionary(pair => pair.Root, pair => pair.spellings, StringComparer.Ordinal);

        /// <summary>Creates a theophoric name such as "Abdelaziz", never one with any spelling of
        /// <paramref name="exceptRoot"/>.</summary>
        public static string Create(Random random, string? exceptRoot = null) {
            string[]? except = exceptRoot == null ? null : SpellingsByRoot.GetValueOrDefault(exceptRoot);
            string[] spellings;
            do {
                spellings = Pick(TheophoricRoots, random);
            } while (spellings == except);
            return Format(Pick(spellings, random), random);
        }

        /// <summary>Returns another spelling of a lowercase theophoric root ("karim" to "Kareem"), or
        /// <see langword="null"/> if it isn't one of <see cref="TheophoricRoots"/>.</summary>
        public static string? RespellRoot(string root, Random random) =>
            SpellingsByRoot.TryGetValue(root, out string[]? spellings)
                ? Pick(spellings.Where(spelling => !spelling.Equals(root, StringComparison.OrdinalIgnoreCase)).ToArray(), random)
                : null;

        /// <summary>Writes "abdul" with the name after it. A theophoric name gets one of its many real-world
        /// spellings, all standardizing to <c>"abdul &lt;root&gt;"</c>. Any other name only follows a plain "Abdul".</summary>
        public static string Format(string root, Random random) {
            string lowerRoot = root.ToLowerInvariant();
            if (!SpellingsByRoot.ContainsKey(lowerRoot)) return $"{AloneName} {root}";
            string expected = AbdulPrefix + lowerRoot;
            return Pick(Forms(root).Where(form => PersonNameDatabase.Standardize(form) == expected).ToArray(), random);
        }

        /// <summary>Returns the lowercase word after "abdul" if a name starts with it in any spelling ("karim" for
        /// "Abd al-Karim"), or <see langword="null"/> otherwise.</summary>
        public static string? GetRoot(string name) {
            string standardized = PersonNameDatabase.Standardize(name);
            return standardized.StartsWith(AbdulPrefix, StringComparison.Ordinal)
                ? standardized[AbdulPrefix.Length..].Split(' ')[0]
                : null;
        }

        /// <summary>True for a lowercase name of God that completes an "abdul" name.</summary>
        public static bool IsTheophoricRoot(string word) => SpellingsByRoot.ContainsKey(word);

        /// <summary>True for a word that is half of an "abdul" name, and isn't "abdul" itself.</summary>
        public static bool IsOtherAloneSpelling(string word) => OtherAloneSpellings.Contains(word);

        /// <summary>True unless a name misuses "abdul": it must either be completed by a name of God, or be the plain
        /// given name "Abdul" in a name with nothing religious in it.</summary>
        public static bool IsAcceptable(string givenNames, string familyNames) {
            string[] given = PersonNameDatabase.Standardize(givenNames).Split(' ');
            string[] family = PersonNameDatabase.Standardize(familyNames).Split(' ');
            bool isAloneInGiven = HasAbdulAlone(given), isAloneInFamily = HasAbdulAlone(family);
            if (!isAloneInGiven && !isAloneInFamily) return true;
            return (!isAloneInGiven || IsPlainAbdul(givenNames))
                && (!isAloneInFamily || IsPlainAbdul(familyNames))
                && !given.Concat(family).Any(IsReligious);
        }

        private static bool HasAbdulAlone(string[] words) {
            for (int i = 0; i < words.Length; i++) {
                string next = i + 1 < words.Length ? words[i + 1] : "";
                if (words[i] == AloneWord && !IsTheophoricRoot(next)) return true;
                if (words[i] == "abd" && next != RootWithoutArticle) return true;
            }
            return false;
        }

        private static bool IsPlainAbdul(string field) => field.Split(' ').Contains(AloneName);

        private static bool IsReligious(string word) =>
            ReligiousNames.Contains(word.SimplifiedWord()!)
            || ChristianStarts.Any(start => word.StartsWith(start, StringComparison.Ordinal));

        // Every way of writing "Abdul Karim". Some don't suit some roots, so the caller keeps those that
        // standardize as they should.
        private static IEnumerable<string> Forms(string root) {
            string joinedRoot = root.ToLowerInvariant();
            foreach (string article in new[] { "al", "el" }) {
                yield return $"Abd {article}-{root}";
                yield return $"Abd-{article}-{root}";
                yield return $"Abd-{article} {root}";
            }
            yield return $"Abd Al {root}";
            yield return $"Abd-Al {root}";
            yield return $"Abd El {root}";
            foreach (string prefix in new[] { "Abdul", "Abdel", "Abdal", "Abdoul", "Abdol" }) {
                yield return $"{prefix} {root}";
                yield return $"{prefix}-{root}";
                yield return $"{prefix}{joinedRoot}";
            }
            yield return $"Abdul{root}";
            yield return $"Abdool {root}";
            foreach (string prefix in new[] { "Abdu", "Abdi", "Abdou" }) {
                yield return $"{prefix}{joinedRoot}";
            }
            // The article's "l" may change to match the root's first letter: "Abdur Rahman", "Abd as-Salam".
            string sound = joinedRoot.StartsWith("sh", StringComparison.Ordinal) ? "sh" : joinedRoot[..1];
            yield return $"Abd a{sound}-{root}";
            yield return $"Abd-a{sound}-{root}";
            yield return $"Abdu{sound} {root}";
            yield return $"Abdu{sound}-{root}";
            yield return $"Abdu{sound}{joinedRoot}";
            yield return $"Abde{sound}{joinedRoot}";
        }

        private static T Pick<T>(T[] items, Random random) => items[random.Next(items.Length)];
    }
}
