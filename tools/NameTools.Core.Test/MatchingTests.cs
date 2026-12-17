// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    [TestClass]
    public sealed class NameGroupIndexTests {
        private static GroupingRow Row(string main, string member, decimal similarity) =>
            new(main, member, similarity, GroupingReason.Nickname, "", "", "");

        private static readonly NameGroupIndex Index = new([
            Row("wiliam", "bil", 0.90m), Row("wiliam", "wilaim", 0.95m), Row("wiliam", "wm", 0.75m),
            Row("robert", "bil", 0.50m),
        ]);

        [TestMethod]
        public void MainToMemberIsTheMembersSimilarity() {
            Assert.AreEqual(0.90, Index.Link("wiliam", "bil")!.Similarity, 1e-9);
            Assert.AreEqual(0.90, Index.Link("bil", "wiliam")!.Similarity, 1e-9);
        }

        [TestMethod]
        public void TwoMembersHaveTheProductOfTheirSimilarities() {
            var link = Index.Link("bil", "wilaim")!;
            Assert.AreEqual(0.855, link.Similarity, 1e-9);
            Assert.AreEqual("wilaim ↔ bil = 0.855 (0.95 × 0.90), both in wiliam", link.Description);
            Assert.AreEqual(0.7125, Index.Link("wm", "wilaim")!.Similarity, 1e-9);
            Assert.AreEqual(0.675, Index.Link("wm", "bil")!.Similarity, 1e-9);
        }

        [TestMethod]
        public void LinksAreNotChainedAndTheKeyItselfIsExcluded() {
            // bil is in robert's group too, but wiliam and robert are not linked through it.
            Assert.IsNull(Index.Link("wiliam", "robert"));
            Assert.IsNull(Index.Link("bil", "bil"));
            Assert.IsFalse(Index.LinksFrom("bil").ContainsKey("bil"));
        }

        [TestMethod]
        public void TheStrongestOfSeveralLinksWins() {
            var index = new NameGroupIndex([Row("a", "b", 0.60m), Row("a", "c", 0.90m), Row("c", "b", 0.80m)]);
            // b–c: product in a's group is 0.54; c heads a group with b at 0.80.
            Assert.AreEqual(0.80, index.Link("b", "c")!.Similarity, 1e-9);
        }

        [TestMethod]
        public void LinkReasonReflectsDirectAndMemberToMemberRules() {
            var index = new NameGroupIndex([
                new("wiliam", "wilaim", 0.95m, GroupingReason.Spelling, "", "", ""),
                new("wiliam", "wilam", 0.95m, GroupingReason.Spelling, "", "", ""),
                new("wiliam", "bil", 0.90m, GroupingReason.Nickname, "", "", ""),
                new("wiliam", "guilermo", 0.85m, GroupingReason.Cultural, "", "", ""),
                new("wiliam", "wm", 0.85m, GroupingReason.Abbreviation, "", "", ""),
            ]);
            Assert.AreEqual(GroupingReason.Spelling, index.Link("wiliam", "wilaim")!.Reason);
            Assert.AreEqual(GroupingReason.Nickname, index.Link("bil", "wiliam")!.Reason);
            Assert.AreEqual(GroupingReason.Spelling, index.Link("wilaim", "wilam")!.Reason, "same reason on both sides");
            Assert.AreEqual(GroupingReason.Nickname, index.Link("bil", "wilaim")!.Reason, "nickname + spelling -> nickname");
            Assert.AreEqual(GroupingReason.Cultural, index.Link("guilermo", "wilaim")!.Reason, "cultural + spelling -> cultural");
            Assert.AreEqual(GroupingReason.Abbreviation, index.Link("wm", "wilaim")!.Reason, "abbreviation + spelling -> abbreviation");
            Assert.IsNull(index.Link("bil", "guilermo")!.Reason, "mixed non-spelling reasons fall back to plain Name group");
            Assert.IsNull(index.Link("bil", "wm")!.Reason);
            Assert.AreEqual("Group-Nickname", MatchMethod.NameGroup.DisplayName(GroupingReason.Nickname));
            Assert.AreEqual("Group-Abbreviation", MatchMethod.NameGroup.DisplayName(GroupingReason.Abbreviation));
            Assert.AreEqual("Name group", MatchMethod.NameGroup.DisplayName(null));
        }
    }

    [TestClass]
    public sealed class MatchAdjustmentsTests {
        [TestMethod]
        public void DefaultsMatchTheSpec() {
            var adjustments = new MatchAdjustments();
            Assert.AreEqual(0.04, adjustments[MatchMethod.SimplifiedName]);
            Assert.AreEqual(0.05, adjustments[MatchMethod.NameGroup]);
            Assert.AreEqual(0.12, adjustments[MatchMethod.Bigram]);
            Assert.AreEqual(0.15, adjustments[MatchMethod.Damerau]);
            Assert.AreEqual(0.22, adjustments[MatchMethod.Amphone]);
            Assert.AreEqual(0.25, adjustments[MatchMethod.DoubleMetaphone]);
            Assert.AreEqual(0.12, adjustments[MatchMethod.SortedBigram]);
            Assert.AreEqual(0.15, adjustments[MatchMethod.Editex]);
            Assert.AreEqual(0.22, adjustments[MatchMethod.JaroWinkler]);
            CollectionAssert.AreEqual(new[] { MatchMethod.SimplifiedName, MatchMethod.NameGroup, MatchMethod.Bigram,
                MatchMethod.SortedBigram, MatchMethod.Editex, MatchMethod.Damerau, MatchMethod.JaroWinkler,
                MatchMethod.Amphone, MatchMethod.DoubleMetaphone },
                MatchAdjustments.Methods.ToArray());
        }

        [TestMethod]
        public void ShippedPenaltiesFileMatchesTheDefaults() {
            string? path = DataFolder.Find(MatchAdjustments.DefaultFileName);
            Assert.IsNotNull(path, "Data/matchadjustments.csv was not found.");
            const string Fix = "differs between Data/matchadjustments.csv and the defaults. Update MatchAdjustments and the table in tools/README.md to match the file, or restore the file.";
            var shipped = MatchAdjustments.Load(path);
            foreach (var method in MatchAdjustments.Methods) {
                Assert.AreEqual(MatchAdjustments.Default(method), shipped[method], $"{method} {Fix}");
            }
            for (int length = 1; length <= MatchAdjustments.MaxShortKeyLength; length++) {
                Assert.AreEqual(MatchAdjustments.DefaultShortKey(length), shipped.ShortKey(length), $"ShortKey{length} {Fix}");
            }
        }

        [TestMethod]
        public void SaveThenLoadRoundTrips() {
            string path = Path.GetTempFileName();
            try {
                var adjustments = new MatchAdjustments { [MatchMethod.Bigram] = 0.7 };
                adjustments.Save(path);
                Assert.AreEqual("method,penalty", File.ReadLines(path).First());
                var loaded = MatchAdjustments.Load(path);
                Assert.AreEqual(0.7, loaded[MatchMethod.Bigram]);
                Assert.AreEqual(0.15, loaded[MatchMethod.Damerau]);
                Assert.IsFalse(loaded.ConvertedFromMultipliers);

                adjustments[MatchMethod.Bigram] = 0.25;
                adjustments.Save(path);
                Assert.IsTrue(File.Exists(path + ".bak"));
                Assert.AreEqual(0.7, MatchAdjustments.Load(path + ".bak")[MatchMethod.Bigram]);
                Assert.AreEqual(0.25, MatchAdjustments.Load(path)[MatchMethod.Bigram]);
            } finally {
                File.Delete(path);
                File.Delete(path + ".bak");
            }
        }

        [TestMethod]
        public void ShortKeyPenaltiesHaveDefaultsAndRoundTrip() {
            var adjustments = new MatchAdjustments();
            Assert.AreEqual(0.20, adjustments.ShortKey(1));
            Assert.AreEqual(0.10, adjustments.ShortKey(2));
            Assert.AreEqual(0.05, adjustments.ShortKey(3));
            Assert.AreEqual(0, adjustments.ShortKey(4));
            Assert.AreEqual(0, adjustments.ShortKey(0));
            Assert.AreEqual(0.10, adjustments.ShortKey("al"));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => adjustments.SetShortKey(4, 0.1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => adjustments.SetShortKey(2, 1.5));
            string path = Path.GetTempFileName();
            try {
                adjustments.SetShortKey(2, 0.12);
                adjustments.Save(path);
                CollectionAssert.IsSubsetOf(new[] { "ShortKey1,0.20", "ShortKey2,0.12", "ShortKey3,0.05" }, File.ReadAllLines(path));
                Assert.AreEqual(0.12, MatchAdjustments.Load(path).ShortKey(2));
                File.WriteAllText(path, "method,penalty\r\nshortkey1,0.3\r\n");
                var loaded = MatchAdjustments.Load(path);
                Assert.AreEqual(0.3, loaded.ShortKey(1));
                Assert.AreEqual(0.10, loaded.ShortKey(2), "a missing row gets the default");
                File.WriteAllText(path, "method,penalty\r\nShortKey4,0.3\r\n");
                StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => MatchAdjustments.Load(path)).Message, "ShortKey3");
            } finally {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void AnOldMultiplierFileIsConvertedToPenalties() {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "method,adjustment\r\nNameGroup,1.00\r\nBigram,0.88\r\nDoubleMetaphone,0.75\r\n");
                var loaded = MatchAdjustments.Load(path);
                Assert.IsTrue(loaded.ConvertedFromMultipliers);
                Assert.AreEqual(0, loaded[MatchMethod.NameGroup]);
                Assert.AreEqual(0.12, loaded[MatchMethod.Bigram]);
                Assert.AreEqual(0.25, loaded[MatchMethod.DoubleMetaphone]);
                Assert.AreEqual(0.15, loaded[MatchMethod.Editex], "missing methods get the default penalty");
            } finally {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void APenaltyIsSubtractedAndNeverGoesBelowZero() {
            Assert.AreEqual(0.75, MatchAdjustments.Apply(0.9, 0.15), 1e-12);
            Assert.AreEqual(0.55, MatchAdjustments.Apply(0.7, 0.15), 1e-12);
            Assert.AreEqual(0, MatchAdjustments.Apply(0.1, 0.15));
            Assert.AreEqual(MatchAdjustments.Apply(1.0, 0.10), MatchAdjustments.Apply(0.95, 0.05), "no floating-point near-miss");
            Assert.AreEqual(0.85, new MethodSimilarity(MatchMethod.Bigram, 1.0, 0.15, "").Similarity, 1e-12);
        }

        [TestMethod]
        public void LoadReportsTheBadLine() {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "method,adjustment\r\nBigram,0.8\r\nDamerau,1.5\r\n");
                var ex = Assert.ThrowsExactly<InvalidDataException>(() => MatchAdjustments.Load(path));
                StringAssert.StartsWith(ex.Message, "Line 3:");
                File.WriteAllText(path, "method,adjustment\r\nSoundex,0.8\r\n");
                StringAssert.StartsWith(Assert.ThrowsExactly<InvalidDataException>(() => MatchAdjustments.Load(path)).Message, "Line 2:");
                foreach (string bad in new[] { "+0", "-0", "Bigram,Bigram", "Spelling,Spelling" }) {
                    File.WriteAllText(path, $"method,penalty\r\n\"{bad}\",0.2\r\n");
                    var badEx = Assert.ThrowsExactly<InvalidDataException>(() => MatchAdjustments.Load(path), bad);
                    StringAssert.Contains(badEx.Message, "is not one of");
                }
            } finally {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void OutOfRangeValuesAreRejected() {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MatchAdjustments()[MatchMethod.Bigram] = 1.01);
        }
    }

    [TestClass]
    public sealed class WordMatcherTests {
        private static readonly Lazy<WordCounts> Counts = new(() => WordCounts.Load(TestData.CensusPath));

        private static string Key(string word) => Transform.SimplifiedWord(word)!;

        private static WordMatcher Matcher(MatchAdjustments? adjustments = null) => new(Counts.Value,
            new NameGroupIndex([
                new GroupingRow(Key("william"), Key("bill"), 0.90m, GroupingReason.Nickname, "william", "bill", ""),
                new GroupingRow(Key("william"), Key("wm"), 0.75m, GroupingReason.Abbreviation, "william", "wm", ""),
            ]),
            adjustments ?? new MatchAdjustments());

        [TestMethod]
        public void ResultsAreRankedBySimilarityThenPopularityAndExcludeTheInput() {
            var result = Matcher().Search(" William ", 100);
            Assert.AreEqual("william", result.Input);
            Assert.AreEqual(100, result.Matches.Count);
            Assert.IsFalse(result.Matches.Any(m => m.Word.Word == "william"));
            for (int i = 1; i < result.Matches.Count; i++) {
                var (a, b) = (result.Matches[i - 1], result.Matches[i]);
                Assert.IsTrue(a.Similarity > b.Similarity || (a.Similarity == b.Similarity && a.Word.Popularity >= b.Word.Popularity));
            }
            // Over 100 words rank above bill's 0.80, so look further down.
            var bill = Matcher().Search("william", 1000).Matches.Single(m => m.Word.Word == "bill");
            Assert.AreEqual(MatchMethod.NameGroup, bill.Method);
            Assert.AreEqual(0.80, bill.Similarity, 1e-9, "0.90 − the default penalty of 0.05 − 0.05 for bill's 3-letter key bil");
        }

        [TestMethod]
        public void SameKeyIsPointNineSix() {
            var result = Matcher().Search("michael", 50);
            var michel = result.Matches.Single(m => m.Word.Word == "michel");
            Assert.AreEqual(MatchMethod.SimplifiedName, michel.Method);
            Assert.AreEqual(0.96, michel.Similarity, 1e-9);
        }

        [TestMethod]
        public void AShortKeyAddsItsPenaltyToASameKeyMatch() {
            Assert.AreEqual(2, Key("ann").Length);
            Assert.AreEqual(Key("ann"), Key("an"));
            // Only the simplified name method, so nothing else (Double Metaphone's 0.90) beats it.
            var matcher = new WordMatcher(Counts.Value, NameGroupIndex.Empty, new MatchAdjustments(),
                excluded: MatchAdjustments.Methods.Where(m => m != MatchMethod.SimplifiedName));
            var ana = matcher.Search("ann", 1000).Matches.Single(m => m.Word.Word == "an");
            Assert.AreEqual(MatchMethod.SimplifiedName, ana.Method);
            Assert.AreEqual(1.0 - 0.04 - 0.10, ana.Similarity, 1e-9);
            var detail = matcher.Explain("ann", ana.Word).Methods[(int)MatchMethod.SimplifiedName];
            Assert.AreEqual(ana.Similarity, detail.Similarity, 1e-12);
            StringAssert.Contains(detail.Explanation, $"Penalty 0.04 + {MatchAdjustments.Format(MatchAdjustments.DefaultShortKey(Key("ann").Length))} for the {Key("ann").Length}-letter key {Key("ann")}");
        }

        [TestMethod]
        public void ANameGroupLinkAddsThePenaltyOfEachShortKey() {
            var matcher = new WordMatcher(Counts.Value,
                new NameGroupIndex([new GroupingRow(Key("al"), Key("ed"), 0.80m, GroupingReason.Nickname, "al", "ed", "")]),
                new MatchAdjustments(), excluded: [MatchMethod.Bigram, MatchMethod.SortedBigram, MatchMethod.JaroWinkler,
                    MatchMethod.Damerau, MatchMethod.Editex, MatchMethod.DoubleMetaphone]);
            var ed = matcher.Search("al", 10_000).Matches.Single(m => m.Word.Word == "ed");
            Assert.AreEqual(MatchMethod.NameGroup, ed.Method);
            Assert.AreEqual(0.80 - 0.05 - 0.10 - 0.10, ed.Similarity, 1e-9, "two 2-letter keys each add 0.10");
            var group = matcher.Explain("al", ed.Word).Methods[(int)MatchMethod.NameGroup];
            Assert.AreEqual(0.25, group.Penalty, 1e-12);
            StringAssert.EndsWith(group.Explanation, "Penalty 0.05 + 0.10 for the 2-letter key al + 0.10 for the 2-letter key ed = 0.25.");
            // A key of 4 or more letters adds nothing.
            var william = Matcher().Explain("william", Counts.Value.Words.First(w => w.Word == "willem")).Methods[0];
            Assert.AreEqual(0.04, william.Penalty);
            Assert.IsFalse(william.Explanation.Contains("Penalty", StringComparison.Ordinal));
        }

        [TestMethod]
        public void SearchMatchesABruteForceSimilarityForAShortWord() {
            var matcher = Matcher();
            var result = matcher.Search("al", 60);
            var expected = Counts.Value.Words.Where(w => w.Word != "al")
                .Select(w => (Word: w, Similarity: matcher.Explain("al", w).Best!.Similarity))
                .OrderByDescending(x => x.Similarity).ThenByDescending(x => x.Word.Popularity)
                .Take(60).ToList();
            CollectionAssert.AreEqual(expected.Select(x => Math.Round(x.Similarity, 9)).ToArray(),
                result.Matches.Select(m => Math.Round(m.Similarity, 9)).ToArray());
        }

        [TestMethod]
        public void SearchMatchesABruteForceSimilarityOfEveryWord() {
            var adjustments = new MatchAdjustments { [MatchMethod.SimplifiedName] = 0.5, [MatchMethod.Bigram] = 0.95 };
            var matcher = Matcher(adjustments);
            var result = matcher.Search("katherine", 40);
            var expected = Counts.Value.Words.Where(w => w.Word != "katherine")
                .Select(w => (Word: w, Similarity: matcher.Explain("katherine", w).Best!.Similarity))
                .OrderByDescending(x => x.Similarity).ThenByDescending(x => x.Word.Popularity)
                .Take(40).ToList();
            CollectionAssert.AreEqual(expected.Select(x => Math.Round(x.Similarity, 9)).ToArray(),
                result.Matches.Select(m => Math.Round(m.Similarity, 9)).ToArray());
        }

        [TestMethod]
        public void ExplainDescribesEveryMethod() {
            var detail = Matcher().Explain("Wilaim", Counts.Value.Words.First(w => w.Word == "bill"));
            Assert.AreEqual(9, detail.Methods.Count);
            var group = detail.Methods.Single(m => m.Method == MatchMethod.NameGroup);
            Assert.AreEqual(0, group.RawSimilarity);
            var bigram = detail.Methods.Single(m => m.Method == MatchMethod.Bigram);
            Assert.AreEqual(Similarity.BigramDice("wilaim", "bill"), bigram.RawSimilarity, 1e-9);
            StringAssert.Contains(bigram.Explanation, "(il)");
            var damerau = detail.Methods.Single(m => m.Method == MatchMethod.Damerau);
            StringAssert.StartsWith(damerau.Explanation, $"{"wilaim".DamerauOSA("bill")} edits over 6 letters");
            var phonetic = detail.Methods.Single(m => m.Method == MatchMethod.DoubleMetaphone);
            Assert.AreEqual(0, phonetic.RawSimilarity);
            Assert.AreEqual("wilaim: ALM, alternate FLM; bill: PL. No codes are equal. Codes are up to 6 long.", phonetic.Explanation);
            var jaro = detail.Methods.Single(m => m.Method == MatchMethod.JaroWinkler);
            Assert.AreEqual(Similarity.JaroWinkler("wilaim", "bill"), jaro.RawSimilarity, 1e-9);
            Assert.AreEqual(0.22, jaro.Penalty);
        }

        [TestMethod]
        public void AmphoneMatchesEqualCodesAndShowsThem() {
            var matcher = Matcher();
            var smyth = Counts.Value.Words.First(w => w.Word == "smyth");
            var same = matcher.Explain("smith", smyth).Methods.Single(m => m.Method == MatchMethod.Amphone);
            Assert.AreEqual(1.0, same.RawSimilarity);
            Assert.AreEqual(0.22, same.Penalty);
            Assert.AreEqual("smith: SMTE; smyth: SMTE. The codes are equal. Codes are up to 5 long.", same.Explanation);
            var other = matcher.Explain("jane", smyth).Methods.Single(m => m.Method == MatchMethod.Amphone);
            Assert.AreEqual(0, other.RawSimilarity);
            Assert.AreEqual("jane: JNA; smyth: SMTE. The codes are not equal. Codes are up to 5 long.", other.Explanation);
            // With every other method off, a search lists exactly the words the library matches.
            var adjustments = new MatchAdjustments();
            foreach (var m in MatchAdjustments.Methods) adjustments[m] = m == MatchMethod.Amphone ? 0.3 : 1;
            var matches = Matcher(adjustments).Search("smith", 5000).Matches;
            Assert.IsTrue(matches.All(m => m.Method == MatchMethod.Amphone && m.Similarity == 0.7));
            CollectionAssert.AreEquivalent(
                Counts.Value.Words.Where(w => w.Word != "smith" && Amphone.Match("smith", w.Word)).Select(w => w.Word).ToArray(),
                matches.Select(m => m.Word.Word).ToArray());
        }

        [TestMethod]
        public void DoubleMetaphoneRatesEachLevelAndShowsTheCodes() {
            var matcher = Matcher();
            var schmidt = Counts.Value.Words.First(w => w.Word == "schmidt");
            var normal = matcher.Explain("smith", schmidt).Methods.Single(m => m.Method == MatchMethod.DoubleMetaphone);
            Assert.AreEqual(0.9, normal.RawSimilarity);
            Assert.AreEqual(0.25, normal.Penalty);
            Assert.AreEqual("smith: SM0, alternate XMT; schmidt: XMT, alternate SMT. A primary code equals the other's alternate: normal = 0.9. Codes are up to 6 long.",
                normal.Explanation);
            var kathryn = Counts.Value.Words.First(w => w.Word == "kathryn");
            var strong = matcher.Explain("catherine", kathryn).Methods.Single(m => m.Method == MatchMethod.DoubleMetaphone);
            Assert.AreEqual(1.0, strong.RawSimilarity);
            StringAssert.Contains(strong.Explanation, "strong = 1.0");
            Assert.AreEqual(0.8, PhoneticCodes.RawSimilarity(DoubleMetaphoneMatch.Minimal));
            Assert.AreEqual(0, PhoneticCodes.RawSimilarity(DoubleMetaphoneMatch.None));
        }

        [TestMethod]
        public void EditexRatesSoundAlikesAndExplainsTheCost() {
            var smyth = Counts.Value.Words.First(w => w.Word == "smyth");
            var detail = Matcher().Explain("smith", smyth);
            var editex = detail.Methods.Single(m => m.Method == MatchMethod.Editex);
            Assert.AreEqual(Similarity.Editex("smith", "smyth"), editex.RawSimilarity, 1e-12);
            Assert.AreEqual(0.9, editex.RawSimilarity, 1e-12);
            Assert.AreEqual(0.15, editex.Penalty);
            StringAssert.StartsWith(editex.Explanation, "Cost 1 ");
            StringAssert.EndsWith(editex.Explanation, "over 5 letters: 1 − 1/(2 × 5) = 0.9.");
            // The library counts a run of the same letter once in the length it divides by.
            var allen = Matcher().Explain("allan", Counts.Value.Words.First(w => w.Word == "allen"))
                .Methods.Single(m => m.Method == MatchMethod.Editex);
            int cost = "allan".Editex("allen");
            Assert.AreEqual(1 - cost / 8.0, allen.RawSimilarity, 1e-12);
            StringAssert.Contains(allen.Explanation, $"over 4 letters (a repeated letter counted once): 1 − {cost}/(2 × 4) = ");
            // Ranked by Editex alone, words differing only in doubled letters get 1 − the penalty.
            var adjustments = new MatchAdjustments();
            foreach (var m in MatchAdjustments.Methods) adjustments[m] = m == MatchMethod.Editex ? 0.15 : 1;
            var matches = Matcher(adjustments).Search("allan", 50).Matches;
            Assert.IsTrue(matches.All(m => m.Method == MatchMethod.Editex));
            Assert.AreEqual(0.85, matches.Single(m => m.Word.Word == "alan").Similarity, 1e-12);
        }

        [TestMethod]
        public void StoredCodesMatchTheLibraryAtEveryLength() {
            var words = Counts.Value.Words;
            var sample = Enumerable.Range(0, words.Count).Where(i => i % 997 == 0 || i < 150).ToList();
            foreach (int length in new[] { 1, 4, 6, PhoneticCodes.MaxCodeLength }) {
                var codes = PhoneticCodes.Create(Counts.Value, length, length);
                Assert.AreEqual(length, codes.CodeLength);
                Assert.AreEqual(length, codes.AmphoneLength);
                foreach (int a in sample) {
                    var doubleMetaphone = codes.DoubleMetaphoneCodes(a);
                    string amphone = codes.AmphoneCode(a);
                    foreach (int b in sample) {
                        Assert.AreEqual(Amphone.Match(words[a].Word, words[b].Word, length), amphone.Length > 0 && amphone == codes.AmphoneCode(b),
                            $"Amphone {words[a].Word} / {words[b].Word} at length {length}");
                        Assert.AreEqual(DoubleMetaphone.Match(words[a].Word, words[b].Word, length), DoubleMetaphone.Match(doubleMetaphone, codes.DoubleMetaphoneCodes(b)),
                            $"{words[a].Word} / {words[b].Word} at length {length}");
                    }
                }
            }
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PhoneticCodes.Create(Counts.Value, 0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PhoneticCodes.Create(Counts.Value, amphoneLength: 0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PhoneticCodes.Create(Counts.Value, amphoneLength: PhoneticCodes.MaxCodeLength + 1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PhoneticCodes.Create(Counts.Value, PhoneticCodes.MaxCodeLength + 1));
        }

        [TestMethod]
        public void EqualCodesShareOneStringAndSingleAlgorithmRecodeReusesTheOther() {
            var words = Counts.Value.Words;
            int smith = Enumerable.Range(0, words.Count).First(i => words[i].Word == "smith");
            int smyth = Enumerable.Range(0, words.Count).First(i => words[i].Word == "smyth");

            var codes = PhoneticCodes.Create(Counts.Value, 6, 5);
            Assert.IsTrue(ReferenceEquals(codes.AmphoneCode(smith), codes.AmphoneCode(smyth)),
                "Equal Amphone codes should share one string instance.");
            Assert.IsTrue(ReferenceEquals(codes.DoubleMetaphoneCodes(smith).Primary, codes.DoubleMetaphoneCodes(smyth).Primary),
                "Equal Double Metaphone primary codes should share one string instance.");
            Assert.IsTrue(ReferenceEquals(codes.DoubleMetaphoneCodes(smith).Alternate, codes.DoubleMetaphoneCodes(smyth).Alternate),
                "Equal Double Metaphone alternate codes should share one string instance.");

            Assert.AreSame(codes, codes.WithCodeLength(6));
            Assert.AreSame(codes, codes.WithAmphoneLength(5));

            var shorterDm = codes.WithCodeLength(4);
            Assert.AreEqual(4, shorterDm.CodeLength);
            Assert.AreEqual(5, shorterDm.AmphoneLength);
            Assert.AreEqual(DoubleMetaphone.Encode("christopher", 4), shorterDm.DoubleMetaphoneCodes(
                Enumerable.Range(0, words.Count).First(i => words[i].Word == "christopher")));
            Assert.IsTrue(ReferenceEquals(codes.AmphoneCode(smith), shorterDm.AmphoneCode(smith)),
                "WithCodeLength should reuse the existing Amphone codes.");

            var shorterAmphone = codes.WithAmphoneLength(4);
            Assert.AreEqual(6, shorterAmphone.CodeLength);
            Assert.AreEqual(4, shorterAmphone.AmphoneLength);
            Assert.AreEqual(Amphone.Encode("christopher", 4), shorterAmphone.AmphoneCode(
                Enumerable.Range(0, words.Count).First(i => words[i].Word == "christopher")));
            Assert.IsTrue(ReferenceEquals(codes.DoubleMetaphoneCodes(smith).Primary, shorterAmphone.DoubleMetaphoneCodes(smith).Primary),
                "WithAmphoneLength should reuse the existing Double Metaphone codes.");

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => codes.WithCodeLength(0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => codes.WithCodeLength(PhoneticCodes.MaxCodeLength + 1));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => codes.WithAmphoneLength(0));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => codes.WithAmphoneLength(PhoneticCodes.MaxCodeLength + 1));
        }

        [TestMethod]
        public void CutoffShortCircuitAndEmptyPhoneticInputMatchFullSearch() {
            var matcher = Matcher();
            var full = matcher.Search("michael", 200).Matches;
            var small = matcher.Search("michael", 10).Matches;
            Assert.AreEqual(10, small.Count);
            CollectionAssert.AreEqual(full.Take(10).Select(m => (m.Word.Word, m.Similarity, m.Method)).ToList(),
                small.Select(m => (m.Word.Word, m.Similarity, m.Method)).ToList());

            var phoneticOnly = new MatchAdjustments();
            foreach (var m in MatchAdjustments.Methods) {
                phoneticOnly[m] = m is MatchMethod.Amphone or MatchMethod.DoubleMetaphone ? 0.1 : 1;
            }
            Assert.AreEqual(0, Matcher(phoneticOnly).Search("123", 50).Matches.Count,
                "Input with no letters has no phonetic codes and should match nothing phonetically.");
        }

        [TestMethod]
        public void EvictingATiedMatchDropsTheLeastPopularWord() {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "word,given,family\r\nalpha,1000,0\r\nbravo,500,0\r\ncharlie,100,0\r\ndelta,50,0\r\n");
                var counts = WordCounts.Load(path);
                var groups = new NameGroupIndex([
                    new GroupingRow(Key("target"), Key("alpha"), 0.85m, GroupingReason.Spelling, "target", "alpha", ""),
                    new GroupingRow(Key("target"), Key("bravo"), 0.85m, GroupingReason.Spelling, "target", "bravo", ""),
                    new GroupingRow(Key("target"), Key("charlie"), 0.85m, GroupingReason.Spelling, "target", "charlie", ""),
                    new GroupingRow(Key("target"), Key("delta"), 0.95m, GroupingReason.Spelling, "target", "delta", ""),
                ]);
                var adjustments = new MatchAdjustments();
                foreach (var m in MatchAdjustments.Methods) adjustments[m] = m == MatchMethod.NameGroup ? 0.05 : 1;
                var matcher = new WordMatcher(counts, groups, adjustments);

                var matches = matcher.Search("target", 3).Matches;
                CollectionAssert.AreEqual(new[] { "delta", "alpha", "bravo" }, matches.Select(m => m.Word.Word).ToArray(),
                    "When delta pushes out one of the three 0.80 ties, charlie (least popular) must go rather than alpha.");

                // Equal similarity AND equal popularity: eviction must follow Counts.Words order so a smaller
                // maxResults is always an exact prefix of a larger one.
                File.WriteAllText(path, "word,given,family\r\nalpha,100,0\r\nbravo,100,0\r\ncharlie,100,0\r\ndelta,50,0\r\n");
                var equalMatcher = new WordMatcher(WordCounts.Load(path), groups, adjustments);
                var top3 = equalMatcher.Search("target", 3).Matches;
                var top10 = equalMatcher.Search("target", 10).Matches;
                CollectionAssert.AreEqual(new[] { "delta", "alpha", "bravo" }, top3.Select(m => m.Word.Word).ToArray(),
                    "With equal popularity ties, eviction must deterministically drop charlie (last in Words order).");
                CollectionAssert.AreEqual(top10.Take(3).Select(m => m.Word.Word).ToArray(), top3.Select(m => m.Word.Word).ToArray(),
                    "Search(3) must be an exact prefix of Search(10).");
            } finally {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void DoubleMetaphoneRanksSoundAlikesAndLosesTies() {
            // With every other method off, only sound-alikes are listed, strong first.
            var adjustments = new MatchAdjustments();
            foreach (var m in MatchAdjustments.Methods) adjustments[m] = m == MatchMethod.DoubleMetaphone ? 0.3 : 1;
            var result = Matcher(adjustments).Search("smith", 5000);
            Assert.IsTrue(result.Matches.Count > 0);
            Assert.IsTrue(result.Matches.All(m => m.Method == MatchMethod.DoubleMetaphone));
            Assert.AreEqual(0.7, result.Matches.Single(m => m.Word.Word == "smyth").Similarity, 1e-9);
            Assert.AreEqual(0.6, result.Matches.Single(m => m.Word.Word == "schmidt").Similarity, 1e-9);
            // An earlier method with the same similarity keeps the match (0.96 − 0.26 is exactly 1.0 − 0.3).
            adjustments[MatchMethod.SimplifiedName] = 0.26;
            var smyth = Matcher(adjustments).Search("smith", 5000).Matches.Single(m => m.Word.Word == "smyth");
            Assert.AreEqual(MatchMethod.SimplifiedName, smyth.Method);
        }

        [TestMethod]
        public void AMethodWithAFullPenaltyIsNotUsed() {
            foreach (var only in MatchAdjustments.Methods) {
                var adjustments = new MatchAdjustments();
                foreach (var m in MatchAdjustments.Methods) adjustments[m] = m == only ? 0.1 : 1;
                var matches = Matcher(adjustments).Search("william", 200).Matches;
                Assert.IsTrue(matches.Count > 0, only.ToString());
                Assert.IsTrue(matches.All(m => m.Method == only), only.ToString());
            }
            var none = new MatchAdjustments();
            foreach (var m in MatchAdjustments.Methods) none[m] = 1;
            Assert.AreEqual(0, Matcher(none).Search("william", 200).Matches.Count);
        }

        [TestMethod]
        public void AnExcludedMethodIsLeftOutOfSearchesButStillExplained() {
            var adjustments = new MatchAdjustments();
            var excluded = new[] { MatchMethod.SimplifiedName, MatchMethod.DoubleMetaphone };
            var matcher = new WordMatcher(Counts.Value, NameGroupIndex.Empty, adjustments, null, excluded);
            Assert.IsFalse(matcher.IsIncluded(MatchMethod.DoubleMetaphone));
            Assert.IsTrue(matcher.IsIncluded(MatchMethod.Bigram));
            var matches = matcher.Search("smith", 500).Matches;
            Assert.IsTrue(matches.Count > 0);
            Assert.IsFalse(matches.Any(m => excluded.Contains(m.Method)));
            // smyth has smith's simplified key and Double Metaphone code, but both are excluded.
            var smyth = Counts.Value.Words.First(w => w.Word == "smyth");
            var detail = matcher.Explain("smith", smyth);
            var same = detail.Methods.Single(m => m.Method == MatchMethod.SimplifiedName);
            Assert.IsFalse(same.Included);
            Assert.AreEqual(0.96, same.Similarity, 1e-12, "an excluded method still shows its similarity");
            Assert.IsTrue(detail.Best!.Included);
            Assert.AreNotEqual(MatchMethod.SimplifiedName, detail.Best.Method);
            Assert.AreEqual(matches.Single(m => m.Word.Word == "smyth").Similarity, detail.Best.Similarity, 1e-12);

            var none = new WordMatcher(Counts.Value, NameGroupIndex.Empty, adjustments, null, MatchAdjustments.Methods);
            Assert.AreEqual(0, none.Search("smith", 100).Matches.Count);
            Assert.IsNull(none.Explain("smith", smyth).Best);
        }

        [TestMethod]
        public void CodesMustBeForTheSameWords() {
            var other = PhoneticCodes.Create(WordCounts.Empty);
            Assert.ThrowsExactly<ArgumentException>(() =>
                _ = new WordMatcher(Counts.Value, NameGroupIndex.Empty, new MatchAdjustments(), other));
        }

        [TestMethod]
        public void SharedBigramsCountRepeatsOnce() {
            var (shared, n1, n2) = WordMatcher.SharedBigrams("anna", "annann");
            CollectionAssert.AreEqual(new[] { "an", "nn", "na" }, shared);
            Assert.AreEqual((3, 5), (n1, n2));
        }

        [TestMethod]
        public void SortedBigramsForgiveSwappedLettersAndHaveTheirOwnPenalty() {
            var adjustments = new MatchAdjustments { [MatchMethod.Bigram] = 0.05, [MatchMethod.SortedBigram] = 0.1 };
            Assert.AreEqual(0.05, adjustments[MatchMethod.Bigram]);
            var john = Counts.Value.Words.First(w => w.Word == "john");
            var detail = Matcher(adjustments).Explain("jhon", john);
            var sorted = detail.Methods.Single(m => m.Method == MatchMethod.SortedBigram);
            Assert.AreEqual(new BigramDice(sortPairs: true).Similarity("jhon", "john"), sorted.RawSimilarity, 1e-9);
            Assert.IsTrue(sorted.RawSimilarity > detail.Methods.Single(m => m.Method == MatchMethod.Bigram).RawSimilarity);
            Assert.AreEqual(0.1, sorted.Penalty);
            StringAssert.StartsWith(sorted.Explanation, "2 shared of 4 + 4 (^j ho)");
        }

        [TestMethod]
        public void JaroWinklerExplanationMatchesTheLibrary() {
            string[] words = ["martha", "marhta", "dwayne", "duane", "dixon", "dicksonx", "jon", "john", "ab", "ba",
                "katherine", "cathrine", "william", "bill", "a", "a", "abc", "xyz", "michael", "michelle"];
            for (int i = 0; i < words.Length; i += 2) {
                string text = WordMatcher.ExplainJaroWinkler(words[i], words[i + 1]);
                double expected = Similarity.JaroWinkler(words[i], words[i + 1]);
                if (expected == 0) {
                    StringAssert.StartsWith(text, "No letters match", words[i]);
                    continue;
                }
                // The explanation's last number is the final similarity.
                string last = System.Text.RegularExpressions.Regex.Matches(text, @"\d+\.\d+")[^1].Value;
                Assert.AreEqual(Math.Round(expected, 4), double.Parse(last, System.Globalization.CultureInfo.InvariantCulture), 1e-9, text);
            }
            StringAssert.StartsWith(WordMatcher.ExplainJaroWinkler("martha", "marhta"),
                "6 matching letters (within 2 places), 1 transposition: Jaro = (6/6 + 6/6 + 5/6) / 3 = 0.9444. Prefix of 3:");
        }

        [TestMethod]
        public void LoadReadsASortedBigramRowAndDefaultsAMissingOne() {
            string path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "method,penalty\r\nBigram,0.1\r\n");
                Assert.AreEqual(0.12, MatchAdjustments.Load(path)[MatchMethod.SortedBigram]);
                File.WriteAllText(path, "method,penalty\r\nSortedBigram,0.2\r\n");
                Assert.AreEqual(0.2, MatchAdjustments.Load(path)[MatchMethod.SortedBigram]);
                Assert.AreEqual(0.12, MatchAdjustments.Load(path)[MatchMethod.Bigram]);
            } finally {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void SearchHonorsCancellation() {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => Matcher().Search("john", 10, cts.Token));
        }

        [TestMethod]
        public void SearchIsFastEnoughToRunPerKeystroke() {
            var matcher = Matcher();
            matcher.Search("warm up", 100);
            var result = matcher.Search("christopher", 100);
            Console.WriteLine($"{result.WordsSearched} words in {result.Elapsed.TotalMilliseconds:0} ms");
            Assert.IsTrue(result.Elapsed < TimeSpan.FromSeconds(2), result.Elapsed.ToString());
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
