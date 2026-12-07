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
    public class JaroWinklerTest {
        private static readonly List<string> testStrings = TestHelper.BuildTestStrings(0, 4);

        [TestMethod]
        public void JaroWinklerShouldImplementSimilarityOnly() {
            var jw = new JaroWinkler();
            Assert.IsInstanceOfType<ISimilarity>(jw);
            Assert.IsNotInstanceOfType<IDistance>(jw);
        }

        [TestMethod]
        [DataRow(-0.01)]
        [DataRow(0.26)]
        [DataRow(double.NaN)]
        public void JaroWinklerConstructorShouldValidatePrefixScale(double invalidScale) {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => new JaroWinkler(invalidScale));
        }

        [TestMethod]
        public void JaroWinklerShouldMatchReferenceImplementationNoMin() {
            var jw = new JaroWinkler();
            foreach (var s1 in testStrings) {
                foreach (var s2 in testStrings) {
                    double expected = JaroWinklerReference.RefJaroWinkler(s1, s2);
                    Assert.AreEqual(expected, jw.Similarity(s1, s2), $"s1='{s1}', s2='{s2}'");
                    Assert.AreEqual(expected, Similarity.JaroWinkler(s1, s2), $"s1='{s1}', s2='{s2}'");
                }
            }
        }

        [TestMethod]
        [DataRow(0.0)]
        [DataRow(0.25)]
        [DataRow(0.5)]
        [DataRow(0.75)]
        [DataRow(1.0)]
        public void JaroWinklerShouldMatchReferenceImplementationWithMin(double minSimilarity) {
            var jw = new JaroWinkler();
            foreach (var s1 in testStrings) {
                foreach (var s2 in testStrings) {
                    double expected = JaroWinklerReference.RefJaroWinkler(s1, s2, minSimilarity: minSimilarity);
                    Assert.AreEqual(expected, jw.Similarity(s1, s2, minSimilarity), $"s1='{s1}', s2='{s2}', min={minSimilarity}");
                    Assert.AreEqual(expected, Similarity.JaroWinkler(s1, s2, minSimilarity), $"s1='{s1}', s2='{s2}', min={minSimilarity}");
                }
            }
        }

        [TestMethod]
        [DataRow(0.0)]
        [DataRow(0.05)]
        [DataRow(0.25)]
        public void JaroWinklerPrefixScaleShouldMatchReferenceImplementation(double prefixScale) {
            var jw = new JaroWinkler(prefixScale);
            foreach (var s1 in testStrings) {
                foreach (var s2 in testStrings) {
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2, prefixScale), jw.Similarity(s1, s2), $"s1='{s1}', s2='{s2}', p={prefixScale}");
                }
            }
        }

        [TestMethod]
        public void JaroWinklerNamedPairsShouldMatchReferenceImplementation() {
            var jw = new JaroWinkler();
            var jaro = new JaroWinkler(0);
            foreach (var (a, b) in TestHelper.NamedTestPairs) {
                foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                    double expected = JaroWinklerReference.RefJaroWinkler(s1, s2);
                    Assert.AreEqual(expected, jw.Similarity(s1, s2), $"s1='{s1}', s2='{s2}'");
                    Assert.AreEqual(expected, Similarity.JaroWinkler(s1, s2), $"s1='{s1}', s2='{s2}'");
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2, 0), jaro.Similarity(s1, s2), $"jaro s1='{s1}', s2='{s2}'");
                    foreach (double minSim in new[] { 0.7, 0.85, 0.95 }) {
                        Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2, minSimilarity: minSim), Similarity.JaroWinkler(s1, s2, minSim), $"s1='{s1}', s2='{s2}', min={minSim}");
                    }
                }
            }
        }

        [TestMethod]
        [DataRow("martha", "marhta", 0.961)]
        [DataRow("dwayne", "duane", 0.840)]
        [DataRow("dixon", "dicksonx", 0.813)]
        [DataRow("jones", "johnson", 0.832)]
        [DataRow("massey", "massie", 0.933)]
        [DataRow("julies", "julius", 0.933)]
        [DataRow("dunningham", "cunnigham", 0.896)]
        public void JaroWinklerShouldMatchPublishedValues(string s1, string s2, double published) {
            Assert.AreEqual(published, Similarity.JaroWinkler(s1, s2), 0.0005, $"s1='{s1}', s2='{s2}'");
        }

        [TestMethod]
        [DataRow("faremviel", "farmville", 0.884)] // Wikipedia: (8/9 + 8/9 + 7/8) / 3, shown rounded as 0.88
        [DataRow("dwayne", "duane", 0.822)]
        [DataRow("jones", "johnson", 0.790)]
        [DataRow("1st", "ist", 0.778)]
        public void JaroShouldMatchPublishedValues(string s1, string s2, double published) {
            Assert.AreEqual(published, new JaroWinkler(0).Similarity(s1, s2), 0.0005, $"s1='{s1}', s2='{s2}'");
            Assert.AreEqual(published, JaroWinklerReference.RefJaro(s1, s2), 0.0005, $"ref s1='{s1}', s2='{s2}'");
        }

        [TestMethod]
        public void JaroShouldHalveOddTranspositionsWithIntegerDivision() {
            // Matched characters "abcxyz" against "bcaxyz" are 3 out of order: strcmp95 counts 1 transposition,
            // where the textbook definition would count 1.5 and give (1 + 1 + 4.5/6) / 3.
            double expected = (6 / 6.0 + 6 / 6.0 + 5 / 6.0) / 3.0;
            Assert.AreEqual(expected, JaroWinklerReference.RefJaro("abcxyz", "bcaxyz"));
            Assert.AreEqual(expected, new JaroWinkler(0).Similarity("abcxyz", "bcaxyz"));
            Assert.AreEqual(expected, JaroWinklerReference.RefJaroWinkler("abcxyz", "bcaxyz", 0));
        }

        [TestMethod]
        public void JaroShouldMatchIndependentJaroReference() {
            var jaro = new JaroWinkler(0);
            double[] minThresholds = [0.0, 0.5, 0.7, 0.85, 1.0];
            void Check(string s1, string s2, bool withMin) {
                double expected = JaroWinklerReference.RefJaro(s1, s2);
                Assert.AreEqual(expected, JaroWinklerReference.RefJaroWinkler(s1, s2, 0), $"strcmp95 p=0 s1='{s1}', s2='{s2}'");
                Assert.AreEqual(expected, jaro.Similarity(s1, s2), $"s1='{s1}', s2='{s2}'");
                Assert.AreEqual(expected, jaro.Similarity(s1.AsSpan(), s2.AsSpan()), $"span s1='{s1}', s2='{s2}'");
                if (!withMin) return;
                foreach (double minSim in minThresholds) {
                    double expectedMin = JaroWinklerReference.RefJaro(s1, s2, minSim);
                    Assert.AreEqual(expectedMin, jaro.Similarity(s1, s2, minSim), $"s1='{s1}', s2='{s2}', min={minSim}");
                }
            }

            foreach (var s1 in testStrings) {
                foreach (var s2 in testStrings) Check(s1, s2, withMin: false);
            }
            foreach (var (a, b) in TestHelper.NamedTestPairs) {
                Check(a, b, withMin: true);
                Check(b, a, withMin: true);
            }
            foreach (var (s1, s2) in TestHelper.BuildLongerTestPairs()) Check(s1, s2, withMin: true);

            var names = LoadGivenNames();
            foreach (var s1 in names) {
                foreach (var s2 in names) Check(s1, s2, withMin: false);
            }

            var abc = BuildAlphabetStrings("abc", 5);
            foreach (var s1 in abc) {
                foreach (var s2 in abc) Check(s1, s2, withMin: false);
            }

            // A two-letter alphabet over wide windows gives many odd out-of-order counts.
            var rng = new Random(7);
            for (int i = 0; i < 5000; i++) {
                Check(RandomString(rng, "ab", rng.Next(8, 41)), RandomString(rng, "ab", rng.Next(8, 41)), withMin: i % 10 == 0);
            }
            foreach (int len in new[] { 64, 65, 256, 257, 300, 600 }) {
                Check(RandomString(rng, "abcdefgh", len), RandomString(rng, "abcdefgh", len), withMin: true);
            }
        }

        [TestMethod]
        public void JaroWinklerShouldNotCountDigitsInPrefix() {
            var jaro = new JaroWinkler(0);
            Assert.AreEqual(jaro.Similarity("1abcd", "1abdc"), Similarity.JaroWinkler("1abcd", "1abdc"));
            double twoCharPrefix = jaro.Similarity("ab1cd", "ab1dc");
            Assert.AreEqual(twoCharPrefix + 2 * 0.1 * (1 - twoCharPrefix), Similarity.JaroWinkler("ab1cd", "ab1dc"));
        }

        [TestMethod]
        public void JaroWinklerShouldUseFloatingPointBoostThresholdLikeStrcmp95() {
            // 3 matches and no transpositions give a Jaro similarity of exactly (3/6 + 3/5 + 3/3) / 3 = 0.7 in
            // theory, but it rounds above 0.7 in floating point, so, as in strcmp95, the prefix boost applies.
            double jaro = new JaroWinkler(0).Similarity("atiyay", "aatif");
            Assert.AreEqual(0.7, jaro, 1e-12);
            Assert.IsTrue(jaro > 0.7);
            Assert.AreEqual(jaro + 1 * 0.1 * (1.0 - jaro), Similarity.JaroWinkler("atiyay", "aatif"));
            Assert.AreEqual(JaroWinklerReference.Strcmp95("atiyay", "aatif", adjustSimilar: false, adjustLong: false),
                Similarity.JaroWinkler("atiyay", "aatif"));
        }

        [TestMethod]
        public void JaroWinklerShouldTreatNullAsEmpty() {
            var jw = new JaroWinkler();
            Assert.AreEqual(1.0, jw.Similarity(null, null));
            Assert.AreEqual(1.0, jw.Similarity(null, ""));
            Assert.AreEqual(1.0, Similarity.JaroWinkler("", null));
            Assert.AreEqual(0.0, Similarity.JaroWinkler(null, "hi"));
            Assert.AreEqual(0.0, Similarity.JaroWinkler("hi", null, 0.0));
            Assert.AreEqual(-1, Similarity.JaroWinkler("hi", null, 0.5));
            Assert.AreEqual(1.0, Similarity.JaroWinkler(null, null, 1.0));
        }

        [TestMethod]
        [DataRow(-0.1)]
        [DataRow(1.1)]
        [DataRow(double.NaN)]
        public void JaroWinklerShouldThrowOnInvalidMinSimilarity(double invalidMin) {
            var jw = new JaroWinkler();
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => jw.Similarity("a", "b", invalidMin));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => jw.Similarity("a".AsSpan(), "b".AsSpan(), invalidMin));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => Similarity.JaroWinkler("a", "b", invalidMin));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => Similarity.JaroWinkler("a".AsSpan(), "b".AsSpan(), invalidMin));
        }

        [TestMethod]
        public void JaroWinklerShouldBeCommutative() {
            foreach (var s1 in testStrings) {
                foreach (var s2 in testStrings) {
                    Assert.AreEqual(Similarity.JaroWinkler(s1, s2), Similarity.JaroWinkler(s2, s1), $"s1='{s1}', s2='{s2}'");
                }
            }
        }

        [TestMethod]
        public void JaroWinklerSpanOverloadsShouldMatchStringOverloads() {
            var jw = new JaroWinkler();
            ReadOnlySpan<char> slice1 = "xxmarthayy".AsSpan(2, 6);
            ReadOnlySpan<char> slice2 = "zzmarhtaww".AsSpan(2, 6);
            double expected = Similarity.JaroWinkler("martha", "marhta");

            Assert.AreEqual(expected, jw.Similarity(slice1, slice2));
            Assert.AreEqual(expected, Similarity.JaroWinkler(slice1, slice2));
            Assert.AreEqual(expected, jw.Similarity(slice1, slice2, 0.9));
            Assert.AreEqual(-1, Similarity.JaroWinkler(slice1, slice2, 0.99));
            Assert.AreEqual(1.0, jw.Similarity(ReadOnlySpan<char>.Empty, ReadOnlySpan<char>.Empty));
            Assert.AreEqual(0.0, jw.Similarity(ReadOnlySpan<char>.Empty, "abc".AsSpan()));

            ISimilarity isim = jw;
            Assert.AreEqual(expected, isim.Similarity(slice1, slice2));
            Assert.AreEqual(-1, isim.Similarity(slice1, slice2, 0.99));
        }

        [TestMethod]
        public void JaroWinklerLongerStringsShouldMatchReferenceImplementation() {
            var jw = new JaroWinkler();
            foreach (var (s1, s2) in TestHelper.BuildLongerTestPairs()) {
                double expected = JaroWinklerReference.RefJaroWinkler(s1, s2);
                Assert.AreEqual(expected, jw.Similarity(s1, s2), $"len1={s1.Length}, len2={s2.Length}");
                Assert.AreEqual(expected, Similarity.JaroWinkler(s1.AsSpan(), s2.AsSpan()), $"span len1={s1.Length}, len2={s2.Length}");
            }
        }

        [TestMethod]
        public void JaroWinklerRealNamesShouldMatchReferenceImplementation() {
            var names = LoadGivenNames();
            foreach (var s1 in names) {
                foreach (var s2 in names) {
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2), Similarity.JaroWinkler(s1, s2), $"s1='{s1}', s2='{s2}'");
                }
            }
        }

        [TestMethod]
        public void StaticJaroWinklerShouldBeThreadsafe() {
            Parallel.For(0, testStrings.Count, i => {
                foreach (var s2 in testStrings) {
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(testStrings[i], s2), Similarity.JaroWinkler(testStrings[i], s2));
                }
            });
        }

        [TestMethod]
        public void SymmetryAndReferenceOverThreeCharAlphabet() {
            var jw = new JaroWinkler();
            var strings = BuildAlphabetStrings("abc", 5);
            Assert.AreEqual(364, strings.Count);

            double[] minThresholds = [0.0, 0.5, 0.7, 0.85, 1.0];
            for (int i = 0; i < strings.Count; i++) {
                string a = strings[i];
                for (int j = 0; j < strings.Count; j++) {
                    string b = strings[j];
                    double expected = JaroWinklerReference.RefJaroWinkler(a, b);
                    double simAB = Similarity.JaroWinkler(a, b);
                    double simBA = Similarity.JaroWinkler(b, a);
                    Assert.AreEqual(expected, simAB, $"a='{a}', b='{b}'");
                    Assert.AreEqual(simAB, simBA, $"symmetry a='{a}', b='{b}'");
                    Assert.AreEqual(expected, jw.Similarity(a, b), $"instance a='{a}', b='{b}'");

                    if (i % 13 == 0 && j % 13 == 0) {
                        foreach (double minSim in minThresholds) {
                            double expectedMin = JaroWinklerReference.RefJaroWinkler(a, b, minSimilarity: minSim);
                            Assert.AreEqual(expectedMin, Similarity.JaroWinkler(a, b, minSim), $"a='{a}', b='{b}', min={minSim}");
                            Assert.AreEqual(expectedMin, jw.Similarity(a, b, minSim), $"instance a='{a}', b='{b}', min={minSim}");
                        }
                    }
                }
            }

            var rng = new Random(42);
            for (int k = 0; k < 2000; k++) {
                string a = RandomString(rng, "abc", rng.Next(6, 8));
                string b = RandomString(rng, "abc", rng.Next(6, 8));
                double expected = JaroWinklerReference.RefJaroWinkler(a, b);
                double simAB = Similarity.JaroWinkler(a, b);
                double simBA = Similarity.JaroWinkler(b, a);
                Assert.AreEqual(expected, simAB, $"sampled a='{a}', b='{b}'");
                Assert.AreEqual(simAB, simBA, $"sampled symmetry a='{a}', b='{b}'");
                Assert.AreEqual(expected, jw.Similarity(a, b), $"sampled instance a='{a}', b='{b}'");
                if (k % 20 == 0) {
                    foreach (double minSim in minThresholds) {
                        double expectedMin = JaroWinklerReference.RefJaroWinkler(a, b, minSimilarity: minSim);
                        Assert.AreEqual(expectedMin, Similarity.JaroWinkler(a, b, minSim), $"sampled a='{a}', b='{b}', min={minSim}");
                    }
                }
            }
        }

        [TestMethod]
        public void RepeatedCharacterStrings() {
            var jw = new JaroWinkler();
            int[] lengths = [10, 64, 65, 300, 600];
            double[] minThresholds = [0.0, 0.5, 0.7, 0.85, 0.95, 1.0];

            foreach (int len in lengths) {
                string allA1 = new string('a', len);
                string allA2 = new string('a', len);
                string leadB = "b" + new string('a', len - 1);
                string midB = new string('a', len / 2) + "b" + new string('a', len - 1 - len / 2);
                string tailB = new string('a', len - 1) + "b";
                string altAB = AlternatingChars(len, 'a', 'b');
                string altABCopy = new string(altAB.ToCharArray());
                string altBA = AlternatingChars(len, 'b', 'a');
                string altMut = altAB[..(len / 2)] + "c" + altAB[(len / 2 + 1)..];
                string shorterA = new string('a', len - 1);

                (string S1, string S2)[] pairs = [
                    (allA1, allA2),
                    (allA1, leadB),
                    (allA1, midB),
                    (allA1, tailB),
                    (allA1, shorterA),
                    (altAB, altABCopy),
                    (altAB, altBA),
                    (altAB, altMut),
                    (new string('a', 10), allA1)
                ];

                foreach (var (a, b) in pairs) {
                    foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                        double expected = JaroWinklerReference.RefJaroWinkler(s1, s2);
                        Assert.AreEqual(expected, Similarity.JaroWinkler(s1, s2), $"len={len}, s1.Length={s1.Length}, s2.Length={s2.Length}");
                        Assert.AreEqual(expected, jw.Similarity(s1, s2), $"instance len={len}, s1.Length={s1.Length}, s2.Length={s2.Length}");
                        foreach (double minSim in minThresholds) {
                            double expectedMin = JaroWinklerReference.RefJaroWinkler(s1, s2, minSimilarity: minSim);
                            Assert.AreEqual(expectedMin, Similarity.JaroWinkler(s1, s2, minSim), $"len={len}, min={minSim}");
                            Assert.AreEqual(expectedMin, jw.Similarity(s1, s2, minSim), $"instance len={len}, min={minSim}");
                        }
                    }
                }
            }
        }

        [TestMethod]
        public void BoundaryLengths() {
            var jw = new JaroWinkler();
            var rng = new Random(123);
            (int Len1, int Len2)[] lengthPairs = [
                (63, 64), (64, 65), (63, 65), (64, 64), (65, 65), (10, 64), (10, 65),
                (256, 256), (256, 257), (257, 257), (512, 512), (512, 513), (513, 513), (600, 600),
                (64, 257), (65, 513), (512, 600)
            ];
            double[] minThresholds = [0.0, 0.5, 0.85, 1.0];

            foreach (var (len1, len2) in lengthPairs) {
                string baseStr = RandomString(rng, "abcdefgh", Math.Max(len1, len2));
                string sim1 = baseStr[..len1];
                char[] sim2Chars = baseStr[..len2].ToCharArray();
                sim2Chars[len2 / 2] = sim2Chars[len2 / 2] == 'a' ? 'b' : 'a';
                sim2Chars[^1] = sim2Chars[^1] == 'a' ? 'c' : 'a';
                string sim2 = new string(sim2Chars);

                string dis1 = RandomString(rng, "abcd", len1);
                string dis2 = RandomString(rng, "efgh", len2);

                string rand1 = RandomString(rng, "abcdefgh", len1);
                string rand2 = RandomString(rng, "abcdefgh", len2);

                foreach (var (a, b) in new[] { (sim1, sim2), (dis1, dis2), (rand1, rand2) }) {
                    foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                        double expected = JaroWinklerReference.RefJaroWinkler(s1, s2);
                        Assert.AreEqual(expected, Similarity.JaroWinkler(s1, s2), $"({s1.Length},{s2.Length})");
                        Assert.AreEqual(expected, Similarity.JaroWinkler(s1.AsSpan(), s2.AsSpan()), $"span ({s1.Length},{s2.Length})");
                        Assert.AreEqual(expected, jw.Similarity(s1, s2), $"instance ({s1.Length},{s2.Length})");
                        foreach (double minSim in minThresholds) {
                            double expectedMin = JaroWinklerReference.RefJaroWinkler(s1, s2, minSimilarity: minSim);
                            Assert.AreEqual(expectedMin, Similarity.JaroWinkler(s1, s2, minSim), $"({s1.Length},{s2.Length}), min={minSim}");
                            Assert.AreEqual(expectedMin, Similarity.JaroWinkler(s1.AsSpan(), s2.AsSpan(), minSim), $"span ({s1.Length},{s2.Length}), min={minSim}");
                            Assert.AreEqual(expectedMin, jw.Similarity(s1, s2, minSim), $"instance ({s1.Length},{s2.Length}), min={minSim}");
                        }
                    }
                }
            }
        }

        [TestMethod]
        public void PrefixScale025AndMinSimilarityBoundaries() {
            var jw025 = new JaroWinkler(0.25);
            (string S1, string S2)[] boostToOnePairs = [
                ("abcdef", "abcdeg"),
                ("abcdxy", "abcdzw"),
                ("abcd12", "abcd34"),
                ("wxyzab", "wxyzac")
            ];
            double[] boostMins = [0.0, 0.7, 0.99, 1.0];

            Assert.AreEqual(1.0, jw025.Similarity("abcdef", "abcdeg"));
            foreach (var (a, b) in boostToOnePairs) {
                foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                    double expected = JaroWinklerReference.RefJaroWinkler(s1, s2, prefixScale: 0.25);
                    Assert.AreEqual(expected, jw025.Similarity(s1, s2), $"p=0.25, s1='{s1}', s2='{s2}'");
                    foreach (double minSim in boostMins) {
                        double expectedMin = JaroWinklerReference.RefJaroWinkler(s1, s2, prefixScale: 0.25, minSimilarity: minSim);
                        Assert.AreEqual(expectedMin, jw025.Similarity(s1, s2, minSim), $"p=0.25, s1='{s1}', s2='{s2}', min={minSim}");
                        Assert.AreEqual(expectedMin, jw025.Similarity(s1.AsSpan(), s2.AsSpan(), minSim), $"span p=0.25, s1='{s1}', s2='{s2}', min={minSim}");
                    }
                }
            }

            foreach (double prefixScale in new[] { 0.1, 0.25 }) {
                var jw = new JaroWinkler(prefixScale);
                foreach (var (s1, s2) in new[] { ("atiyay", "aatif"), ("aatif", "atiyay") }) {
                    double actual = jw.Similarity(s1, s2);
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2, prefixScale), actual, $"0.7 boundary p={prefixScale}, s1='{s1}', s2='{s2}'");
                    double[] boundaryMins = [
                        0.699999999999, 0.7, 0.700000000001,
                        Math.BitDecrement(actual), actual, Math.BitIncrement(actual)
                    ];
                    foreach (double minSim in boundaryMins) {
                        double expectedMin = JaroWinklerReference.RefJaroWinkler(s1, s2, prefixScale, minSim);
                        Assert.AreEqual(expectedMin, jw.Similarity(s1, s2, minSim), $"0.7 boundary p={prefixScale}, s1='{s1}', s2='{s2}', min={minSim:R}");
                        if (prefixScale == 0.1) {
                            Assert.AreEqual(expectedMin, Similarity.JaroWinkler(s1, s2, minSim), $"static 0.7 boundary s1='{s1}', s2='{s2}', min={minSim:R}");
                        }
                    }
                }
            }

            var jwDefault = new JaroWinkler();
            foreach (var (a, b) in TestHelper.NamedTestPairs) {
                foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                    double actual = Similarity.JaroWinkler(s1, s2);
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2), actual, $"s1='{s1}', s2='{s2}'");
                    double[] exactMins = [
                        Math.Max(0.0, Math.BitDecrement(actual)),
                        actual,
                        Math.Min(1.0, Math.BitIncrement(actual))
                    ];
                    foreach (double minSim in exactMins) {
                        double expectedMin = JaroWinklerReference.RefJaroWinkler(s1, s2, minSimilarity: minSim);
                        Assert.AreEqual(expectedMin, Similarity.JaroWinkler(s1, s2, minSim), $"named exact min s1='{s1}', s2='{s2}', min={minSim:R}");
                        Assert.AreEqual(expectedMin, jwDefault.Similarity(s1, s2, minSim), $"named instance exact min s1='{s1}', s2='{s2}', min={minSim:R}");
                        Assert.AreEqual(expectedMin, Similarity.JaroWinkler(s1.AsSpan(), s2.AsSpan(), minSim), $"named span exact min s1='{s1}', s2='{s2}', min={minSim:R}");
                    }
                }
            }
        }

        [TestMethod]
        public void WideWindowSmallAlphabetSymmetry() {
            var jw = new JaroWinkler();
            var rng = new Random(123);
            for (int i = 0; i < 5000; i++) {
                string a = RandomString(rng, "ab", rng.Next(8, 41));
                string b = RandomString(rng, "ab", rng.Next(8, 41));
                double expected = JaroWinklerReference.RefJaroWinkler(a, b);
                double simAB = Similarity.JaroWinkler(a, b);
                double simBA = Similarity.JaroWinkler(b, a);
                Assert.AreEqual(expected, simAB, $"i={i}, a='{a}', b='{b}'");
                Assert.AreEqual(simAB, simBA, $"symmetry i={i}, a='{a}', b='{b}'");
                Assert.AreEqual(expected, jw.Similarity(a, b), $"instance i={i}, a='{a}', b='{b}'");
            }
        }

        [TestMethod]
        public void DirtyBufferReuseOnSameThread() {
            var jw = new JaroWinkler();
            // Zero common prefix so every index [0..511] in tlsMatched is visited and set to true.
            string dirty1 = AlternatingChars(256, 'x', 'y');
            string dirty2 = AlternatingChars(256, 'y', 'x');
            double dirtyExpected = JaroWinklerReference.RefJaroWinkler(dirty1, dirty2);

            (string S1, string S2)[] shortPairs = [
                ("", ""), ("", "a"), ("a", ""), ("a", "a"), ("a", "b"),
                ("ab", "cd"), ("abc", "def"), ("abcd", "dcba"), ("martha", "marhta"), ("dixon", "dicksonx")
            ];
            foreach (var (s1, s2) in shortPairs) {
                Assert.AreEqual(dirtyExpected, Similarity.JaroWinkler(dirty1, dirty2));
                double expected = JaroWinklerReference.RefJaroWinkler(s1, s2);
                Assert.AreEqual(expected, Similarity.JaroWinkler(s1, s2), $"short static s1='{s1}', s2='{s2}'");

                Assert.AreEqual(dirtyExpected, Similarity.JaroWinkler(dirty1, dirty2));
                Assert.AreEqual(expected, jw.Similarity(s1, s2), $"short instance s1='{s1}', s2='{s2}'");
            }

            foreach (var (a, b) in TestHelper.NamedTestPairs) {
                foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                    Assert.AreEqual(dirtyExpected, Similarity.JaroWinkler(dirty1, dirty2));
                    double expected = JaroWinklerReference.RefJaroWinkler(s1, s2);
                    Assert.AreEqual(expected, Similarity.JaroWinkler(s1, s2), $"named static s1='{s1}', s2='{s2}'");

                    Assert.AreEqual(dirtyExpected, Similarity.JaroWinkler(dirty1, dirty2));
                    Assert.AreEqual(expected, jw.Similarity(s1, s2), $"named instance s1='{s1}', s2='{s2}'");
                }
            }
        }

        [TestMethod]
        public void DigitPrefixExhaustiveMatchesReference() {
            var jw025 = new JaroWinkler(0.25);
            var strings = BuildAlphabetStrings("a1b", 5);
            Assert.AreEqual(364, strings.Count);

            for (int i = 0; i < strings.Count; i++) {
                string a = strings[i];
                for (int j = 0; j < strings.Count; j++) {
                    string b = strings[j];
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(a, b, 0.1), Similarity.JaroWinkler(a, b), $"p=0.1, a='{a}', b='{b}'");
                    if ((a.Length <= 4 && b.Length <= 4) || (i % 3 == 0 && j % 3 == 0)) {
                        Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(a, b, 0.25), jw025.Similarity(a, b), $"p=0.25, a='{a}', b='{b}'");
                    }
                }
            }

            (string S1, string S2)[] longPrefixDigitPairs = [
                ("1abcde", "1abcdf"),
                ("a1bcde", "a1bcdf"),
                ("ab1cde", "ab1cdf"),
                ("abc1de", "abc1df"),
                ("abcd1e", "abcd1f")
            ];
            foreach (var (a, b) in longPrefixDigitPairs) {
                foreach (var (s1, s2) in new[] { (a, b), (b, a) }) {
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2, 0.1), Similarity.JaroWinkler(s1, s2), $"p=0.1, s1='{s1}', s2='{s2}'");
                    Assert.AreEqual(JaroWinklerReference.RefJaroWinkler(s1, s2, 0.25), jw025.Similarity(s1, s2), $"p=0.25, s1='{s1}', s2='{s2}'");
                }
            }
        }

        // First 300 distinct standardized given names from the committed regression sample.
        private static List<string> LoadGivenNames() {
            string path = Path.Combine(TestHelper.FindTestProjectFolder(), "NameData", "givennames.expected.txt");
            return File.ReadLines(path).Where(l => !l.StartsWith('#')).Select(l => l.Split('\t')[1])
                .Where(n => n.Length > 0).Distinct().Take(300).ToList();
        }

        // All strings over alphabet with length 0 to maxLength, including "".
        private static List<string> BuildAlphabetStrings(string alphabet, int maxLength) {
            var strings = new List<string> { string.Empty };
            void Recurse(string current) {
                foreach (char c in alphabet) {
                    string next = current + c;
                    strings.Add(next);
                    if (next.Length < maxLength) Recurse(next);
                }
            }
            if (maxLength > 0) Recurse(string.Empty);
            return strings;
        }

        private static string RandomString(Random rng, string alphabet, int length) {
            return string.Create(length, (rng, alphabet), static (span, state) => {
                for (int i = 0; i < span.Length; i++) {
                    span[i] = state.alphabet[state.rng.Next(state.alphabet.Length)];
                }
            });
        }

        private static string AlternatingChars(int length, char evenChar, char oddChar) {
            return string.Create(length, (evenChar, oddChar), static (span, chars) => {
                for (int i = 0; i < span.Length; i++) {
                    span[i] = (i & 1) == 0 ? chars.evenChar : chars.oddChar;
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
