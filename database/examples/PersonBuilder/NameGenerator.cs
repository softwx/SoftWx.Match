// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;
using SoftWx.Match.NameDatabase;
using SoftWx.Match.PersonSearch;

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

        internal const int MaxNameFieldLength = 256;

        // Matches PersonNameToNameWord.Position (1..255) in sqlite/schema.sql.
        private const int MaxWordsPerField = 255;
        private const double DualSurnameHyphenChance = 0.45;

        // Shares of the base people by name source. The rest get a constructed Arabic name.
        private const double NcNameShare = 0.68;
        private const double WikidataNameShare = 0.28;
        private const double ParticleNameShare = 0.02;

        /// <summary>Latest birthdate generated (date range extends backwards from here).</summary>
        public static readonly DateOnly EndDate = new(2005, 12, 31);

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

        public NameGenerator(NameDataSources sources) {
            this.sources = sources;
        }

        /// <summary>Computes the number of distinct calendar days so that average people per birthdate is
        /// <c>min(5% of count, 100)</c> (never exceeding 100).</summary>
        public static int ComputeDateRangeDays(int count) {
            ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
            return count < 20 ? count : Math.Max(20, (int)Math.Ceiling(count / 100.0));
        }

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
            if (ApostropheForms.TryGetValue(ncWord, out string? apostrophe) && random.NextDouble() < 0.65) {
                return apostrophe;
            }
            if (AccentedForms.TryGetValue(ncWord, out string? accented) && random.NextDouble() < 0.25) {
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
                return PersonNameDatabase.Standardize(split) == ncWord && random.NextDouble() < 0.35
                    ? split
                    : "Mc" + restTitle;
            }
            return TitleCaseAscii(ncWord);
        }

        public List<GeneratedPerson> Generate(int count, int seed) {
            ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxPeople);

            var random = new Random(seed);
            int days = ComputeDateRangeDays(count);
            DateOnly startDate = EndDate.AddDays(-(days - 1));

            int variantCount = (int)(count * 0.08);
            int extraMissingCount = (int)(count * 0.07);
            int conflictCount = (int)(count * 0.06);
            int spacedFusedCount = (int)(count * 0.02);
            int fullTransCount = (int)(count * 0.01);
            int partialTransCount = (int)(count * 0.01);
            int derivedTotal = variantCount + extraMissingCount + conflictCount + spacedFusedCount + fullTransCount + partialTransCount;
            int baseCount = count - derivedTotal;

            var people = new List<GeneratedPerson>(count);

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
                    < NcNameShare => GenerateNcBaseName(random),
                    < NcNameShare + WikidataNameShare => GenerateWikidataBaseName(random),
                    < NcNameShare + WikidataNameShare + ParticleNameShare => GenerateParticleBaseName(random),
                    _ => GenerateArabicBaseName(random)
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
                string sep = random.NextDouble() < DualSurnameHyphenChance ? "-" : " ";
                family = $"{family}{sep}{secondFamily}";
            }
            return (given, family);
        }

        private (string Given, string Family) GenerateWikidataBaseName(Random random) {
            // Bias toward Latin script while still exercising non-Latin names.
            ScriptFamily script = random.NextDouble() < 0.88 && sources.WikidataGivenByScript.ContainsKey(ScriptFamily.Latin)
                ? ScriptFamily.Latin
                : sources.UsableWikidataScripts[random.Next(sources.UsableWikidataScripts.Length)];

            string[] givenList = sources.WikidataGivenByScript[script];
            string[] familyList = sources.WikidataFamilyByScript[script];
            string given = givenList[random.Next(givenList.Length)];
            string family = familyList[random.Next(familyList.Length)];
            if (AbdulNames.GetRoot(given) != null) {
                return (given, random.NextDouble() < ArabicNames.ArabicFamilyChance
                    ? ArabicNames.CreateFamilyName(isWoman: false, random)
                    : family);
            }

            if (script == ScriptFamily.Latin && random.NextDouble() < 0.25) {
                string middle = givenList[random.Next(givenList.Length)];
                if (AbdulNames.GetRoot(middle) == null && given.Length + 1 + middle.Length <= MaxNameFieldLength) {
                    given = $"{given} {middle}";
                }
            }
            if (script == ScriptFamily.Latin && random.NextDouble() < 0.15) {
                string second = familyList[random.Next(familyList.Length)];
                string sep = random.NextDouble() < DualSurnameHyphenChance ? "-" : " ";
                if (family.Length + 1 + second.Length <= MaxNameFieldLength) family = $"{family}{sep}{second}";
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
                : FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
            return (given, family);
        }

        private (string Given, string Family) GenerateParticleBaseName(Random random) {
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

        private (string Given, string Family) CreateAlternateNameForPerson(string given, string family, Random random) {
            if (random.Next(2) == 0) {
                string newFamily = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
                return (given, newFamily);
            }
            return CreateVariantInField(given, isGiven: true, random) is string altGiven
                ? (altGiven, family)
                : CreateExtraOrMissingPair(given, family, random);
        }

        // Real variant spelling or name-group partner.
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
            string[] words = PersonNameDatabase.Standardize(rawField).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int target = Array.FindIndex(words, word => !NameUnits.IsParticle(word));
            if (target < 0) return null;
            string targetWord = words[target];
            string simplified = targetWord.SimplifiedWord()!;

            bool isAbdulRoot = target > 0 && words[target - 1] == AbdulNames.AloneWord;
            string? replacement = isAbdulRoot ? AbdulNames.RespellRoot(targetWord, random)?.ToLowerInvariant() : null;
            if (replacement == null && sources.NameGroupPartnersBySimplified.TryGetValue(simplified, out string[]? partners) && random.NextDouble() < 0.55) {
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
        private (string Given, string Family) CreateExtraOrMissingPair(string anchorGiven, string anchorFamily, Random random) {
            string[] givenUnits = NameUnits.Split(anchorGiven, splitHyphens: false);
            string[] familyUnits = NameUnits.Split(anchorFamily, splitHyphens: true);

            if (givenUnits.Length > 1 && random.Next(2) == 0) {
                return (string.Join(' ', givenUnits[..^1]), anchorFamily);
            }
            if (familyUnits.Length > 1 && random.Next(2) == 0) {
                return (anchorGiven, familyUnits[0]);
            }
            if (random.Next(2) == 0) {
                string extra = PickExtraGivenName(anchorGiven, random);
                // Keep any generational suffix at the end of GivenNames.
                string expanded = givenUnits.Length > 1 && IsSuffix(givenUnits[^1])
                    ? $"{string.Join(' ', givenUnits[..^1])} {extra} {givenUnits[^1]}"
                    : $"{anchorGiven} {extra}";
                if (expanded.Length <= MaxNameFieldLength) return (expanded, anchorFamily);
            }
            string extraSurname = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
            string sep = random.Next(2) == 0 ? "-" : " ";
            string expandedFamily = $"{anchorFamily}{sep}{extraSurname}";
            return expandedFamily.Length <= MaxNameFieldLength ? (anchorGiven, expandedFamily) : (anchorGiven, anchorFamily);
        }

        private string PickExtraGivenName(string anchorGiven, Random random) {
            if (random.Next(3) == 0) return MiddleInitials[random.Next(MiddleInitials.Length)] + ".";
            return AbdulNames.GetRoot(anchorGiven) != null
                ? ArabicNames.PickMansName(random)
                : FormatNcWord(NameDataSources.SampleWeighted(sources.GivenWords, random), random);
        }

        private (string Given, string Family) CreateConflictingPair(string anchorGiven, string anchorFamily, Random random) {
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
                string replacement = PickDifferentNcWord(sources.GivenWords, givenUnits[1], random);
                givenUnits[1] = FormatNcWord(replacement, random);
                return (string.Join(' ', givenUnits), anchorFamily);
            }
            if (ArabicNames.IsArabicFamilyName(anchorFamily)) {
                string[] familyUnits = NameUnits.Split(anchorFamily, splitHyphens: true);
                familyUnits[^1] = ArabicNames.ChangeFamilyNamePart(familyUnits[^1], random);
                return (anchorGiven, string.Join(' ', familyUnits));
            }
            string[] familyTokens = anchorFamily.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (familyTokens.Length >= 2) {
                familyTokens[^1] = FormatNcWord(PickDifferentNcWord(sources.FamilyWords, familyTokens[^1], random), random);
                return (anchorGiven, string.Join(' ', familyTokens));
            }
            string middle = FormatNcWord(PickDifferentNcWord(sources.GivenWords, anchorGiven, random), random);
            return ($"{anchorGiven} {middle}", anchorFamily);
        }

        private static (string Given, string Family) CreateSpacedFusedPair(string anchorGiven, string anchorFamily, Random random) {
            if (anchorFamily.Contains('-')) {
                return (anchorGiven, random.Next(2) == 0 ? anchorFamily.Replace('-', ' ') : anchorFamily.Replace("-", ""));
            }
            string[] familyTokens = anchorFamily.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (familyTokens.Length >= 2) {
                string fusedFamily = familyTokens[0] + familyTokens[1].ToLowerInvariant()
                    + (familyTokens.Length > 2 ? " " + string.Join(' ', familyTokens[2..]) : "");
                if (fusedFamily.Length <= MaxNameFieldLength) return (anchorGiven, fusedFamily);
            }
            string[] givenTokens = anchorGiven.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
            if (givenTokens.Length >= 2 && !givenTokens[1].EndsWith('.') && givenTokens[1].Length >= 2 && !IsSuffix(givenTokens[1]) && !IsAbdulAlone(anchorGiven)) {
                string fusedGiven = givenTokens[0] + givenTokens[1].ToLowerInvariant()
                    + (givenTokens.Length > 2 ? " " + string.Join(' ', givenTokens[2..]) : "");
                if (fusedGiven.Length <= MaxNameFieldLength) return (fusedGiven, anchorFamily);
            }
            return (anchorGiven, anchorFamily);
        }

        // True for "Abdul Michael", whose words can't be fused into one the way "Abdulkarim" is.
        private static bool IsAbdulAlone(string given) =>
            AbdulNames.GetRoot(given) is string root && !AbdulNames.IsTheophoricRoot(root);

        private static bool IsSuffix(string token) => FlipSuffix(token) != null;

        private static string? FlipSuffix(string token) => token.TrimEnd('.').ToUpperInvariant() switch {
            "JR" => "Sr.",
            "SR" => "Jr.",
            "II" => "III",
            "III" => "II",
            "IV" => "III",
            _ => null
        };

        private static (string Given, string Family) CreateFullTranspositionPair(string anchorGiven, string anchorFamily, Random _) =>
            (anchorFamily, anchorGiven);

        private (string Given, string Family) CreatePartialTranspositionPair(string anchorGiven, string anchorFamily, Random random) {
            string[] familyUnits = NameUnits.Split(anchorFamily, splitHyphens: true);
            if (familyUnits.Length >= 2) {
                string moved = familyUnits[0];
                string remaining = string.Join(' ', familyUnits[1..]);
                string newGiven = $"{anchorGiven} {moved}";
                if (newGiven.Length <= MaxNameFieldLength) return (newGiven, remaining);
            }
            string firstSurname = FormatNcWord(NameDataSources.SampleWeighted(sources.FamilyWords, random), random);
            string shiftedGiven = $"{anchorGiven} {firstSurname}";
            return shiftedGiven.Length <= MaxNameFieldLength ? (shiftedGiven, anchorFamily) : (anchorFamily, anchorGiven);
        }

        private static string PickDifferentNcWord(WeightedWord[] pool, string avoidRaw, Random random) {
            string avoidStd = PersonNameDatabase.Standardize(avoidRaw);
            for (int i = 0; i < 10; i++) {
                string candidate = NameDataSources.SampleWeighted(pool, random);
                if (!string.Equals(candidate, avoidStd, StringComparison.Ordinal)) return candidate;
            }
            return NameDataSources.SampleWeighted(pool, random);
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
