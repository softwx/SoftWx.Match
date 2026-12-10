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

        // Checks every distance overload against the reference, unbounded and at several maxDistance values.
        private static void CheckDistance(string s1, string s2) {
            var editex = new Editex();
            int expected = EditexReference.Distance(s1, s2);
            string message = $"'{s1}' vs '{s2}'";
            Assert.AreEqual(expected, Distance.Editex(s1, s2), message);
            Assert.AreEqual(expected, s1.AsSpan().Editex(s2.AsSpan()), message);
            Assert.AreEqual(expected, editex.Distance(s1, s2), message);
            Assert.AreEqual(expected, Distance.Editex(s2, s1), "Editex is symmetric: " + message);
            foreach (int max in new[] { 0, 1, 2, expected - 1, expected, expected + 1 }) {
                int bounded = expected <= Math.Max(max, 0) ? expected : -1;
                Assert.AreEqual(bounded, Distance.Editex(s1, s2, max), $"{message}, maxDistance={max}");
                Assert.AreEqual(bounded, s1.AsSpan().Editex(s2.AsSpan(), max), $"{message}, maxDistance={max}");
                Assert.AreEqual(bounded, editex.Distance(s1, s2, max), $"{message}, maxDistance={max}");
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
            // Beyond the 64-int starting per-thread buffer, beyond its 4096-int limit (ArrayPool), and uneven lengths.
            foreach (var (len1, len2) in new[] { (63, 64), (100, 150), (700, 650), (4100, 4096), (5000, 10) }) {
                string s1 = RandomWords(1, len1, len1 * 2)[0].PadRight(len1, 'b');
                string s2 = RandomWords(1, len2 + 1, len2 * 2)[0].PadRight(len2, 'p');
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
