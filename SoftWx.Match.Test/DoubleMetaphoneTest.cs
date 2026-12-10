// Copyright © 2015-2026 Steve Hatchett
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
    public class DoubleMetaphoneTest {
        // Checks every Encode overload against the reference.
        private static void Check(string word, int maxLength = DoubleMetaphone.DefaultMaxLength) {
            var expected = DoubleMetaphoneReference.Encode(word, maxLength);
            string message = $"word='{word}', maxLength={maxLength}";
            Assert.AreEqual(expected, DoubleMetaphone.Encode(word, maxLength), message);
            Assert.AreEqual(expected, DoubleMetaphone.Encode(word.AsSpan(), maxLength), message);
            int size = Math.Min(maxLength, 2 * word.Length + 1);
            Span<char> primary = new char[size], alternate = new char[size];
            DoubleMetaphone.Encode(word, primary, alternate, out int primaryLength, out int alternateLength);
            Assert.AreEqual(expected.Primary, primary.Slice(0, primaryLength).ToString(), message);
            Assert.AreEqual(expected.Alternate, alternate.Slice(0, alternateLength).ToString(), message);
        }

        // The match level from codes computed by the reference.
        private static DoubleMetaphoneMatch ExpectedMatch(string word1, string word2, int maxLength = DoubleMetaphone.DefaultMaxLength) {
            var (p1, a1) = DoubleMetaphoneReference.Encode(word1, maxLength);
            var (p2, a2) = DoubleMetaphoneReference.Encode(word2, maxLength);
            if (p1.Length > 0 && p1 == p2) return DoubleMetaphoneMatch.Strong;
            if ((p1.Length > 0 && p1 == a2) || (a1.Length > 0 && a1 == p2)) return DoubleMetaphoneMatch.Normal;
            if (a1.Length > 0 && a1 == a2) return DoubleMetaphoneMatch.Minimal;
            return DoubleMetaphoneMatch.None;
        }

        private static void CheckMatch(string word1, string word2, int maxLength = DoubleMetaphone.DefaultMaxLength) {
            var expected = ExpectedMatch(word1, word2, maxLength);
            string message = $"word1='{word1}', word2='{word2}', maxLength={maxLength}";
            Assert.AreEqual(expected, DoubleMetaphone.Match(word1, word2, maxLength), message);
            Assert.AreEqual(expected, DoubleMetaphone.Match(word1.AsSpan(), word2.AsSpan(), maxLength), message);
            Assert.AreEqual(expected, DoubleMetaphone.Match(DoubleMetaphone.Encode(word1, maxLength), DoubleMetaphone.Encode(word2, maxLength)), message);
        }

        // The committed sample of given and family names, normalized, one word each.
        private static List<string> SampleNameWords() {
            string folder = Path.Combine(TestHelper.FindTestProjectFolder(), "NameData");
            string[] files = ["givennames.txt", "familynames.txt"];
            return files.SelectMany(file => File.ReadLines(Path.Combine(folder, file)))
                .Select(line => Transform.NormalizeString(line.Split('\t')[0]))
                .SelectMany(name => name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Distinct()
                .ToList();
        }

        // Random words built from letters and the letter groups the rules look for, in both cases.
        private static List<string> RandomWords(int count, int seed) {
            const string letters = "aeiouybcdfghjklmnpqrstvwxzAEIOUYBCDFGHJKLMNPQRSTVWXZ çñÇÑ'-";
            string[] groups = [ "ch", "sch", "gh", "gn", "cc", "cz", "wicz", "witz", "jose", "san ", "van ", "von ", "mc",
                "mac ", "ier", "tion", "tia", "tch", "th", "tth", "umb", "ille", "alle", "ewski", "owsky", "caesar", "chia",
                "chae", "sugar", "sh", "sio", "sian", "heim", "dg", "agg", "oggi", "ger", "danger", "isl", "bacher",
                "orches", "archit", "hu", "ll", "ai", "oi", "eau", "au", "uccee", "ghi" ];
            var rng = new Random(seed);
            var words = new List<string>(count);
            var sb = new StringBuilder();
            for (int i = 0; i < count; i++) {
                sb.Clear();
                int length = rng.Next(0, 13);
                while (sb.Length < length) {
                    if (rng.Next(3) == 0) sb.Append(groups[rng.Next(groups.Length)]);
                    else sb.Append(letters[rng.Next(letters.Length)]);
                }
                words.Add(sb.ToString());
            }
            return words;
        }

        [TestMethod]
        [DataRow("smith", "SM0", "XMT")]
        [DataRow("schmidt", "XMT", "SMT")]
        [DataRow("schneider", "XNTR", "SNTR")]
        [DataRow("snider", "SNTR", "XNTR")]
        [DataRow("thomas", "TMS", "TMS")]
        [DataRow("thumb", "0M", "TM")]
        [DataRow("michael", "MKL", "MXL")]
        [DataRow("mitchell", "MXL", "MXL")]
        [DataRow("catherine", "K0RN", "KTRN")]
        [DataRow("kathryn", "K0RN", "KTRN")]
        [DataRow("jose", "HS", "HS")]
        [DataRow("san jacinto", "SNHS", "SNHS")]
        [DataRow("xavier", "SF", "SFR")]
        [DataRow("wright", "RT", "RT")]
        [DataRow("knight", "NT", "NT")]
        [DataRow("psychology", "SXLJ", "SKLK")]
        [DataRow("caesar", "SSR", "SSR")]
        [DataRow("chianti", "KNT", "KNT")]
        [DataRow("chemistry", "KMST", "KMST")]
        [DataRow("orchestra", "ARKS", "ARKS")]
        [DataRow("mchugh", "MK", "MK")]
        [DataRow("czerny", "SRN", "XRN")]
        [DataRow("focaccia", "FKX", "FKX")]
        [DataRow("accident", "AKST", "AKST")]
        [DataRow("bacci", "PX", "PX")]
        [DataRow("bacchus", "PKS", "PKS")]
        [DataRow("mcclellan", "MKLL", "MKLL")]
        [DataRow("edge", "AJ", "AJ")]
        [DataRow("edgar", "ATKR", "ATKR")]
        [DataRow("laugh", "LF", "LF")]
        [DataRow("hugh", "H", "H")]
        [DataRow("tagliaro", "TKLR", "TLR")]
        [DataRow("cagney", "KKN", "KKN")]
        [DataRow("agnes", "AKNS", "ANS")]
        [DataRow("biaggi", "PJ", "PK")]
        [DataRow("rogier", "RJ", "RJR")]
        [DataRow("island", "ALNT", "ALNT")]
        [DataRow("sugar", "XKR", "SKR")]
        [DataRow("school", "SKL", "SKL")]
        [DataRow("schenker", "XNKR", "SKNK")]
        [DataRow("resnais", "RSN", "RSNS")]
        [DataRow("arnow", "ARN", "ARNF")]
        [DataRow("filipowicz", "FLPT", "FLPF")]
        [DataRow("breaux", "PR", "PR")]
        [DataRow("zhao", "J", "J")]
        [DataRow("jankelowicz", "JNKL", "ANKL")]
        [DataRow("cabrillo", "KPRL", "KPR")]
        [DataRow("gallegos", "KLKS", "KKS")]
        [DataRow("wasserman", "ASRM", "FSRM")]
        [DataRow("campbell", "KMPL", "KMPL")]
        [DataRow("yvonne", "AFN", "AFN")]
        [DataRow("", "", "")]
        [DataRow("hh", "", "")]
        [DataRow("c", "K", "K")]
        [DataRow("g", "K", "K")]
        [DataRow("s", "S", "S")]
        [DataRow("w", "", "")]
        [DataRow("j", "J", "A")]
        public void DoubleMetaphoneShouldMatchKnownValues(string word, string primary, string alternate) {
            Assert.AreEqual((primary, alternate), DoubleMetaphone.Encode(word));
            Check(word);
        }

        [TestMethod]
        [DataRow("smith", "smyth", DoubleMetaphoneMatch.Strong)]
        [DataRow("smith", "schmidt", DoubleMetaphoneMatch.Normal)]
        [DataRow("michael", "mitchell", DoubleMetaphoneMatch.Normal)]
        [DataRow("schneider", "snider", DoubleMetaphoneMatch.Normal)]
        [DataRow("catherine", "kathryn", DoubleMetaphoneMatch.Strong)]
        [DataRow("tagliaro", "thaler", DoubleMetaphoneMatch.Minimal)]
        [DataRow("sean", "shawn", DoubleMetaphoneMatch.None)]
        [DataRow("", "", DoubleMetaphoneMatch.None)]
        [DataRow("hh", "", DoubleMetaphoneMatch.None)]
        [DataRow("rogier", "raja", DoubleMetaphoneMatch.Strong)]
        [DataRow("rogier", "rojer", DoubleMetaphoneMatch.Normal)]
        [DataRow("rogier", "roger", DoubleMetaphoneMatch.Minimal)]
        [DataRow("rogier", "smith", DoubleMetaphoneMatch.None)]
        [DataRow("resnais", "reason", DoubleMetaphoneMatch.Strong)]
        [DataRow("resnais", "reasons", DoubleMetaphoneMatch.Normal)]
        [DataRow("resnais", "rosenwald", DoubleMetaphoneMatch.None)]
        public void DoubleMetaphoneMatchShouldMatchKnownValues(string word1, string word2, DoubleMetaphoneMatch expected) {
            Assert.AreEqual(expected, DoubleMetaphone.Match(word1, word2));
            Assert.AreEqual(expected, DoubleMetaphone.Match(word2, word1));
            CheckMatch(word1, word2);
        }

        [TestMethod]
        public void DoubleMetaphoneMatchLevelsShouldBeOrdered() {
            Assert.IsTrue(DoubleMetaphoneMatch.None < DoubleMetaphoneMatch.Minimal);
            Assert.IsTrue(DoubleMetaphoneMatch.Minimal < DoubleMetaphoneMatch.Normal);
            Assert.IsTrue(DoubleMetaphoneMatch.Normal < DoubleMetaphoneMatch.Strong);
            Assert.AreEqual(default, DoubleMetaphoneMatch.None);
        }

        [TestMethod]
        public void DoubleMetaphoneRealNamesShouldMatchReferenceImplementation() {
            var words = SampleNameWords();
            Assert.IsTrue(words.Count > 5000);
            foreach (var word in words) {
                Check(word);
                Check(word, 1);
                Check(word, 64);
            }
            var some = words.Where((_, i) => i % 50 == 0).ToList();
            foreach (var word1 in some) {
                foreach (var word2 in some) CheckMatch(word1, word2);
            }
        }

        [TestMethod]
        public void DoubleMetaphoneRandomWordsShouldMatchReferenceImplementation() {
            var words = RandomWords(100_000, 12345);
            var rng = new Random(54321);
            foreach (var word in words) Check(word, rng.Next(2) == 0 ? DoubleMetaphone.DefaultMaxLength : rng.Next(1, 30));
            for (int i = 0; i + 1 < 20_000; i += 2) CheckMatch(words[i], words[i + 1], rng.Next(1, 8));
        }

        [TestMethod]
        public void DoubleMetaphoneShouldIgnoreCase() {
            foreach (var word in SampleNameWords()) {
                Assert.AreEqual(DoubleMetaphone.Encode(word), DoubleMetaphone.Encode(word.ToUpperInvariant()), word);
            }
            Assert.AreEqual(("FRNS", "FRNS"), DoubleMetaphone.Encode("françois"));
            Assert.AreEqual(DoubleMetaphone.Encode("FRANÇOIS"), DoubleMetaphone.Encode("françois"));
            Assert.AreEqual(("PN", "PN"), DoubleMetaphone.Encode("peña"));
            Assert.AreEqual(DoubleMetaphone.Encode("PEÑA"), DoubleMetaphone.Encode("peña"));
            foreach (string w in new[] { "tagliacZ", "tagliaCz", "tagliak", "tagliaw" }) {
                Assert.AreEqual(DoubleMetaphone.Encode(w.ToUpperInvariant()), DoubleMetaphone.Encode(w), w);
                Check(w);
            }
        }

        [TestMethod]
        public void DoubleMetaphoneShouldSkipOtherCharacters() {
            Assert.AreEqual(DoubleMetaphone.Encode("obrien"), DoubleMetaphone.Encode("o'brien"));
            Assert.AreEqual(DoubleMetaphone.Encode("smith"), DoubleMetaphone.Encode("smith1"));
            Assert.AreEqual(("", ""), DoubleMetaphone.Encode("Иван"));
        }

        [TestMethod]
        public void DoubleMetaphoneShouldTreatNullAsEmpty() {
            Assert.AreEqual(("", ""), DoubleMetaphone.Encode(null));
            Assert.AreEqual(DoubleMetaphoneMatch.None, DoubleMetaphone.Match(null, null));
            Assert.AreEqual(DoubleMetaphoneMatch.None, DoubleMetaphone.Match(null, ""));
            Assert.AreEqual(DoubleMetaphoneMatch.None, DoubleMetaphone.Match("smith", null));
            Assert.AreEqual(DoubleMetaphoneMatch.None, DoubleMetaphone.Match((null, null), (null, null)));
            Assert.AreEqual(DoubleMetaphoneMatch.None, DoubleMetaphone.Match(("", ""), ("", "")));
            Assert.AreEqual(DoubleMetaphoneMatch.Strong, DoubleMetaphone.Match(("SM0", null), ("SM0", "")));
            Assert.AreEqual(DoubleMetaphoneMatch.Minimal, DoubleMetaphone.Match((null, "XMT"), ("", "XMT")));
        }

        [TestMethod]
        public void DoubleMetaphoneAlternateShouldBePrimaryWhenThereIsNone() {
            var (primary, alternate) = DoubleMetaphone.Encode("thomas");
            Assert.AreEqual("TMS", primary);
            Assert.AreSame(primary, alternate);
            var (truncatedPrimary, truncatedAlternate) = DoubleMetaphone.Encode("arnow", 3);
            Assert.AreEqual("ARN", truncatedPrimary);
            Assert.AreSame(truncatedPrimary, truncatedAlternate, "truncation makes distinct codes equal");
        }

        [TestMethod]
        public void DoubleMetaphoneShouldCutCodesToSpanLengths() {
            // A code longer than the destination is cut, and the two codes can have different lengths.
            Span<char> primary = new char[2], alternate = new char[6];
            DoubleMetaphone.Encode("schneider", primary, alternate, out int primaryLength, out int alternateLength);
            Assert.AreEqual("XN", primary.Slice(0, primaryLength).ToString());
            Assert.AreEqual("SNTR", alternate.Slice(0, alternateLength).ToString());
            DoubleMetaphone.Encode("schneider", Span<char>.Empty, Span<char>.Empty, out primaryLength, out alternateLength);
            Assert.AreEqual(0, primaryLength);
            Assert.AreEqual(0, alternateLength);
        }

        [TestMethod]
        public void DoubleMetaphoneLongWordsShouldMatchReferenceImplementation() {
            // Codes past the stack buffer size use rented arrays; words of any length are read in place.
            var rng = new Random(7);
            foreach (int length in new[] { 63, 64, 65, 127, 128, 129, 300 }) {
                foreach (var piece in RandomWords(200, length)) {
                    var sb = new StringBuilder();
                    while (sb.Length < length) sb.Append(piece.Length > 0 ? piece : "ab");
                    string word = sb.ToString(0, length);
                    Check(word, 1000);
                    Check(word);
                    CheckMatch(word, word.Substring(0, rng.Next(word.Length)), 1000);
                }
            }
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(-1)]
        [DataRow(int.MinValue)]
        public void DoubleMetaphoneShouldThrowOnInvalidMaxLength(int maxLength) {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => DoubleMetaphone.Encode("smith", maxLength));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => DoubleMetaphone.Encode("smith".AsSpan(), maxLength));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => DoubleMetaphone.Match("smith", "smyth", maxLength));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => DoubleMetaphone.Match("smith".AsSpan(), "smyth".AsSpan(), maxLength));
        }

        [TestMethod]
        public void DoubleMetaphoneShouldAllowLargeMaxLength() {
            Assert.AreEqual(("SXLJ", "SKLK"), DoubleMetaphoneReference.Encode("psychology", 100));
            Assert.AreEqual(("SXLJ", "SKLK"), DoubleMetaphone.Encode("psychology", int.MaxValue));
            Assert.AreEqual(("ARKTKT", "ARKTKT"), DoubleMetaphone.Encode("architect", int.MaxValue));
            Assert.AreEqual(DoubleMetaphoneMatch.Strong, DoubleMetaphone.Match("smith", "smyth", int.MaxValue));
        }

        [TestMethod]
        public void DoubleMetaphoneShouldNotAllocate() {
            Span<char> primary = stackalloc char[4], alternate = stackalloc char[4];
            DoubleMetaphone.Encode("schneider", primary, alternate, out _, out _);
            DoubleMetaphone.Match("schneider", "snider");
            DoubleMetaphone.Match(("SM0", "XMT"), ("XMT", "SMT"));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) {
                DoubleMetaphone.Encode("schneider", primary, alternate, out _, out _);
                DoubleMetaphone.Match("schneider", "snider");
                DoubleMetaphone.Match("schneider".AsSpan(), "snider".AsSpan(), 200);
                DoubleMetaphone.Match(("SM0", "XMT"), ("XMT", "SMT"));
            }
            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [TestMethod]
        public void DoubleMetaphoneExhaustiveShortStringsShouldMatchReferenceImplementation() {
            const string upper = "ABCDEFGHIJKLMNOPQRSTUVWXYZÇÑ ";
            const string lower = "abcdefghijklmnopqrstuvwxyzçñ ";
            static void CheckAlphabet(string alphabet, bool checkMixed) {
                Check("");
                Span<char> buf = stackalloc char[3];
                foreach (char c0 in alphabet) {
                    buf[0] = c0;
                    Check(new string(buf[..1]));
                    foreach (char c1 in alphabet) {
                        buf[0] = c0;
                        buf[1] = c1;
                        Check(new string(buf[..2]));
                        if (checkMixed) {
                            buf[1] = char.ToLowerInvariant(c1);
                            Check(new string(buf[..2]));
                        }
                        foreach (char c2 in alphabet) {
                            buf[0] = c0;
                            buf[1] = c1;
                            buf[2] = c2;
                            Check(new string(buf));
                            if (checkMixed) {
                                buf[1] = char.ToLowerInvariant(c1);
                                Check(new string(buf));
                            }
                        }
                    }
                }
            }
            CheckAlphabet(upper, checkMixed: true);
            CheckAlphabet(lower, checkMixed: false);
        }

        [TestMethod]
        public void DoubleMetaphoneShouldBeThreadsafe() {
            var words = RandomWords(20_000, 99);
            Parallel.For(0, words.Count, i => {
                Check(words[i]);
                CheckMatch(words[i], words[(i + 1) % words.Count]);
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
