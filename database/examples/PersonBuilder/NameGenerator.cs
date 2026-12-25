// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;
using SoftWx.Match.Examples;
using SoftWx.Match.NameDatabase;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>Which data an ordinary name is picked from. All of a person's names, and those of the near-duplicates
    /// made from them, keep to one source, except that variant spellings always come from the North Carolina data.</summary>
    internal enum NameSource {
        /// <summary><c>NCnamewordcounts.csv</c>.</summary>
        NorthCarolina,
        /// <summary><c>WIKIDATAnames.csv</c>.</summary>
        Wikidata
    }

    /// <summary>One generated person record ready to insert into the database.</summary>
    internal sealed record GeneratedPerson(
        DateOnly Birthdate,
        List<(string GivenNames, string FamilyNames)> Names,
        NameSource Source,
        int? AnchorIndex,
        string? Cohort,
        string? BirthdateMatch);

    /// <summary>Deterministically generates realistic pre-normalization person names, intentional near-match and
    /// conflict cohorts, and controlled-density non-null birthdates.</summary>
    internal sealed class NameGenerator {
        /// <summary>Maximum number of people that <c>PersonBuilder</c> will generate in one run.</summary>
        public const int MaxPeople = 1_000_000;

        /// <summary>The average number of people who share each birthdate, unless another number is asked for.</summary>
        public const int DefaultPeoplePerBirthdate = 100;

        // The default spreads a small number of people over at least this many birthdates, or one each if there are fewer people.
        internal const int MinDefaultBirthdates = 20;

        internal const int MaxNameFieldLength = 256;

        // Matches PersonNameToNameWord.Position (1..255) in sqlite/schema.sql.
        private const int MaxWordsPerField = 255;

        // Shares of all the people who are made from another person, by how their name differs. The rest are the base people.
        private const double VariantShare = 0.08;
        private const double ExtraOrMissingWordShare = 0.07;
        private const double ConflictingComponentShare = 0.06;
        private const double SpacedVsFusedShare = 0.02;
        private const double FullTranspositionShare = 0.01;
        private const double PartialTranspositionShare = 0.01;

        // Share of the people made from another person who have a near-miss birthdate instead of the same one.
        private const double FuzzyBirthdateShare = 0.25;

        // Share of the base people who have a second name.
        private const double AlternateNameShare = 0.05;

        // Shares of the base people with a special kind of name. The rest have ordinary names.
        private const double HispanicNameShare = 0.05;
        private const double ArabicNameShare = 0.02;
        private const double ParticleNameShare = 0.02;

        // Share of the ordinary names that are picked from Wikidata. The rest are North Carolina names.
        private const double WikidataNameShare = 0.05;

        // Shares of the styles of North Carolina given names. The rest are hyphenated ("Mary-Ann").
        private const double SingleGivenNameShare = 0.30;
        private const double TwoGivenNamesShare = 0.42;
        private const double MiddleInitialShare = 0.18;

        // Shares of the North Carolina names with these parts added.
        private const double SuffixShare = 0.08;
        private const double DualSurnameShare = 0.14;

        // Shares of the Wikidata names with these parts added.
        private const double WikidataMiddleNameShare = 0.25;
        private const double WikidataDualSurnameShare = 0.15;

        private const double DualSurnameHyphenChance = 0.45; // "Garcia-Lopez" instead of "Garcia Lopez"

        // How often a North Carolina word is written in one of these ways, when it can be.
        private const double ApostropheChance = 0.65; // "O'Brien" instead of "Obrien"
        private const double AccentChance = 0.25;     // "José" instead of "Jose"
        private const double SpacedMcChance = 0.35;   // "Mc Donald" instead of "McDonald"

        // How often a variant changes the given names first, and how often it comes from a name group first.
        private const double GivenNameVariantChance = 0.65;
        private const double NameGroupVariantChance = 0.55;

        private const int MaxBaseNameAttempts = 20;
        private const int MaxPickAttempts = 10;

        /// <summary>Latest birthdate generated (date range extends backwards from here).</summary>
        public static readonly DateOnly EndDate = new(2005, 12, 31);

        /// <summary>The earliest the range of birthdates can start.</summary>
        public static readonly DateOnly EarliestDate = new(1900, 1, 1);

        // Common Spanish & French accents (including ñ and ç) applied sparingly to NC words.
        internal static readonly Dictionary<string, string> AccentedForms = new(StringComparer.Ordinal) {
            ["jose"] = "José", ["maria"] = "María", ["angel"] = "Ángel", ["angeles"] = "Ángeles",
            ["ramon"] = "Ramón", ["jesus"] = "Jesús", ["raul"] = "Raúl", ["sofia"] = "Sofía",
            ["lucia"] = "Lucía", ["andres"] = "Andrés", ["hector"] = "Héctor", ["oscar"] = "Óscar",
            ["cesar"] = "César", ["ruben"] = "Rubén", ["martin"] = "Martín",
            ["garcia"] = "García", ["martinez"] = "Martínez", ["rodriguez"] = "Rodríguez",
            ["lopez"] = "López", ["gonzalez"] = "González", ["hernandez"] = "Hernández",
            ["perez"] = "Pérez", ["sanchez"] = "Sánchez", ["ramirez"] = "Ramírez",
            ["gomez"] = "Gómez", ["diaz"] = "Díaz", ["munoz"] = "Muñoz", ["nunez"] = "Núñez",
            ["pena"] = "Peña", ["ibanez"] = "Ibáñez", ["castaneda"] = "Castañeda",
            ["ordonez"] = "Ordóñez", ["acuna"] = "Acuña", ["trevino"] = "Treviño",
            ["francois"] = "François", ["francoise"] = "Françoise", ["garcon"] = "Garçon",
            ["rene"] = "René", ["renee"] = "Renée", ["andre"] = "André", ["chloe"] = "Chloé",
            ["zoe"] = "Zoé", ["noel"] = "Noël", ["celine"] = "Céline", ["helene"] = "Hélène",
            ["genevieve"] = "Geneviève", ["lefevre"] = "Lefèvre", ["benoit"] = "Benoît"
        };

        // Irish/Italian apostrophe forms that round-trip cleanly through NormalizeString.
        internal static readonly Dictionary<string, string> ApostropheForms = new(StringComparer.Ordinal) {
            ["obrien"] = "O'Brien", ["oconnor"] = "O'Connor", ["oneil"] = "O'Neil", ["oneill"] = "O'Neill",
            ["osullivan"] = "O'Sullivan", ["odonnell"] = "O'Donnell", ["omalley"] = "O'Malley",
            ["oreilly"] = "O'Reilly", ["dangelo"] = "D'Angelo", ["damico"] = "D'Amico", ["dantonio"] = "D'Antonio"
        };

        // Saint-name roots where "St. X" / "St X" / "StX" all round-trip to "stx" via StandardizeName.
        internal static readonly Dictionary<string, string> SaintNames = new(StringComparer.Ordinal) {
            ["stjohn"] = "John", ["stclair"] = "Clair", ["stjames"] = "James", ["stlouis"] = "Louis",
            ["stmarie"] = "Marie", ["stpierre"] = "Pierre", ["stcyr"] = "Cyr", ["stgeorge"] = "George",
            ["stlaurent"] = "Laurent", ["stgermain"] = "Germain"
        };

        // Particle pairs whose joined and spaced forms round-trip cleanly via StandardizeName (de la -> dela, etc.).
        internal static readonly (string Joined, string Spaced)[] ParticlePairs = [
            ("dela", "de la"), ("delos", "de los"), ("delas", "de las"),
            ("vander", "van der"), ("vanden", "van den"), ("vande", "van de"), ("vonder", "von der")
        ];

        private static readonly string[] Suffixes = ["Jr.", "Jr", "Sr.", "Sr", "III", "II"];
        private static readonly string[] MiddleInitials = [
            "A", "B", "C", "D", "E", "F", "G", "H", "J", "K", "L", "M", "N", "P", "R", "S", "T", "W"
        ];
        private static readonly SearchParameters DefaultVariantParameters = SearchParameters.CreateDefault();

        private readonly NameDataSources sources;
        private readonly string[] wikidataOtherGiven; // all but the "abdul" names, which are only used as a first name

        public NameGenerator(NameDataSources sources) {
            this.sources = sources;
            wikidataOtherGiven = sources.WikidataGiven.Where(name => AbdulNames.GetRoot(name) == null).ToArray();
        }

        /// <summary>Computes how many days to spread the birthdates over.</summary>
        /// <param name="count">The number of people.</param>
        /// <param name="peoplePerBirthdate">The average number of people per birthdate, or <see langword="null"/> for the
        /// default: <c>min(5% of count, 100)</c>.</param>
        /// <returns>The number of days, rounded up so that the average is never more than was asked for.</returns>
        public static int ComputeDateRangeDays(int count, int? peoplePerBirthdate = null) {
            ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
            if (peoplePerBirthdate is int requested) {
                ArgumentOutOfRangeException.ThrowIfLessThan(requested, 1, nameof(peoplePerBirthdate));
                return DivideRoundingUp(count, requested);
            }
            return Math.Max(Math.Min(count, MinDefaultBirthdates), DivideRoundingUp(count, DefaultPeoplePerBirthdate));
        }

        /// <summary>Computes the smallest average number of people per birthdate that keeps every birthdate from
        /// <see cref="EarliestDate"/> on.</summary>
        /// <param name="count">The number of people.</param>
        /// <returns>The smallest average.</returns>
        public static int ComputeMinPeoplePerBirthdate(int count) =>
            DivideRoundingUp(count, EndDate.DayNumber - EarliestDate.DayNumber + 1);

        private static int DivideRoundingUp(int value, int divisor) => (value + divisor - 1) / divisor;

        /// <summary>Generates a fuzzy birthdate variant via <see cref="BirthdateVariants"/> distinct from
        /// <paramref name="original"/> and at most <see cref="EndDate"/>.</summary>
        public static DateOnly CreateFuzzyBirthdate(DateOnly original, Random random) {
            List<DateOnly> candidates = BirthdateVariants.GetVariants(original, DefaultVariantParameters)
                .Where(v => v.Kind != BirthdateMatchKind.Exact && v.Date <= EndDate)
                .Select(v => v.Date)
                .ToList();
            if (candidates.Count == 0) {
                throw new InvalidOperationException($"No valid fuzzy birthdate variants exist for {original:yyyy-MM-dd} <= {EndDate:yyyy-MM-dd}.");
            }
            return candidates[random.Next(candidates.Count)];
        }

        /// <summary>Applies pre-standardization formatting to an NC word that round-trips identically through
        /// <c>NormalizeString(CommonTypos).StandardizeName()</c>.</summary>
        internal static string FormatNcWord(string ncWord, Random random) {
            if (ncWord is "ii" or "iii" or "iv") return ncWord.ToUpperInvariant();
            if (ApostropheForms.TryGetValue(ncWord, out string? apostrophe) && random.NextDouble() < ApostropheChance) {
                return apostrophe;
            }
            if (AccentedForms.TryGetValue(ncWord, out string? accented) && random.NextDouble() < AccentChance) {
                return accented;
            }
            if (SaintNames.TryGetValue(ncWord, out string? saintRoot)) {
                int roll = random.Next(3);
                return roll switch {
                    0 => "St. " + saintRoot,
                    1 => "St " + saintRoot,
                    _ => "St" + saintRoot
                };
            }
            // Split unambiguous mc* words occasionally ("McDonald" <-> "Mc Donald") only when StandardizeName rejoins them.
            if (ncWord.Length >= 4 && ncWord.StartsWith("mc", StringComparison.Ordinal)) {
                string restTitle = TitleCaseAscii(ncWord[2..]);
                string split = "Mc " + restTitle;
                return PersonNameDatabase.Standardize(split) == ncWord && random.NextDouble() < SpacedMcChance
                    ? split
                    : "Mc" + restTitle;
            }
            return TitleCaseAscii(ncWord);
        }

        public List<GeneratedPerson> Generate(int count, int seed, int? peoplePerBirthdate = null) {
            ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxPeople);

            var random = new Random(seed);
            int days = ComputeDateRangeDays(count, peoplePerBirthdate);
            DateOnly startDate = EndDate.AddDays(-(days - 1));

            int variantCount = (int)(count * VariantShare);
            int extraMissingCount = (int)(count * ExtraOrMissingWordShare);
            int conflictCount = (int)(count * ConflictingComponentShare);
            int spacedFusedCount = (int)(count * SpacedVsFusedShare);
            int fullTransCount = (int)(count * FullTranspositionShare);
            int partialTransCount = (int)(count * PartialTranspositionShare);
            int derivedTotal = variantCount + extraMissingCount + conflictCount + spacedFusedCount + fullTransCount + partialTransCount;
            int baseCount = count - derivedTotal;

            var people = new List<GeneratedPerson>(count);

            for (int i = 0; i < baseCount; i++) {
                DateOnly dob = startDate.AddDays(random.Next(days));
                (string given, string family, NameSource source) = GenerateBaseName(random);
                var names = new List<(string, string)>(2) { (given, family) };
                if (random.NextDouble() < AlternateNameShare) {
                    (string given2, string family2) = CreateAlternateNameForPerson(given, family, source, random);
                    if (IsValidNamePair(given2, family2) && (given2 != given || family2 != family)) {
                        names.Add((given2, family2));
                    }
                }
                people.Add(new GeneratedPerson(dob, names, source, null, null, null));
            }

            int[] multiWordBase = Enumerable.Range(0, baseCount)
                .Where(idx => HasMultipleTokens(people[idx].Names[0].GivenNames) || HasMultipleTokens(people[idx].Names[0].FamilyNames))
                .ToArray();
            int[] multiFamilyBase = Enumerable.Range(0, baseCount)
                .Where(idx => NameUnits.Split(people[idx].Names[0].FamilyNames, splitHyphens: true).Length >= 2)
                .ToArray();

            AddCohort(people, baseCount, null, variantCount, "Variant", CreateVariantPair, random);
            AddCohort(people, baseCount, null, extraMissingCount, "ExtraOrMissingWord", CreateExtraOrMissingPair, random);
            AddCohort(people, baseCount, multiWordBase, conflictCount, "ConflictingComponent", CreateConflictingPair, random);
            AddCohort(people, baseCount, multiWordBase, spacedFusedCount, "SpacedVsFused", CreateSpacedFusedPair, random);
            AddCohort(people, baseCount, null, fullTransCount, "FullTransposition", CreateFullTranspositionPair, random);
            AddCohort(people, baseCount, multiFamilyBase, partialTransCount, "PartialTransposition", CreatePartialTranspositionPair, random);

            return people;
        }

        private static bool HasMultipleTokens(string field) =>
            field.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries).Length >= 2;

        private static void AddCohort(
            List<GeneratedPerson> people,
            int baseCount,
            int[]? preferredAnchors,
            int cohortCount,
            string cohortName,
            Func<string, string, NameSource, Random, (string Given, string Family)> derive,
            Random random) {
            for (int i = 0; i < cohortCount; i++) {
                int anchorIndex;
                GeneratedPerson anchor;
                (string Given, string Family) name;
                int attempts = 0;
                do {
                    // Not every name can be changed ("Maleika G" has nothing to fuse), so try another person's.
                    anchorIndex = preferredAnchors is { Length: > 0 }
                        ? preferredAnchors[random.Next(preferredAnchors.Length)]
                        : random.Next(baseCount);
                    anchor = people[anchorIndex];
                    name = derive(anchor.Names[0].GivenNames, anchor.Names[0].FamilyNames, anchor.Source, random);
                    if (!IsValidNamePair(name.Given, name.Family)) name = anchor.Names[0];
                } while (name == anchor.Names[0] && ++attempts < MaxPickAttempts);
                bool fuzzyDob = random.NextDouble() < FuzzyBirthdateShare;
                DateOnly dob = fuzzyDob ? CreateFuzzyBirthdate(anchor.Birthdate, random) : anchor.Birthdate;
                people.Add(new GeneratedPerson(dob, [name], anchor.Source, anchorIndex, cohortName, fuzzyDob ? "Fuzzy" : "Exact"));
            }
        }

        // Picks one ordinary given name.
        private string PickGiven(NameSource source, Random random) => source == NameSource.Wikidata
            ? wikidataOtherGiven[random.Next(wikidataOtherGiven.Length)]
            : FormatNcWord(NameDataSources.SampleWeighted(sources.GivenWords, random), random);

        // Picks one ordinary family name.
        private string PickFamily(NameSource source, Random random) => source == NameSource.Wikidata
            ? sources.WikidataFamily[random.Next(sources.WikidataFamily.Length)]
            : FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);

        private static string PickDifferent(Func<NameSource, Random, string> pick, string avoid, NameSource source, Random random) {
            string avoidStd = PersonNameDatabase.Standardize(avoid);
            string picked = pick(source, random);
            for (int i = 1; i < MaxPickAttempts && PersonNameDatabase.Standardize(picked) == avoidStd; i++) {
                picked = pick(source, random);
            }
            return picked;
        }

        private (string Given, string Family, NameSource Source) GenerateBaseName(Random random) {
            for (int attempt = 0; attempt < MaxBaseNameAttempts; attempt++) {
                NameSource source = NameSource.NorthCarolina;
                string given, family;
                switch (random.NextDouble()) {
                    case < HispanicNameShare:
                        (given, family) = HispanicNames.Create(random);
                        break;
                    case < HispanicNameShare + ArabicNameShare:
                        (given, family) = GenerateArabicBaseName(random);
                        break;
                    case < HispanicNameShare + ArabicNameShare + ParticleNameShare:
                        (given, family) = GenerateParticleBaseName(random);
                        break;
                    default:
                        if (random.NextDouble() < WikidataNameShare) source = NameSource.Wikidata;
                        (given, family) = source == NameSource.Wikidata ? GenerateWikidataBaseName(random) : GenerateNcBaseName(random);
                        break;
                }
                if (IsValidNamePair(given, family)) return (given, family, source);
            }
            return ("John", "Smith", NameSource.NorthCarolina);
        }

        private (string Given, string Family) GenerateNcBaseName(Random random) {
            string first = PickGiven(NameSource.NorthCarolina, random);
            string family = PickFamily(NameSource.NorthCarolina, random);

            double givenStyle = random.NextDouble();
            string given = givenStyle switch {
                < SingleGivenNameShare => first,
                < SingleGivenNameShare + TwoGivenNamesShare => $"{first} {PickGiven(NameSource.NorthCarolina, random)}",
                < SingleGivenNameShare + TwoGivenNamesShare + MiddleInitialShare => $"{first} {MiddleInitials[random.Next(MiddleInitials.Length)]}{(random.Next(2) == 0 ? "." : "")}",
                _ => $"{first}-{PickGiven(NameSource.NorthCarolina, random)}"
            };

            if (random.NextDouble() < SuffixShare) {
                given = $"{given} {Suffixes[random.Next(Suffixes.Length)]}";
            }
            if (random.NextDouble() < DualSurnameShare) {
                string secondFamily = PickFamily(NameSource.NorthCarolina, random);
                string sep = random.NextDouble() < DualSurnameHyphenChance ? "-" : " ";
                family = $"{family}{sep}{secondFamily}";
            }
            return (given, family);
        }

        private (string Given, string Family) GenerateWikidataBaseName(Random random) {
            string given = sources.WikidataGiven[random.Next(sources.WikidataGiven.Length)];
            string family = PickFamily(NameSource.Wikidata, random);
            if (AbdulNames.GetRoot(given) != null) {
                return (given, random.NextDouble() < ArabicNames.ArabicFamilyChance
                    ? ArabicNames.CreateFamilyName(isWoman: false, random)
                    : family);
            }

            if (random.NextDouble() < WikidataMiddleNameShare) {
                given = $"{given} {PickGiven(NameSource.Wikidata, random)}";
            }
            if (random.NextDouble() < WikidataDualSurnameShare) {
                string sep = random.NextDouble() < DualSurnameHyphenChance ? "-" : " ";
                family = $"{family}{sep}{PickFamily(NameSource.Wikidata, random)}";
            }
            return (given, family);
        }

        private (string Given, string Family) GenerateArabicBaseName(Random random) {
            string given;
            bool isWoman = false;
            if (random.NextDouble() < ArabicNames.AbdulNameChance) {
                given = AbdulNames.Create(random);
            } else {
                isWoman = random.NextDouble() < ArabicNames.WomanChance;
                given = isWoman ? ArabicNames.PickWomansName(random) : ArabicNames.PickMansName(random);
            }
            string family = random.NextDouble() < ArabicNames.ArabicFamilyChance
                ? ArabicNames.CreateFamilyName(isWoman, random)
                : PickFamily(NameSource.NorthCarolina, random);
            return (given, family);
        }

        private (string Given, string Family) GenerateParticleBaseName(Random random) {
            (string joined, string spaced) = ParticlePairs[random.Next(ParticlePairs.Length)];
            string particle = random.Next(3) switch {
                0 => spaced,
                1 => ToTitleWords(spaced),
                _ => TitleCaseAscii(joined)
            };
            string givenName = PickGiven(NameSource.NorthCarolina, random);
            string familyRoot = PickFamily(NameSource.NorthCarolina, random);
            return (givenName, $"{particle} {familyRoot}");
        }

        private (string Given, string Family) CreateAlternateNameForPerson(string given, string family, NameSource source, Random random) {
            if (random.Next(2) == 0) {
                return (given, PickFamily(source, random));
            }
            return CreateVariantInField(given, isGiven: true, random) is string altGiven
                ? (altGiven, family)
                : CreateExtraOrMissingPair(given, family, source, random);
        }

        // Real variant spelling or name-group partner.
        private (string Given, string Family) CreateVariantPair(string anchorGiven, string anchorFamily, NameSource source, Random random) {
            bool modifyGiven = random.NextDouble() < GivenNameVariantChance;
            if (modifyGiven && CreateVariantInField(anchorGiven, isGiven: true, random) is string altGiven) {
                return (altGiven, anchorFamily);
            }
            if (CreateVariantInField(anchorFamily, isGiven: false, random) is string altFamily) {
                return (anchorGiven, altFamily);
            }
            if (!modifyGiven && CreateVariantInField(anchorGiven, isGiven: true, random) is string altGiven2) {
                return (altGiven2, anchorFamily);
            }
            return CreateExtraOrMissingPair(anchorGiven, anchorFamily, source, random);
        }

        private string? CreateVariantInField(string rawField, bool isGiven, Random random) {
            string[] words = PersonNameDatabase.Standardize(rawField).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int target = Array.FindIndex(words, word => !NameUnits.IsParticle(word));
            if (target < 0) return null;
            string targetWord = words[target];
            string simplified = targetWord.SimplifiedWord()!;

            bool isAbdulRoot = target > 0 && words[target - 1] == AbdulNames.AloneWord;
            string? replacement = isAbdulRoot ? AbdulNames.RespellRoot(targetWord, random)?.ToLowerInvariant() : null;
            if (replacement == null && sources.NameGroupPartnersBySimplified.TryGetValue(simplified, out string[]? partners)
                && random.NextDouble() < NameGroupVariantChance) {
                replacement = partners[random.Next(partners.Length)];
            }
            if (replacement == null) {
                Dictionary<string, WeightedWord[]> simpMap = isGiven ? sources.GivenBySimplified : sources.FamilyBySimplified;
                if (simpMap.TryGetValue(simplified, out WeightedWord[]? simpBucket)) {
                    replacement = NameDataSources.SampleAlternative(simpBucket, targetWord, random);
                }
            }
            if (replacement == null) {
                string amphone = Amphone.Encode(targetWord);
                if (amphone.Length > 0) {
                    Dictionary<string, WeightedWord[]> ampMap = isGiven ? sources.GivenByAmphone : sources.FamilyByAmphone;
                    if (ampMap.TryGetValue(amphone, out WeightedWord[]? ampBucket)) {
                        replacement = NameDataSources.SampleAlternative(ampBucket, targetWord, random);
                    }
                }
            }
            if (replacement == null) return null;

            words[target] = replacement;
            var rebuilt = new List<string>(words.Length);
            for (int i = 0; i < words.Length; i++) {
                rebuilt.Add(words[i] == AbdulNames.AloneWord && i + 1 < words.Length
                    ? AbdulNames.Format(TitleCaseAscii(words[++i]), random)
                    : FormatNcWord(words[i], random));
            }
            return string.Join(' ', rebuilt);
        }

        // Adds or removes a non-conflicting middle name/initial, suffix, or second surname.
        private (string Given, string Family) CreateExtraOrMissingPair(string anchorGiven, string anchorFamily, NameSource source, Random random) {
            string[] givenUnits = NameUnits.Split(anchorGiven, splitHyphens: false);
            string[] familyUnits = NameUnits.Split(anchorFamily, splitHyphens: true);

            if (givenUnits.Length > 1 && random.Next(2) == 0) {
                return (string.Join(' ', givenUnits[..^1]), anchorFamily);
            }
            if (familyUnits.Length > 1 && random.Next(2) == 0) {
                return (anchorGiven, familyUnits[0]);
            }
            if (random.Next(2) == 0) {
                string extra = PickExtraGivenName(anchorGiven, source, random);
                // Keep any generational suffix at the end of GivenNames.
                string expanded = givenUnits.Length > 1 && NameUnits.IsSuffix(givenUnits[^1])
                    ? $"{string.Join(' ', givenUnits[..^1])} {extra} {givenUnits[^1]}"
                    : $"{anchorGiven} {extra}";
                if (expanded.Length <= MaxNameFieldLength) return (expanded, anchorFamily);
            }
            string extraSurname = PickFamily(source, random);
            string sep = random.Next(2) == 0 ? "-" : " ";
            string expandedFamily = $"{anchorFamily}{sep}{extraSurname}";
            return expandedFamily.Length <= MaxNameFieldLength ? (anchorGiven, expandedFamily) : (anchorGiven, anchorFamily);
        }

        private string PickExtraGivenName(string anchorGiven, NameSource source, Random random) {
            if (random.Next(3) == 0) return MiddleInitials[random.Next(MiddleInitials.Length)] + ".";
            return AbdulNames.GetRoot(anchorGiven) != null
                ? ArabicNames.PickMansName(random)
                : PickGiven(source, random);
        }

        private (string Given, string Family) CreateConflictingPair(string anchorGiven, string anchorFamily, NameSource source, Random random) {
            string[] givenUnits = NameUnits.Split(anchorGiven, splitHyphens: false);
            if (givenUnits.Length >= 2 && FlipSuffix(givenUnits[^1]) is string flippedSuffix) {
                givenUnits[^1] = flippedSuffix;
                return (string.Join(' ', givenUnits), anchorFamily);
            }
            int abdulUnit = Array.FindIndex(givenUnits, unit => AbdulNames.GetRoot(unit) != null);
            if (abdulUnit >= 0) {
                givenUnits[abdulUnit] = AbdulNames.Create(random, exceptRoot: AbdulNames.GetRoot(givenUnits[abdulUnit]));
                return (string.Join(' ', givenUnits), anchorFamily);
            }
            if (givenUnits.Length >= 2) {
                givenUnits[1] = PickDifferent(PickGiven, givenUnits[1], source, random);
                return (string.Join(' ', givenUnits), anchorFamily);
            }
            if (ArabicNames.IsArabicFamilyName(anchorFamily)) {
                string[] familyUnits = NameUnits.Split(anchorFamily, splitHyphens: true);
                familyUnits[^1] = ArabicNames.ChangeFamilyNamePart(familyUnits[^1], random);
                return (anchorGiven, string.Join(' ', familyUnits));
            }
            string[] familyTokens = anchorFamily.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (familyTokens.Length >= 2) {
                familyTokens[^1] = PickDifferent(PickFamily, familyTokens[^1], source, random);
                return (anchorGiven, string.Join(' ', familyTokens));
            }
            string middle = PickDifferent(PickGiven, anchorGiven, source, random);
            return ($"{anchorGiven} {middle}", anchorFamily);
        }

        private static (string Given, string Family) CreateSpacedFusedPair(string anchorGiven, string anchorFamily, NameSource source, Random random) {
            if (anchorFamily.Contains('-')) {
                return (anchorGiven, random.Next(2) == 0 ? anchorFamily.Replace('-', ' ') : anchorFamily.Replace("-", ""));
            }
            string[] familyTokens = anchorFamily.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (familyTokens.Length >= 2) {
                string fusedFamily = FuseFirstTwo(familyTokens);
                if (fusedFamily.Length <= MaxNameFieldLength) return (anchorGiven, fusedFamily);
            }
            string[] givenTokens = anchorGiven.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (givenTokens.Length >= 2 && !givenTokens[1].EndsWith('.') && givenTokens[1].Length >= 2 && !NameUnits.IsSuffix(givenTokens[1]) && !IsAbdulAlone(anchorGiven)) {
                string fusedGiven = FuseFirstTwo(givenTokens);
                if (fusedGiven.Length <= MaxNameFieldLength) return (fusedGiven, anchorFamily);
            }
            return (anchorGiven, anchorFamily);
        }

        // Joins the first two words into one, so that "Mary Ann Lee" becomes "Maryann Lee".
        private static string FuseFirstTwo(string[] words) =>
            string.Join(' ', [words[0] + words[1].ToLowerInvariant(), .. words[2..]]);

        // True for "Abdul Michael", whose words can't be fused into one the way "Abdulkarim" is.
        private static bool IsAbdulAlone(string given) =>
            AbdulNames.GetRoot(given) is string root && !AbdulNames.IsTheophoricRoot(root);

        private static string? FlipSuffix(string token) => token.TrimEnd('.').ToUpperInvariant() switch {
            "JR" => "Sr.",
            "SR" => "Jr.",
            "II" => "III",
            "III" => "II",
            "IV" => "III",
            _ => null
        };

        private static (string Given, string Family) CreateFullTranspositionPair(string anchorGiven, string anchorFamily, NameSource source, Random random) =>
            (anchorFamily, anchorGiven);

        private (string Given, string Family) CreatePartialTranspositionPair(string anchorGiven, string anchorFamily, NameSource source, Random random) {
            string[] familyUnits = NameUnits.Split(anchorFamily, splitHyphens: true);
            if (familyUnits.Length >= 2) {
                string moved = familyUnits[0];
                string remaining = string.Join(' ', familyUnits[1..]);
                string newGiven = $"{anchorGiven} {moved}";
                if (newGiven.Length <= MaxNameFieldLength) return (newGiven, remaining);
            }
            string shiftedGiven = $"{anchorGiven} {PickFamily(source, random)}";
            return shiftedGiven.Length <= MaxNameFieldLength ? (shiftedGiven, anchorFamily) : (anchorFamily, anchorGiven);
        }

        private static bool IsValidNamePair(string given, string family) {
            if (given.Length == 0 || given.Length > MaxNameFieldLength || family.Length == 0 || family.Length > MaxNameFieldLength) return false;
            string stdGiven = PersonNameDatabase.Standardize(given), stdFamily = PersonNameDatabase.Standardize(family);
            if (stdGiven.Length == 0 || stdFamily.Length == 0) return false;
            int givenWords = stdGiven.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            int familyWords = stdFamily.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            return givenWords is >= 1 and <= MaxWordsPerField && familyWords is >= 1 and <= MaxWordsPerField
                && AbdulNames.IsAcceptable(given, family);
        }

        private static string TitleCaseAscii(string word) =>
            word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];

        private static string ToTitleWords(string text) =>
            string.Join(' ', text.Split(' ').Select(TitleCaseAscii));
    }
}
