// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    [TestClass]
    public class BigramDiceTest {
        private static readonly List<string> testStrings = TestHelper.BuildTestStrings(0, 4);
        private static readonly BigramDice standard = new();
        private static readonly BigramDice sorted = new(sortPairs: true);

        // Checks every overload against the reference, in both argument orders.
        private static void Check(string a, string b, params double[] minSimilarities) {
            foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                double expected = BigramDiceReference.RefBigramDice(s1, s2);
                double expectedSorted = BigramDiceReference.RefBigramDice(s1, s2, sortPairs: true);
                if (expected != Similarity.BigramDice(s1, s2)
                    || expected != Similarity.BigramDice(s1.AsSpan(), s2.AsSpan())
                    || expected != standard.Similarity(s1, s2)
                    || expected != standard.Similarity(s1.AsSpan(), s2.AsSpan())
                    || expectedSorted != sorted.Similarity(s1, s2)
                    || expectedSorted != sorted.Similarity(s1.AsSpan(), s2.AsSpan())) {
                    Assert.Fail($"s1='{s1}', s2='{s2}', expected={expected}, actual={Similarity.BigramDice(s1, s2)}, "
                        + $"expectedSorted={expectedSorted}, actualSorted={sorted.Similarity(s1, s2)}");
                }
                foreach (double min in minSimilarities) {
                    double expectedMin = BigramDiceReference.RefBigramDice(s1, s2, false, min);
                    double expectedSortedMin = BigramDiceReference.RefBigramDice(s1, s2, true, min);
                    string message = $"s1='{s1}', s2='{s2}', min={min:R}";
                    Assert.AreEqual(expectedMin, Similarity.BigramDice(s1, s2, min), message);
                    Assert.AreEqual(expectedMin, Similarity.BigramDice(s1.AsSpan(), s2.AsSpan(), min), message);
                    Assert.AreEqual(expectedMin, standard.Similarity(s1, s2, min), message);
                    Assert.AreEqual(expectedMin, standard.Similarity(s1.AsSpan(), s2.AsSpan(), min), message);
                    Assert.AreEqual(expectedSortedMin, sorted.Similarity(s1, s2, min), message);
                    Assert.AreEqual(expectedSortedMin, sorted.Similarity(s1.AsSpan(), s2.AsSpan(), min), message);
                }
            }
        }

        [TestMethod]
        public void BigramDiceShouldImplementSimilarityOnly() {
            Assert.IsInstanceOfType<ISimilarity>(standard);
            Assert.IsNotInstanceOfType<IDistance>(standard);
        }

        [TestMethod]
        [DataRow("night", "nacht", 2 * 1 / 8.0)] // Wikipedia's example
        [DataRow("katherine", "catherine", 2 * 7 / 16.0)]
        [DataRow("smith", "smyth", 2 * 2 / 8.0)]
        [DataRow("martha", "marhta", 2 * 2 / 10.0)]
        [DataRow("rob", "robert", 2 * 2 / 7.0)]
        [DataRow("brian", "brain", 2 * 1 / 8.0)]
        [DataRow("amy", "may", 0.0)]
        [DataRow("nora", "aron", 0.0)]
        [DataRow("aaaa", "aa", 2 * 1 / 4.0)] // a repeated bigram is matched only as often as it occurs in both
        [DataRow("abaca", "acaba", 1.0)]     // different strings made of the same bigrams
        [DataRow("Smith", "smith", 2 * 3 / 8.0)]
        [DataRow("a", "a", 1.0)]
        [DataRow("a", "b", 0.0)]
        [DataRow("a", "ab", 0.0)]
        public void BigramDiceShouldMatchKnownValues(string s1, string s2, double expected) {
            Assert.AreEqual(expected, Similarity.BigramDice(s1, s2));
            Assert.AreEqual(expected, Similarity.BigramDice(s2, s1));
        }

        [TestMethod]
        [DataRow("katherine", "catherine", 2 * 7 / 18.0)]
        [DataRow("smith", "smyth", 2 * 3 / 10.0)]
        [DataRow("martha", "marhta", 2 * 4 / 12.0)]
        [DataRow("rob", "robert", 2 * 3 / 9.0)]
        [DataRow("brian", "brain", 2 * 3 / 10.0)]
        [DataRow("amy", "may", 2 * 1 / 6.0)]
        [DataRow("nora", "aron", 2 * 3 / 8.0)] // reversed, so only the first characters differ
        [DataRow("a", "a", 1.0)]
        [DataRow("a", "b", 0.0)]
        [DataRow("a", "ab", 2 * 1 / 3.0)]
        public void BigramDiceSortPairsShouldMatchKnownValues(string s1, string s2, double expected) {
            Assert.AreEqual(expected, sorted.Similarity(s1, s2));
            Assert.AreEqual(expected, sorted.Similarity(s2, s1));
        }

        [TestMethod]
        public void BigramDiceShouldMatchReferenceImplementation() {
            foreach (var s1 in testStrings) {
                foreach (var s2 in testStrings) Check(s1, s2, 0.0, 0.5, 1.0);
            }
        }

        [TestMethod]
        public void BigramDiceNamedPairsShouldMatchReferenceImplementation() {
            foreach (var (s1, s2) in TestHelper.NamedTestPairs) {
                double similarity = Similarity.BigramDice(s1, s2);
                double similaritySorted = sorted.Similarity(s1, s2);
                Check(s1, s2, 0.0, 0.5, 0.85, 1.0,
                    similarity, Math.Min(1.0, Math.BitIncrement(similarity)),
                    similaritySorted, Math.Min(1.0, Math.BitIncrement(similaritySorted)));
            }
        }

        [TestMethod]
        public void BigramDiceLongerStringsShouldMatchReferenceImplementation() {
            foreach (var (s1, s2) in TestHelper.BuildLongerTestPairs()) Check(s1, s2, 0.5, 0.85);
        }

        [TestMethod]
        public void BigramDiceRealNamesShouldMatchReferenceImplementation() {
            string path = Path.Combine(TestHelper.FindTestProjectFolder(), "NameData", "givennames.txt");
            var names = File.ReadLines(path).Where((_, i) => i % 7 == 0).Take(300).ToList();
            Assert.AreEqual(300, names.Count);
            foreach (var s1 in names) {
                foreach (var s2 in names) Check(s1, s2, 0.85);
            }
        }

        [TestMethod]
        public void BigramDiceBufferBoundariesShouldMatchReferenceImplementation() {
            // Both ends differ, so no bigrams are trimmed and the buffer holds length - 1 of them (512 is the
            // most the per-thread buffer can hold).
            var rng = new Random(123);
            foreach (int length in new[] { 2, 3, 512, 513, 514, 1200 }) {
                char[] RandomChars() => Enumerable.Range(0, length).Select(_ => (char)('a' + rng.Next(8))).ToArray();
                char[] chars1 = RandomChars();
                char[] chars2 = RandomChars();
                (chars1[0], chars1[^1], chars2[0], chars2[^1]) = ('x', 'x', 'y', 'y');
                string s1 = new(chars1);
                string s2 = new(chars2);
                Check(s1, s2, 0.5);
                Check(s1[..(length / 2)], s2, 0.5);
                Check(new string('a', length), s2);
                Check(new string('a', length), new string('a', length / 2));
            }
        }

        [TestMethod]
        public void BigramDiceShouldCompareAllUtf16CodeUnits() {
            Check("\0\0a", "\0a");
            Check("\uffff\uffff\u8000", "\u8000\uffff\uffff");
            Check("a\uffffb", "\uffffab");
            Check("\ud83d\ude00x", "x\ude00\ud83d");
        }

        [TestMethod]
        public void BigramDiceShouldTreatNullAsEmpty() {
            foreach (var dice in new[] { standard, sorted }) {
                Assert.AreEqual(1.0, dice.Similarity(null, null));
                Assert.AreEqual(1.0, dice.Similarity(null, ""));
                Assert.AreEqual(0.0, dice.Similarity(null, "h"));
                Assert.AreEqual(0.0, dice.Similarity("hi", null, 0.0));
                Assert.AreEqual(-1, dice.Similarity("hi", null, 0.5));
            }
            Assert.AreEqual(1.0, Similarity.BigramDice("", null));
            Assert.AreEqual(0.0, Similarity.BigramDice(null, "hi"));
            Assert.AreEqual(1.0, Similarity.BigramDice(null, null, 1.0));
        }

        [TestMethod]
        public void BigramDiceTightLengthBoundShouldMatchReferenceAtBoundaryAndBitIncrement() {
            Check("rob", "robert", 4.0 / 7.0, double.BitIncrement(4.0 / 7.0), 6.0 / 9.0, double.BitIncrement(6.0 / 9.0));
            Check("ab", "abcdef", 2.0 / 6.0, double.BitIncrement(2.0 / 6.0), 4.0 / 8.0, double.BitIncrement(4.0 / 8.0));
            Check("smith", "smithson", 8.0 / 11.0, double.BitIncrement(8.0 / 11.0), 10.0 / 13.0, double.BitIncrement(10.0 / 13.0));
        }

        [TestMethod]
        public void BigramDiceDegenerateZeroMinSimilarityShouldMatchReference() {
            foreach (string rhs in new[] { "a", "ab", "abc" }) {
                Check("", rhs, 0.0);
                foreach (var dice in new[] { standard, sorted }) {
                    Assert.AreEqual(0.0, dice.Similarity(null, rhs, 0.0));
                    Assert.AreEqual(0.0, dice.Similarity(rhs, null, 0.0));
                }
                Assert.AreEqual(0.0, Similarity.BigramDice(null, rhs, 0.0));
                Assert.AreEqual(0.0, Similarity.BigramDice(rhs, null, 0.0));
            }
            foreach (var dice in new[] { standard, sorted }) {
                Assert.AreEqual(1.0, dice.Similarity(null, "", 0.0));
                Assert.AreEqual(1.0, dice.Similarity("", null, 0.0));
                Assert.AreEqual(1.0, dice.Similarity(null, null, 0.0));
            }
            Check("", "", 0.0);
            Check("a", "a", 0.0);
            Check("a", "b", 0.0);
            Check("a", "ab", 0.0);
            Check("a", "ba", 0.0);
        }

        [TestMethod]
        public void BigramDiceNullCharInputsShouldMatchReference() {
            Check("\0\0", "\0\0\0", 0.0, 0.5, 1.0);
            Check("a\0\0b", "a\0b", 0.0, 0.5, 1.0);
            Check("\0a", "a\0", 0.0, 0.5, 1.0);
        }

        [TestMethod]
        public void BigramDiceRepeatedBigramMultiEditShouldMatchReference() {
            Check("abxabababyab", "abyabababxab", 0.0, 0.5, 0.85, 1.0);
            Check("ababxabab", "ababyabab", 0.0, 0.5, 0.85, 1.0);
            Check("banana_banana", "banxna_banyna", 0.0, 0.5, 0.85, 1.0);
            Check("mississippi", "misxissxppi", 0.0, 0.5, 0.85, 1.0);
        }

        [TestMethod]
        [DataRow(-0.1)]
        [DataRow(1.1)]
        [DataRow(double.NaN)]
        public void BigramDiceShouldThrowOnInvalidMinSimilarity(double invalidMin) {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => standard.Similarity("a", "b", invalidMin));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => standard.Similarity("a".AsSpan(), "b".AsSpan(), invalidMin));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => Similarity.BigramDice("a", "b", invalidMin));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => Similarity.BigramDice("a".AsSpan(), "b".AsSpan(), invalidMin));
        }

        [TestMethod]
        public void BigramDiceShouldBeThreadsafe() {
            Parallel.For(0, testStrings.Count, i => {
                foreach (var s2 in testStrings) Check(testStrings[i], s2);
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
