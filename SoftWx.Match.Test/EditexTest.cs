// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    [TestClass]
    public class EditexTest {
        // Random words from letters (both cases, with h, w and doubled letters common), a space and punctuation.
        private static List<string> RandomWords(int count, int seed, int maxLength = 12) {
            const string letters = "aeiouybcdfghjklmnpqrstvwxzAEIOUYBCDFGHJKLMNPQRSTVWXZhhwwHW '-1é";
            var rng = new Random(seed);
            var words = new List<string>(count);
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++) {
                sb.Clear();
                int length = rng.Next(0, maxLength + 1);
                while (sb.Length < length) {
                    char c = letters[rng.Next(letters.Length)];
                    sb.Append(c);
                    if (rng.Next(4) == 0) sb.Append(c); // a doubled letter
                }
                words.Add(sb.ToString());
            }
            return words;
        }

        // The committed sample of given and family names, normalized, one word each.
        private static List<string> SampleNameWords(int count) {
            string folder = Path.Combine(TestHelper.FindTestProjectFolder(), "NameData");
            string[] files = ["givennames.txt", "familynames.txt"];
            return files.SelectMany(file => File.ReadLines(Path.Combine(folder, file)).Take(count / 2))
                .Select(line => Transform.NormalizeString(line.Split('\t')[0]))
                .SelectMany(name => name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Distinct()
                .ToList();
        }

        // Asserts all unbounded distance overloads return the expected distance.
        private static void AssertUnboundedDistance(Editex editex, string s1, string s2, int expected, string message) {
            Assert.AreEqual(expected, Distance.Editex(s1, s2), message);
            Assert.AreEqual(expected, s1.AsSpan().Editex(s2.AsSpan()), message);
            Assert.AreEqual(expected, editex.Distance(s1, s2), message);
            Assert.AreEqual(expected, editex.Distance(s1.AsSpan(), s2.AsSpan()), message);
        }

        // Asserts all bounded distance overloads return the expected result for maxDistance.
        private static void AssertBoundedDistance(Editex editex, string s1, string s2, int max, int bounded, string message) {
            string boundedMessage = $"{message}, maxDistance={max}";
            Assert.AreEqual(bounded, Distance.Editex(s1, s2, max), boundedMessage);
            Assert.AreEqual(bounded, s1.AsSpan().Editex(s2.AsSpan(), max), boundedMessage);
            Assert.AreEqual(bounded, editex.Distance(s1, s2, max), boundedMessage);
            Assert.AreEqual(bounded, editex.Distance(s1.AsSpan(), s2.AsSpan(), max), boundedMessage);
        }

        // Checks every distance overload against the reference, unbounded and at several maxDistance values.
        private static void CheckDistance(string s1, string s2) {
            var editex = new Editex();
            int expected = EditexReference.Distance(s1, s2);
            string message = $"'{s1}' vs '{s2}'";
            AssertUnboundedDistance(editex, s1, s2, expected, message);
            Assert.AreEqual(expected, Distance.Editex(s2, s1), "Editex is symmetric: " + message);
            foreach (int max in new[] { 0, 1, 2, expected - 1, expected, expected + 1 }) {
                int bounded = expected <= Math.Max(max, 0) ? expected : -1;
                AssertBoundedDistance(editex, s1, s2, max, bounded, message);
            }
        }

        // Checks every similarity overload against the reference, unbounded and at several thresholds.
        private static void CheckSimilarity(string s1, string s2) {
            var editex = new Editex();
            double expected = EditexReference.Similarity(s1, s2);
            string message = $"'{s1}' vs '{s2}'";
            Assert.AreEqual(expected, Similarity.Editex(s1, s2), 1e-12, message);
            Assert.AreEqual(expected, editex.Similarity(s1.AsSpan(), s2.AsSpan()), 1e-12, message);
            Assert.IsTrue(expected is >= 0 and <= 1, message);
            foreach (double min in new[] { 0, 0.25, 0.5, 0.75, 0.9, 1, expected }) {
                double bounded = EditexReference.Similarity(s1, s2, min);
                Assert.AreEqual(bounded, Similarity.Editex(s1, s2, min), 1e-12, $"{message}, minSimilarity={min}");
                Assert.AreEqual(bounded, editex.Similarity(s1, s2, min), 1e-12, $"{message}, minSimilarity={min}");
            }
        }

        [TestMethod]
        public void EditexShouldImplementInterfaces() {
            var editex = new Editex();
            Assert.IsInstanceOfType<IDistance>(editex);
            Assert.IsInstanceOfType<ISimilarity>(editex);
        }

        // Kondrak and Dorr, "Identification of Confusable Drug Names" (COLING 2004), Table 2.
        [TestMethod]
        [DataRow("zantac", "xanax", 5)]
        [DataRow("zantac", "contac", 2)]
        [DataRow("xanax", "contac", 7)]
        public void EditexShouldMatchPublishedDistances(string s1, string s2, int expected) {
            Assert.AreEqual(expected, Distance.Editex(s1, s2));
        }

        // Distances given by the textdistance Python package (4.6.3), an independent implementation.
        [TestMethod]
        [DataRow("faremviel", "farmville", 5)]
        [DataRow("martha", "marhta", 3)]
        [DataRow("dwayne", "duane", 3)]
        [DataRow("dixon", "dicksonx", 6)]
        [DataRow("shackleford", "shackelford", 4)]
        [DataRow("dunningham", "cunnigham", 4)]
        [DataRow("cunningham", "cunnigham", 2)]
        [DataRow("campell", "campbell", 1)]
        [DataRow("nichleson", "nichulson", 3)]
        [DataRow("jones", "johnson", 7)]
        [DataRow("massey", "massie", 2)]
        [DataRow("abroms", "abrams", 1)]
        [DataRow("hardin", "martinez", 7)]
        [DataRow("itman", "smith", 9)]
        [DataRow("galloway", "calloway", 2)]
        [DataRow("lampley", "campley", 2)]
        [DataRow("frederick", "fredric", 3)]
        [DataRow("jeraldine", "geraldine", 1)]
        [DataRow("tanya", "tonya", 1)]
        [DataRow("jon", "john", 2)]
        [DataRow("brook hallow", "brook hllw", 3)]
        [DataRow("fitzrureiter", "fitzenreiter", 4)]
        [DataRow("higbee", "highee", 2)]
        [DataRow("iowa", "iona", 2)]
        [DataRow("1st", "ist", 2)]
        [DataRow("smith", "smyth", 1)]
        [DataRow("smith", "schmidt", 6)]
        [DataRow("catherine", "kathryn", 5)]
        [DataRow("stephen", "steven", 3)]
        [DataRow("philip", "filip", 3)]
        [DataRow("Zantac", "Xanax", 5)]
        [DataRow("NIALL", "neal", 1)]
        [DataRow("hugh", "hue", 4)]
        [DataRow("whitney", "witney", 1)]
        [DataRow("ashwin", "ashin", 1)]
        public void EditexShouldMatchAnIndependentImplementation(string s1, string s2, int expected) {
            Assert.AreEqual(expected, Distance.Editex(s1, s2));
            Assert.AreEqual(expected, EditexReference.Distance(s1, s2), "The reference agrees too.");
        }

        [TestMethod]
        public void EditexShouldIgnoreCaseAndDoubledLetters() {
            Assert.AreEqual(0, Distance.Editex("Smith", "SMITH"));
            Assert.AreEqual(0, Distance.Editex("allan", "alan"));
            Assert.AreEqual(0, Distance.Editex("matt", "mat"));
            Assert.AreEqual(0, Distance.Editex("Anna", "ana", 0));
            Assert.AreEqual(1.0, Similarity.Editex("allan", "alan"));
            Assert.AreEqual(1.0, Similarity.Editex("allan", "alan", 1.0));
            // A doubled first letter costs 2 for the first copy, then nothing.
            Assert.AreEqual(2, Distance.Editex("aa", ""));
            Assert.AreEqual(4, Distance.Editex("ab", ""));
            // Characters other than letters are in no group and match only themselves.
            Assert.AreEqual(2, Distance.Editex("a-b", "a'b"));
            Assert.AreEqual(2, Distance.Editex("é", "e"));
            // ASCII boundary characters adjacent to 'A'-'Z' and 'a'-'z' must not be case-folded.
            CheckDistance("@`", "[{");
            CheckSimilarity("@`", "[{");
            CheckDistance("@", "`");
            CheckSimilarity("@", "`");
        }

        [TestMethod]
        public void EditexShouldTreatNullAsEmpty() {
            var editex = new Editex();
            Assert.AreEqual(0, Distance.Editex(null, null));
            Assert.AreEqual(0, Distance.Editex(null, ""));
            Assert.AreEqual(4, Distance.Editex(null, "ab"));
            Assert.AreEqual(4.0, editex.Distance("ab", null));
            Assert.AreEqual(1.0, Similarity.Editex(null, null));
            Assert.AreEqual(1.0, editex.Similarity(null, ""));
            Assert.AreEqual(0.0, Similarity.Editex(null, "ab"));
            Assert.AreEqual(-1.0, editex.Similarity("ab", null, 0.5));
        }

        [TestMethod]
        public void EditexDistanceShouldHandleSpecialMaxDistance() {
            var editex = new Editex();
            Assert.AreEqual(-1.0, editex.Distance("smith", "smyth", double.NaN));
            Assert.AreEqual(-1.0, editex.Distance("smith", "smyth", 0.9));
            Assert.AreEqual(1.0, editex.Distance("smith", "smyth", 1.9));
            Assert.AreEqual(0.0, editex.Distance("allan", "alan", -5));
            Assert.AreEqual(-1, Distance.Editex("smith", "smyth", -5));
            Assert.AreEqual(1.0, editex.Distance("smith", "smyth", double.PositiveInfinity));
        }

        [TestMethod]
        [DataRow(double.NaN)]
        [DataRow(-0.1)]
        [DataRow(1.1)]
        public void EditexSimilarityShouldRejectInvalidMinSimilarity(double minSimilarity) {
            var editex = new Editex();
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Similarity.Editex("a", "b", minSimilarity));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => editex.Similarity("a", "b", minSimilarity));
        }

        [TestMethod]
        public void EditexSimilarityShouldBeNormalizedByTwiceTheLongerLength() {
            Assert.AreEqual(0.9, Similarity.Editex("smith", "smyth"), 1e-12);
            Assert.AreEqual(1 - 5 / 12.0, Similarity.Editex("zantac", "xanax"), 1e-12);
            Assert.AreEqual(0.0, Similarity.Editex("ab", "xy"), 1e-12);
        }

        [TestMethod]
        [DataRow("ddddddddddddd", "sim", 0.0)]   // repeats don't raise the similarity of unrelated words
        [DataRow("d", "sim", 0.0)]
        [DataRow("bama", "llamma", 0.75)]          // llamma counts as 4 letters: 1 - 2/8
        [DataRow("bama", "lama", 0.75)]
        [DataRow("hannah", "hana", 0.8)]          // hannah counts as 5 (hanah): 1 - 2/10
        [DataRow("tom", "tommy", 0.75)]            // tommy counts as 4 (tomy): 1 - 2/8
        [DataRow("Tom", "tOMmy", 0.75)]            // runs ignore case
        [DataRow("allan", "alan", 1.0)]
        [DataRow("aaaa", "", 0.0)]
        public void EditexSimilarityShouldCountEachRunOfALetterOnce(string s1, string s2, double expected) {
            var editex = new Editex();
            Assert.AreEqual(expected, Similarity.Editex(s1, s2), 1e-12);
            Assert.AreEqual(expected, editex.Similarity(s2.AsSpan(), s1.AsSpan()), 1e-12);
            Assert.AreEqual(expected, Similarity.Editex(s1, s2, expected), 1e-12);
            CheckSimilarity(s1, s2);
        }

        [TestMethod]
        public void EditexShouldMatchReferenceOnShortStrings() {
            var strings = TestHelper.BuildTestStrings(0, 3).Concat(["h", "w", "hw", "ah", "wa", "aah", "bpf", "csz"]).ToList();
            foreach (var s1 in strings) {
                foreach (var s2 in strings) {
                    CheckDistance(s1, s2);
                    CheckSimilarity(s1, s2);
                }
            }
        }

        [TestMethod]
        public void EditexShouldMatchReferenceOnNamePairs() {
            foreach (var (s1, s2) in TestHelper.NamedTestPairs) {
                CheckDistance(s1, s2);
                CheckSimilarity(s1, s2);
            }
            var words = SampleNameWords(160);
            foreach (var s1 in words) {
                foreach (var s2 in words) {
                    Assert.AreEqual(EditexReference.Distance(s1, s2), Distance.Editex(s1, s2), $"'{s1}' vs '{s2}'");
                }
            }
        }

        [TestMethod]
        public void EditexShouldMatchReferenceOnRandomWords() {
            var words = RandomWords(300, 7);
            for (int i = 0; i + 1 < words.Count; i += 2) {
                CheckDistance(words[i], words[i + 1]);
                CheckSimilarity(words[i], words[i + 1]);
            }
        }

        [TestMethod]
        public void EditexShouldMatchReferenceOnLongStrings() {
            // Full 64-int starting buffer, growth at 65, 4096-int per-thread limit (ArrayPool at 4097), and uneven lengths.
            foreach (var (len1, len2) in new[] { (64, 64), (65, 200), (700, 650), (4096, 4096), (4097, 4097), (5000, 10) }) {
                string s1 = string.Concat(RandomWords(len1, len1))[..len1];
                string s2 = string.Concat(RandomWords(len2, len2 + 1))[..len2];
                int expected = EditexReference.Distance(s1, s2);
                Assert.AreEqual(expected, Distance.Editex(s1, s2), $"lengths {s1.Length}, {s2.Length}");
                Assert.AreEqual(expected, Distance.Editex(s1, s2, expected), $"lengths {s1.Length}, {s2.Length}");
                Assert.AreEqual(-1, Distance.Editex(s1, s2, expected - 1), $"lengths {s1.Length}, {s2.Length}");
            }
        }

        [TestMethod]
        public void EditexShouldBeThreadsafe() {
            var words = RandomWords(400, 11);
            var expected = new int[words.Count];
            for (int i = 0; i < words.Count; i++) expected[i] = EditexReference.Distance(words[i], words[(i + 1) % words.Count]);
            Parallel.For(0, 4000, n => {
                int i = n % words.Count;
                Assert.AreEqual(expected[i], Distance.Editex(words[i], words[(i + 1) % words.Count]));
            });
        }

        // Checks distance overloads against EditexReference across maxDistance = 0..expected + 1.
        private static int AssertAllMaxDistancesMatchReference(Editex editex, string s1, string s2) {
            int expected = EditexReference.Distance(s1, s2);
            string message = $"'{s1}' vs '{s2}'";
            AssertUnboundedDistance(editex, s1, s2, expected, message);
            for (int max = 0; max <= expected + 1; max++) {
                int bounded = expected <= max ? expected : -1;
                AssertBoundedDistance(editex, s1, s2, max, bounded, message);
            }
            return expected;
        }

        // Checks similarity overloads against EditexReference at threshold and +/- 1e-9 (clamped to [0, 1]),
        // staying cleanly outside Helpers.ToDistance's 1e-10 rounding guard.
        private static void AssertSimilarityThresholdMatchesReference(Editex editex, string s1, string s2, double baseThreshold) {
            const double epsilon = 1e-9;
            double[] mins = [
                Math.Clamp(baseThreshold - epsilon, 0.0, 1.0),
                Math.Clamp(baseThreshold, 0.0, 1.0),
                Math.Clamp(baseThreshold + epsilon, 0.0, 1.0)
            ];
            string message = $"'{s1}' vs '{s2}'";
            foreach (double min in mins) {
                double expected = EditexReference.Similarity(s1, s2, min);
                Assert.AreEqual(expected, Similarity.Editex(s1, s2, min), 1e-12, $"{message}, minSimilarity={min:R}");
                Assert.AreEqual(expected, editex.Similarity(s1, s2, min), 1e-12, $"{message}, minSimilarity={min:R}");
                Assert.AreEqual(expected, editex.Similarity(s1.AsSpan(), s2.AsSpan(), min), 1e-12, $"{message}, minSimilarity={min:R}");
            }
        }

        // Checks a pair against EditexReference for all maxDistance (0..expected + 1) and boundary minSimilarity thresholds.
        private static void AssertPairMatchesReferenceExhaustively(Editex editex, string s1, string s2) {
            int expected = AssertAllMaxDistancesMatchReference(editex, s1, s2);
            double actualSim = EditexReference.Similarity(s1, s2);
            string message = $"'{s1}' vs '{s2}'";
            Assert.AreEqual(actualSim, Similarity.Editex(s1, s2), 1e-12, message);
            Assert.AreEqual(actualSim, editex.Similarity(s1.AsSpan(), s2.AsSpan()), 1e-12, message);
            AssertSimilarityThresholdMatchesReference(editex, s1, s2, actualSim);
            int maxCost = 2 * Math.Max(EditexReference.Collapsed(s1), EditexReference.Collapsed(s2));
            if (maxCost > 0) {
                if (expected >= 1) AssertSimilarityThresholdMatchesReference(editex, s1, s2, 1.0 - (expected - 1) / (double)maxCost);
                if (expected + 1 <= maxCost) AssertSimilarityThresholdMatchesReference(editex, s1, s2, 1.0 - (expected + 1) / (double)maxCost);
            }
        }

        [TestMethod]
        public void EditexShouldMatchReferenceOnBoundaryAndOverlapCases() {
            var editex = new Editex();
            (string s1, string s2)[] pairs = [
                ("hah", "hh"), ("hahahah", "hhhh"), ("haba", "ha"),
                ("kss", "cs"), ("cc", "ks"), ("aaba", "aa")
            ];
            foreach (var (p1, p2) in pairs) {
                foreach (var (s1, s2) in new[] { (p1, p2), (p2, p1) }) {
                    AssertAllMaxDistancesMatchReference(editex, s1, s2);
                    int maxCost = 2 * Math.Max(EditexReference.Collapsed(s1), EditexReference.Collapsed(s2));
                    for (int k = 0; k <= maxCost; k++) {
                        double min = 1.0 - k / (double)maxCost;
                        AssertSimilarityThresholdMatchesReference(editex, s1, s2, min);
                    }
                }
            }
        }

        [TestMethod]
        public void EditexShouldMatchReferenceOnGroupAndHwAlphabet() {
            const string alphabet = "ackshwHé";
            var editex = new Editex();

            // All strings of length 0..2 over the 8-char alphabet (1 + 8 + 64 = 73 strings; 5,329 pairs).
            var shortStrings = new List<string>(73) { string.Empty };
            foreach (char c1 in alphabet) {
                shortStrings.Add(c1.ToString());
                foreach (char c2 in alphabet) shortStrings.Add(string.Concat(c1, c2));
            }
            foreach (string s1 in shortStrings) {
                foreach (string s2 in shortStrings) {
                    AssertPairMatchesReferenceExhaustively(editex, s1, s2);
                }
            }

            // Fixed-seed sample of 20,000 pairs of lengths 3..5.
            var rng = new Random(42);
            for (int n = 0; n < 20_000; n++) {
                string s1 = RandomAlphabetString(rng, alphabet, rng.Next(3, 6));
                string s2 = RandomAlphabetString(rng, alphabet, rng.Next(3, 6));
                AssertPairMatchesReferenceExhaustively(editex, s1, s2);
            }
        }

        // Generates a random string of the given length from the specified alphabet.
        private static string RandomAlphabetString(Random rng, string alphabet, int length) {
            return string.Create(length, (rng, alphabet), static (span, state) => {
                for (int i = 0; i < span.Length; i++) {
                    span[i] = state.alphabet[state.rng.Next(state.alphabet.Length)];
                }
            });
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
