// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    [TestClass]
    public sealed class VisualizerViewModelTests {
        private string _dir = "";
        private string _adjustmentsPath = "";
        private FakeDialogs _dialogs = new();

        [TestInitialize]
        public void Initialize() {
            _dir = Path.Combine(Path.GetTempPath(), $"visualizer-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_dir);
            string groupings = Path.Combine(_dir, "groups.csv");
            File.WriteAllText(groupings,
                "main,simplified,similarity,reason,main_example,example,note\r\n"
                + "michel,mike,0.90,Nickname,michael,mike,\r\n"
                + "michel,mikel,0.95,Spelling,michael,mikel,\r\n");
            _adjustmentsPath = Path.Combine(_dir, "adjust.csv");
            File.WriteAllText(Path.Combine(_dir, "settings.json"),
                JsonSerializer.Serialize(new { GroupingsPath = groupings, AdjustmentsPath = _adjustmentsPath, WordCountsPath = TestData.CensusPath }));
            _dialogs = new FakeDialogs();
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_dir, recursive: true);

        private async Task<VisualizerViewModel> CreateAsync(string input = "michael") {
            var vm = new VisualizerViewModel(_dialogs, Path.Combine(_dir, "settings.json"));
            await vm.InitializeAsync();
            vm.Input = input;
            await vm.SearchCompletion;
            return vm;
        }

        [TestMethod]
        public async Task TypingSearchesAndRanksTheMatches() {
            using var vm = await CreateAsync(" Michael ");
            Assert.AreEqual(StatusKind.Success, vm.StatusKind, vm.StatusText);
            Assert.AreEqual($"Loaded 2 groupings and 195,209 words ({TestData.CensusPath}).", vm.StatusText);
            Assert.AreEqual("michel", vm.InputHeader.Key);
            StringAssert.StartsWith(vm.InputCounts, "michael: ");
            Assert.AreEqual(VisualizerViewModel.DefaultMaxResults, vm.Results.Count);
            Assert.AreEqual("0.9600", vm.Results[1].Similarity, "after the word itself");
            Assert.AreEqual("Simplified name", vm.Results[1].Method);
            var mikel = vm.Results.First(r => r.Key == "mikel");
            Assert.AreEqual("0.9000", mikel.Similarity, "0.95 − the default penalty of 0.05");
            Assert.AreEqual("Group-Spelling", mikel.Method);
            StringAssert.Contains(vm.SearchInfo, "words in");
        }

        [TestMethod]
        public async Task TheTypedWordItselfIsListedFirstAsExact() {
            using var vm = await CreateAsync(" Michael ");
            var exact = vm.Results[0];
            Assert.AreEqual((1, "michael", "michel", "1.0000", "Exact"), (exact.Rank, exact.Word, exact.Key, exact.Similarity, exact.Method));
            Assert.AreEqual(1, vm.Results.Count(r => r.Word == "michael"));
            Assert.AreEqual(1, vm.Results.Count(r => r.Method == "Exact"));
            Assert.AreEqual(2, vm.Results[1].Rank);

            vm.SelectedResult = exact;
            Assert.AreEqual("michael → michael", vm.Detail!.Heading);
            Assert.AreEqual("Best: Simplified name 0.9600", vm.Detail.Best, "the details still show the methods and their penalties");

            foreach (var row in vm.Adjustments) row.IsIncluded = false;
            await vm.SearchCompletion;
            Assert.AreEqual("michael", vm.Results.Single().Word, "listed even with every method unchecked");
            foreach (var row in vm.Adjustments) row.IsIncluded = true;

            vm.MaxResultsText = "1";
            await vm.SearchCompletion;
            Assert.AreEqual("Exact", vm.Results.Single().Method, "it counts toward the most to list");

            vm.MaxResultsText = "100";
            vm.Input = "michaelzq";
            await vm.SearchCompletion;
            Assert.AreEqual(100, vm.Results.Count);
            Assert.IsFalse(vm.Results.Any(r => r.Method == "Exact"), "not in the word counts");
        }

        [TestMethod]
        public async Task TypingAnotherWordClearsTheSelectionAndDetails() {
            using var vm = await CreateAsync();
            vm.SelectedResult = vm.Results.First(r => r.Word == "micheal");
            vm.Input = "micheal";
            await vm.SearchCompletion;
            Assert.AreEqual("micheal", vm.Results[0].Word);
            Assert.IsNull(vm.SelectedResult, "a row selected without its details could not be clicked to show them");
            Assert.IsNull(vm.Detail);
        }

        [TestMethod]
        public async Task MaxMatchesCanBeChangedAndIsRemembered() {
            using (var vm = await CreateAsync()) {
                Assert.AreEqual("100", vm.MaxResultsText);
                vm.MaxResultsText = "25";
                await vm.SearchCompletion;
                Assert.AreEqual(25, vm.MaxResults);
                Assert.AreEqual(25, vm.Results.Count);
                StringAssert.StartsWith(vm.SearchInfo, "25 matches");

                foreach (string bad in new[] { "", "0", "abc", "10001", "-5", "2.5" }) {
                    vm.MaxResultsText = bad;
                    Assert.IsFalse(vm.MaxResultsValid, bad);
                    Assert.AreEqual(25, vm.MaxResults, "An invalid entry keeps the last valid number: " + bad);
                }
                vm.MaxResultsText = " 1,000 ";
                await vm.SearchCompletion;
                Assert.IsTrue(vm.MaxResultsValid);
                Assert.AreEqual(1000, vm.Results.Count);
                Assert.AreEqual(1000, vm.Results[^1].Rank);
            }
            using (var reopened = await CreateAsync()) {
                Assert.AreEqual(1000, reopened.MaxResults, "The number is remembered in the settings.");
                Assert.AreEqual("1000", reopened.MaxResultsText);
                Assert.AreEqual(1000, reopened.Results.Count);
            }
        }

        [TestMethod]
        public async Task CodeLengthCanBeChangedAndIsRemembered() {
            using (var vm = await CreateAsync()) {
                Assert.AreEqual(PhoneticCodes.DefaultCodeLength, vm.CodeLength);
                Assert.AreEqual("6", vm.CodeLengthText);
                vm.Input = "smith";
                await vm.SearchCompletion;
                vm.SelectedResult = vm.Results.First(r => r.Word == "smyth");
                StringAssert.Contains(vm.Detail!.Methods.Single(m => m.Name == "Double Metaphone").Explanation, "up to 6 long");

                foreach (string bad in new[] { "", "0", "17", "abc", "-4", "4.5" }) {
                    vm.CodeLengthText = bad;
                    Assert.IsFalse(vm.CodeLengthValid, bad);
                    Assert.AreEqual(6, vm.CodeLength, "An invalid entry keeps the last valid length: " + bad);
                }
                vm.CodeLengthText = " 4 ";
                await vm.CodesCompletion;
                await vm.SearchCompletion;
                Assert.IsTrue(vm.CodeLengthValid);
                Assert.AreEqual(4, vm.CodeLength);
                StringAssert.Contains(vm.Detail!.Methods.Single(m => m.Name == "Double Metaphone").Explanation, "up to 4 long",
                    "The selected match is explained again with the new length.");
            }
            using (var reopened = await CreateAsync()) {
                Assert.AreEqual(4, reopened.CodeLength, "The length is remembered in the settings.");
                reopened.CodeLengthText = "6";
                await reopened.CodesCompletion;
            }
            StringAssert.DoesNotMatch(File.ReadAllText(Path.Combine(_dir, "settings.json")), new System.Text.RegularExpressions.Regex("CodeLength"),
                "The default length is not written to the settings.");
        }

        [TestMethod]
        public async Task AmphoneLengthCanBeChangedAndIsRemembered() {
            static string Explanation(VisualizerViewModel vm) => vm.Detail!.Methods.Single(m => m.Name == "Amphone").Explanation;
            using (var vm = await CreateAsync()) {
                Assert.AreEqual(Amphone.DefaultMaxLength, vm.AmphoneLength);
                Assert.AreEqual("5", vm.AmphoneLengthText);
                vm.Input = "smith";
                await vm.SearchCompletion;
                vm.SelectedResult = vm.Results.First(r => r.Word == "smyth");
                StringAssert.Contains(Explanation(vm), "up to 5 long");

                foreach (string bad in new[] { "", "0", "17", "abc" }) {
                    vm.AmphoneLengthText = bad;
                    Assert.IsFalse(vm.AmphoneLengthValid, bad);
                    Assert.AreEqual(5, vm.AmphoneLength, "An invalid entry keeps the last valid length: " + bad);
                }
                vm.AmphoneLengthText = "4";
                await vm.CodesCompletion;
                await vm.SearchCompletion;
                Assert.IsTrue(vm.AmphoneLengthValid);
                StringAssert.Contains(Explanation(vm), "up to 4 long");
                Assert.AreEqual(PhoneticCodes.DefaultCodeLength, vm.CodeLength, "The Double Metaphone length is separate.");
            }
            using (var reopened = await CreateAsync()) {
                Assert.AreEqual(4, reopened.AmphoneLength, "The length is remembered in the settings.");
                reopened.AmphoneLengthText = "5";
                await reopened.CodesCompletion;
            }
            StringAssert.DoesNotMatch(File.ReadAllText(Path.Combine(_dir, "settings.json")), new System.Text.RegularExpressions.Regex("AmphoneLength"),
                "The default length is not written to the settings.");
        }

        [TestMethod]
        public async Task AMissingWordCountsFileLeavesNothingToSearchAndSaysHowToFixIt() {
            string missing = Path.Combine(_dir, "nowhere", "counts.csv");
            File.WriteAllText(Path.Combine(_dir, "settings.json"),
                JsonSerializer.Serialize(new { WordCountsPath = missing, AdjustmentsPath = _adjustmentsPath }));
            using var vm = await CreateAsync();
            Assert.AreEqual(StatusKind.Warning, vm.StatusKind, vm.StatusText);
            StringAssert.Contains(vm.StatusText, $"The word counts file {missing} does not exist.");
            StringAssert.Contains(vm.StatusText, "File > Open Word Counts");
            Assert.AreEqual(0, vm.Results.Count);
            Assert.AreEqual(0, _dialogs.Errors.Count, "Starting without word counts should not pop up an error.");
        }

        [TestMethod]
        public async Task SelectingAMatchShowsEveryMethod() {
            using var vm = await CreateAsync();
            // List enough results to include mike, however many words match as well or better.
            vm.MaxResultsText = "1000";
            await vm.SearchCompletion;
            vm.SelectedResult = vm.Results.First(r => r.Word == "mike");
            var detail = vm.Detail!;
            Assert.AreEqual("michael → mike", detail.Heading);
            Assert.AreEqual("Simplified: michel → mike", detail.Keys);
            Assert.AreEqual(9, detail.Methods.Count);
            var best = detail.Methods.Single(m => m.IsBest);
            Assert.AreEqual("Name group", best.Name);
            Assert.AreEqual("0.9000 − 0.05 = 0.8500", best.Calculation);
            Assert.AreEqual("Best: Name group 0.8500", detail.Best);
        }

        [TestMethod]
        public async Task OtherMembersOfTheGroupHaveTheProduct() {
            using var vm = await CreateAsync("mike");
            // Short words share Double Metaphone codes with many others (mike is MK), so list more.
            vm.MaxResultsText = "1000";
            await vm.SearchCompletion;
            var mikel = vm.Results.First(r => r.Key == "mikel");
            Assert.AreEqual("0.8050", mikel.Similarity, "0.95 × 0.90 − 0.05");
            Assert.AreEqual("Group-Nickname", mikel.Method);
        }

        [TestMethod]
        public async Task EditingAnAdjustmentSearchesAgainAndCanBeSaved() {
            using var vm = await CreateAsync();
            vm.MaxResultsText = "1000";
            await vm.SearchCompletion;
            vm.SelectedResult = vm.Results.First(r => r.Word == "mike");
            Assert.IsFalse(vm.HasUnsavedAdjustments);
            Assert.IsFalse(vm.SaveAdjustmentsCommand.CanExecute(null));

            vm.Adjustments.Single(a => a.Method == MatchMethod.NameGroup).Text = "0.5";
            await vm.SearchCompletion;
            Assert.IsTrue(vm.HasUnsavedAdjustments);
            Assert.AreEqual("michael → mike", vm.Detail!.Heading, "the detail survives the new search");
            Assert.AreEqual(vm.Results.Any(r => r.Word == "mike") ? "mike" : null, vm.SelectedResult?.Word);
            Assert.AreEqual("0.9000 − 0.50 = 0.4000", vm.Detail!.Methods.Single(m => m.Name == "Name group").Calculation);

            await vm.SaveAdjustmentsCommand.ExecuteAsync();
            Assert.IsFalse(vm.HasUnsavedAdjustments);
            Assert.AreEqual(0.5, MatchAdjustments.Load(_adjustmentsPath)[MatchMethod.NameGroup]);
        }

        [TestMethod]
        public async Task ShortKeyPenaltiesAreEditedSavedAndRevertedWithTheOthers() {
            using var vm = await CreateAsync();
            CollectionAssert.AreEqual(new[] { "1 letter", "2 letters", "3 letters" }, vm.ShortKeyAdjustments.Select(a => a.Name).ToArray());
            CollectionAssert.AreEqual(new[] { "0.20", "0.10", "0.05" }, vm.ShortKeyAdjustments.Select(a => a.Text).ToArray());
            Assert.IsFalse(vm.ShortKeyAdjustments.Any(a => a.HasCheckBox));
            Assert.IsTrue(vm.Adjustments.All(a => a.HasCheckBox));
            var two = vm.ShortKeyAdjustments[1];
            two.Text = "1.5";
            Assert.IsFalse(vm.AdjustmentsValid);
            two.Text = "0.3";
            await vm.SearchCompletion;
            Assert.IsTrue(two.IsChanged);
            Assert.IsTrue(vm.HasUnsavedAdjustments);
            await vm.SaveAdjustmentsCommand.ExecuteAsync();
            Assert.IsFalse(vm.HasUnsavedAdjustments);
            Assert.AreEqual(0.3, MatchAdjustments.Load(_adjustmentsPath).ShortKey(2));
            await vm.DefaultAdjustmentsCommand.ExecuteAsync();
            Assert.AreEqual("0.10", two.Text);
            await vm.RevertAdjustmentsCommand.ExecuteAsync();
            Assert.AreEqual("0.30", two.Text);
        }

        [TestMethod]
        public async Task InvalidAdjustmentsCannotBeSavedAndRevertRestoresTheFile() {
            using var vm = await CreateAsync();
            var bigram = vm.Adjustments.Single(a => a.Method == MatchMethod.Bigram);
            bigram.Text = "1.5";
            Assert.IsFalse(bigram.IsValid);
            Assert.IsFalse(vm.SaveAdjustmentsCommand.CanExecute(null));
            await vm.RevertAdjustmentsCommand.ExecuteAsync();
            Assert.AreEqual("0.12", bigram.Text);
            Assert.IsFalse(vm.HasUnsavedAdjustments);
        }

        [TestMethod]
        public async Task ReloadAsksBeforeDiscardingAdjustments() {
            using var vm = await CreateAsync();
            vm.Adjustments[0].Text = "0.9";
            _dialogs.ConfirmResult = false;
            await vm.ReloadCommand.ExecuteAsync();
            Assert.AreEqual(1, _dialogs.ConfirmCount);
            Assert.AreEqual("0.9", vm.Adjustments[0].Text);
            _dialogs.ConfirmResult = true;
            await vm.ReloadCommand.ExecuteAsync();
            Assert.AreEqual("0.04", vm.Adjustments[0].Text);
        }

        [TestMethod]
        public async Task UncheckingAMethodLeavesItOutKeepsItsPenaltyAndIsRemembered() {
            using (var vm = await CreateAsync()) {
                vm.SelectedResult = vm.Results.First(r => r.Method == "Simplified name");
                var row = vm.Adjustments.Single(a => a.Method == MatchMethod.SimplifiedName);
                Assert.IsTrue(row.IsIncluded);
                Assert.AreEqual("Include Simplified name in the match list", row.IncludeTip);
                row.IsIncluded = false;
                await vm.SearchCompletion;
                Assert.IsFalse(vm.Results.Any(r => r.Method == "Simplified name"));
                Assert.AreEqual("0.04", row.Text, "the penalty is kept");
                Assert.IsFalse(vm.HasUnsavedAdjustments, "checkboxes are not part of the penalties file");
                var line = vm.Detail!.Methods.Single(m => m.Name == "Simplified name");
                Assert.IsFalse(line.IsIncluded);
                Assert.IsFalse(line.IsBest);
                Assert.AreEqual("1.0000 − 0.04 = 0.9600 (not in list)", line.Calculation);
            }
            using (var vm = await CreateAsync()) {
                Assert.IsFalse(vm.Adjustments.Single(a => a.Method == MatchMethod.SimplifiedName).IsIncluded);
                Assert.IsTrue(vm.Adjustments.Where(a => a.Method != MatchMethod.SimplifiedName).All(a => a.IsIncluded));
                Assert.IsFalse(vm.Results.Any(r => r.Method == "Simplified name"));
                vm.Adjustments.Single(a => a.Method == MatchMethod.SimplifiedName).IsIncluded = true;
                await vm.SearchCompletion;
                Assert.AreEqual("Simplified name", vm.Results[1].Method);
            }
            StringAssert.DoesNotMatch(File.ReadAllText(Path.Combine(_dir, "settings.json")),
                new System.Text.RegularExpressions.Regex("ExcludedMethods"), "all checked again: nothing to remember");
        }

        [TestMethod]
        public async Task AnOldMultiplierFileIsConvertedAndCanBeSaved() {
            File.WriteAllText(_adjustmentsPath, "method,adjustment\r\nNameGroup,0.80\r\nBigram,0.88\r\n");
            using var vm = await CreateAsync();
            Assert.AreEqual(StatusKind.Warning, vm.StatusKind);
            StringAssert.Contains(vm.StatusText, "converted to penalties");
            Assert.AreEqual("0.20", vm.Adjustments.Single(a => a.Method == MatchMethod.NameGroup).Text);
            Assert.AreEqual("0.12", vm.Adjustments.Single(a => a.Method == MatchMethod.Bigram).Text);
            vm.MaxResultsText = "1000";
            await vm.SearchCompletion;
            vm.SelectedResult = vm.Results.First(r => r.Key == "mikel");
            Assert.AreEqual("0.9500 − 0.20 = 0.7500", vm.Detail!.Methods.Single(m => m.Name == "Name group").Calculation);
            Assert.IsTrue(vm.HasUnsavedAdjustments);
            Assert.IsTrue(vm.SaveAdjustmentsCommand.CanExecute(null));
            await vm.SaveAdjustmentsCommand.ExecuteAsync();
            Assert.IsFalse(vm.HasUnsavedAdjustments);
            var saved = MatchAdjustments.Load(_adjustmentsPath);
            Assert.IsFalse(saved.ConvertedFromMultipliers);
            Assert.AreEqual(0.2, saved[MatchMethod.NameGroup]);
            Assert.AreEqual(0.12, saved[MatchMethod.Bigram]);
        }

        [TestMethod]
        public async Task ClearingTheInputClearsTheResults() {
            using var vm = await CreateAsync();
            vm.Input = "  ";
            await vm.SearchCompletion;
            Assert.AreEqual(0, vm.Results.Count);
            Assert.IsNull(vm.Detail);
            Assert.AreEqual(NameHeader.None, vm.InputHeader);
        }

        [TestMethod]
        public async Task FailedPenaltiesLoadKeepsPathAndConfirmsBeforeOverwriting() {
            const string broken = "not,a,valid,penalties,file\r\n";
            File.WriteAllText(_adjustmentsPath, broken);
            using var vm = await CreateAsync();
            Assert.AreEqual(_adjustmentsPath, vm.AdjustmentsPath);
            Assert.AreEqual(1, _dialogs.Errors.Count);

            vm.Adjustments.Single(a => a.Method == MatchMethod.Bigram).Text = "0.25";
            _dialogs.ConfirmResult = false;
            await vm.SaveAdjustmentsCommand.ExecuteAsync();
            Assert.AreEqual(1, _dialogs.ConfirmCount);
            Assert.AreEqual("Replace Penalties File?", _dialogs.Questions[0].Title);
            Assert.AreEqual(broken, File.ReadAllText(_adjustmentsPath), "canceling preserves the broken file");
            Assert.IsFalse(File.Exists(_adjustmentsPath + ".bak"));
            Assert.IsTrue(vm.HasUnsavedAdjustments);

            _dialogs.ConfirmResult = true;
            await vm.SaveAdjustmentsCommand.ExecuteAsync();
            Assert.AreEqual(2, _dialogs.ConfirmCount);
            Assert.IsFalse(vm.HasUnsavedAdjustments);
            Assert.AreEqual(0.25, MatchAdjustments.Load(_adjustmentsPath)[MatchMethod.Bigram]);
            Assert.AreEqual(broken, File.ReadAllText(_adjustmentsPath + ".bak"));

            // Once saved cleanly, a subsequent save does not re-prompt.
            vm.Adjustments.Single(a => a.Method == MatchMethod.Bigram).Text = "0.30";
            await vm.SaveAdjustmentsCommand.ExecuteAsync();
            Assert.AreEqual(2, _dialogs.ConfirmCount);
            Assert.AreEqual(0.30, MatchAdjustments.Load(_adjustmentsPath)[MatchMethod.Bigram]);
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
