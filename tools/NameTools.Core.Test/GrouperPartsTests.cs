// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    // The classes the Grouper's view model is made of, on small files of their own.
    [TestClass]
    public sealed class GrouperPartsTests {
        private string _dir = "";
        private WordCounts _counts = WordCounts.Empty;
        private Groupings _groupings = null!;

        [TestInitialize]
        public void Initialize() {
            _dir = Path.Combine(Path.GetTempPath(), $"grouperparts-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_dir);
            string countsPath = Path.Combine(_dir, "counts.csv");
            File.WriteAllText(countsPath, "word,given,family\nsteven,900,100\nstefan,50,10\nmike,40,0\nzed,0,0\n");
            _counts = WordCounts.Load(countsPath);
            string groupsPath = Path.Combine(_dir, "groups.csv");
            File.WriteAllText(groupsPath, "main,simplified,similarity,reason,main_example,example,note\r\n"
                + $"{Key("stefan")},{Key("steven")},0.95,Spelling,stefan,steven,\r\n"
                + $"{Key("stefan")},{Key("mike")},0.80,Nickname,stefan,mike,a note\r\n");
            _groupings = Groupings.Open(groupsPath);
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_dir, recursive: true);

        private static string Key(string word) => Transform.SimplifiedWord(word)!;

        [TestMethod]
        public void CanonicalWordNeedsACount() {
            Assert.AreEqual("steven", _counts.GetCanonicalWord(Key("steven"))!.Word);
            Assert.IsNull(_counts.GetCanonicalWord(Key("zed")), "its only word has a count of 0");
            Assert.IsNull(_counts.GetCanonicalWord(""));
            Assert.IsNull(_counts.GetCanonicalWord("nosuchkey"));
        }

        [TestMethod]
        public void NameForPrefersAnExampleWithTheKeyThenTheMostPopularWordThenTheKey() {
            string key = Key("steven");
            Assert.AreEqual("steven", _counts.NameFor(key, "steven"));
            Assert.AreEqual("steven", _counts.NameFor(key, "mike"), "an example with another key is not used");
            Assert.AreEqual("steven", _counts.NameFor(key, ""));
            Assert.AreEqual("nosuchkey", _counts.NameFor("nosuchkey", ""));
        }

        [TestMethod]
        public void SpellingMembersLeavesOutOtherReasons() =>
            CollectionAssert.AreEqual(new[] { Key("steven") }, _groupings.SpellingMembers(Key("stefan")).ToArray());

        [TestMethod]
        public void LinesListTheBucketThenEachGroup() {
            var lines = new GroupingLines(_counts, _groupings);
            var primary = lines.ForPrimary("Stefan", "steven").Select(l => l.Text.Trim()).ToList();
            Assert.AreEqual($"{Key("stefan")}  (60 total: 50 given, 10 family)", primary[0]);
            Assert.AreEqual("stefan  (60 | g: 50, f: 10)", primary[1]);
            Assert.IsTrue(primary.Contains($"{Key("mike")}  (Nickname, 0.80, ex=mike, 40 (40g / 0f)) — a note"), string.Join("|", primary));
            Assert.IsTrue(primary.Contains($"{Key("mike")} ↔ {Key("steven")} = 0.76  (0.80 × 0.95)"), string.Join("|", primary));
            Assert.AreEqual(2, lines.ForSecondary("steven").Count);
            Assert.AreEqual(new NamePick("stefan", "mike"), lines.MemberOf(Key("mike")).Single().Pick);
            Assert.AreEqual(0, lines.ForPrimary("", "steven").Count);
            Assert.AreEqual(0, lines.MemberOf("").Count);
            Assert.AreEqual(0, new GroupingLines(_counts, null).MemberOf(Key("mike")).Count);
        }

        [TestMethod]
        public void AdvisorComparesPopulations() {
            var advisor = new GroupingAdvisor(_counts, _groupings);
            Assert.AreEqual("steven has the highest population in the group: 1,000, vs 60 for stefan.", advisor.PopulationNote(Key("stefan"))!.Text);
            Assert.IsNull(advisor.PopulationNote(Key("steven")));
            StringAssert.Contains(advisor.SwitchQuestion(Key("stefan"), Key("mike")), "This makes a lower-population name the primary:");
            StringAssert.EndsWith(advisor.SwitchQuestion(Key("stefan"), Key("steven")), "will move from " + Key("stefan") + " to " + Key("steven") + ".");
        }

        [TestMethod]
        public void AdvisorChecksANewPairWithOrWithoutGroupings() {
            foreach (var advisor in new[] { new GroupingAdvisor(_counts, _groupings), new GroupingAdvisor(_counts, null) }) {
                Assert.AreEqual(StatusKind.Error, advisor.CheckNewPair("mike", "mike", GroupingReason.Spelling).Kind);
                var popular = advisor.CheckNewPair(Key("zed"), Key("steven"), GroupingReason.Spelling);
                Assert.AreEqual(StatusKind.Warning, popular.Kind);
                StringAssert.Contains(popular.Text, "steven (1,000) is more popular");
                Assert.AreEqual(StatusMessage.None, advisor.CheckNewPair(Key("zed"), Key("steven"), GroupingReason.Nickname));
                Assert.AreEqual(StatusMessage.None, advisor.CheckNewPair("", "", GroupingReason.Spelling));
            }
            Assert.ThrowsExactly<InvalidOperationException>(() => new GroupingAdvisor(_counts, null).SwitchQuestion("a", "b"));
        }

        [TestMethod]
        public async Task IngesterReplacesARowOnlyIfTheUserAgrees() {
            var dialogs = new FakeDialogs { ConfirmResult = false };
            var ingester = new NewMappingsIngester(dialogs);
            Assert.IsNull(await ingester.IngestAsync(_groupings), "no new-mappings file");

            string newPath = NewMappingsFile.PathFor(_groupings.FilePath);
            string change = $"main,simplified,similarity,reason\r\n{Key("stefan")},{Key("mike")},0.70,Nickname\r\n";
            File.WriteAllText(newPath, change);
            var kept = await ingester.IngestAsync(_groupings);
            Assert.AreEqual(StatusKind.Success, kept!.Kind, kept.Text);
            StringAssert.Contains(kept.Text, "1 not applied (existing kept)");
            Assert.AreEqual(0.80m, _groupings.Find(Key("stefan"), Key("mike"))!.Similarity);
            Assert.IsFalse(File.Exists(newPath), "renamed to .bak");

            File.WriteAllText(newPath, change);
            dialogs.ConfirmResult = true;
            StringAssert.Contains((await ingester.IngestAsync(_groupings))!.Text, "1 replaced");
            Assert.AreEqual(0.70m, _groupings.Find(Key("stefan"), Key("mike"))!.Similarity);
        }
    }
}
