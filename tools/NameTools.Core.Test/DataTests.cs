// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    [TestClass]
    public sealed class CsvCodecTests {
        [TestMethod]
        public void ParseTracksLineNumbersAndRawTextAcrossQuotedLineBreaks() {
            var records = CsvCodec.Parse("a,b\r\n\"x\r\ny\",\"q\"\"q\"\r\n\r\nlast,1");
            Assert.AreEqual(3, records.Count);
            CollectionAssert.AreEqual(new[] { "x\r\ny", "q\"q" }, records[1].Fields.ToArray());
            Assert.AreEqual(2, records[1].LineNumber);
            Assert.AreEqual("\"x\r\ny\",\"q\"\"q\"", records[1].RawText);
            Assert.AreEqual(5, records[2].LineNumber);
            Assert.AreEqual("last,1", records[2].RawText);
        }

        [TestMethod]
        public void WriteThenReadRoundTripsWithCrlfAndNoBom() {
            string path = Path.GetTempFileName();
            try {
                CsvCodec.WriteFile(path, [["h1", "h2"], ["a,b", "say \"hi\""]]);
                Assert.AreEqual("h1,h2\r\n\"a,b\",\"say \"\"hi\"\"\"\r\n", Encoding.UTF8.GetString(File.ReadAllBytes(path)));
                CollectionAssert.AreEqual(new[] { "a,b", "say \"hi\"" }, CsvCodec.ReadFile(path)[1].Fields.ToArray());
            } finally {
                File.Delete(path);
            }
        }

        // Earlier versions wrote a BOM, and Excel can too. It must not become part of the first column's name.
        [TestMethod]
        public void ReadSkipsABom() {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "h1,h2\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                Assert.AreEqual((byte)0xEF, File.ReadAllBytes(path)[0], "The test file has a BOM.");
                CollectionAssert.AreEqual(new[] { "h1", "h2" }, CsvCodec.ReadFile(path)[0].Fields.ToArray());
            } finally {
                File.Delete(path);
            }
        }
    }

    [TestClass]
    public sealed class GroupingsFileTests {
        private const string Header = "main,simplified,similarity,reason,main_example,example,note,bucket_people,bucket_words";

        [TestMethod]
        public void ReadsByColumnNameIgnoringExtraColumns() {
            var rows = GroupingsFile.Parse(CsvCodec.Parse(
                "note,reason,similarity,simplified,main\r\nhi,nickname,0.9,mike,michel\r\n"));
            Assert.AreEqual(new GroupingRow("michel", "mike", 0.90m, GroupingReason.Nickname, "", "", "hi"), rows.Single());
        }

        [TestMethod]
        public void AStrengthColumnIsReadAsSimilarityAndWrittenWithTheNewName() {
            string path = Path.Combine(Path.GetTempPath(), $"groupings-{Guid.NewGuid():N}.csv");
            try {
                File.WriteAllText(path, "main,simplified,strength,reason\r\nmichel,mike,0.90,Nickname\r\n");
                var rows = GroupingsFile.Read(path);
                Assert.AreEqual(0.90m, rows.Single().Similarity);
                GroupingsFile.Write(path, rows);
                Assert.AreEqual("main,simplified,similarity,reason,main_example,example,note,reviewed", File.ReadLines(path).First());
                CollectionAssert.AreEqual(rows, GroupingsFile.Read(path));
            } finally {
                File.Delete(path);
                File.Delete(path + ".bak");
            }
        }

        [TestMethod]
        public void ReportsEveryInvalidRowWithLineNumberAndRawText() {
            var ex = Assert.ThrowsException<GroupingsFileException>(() => GroupingsFile.Parse(CsvCodec.Parse(
                Header + "\r\n"
                + "michel,mike,0.90,Nickname,michael,mike,,1,x\r\n"
                + "jon,jon,0.90,Nickname,,,,,\r\n"
                + "jon,jak,1.5,Nickname,,,,,\r\n"
                + "jon,jak,0.855,Kin,,,,,\r\n"
                + "michel,mike,0.80,Spelling,,,,,\r\n"
                + ",mik,0.80,Spelling,,,,,\r\n")));
            CollectionAssert.AreEqual(new[] { 3, 4, 5, 6, 7 }, ex.RowErrors.Select(e => e.LineNumber).ToArray());
            StringAssert.Contains(ex.RowErrors[0].Error, "are the same");
            StringAssert.Contains(ex.RowErrors[1].Error, "similarity '1.5'");
            StringAssert.Contains(ex.RowErrors[2].Error, "similarity '0.855'");
            StringAssert.Contains(ex.RowErrors[2].Error, "reason 'Kin'");
            StringAssert.Contains(ex.RowErrors[3].Error, "Line 2 already groups mike to michel");
            StringAssert.Contains(ex.RowErrors[4].Error, "main key is empty");
            Assert.AreEqual(",mik,0.80,Spelling,,,,,", ex.RowErrors[4].RawText);
        }

        [TestMethod]
        public void MissingRequiredColumnIsAFileError() {
            var ex = Assert.ThrowsException<GroupingsFileException>(() =>
                GroupingsFile.Parse(CsvCodec.Parse("main,simplified\r\na,b\r\n")));
            Assert.AreEqual(0, ex.RowErrors.Count);
            StringAssert.Contains(ex.Message, "'similarity', 'reason'");
        }

        [TestMethod]
        public void TheToolsDataCopyIsValid() {
            string path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Data", GroupingsFile.DefaultFileName);
            Assert.IsTrue(GroupingsFile.Read(path).Count > 100);
        }
    }

    [TestClass]
    public sealed class GroupingsTests {
        private string _path = "";

        [TestInitialize]
        public void Initialize() {
            _path = Path.Combine(Path.GetTempPath(), $"groupings-{Guid.NewGuid():N}.csv");
            File.WriteAllText(_path,
                "﻿main,simplified,similarity,reason,main_example,example,note,bucket_people\r\n"
                + "jon,jony,0.80,Nickname,john,johnny,,5\r\n"
                + "michel,mike,0.90,Nickname,michael,mike,,7\r\n"
                + "jon,jak,0.70,Nickname,john,jack,\"often, alone\",9\r\n");
        }

        [TestCleanup]
        public void Cleanup() {
            foreach (string file in new[] { _path, _path + ".bak", _path + ".tmp" }) File.Delete(file);
        }

        [TestMethod]
        public void AddInsertsAfterLastRowWithSameMainAndSavesWithBackup() {
            var groupings = Groupings.Open(_path);
            groupings.Add(new GroupingRow("michel", "miky", 0.75m, GroupingReason.Nickname, "michael", "mickey", ""));
            string afterFirstAdd = File.ReadAllText(_path);
            groupings.Add(new GroupingRow("ann", "any", 0.85m, GroupingReason.Nickname, "ann", "annie", ""));

            Assert.AreEqual(afterFirstAdd, File.ReadAllText(_path + ".bak"));
            string[] lines = File.ReadAllLines(_path);
            CollectionAssert.AreEqual(new[] {
                "main,simplified,similarity,reason,main_example,example,note,reviewed",
                "jon,jony,0.80,Nickname,john,johnny,,",
                "michel,mike,0.90,Nickname,michael,mike,,",
                "michel,miky,0.75,Nickname,michael,mickey,,",
                "jon,jak,0.70,Nickname,john,jack,\"often, alone\",",
                "ann,any,0.85,Nickname,ann,annie,,",
            }, lines);
            CollectionAssert.AreEqual(Groupings.Open(_path).Rows.ToArray(), groupings.Rows.ToArray());
        }

        [TestMethod]
        public void FirstSaveBacksUpTheOriginalFile() {
            string original = File.ReadAllText(_path);
            Groupings.Open(_path).Delete(new GroupingRow("jon", "jak", 0.70m, GroupingReason.Nickname, "", "", ""));
            Assert.AreEqual(original, File.ReadAllText(_path + ".bak"));
            Assert.AreEqual(2, Groupings.Open(_path).Rows.Count);
        }

        [TestMethod]
        public void UpdateReplacesTheRowWithTheSameKeys() {
            var groupings = Groupings.Open(_path);
            groupings.Update(groupings.Rows[0] with { Similarity = 0.95m, Reason = GroupingReason.Spelling });
            var reread = Groupings.Open(_path).Rows[0];
            Assert.AreEqual(0.95m, reread.Similarity);
            Assert.AreEqual(GroupingReason.Spelling, reread.Reason);
        }

        [TestMethod]
        public void FailedSaveUndoesTheEdit() {
            var groupings = Groupings.Open(_path);
            var before = groupings.Rows.ToArray();
            using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None)) {
                Assert.ThrowsException<IOException>(() =>
                    groupings.Add(new GroupingRow("jon", "jo", 0.85m, GroupingReason.Nickname, "", "", "")));
                Assert.ThrowsException<IOException>(() => groupings.Delete(before[1]));
                Assert.ThrowsException<IOException>(() => groupings.Update(before[0] with { Note = "x" }));
            }
            CollectionAssert.AreEqual(before, groupings.Rows.ToArray());
        }

        [TestMethod]
        public void TheReviewDateIsWrittenAndReadBack() {
            var groupings = Groupings.Open(_path);
            Assert.IsNull(groupings.Rows[0].Reviewed, "a file without the column has no review dates");
            groupings.Update(groupings.Rows[0] with { Reviewed = new DateOnly(2026, 12, 10) });
            StringAssert.Contains(File.ReadAllText(_path), "jon,jony,0.80,Nickname,john,johnny,,2026-12-10\r\n");
            Assert.AreEqual(new DateOnly(2026, 12, 10), Groupings.Open(_path).Rows[0].Reviewed);
            Assert.IsNull(Groupings.Open(_path).Rows[1].Reviewed);

            File.WriteAllText(_path, "main,simplified,similarity,reason,reviewed\r\njon,jony,0.80,Nickname,12/10/2026\r\n");
            var error = Assert.ThrowsException<GroupingsFileException>(() => Groupings.Open(_path)).RowErrors.Single();
            StringAssert.Contains(error.Error, "reviewed date '12/10/2026'");
        }

        [TestMethod]
        public void PlanIngestSortsRowsIntoAddedUnchangedAndConflicts() {
            var groupings = Groupings.Open(_path);
            groupings.Update(groupings.Rows[1] with { Reviewed = new DateOnly(2026, 12, 1) });
            var plan = groupings.PlanIngest([
                new GroupingRow("ann", "any", 0.85m, GroupingReason.Nickname, "ann", "annie", "", new DateOnly(2026, 1, 1)),
                new GroupingRow("michel", "mike", 0.90m, GroupingReason.Nickname, "michael", "mike", ""),
                new GroupingRow("jon", "jony", 0.85m, GroupingReason.Nickname, "john", "johnny", ""),
            ]);
            Assert.AreEqual("any", plan.Added.Single().Simplified);
            Assert.IsNull(plan.Added.Single().Reviewed, "incoming review dates are ignored");
            Assert.AreEqual("mike", plan.Unchanged.Single().Simplified, "the same content, review date aside");
            var conflict = plan.Conflicts.Single();
            Assert.AreEqual(0.80m, conflict.Existing.Similarity);
            Assert.AreEqual(0.85m, conflict.Incoming.Similarity);
        }

        [TestMethod]
        public void MergeAddsAndReplacesInOneSave() {
            var groupings = Groupings.Open(_path);
            groupings.Update(groupings.Rows[0] with { Reviewed = new DateOnly(2026, 12, 1) });
            groupings.Merge(
                [new GroupingRow("jon", "jo", 0.85m, GroupingReason.Nickname, "john", "jo", ""),
                 new GroupingRow("ann", "any", 0.85m, GroupingReason.Nickname, "ann", "annie", "")],
                [new GroupingRow("jon", "jony", 0.75m, GroupingReason.Nickname, "john", "johnny", "")]);
            var rows = Groupings.Open(_path).Rows;
            CollectionAssert.AreEqual(new[] { "jony", "mike", "jak", "jo", "any" }, rows.Select(r => r.Simplified).ToArray(),
                "new rows go after the last row with the same main key, replaced rows stay in place");
            Assert.AreEqual(0.75m, rows[0].Similarity);
            Assert.IsNull(rows[0].Reviewed, "a replaced row needs review again");

            string before = File.ReadAllText(_path);
            Assert.ThrowsException<ArgumentException>(() => groupings.Merge(
                [new GroupingRow("ann", "any", 0.85m, GroupingReason.Nickname, "", "", "")], []));
            Assert.ThrowsException<ArgumentException>(() => groupings.Merge(
                [], [new GroupingRow("zed", "zee", 0.85m, GroupingReason.Nickname, "", "", "")]));
            var dupEx = Assert.ThrowsException<ArgumentException>(() => groupings.Merge(
                [new GroupingRow("jon", "jony2", 0.85m, GroupingReason.Nickname, "", "", ""),
                 new GroupingRow("jon", "jony2", 0.80m, GroupingReason.Spelling, "", "", "")], []));
            StringAssert.StartsWith(dupEx.Message, "jony2 → jon is listed twice.");
            Assert.AreEqual(before, File.ReadAllText(_path));
            Assert.AreEqual(5, groupings.Rows.Count);
        }

        [TestMethod]
        public void TheNewMappingsFileSitsBesideTheGroupingsFile() {
            string newPath = NewMappingsFile.PathFor(_path);
            Assert.AreEqual(Path.Combine(Path.GetDirectoryName(_path)!, Path.GetFileNameWithoutExtension(_path) + ".new.csv"), newPath);
            Assert.AreEqual(Path.Combine("x", "namegroups.new.csv"), NewMappingsFile.PathFor(Path.Combine("x", "namegroups.csv")));
            try {
                Assert.IsFalse(NewMappingsFile.HasRows(newPath));
                File.WriteAllText(newPath, "main,simplified,similarity,reason\r\n\r\n");
                Assert.IsFalse(NewMappingsFile.HasRows(newPath), "a header alone is nothing to ingest");
                File.WriteAllText(newPath, "main,simplified,similarity,reason,reviewed\r\nann,any,0.85,Nickname,2026-01-01\r\n");
                Assert.IsTrue(NewMappingsFile.HasRows(newPath));
                Assert.IsNull(NewMappingsFile.Read(newPath).Single().Reviewed);
                NewMappingsFile.MarkIngested(newPath);
                Assert.IsFalse(File.Exists(newPath));
                Assert.IsTrue(File.Exists(newPath + ".bak"));
            } finally {
                File.Delete(newPath);
                File.Delete(newPath + ".bak");
            }
        }

        [TestMethod]
        public void RejectsDuplicatesSameKeysAndBadSimilarities() {
            var groupings = Groupings.Open(_path);
            Assert.ThrowsException<ArgumentException>(() =>
                groupings.Add(new GroupingRow("jon", "jony", 0.80m, GroupingReason.Nickname, "", "", "")));
            Assert.ThrowsException<ArgumentException>(() =>
                groupings.Add(new GroupingRow("jon", "jon", 0.80m, GroupingReason.Nickname, "", "", "")));
            Assert.ThrowsException<ArgumentException>(() =>
                groupings.Add(new GroupingRow("jon", "jo", 0.805m, GroupingReason.Nickname, "", "", "")));
            Assert.ThrowsException<ArgumentException>(() =>
                groupings.Add(new GroupingRow("jon", "jo", 0m, GroupingReason.Nickname, "", "", "")));
            Assert.AreEqual(3, groupings.Rows.Count);
        }

        [TestMethod]
        public void TryParseReasonRejectsNumericAndCompoundNames() {
            Assert.IsTrue(GroupingRow.TryParseReason("spelling", out var spelling));
            Assert.AreEqual(GroupingReason.Spelling, spelling);
            Assert.IsTrue(GroupingRow.TryParseReason(" Nickname ", out var nickname));
            Assert.AreEqual(GroupingReason.Nickname, nickname);
            foreach (string bad in new[] { "", "0", "+0", "-0", "Spelling,Spelling", "1" }) {
                Assert.IsFalse(GroupingRow.TryParseReason(bad, out _), bad);
            }
        }
    }

    [TestClass]
    public sealed class DataFolderTests {
        [TestMethod]
        public void FindsTheNearestDataFolderAboveTheStartThatHoldsAFile() {
            string root = Path.Combine(Path.GetTempPath(), $"datafolder-{Guid.NewGuid():N}");
            try {
                string build = Path.Combine(root, "App", "bin", "Debug", "net10.0");
                Directory.CreateDirectory(build);
                Directory.CreateDirectory(Path.Combine(root, "App", "Data"));   // a Data folder without the file is skipped
                Directory.CreateDirectory(Path.Combine(root, "Data"));
                File.WriteAllText(Path.Combine(root, "Data", "counts.csv"), "");
                Assert.AreEqual(Path.Combine(root, "Data"), DataFolder.FindFolder(build, "other.csv", "counts.csv"));
                Assert.IsNull(DataFolder.FindFolder(build, "missing.csv"));
            } finally {
                Directory.Delete(root, recursive: true);
            }
        }

        [TestMethod]
        public void TheBuildFindsTheSharedWordCountsRatherThanACopy() {
            string? path = WordCounts.FindDefaultPath();
            Assert.IsNotNull(path, "The repository's Data folder should be above the test's build folder.");
            string expected = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Data", WordCounts.DefaultFileName));
            Assert.AreEqual(expected, path);
        }
    }

    [TestClass]
    public sealed class WordCountsTests {
        private static readonly Lazy<WordCounts> Counts = new(() => WordCounts.Load(TestData.CensusPath));

        [TestMethod]
        public void MichelBucketTotalsMatchThePlan() {
            Assert.AreEqual(new BucketTotals(3_603_672, 66_212), Counts.Value.GetTotals("michel"));
            Assert.AreEqual("michael", Counts.Value.GetBucket("michel")[0].Word);
        }

        [TestMethod]
        public void GetKeyNormalizesTypedInput() {
            Assert.AreEqual("michel", Counts.Value.GetKey("  Michaël "));
            Assert.AreEqual("", Counts.Value.GetKey("   "));
            Assert.AreEqual(Transform.SimplifiedWord("zzqxname"), Counts.Value.GetKey("Zzqxname"));
        }

        [TestMethod]
        public void BucketsAreSortedByPopularity() {
            var bucket = Counts.Value.GetBucket("jon");
            for (int i = 1; i < bucket.Count; i++) Assert.IsTrue(bucket[i - 1].Popularity >= bucket[i].Popularity);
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
