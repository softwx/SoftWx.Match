// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>A single name word with its cumulative frequency weight for binary-search sampling.</summary>
    internal readonly record struct WeightedWord(string Word, long Count, long CumulativeWeight);

    /// <summary>Broad script buckets so raw Wikidata given and family names are paired within compatible scripts.</summary>
    internal enum ScriptFamily {
        Latin,
        Cyrillic,
        Greek,
        Arabic,
        Hebrew,
        Devanagari,
        EastAsian,
        Other
    }

    /// <summary>Loads and indexes all non-census name sources: <c>Data/NCnamewordcounts.csv</c>, Wikidata rows
    /// from <c>SoftWx.Match.Test/NameData</c>, and <c>Data/namegroups.csv</c>.</summary>
    internal sealed class NameDataSources {
        // Standalone suffixes and particles excluded from being picked as a sole given or family word from NC data.
        private static readonly HashSet<string> ExcludedStandaloneWords = new(StringComparer.Ordinal) {
            "jr", "sr", "ii", "iii", "iv", "v", "vi",
            "de", "la", "le", "del", "da", "di", "du", "van", "von", "al", "el", "bin", "ibn", "abdul",
            "delos", "delas", "dela", "vander", "vanden", "vande", "vonder", "san", "santa", "dos", "della",
            "mc", "st"
        };

        /// <summary>Frequency-weighted given-name words from <c>NCnamewordcounts.csv</c>.</summary>
        public WeightedWord[] GivenWords { get; }

        /// <summary>Frequency-weighted family-name words from <c>NCnamewordcounts.csv</c>.</summary>
        public WeightedWord[] FamilyWords { get; }

        /// <summary>Total cumulative weight of <see cref="GivenWords"/>.</summary>
        public long TotalGivenWeight => GivenWords[^1].CumulativeWeight;

        /// <summary>Total cumulative weight of <see cref="FamilyWords"/>.</summary>
        public long TotalFamilyWeight => FamilyWords[^1].CumulativeWeight;

        /// <summary>Real NC given-word variants grouped by <c>SimplifiedWord</c> (words with given count >= 2).</summary>
        public Dictionary<string, WeightedWord[]> GivenBySimplified { get; }

        /// <summary>Real NC family-word variants grouped by <c>SimplifiedWord</c> (words with family count >= 2).</summary>
        public Dictionary<string, WeightedWord[]> FamilyBySimplified { get; }

        /// <summary>Real NC given-word variants grouped by <c>Amphone</c> code (words with given count >= 2).</summary>
        public Dictionary<string, WeightedWord[]> GivenByAmphone { get; }

        /// <summary>Real NC family-word variants grouped by <c>Amphone</c> code (words with family count >= 2).</summary>
        public Dictionary<string, WeightedWord[]> FamilyByAmphone { get; }

        /// <summary>Wikidata (non-census) raw given names grouped by script family.</summary>
        public Dictionary<ScriptFamily, string[]> WikidataGivenByScript { get; }

        /// <summary>Wikidata (non-census) raw family names grouped by script family.</summary>
        public Dictionary<ScriptFamily, string[]> WikidataFamilyByScript { get; }

        /// <summary>Script families that have at least one Wikidata given name and one Wikidata family name.</summary>
        public ScriptFamily[] UsableWikidataScripts { get; }

        /// <summary>Total number of Wikidata given names loaded.</summary>
        public int WikidataGivenCount { get; }

        /// <summary>Total number of Wikidata family names loaded.</summary>
        public int WikidataFamilyCount { get; }

        /// <summary>Curated variant example words from <c>Data/namegroups.csv</c>, keyed by <c>SimplifiedWord</c>.</summary>
        public Dictionary<string, string[]> NameGroupPartnersBySimplified { get; }

        /// <summary>Path to <c>Data/namegroups.csv</c>.</summary>
        public string NameGroupsCsvPath { get; }

        private NameDataSources(
            WeightedWord[] givenWords,
            WeightedWord[] familyWords,
            Dictionary<string, WeightedWord[]> givenBySimplified,
            Dictionary<string, WeightedWord[]> familyBySimplified,
            Dictionary<string, WeightedWord[]> givenByAmphone,
            Dictionary<string, WeightedWord[]> familyByAmphone,
            Dictionary<ScriptFamily, string[]> wikidataGivenByScript,
            Dictionary<ScriptFamily, string[]> wikidataFamilyByScript,
            Dictionary<string, string[]> nameGroupPartners,
            string nameGroupsCsvPath) {
            GivenWords = givenWords;
            FamilyWords = familyWords;
            GivenBySimplified = givenBySimplified;
            FamilyBySimplified = familyBySimplified;
            GivenByAmphone = givenByAmphone;
            FamilyByAmphone = familyByAmphone;
            WikidataGivenByScript = wikidataGivenByScript;
            WikidataFamilyByScript = wikidataFamilyByScript;
            UsableWikidataScripts = wikidataGivenByScript.Keys
                .Where(script => wikidataFamilyByScript.ContainsKey(script))
                .Order()
                .ToArray();
            WikidataGivenCount = wikidataGivenByScript.Values.Sum(list => list.Length);
            WikidataFamilyCount = wikidataFamilyByScript.Values.Sum(list => list.Length);
            NameGroupPartnersBySimplified = nameGroupPartners;
            NameGroupsCsvPath = nameGroupsCsvPath;
        }

        /// <summary>Loads all source datasets from the given <c>Data/</c> and <c>NameData/</c> directories.</summary>
        public static NameDataSources Load(string dataFolder, string nameDataFolder) {
            string ncPath = Path.Combine(dataFolder, "NCnamewordcounts.csv");
            if (!File.Exists(ncPath)) throw new FileNotFoundException("NCnamewordcounts.csv was not found.", ncPath);
            string nameGroupsPath = Path.Combine(dataFolder, "namegroups.csv");
            if (!File.Exists(nameGroupsPath)) throw new FileNotFoundException("namegroups.csv was not found.", nameGroupsPath);

            (WeightedWord[] givenWords, WeightedWord[] familyWords,
                Dictionary<string, WeightedWord[]> givenBySimp, Dictionary<string, WeightedWord[]> familyBySimp,
                Dictionary<string, WeightedWord[]> givenByAmp, Dictionary<string, WeightedWord[]> familyByAmp) = LoadNcWordCounts(ncPath);

            Dictionary<ScriptFamily, string[]> wikiGiven = LoadWikidataNames(Path.Combine(nameDataFolder, "givennames.txt"));
            Dictionary<ScriptFamily, string[]> wikiFamily = LoadWikidataNames(Path.Combine(nameDataFolder, "familynames.txt"));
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

        // Classifies a raw name by its first letter's Unicode script family so Wikidata given+family pairings stay coherent.
        internal static ScriptFamily DetectScript(string rawName) {
            foreach (Rune rune in rawName.EnumerateRunes()) {
                if (!Rune.IsLetter(rune)) continue;
                int cp = rune.Value;
                if (cp is <= 0x024F or (>= 0x1E00 and <= 0x1EFF)) return ScriptFamily.Latin;
                if (cp is (>= 0x0400 and <= 0x052F)) return ScriptFamily.Cyrillic;
                if (cp is (>= 0x0370 and <= 0x03FF) or (>= 0x1F00 and <= 0x1FFF)) return ScriptFamily.Greek;
                if (cp is (>= 0x0600 and <= 0x06FF) or (>= 0x0750 and <= 0x077F)) return ScriptFamily.Arabic;
                if (cp is (>= 0x0590 and <= 0x05FF)) return ScriptFamily.Hebrew;
                if (cp is (>= 0x0900 and <= 0x097F)) return ScriptFamily.Devanagari;
                if (cp is (>= 0x3040 and <= 0x30FF) or (>= 0x4E00 and <= 0x9FFF) or (>= 0xAC00 and <= 0xD7AF)) return ScriptFamily.EastAsian;
                return ScriptFamily.Other;
            }
            return ScriptFamily.Other;
        }

        // Reads NCnamewordcounts.csv in file order, building sampling CDFs and SimplifiedWord/Amphone variant maps.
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
                if (word.Length < 2 || word.Length > 256 || ExcludedStandaloneWords.Contains(word)) continue;
                long givenCount = long.Parse(line.AsSpan(c1 + 1, c2 - c1 - 1), CultureInfo.InvariantCulture);
                long familyCount = long.Parse(line.AsSpan(c2 + 1), CultureInfo.InvariantCulture);

                if (givenCount > 0) {
                    givenCum += givenCount;
                    given.Add(new WeightedWord(word, givenCount, givenCum));
                }
                if (familyCount > 0) {
                    familyCum += familyCount;
                    family.Add(new WeightedWord(word, familyCount, familyCum));
                }

                // Restrict variant maps to words occurring at least twice to exclude one-off noise while keeping real variants.
                if (givenCount < 2 && familyCount < 2) continue;
                string simplified = word.SimplifiedWord()!;
                string amphone = Amphone.Encode(word);
                if (givenCount >= 2) {
                    AddBucket(givenSimpBuckets, simplified, word, givenCount);
                    if (amphone.Length > 0) AddBucket(givenAmpBuckets, amphone, word, givenCount);
                }
                if (familyCount >= 2) {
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

        // Reads only the Wikidata (non-census) rows (empty 2nd tab column) as UTF-8, filtering for valid schema bounds.
        private static Dictionary<ScriptFamily, string[]> LoadWikidataNames(string path) {
            var buckets = new Dictionary<ScriptFamily, List<string>>();
            foreach (string line in File.ReadLines(path, Encoding.UTF8)) {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                if (tab + 1 < line.Length && !string.IsNullOrWhiteSpace(line[(tab + 1)..])) continue; // skip census rows
                string name = line[..tab];
                if (name.Length == 0 || name.Length > 256) continue;
                string standardized = name.NormalizeString(DigitHandling.CommonTypos).StandardizeName();
                if (standardized.Length == 0) continue;
                ScriptFamily script = DetectScript(name);
                if (!buckets.TryGetValue(script, out List<string>? list)) {
                    buckets[script] = list = new List<string>();
                }
                list.Add(name);
            }
            return buckets.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray());
        }

        // Indexes Data/namegroups.csv so any key can quickly sample a real partner example word (nickname/cultural/spelling).
        private static Dictionary<string, string[]> LoadNameGroupPartners(string csvPath) {
            var membersByMain = new Dictionary<string, List<(string Simplified, string Example)>>(StringComparer.Ordinal);
            using var reader = new StreamReader(csvPath, Encoding.UTF8);
            _ = reader.ReadLine(); // header validated by ExampleDatabase.CreateFreshDatabase
            while (reader.ReadLine() is string line) {
                if (string.IsNullOrWhiteSpace(line)) continue;
                List<string> fields = ExampleDatabase.ParseCsvLine(line);
                if (fields.Count < 6) continue;
                string mainKey = fields[0], memberKey = fields[1], mainEx = fields[4], memberEx = fields[5];
                if (string.IsNullOrEmpty(mainKey) || string.IsNullOrEmpty(memberKey)
                    || string.IsNullOrEmpty(mainEx) || string.IsNullOrEmpty(memberEx)) {
                    continue;
                }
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

