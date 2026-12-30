// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    [TestClass]
    public sealed class VisualizerViewModelTests {
        private string _dir = "";
        private string _penaltiesPath = "";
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
            _penaltiesPath = Path.Combine(_dir, "adjust.csv");
            File.WriteAllText(Path.Combine(_dir, "settings.json"),
                JsonSerializer.Serialize(new { GroupingsPath = groupings, AdjustmentsPath = _penaltiesPath, WordCountsPath = TestData.CensusPath }));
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
            Assert.AreEqual($"Loaded 2 groupings and 195,142 words ({TestData.CensusPath}).", vm.StatusText);
            Assert.AreEqual("michel", vm.InputHeader.Key);
            StringAssert.StartsWith(vm.InputCounts, "michael: ");
            Assert.AreEqual(VisualizerViewModel.DefaultMaxResults, vm.Results.Count);
            Assert.AreEqual("0.9200", vm.Results[1].Similarity, "after the word itself");
            Assert.AreEqual("Simplified name", vm.Results[1].Method);
            var mikel = vm.Results.First(r => r.Key == "mikel");
            Assert.AreEqual("0.8600", mikel.Similarity, "0.95 − the default penalty of 0.09");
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
            Assert.AreEqual("Best: Simplified name 0.9200", vm.Detail.Best, "the details still show the methods and their penalties");

            foreach (var row in vm.Penalties) row.IsIncluded = false;
            await vm.SearchCompletion;
            Assert.AreEqual("michael", vm.Results.Single().Word, "listed even with every method unchecked");
            foreach (var row in vm.Penalties) row.IsIncluded = true;

            vm.MaxResults.Text = "1";
            await vm.SearchCompletion;
            Assert.AreEqual("Exact", vm.Results.Single().Method, "it counts toward the most to list");

            vm.MaxResults.Text = "100";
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
                Assert.AreEqual("100", vm.MaxResults.Text);
                vm.MaxResults.Text = "25";
                await vm.SearchCompletion;
                Assert.AreEqual(25, vm.MaxResults.Value);
                Assert.AreEqual(25, vm.Results.Count);
                StringAssert.StartsWith(vm.SearchInfo, "25 matches");

                foreach (string bad in new[] { "", "0", "abc", "10001", "-5", "2.5" }) {
                    vm.MaxResults.Text = bad;
                    Assert.IsFalse(vm.MaxResults.IsValid, bad);
                    Assert.AreEqual(25, vm.MaxResults.Value, "An invalid entry keeps the last valid number: " + bad);
                }
                vm.MaxResults.Text = " 1,000 ";
                await vm.SearchCompletion;
                Assert.IsTrue(vm.MaxResults.IsValid);
                Assert.AreEqual(1000, vm.Results.Count);
                Assert.AreEqual(1000, vm.Results[^1].Rank);
            }
            using (var reopened = await CreateAsync()) {
                Assert.AreEqual(1000, reopened.MaxResults.Value, "The number is remembered in the settings.");
                Assert.AreEqual("1000", reopened.MaxResults.Text);
                Assert.AreEqual(1000, reopened.Results.Count);
            }
        }

        [TestMethod]
        public async Task CodeLengthCanBeChangedAndIsRemembered() {
            using (var vm = await CreateAsync()) {
                Assert.AreEqual(PhoneticCodes.DefaultCodeLength, vm.CodeLength.Value);
                Assert.AreEqual("6", vm.CodeLength.Text);
                vm.Input = "smith";
                await vm.SearchCompletion;
                vm.SelectedResult = vm.Results.First(r => r.Word == "smyth");
                StringAssert.Contains(vm.Detail!.Methods.Single(m => m.Name == "Double Metaphone").Explanation, "up to 6 long");

                foreach (string bad in new[] { "", "0", "17", "abc", "-4", "4.5" }) {
                    vm.CodeLength.Text = bad;
                    Assert.IsFalse(vm.CodeLength.IsValid, bad);
                    Assert.AreEqual(6, vm.CodeLength.Value, "An invalid entry keeps the last valid length: " + bad);
                }
                vm.CodeLength.Text = " 4 ";
                await vm.CodesCompletion;
                await vm.SearchCompletion;
                Assert.IsTrue(vm.CodeLength.IsValid);
                Assert.AreEqual(4, vm.CodeLength.Value);
                StringAssert.Contains(vm.Detail!.Methods.Single(m => m.Name == "Double Metaphone").Explanation, "up to 4 long",
                    "The selected match is explained again with the new length.");
            }
            using (var reopened = await CreateAsync()) {
                Assert.AreEqual(4, reopened.CodeLength.Value, "The length is remembered in the settings.");
                reopened.CodeLength.Text = "6";
                await reopened.CodesCompletion;
            }
            StringAssert.DoesNotMatch(File.ReadAllText(Path.Combine(_dir, "settings.json")), new System.Text.RegularExpressions.Regex("CodeLength"),
                "The default length is not written to the settings.");
        }

        [TestMethod]
        public async Task AmphoneLengthCanBeChangedAndIsRemembered() {
            static string Explanation(VisualizerViewModel vm) => vm.Detail!.Methods.Single(m => m.Name == "Amphone").Explanation;
            using (var vm = await CreateAsync()) {
                Assert.AreEqual(Amphone.DefaultMaxLength, vm.AmphoneLength.Value);
                Assert.AreEqual("5", vm.AmphoneLength.Text);
                vm.Input = "smith";
                await vm.SearchCompletion;
                vm.SelectedResult = vm.Results.First(r => r.Word == "smyth");
                StringAssert.Contains(Explanation(vm), "up to 5 long");

                foreach (string bad in new[] { "", "0", "17", "abc" }) {
                    vm.AmphoneLength.Text = bad;
                    Assert.IsFalse(vm.AmphoneLength.IsValid, bad);
                    Assert.AreEqual(5, vm.AmphoneLength.Value, "An invalid entry keeps the last valid length: " + bad);
                }
                vm.AmphoneLength.Text = "4";
                await vm.CodesCompletion;
                await vm.SearchCompletion;
                Assert.IsTrue(vm.AmphoneLength.IsValid);
                StringAssert.Contains(Explanation(vm), "up to 4 long");
                Assert.AreEqual(PhoneticCodes.DefaultCodeLength, vm.CodeLength.Value, "The Double Metaphone length is separate.");
            }
            using (var reopened = await CreateAsync()) {
                Assert.AreEqual(4, reopened.AmphoneLength.Value, "The length is remembered in the settings.");
                reopened.AmphoneLength.Text = "5";
                await reopened.CodesCompletion;
            }
            StringAssert.DoesNotMatch(File.ReadAllText(Path.Combine(_dir, "settings.json")), new System.Text.RegularExpressions.Regex("AmphoneLength"),
                "The default length is not written to the settings.");
        }

        [TestMethod]
        public async Task AMissingWordCountsFileLeavesNothingToSearchAndSaysHowToFixIt() {
            string missing = Path.Combine(_dir, "nowhere", "counts.csv");
            File.WriteAllText(Path.Combine(_dir, "settings.json"),
                JsonSerializer.Serialize(new { WordCountsPath = missing, AdjustmentsPath = _penaltiesPath }));
            using var vm = await CreateAsync();
            Assert.AreEqual(StatusKind.Warning, vm.StatusKind, vm.StatusText);
            StringAssert.Contains(vm.StatusText, $"The word counts file {missing} does not exist.");
            StringAssert.Contains(vm.StatusText, "File > Open Word Counts");
            Assert.AreEqual(0, vm.Results.Count);
            Assert.AreEqual(0, _dialogs.Errors.Count, "Starting without word counts should not pop up an error.");
        }

        [TestMethod]
        public async Task AFailedOpenOfWordCountsKeepsTheOnesInUse() {
            string settings = Path.Combine(_dir, "settings.json");
            string broken = Path.Combine(_dir, "broken.csv");
            File.WriteAllText(broken, "not,word,counts\r\n1,2,3\r\n");
            using var vm = await CreateAsync();
            var counts = vm.Counts;
            string saved = File.ReadAllText(settings);

            _dialogs.FileToPick = broken;
            await vm.OpenWordCountsCommand.ExecuteAsync();
            Assert.AreSame(counts, vm.Counts);
            Assert.AreEqual(StatusKind.Error, vm.StatusKind);
            StringAssert.EndsWith(vm.StatusText, $" The word counts from {Path.GetFileName(TestData.CensusPath)} are still in use.");
            CollectionAssert.AreEqual(new[] { vm.StatusText }, _dialogs.Errors);
            Assert.AreEqual(saved, File.ReadAllText(settings), "the good file is still the one remembered");

            // Searching still works, phonetic codes included.
            vm.Input = "smith";
            await vm.SearchCompletion;
            Assert.AreEqual("smith", vm.Results[0].Word);
            Assert.IsTrue(vm.Results.Any(r => r.Word == "smyth"));
        }

        [TestMethod]
        public async Task FailingToGoBackToTheDefaultWordCountsKeepsTheOnesInUse() {
            string settings = Path.Combine(_dir, "settings.json");
            string missing = Path.Combine(_dir, "nowhere.csv");
            File.WriteAllText(Path.Combine(_dir, DefaultFiles.FileName), JsonSerializer.Serialize(new { WordCounts = missing }));
            using var vm = new VisualizerViewModel(_dialogs, settings, DefaultFiles.Load(_dir));
            await vm.InitializeAsync();
            var counts = vm.Counts;
            Assert.IsTrue(counts.IsLoaded, vm.StatusText);
            string saved = File.ReadAllText(settings);

            await vm.UseDefaultWordCountsCommand.ExecuteAsync();
            Assert.AreSame(counts, vm.Counts);
            Assert.AreEqual(StatusKind.Error, vm.StatusKind);
            StringAssert.StartsWith(vm.StatusText, $"The word counts file {missing} does not exist. The word counts from ");
            CollectionAssert.AreEqual(new[] { vm.StatusText }, _dialogs.Errors);
            Assert.AreEqual(saved, File.ReadAllText(settings), "the file in use is still the one remembered");
        }

        [TestMethod]
        public async Task SelectingAMatchShowsEveryMethod() {
            using var vm = await CreateAsync();
            // List enough results to include mike, however many words match as well or better.
            vm.MaxResults.Text = "1000";
            await vm.SearchCompletion;
            vm.SelectedResult = vm.Results.First(r => r.Word == "mike");
            var detail = vm.Detail!;
            Assert.AreEqual("michael → mike", detail.Heading);
            Assert.AreEqual("Simplified: michel → mike", detail.Keys);
            Assert.AreEqual(9, detail.Methods.Count);
            var best = detail.Methods.Single(m => m.IsBest);
            Assert.AreEqual("Name group", best.Name);
            Assert.AreEqual("0.9000 − 0.09 = 0.8100", best.Calculation);
            Assert.AreEqual("Best: Name group 0.8100", detail.Best);
        }

        [TestMethod]
        public async Task OtherMembersOfTheGroupHaveTheProduct() {
            using var vm = await CreateAsync("mike");
            // Only the name group method, so that no other method gives a higher similarity.
            foreach (var row in vm.Penalties) row.IsIncluded = row.Method == MatchMethod.NameGroup;
            await vm.SearchCompletion;
            var mikel = vm.Results.First(r => r.Key == "mikel");
            Assert.AreEqual("0.7650", mikel.Similarity, "0.95 × 0.90 − 0.09");
            Assert.AreEqual("Group-Nickname", mikel.Method);
        }

        [TestMethod]
        public async Task EditingAPenaltySearchesAgainAndCanBeSaved() {
            using var vm = await CreateAsync();
            vm.MaxResults.Text = "1000";
            await vm.SearchCompletion;
            vm.SelectedResult = vm.Results.First(r => r.Word == "mike");
            Assert.IsFalse(vm.HasUnsavedChanges);
            Assert.IsFalse(vm.SavePenaltiesCommand.CanExecute(null));

            vm.Penalties.Single(p => p.Method == MatchMethod.NameGroup).Text = "0.5";
            await vm.SearchCompletion;
            Assert.IsTrue(vm.HasUnsavedChanges);
            Assert.AreEqual("michael → mike", vm.Detail!.Heading, "the detail survives the new search");
            Assert.AreEqual(vm.Results.Any(r => r.Word == "mike") ? "mike" : null, vm.SelectedResult?.Word);
            Assert.AreEqual("0.9000 − 0.50 = 0.4000", vm.Detail!.Methods.Single(m => m.Name == "Name group").Calculation);

            await vm.SavePenaltiesCommand.ExecuteAsync();
            Assert.IsFalse(vm.HasUnsavedChanges);
            Assert.AreEqual(0.5, MatchPenalties.Load(_penaltiesPath)[MatchMethod.NameGroup]);
        }

        [TestMethod]
        public async Task ShortKeyPenaltiesAreEditedSavedAndRevertedWithTheOthers() {
            using var vm = await CreateAsync();
            CollectionAssert.AreEqual(new[] { "1 letter", "2 letters", "3 letters" }, vm.ShortKeyPenalties.Select(p => p.Name).ToArray());
            CollectionAssert.AreEqual(new[] { "0.20", "0.10", "0.05" }, vm.ShortKeyPenalties.Select(p => p.Text).ToArray());
            Assert.IsFalse(vm.ShortKeyPenalties.Any(p => p.HasCheckBox));
            Assert.IsTrue(vm.Penalties.All(p => p.HasCheckBox));
            var two = vm.ShortKeyPenalties[1];
            two.Text = "1.5";
            Assert.IsFalse(vm.PenaltiesValid);
            two.Text = "0.3";
            await vm.SearchCompletion;
            Assert.IsTrue(two.IsChanged);
            Assert.IsTrue(vm.HasUnsavedChanges);
            await vm.SavePenaltiesCommand.ExecuteAsync();
            Assert.IsFalse(vm.HasUnsavedChanges);
            Assert.AreEqual(0.3, MatchPenalties.Load(_penaltiesPath).ShortKey(2));
            await vm.DefaultPenaltiesCommand.ExecuteAsync();
            Assert.AreEqual("0.10", two.Text);
            await vm.RevertPenaltiesCommand.ExecuteAsync();
            Assert.AreEqual("0.30", two.Text);
        }

        [TestMethod]
        public async Task InvalidPenaltiesCannotBeSavedAndRevertRestoresTheFile() {
            using var vm = await CreateAsync();
            var bigram = vm.Penalties.Single(p => p.Method == MatchMethod.Bigram);
            bigram.Text = "1.5";
            Assert.IsFalse(bigram.IsValid);
            Assert.IsFalse(vm.SavePenaltiesCommand.CanExecute(null));
            await vm.RevertPenaltiesCommand.ExecuteAsync();
            Assert.AreEqual("0.12", bigram.Text);
            Assert.IsFalse(vm.HasUnsavedChanges);
        }

        [TestMethod]
        public async Task ThePenaltiesFileIsRememberedUnderItsOlderSettingName() {
            string other = Path.Combine(_dir, "other.csv");
            new MatchPenalties { [MatchMethod.Bigram] = 0.33 }.Save(other);
            using (var vm = await CreateAsync()) {
                Assert.AreEqual(_penaltiesPath, vm.PenaltiesPath, "read from AdjustmentsPath");
                _dialogs.FileToPick = other;
                await vm.OpenPenaltiesCommand.ExecuteAsync();
                Assert.AreEqual("0.33", vm.Penalties.Single(p => p.Method == MatchMethod.Bigram).Text);
            }
            using var saved = JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, "settings.json")));
            Assert.AreEqual(other, saved.RootElement.GetProperty("AdjustmentsPath").GetString());
            Assert.IsFalse(saved.RootElement.TryGetProperty("PenaltiesPath", out _));
        }

        [TestMethod]
        public async Task ReloadAsksBeforeDiscardingPenalties() {
            using var vm = await CreateAsync();
            vm.Penalties[0].Text = "0.9";
            _dialogs.ConfirmResult = false;
            await vm.ReloadCommand.ExecuteAsync();
            Assert.AreEqual(1, _dialogs.ConfirmCount);
            Assert.AreEqual("0.9", vm.Penalties[0].Text);
            _dialogs.ConfirmResult = true;
            await vm.ReloadCommand.ExecuteAsync();
            Assert.AreEqual("0.08", vm.Penalties[0].Text);
        }

        [TestMethod]
        public async Task UncheckingAMethodLeavesItOutKeepsItsPenaltyAndIsRemembered() {
            using (var vm = await CreateAsync()) {
                vm.SelectedResult = vm.Results.First(r => r.Method == "Simplified name");
                var row = vm.Penalties.Single(p => p.Method == MatchMethod.SimplifiedName);
                Assert.IsTrue(row.IsIncluded);
                Assert.AreEqual("Include Simplified name in the match list", row.IncludeTip);
                row.IsIncluded = false;
                await vm.SearchCompletion;
                Assert.IsFalse(vm.Results.Any(r => r.Method == "Simplified name"));
                Assert.AreEqual("0.08", row.Text, "the penalty is kept");
                Assert.IsFalse(vm.HasUnsavedChanges, "checkboxes are not part of the penalties file");
                var line = vm.Detail!.Methods.Single(m => m.Name == "Simplified name");
                Assert.IsFalse(line.IsIncluded);
                Assert.IsFalse(line.IsBest);
                Assert.AreEqual("1.0000 − 0.08 = 0.9200 (not in list)", line.Calculation);
            }
            using (var vm = await CreateAsync()) {
                Assert.IsFalse(vm.Penalties.Single(p => p.Method == MatchMethod.SimplifiedName).IsIncluded);
                Assert.IsTrue(vm.Penalties.Where(p => p.Method != MatchMethod.SimplifiedName).All(p => p.IsIncluded));
                Assert.IsFalse(vm.Results.Any(r => r.Method == "Simplified name"));
                vm.Penalties.Single(p => p.Method == MatchMethod.SimplifiedName).IsIncluded = true;
                await vm.SearchCompletion;
                Assert.AreEqual("Simplified name", vm.Results[1].Method);
            }
            StringAssert.DoesNotMatch(File.ReadAllText(Path.Combine(_dir, "settings.json")),
                new System.Text.RegularExpressions.Regex("ExcludedMethods"), "all checked again: nothing to remember");
        }

        [TestMethod]
        public async Task AnOldMultiplierFileIsConvertedAndCanBeSaved() {
            File.WriteAllText(_penaltiesPath, "method,adjustment\r\nNameGroup,0.80\r\nBigram,0.88\r\n");
            using var vm = await CreateAsync();
            Assert.AreEqual(StatusKind.Warning, vm.StatusKind);
            StringAssert.Contains(vm.StatusText, "converted to penalties");
            Assert.AreEqual("0.20", vm.Penalties.Single(p => p.Method == MatchMethod.NameGroup).Text);
            Assert.AreEqual("0.12", vm.Penalties.Single(p => p.Method == MatchMethod.Bigram).Text);
            vm.MaxResults.Text = "1000";
            await vm.SearchCompletion;
            vm.SelectedResult = vm.Results.First(r => r.Key == "mikel");
            Assert.AreEqual("0.9500 − 0.20 = 0.7500", vm.Detail!.Methods.Single(m => m.Name == "Name group").Calculation);
            Assert.IsTrue(vm.HasUnsavedChanges);
            Assert.IsTrue(vm.SavePenaltiesCommand.CanExecute(null));
            await vm.SavePenaltiesCommand.ExecuteAsync();
            Assert.IsFalse(vm.HasUnsavedChanges);
            var saved = MatchPenalties.Load(_penaltiesPath);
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
            File.WriteAllText(_penaltiesPath, broken);
            using var vm = await CreateAsync();
            Assert.AreEqual(_penaltiesPath, vm.PenaltiesPath);
            Assert.AreEqual(1, _dialogs.Errors.Count);

            vm.Penalties.Single(p => p.Method == MatchMethod.Bigram).Text = "0.25";
            _dialogs.ConfirmResult = false;
            await vm.SavePenaltiesCommand.ExecuteAsync();
            Assert.AreEqual(1, _dialogs.ConfirmCount);
            Assert.AreEqual("Replace Penalties File?", _dialogs.Questions[0].Title);
            Assert.AreEqual(broken, File.ReadAllText(_penaltiesPath), "canceling preserves the broken file");
            Assert.IsFalse(File.Exists(_penaltiesPath + ".bak"));
            Assert.IsTrue(vm.HasUnsavedChanges);

            _dialogs.ConfirmResult = true;
            await vm.SavePenaltiesCommand.ExecuteAsync();
            Assert.AreEqual(2, _dialogs.ConfirmCount);
            Assert.IsFalse(vm.HasUnsavedChanges);
            Assert.AreEqual(0.25, MatchPenalties.Load(_penaltiesPath)[MatchMethod.Bigram]);
            Assert.AreEqual(broken, File.ReadAllText(_penaltiesPath + ".bak"));

            // Once saved cleanly, a subsequent save does not re-prompt.
            vm.Penalties.Single(p => p.Method == MatchMethod.Bigram).Text = "0.30";
            await vm.SavePenaltiesCommand.ExecuteAsync();
            Assert.AreEqual(2, _dialogs.ConfirmCount);
            Assert.AreEqual(0.30, MatchPenalties.Load(_penaltiesPath)[MatchMethod.Bigram]);
        }

        [TestMethod]
        public void NumberBoxReportsOnlyRealChangesAndNullForTheDefault() {
            var changes = new List<int?>();
            var box = new NumberBox(saved: 99, defaultValue: 6, max: 16, changes.Add);
            Assert.AreEqual(6, box.Value, "a remembered number out of range is not used");
            Assert.AreEqual("6", box.Text);
            box.Text = "4";
            box.Text = " 4 ";
            box.Text = "17";
            Assert.IsFalse(box.IsValid);
            Assert.AreEqual(4, box.Value);
            box.Text = "4";
            Assert.IsTrue(box.IsValid);
            box.Text = "6";
            CollectionAssert.AreEqual(new int?[] { 4, null }, changes);
        }
    }
}
