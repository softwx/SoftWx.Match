// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    [TestClass]
    public class AmphoneTest {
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
            const string letters = "aeiouybcdfghjklmnpqrstvwxzAEIOUYBCDFGHJKLMNPQRSTVWXZ çñÇÑ'-é";
            string[] groups = [ "ch", "sch", "gh", "gn", "cc", "cz", "mc", "mac", "tch", "th", "tts", "umb", "dg", "gg",
                "ger", "gen", "gel", "ach", "ich", "ichol", "icia", "itia", "eaux", "xx", "qu", "gui", "mps", "pf", "ssh", "zh" ];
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
        // the first vowel fills a short code
        [DataRow("john", "JNO")]
        [DataRow("jane", "JNA")]
        [DataRow("jean", "JNE")]
        [DataRow("paul", "PLO")]
        [DataRow("george", "JRJO")]
        [DataRow("miguel", "MKLE")]
        [DataRow("macgill", "MKLE")]
        [DataRow("peyton", "PTNE")]
        [DataRow("perry", "PRA")]
        [DataRow("bert", "BRTE")]
        [DataRow("lewis", "LSO")]
        // starts
        [DataRow("alan", "ALNA")]
        [DataRow("knight", "NTE")]
        [DataRow("wright", "RTE")]
        [DataRow("wade", "WTA")]
        [DataRow("w", "W")]
        [DataRow("hiatt", "HTE")]
        [DataRow("yolanda", "JLNTO")]
        [DataRow("yvette", "AFTE")]
        [DataRow("xavier", "SFRA")]
        [DataRow("ximena", "JMNE")]
        // c
        [DataRow("charles", "XRLSA")]
        [DataRow("christine", "KRSTN")]
        [DataRow("michael", "MKLE")]
        [DataRow("michelle", "MXLE")]
        [DataRow("nicholas", "NKLSE")]
        [DataRow("zachary", "SKRA")]
        [DataRow("rachel", "RXLA")]
        [DataRow("rachael", "RXLA")]
        [DataRow("koch", "KKO")]
        [DataRow("roach", "RXO")]
        [DataRow("mchugh", "MKO")]
        [DataRow("mciver", "MKFRE")]
        [DataRow("patricia", "PTRXA")]
        [DataRow("garcia", "KRSA")]
        // g
        [DataRow("gibson", "KBSNE")]
        [DataRow("gina", "JNE")]
        [DataRow("geiger", "KJRE")]
        [DataRow("virginia", "FRJNE")]
        [DataRow("higgins", "HKNSE")]
        [DataRow("nagel", "NKLA")]
        [DataRow("angel", "ANJLA")]
        [DataRow("meghan", "MKNE")]
        [DataRow("vaughan", "FNO")]
        // other letters
        [DataRow("rodgers", "RJRSO")]
        [DataRow("campbell", "KMBLA")]
        [DataRow("thompson", "TMSNO")]
        [DataRow("lamb", "LMA")]
        [DataRow("schneider", "XNTRE")]
        [DataRow("mitchell", "MXLE")]
        [DataRow("fritz", "FRSE")]
        [DataRow("breaux", "BRE")]
        [DataRow("hux", "HKSO")]
        [DataRow("muñoz", "MNSO")]
        // a letter repeated is one sound, unless a vowel or another character separates it
        [DataRow("anna", "ANA")]
        [DataRow("nan", "NNA")]
        [DataRow("n-n", "NN")]
        // no letters, or only silent ones
        [DataRow(null, "")]
        [DataRow("", "")]
        [DataRow("h", "")]
        [DataRow("123", "")]
        [DataRow("a", "AA")]
        [DataRow("x", "S")]
        public void AmphoneShouldGiveKnownCodes(string word, string expected) {
            Assert.AreEqual(expected, Amphone.Encode(word));
        }

        [TestMethod]
        [DataRow("stephen", "steven")]
        [DataRow("catherine", "kathryn")]
        [DataRow("michael", "micheal")]
        [DataRow("thompson", "thomson")]
        [DataRow("mcguire", "macguire")]
        [DataRow("mcintyre", "macintyre")]
        [DataRow("megan", "meghan")]
        [DataRow("hyatt", "hiatt")]
        [DataRow("gonzalez", "gonzales")]
        [DataRow("mohammed", "muhamad")]
        [DataRow("hagen", "hagan")]
        [DataRow("mckenzie", "mackenzie")]
        [DataRow("mckenzie", "makenzie")]
        [DataRow("mckenna", "makenna")]
        [DataRow("mckee", "mackey")]
        [DataRow("herman", "herrmann")]
        [DataRow("vasquez", "vazquez")]
        [DataRow("darrell", "derrell")]
        [DataRow("lewis", "louis")]
        [DataRow("reuben", "ruben")]
        [DataRow("meyers", "myers")]
        [DataRow("zachary", "zackery")]
        public void AmphoneShouldMatchSpellingVariants(string word1, string word2) {
            Assert.IsTrue(Amphone.Match(word1, word2), $"{Amphone.Encode(word1)} {Amphone.Encode(word2)}");
        }

        [TestMethod]
        [DataRow("john", "jane")]
        [DataRow("john", "shawn")]
        [DataRow("michael", "michelle")]
        [DataRow("white", "ada")]
        [DataRow("mcgee", "mccoy")]
        [DataRow("mack", "mckee")]
        [DataRow("", "")]
        [DataRow(null, "h")]
        [DataRow("h", "hh")]
        [DataRow("123", "h")]
        [DataRow("123", "123")]
        public void AmphoneShouldNotMatchDifferentWords(string word1, string word2) {
            Assert.IsFalse(Amphone.Match(word1, word2));
        }

        // Every overload agrees, case doesn't matter, and a shorter maximum length gives the start of the full code.
        [TestMethod]
        public void AmphoneOverloadsShouldAgree() {
            string previous = "";
            foreach (string word in SampleNameWords().Concat(RandomWords(20000, 1234))) {
                string full = Amphone.Encode(word, int.MaxValue);
                Assert.IsTrue(full.Length <= 2 * word.Length, word);
                Assert.IsTrue(full.All(c => "ABEFHJKLMNOPRSTWX".Contains(c)), word);
                for (int maxLength = 1; maxLength <= 8; maxLength++) {
                    string expected = full[..Math.Min(maxLength, full.Length)];
                    Assert.AreEqual(expected, Amphone.Encode(word, maxLength), word);
                    Assert.AreEqual(expected, Amphone.Encode(word.ToUpperInvariant().AsSpan(), maxLength), word);
                    Span<char> code = new char[maxLength];
                    Assert.AreEqual(expected, code[..Amphone.Encode(word, code)].ToString(), word);
                    bool match = expected.Length > 0 && expected == Amphone.Encode(previous, maxLength);
                    Assert.AreEqual(match, Amphone.Match(word, previous, maxLength), word);
                    Assert.AreEqual(match, Amphone.Match(previous.AsSpan(), word.AsSpan(), maxLength), word);
                }
                previous = word;
            }
        }

        [TestMethod]
        public void AmphoneShouldHandleLongWords() {
            string word = string.Concat(Enumerable.Repeat("bax", 200));
            string code = Amphone.Encode(word, int.MaxValue);
            Assert.AreEqual(string.Concat(Enumerable.Repeat("BKS", 200)) + "A", code);
            Assert.IsTrue(Amphone.Match(word, word.ToUpperInvariant(), int.MaxValue));
            Assert.IsFalse(Amphone.Match(word, word + "t", int.MaxValue));
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(-1)]
        [DataRow(int.MinValue)]
        public void AmphoneShouldRejectInvalidMaxLength(int maxLength) {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Amphone.Encode("john", maxLength));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Amphone.Encode("john".AsSpan(), maxLength));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Amphone.Match("john", "jon", maxLength));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Amphone.Match("john".AsSpan(), "jon".AsSpan(), maxLength));
        }

        [TestMethod]
        public void AmphoneShouldWriteNothingToAnEmptySpan() {
            Assert.AreEqual(0, Amphone.Encode("john", Span<char>.Empty));
        }

        [TestMethod]
        public void AmphoneSpanOverloadsShouldNotAllocate() {
            Span<char> code = stackalloc char[Amphone.DefaultMaxLength];
            Amphone.Encode("christopher", code);
            Amphone.Match("stephen", "steven");
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) {
                Amphone.Encode("christopher", code);
                Amphone.Match("stephen", "steven");
            }
            Assert.AreEqual(before, GC.GetAllocatedBytesForCurrentThread());
        }

        [TestMethod]
        public void AmphoneShouldMatchExpectedSampleCodes() {
            string path = Path.Combine(TestHelper.FindTestProjectFolder(), "NameData", "amphone_expected.txt");
            Assert.IsTrue(File.Exists(path), $"Missing expected-codes file: {path}");
            var expected = new Dictionary<string, (string Code, string FullCode)>(StringComparer.Ordinal);
            foreach (string line in File.ReadLines(path)) {
                if (line.Length == 0) continue;
                string[] parts = line.Split('\t');
                Assert.AreEqual(3, parts.Length, $"Invalid line in {path}: \"{line}\"");
                Assert.IsTrue(expected.TryAdd(parts[0], (parts[1], parts[2])), $"Duplicate word \"{parts[0]}\" in {path}");
            }

            List<string> sampleWords = SampleNameWords();
            foreach (string word in sampleWords) {
                Assert.IsTrue(expected.ContainsKey(word), $"Missing sample word \"{word}\" in {path}");
            }
            Assert.AreEqual(sampleWords.Count, expected.Count, $"Expected {sampleWords.Count} sample words in {path}, found {expected.Count}");

            foreach (var (word, (expectedCode, expectedFullCode)) in expected) {
                Assert.AreEqual(expectedCode, Amphone.Encode(word), $"Default code mismatch for \"{word}\"");
                Assert.AreEqual(expectedFullCode, Amphone.Encode(word, int.MaxValue), $"Full code mismatch for \"{word}\"");
            }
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
