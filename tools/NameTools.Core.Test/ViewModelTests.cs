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
    // Records what the view model asked to show, and answers with preset results.
    internal sealed class FakeDialogs : IDialogService {
        public List<string> Errors { get; } = [];
        public List<IReadOnlyList<GroupingRowError>> RowErrorDialogs { get; } = [];
        public string? FileToPick { get; set; }
        public bool ConfirmResult { get; set; } = true;
        public int ConfirmCount { get; private set; }
        // Answers for the next questions, in order; ConfirmResult once they run out.
        public Queue<bool> ConfirmAnswers { get; } = new();
        public List<(string Title, string Message, string ConfirmText)> Questions { get; } = [];

        public Task<string?> PickFileToOpenAsync(string title, string currentPath) => Task.FromResult(FileToPick);
        public Task<string?> PickFileToSaveAsync(string title, string currentPath, string suggestedName) => Task.FromResult(FileToPick);
        public Task ShowErrorAsync(string title, string message) { Errors.Add(message); return Task.CompletedTask; }
        public Task ShowRowErrorsAsync(string title, string message, IReadOnlyList<GroupingRowError> rowErrors) {
            RowErrorDialogs.Add(rowErrors);
            return Task.CompletedTask;
        }
        public Task<bool> ConfirmAsync(string title, string message, string confirmText = "OK", string cancelText = "Cancel") {
            ConfirmCount++;
            Questions.Add((title, message, confirmText));
            return Task.FromResult(ConfirmAnswers.Count > 0 ? ConfirmAnswers.Dequeue() : ConfirmResult);
        }
    }

    [TestClass]
    public sealed class GrouperViewModelTests {
        private string _dir = "";
        private string _groupingsPath = "";
        private FakeDialogs _dialogs = new();

        [TestInitialize]
        public void Initialize() {
            _dir = Path.Combine(Path.GetTempPath(), $"grouper-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_dir);
            _groupingsPath = Path.Combine(_dir, "groups.csv");
            File.WriteAllText(_groupingsPath,
                "main,simplified,similarity,reason,main_example,example,note\r\n"
                + "michel,mike,0.90,Nickname,michael,mike,\r\n");
            // The tests expect the Census word counts, so they choose them rather than follow the default.
            File.WriteAllText(Path.Combine(_dir, "settings.json"), JsonSerializer.Serialize(new { WordCountsPath = TestData.CensusPath }));
            _dialogs = new FakeDialogs();
        }

        [TestCleanup]
        public void Cleanup() => Directory.Delete(_dir, recursive: true);

        private static readonly DateOnly Today = new(2026, 12, 10);

        private async Task<GrouperViewModel> CreateAsync() {
            // A clock a second further on at each look, so commands run back to back are not repeat clicks.
            long clock = 0;
            var vm = new GrouperViewModel(_dialogs, Path.Combine(_dir, "settings.json"), _groupingsPath) {
                Today = () => Today, Milliseconds = () => clock += 1000 };
            await vm.InitializeAsync();
            return vm;
        }

        private string NewMappingsPath => Path.Combine(_dir, "groups.new.csv");

        [TestMethod]
        public async Task ThemeIsRememberedByName() {
            var vm = await CreateAsync();
            Assert.AreEqual(AppTheme.System, vm.Theme);
            await vm.SetThemeCommand.ExecuteAsync(AppTheme.Dark);
            string json = File.ReadAllText(Path.Combine(_dir, "settings.json"));
            StringAssert.Contains(json, "\"Theme\": \"Dark\"");
            Assert.IsFalse(json.Contains("EffectiveWordCountsPath", StringComparison.Ordinal));
            Assert.AreEqual(AppTheme.Dark, (await CreateAsync()).Theme);
        }

        [TestMethod]
        public async Task StartupLoadsCountsAndGroupings() {
            var vm = await CreateAsync();
            Assert.AreEqual(StatusKind.Success, vm.StatusKind, vm.StatusText);
            Assert.AreEqual(_groupingsPath, vm.GroupingsPath);
            Assert.AreEqual("Simplified Name Grouper — groups.csv", vm.Title);
            Assert.IsTrue(vm.Counts.IsLoaded);
            StringAssert.Matches(vm.StatusText, new System.Text.RegularExpressions.Regex(
                @"^Loaded \d+ groupings and 195,142 words \(" + System.Text.RegularExpressions.Regex.Escape(vm.Counts.FilePath) + @"\)\.$"));
        }

        [TestMethod]
        public async Task AFailedOpenOfWordCountsKeepsTheOnesInUse() {
            string settings = Path.Combine(_dir, "settings.json");
            string broken = Path.Combine(_dir, "broken.csv");
            File.WriteAllText(broken, "not,word,counts\r\n1,2,3\r\n");
            var vm = await CreateAsync();
            vm.PrimaryInput = "Michael";
            var counts = vm.Counts;
            var lines = vm.PrimaryLines;
            string saved = File.ReadAllText(settings);

            foreach (string path in new[] { broken, Path.Combine(_dir, "nowhere.csv") }) {
                _dialogs.Errors.Clear();
                _dialogs.FileToPick = path;
                await vm.OpenWordCountsCommand.ExecuteAsync();
                Assert.AreSame(counts, vm.Counts, path);
                CollectionAssert.AreEqual(lines.ToArray(), vm.PrimaryLines.ToArray(), path);
                Assert.AreEqual(StatusKind.Error, vm.StatusKind, path);
                StringAssert.Contains(vm.StatusText, Path.GetFileName(path));
                StringAssert.EndsWith(vm.StatusText, $" The word counts from {Path.GetFileName(TestData.CensusPath)} are still in use.");
                CollectionAssert.AreEqual(new[] { vm.StatusText }, _dialogs.Errors, path);
                Assert.AreEqual(saved, File.ReadAllText(settings), "the good file is still the one remembered");
                Assert.IsFalse(vm.IsBusy, path);
            }
        }

        [TestMethod]
        public async Task AnUnreadableWordCountsFileAtStartupLeavesNoCountsAndSaysHowToFixIt() {
            string broken = Path.Combine(_dir, "broken.csv");
            File.WriteAllText(broken, "not,word,counts\r\n1,2,3\r\n");
            File.WriteAllText(Path.Combine(_dir, "settings.json"), JsonSerializer.Serialize(new { WordCountsPath = broken }));
            var vm = await CreateAsync();
            Assert.IsFalse(vm.Counts.IsLoaded);
            Assert.AreEqual(StatusKind.Warning, vm.StatusKind, vm.StatusText);
            StringAssert.Contains(vm.StatusText, "Could not load word counts from broken.csv: ");
            StringAssert.Contains(vm.StatusText, "Working without counts; choose a file with File > Open Word Counts.");
            Assert.AreEqual(0, _dialogs.Errors.Count, "Starting without word counts should not pop up an error.");

            // With none in use, a failed open has nothing to keep.
            _dialogs.FileToPick = broken;
            await vm.OpenWordCountsCommand.ExecuteAsync();
            StringAssert.EndsWith(vm.StatusText, "Working without counts; choose a file with File > Open Word Counts.");

            _dialogs.FileToPick = TestData.CensusPath;
            await vm.OpenWordCountsCommand.ExecuteAsync();
            Assert.IsTrue(vm.Counts.IsLoaded);
            Assert.AreEqual(StatusKind.Success, vm.StatusKind, vm.StatusText);
        }

        [TestMethod]
        public async Task PrimaryListShowsBucketThenHeadedGroups() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "Michael";
            Assert.AreEqual("michel", vm.PrimaryHeader.Key);
            Assert.AreEqual(new ListLine("", "michel", vm.PrimaryLines[0].Suffix, TextEmphasis.Italic), vm.PrimaryLines[0]);
            Assert.AreEqual(new ListLine("  ", "michael", vm.PrimaryLines[1].Suffix, TextEmphasis.Bold), vm.PrimaryLines[1]);
            var groupLine = vm.PrimaryLines.Single(l => l.Emphasized == "mike" && l.Emphasis == TextEmphasis.Italic);
            Assert.AreEqual(new NamePick(null, "mike"), groupLine.Pick);
            Assert.IsTrue(vm.IsAddMode);
            Assert.AreEqual("New grouping", vm.EditHeading);
        }

        [TestMethod]
        public async Task GroupsAreOrderedByReasonSimilarityThenPopulation() {
            File.AppendAllText(_groupingsPath,
                "michel,miguel,0.80,Cultural,michael,miguel,\r\n"
                + "michel,mik,0.80,Nickname,michael,mick,\r\n"
                + "michel,miky,0.80,Nickname,michael,mickey,\r\n"
                + "michel,mikel,0.80,Spelling,michael,mikhail,\r\n");
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            string[] order = vm.PrimaryLines.Where(l => l.Emphasis == TextEmphasis.Italic).Skip(1).Select(l => l.Emphasized).ToArray();
            // Spelling first; then Nickname by similarity (mike 0.90), then by population (miky > mik).
            CollectionAssert.AreEqual(new[] { "mikel", "mike", "miky", "mik", "miguel" }, order);
            Assert.IsFalse(vm.PrimaryLines.Any(l => l.IsDerived), "no member of the group in the right pane");
        }

        [TestMethod]
        public async Task SharedGroupSimilarityIsShownUnderEachOtherMember() {
            File.AppendAllText(_groupingsPath,
                "michel,mik,0.80,Nickname,michael,mick,\r\n"
                + "michel,mikel,0.95,Spelling,michael,mikhail,\r\n");
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "mick";
            var derived = vm.PrimaryLines.Where(l => l.IsDerived).Select(l => l.Text).ToArray();
            CollectionAssert.AreEqual(new[] {
                "  mikel ↔ mik = 0.76  (0.95 × 0.80)",
                "  mike ↔ mik = 0.72  (0.90 × 0.80)",
            }, derived);
            int mikel = vm.PrimaryLines.ToList().FindIndex(l => l.Emphasized == "mikel" && l.Emphasis == TextEmphasis.Italic);
            Assert.IsTrue(vm.PrimaryLines[mikel + 1].IsDerived, "the similarity line follows its group line");
            Assert.IsNull(vm.PrimaryLines[mikel + 1].Pick);

            vm.SecondaryInput = "michael";
            Assert.IsFalse(vm.PrimaryLines.Any(l => l.IsDerived), "the main key itself is not a member");
        }

        [TestMethod]
        public async Task TheSimilarityArrowsStepToMultiplesOfPointZeroFiveWithinRange() {
            var vm = await CreateAsync();
            vm.Reason = GroupingReason.Nickname;
            Assert.AreEqual("0.90", vm.SimilarityText);
            vm.StepSimilarity(up: true);
            Assert.AreEqual("0.95", vm.SimilarityText);
            vm.StepSimilarity(up: true);
            vm.StepSimilarity(up: true);
            Assert.AreEqual("1.00", vm.SimilarityText, "stops at 1.00");
            vm.SimilarityText = "0.92";
            vm.StepSimilarity(up: true);
            Assert.AreEqual("0.95", vm.SimilarityText, "up to the next multiple");
            vm.SimilarityText = "0.92";
            vm.StepSimilarity(up: false);
            Assert.AreEqual("0.90", vm.SimilarityText, "down to the next multiple");
            vm.StepSimilarity(up: false);
            Assert.AreEqual("0.85", vm.SimilarityText);
            vm.SimilarityText = "0.08";
            vm.StepSimilarity(up: false);
            Assert.AreEqual("0.05", vm.SimilarityText, "stops at 0.05");
            vm.StepSimilarity(up: false);
            Assert.AreEqual("0.05", vm.SimilarityText);
            vm.SimilarityText = "0.03";
            vm.StepSimilarity(up: false);
            Assert.AreEqual("0.03", vm.SimilarityText, "a similarity below 0.05 is left alone going down");
            vm.SimilarityText = "0.876";
            vm.StepSimilarity(up: true);
            Assert.AreEqual("0.90", vm.SimilarityText, "up from a number with more than two decimals");
            vm.SimilarityText = "0.899";
            vm.StepSimilarity(up: true);
            Assert.AreEqual("0.95", vm.SimilarityText, "rounded to two decimals first");
            vm.SimilarityText = "abc";
            vm.StepSimilarity(up: false);
            Assert.AreEqual("0.85", vm.SimilarityText, "invalid text steps from the reason's default");
        }

        [TestMethod]
        public async Task TheMouseWheelStepsTheSimilarityByPointZeroOneWithinRange() {
            var vm = await CreateAsync();
            vm.SimilarityText = "0.92";
            vm.StepSimilarity(up: true, GrouperViewModel.SimilarityFineStep);
            Assert.AreEqual("0.93", vm.SimilarityText);
            vm.StepSimilarity(up: false, GrouperViewModel.SimilarityFineStep);
            vm.StepSimilarity(up: false, GrouperViewModel.SimilarityFineStep);
            Assert.AreEqual("0.91", vm.SimilarityText);
            vm.SimilarityText = "1.00";
            vm.StepSimilarity(up: true, GrouperViewModel.SimilarityFineStep);
            Assert.AreEqual("1.00", vm.SimilarityText, "stops at 1.00");
            vm.SimilarityText = "0.02";
            vm.StepSimilarity(up: false, GrouperViewModel.SimilarityFineStep);
            vm.StepSimilarity(up: false, GrouperViewModel.SimilarityFineStep);
            Assert.AreEqual("0.01", vm.SimilarityText, "stops at 0.01");
            vm.Reason = GroupingReason.Nickname;
            vm.SimilarityText = "0.004";
            vm.StepSimilarity(up: false, GrouperViewModel.SimilarityFineStep);
            Assert.AreEqual("0.89", vm.SimilarityText, "a number that rounds to 0 steps from the reason's default");
        }

        [TestMethod]
        public async Task AddSavesRowAndSwitchesToEditingIt() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "mike";
            vm.SecondaryInput = "michael";
            Assert.AreEqual(StatusKind.Warning, vm.StatusKind);
            StringAssert.Contains(vm.StatusText, "michel → mike (Nickname, 0.90) already exists: this pair the other way round");

            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "Mickey";
            vm.Reason = GroupingReason.Cultural;
            Assert.AreEqual("0.85", vm.SimilarityText);
            vm.SimilarityText = "0.75";
            vm.Note = " often alone ";
            await vm.AddCommand.ExecuteAsync();

            Assert.AreEqual(StatusKind.Success, vm.StatusKind, vm.StatusText);
            Assert.AreEqual(new GroupingRow("michel", "miky", 0.75m, GroupingReason.Cultural, "michael", "mickey", "often alone", Today),
                Groupings.Open(_groupingsPath).Rows[1], "a row the user adds is reviewed");
            Assert.IsTrue(vm.IsEditMode);
            Assert.AreEqual("often alone", vm.Note);
            Assert.AreEqual("Reviewed 2026-12-10", vm.ReviewedText);
            Assert.IsFalse(vm.SaveCommand.CanExecute(null), "unchanged and already reviewed");
        }

        [TestMethod]
        public async Task ClickingAGroupOrItsWordEditsThatGrouping() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            await vm.SelectLineCommand.ExecuteAsync(vm.PrimaryLines.Single(l => l.Emphasized == "mike" && l.Emphasis == TextEmphasis.Italic));
            Assert.AreEqual("mike", vm.SecondaryInput);
            Assert.IsTrue(vm.IsEditMode);
            Assert.AreEqual("Editing michel (michael) \u2192 mike (mike)", vm.EditHeading);
            Assert.AreEqual(GroupingReason.Nickname, vm.Reason);
            Assert.AreEqual("0.90", vm.SimilarityText);
            Assert.AreEqual("Reviewed", vm.SaveButtonText);
            Assert.IsTrue(vm.SaveCommand.CanExecute(null), "an unreviewed row can be marked reviewed");
            Assert.AreEqual("Not reviewed", vm.ReviewedText);
            Assert.AreEqual("", vm.StatusText);

            var word = vm.PrimaryLines.First(l => l.Text.StartsWith("  micke ", StringComparison.Ordinal));
            await vm.SelectLineCommand.ExecuteAsync(word);
            Assert.AreEqual("micke", vm.SecondaryInput);
            Assert.AreEqual("michael", vm.PrimaryInput);
            Assert.IsTrue(vm.IsEditMode);
            Assert.IsNull(vm.PrimaryLines[1].Pick, "the primary's own words fill in nothing");
        }

        [TestMethod]
        public async Task ClickingAContainingGroupFillsBothNames() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "mike";
            await vm.SelectLineCommand.ExecuteAsync(vm.PrimaryMemberOf.Single());
            Assert.AreEqual("michael", vm.PrimaryInput);
            Assert.AreEqual("mike", vm.SecondaryInput);
            Assert.IsTrue(vm.IsEditMode);
        }

        [TestMethod]
        public async Task SaveIsEnabledByChangesAndSavesThem() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "mike";
            vm.Reason = GroupingReason.Spelling;
            Assert.AreEqual("0.90", vm.SimilarityText, "editing keeps the similarity when the reason changes");
            Assert.AreEqual("Save", vm.SaveButtonText);
            vm.Reason = GroupingReason.Nickname;
            Assert.AreEqual("Reviewed", vm.SaveButtonText, "back to the saved values");

            vm.SimilarityText = "0.95";
            vm.Note = "n";
            await vm.SaveCommand.ExecuteAsync();
            Assert.AreEqual(new GroupingRow("michel", "mike", 0.95m, GroupingReason.Nickname, "michael", "mike", "n", Today),
                Groupings.Open(_groupingsPath).Rows[0], "saving a change reviews the row");
            Assert.IsFalse(vm.HasUnsavedChanges);
            Assert.IsFalse(vm.SaveCommand.CanExecute(null));
            Assert.AreEqual("Reviewed", vm.SaveButtonText);
            Assert.AreEqual("Reviewed 2026-12-10", vm.ReviewedText);
            Assert.AreEqual("Saved michel → mike reviewed 2026-12-10 (.bak saved).", vm.StatusText);

            vm.SimilarityText = "0.90";
            Assert.IsTrue(vm.SaveCommand.CanExecute(null), "a reviewed row can still be changed");
        }

        // groups.csv with five mappings, two of them reviewed.
        private void WriteReviewFile() => File.WriteAllText(_groupingsPath,
            "main,simplified,similarity,reason,main_example,example,note,reviewed\r\n"
            + "michel,mike,0.90,Nickname,michael,mike,,\r\n"
            + "michel,mik,0.80,Nickname,michael,mick,,2026-12-01\r\n"
            + "jon,jony,0.80,Nickname,john,johnny,,\r\n"
            + "jon,jak,0.70,Nickname,john,jack,,\r\n"
            + "wiliam,bil,0.90,Nickname,william,bill,,2026-12-02\r\n");

        [TestMethod]
        public async Task TheReviewListShowsUnreviewedMappingsByExampleWords() {
            WriteReviewFile();
            var vm = await CreateAsync();
            Assert.IsFalse(vm.IsReviewListVisible);
            Assert.IsTrue(vm.ShowUnreviewedOnly);
            CollectionAssert.AreEqual(new[] { "john → jack", "john → johnny", "michael → mike" }, vm.ReviewItems.Select(i => i.Names).ToArray());
            Assert.AreEqual("3 of 5 unreviewed", vm.ReviewSummary);
            Assert.AreEqual("jon → jak · Nickname 0.70", vm.ReviewItems[0].Details);

            vm.ShowAllMappings = true;
            Assert.IsFalse(vm.ShowUnreviewedOnly);
            CollectionAssert.AreEqual(new[] { "john → jack", "john → johnny", "michael → mick", "michael → mike", "william → bill" },
                vm.ReviewItems.Select(i => i.Names).ToArray());
            Assert.AreEqual("michel → mik · Nickname 0.80 · reviewed 2026-12-01", vm.ReviewItems[2].Details);
            Assert.IsTrue(vm.ReviewItems[2].IsReviewed);

            vm.IsReviewListVisible = true;
            var again = await CreateAsync();
            Assert.IsTrue(again.IsReviewListVisible, "remembered");
            Assert.IsTrue(again.ShowAllMappings, "remembered");
        }

        [TestMethod]
        public async Task ReviewingMovesToTheNextUnreviewedMapping() {
            WriteReviewFile();
            var vm = await CreateAsync();
            await vm.ToggleReviewListCommand.ExecuteAsync();
            Assert.IsTrue(vm.IsReviewListVisible);

            await vm.SelectReviewItemCommand.ExecuteAsync(vm.ReviewItems[1]);
            Assert.AreEqual("john", vm.PrimaryInput);
            Assert.AreEqual("johnny", vm.SecondaryInput);
            Assert.AreEqual("john → johnny", vm.CurrentReviewItem!.Names);
            Assert.AreEqual("Reviewed", vm.SaveButtonText);

            // Unchanged: Reviewed marks it, and the next unreviewed mapping follows.
            await vm.SaveCommand.ExecuteAsync();
            Assert.AreEqual(Today, Groupings.Open(_groupingsPath).Find("jon", "jony")!.Reviewed);
            Assert.AreEqual("michael → mike", vm.CurrentReviewItem!.Names);
            Assert.AreEqual("mike", vm.SecondaryInput);
            CollectionAssert.AreEqual(new[] { "john → jack", "michael → mike" }, vm.ReviewItems.Select(i => i.Names).ToArray());
            Assert.AreEqual("2 of 5 unreviewed", vm.ReviewSummary);
            StringAssert.StartsWith(vm.StatusText, "Marked jon → jony reviewed 2026-12-10");

            // Changed: Save saves and reviews it, and the next unreviewed one (wrapping around) follows.
            vm.SimilarityText = "0.95";
            Assert.AreEqual("Save", vm.SaveButtonText);
            await vm.SaveCommand.ExecuteAsync();
            var mike = Groupings.Open(_groupingsPath).Find("michel", "mike")!;
            Assert.AreEqual((0.95m, (DateOnly?)Today), (mike.Similarity, mike.Reviewed));
            Assert.AreEqual("john → jack", vm.CurrentReviewItem!.Names);

            await vm.SaveCommand.ExecuteAsync();
            Assert.AreEqual("All 5 reviewed", vm.ReviewSummary);
            Assert.AreEqual(0, vm.ReviewItems.Count);
            StringAssert.EndsWith(vm.StatusText, "Every mapping has been reviewed.");
            Assert.AreEqual("jack", vm.SecondaryInput, "nothing left to move to");

            // Mark Unreviewed puts it back on the list.
            Assert.IsTrue(vm.MarkUnreviewedCommand.CanExecute(null));
            await vm.MarkUnreviewedCommand.ExecuteAsync();
            Assert.IsNull(Groupings.Open(_groupingsPath).Find("jon", "jak")!.Reviewed);
            Assert.AreEqual("john → jack", vm.ReviewItems.Single().Names);
            Assert.AreEqual(vm.ReviewItems.Single(), vm.CurrentReviewItem);
            Assert.IsFalse(vm.MarkUnreviewedCommand.CanExecute(null));
        }

        [TestMethod]
        public async Task SavingWithoutTheReviewListStaysOnTheRow() {
            WriteReviewFile();
            var vm = await CreateAsync();
            vm.PrimaryInput = "john";
            vm.SecondaryInput = "johnny";
            await vm.SaveCommand.ExecuteAsync();
            Assert.AreEqual("johnny", vm.SecondaryInput);
            Assert.AreEqual(Today, Groupings.Open(_groupingsPath).Find("jon", "jony")!.Reviewed);
        }

        [TestMethod]
        public async Task PickingFromTheReviewListAsksBeforeDiscardingEdits() {
            WriteReviewFile();
            var vm = await CreateAsync();
            await vm.SelectReviewItemCommand.ExecuteAsync(vm.ReviewItems[0]);
            vm.SimilarityText = "0.60";
            _dialogs.ConfirmResult = false;
            await vm.SelectReviewItemCommand.ExecuteAsync(vm.ReviewItems[2]);
            Assert.AreEqual("jack", vm.SecondaryInput);
            Assert.AreEqual("0.60", vm.SimilarityText);
            Assert.AreEqual("john → jack", vm.CurrentReviewItem!.Names);
        }

        [TestMethod]
        public async Task NewMappingsAreIngestedAtStartupAskingBeforeReplacing() {
            WriteReviewFile();
            File.WriteAllText(NewMappingsPath,
                "main,simplified,similarity,reason,main_example,example,note\r\n"
                + "jon,jo,0.85,Nickname,john,jo,\r\n"                // new
                + "michel,mike,0.90,Nickname,michael,mike,\r\n"      // already present
                + "michel,mik,0.75,Nickname,michael,mick,\r\n"       // changes a reviewed row: replace
                + "wiliam,bil,0.80,Nickname,william,bill,\r\n");     // changes a reviewed row: keep existing
            _dialogs.ConfirmAnswers.Enqueue(true);
            _dialogs.ConfirmAnswers.Enqueue(false);
            var vm = await CreateAsync();

            Assert.AreEqual(2, _dialogs.Questions.Count);
            Assert.AreEqual(("Replace Mapping?", "Replace"), (_dialogs.Questions[0].Title, _dialogs.Questions[0].ConfirmText));
            StringAssert.Contains(_dialogs.Questions[0].Message, "Existing: Nickname, 0.80, examples michael → mick, reviewed 2026-12-01");
            StringAssert.Contains(_dialogs.Questions[0].Message, "New:      Nickname, 0.75, examples michael → mick, not reviewed");

            var rows = Groupings.Open(_groupingsPath);
            Assert.AreEqual(6, rows.Rows.Count);
            Assert.IsNull(rows.Find("jon", "jo")!.Reviewed);
            Assert.AreEqual((0.75m, (DateOnly?)null), (rows.Find("michel", "mik")!.Similarity, rows.Find("michel", "mik")!.Reviewed));
            Assert.AreEqual((0.90m, (DateOnly?)new DateOnly(2026, 12, 2)), (rows.Find("wiliam", "bil")!.Similarity, rows.Find("wiliam", "bil")!.Reviewed));
            Assert.IsFalse(File.Exists(NewMappingsPath));
            Assert.IsTrue(File.Exists(NewMappingsPath + ".bak"));
            Assert.AreEqual(StatusKind.Success, vm.StatusKind, vm.StatusText);
            StringAssert.Contains(vm.StatusText, "Ingested groups.new.csv: 1 added, 1 replaced, 1 already present, 1 not applied (existing kept) (.bak saved). It is kept as groups.new.csv.bak.");
            Assert.AreEqual("5 of 6 unreviewed", vm.ReviewSummary, "only bill keeps its review");
            Assert.IsFalse(vm.NewMappingsAvailable);
        }

        [TestMethod]
        public async Task IngestNewMappingsIsEnabledOnlyWhenThereAreSome() {
            var vm = await CreateAsync();
            Assert.IsFalse(vm.IngestNewMappingsCommand.CanExecute(null));
            File.WriteAllText(NewMappingsPath, "main,simplified,similarity,reason,main_example,example,note\r\n");
            vm.RefreshNewMappingsAvailable();
            Assert.IsFalse(vm.IngestNewMappingsCommand.CanExecute(null), "only a header");

            File.AppendAllText(NewMappingsPath, "michel,miky,0.85,Nickname,michael,mickey,\r\n");
            vm.RefreshNewMappingsAvailable();
            Assert.IsTrue(vm.IngestNewMappingsCommand.CanExecute(null));
            await vm.IngestNewMappingsCommand.ExecuteAsync();
            Assert.IsNotNull(Groupings.Open(_groupingsPath).Find("michel", "miky"));
            StringAssert.StartsWith(vm.StatusText, "Ingested groups.new.csv: 1 added");
            Assert.IsFalse(vm.IngestNewMappingsCommand.CanExecute(null));
            Assert.AreEqual(0, _dialogs.ConfirmCount);
        }

        [TestMethod]
        public async Task AnInvalidNewMappingsFileIsNotIngested() {
            var vm = await CreateAsync();
            string before = File.ReadAllText(_groupingsPath);
            File.WriteAllText(NewMappingsPath, "main,simplified,similarity,reason\r\nmichel,miky,0.85,Nickname\r\njon,jon,0.85,Nickname\r\n");
            vm.RefreshNewMappingsAvailable();
            await vm.IngestNewMappingsCommand.ExecuteAsync();
            Assert.AreEqual(3, _dialogs.RowErrorDialogs.Single().Single().LineNumber);
            Assert.AreEqual(StatusKind.Error, vm.StatusKind);
            Assert.AreEqual(before, File.ReadAllText(_groupingsPath), "nothing was added");
            Assert.IsTrue(File.Exists(NewMappingsPath), "left for fixing");
        }

        [TestMethod]
        public async Task ASecondSaveOrAddRightAfterTheFirstIsIgnored() {
            WriteReviewFile();
            var vm = await CreateAsync();
            long now = 0;
            vm.Milliseconds = () => now;
            await vm.ToggleReviewListCommand.ExecuteAsync();
            await vm.SelectReviewItemCommand.ExecuteAsync(vm.ReviewItems[1]);
            await vm.SaveCommand.ExecuteAsync();
            Assert.AreEqual("michael → mike", vm.CurrentReviewItem!.Names);

            now += GrouperViewModel.RepeatClickMilliseconds - 1;
            await vm.SaveCommand.ExecuteAsync();
            Assert.IsNull(Groupings.Open(_groupingsPath).Find("michel", "mike")!.Reviewed, "a double click does not review the next one too");
            Assert.AreEqual("michael → mike", vm.CurrentReviewItem!.Names);

            now += 1;
            await vm.SaveCommand.ExecuteAsync();
            Assert.AreEqual(Today, Groupings.Open(_groupingsPath).Find("michel", "mike")!.Reviewed, "a later click does");
        }

        [TestMethod]
        public async Task DeletingWhileReviewingMovesToTheNextUnreviewedMapping() {
            WriteReviewFile();
            var vm = await CreateAsync();
            await vm.ToggleReviewListCommand.ExecuteAsync();
            _dialogs.ConfirmResult = true;

            await vm.SelectReviewItemCommand.ExecuteAsync(vm.ReviewItems[1]);
            Assert.AreEqual("john → johnny", vm.CurrentReviewItem!.Names);
            await vm.DeleteCommand.ExecuteAsync();
            Assert.IsNull(Groupings.Open(_groupingsPath).Find("jon", "jony"));
            Assert.AreEqual("michael → mike", vm.CurrentReviewItem!.Names, "the next unreviewed mapping follows");
            Assert.AreEqual(("michael", "mike"), (vm.PrimaryInput, vm.SecondaryInput));
            Assert.IsTrue(vm.IsEditMode);
            StringAssert.StartsWith(vm.StatusText, "Deleted jon → jony");

            await vm.DeleteCommand.ExecuteAsync();
            Assert.AreEqual("john → jack", vm.CurrentReviewItem!.Names, "wrapping around");

            await vm.DeleteCommand.ExecuteAsync();
            Assert.AreEqual(0, vm.ReviewItems.Count);
            Assert.AreEqual(("", ""), (vm.PrimaryInput, vm.SecondaryInput), "nothing left to review, so the names are cleared");
            Assert.IsNull(vm.CurrentReviewItem);
            Assert.IsFalse(vm.IsEditMode);
            StringAssert.EndsWith(vm.StatusText, "Every mapping has been reviewed.");
        }

        // Writes a group headed by stefan's key with steven's key (Spelling) and steve's key (Nickname), then
        // reloads; returns the three keys. The keys come from the word counts, so they are looked up first.
        private async Task<(string Stefan, string Steven, string Steve)> WriteStefanGroupAsync(GrouperViewModel vm, string extraRows = "") {
            string stefan = vm.Counts.GetKey("stefan"), steven = vm.Counts.GetKey("steven"), steve = vm.Counts.GetKey("steve");
            Assert.AreEqual(3, new[] { stefan, steven, steve }.Distinct().Count(), "three different keys");
            Assert.IsTrue(vm.Counts.GetBucket(steven)[0].Popularity > vm.Counts.GetBucket(stefan)[0].Popularity,
                "the test expects steven to be more popular than stefan");
            File.AppendAllText(_groupingsPath,
                $"{stefan},{steven},0.95,Spelling,stefan,steven,a note\r\n"
                + $"{stefan},{steve},0.90,Nickname,stefan,steve,\r\n" + extraRows);
            await vm.ReloadCommand.ExecuteAsync();
            return (stefan, steven, steve);
        }

        [TestMethod]
        public async Task SwitchMakesTheSpellingMemberHeadTheWholeGroup() {
            var vm = await CreateAsync();
            var (stefan, steven, steve) = await WriteStefanGroupAsync(vm);
            string stevenWord = vm.Counts.GetBucket(steven)[0].Word;
            vm.PrimaryInput = "stefan";
            Assert.IsNotNull(vm.PopulationNote, "steven is more popular than the primary");
            Assert.AreEqual(stevenWord, vm.PopulationNote.Emphasized);
            StringAssert.StartsWith(vm.PopulationNote.Suffix, " has the highest population in the group: ");
            Assert.AreEqual(new NamePick(null, stevenWord), vm.PopulationNote.Pick);
            Assert.IsFalse(vm.CanSwitch, "no name to group yet");

            vm.SecondaryInput = "steve";
            Assert.IsFalse(vm.CanSwitch, "a Nickname grouping cannot be switched");
            await vm.SelectLineCommand.ExecuteAsync(vm.PopulationNote);
            Assert.AreEqual(stevenWord, vm.SecondaryInput, "clicking the note picks the more popular name");
            Assert.IsTrue(vm.CanSwitch);
            Assert.IsTrue(vm.SwitchCommand.CanExecute(null));

            _dialogs.ConfirmResult = true;
            await vm.SwitchCommand.ExecuteAsync();
            var question = _dialogs.Questions.Single();
            Assert.AreEqual(("Switch Primary", "Switch"), (question.Title, question.ConfirmText));
            StringAssert.StartsWith(question.Message, $"Make {steven} the primary of the group instead of {stefan}?");
            StringAssert.Contains(question.Message, $"and 1 other mapping will move from {stefan} to {steven}.");
            Assert.IsFalse(question.Message.Contains("lower-population", StringComparison.Ordinal), "steven is the most popular");

            var file = Groupings.Open(_groupingsPath);
            Assert.IsFalse(file.IsMain(stefan));
            Assert.AreEqual(new GroupingRow(steven, stefan, 0.95m, GroupingReason.Spelling, "steven", "stefan", "a note", Today),
                file.Find(steven, stefan));
            Assert.AreEqual(new GroupingRow(steven, steve, 0.90m, GroupingReason.Nickname, "steven", "steve", ""), file.Find(steven, steve),
                "moved, keeping its review date");
            Assert.IsNotNull(file.Find("michel", "mike"), "other groups are not changed");
            Assert.AreEqual((steven, stefan), (vm.Counts.GetKey(vm.PrimaryInput), vm.Counts.GetKey(vm.SecondaryInput)));
            Assert.IsTrue(vm.IsEditMode);
            Assert.IsNull(vm.PopulationNote, "the most popular name now heads the group");
            StringAssert.StartsWith(vm.StatusText, $"{steven} now heads the group: 2 mappings changed");

            // Switching back would make the less popular name the primary: the question says so, with both populations.
            _dialogs.ConfirmResult = false;
            await vm.SwitchCommand.ExecuteAsync();
            string back = _dialogs.Questions[1].Message;
            StringAssert.Contains(back, "This makes a lower-population name the primary:");
            StringAssert.Contains(back, $"{vm.Counts.GetBucket(stefan)[0].Word} ({stefan}): {vm.Counts.GetBucket(stefan)[0].Popularity:N0}, the new primary");
            StringAssert.Contains(back, $"{stevenWord} ({steven}): {vm.Counts.GetBucket(steven)[0].Popularity:N0}, the highest in the group");
            Assert.IsFalse(Groupings.Open(_groupingsPath).IsMain(stefan), "canceled, so nothing changed");
        }

        [TestMethod]
        public async Task AddingASpellingGroupingToALessPopularPrimaryWarns() {
            var vm = await CreateAsync();
            var (stefan, steven, steve) = (vm.Counts.GetKey("stefan"), vm.Counts.GetKey("steven"), vm.Counts.GetKey("steve"));
            string Pop(string key) => vm.Counts.GetBucket(key)[0].Popularity.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            string stefanWord = vm.Counts.GetBucket(stefan)[0].Word, stevenWord = vm.Counts.GetBucket(steven)[0].Word;

            vm.PrimaryInput = "stefan";
            vm.SecondaryInput = "steven";
            Assert.AreEqual(StatusKind.Warning, vm.StatusKind);
            Assert.AreEqual($"Warning: {stevenWord} ({Pop(steven)}) is more popular than {stefanWord} ({Pop(stefan)}). "
                + $"Consider making {stevenWord} the primary (allowed).", vm.StatusText);

            vm.Reason = GroupingReason.Nickname;
            Assert.AreEqual(("", StatusKind.None), (vm.StatusText, vm.StatusKind), "only for Spelling");
            vm.Reason = GroupingReason.Spelling;
            StringAssert.StartsWith(vm.StatusText, $"Warning: {stevenWord} (");

            vm.SecondaryInput = "";
            vm.PrimaryInput = "steven";
            vm.SecondaryInput = "stefan";
            Assert.AreEqual(StatusKind.None, vm.StatusKind, "the primary is the more popular one");

            // The member heads a group and is more popular: one combined warning. The primary is also a member
            // of another group: that warning still shows on its own line.
            File.AppendAllText(_groupingsPath, $"{steven},{steve},0.90,Nickname,steven,steve,\r\n"
                + $"{steve},{stefan},0.80,Nickname,steve,stefan,\r\n");
            await vm.ReloadCommand.ExecuteAsync();
            vm.PrimaryInput = "stefan";
            vm.SecondaryInput = "steven";
            CollectionAssert.AreEqual(new[] {
                $"Warning: '{steven}' already heads a group and {stevenWord} is more popular ({Pop(steven)} vs {Pop(stefan)} for {stefanWord}). "
                    + $"Consider grouping {stefanWord} to {stevenWord} instead (allowed).",
                $"Warning: '{stefan}' is already a member of another group. Prefer grouping to the canonical key (allowed).",
            }, vm.StatusText.Split(Environment.NewLine));

            // Already grouped the other way round: that is said instead of suggesting it.
            vm.SecondaryInput = "";
            vm.PrimaryInput = "steve";
            vm.SecondaryInput = "steven";
            vm.Reason = GroupingReason.Spelling;
            StringAssert.StartsWith(vm.StatusText, $"Warning: {steven} → {steve} (Nickname, 0.90) already exists: this pair the other way round (allowed).");
            Assert.IsFalse(vm.StatusText.Contains("Consider", StringComparison.Ordinal));
        }

        [TestMethod]
        public async Task SwitchIsRefusedWhenTheNewHeadAlreadyHeadsAMember() {
            var vm = await CreateAsync();
            // steven already heads a row for steve, which stefan's group also has.
            var (stefan, steven, steve) = await WriteStefanGroupAsync(vm,
                $"{vm.Counts.GetKey("steven")},{vm.Counts.GetKey("steve")},0.90,Nickname,steven,steve,\r\n");
            string before = File.ReadAllText(_groupingsPath);
            vm.PrimaryInput = "stefan";
            vm.SecondaryInput = "steven";
            await vm.SwitchCommand.ExecuteAsync();
            Assert.AreEqual(0, _dialogs.ConfirmCount, "refused before asking");
            Assert.AreEqual(StatusKind.Error, vm.StatusKind);
            StringAssert.StartsWith(vm.StatusText, $"Cannot switch: {steven} already heads a group with {steve}, also in the group {stefan} heads.");
            Assert.AreEqual(before, File.ReadAllText(_groupingsPath));
        }

        [TestMethod]
        public async Task DeleteReturnsToAddMode() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "mike";
            _dialogs.ConfirmResult = false;
            await vm.DeleteCommand.ExecuteAsync();
            Assert.AreEqual(1, Groupings.Open(_groupingsPath).Rows.Count);

            _dialogs.ConfirmResult = true;
            await vm.DeleteCommand.ExecuteAsync();
            Assert.AreEqual(0, Groupings.Open(_groupingsPath).Rows.Count);
            Assert.IsTrue(vm.IsAddMode);
            Assert.AreEqual(GroupingReason.Spelling, vm.Reason);
            Assert.AreEqual("0.95", vm.SimilarityText);
        }

        [TestMethod]
        public async Task TypingAwayFromUnsavedEditsAsksFirst() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "mike";
            vm.SimilarityText = "0.70";

            _dialogs.ConfirmResult = false;
            vm.SecondaryInput = "mikey";
            Assert.AreEqual(1, _dialogs.ConfirmCount);
            Assert.AreEqual("mike", vm.SecondaryInput, "canceling undoes the typing");
            Assert.AreEqual("0.70", vm.SimilarityText, "and keeps the edits");
            Assert.IsTrue(vm.HasUnsavedChanges);

            // Typing a name that triggers a warning and canceling discard clears the stale warning.
            vm.PrimaryInput = "zebulon";
            Assert.AreEqual(2, _dialogs.ConfirmCount);
            Assert.AreEqual("michael", vm.PrimaryInput);
            Assert.AreEqual(StatusKind.None, vm.StatusKind);
            Assert.AreEqual("", vm.StatusText);

            _dialogs.ConfirmResult = true;
            vm.PrimaryInput = "john";
            Assert.AreEqual(3, _dialogs.ConfirmCount);
            Assert.AreEqual("john", vm.PrimaryInput);
            Assert.IsTrue(vm.IsAddMode);
            Assert.AreEqual("0.95", vm.SimilarityText);
            Assert.AreEqual(0.90m, Groupings.Open(_groupingsPath).Rows[0].Similarity, "nothing was saved");
        }

        [TestMethod]
        public async Task NoQuestionWithoutUnsavedEdits() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "mike";
            vm.SecondaryInput = "mikey";
            await vm.ReloadCommand.ExecuteAsync();
            Assert.AreEqual(0, _dialogs.ConfirmCount);
        }

        [TestMethod]
        public async Task ReloadAsksBeforeDiscardingEdits() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "mike";
            vm.Note = "draft";
            _dialogs.ConfirmResult = false;
            await vm.ReloadCommand.ExecuteAsync();
            Assert.AreEqual("draft", vm.Note);
            Assert.IsFalse(await vm.ConfirmDiscardAsync());
        }

        [TestMethod]
        public async Task AddRejectsBadSimilarityAndSameKeys() {
            var vm = await CreateAsync();
            vm.PrimaryInput = "michael";
            vm.SecondaryInput = "mickey";
            vm.SimilarityText = "1.2";
            await vm.AddCommand.ExecuteAsync();
            Assert.AreEqual(StatusKind.Error, vm.StatusKind);
            vm.SimilarityText = "0.80";
            vm.SecondaryInput = "michel";
            await vm.AddCommand.ExecuteAsync();
            Assert.AreEqual(StatusKind.Error, vm.StatusKind);
            Assert.AreEqual(1, Groupings.Open(_groupingsPath).Rows.Count);
        }

        [TestMethod]
        public async Task InvalidFileShowsRowErrorsAndKeepsThePreviousFileOpen() {
            var vm = await CreateAsync();
            string bad = Path.Combine(_dir, "bad.csv");
            File.WriteAllText(bad, "main,simplified,similarity,reason\r\njon,jony,0.80,Nickname\r\njon,jak,x,Nickname\r\n");
            _dialogs.FileToPick = bad;
            await vm.OpenGroupingsCommand.ExecuteAsync();

            var errors = _dialogs.RowErrorDialogs.Single();
            Assert.AreEqual(3, errors.Single().LineNumber);
            Assert.AreEqual("jon,jak,x,Nickname", errors.Single().RawText);
            Assert.AreEqual(_groupingsPath, vm.GroupingsPath);
            Assert.AreEqual(StatusKind.Error, vm.StatusKind);
        }

        [TestMethod]
        public async Task ReloadingTheOpenFileAfterItBecameInvalidClosesIt() {
            var vm = await CreateAsync();
            File.AppendAllText(_groupingsPath, "jon,jak,x,Nickname,,,\r\n");
            await vm.ReloadCommand.ExecuteAsync();
            Assert.AreEqual(1, _dialogs.RowErrorDialogs.Count);
            Assert.AreEqual("", vm.GroupingsPath);
            Assert.IsNull(vm.Groupings);
        }
    }

    [TestClass]
    public sealed class NameHeaderTests {
        private static readonly Lazy<WordCounts> Counts = new(() => WordCounts.Load(TestData.CensusPath));

        [TestMethod]
        public void ForKeyFormatsEmptyUnloadedMissingAndPresentBuckets() {
            Assert.AreEqual(NameHeader.None, NameHeader.ForKey(Counts.Value, ""));
            Assert.AreEqual(new NameHeader("michel", true, ""), NameHeader.ForKey(WordCounts.Empty, "michel"));
            Assert.AreEqual(new NameHeader("zzqxmissing", true, "(no count)"), NameHeader.ForKey(Counts.Value, "zzqxmissing"));
            var michel = NameHeader.ForKey(Counts.Value, "michel");
            Assert.AreEqual("michel", michel.Key);
            Assert.IsTrue(michel.HasKey);
            Assert.AreEqual("(3,669,884: 3,603,672g / 66,212f)", michel.Counts);
        }
    }
}
