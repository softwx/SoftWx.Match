// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    [TestClass]
    public sealed class WordCountsBuilderTests {
        [TestMethod]
        public void NormalizesStandardizesAndCountsEachWordOncePerPersonPerField() {
            var b = new WordCountsBuilder();
            b.Add("JAMES JAMES", "O'CONNELL");
            b.Add("ANA-LINN (NMN) JR", "DE LA CRUZ");
            b.Add("José", "Smith-Jones");
            Assert.AreEqual(((long)1, (long)0), b.GetCounts("james"), "A repeated word counts once.");
            Assert.AreEqual(((long)0, (long)1), b.GetCounts("oconnell"));
            Assert.AreEqual(((long)1, (long)0), b.GetCounts("ana"));
            Assert.AreEqual(((long)1, (long)0), b.GetCounts("linn"));
            Assert.AreEqual(((long)1, (long)0), b.GetCounts("jr"), "Suffixes are kept.");
            Assert.AreEqual(((long)0, (long)0), b.GetCounts("nmn"), "Placeholders are skipped.");
            Assert.AreEqual(1, b.PlaceholdersSkipped);
            Assert.AreEqual(((long)0, (long)1), b.GetCounts("dela"), "Two-word particle pairs are joined.");
            Assert.AreEqual(((long)0, (long)1), b.GetCounts("cruz"), "Particle roots stay separate.");
            Assert.AreEqual(((long)1, (long)0), b.GetCounts("jose"));
            Assert.AreEqual(((long)0, (long)1), b.GetCounts("smith"));
            Assert.AreEqual(((long)0, (long)1), b.GetCounts("jones"));
        }

        [TestMethod]
        public void CountsPeopleWithNoWords() {
            var b = new WordCountsBuilder();
            b.Add("", "SMITH");
            b.Add("NMN", "");
            b.Add("JOHN", "  ");
            Assert.AreEqual(3, b.People);
            Assert.AreEqual(2, b.NoGivenWords);
            Assert.AreEqual(2, b.NoFamilyWords);
        }

        [TestMethod]
        public void BuildFileFindsColumnsByNameAndWritesSortedLfOutput() {
            string dir = Path.Combine(Path.GetTempPath(), $"wcbuilder-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            try {
                string input = Path.Combine(dir, "names.csv"), output = Path.Combine(dir, "counts.csv");
                File.WriteAllText(input,
                    "id,FamilyNames,GivenNames\r\n"
                    + "1,BROWN,ANN\r\n"
                    + "2,\"ANN, JR\",BOB\r\n"
                    + "\r\n"
                    + "3,BROWN,BOB\r\n"
                    + "4,ZED,ANN\r\n");
                var summary = WordCountsBuilder.BuildFile(input, output);
                Assert.AreEqual(new WordCountsBuildSummary(4, 5, 5, 0, 0, 0), summary);
                // Most popular first (ann 3), then ties by word (bob and brown 2; jr and zed 1).
                Assert.AreEqual("word,given,family\nann,2,1\nbob,2,0\nbrown,0,2\njr,0,1\nzed,0,1\n", File.ReadAllText(output));
                Assert.AreEqual((byte)'w', File.ReadAllBytes(output)[0], "No BOM.");

                summary = WordCountsBuilder.BuildFile(input, output, minTotal: 2);
                Assert.AreEqual(3, summary.WordsWritten);
                Assert.AreEqual("word,given,family\nann,2,1\nbob,2,0\nbrown,0,2\n", File.ReadAllText(output));
            } finally {
                Directory.Delete(dir, recursive: true);
            }
        }

        [TestMethod]
        public void BuildFileRejectsAMissingColumnAndAShortRow() {
            string dir = Path.Combine(Path.GetTempPath(), $"wcbuilder-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            try {
                string input = Path.Combine(dir, "names.csv"), output = Path.Combine(dir, "counts.csv");
                File.WriteAllText(input, "givenNames,surname\r\nANN,BROWN\r\n");
                var ex = Assert.ThrowsExactly<InvalidDataException>(() => WordCountsBuilder.BuildFile(input, output));
                StringAssert.Contains(ex.Message, "no familyNames column");
                File.WriteAllText(input, "givenNames,familyNames\r\nANN\r\n");
                ex = Assert.ThrowsExactly<InvalidDataException>(() => WordCountsBuilder.BuildFile(input, output));
                StringAssert.StartsWith(ex.Message, "Line 2 has 1 fields");
            } finally {
                Directory.Delete(dir, recursive: true);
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
