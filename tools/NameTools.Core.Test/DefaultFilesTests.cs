// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    [TestClass]
    public sealed class DefaultFilesTests {
        private string _root = "";
        private string _start = "";

        [TestInitialize]
        public void Initialize() {
            _root = Path.Combine(Path.GetTempPath(), $"defaults-{Guid.NewGuid():N}");
            _start = Path.Combine(_root, "App", "bin", "Debug");
            Directory.CreateDirectory(_start);
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_root, recursive: true);

        private void WriteConfig(string json) => File.WriteAllText(Path.Combine(_root, DefaultFiles.FileName), json);

        [TestMethod]
        public void ReadsPathsRelativeToTheFileWithCommentsAndTrailingCommas() {
            string absolute = Path.Combine(_root, "elsewhere", "groups.csv");
            WriteConfig($$"""
                // Defaults
                {
                  "wordCounts": "Data/counts.csv",   // relative
                  "Groupings": {{JsonSerializer.Serialize(absolute)}},
                  "Adjustments": "../adjust.csv",
                }
                """);
            var d = DefaultFiles.Load(_start);
            Assert.AreEqual(Path.Combine(_root, DefaultFiles.FileName), d.ConfigPath);
            Assert.IsNull(d.Problem);
            Assert.AreEqual(Path.Combine(_root, "Data", "counts.csv"), d.WordCounts);
            Assert.AreEqual(absolute, d.Groupings);
            Assert.AreEqual(Path.GetFullPath(Path.Combine(_root, "..", "adjust.csv")), d.Adjustments);
        }

        [TestMethod]
        public void AMissingOrEmptyEntryUsesTheBuiltInDefault() {
            WriteConfig("""{ "WordCounts": "", "Groupings": "g.csv" }""");
            var d = DefaultFiles.Load(_start);
            Assert.AreEqual(WordCounts.FindDefaultPath(), d.WordCounts);
            Assert.AreEqual(Path.Combine(_root, "g.csv"), d.Groupings);
            Assert.AreEqual(MatchAdjustments.FindDefaultPath(), d.Adjustments);
        }

        [TestMethod]
        public void AnUnreadableFileIsReportedAndTheBuiltInDefaultsAreUsed() {
            WriteConfig("""{ "WordCounts": "a.csv" """);
            var d = DefaultFiles.Load(_start);
            StringAssert.StartsWith(d.Problem, $"Could not read {Path.Combine(_root, DefaultFiles.FileName)}");
            Assert.AreEqual(WordCounts.FindDefaultPath(), d.WordCounts);
        }

        [TestMethod]
        public void TheRepositoryHasADefaultsFileNamingTheDataFiles() {
            var d = DefaultFiles.Load();
            Assert.IsNotNull(d.ConfigPath, "tools/NameTools.defaults.json should be above the test's build folder.");
            Assert.IsNull(d.Problem, d.Problem);
            string data = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(d.ConfigPath)!, "..", "Data"));
            Assert.AreEqual(Path.Combine(data, "NCnamewordcounts.csv"), d.WordCounts);
            Assert.AreEqual(Path.Combine(data, "namegroups.csv"), d.Groupings);
            Assert.AreEqual(Path.Combine(data, "matchadjustments.csv"), d.Adjustments);
            Assert.IsTrue(File.Exists(d.WordCounts) && File.Exists(d.Groupings));
        }

        [TestMethod]
        public void OnlyAFileOtherThanTheDefaultIsRemembered() {
            string def = Path.Combine(_root, "Data", "g.csv");
            Assert.AreEqual("", DefaultFiles.Remembered(def, def));
            Assert.AreEqual("", DefaultFiles.Remembered(Path.Combine(_root, "Data", ".", "g.csv"), def));
            Assert.AreEqual(Path.Combine(_root, "other.csv"), DefaultFiles.Remembered(Path.Combine(_root, "other.csv"), def));
            Assert.AreEqual(Path.Combine(_root, "other.csv"), DefaultFiles.Remembered(Path.Combine(_root, "other.csv"), null));
        }

        [TestMethod]
        public async Task TheVisualizerOpensTheDefaultsAndDoesNotRememberThem() {
            string data = Path.Combine(_root, "Data");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "groups.csv"),
                "main,simplified,similarity,reason,main_example,example,note\r\nmichel,mike,0.90,Nickname,michael,mike,\r\n");
            WriteConfig($$"""
                {
                  "WordCounts": {{JsonSerializer.Serialize(TestData.CensusPath)}},
                  "Groupings": "Data/groups.csv",
                  "Adjustments": "Data/adjust.csv"
                }
                """);
            string settingsPath = Path.Combine(_root, "settings.json");
            using (var vm = new VisualizerViewModel(new FakeDialogs(), settingsPath, DefaultFiles.Load(_start))) {
                await vm.InitializeAsync();
                Assert.AreEqual(StatusKind.Success, vm.StatusKind, vm.StatusText);
                Assert.AreEqual(Path.Combine(data, "groups.csv"), vm.GroupingsPath);
                Assert.AreEqual(Path.Combine(data, "adjust.csv"), vm.AdjustmentsPath);
                StringAssert.StartsWith(vm.StatusText, "Loaded 1 groupings and 195,209 words");
            }
            var saved = AppSettings.Load(settingsPath);
            Assert.AreEqual("", saved.GroupingsPath, "The default groupings file is not remembered as a choice.");
            Assert.AreEqual("", saved.WordCountsPath);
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
