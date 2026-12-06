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
        }

        [TestMethod]
        public void JaroWinklerShouldNotCountDigitsInPrefix() {
            var jaro = new JaroWinkler(0);
            Assert.AreEqual(jaro.Similarity("1abcd", "1abdc"), Similarity.JaroWinkler("1abcd", "1abdc"));
            double twoCharPrefix = jaro.Similarity("ab1cd", "ab1dc");
            Assert.AreEqual(twoCharPrefix + 2 * 0.1 * (1 - twoCharPrefix), Similarity.JaroWinkler("ab1cd", "ab1dc"));
        }

        [TestMethod]
        public void JaroWinklerShouldNotBoostAtExactlyPointSeven() {
            // 3 matches and no transpositions give a Jaro similarity of exactly (3/6 + 3/5 + 3/3) / 3 = 0.7, which
            // rounds above 0.7 in floating point; the prefix boost applies only above 0.7.
            double jaro = new JaroWinkler(0).Similarity("atiyay", "aatif");
            Assert.AreEqual(0.7, jaro, 1e-12);
            Assert.AreEqual(jaro, Similarity.JaroWinkler("atiyay", "aatif"));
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
            string path = Path.Combine(TestHelper.FindTestProjectFolder(), "NameData", "givennames.expected.txt");
            var names = File.ReadLines(path).Where(l => !l.StartsWith('#')).Select(l => l.Split('\t')[1])
                .Where(n => n.Length > 0).Distinct().Take(300).ToList();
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
