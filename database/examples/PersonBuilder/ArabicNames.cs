// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>Builds Arabic names from small curated lists, because none of the name sources says which culture
    /// a name belongs to.</summary>
    internal static class ArabicNames {
        /// <summary>Share of constructed Arabic names that are "abdul" names (the rest are names like Sulaiman).</summary>
        public const double AbdulNameChance = 0.5;

        /// <summary>Share of Arabic given names paired with an Arabic family name.</summary>
        public const double ArabicFamilyChance = 0.8;

        /// <summary>Share of constructed Arabic given names, other than "abdul" names, that are women's names.</summary>
        public const double WomanChance = 0.4;

        // Shares of the Arabic family name styles. The rest are a nisba alone ("al-Masri").
        private const double PatronymicAndNisbaChance = 0.30; // "bin Rashid al Tikriti"
        private const double PatronymicChance = 0.15;         // "bin Rashid"
        private const double AbdulFatherChance = 0.2;         // "bin Abdulaziz" instead of "bin Rashid"
        private const double NoArticleChance = 0.25;          // "Masri" instead of "al-Masri"

        private static readonly string[] MensNames = [
            "Sulaiman", "Suleiman", "Khalid", "Khaled", "Omar", "Umar", "Yusuf", "Youssef", "Ibrahim", "Ismail",
            "Mustafa", "Hassan", "Hasan", "Hussein", "Hussain", "Ali", "Ahmed", "Ahmad", "Mohamed", "Mohammed",
            "Muhammad", "Mahmoud", "Tariq", "Tarek", "Bilal", "Faisal", "Jamal", "Kamal", "Nasser", "Samir", "Walid",
            "Zaid", "Hamza", "Saad", "Saeed", "Fahad", "Sultan", "Salman", "Rashid", "Karim", "Anwar", "Imran",
            "Idris", "Marwan", "Abdullah", "Nabil", "Yasser", "Ziad", "Adnan"
        ];

        private static readonly string[] WomensNames = [
            "Fatima", "Aisha", "Khadija", "Maryam", "Layla", "Leila", "Noor", "Amina", "Zainab", "Huda", "Salma",
            "Samira", "Yasmin", "Rania", "Hanan", "Nadia", "Sumaya", "Asma"
        ];

        // Family names taken from a place, tribe or trade, written with or without an article.
        private static readonly string[] Nisbas = [
            "Tikriti", "Baghdadi", "Masri", "Hashimi", "Harbi", "Qahtani", "Ghamdi", "Otaibi", "Shammari", "Dosari",
            "Zahrani", "Maliki", "Tamimi", "Najjar", "Haddad", "Khatib", "Hariri", "Halabi", "Shami", "Basri", "Mosuli",
            "Kuwaiti", "Yamani", "Hijazi", "Najdi", "Ansari", "Qurashi", "Rashidi", "Hassani", "Husseini", "Maghribi",
            "Mutairi", "Shehri", "Omari", "Saadi"
        ];

        private static readonly string[] Articles = ["al ", "al-", "Al ", "Al-", "El ", "El-"];
        private static readonly string[] SonOfWords = ["bin", "ibn", "Bin", "Ibn"];
        private static readonly string[] DaughterOfWords = ["bint", "Bint"];

        public static string PickMansName(Random random) => Pick(MensNames, random);

        public static string PickWomansName(Random random) => Pick(WomensNames, random);

        /// <summary>Creates a family name such as "bin Rashid al Tikriti", "ibn Khalid" or "al-Masri".</summary>
        public static string CreateFamilyName(bool isWoman, Random random) {
            string childOf = Pick(isWoman ? DaughterOfWords : SonOfWords, random);
            return random.NextDouble() switch {
                < PatronymicAndNisbaChance => $"{childOf} {CreateFathersName(random)} {Pick(Articles, random)}{Pick(Nisbas, random)}",
                < PatronymicAndNisbaChance + PatronymicChance => $"{childOf} {CreateFathersName(random)}",
                _ => CreateNisba(random)
            };
        }

        /// <summary>True for a family name that starts with an Arabic article or "son of"/"daughter of" word.</summary>
        public static bool IsArabicFamilyName(string family) =>
            FirstWord(PersonNameDatabase.Standardize(family)) is "al" or "el" or "bin" or "ibn" or "bint";

        /// <summary>Changes one part of an Arabic family name to a different one of the same kind: "bin Rashid" to
        /// "bin Khalid", or "al Tikriti" to "al-Masri".</summary>
        public static string ChangeFamilyNamePart(string part, Random random) {
            string standardized = PersonNameDatabase.Standardize(part);
            string changed;
            do {
                changed = FirstWord(standardized) is "bin" or "ibn" or "bint"
                    ? $"{part.Split(' ')[0]} {PickMansName(random)}"
                    : Pick(Articles, random) + Pick(Nisbas, random);
            } while (LastWord(PersonNameDatabase.Standardize(changed)) == LastWord(standardized));
            return changed;
        }

        private static string CreateFathersName(Random random) =>
            random.NextDouble() < AbdulFatherChance ? AbdulNames.Create(random) : PickMansName(random);

        private static string CreateNisba(Random random) =>
            (random.NextDouble() < NoArticleChance ? "" : Pick(Articles, random)) + Pick(Nisbas, random);

        private static string FirstWord(string standardizedName) => standardizedName.Split(' ')[0];

        private static string LastWord(string standardizedName) => standardizedName.Split(' ')[^1];

        private static T Pick<T>(T[] items, Random random) => items[random.Next(items.Length)];
    }
}
