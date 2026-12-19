// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>One generated person record ready to insert into the database.</summary>
    internal sealed record GeneratedPerson(
        DateOnly Birthdate,
        List<(string GivenNames, string FamilyNames)> Names,
        int? AnchorIndex,
        string? Cohort,
        string? BirthdateMatch);

    /// <summary>Deterministically generates realistic pre-normalization person names, intentional near-match and
    /// conflict cohorts, and controlled-density non-null birthdates.</summary>
    internal sealed class NameGenerator {
        /// <summary>Maximum number of people that <c>PersonBuilder</c> will generate in one run.</summary>
        public const int MaxPeople = 500_000;

        /// <summary>Latest birthdate generated (date range extends backwards from here).</summary>
        public static readonly DateOnly EndDate = new(2005, 12, 31);

        // Lean curated map of common Spanish & French accents (including ñ and ç) applied sparingly to NC words.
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

        // Authentic Irish/Italian apostrophe forms that round-trip cleanly through NormalizeString.
        internal static readonly Dictionary<string, string> ApostropheForms = new(StringComparer.Ordinal) {
            ["obrien"] = "O'Brien", ["oconnor"] = "O'Connor", ["oneil"] = "O'Neil", ["oneill"] = "O'Neill",
            ["osullivan"] = "O'Sullivan", ["odonnell"] = "O'Donnell", ["omalley"] = "O'Malley",
            ["oreilly"] = "O'Reilly", ["dangelo"] = "D'Angelo", ["damico"] = "D'Amico", ["dantonio"] = "D'Antonio"
        };

        // Verified Saint-name roots where "St. X" / "St X" / "StX" all round-trip to "stx" via StandardizeName.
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

        // Authentic Arabic theophoric pre-standardization forms that all round-trip to "abdul <root>".
        internal static readonly string[] AbdulRoots = [
            "Rahman", "Aziz", "Karim", "Malik", "Hamid", "Latif", "Majid", "Qadir", "Salam", "Wahab", "Hakim", "Rashid"
        ];

        private static readonly string[] Suffixes = ["Jr.", "Jr", "Sr.", "Sr", "III", "II"];
        private static readonly string[] MiddleInitials = [
            "A", "B", "C", "D", "E", "F", "G", "H", "J", "K", "L", "M", "N", "P", "R", "S", "T", "W"
        ];

        private readonly NameDataSources sources;

        /// <summary>Initializes a new <see cref="NameGenerator"/> using the loaded <paramref name="sources"/>.</summary>
        public NameGenerator(NameDataSources sources) {
            this.sources = sources;
        }

        /// <summary>Computes the number of distinct calendar days so that average people per birthdate is
        /// <c>min(5% of count, 100)</c> (never exceeding 100).</summary>
        public static int ComputeDateRangeDays(int count) {
            ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
            return count < 20 ? count : Math.Max(20, (int)Math.Ceiling(count / 100.0));
        }

        /// <summary>Generates a realistic fuzzy birthdate variant (month/day swap, year last-two-digit swap, or
        /// off-by-1 day) guaranteed to be a valid date distinct from <paramref name="original"/> and at most
        /// <see cref="EndDate"/>.</summary>
        public static DateOnly CreateFuzzyBirthdate(DateOnly original, Random random) {
            int[] order = [0, 1, 2];
            random.Shuffle(order);
            foreach (int mode in order) {
                DateOnly? candidate = mode switch {
                    0 => TrySwapMonthDay(original),
                    1 => TrySwapYearDigits(original),
                    _ => TryOffsetDay(original, random.Next(2) == 0 ? 1 : -1)
                };
                if (candidate is DateOnly valid && valid != original && valid <= EndDate) return valid;
            }
            // Guaranteed fallback: step back 1 day if on EndDate, forward 1 day otherwise.
            return original == EndDate ? original.AddDays(-1) : original.AddDays(1);
        }

        /// <summary>Applies lean pre-standardization formatting to an NC word that round-trips identically through
        /// <c>NormalizeString(CommonTypos).StandardizeName()</c>.</summary>
        internal static string FormatNcWord(string ncWord, Random random, bool allowFormattingNoise = true) {
            if (allowFormattingNoise && ApostropheForms.TryGetValue(ncWord, out string? apostrophe) && random.NextDouble() < 0.65) {
                return ApplyCaseVariation(apostrophe, random);
            }
            if (allowFormattingNoise && AccentedForms.TryGetValue(ncWord, out string? accented) && random.NextDouble() < 0.25) {
                return ApplyCaseVariation(accented, random);
            }
            if (allowFormattingNoise && SaintNames.TryGetValue(ncWord, out string? saintRoot)) {
                int roll = random.Next(3);
                string formatted = roll switch {
                    0 => "St. " + saintRoot,
                    1 => "St " + saintRoot,
                    _ => "St" + saintRoot
                };
                return ApplyCaseVariation(formatted, random);
            }
            // Split unambiguous mc* words occasionally ("McDonald" <-> "Mc Donald") only when StandardizeName rejoins them.
            if (allowFormattingNoise && ncWord.Length >= 4 && ncWord.StartsWith("mc", StringComparison.Ordinal)) {
                string rest = ncWord[2..];
                string split = "Mc " + TitleCaseAscii(rest);
                if (Standardize(split) == ncWord) {
                    string formatted = random.NextDouble() < 0.35 ? split : "Mc" + TitleCaseAscii(rest);
                    return ApplyCaseVariation(formatted, random);
                }
                return ApplyCaseVariation("Mc" + TitleCaseAscii(rest), random);
            }
            return ApplyCaseVariation(TitleCaseAscii(ncWord), random);
        }

        /// <summary>Generates an authentic pre-standardization Arabic <c>abdul</c>-type name (all round-tripping
        /// to <c>"abdul &lt;root&gt;"</c>).</summary>
        internal static string FormatAbdulName(string root, Random random) {
            string lowerRoot = root.ToLowerInvariant();
            string[] forms = [
                $"Abd al-{root}",
                $"Abd Al {root}",
                $"Abdul-{root}",
                $"Abdul {root}",
                $"Abdel {root}",
                $"Abdel{lowerRoot}",
                $"Abdur{lowerRoot}"
            ];
            // Pick only forms that truly round-trip to "abdul <lowerRoot>".
            string expected = $"abdul {lowerRoot}";
            int start = random.Next(forms.Length);
            for (int k = 0; k < forms.Length; k++) {
                string candidate = forms[(start + k) % forms.Length];
                if (Standardize(candidate) == expected) return candidate;
            }
            return $"Abdul {root}";
        }

        /// <summary>Generates <paramref name="count"/> deterministic people using <paramref name="seed"/>.</summary>
        public List<GeneratedPerson> Generate(int count, int seed) {
            ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxPeople);

            var random = new Random(seed);
            int days = ComputeDateRangeDays(count);
            DateOnly startDate = EndDate.AddDays(-(days - 1));

            // Compute exact cohort counts; any rounding remainder goes to Base so total == count.
            int variantCount = (int)(count * 0.08);
            int extraMissingCount = (int)(count * 0.07);
            int conflictCount = (int)(count * 0.06);
            int spacedFusedCount = (int)(count * 0.02);
            int fullTransCount = (int)(count * 0.01);
            int partialTransCount = (int)(count * 0.01);
            int derivedTotal = variantCount + extraMissingCount + conflictCount + spacedFusedCount + fullTransCount + partialTransCount;
            int baseCount = count - derivedTotal;
            if (baseCount < 1) {
                baseCount = count;
                variantCount = extraMissingCount = conflictCount = spacedFusedCount = fullTransCount = partialTransCount = 0;
            }

            var people = new List<GeneratedPerson>(count);

            // 1. Base population (~75%)
            for (int i = 0; i < baseCount; i++) {
                DateOnly dob = startDate.AddDays(random.Next(days));
                (string given, string family) = GenerateBaseName(random);
                var names = new List<(string, string)>(2) { (given, family) };
                if (random.NextDouble() < 0.05) {
                    (string given2, string family2) = CreateAlternateNameForPerson(given, family, random);
                    if (IsValidNamePair(given2, family2) && (given2 != given || family2 != family)) {
                        names.Add((given2, family2));
                    }
                }
                people.Add(new GeneratedPerson(dob, names, null, null, null));
            }

            // 2. Intentional derived cohorts (~25%) anchored to base people
            int[] multiWordBase = Enumerable.Range(0, baseCount)
                .Where(idx => HasMultipleTokens(people[idx].Names[0].GivenNames) || HasMultipleTokens(people[idx].Names[0].FamilyNames))
                .ToArray();
            int[] multiFamilyBase = Enumerable.Range(0, baseCount)
                .Where(idx => HasMultipleTokens(people[idx].Names[0].FamilyNames))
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
            Func<string, string, Random, (string Given, string Family)> derive,
            Random random) {
            for (int i = 0; i < cohortCount; i++) {
                int anchorIndex = preferredAnchors is { Length: > 0 }
                    ? preferredAnchors[random.Next(preferredAnchors.Length)]
                    : random.Next(baseCount);
                GeneratedPerson anchor = people[anchorIndex];
                (string anchorGiven, string anchorFamily) = anchor.Names[0];
                (string given, string family) = derive(anchorGiven, anchorFamily, random);
                if (!IsValidNamePair(given, family)) {
                    (given, family) = (anchorGiven, anchorFamily);
                }
                bool fuzzyDob = random.NextDouble() < 0.25;
                DateOnly dob = fuzzyDob ? CreateFuzzyBirthdate(anchor.Birthdate, random) : anchor.Birthdate;
                people.Add(new GeneratedPerson(dob, [(given, family)], anchorIndex, cohortName, fuzzyDob ? "Fuzzy" : "Exact"));
            }
        }

        private (string Given, string Family) GenerateBaseName(Random random) {
            for (int attempt = 0; attempt < 20; attempt++) {
                double roll = random.NextDouble();
                (string given, string family) = roll switch {
                    < 0.68 => GenerateNcBaseName(random),
                    < 0.96 => GenerateWikidataBaseName(random),
                    _ => GenerateParticleOrAbdulBaseName(random)
                };
                if (IsValidNamePair(given, family)) return (given, family);
            }
            return ("John", "Smith");
        }

        private (string Given, string Family) GenerateNcBaseName(Random random) {
            string first = FormatNcWord(NameDataSources.SampleWeighted(sources.GivenWords, random), random);
            string family = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);

            double givenStyle = random.NextDouble();
            string given = givenStyle switch {
                < 0.30 => first,
                < 0.72 => $"{first} {FormatNcWord(NameDataSources.SampleWeighted(sources.GivenWords, random), random)}",
                < 0.90 => $"{first} {MiddleInitials[random.Next(MiddleInitials.Length)]}{(random.Next(2) == 0 ? "." : "")}",
                _ => $"{first}-{FormatNcWord(NameDataSources.SampleWeighted(sources.GivenWords, random), random)}"
            };

            if (random.NextDouble() < 0.08) {
                given = $"{given} {Suffixes[random.Next(Suffixes.Length)]}";
            }
            if (random.NextDouble() < 0.14) {
                string secondFamily = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
                string sep = random.NextDouble() < 0.45 ? "-" : " ";
                family = $"{family}{sep}{secondFamily}";
            }
            return (given, family);
        }

        private (string Given, string Family) GenerateWikidataBaseName(Random random) {
            // Bias toward Latin script (~88%) while still exercising Cyrillic, Greek, Arabic, Hebrew, Devanagari, East Asian.
            ScriptFamily script = random.NextDouble() < 0.88 && sources.WikidataGivenByScript.ContainsKey(ScriptFamily.Latin)
                ? ScriptFamily.Latin
                : sources.UsableWikidataScripts[random.Next(sources.UsableWikidataScripts.Length)];

            string[] givenList = sources.WikidataGivenByScript[script];
            string[] familyList = sources.WikidataFamilyByScript[script];
            string given = givenList[random.Next(givenList.Length)];
            string family = familyList[random.Next(familyList.Length)];

            if (script == ScriptFamily.Latin && random.NextDouble() < 0.25) {
                string middle = givenList[random.Next(givenList.Length)];
                if (given.Length + 1 + middle.Length <= 256) given = $"{given} {middle}";
            }
            if (script == ScriptFamily.Latin && random.NextDouble() < 0.15) {
                string second = familyList[random.Next(familyList.Length)];
                string sep = random.NextDouble() < 0.45 ? "-" : " ";
                if (family.Length + 1 + second.Length <= 256) family = $"{family}{sep}{second}";
            }
            return (given, family);
        }

        private (string Given, string Family) GenerateParticleOrAbdulBaseName(Random random) {
            if (random.Next(2) == 0) {
                string root = AbdulRoots[random.Next(AbdulRoots.Length)];
                string given = FormatAbdulName(root, random);
                string family = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
                if (random.Next(2) == 0) family = (random.Next(2) == 0 ? "Al-" : "Al ") + family;
                return (given, family);
            }
            (string joined, string spaced) = ParticlePairs[random.Next(ParticlePairs.Length)];
            string particle = random.Next(3) switch {
                0 => spaced,
                1 => ToTitleWords(spaced),
                _ => TitleCaseAscii(joined)
            };
            string givenName = FormatNcWord(NameDataSources.SampleWeighted(sources.GivenWords, random), random);
            string familyRoot = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
            return (givenName, $"{particle} {familyRoot}");
        }

        // Generates a second PersonName row for the same person (either surname change or nickname/cultural alias).
        private (string Given, string Family) CreateAlternateNameForPerson(string given, string family, Random random) {
            if (random.Next(2) == 0) {
                // Married/maiden surname change (same given name, new family name)
                string newFamily = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
                return (given, newFamily);
            }
            // Given-name alias via namegroups.csv if available, otherwise drop/add middle name
            return CreateVariantInField(given, isGiven: true, random) is string altGiven
                ? (altGiven, family)
                : CreateExtraOrMissingPair(given, family, random);
        }

        // Real variant spelling or name-group partner (no synthetic typo injection).
        private (string Given, string Family) CreateVariantPair(string anchorGiven, string anchorFamily, Random random) {
            bool modifyGiven = random.NextDouble() < 0.65;
            if (modifyGiven && CreateVariantInField(anchorGiven, isGiven: true, random) is string altGiven) {
                return (altGiven, anchorFamily);
            }
            if (CreateVariantInField(anchorFamily, isGiven: false, random) is string altFamily) {
                return (anchorGiven, altFamily);
            }
            if (!modifyGiven && CreateVariantInField(anchorGiven, isGiven: true, random) is string altGiven2) {
                return (altGiven2, anchorFamily);
            }
            return CreateExtraOrMissingPair(anchorGiven, anchorFamily, random);
        }

        private string? CreateVariantInField(string rawField, bool isGiven, Random random) {
            string[] words = Standardize(rawField).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return null;
            int idx = 0;
            string targetWord = words[idx];
            string simplified = targetWord.SimplifiedWord()!;

            string? replacement = null;
            // 1. Prefer curated namegroups.csv partner (~50% when available) for realistic nicknames/cultural forms.
            if (sources.NameGroupPartnersBySimplified.TryGetValue(simplified, out string[]? partners) && random.NextDouble() < 0.55) {
                replacement = partners[random.Next(partners.Length)];
            }
            // 2. Otherwise pick a real alternate spelling from NC SimplifiedWord bucket.
            Dictionary<string, WeightedWord[]> simpMap = isGiven ? sources.GivenBySimplified : sources.FamilyBySimplified;
            if (replacement == null && simpMap.TryGetValue(simplified, out WeightedWord[]? simpBucket)) {
                replacement = NameDataSources.SampleAlternative(simpBucket, targetWord, random);
            }
            // 3. Otherwise pick a real phonetic neighbor from NC Amphone bucket.
            Dictionary<string, WeightedWord[]> ampMap = isGiven ? sources.GivenByAmphone : sources.FamilyByAmphone;
            string amphone = Amphone.Encode(targetWord);
            if (replacement == null && amphone.Length > 0 && ampMap.TryGetValue(amphone, out WeightedWord[]? ampBucket)) {
                replacement = NameDataSources.SampleAlternative(ampBucket, targetWord, random);
            }
            if (replacement == null) return null;

            string[] rebuilt = new string[words.Length];
            for (int i = 0; i < words.Length; i++) {
                rebuilt[i] = FormatNcWord(i == idx ? replacement : words[i], random);
            }
            return string.Join(' ', rebuilt);
        }

        // Adds or removes a non-conflicting middle name/initial, suffix, or second surname.
        private (string Given, string Family) CreateExtraOrMissingPair(string anchorGiven, string anchorFamily, Random random) {
            string[] givenTokens = anchorGiven.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] familyTokens = anchorFamily.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);

            if (givenTokens.Length > 1 && random.Next(2) == 0) {
                return (string.Join(' ', givenTokens[..^1]), anchorFamily);
            }
            if (familyTokens.Length > 1 && random.Next(2) == 0) {
                return (anchorGiven, familyTokens[0]);
            }
            if (random.Next(2) == 0) {
                string extra = random.Next(3) == 0
                    ? MiddleInitials[random.Next(MiddleInitials.Length)] + "."
                    : FormatNcWord(NameDataSources.SampleWeighted(sources.GivenWords, random), random);
                // Keep any generational suffix at the end of GivenNames.
                string expanded = givenTokens.Length > 1 && IsSuffix(givenTokens[^1])
                    ? $"{string.Join(' ', givenTokens[..^1])} {extra} {givenTokens[^1]}"
                    : $"{anchorGiven} {extra}";
                if (expanded.Length <= 256) return (expanded, anchorFamily);
            }
            string extraSurname = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
            string sep = random.Next(2) == 0 ? "-" : " ";
            string expandedFamily = $"{anchorFamily}{sep}{extraSurname}";
            return expandedFamily.Length <= 256 ? (anchorGiven, expandedFamily) : (anchorGiven, anchorFamily);
        }

        // Keeps core name + birthdate, but introduces a conflicting suffix, middle name, or second surname.
        private (string Given, string Family) CreateConflictingPair(string anchorGiven, string anchorFamily, Random random) {
            string[] givenTokens = anchorGiven.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (givenTokens.Length >= 2) {
                if (FlipSuffix(givenTokens[^1]) is string flippedSuffix) {
                    givenTokens[^1] = flippedSuffix;
                    return (string.Join(' ', givenTokens), anchorFamily);
                }
                string replacement = PickDifferentNcWord(sources.GivenWords, givenTokens[1], random);
                givenTokens[1] = FormatNcWord(replacement, random);
                return (string.Join(' ', givenTokens), anchorFamily);
            }
            string[] familyTokens = anchorFamily.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (familyTokens.Length >= 2) {
                familyTokens[^1] = FormatNcWord(PickDifferentNcWord(sources.FamilyWords, familyTokens[^1], random), random);
                return (anchorGiven, string.Join(' ', familyTokens));
            }
            string middle = FormatNcWord(PickDifferentNcWord(sources.GivenWords, anchorGiven, random), random);
            return ($"{anchorGiven} {middle}", anchorFamily);
        }

        // Produces spaced vs. fused particle/compound variations ("Van Dyke" <-> "VanDyke", "Mary Ann" <-> "MaryAnn").
        private static (string Given, string Family) CreateSpacedFusedPair(string anchorGiven, string anchorFamily, Random random) {
            if (anchorFamily.Contains('-')) {
                return (anchorGiven, random.Next(2) == 0 ? anchorFamily.Replace('-', ' ') : anchorFamily.Replace("-", ""));
            }
            string[] familyTokens = anchorFamily.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (familyTokens.Length >= 2) {
                string fusedFamily = familyTokens[0] + familyTokens[1].ToLowerInvariant()
                    + (familyTokens.Length > 2 ? " " + string.Join(' ', familyTokens[2..]) : "");
                if (fusedFamily.Length <= 256) return (anchorGiven, fusedFamily);
            }
            string[] givenTokens = anchorGiven.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (givenTokens.Length >= 2 && !givenTokens[1].EndsWith('.') && givenTokens[1].Length >= 2 && !IsSuffix(givenTokens[1])) {
                string fusedGiven = givenTokens[0] + givenTokens[1].ToLowerInvariant()
                    + (givenTokens.Length > 2 ? " " + string.Join(' ', givenTokens[2..]) : "");
                if (fusedGiven.Length <= 256) return (fusedGiven, anchorFamily);
            }
            return (anchorGiven, anchorFamily);
        }

        private static bool IsSuffix(string token) => FlipSuffix(token) != null;

        private static string? FlipSuffix(string token) => token.TrimEnd('.').ToUpperInvariant() switch {
            "JR" => "Sr.",
            "SR" => "Jr.",
            "II" => "III",
            "III" => "II",
            "IV" => "III",
            _ => null
        };

        // Full given/family transposition (e.g. Given="Williams", Family="Mary").
        private static (string Given, string Family) CreateFullTranspositionPair(string anchorGiven, string anchorFamily, Random _) =>
            (anchorFamily, anchorGiven);

        // Partial transposition: moves one word of a dual/multi-word family name into GivenNames (e.g. Given="Juan Gomez", Family="Portillo").
        private (string Given, string Family) CreatePartialTranspositionPair(string anchorGiven, string anchorFamily, Random random) {
            string[] familyTokens = anchorFamily.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (familyTokens.Length >= 2) {
                string moved = familyTokens[0];
                string remaining = string.Join(' ', familyTokens[1..]);
                string newGiven = $"{anchorGiven} {moved}";
                if (newGiven.Length <= 256) return (newGiven, remaining);
            }
            // If anchor had a single surname, synthesize a dual-surname partial transposition.
            string firstSurname = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
            string shiftedGiven = $"{anchorGiven} {firstSurname}";
            return shiftedGiven.Length <= 256 ? (shiftedGiven, anchorFamily) : (anchorFamily, anchorGiven);
        }

        private static string PickDifferentNcWord(WeightedWord[] pool, string avoidRaw, Random random) {
            string avoidStd = Standardize(avoidRaw);
            for (int i = 0; i < 10; i++) {
                string candidate = NameDataSources.SampleWeighted(pool, random);
                if (!string.Equals(candidate, avoidStd, StringComparison.Ordinal)) return candidate;
            }
            return NameDataSources.SampleWeighted(pool, random);
        }

        private static DateOnly? TrySwapMonthDay(DateOnly d) {
            if (d.Day > 12 || d.Day == d.Month) return null;
            int maxDay = DateTime.DaysInMonth(d.Year, d.Day);
            return d.Month <= maxDay ? new DateOnly(d.Year, d.Day, d.Month) : null;
        }

        private static DateOnly? TrySwapYearDigits(DateOnly d) {
            int century = (d.Year / 100) * 100;
            int tens = (d.Year % 100) / 10;
            int ones = d.Year % 10;
            if (tens == ones) return null;
            int newYear = century + (ones * 10) + tens;
            if (newYear < 1900 || newYear > EndDate.Year) return null;
            if (d.Day > DateTime.DaysInMonth(newYear, d.Month)) return null;
            return new DateOnly(newYear, d.Month, d.Day);
        }

        private static DateOnly? TryOffsetDay(DateOnly d, int delta) {
            DateOnly shifted = d.AddDays(delta);
            return shifted <= EndDate ? shifted : null;
        }

        private static bool IsValidNamePair(string given, string family) {
            if (given.Length == 0 || given.Length > 256 || family.Length == 0 || family.Length > 256) return false;
            string stdGiven = Standardize(given), stdFamily = Standardize(family);
            if (stdGiven.Length == 0 || stdFamily.Length == 0) return false;
            int givenWords = stdGiven.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            int familyWords = stdFamily.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            return givenWords is >= 1 and <= 255 && familyWords is >= 1 and <= 255;
        }

        private static string Standardize(string text) =>
            text.NormalizeString(DigitHandling.CommonTypos).StandardizeName();

        private static string TitleCaseAscii(string word) =>
            word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];

        private static string ToTitleWords(string text) =>
            string.Join(' ', text.Split(' ').Select(TitleCaseAscii));

        private static string ApplyCaseVariation(string text, Random random) {
            double roll = random.NextDouble();
            if (roll < 0.05) return text.ToUpper(CultureInfo.InvariantCulture);
            if (roll < 0.08) return text.ToLower(CultureInfo.InvariantCulture);
            return text;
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
