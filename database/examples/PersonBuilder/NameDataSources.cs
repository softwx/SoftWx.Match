// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SoftWx.Match.Examples;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>A single name word with its cumulative frequency weight for binary-search sampling.</summary>
    internal readonly record struct WeightedWord(string Word, long Count, long CumulativeWeight);

    /// <summary>Loads and indexes all non-census name sources: <c>NCnamewordcounts.csv</c>,
    /// <c>WIKIDATAnames.csv</c> and <c>namegroups.csv</c>, all in <c>Data/</c>.</summary>
    internal sealed class NameDataSources {
        // Values of the field column in WIKIDATAnames.csv.
        private const string WikidataGivenField = "given";
        private const string WikidataFamilyField = "family";

        // Words that fewer people have aren't used as variants of other words. This leaves out one-off typos.
        private const int MinVariantWordCount = 2;

        // Generational suffixes. Like particles, they are never picked from the NC data as a whole given or family name.
        private static readonly HashSet<string> Suffixes = new(StringComparer.Ordinal) { "jr", "sr", "ii", "iii", "iv", "v", "vi" };

        /// <summary>Frequency-weighted given-name words from <c>NCnamewordcounts.csv</c>.</summary>
        public WeightedWord[] GivenWords { get; }

        /// <summary>Frequency-weighted family-name words from <c>NCnamewordcounts.csv</c>.</summary>
        public WeightedWord[] FamilyWords { get; }

        /// <summary>NC given words grouped by <c>SimplifiedWord</c> (count at least <see cref="MinVariantWordCount"/>).</summary>
        public Dictionary<string, WeightedWord[]> GivenBySimplified { get; }

        /// <summary>NC family words grouped by <c>SimplifiedWord</c> (count at least <see cref="MinVariantWordCount"/>).</summary>
        public Dictionary<string, WeightedWord[]> FamilyBySimplified { get; }

        /// <summary>NC given words grouped by <c>Amphone</c> code (count at least <see cref="MinVariantWordCount"/>).</summary>
        public Dictionary<string, WeightedWord[]> GivenByAmphone { get; }

        /// <summary>NC family words grouped by <c>Amphone</c> code (count at least <see cref="MinVariantWordCount"/>).</summary>
        public Dictionary<string, WeightedWord[]> FamilyByAmphone { get; }

        /// <summary>Raw given names from <c>WIKIDATAnames.csv</c>.</summary>
        public string[] WikidataGiven { get; }

        /// <summary>Raw family names from <c>WIKIDATAnames.csv</c>.</summary>
        public string[] WikidataFamily { get; }

        /// <summary>Curated variant example words from <c>Data/namegroups.csv</c>, keyed by <c>SimplifiedWord</c>.</summary>
        public Dictionary<string, string[]> NameGroupPartnersBySimplified { get; }

        public string NameGroupsCsvPath { get; }

        private NameDataSources(
            WeightedWord[] givenWords,
            WeightedWord[] familyWords,
            Dictionary<string, WeightedWord[]> givenBySimplified,
            Dictionary<string, WeightedWord[]> familyBySimplified,
            Dictionary<string, WeightedWord[]> givenByAmphone,
            Dictionary<string, WeightedWord[]> familyByAmphone,
            string[] wikidataGiven,
            string[] wikidataFamily,
            Dictionary<string, string[]> nameGroupPartners,
            string nameGroupsCsvPath) {
            GivenWords = givenWords;
            FamilyWords = familyWords;
            GivenBySimplified = givenBySimplified;
            FamilyBySimplified = familyBySimplified;
            GivenByAmphone = givenByAmphone;
            FamilyByAmphone = familyByAmphone;
            WikidataGiven = wikidataGiven;
            WikidataFamily = wikidataFamily;
            NameGroupPartnersBySimplified = nameGroupPartners;
            NameGroupsCsvPath = nameGroupsCsvPath;
        }

        public static NameDataSources Load(string dataFolder) {
            string ncPath = Path.Combine(dataFolder, ExampleDatabase.NcWordCountsFileName);
            if (!File.Exists(ncPath)) throw new FileNotFoundException($"{ExampleDatabase.NcWordCountsFileName} was not found.", ncPath);
            string wikidataPath = Path.Combine(dataFolder, ExampleDatabase.WikidataNamesFileName);
            if (!File.Exists(wikidataPath)) throw new FileNotFoundException($"{ExampleDatabase.WikidataNamesFileName} was not found.", wikidataPath);
            string nameGroupsPath = Path.Combine(dataFolder, ExampleDatabase.NameGroupsFileName);
            if (!File.Exists(nameGroupsPath)) throw new FileNotFoundException($"{ExampleDatabase.NameGroupsFileName} was not found.", nameGroupsPath);

            (WeightedWord[] givenWords, WeightedWord[] familyWords,
                Dictionary<string, WeightedWord[]> givenBySimp, Dictionary<string, WeightedWord[]> familyBySimp,
                Dictionary<string, WeightedWord[]> givenByAmp, Dictionary<string, WeightedWord[]> familyByAmp) = LoadNcWordCounts(ncPath);

            string[] wikiGiven = LoadWikidataNames(wikidataPath, WikidataGivenField);
            string[] wikiFamily = LoadWikidataNames(wikidataPath, WikidataFamilyField);
            Dictionary<string, string[]> groupPartners = LoadNameGroupPartners(nameGroupsPath);

            return new NameDataSources(
                givenWords, familyWords, givenBySimp, familyBySimp, givenByAmp, familyByAmp,
                wikiGiven, wikiFamily, groupPartners, nameGroupsPath);
        }

        /// <summary>Samples a word proportionally to its frequency weight using binary search.</summary>
        public static string SampleWeighted(WeightedWord[] table, Random random) {
            long total = table[^1].CumulativeWeight;
            long target = random.NextInt64(total);
            int lo = 0, hi = table.Length - 1;
            while (lo < hi) {
                int mid = lo + ((hi - lo) >> 1);
                if (table[mid].CumulativeWeight <= target) lo = mid + 1;
                else hi = mid;
            }
            return table[lo].Word;
        }

        /// <summary>Samples a different word from a frequency-weighted bucket, or returns <see langword="null"/> if
        /// no alternative exists.</summary>
        public static string? SampleAlternative(WeightedWord[] bucket, string excludeWord, Random random) {
            long total = 0;
            foreach (WeightedWord entry in bucket) {
                if (!string.Equals(entry.Word, excludeWord, StringComparison.Ordinal)) total += entry.Count;
            }
            if (total == 0) return null;
            long target = random.NextInt64(total);
            long acc = 0;
            foreach (WeightedWord entry in bucket) {
                if (string.Equals(entry.Word, excludeWord, StringComparison.Ordinal)) continue;
                acc += entry.Count;
                if (acc > target) return entry.Word;
            }
            return null;
        }

        private static (
            WeightedWord[] Given,
            WeightedWord[] Family,
            Dictionary<string, WeightedWord[]> GivenBySimp,
            Dictionary<string, WeightedWord[]> FamilyBySimp,
            Dictionary<string, WeightedWord[]> GivenByAmp,
            Dictionary<string, WeightedWord[]> FamilyByAmp
        ) LoadNcWordCounts(string path) {
            var given = new List<WeightedWord>(250_000);
            var family = new List<WeightedWord>(400_000);
            var givenSimpBuckets = new Dictionary<string, List<(string Word, long Count)>>(StringComparer.Ordinal);
            var familySimpBuckets = new Dictionary<string, List<(string Word, long Count)>>(StringComparer.Ordinal);
            var givenAmpBuckets = new Dictionary<string, List<(string Word, long Count)>>(StringComparer.Ordinal);
            var familyAmpBuckets = new Dictionary<string, List<(string Word, long Count)>>(StringComparer.Ordinal);
            long givenCum = 0, familyCum = 0;

            using var reader = new StreamReader(path, Encoding.UTF8);
            _ = reader.ReadLine(); // header: word,given,family
            while (reader.ReadLine() is string line) {
                if (string.IsNullOrWhiteSpace(line)) continue;
                int c1 = line.IndexOf(',');
                int c2 = line.IndexOf(',', c1 + 1);
                if (c1 <= 0 || c2 <= c1 + 1) continue;

                string word = line[..c1];
                if (word.Length < 2 || word.Length > PersonNameDatabase.MaxWordLength) continue;
                bool isAbdul = word == AbdulNames.AloneWord; // a given name by itself, but not a family name
                if (Suffixes.Contains(word) || AbdulNames.IsOtherAloneSpelling(word) || (NameUnits.IsParticle(word) && !isAbdul)) continue;
                long givenCount = long.Parse(line.AsSpan(c1 + 1, c2 - c1 - 1), CultureInfo.InvariantCulture);
                long familyCount = isAbdul ? 0 : long.Parse(line.AsSpan(c2 + 1), CultureInfo.InvariantCulture);

                if (givenCount > 0) {
                    givenCum += givenCount;
                    given.Add(new WeightedWord(word, givenCount, givenCum));
                }
                if (familyCount > 0) {
                    familyCum += familyCount;
                    family.Add(new WeightedWord(word, familyCount, familyCum));
                }

                if (givenCount < MinVariantWordCount && familyCount < MinVariantWordCount) continue;
                string simplified = word.SimplifiedWord()!;
                string amphone = Amphone.Encode(word);
                if (givenCount >= MinVariantWordCount) {
                    AddBucket(givenSimpBuckets, simplified, word, givenCount);
                    if (amphone.Length > 0) AddBucket(givenAmpBuckets, amphone, word, givenCount);
                }
                if (familyCount >= MinVariantWordCount) {
                    AddBucket(familySimpBuckets, simplified, word, familyCount);
                    if (amphone.Length > 0) AddBucket(familyAmpBuckets, amphone, word, familyCount);
                }
            }

            return (
                given.ToArray(),
                family.ToArray(),
                FinalizeBuckets(givenSimpBuckets),
                FinalizeBuckets(familySimpBuckets),
                FinalizeBuckets(givenAmpBuckets),
                FinalizeBuckets(familyAmpBuckets));
        }

        private static void AddBucket(Dictionary<string, List<(string Word, long Count)>> map, string key, string word, long count) {
            if (!map.TryGetValue(key, out List<(string Word, long Count)>? list)) {
                map[key] = list = new List<(string, long)>(4);
            }
            list.Add((word, count));
        }

        // Keeps only buckets with >= 2 words, sorted deterministically by count descending then ordinal word.
        private static Dictionary<string, WeightedWord[]> FinalizeBuckets(Dictionary<string, List<(string Word, long Count)>> raw) {
            var result = new Dictionary<string, WeightedWord[]>(raw.Count, StringComparer.Ordinal);
            foreach ((string key, List<(string Word, long Count)> entries) in raw) {
                if (entries.Count < 2) continue;
                entries.Sort(static (a, b) => {
                    int cmp = b.Count.CompareTo(a.Count);
                    return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(a.Word, b.Word);
                });
                var arr = new WeightedWord[entries.Count];
                long cum = 0;
                for (int i = 0; i < entries.Count; i++) {
                    cum += entries[i].Count;
                    arr[i] = new WeightedWord(entries[i].Word, entries[i].Count, cum);
                }
                result[key] = arr;
            }
            return result;
        }

        // Reads the given or the family names from WIKIDATAnames.csv (name,field).
        private static string[] LoadWikidataNames(string path, string field) {
            var names = new List<string>();
            foreach (string line in File.ReadLines(path, Encoding.UTF8).Skip(1)) {
                int comma = line.IndexOf(',');
                if (comma <= 0 || line[(comma + 1)..] != field) continue;
                string name = line[..comma];
                if (name.Length <= NameGenerator.MaxNameFieldLength && PersonNameDatabase.Standardize(name).Length > 0) names.Add(name);
            }
            return names.ToArray();
        }

        // Indexes Data/namegroups.csv so any key can quickly sample a real partner example word (nickname/cultural/spelling).
        private static Dictionary<string, string[]> LoadNameGroupPartners(string csvPath) {
            var membersByMain = new Dictionary<string, List<(string Simplified, string Example)>>(StringComparer.Ordinal);
            using var reader = new StreamReader(csvPath, Encoding.UTF8);
            _ = reader.ReadLine(); // the header, which ExampleDatabase.CreateFreshDatabase checks later
            while (reader.ReadLine() is string line) {
                if (string.IsNullOrWhiteSpace(line)) continue;
                List<string> fields = ExampleDatabase.ParseCsvLine(line);
                if (fields.Count < 6) continue;
                string mainKey = fields[0], memberKey = fields[1], mainEx = fields[4], memberEx = fields[5];
                if (string.IsNullOrEmpty(mainKey) || string.IsNullOrEmpty(memberKey)
                    || string.IsNullOrEmpty(mainEx) || string.IsNullOrEmpty(memberEx)) {
                    continue;
                }
                // Seed each group with mainKey itself so every member (including main) pairs with all other group members.
                if (!membersByMain.TryGetValue(mainKey, out List<(string, string)>? list)) {
                    membersByMain[mainKey] = list = [(mainKey, mainEx)];
                }
                list.Add((memberKey, memberEx));
            }

            var partnersByKey = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (List<(string Simplified, string Example)> group in membersByMain.Values) {
                foreach ((string key, string selfEx) in group) {
                    if (!partnersByKey.TryGetValue(key, out HashSet<string>? set)) {
                        partnersByKey[key] = set = new HashSet<string>(StringComparer.Ordinal);
                    }
                    foreach ((string otherKey, string otherEx) in group) {
                        if (!string.Equals(otherKey, key, StringComparison.Ordinal)
                            && !string.Equals(otherEx, selfEx, StringComparison.Ordinal)) {
                            set.Add(otherEx);
                        }
                    }
                }
            }

            return partnersByKey
                .Where(kvp => kvp.Value.Count > 0)
                .ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value.Order(StringComparer.Ordinal).ToArray(),
                    StringComparer.Ordinal);
        }
    }
}
