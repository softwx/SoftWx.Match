// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>The Simplified Name Grouper's main window: two names, their buckets and groups, and the
    /// edit area for the grouping of the second name's key to the first's.</summary>
    /// <remarks>
    /// <para>All the window's behavior is here, with no UI types, so a view only lays out controls,
    /// binds them to these properties and commands, and implements <see cref="IDialogService"/>.</para>
    /// <para>The two names decide the edit area's mode. If their keys are already grouped, it edits that
    /// row (<see cref="IsEditMode"/>): Save and Delete. Otherwise it adds a new row (Add). Clicking a
    /// list line fills in the names (see <see cref="SelectLineCommand"/>). Changing the names, or opening
    /// another file, while a row has unsaved edits first asks whether to discard them.</para>
    /// <para>Saving or adding a row stamps it reviewed today: a person changing a row reviews it. The review
    /// list (<see cref="ReviewItems"/>) lists the mappings alphabetically by their example words, by default
    /// only the unreviewed ones. With it shown, Save (or Reviewed, for an unchanged row) moves on to the next
    /// unreviewed mapping.</para>
    /// <para>New mappings prepared outside the app go in a separate file (see <see cref="NewMappingsFile"/>)
    /// that is ingested when a groupings file is opened (including at startup and on reload) and on
    /// <see cref="IngestNewMappingsCommand"/>. A new mapping that would change an existing one is only
    /// applied if the user agrees.</para>
    /// </remarks>
    public sealed class GrouperViewModel : ToolViewModel {
        /// <summary>The app's name, used in the window title and the settings folder.</summary>
        public const string AppName = "Simplified Name Grouper";

        /// <summary>How soon after a Save or Reviewed another one is ignored, in milliseconds. With the review
        /// list shown, each moves on to the next unreviewed mapping and leaves the button enabled, so without
        /// this a double click, or a mouse button that bounces, would also review the next mapping.</summary>
        public const int RepeatClickMilliseconds = 400;

        /// <summary>The similarity's up and down arrows move it to the next multiple of this.</summary>
        public const decimal SimilarityStep = 0.05m;

        /// <summary>The mouse wheel moves the similarity to the next multiple of this.</summary>
        public const decimal SimilarityFineStep = 0.01m;

        private readonly NewMappingsIngester _ingester;
        private Groupings? _groupings;
        private GroupingRow? _editingRow;

        private string _primaryInput = "";
        private string _secondaryInput = "";
        private NameHeader _primaryHeader = NameHeader.None;
        private NameHeader _secondaryHeader = NameHeader.None;
        private IReadOnlyList<ListLine> _primaryLines = [];
        private IReadOnlyList<ListLine> _primaryMemberOf = [];
        private IReadOnlyList<ListLine> _secondaryLines = [];
        private IReadOnlyList<ListLine> _secondaryMemberOf = [];
        private GroupingReason _reason = GroupingReason.Spelling;
        private string _similarityText = DefaultSimilarityText(GroupingReason.Spelling);
        private string _note = "";
        private IReadOnlyList<ReviewItem> _reviewItems = [];
        private ReviewItem? _currentReviewItem;
        private string _reviewSummary = "";
        private bool _newMappingsAvailable;

        /// <summary>Creates the view model, loading the user's settings. Call <see cref="ToolViewModel.InitializeAsync"/>
        /// once the window is shown.</summary>
        /// <param name="dialogs">Shows the view's dialogs.</param>
        /// <param name="settingsPath">The settings file, or <see langword="null"/> for the user's
        /// default (see <see cref="AppSettings.GetFilePath"/>).</param>
        /// <param name="groupingsPathOverride">A groupings file to open instead of the remembered one,
        /// such as one given on the command line.</param>
        /// <param name="defaults">The default files, or <see langword="null"/> to read them from
        /// <see cref="DefaultFiles.FileName"/> at startup and on each reload.</param>
        public GrouperViewModel(IDialogService dialogs, string? settingsPath = null, string? groupingsPathOverride = null,
                DefaultFiles? defaults = null) : base(AppName, "SimplifiedNameGrouper", dialogs, settingsPath, defaults) {
            _ingester = new NewMappingsIngester(dialogs);
            if (!string.IsNullOrWhiteSpace(groupingsPathOverride)) {
                Settings.GroupingsPath = Path.GetFullPath(groupingsPathOverride);
            }

            NewGroupingsCommand = new RelayCommand(NewGroupingsAsync, () => !IsBusy);
            AddCommand = new RelayCommand(AddAsync, () => !IsBusy && !IsEditMode);
            SaveCommand = new RelayCommand(SaveAsync, () => !IsBusy && _editingRow != null && (HasUnsavedChanges || _editingRow.Reviewed == null));
            DeleteCommand = new RelayCommand(DeleteAsync, () => !IsBusy && IsEditMode);
            SelectLineCommand = new RelayCommand(p => SelectLineAsync(p as ListLine), () => !IsBusy);
            IngestNewMappingsCommand = new RelayCommand(IngestNewMappingsAsync, () => !IsBusy && NewMappingsAvailable);
            ToggleReviewListCommand = new RelayCommand(() => IsReviewListVisible = !IsReviewListVisible);
            SelectReviewItemCommand = new RelayCommand(p => SelectReviewItemAsync(p as ReviewItem), () => !IsBusy);
            MarkUnreviewedCommand = new RelayCommand(MarkUnreviewedAsync, () => !IsBusy && _editingRow?.Reviewed != null);
            SwitchCommand = new RelayCommand(SwitchAsync, () => !IsBusy && CanSwitch);
            BusyCommands = [.. BusyCommands, NewGroupingsCommand, AddCommand, SaveCommand, DeleteCommand, SelectLineCommand, IngestNewMappingsCommand,
                SelectReviewItemCommand, MarkUnreviewedCommand, SwitchCommand];
        }

        /// <summary>The primary name: the name whose key is the main key of the grouping.</summary>
        public string PrimaryInput {
            get => _primaryInput;
            set {
                string previous = _primaryInput;
                if (SetProperty(ref _primaryInput, value)) {
                    OnNamesTyped(() => SetProperty(ref _primaryInput, previous, nameof(PrimaryInput)));
                }
            }
        }

        /// <summary>The name to group: the name whose key is the grouping's member key.</summary>
        public string SecondaryInput {
            get => _secondaryInput;
            set {
                string previous = _secondaryInput;
                if (SetProperty(ref _secondaryInput, value)) {
                    OnNamesTyped(() => SetProperty(ref _secondaryInput, previous, nameof(SecondaryInput)));
                }
            }
        }

        /// <summary>The primary name's key and bucket counts.</summary>
        public NameHeader PrimaryHeader { get => _primaryHeader; private set => SetProperty(ref _primaryHeader, value); }

        /// <summary>The name to group's key and bucket counts.</summary>
        public NameHeader SecondaryHeader { get => _secondaryHeader; private set => SetProperty(ref _secondaryHeader, value); }

        /// <summary>The primary key's bucket words, then each group it heads with that group's words.</summary>
        public IReadOnlyList<ListLine> PrimaryLines { get => _primaryLines; private set => SetProperty(ref _primaryLines, value); }

        /// <summary>When a Spelling member of the primary key's group has a more popular canonical (most popular)
        /// word than the primary key's, a note naming the most popular one, such as <c>steven has the highest
        /// population in the group: 1,234, vs 567 for stefan.</c>; clicking it puts that word in the Name to
        /// Group box. Otherwise <see langword="null"/>, and so when no word counts are loaded.</summary>
        public ListLine? PopulationNote { get => _populationNote; private set => SetProperty(ref _populationNote, value); }
        private ListLine? _populationNote;

        /// <summary>Whether the two names are grouped by a Spelling row, so the name to group can be made the
        /// head of the primary key's group (see <see cref="SwitchCommand"/>).</summary>
        public bool CanSwitch => _editingRow is { Reason: GroupingReason.Spelling };

        /// <summary>Makes the name to group the head of the primary key's group: asks first (saying so when
        /// another name in the group is more popular), then reverses their row and moves the group's other
        /// rows (see <see cref="Groupings.SwitchMain"/>), and swaps the two names. Refused if the name to
        /// group already heads a row for one of the group's members. Enabled when <see cref="CanSwitch"/>.</summary>
        public RelayCommand SwitchCommand { get; }

        /// <summary>The groups the primary key is a member of.</summary>
        public IReadOnlyList<ListLine> PrimaryMemberOf { get => _primaryMemberOf; private set => SetProperty(ref _primaryMemberOf, value); }

        /// <summary>The name to group's bucket words.</summary>
        public IReadOnlyList<ListLine> SecondaryLines { get => _secondaryLines; private set => SetProperty(ref _secondaryLines, value); }

        /// <summary>The groups the name to group's key is a member of.</summary>
        public IReadOnlyList<ListLine> SecondaryMemberOf { get => _secondaryMemberOf; private set => SetProperty(ref _secondaryMemberOf, value); }

        /// <summary>Whether the two names' keys are already grouped, so the edit area edits that row.</summary>
        public bool IsEditMode => _editingRow != null;

        /// <summary>Whether the edit area adds a new grouping (the opposite of <see cref="IsEditMode"/>).</summary>
        public bool IsAddMode => _editingRow == null;

        /// <summary>The edit area's heading: the row being edited, such as
        /// <c>Editing viktoria (victoria) → viky (vicki)</c>, or <c>New grouping</c>.</summary>
        public string EditHeading => _editingRow is { } row
            ? $"Editing {GroupingLines.Describe(row.Main, row.MainExample)} → {GroupingLines.Describe(row.Simplified, row.Example)}"
            : "New grouping";

        /// <summary>Whether the row being edited has changes that are not saved.</summary>
        public override bool HasUnsavedChanges => _editingRow is { } row
            && (Reason != row.Reason || Note.Trim() != row.Note
                || !GroupingRow.TryParseSimilarity(SimilarityText, out decimal similarity) || similarity != row.Similarity);

        /// <summary>The text of the edit area's Save button: <c>Save</c> when the row has changes, otherwise
        /// <c>Reviewed</c> (which marks an unchanged row reviewed today; disabled if it already is).</summary>
        public string SaveButtonText => HasUnsavedChanges ? "Save" : "Reviewed";

        /// <summary>When the row being edited was reviewed, such as <c>Reviewed 2026-12-10</c>, or
        /// <c>Not reviewed</c>; empty when adding.</summary>
        public string ReviewedText => _editingRow is not { } row ? ""
            : row.Reviewed is { } date ? $"Reviewed {GroupingRow.FormatReviewed(date)}" : "Not reviewed";

        /// <summary>Today's date, for review dates. Tests replace it.</summary>
        internal Func<DateOnly> Today { get; set; } = () => DateOnly.FromDateTime(DateTime.Now);

        /// <summary>A clock in milliseconds, for <see cref="RepeatClickMilliseconds"/>. Tests replace it.</summary>
        internal Func<long> Milliseconds { get; set; } = () => Environment.TickCount64;

        private long _lastCommitTime = long.MinValue / 2;

        // Whether a Save comes too soon after the last one finished (see RepeatClickMilliseconds).
        private bool IsRepeatClick() => Milliseconds() - _lastCommitTime < RepeatClickMilliseconds;

        private void MarkCommitted() => _lastCommitTime = Milliseconds();

        /// <summary>Whether the review list is shown (View &gt; Review List), remembered in the settings.</summary>
        public bool IsReviewListVisible {
            get => Settings.ReviewListVisible;
            set {
                if (Settings.ReviewListVisible == value) return;
                Settings.ReviewListVisible = value;
                SaveSettings();
                OnPropertyChanged();
            }
        }

        /// <summary>Whether the review list shows every mapping; otherwise only unreviewed ones.
        /// Remembered in the settings.</summary>
        public bool ShowAllMappings {
            get => Settings.ReviewShowAll;
            set {
                if (Settings.ReviewShowAll == value) return;
                Settings.ReviewShowAll = value;
                SaveSettings();
                OnPropertyChanged();
                OnPropertyChanged(nameof(ShowUnreviewedOnly));
                RefreshReviewList();
            }
        }

        /// <summary>Whether the review list shows only unreviewed mappings (the opposite of
        /// <see cref="ShowAllMappings"/>, for a radio button).</summary>
        public bool ShowUnreviewedOnly {
            get => !ShowAllMappings;
            set => ShowAllMappings = !value;
        }

        /// <summary>The review list: the mappings sorted by their example words (see <see cref="ReviewItem"/>),
        /// only the unreviewed ones unless <see cref="ShowAllMappings"/>.</summary>
        public IReadOnlyList<ReviewItem> ReviewItems { get => _reviewItems; private set => SetProperty(ref _reviewItems, value); }

        /// <summary>The review list's item for the row being edited, or <see langword="null"/>.</summary>
        public ReviewItem? CurrentReviewItem { get => _currentReviewItem; private set => SetProperty(ref _currentReviewItem, value); }

        /// <summary>How many mappings are unreviewed, such as <c>37 of 182 unreviewed</c>.</summary>
        public string ReviewSummary { get => _reviewSummary; private set => SetProperty(ref _reviewSummary, value); }

        /// <summary>Whether the open groupings file's new-mappings file has rows to ingest, as of the last
        /// check (see <see cref="RefreshNewMappingsAvailable"/>).</summary>
        public bool NewMappingsAvailable { get => _newMappingsAvailable; private set => SetProperty(ref _newMappingsAvailable, value); }

        /// <summary>The reasons to choose from.</summary>
        public IReadOnlyList<GroupingReason> Reasons { get; } = GroupingRow.Reasons;

        /// <summary>The reason. When adding, choosing one fills in its default similarity; when editing,
        /// the similarity is kept.</summary>
        public GroupingReason Reason {
            get => _reason;
            set {
                if (!SetProperty(ref _reason, value)) return;
                if (IsAddMode) SimilarityText = DefaultSimilarityText(value);
                OnEditFieldChanged();
                // The population warning is for Spelling only. A success or error message is left alone.
                if (IsAddMode && StatusKind is StatusKind.None or StatusKind.Warning) UpdateWarnings();
            }
        }

        /// <summary>The similarity, as typed.</summary>
        public string SimilarityText {
            get => _similarityText;
            set {
                if (SetProperty(ref _similarityText, value)) OnEditFieldChanged();
            }
        }

        /// <summary>Raises or lowers the similarity to the next multiple of <paramref name="step"/>: with 0.05,
        /// 0.92 goes up to 0.95 or down to 0.90. It stops at 1.00 going up, and at <paramref name="step"/> going
        /// down (a similarity already below that is left alone). A number with more than two decimals is rounded
        /// first; text that is not a number, or rounds to one not above 0 and up to 1, starts from the reason's
        /// default similarity.</summary>
        /// <param name="up"><see langword="true"/> to raise it, <see langword="false"/> to lower it.</param>
        /// <param name="step">The step, such as <see cref="SimilarityStep"/> or <see cref="SimilarityFineStep"/>.</param>
        public void StepSimilarity(bool up, decimal step = SimilarityStep) {
            // Text that is not a number parses as 0.
            _ = decimal.TryParse(SimilarityText?.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal current);
            current = Math.Round(current, GroupingRow.SimilarityDecimals, MidpointRounding.AwayFromZero);
            if (current is <= 0m or > 1m) current = GroupingRow.DefaultSimilarity(Reason);
            decimal next = up ? Math.Min(1m, (Math.Floor(current / step) + 1m) * step)
                : current > step ? (Math.Ceiling(current / step) - 1m) * step : current;
            SimilarityText = GroupingRow.FormatSimilarity(next);
        }

        /// <summary>The optional note.</summary>
        public string Note {
            get => _note;
            set {
                if (SetProperty(ref _note, value)) OnEditFieldChanged();
            }
        }

        /// <summary>The open groupings, or <see langword="null"/> if none is open.</summary>
        public Groupings? Groupings => _groupings;

        // Both are made as needed, so they always use the current files.
        private GroupingLines Lines => new(Counts, _groupings);
        private GroupingAdvisor Advisor => new(Counts, _groupings);

        /// <summary>File &gt; New Groupings: asks for a file name and creates an empty groupings file.</summary>
        public RelayCommand NewGroupingsCommand { get; }

        /// <summary>Adds a grouping of the name to group's key to the primary key (add mode).</summary>
        public RelayCommand AddCommand { get; }

        /// <summary>Saves the changes to the row being edited, or marks an unreviewed row reviewed today.
        /// Enabled when there are unsaved changes or the row is unreviewed.</summary>
        public RelayCommand SaveCommand { get; }

        /// <summary>Asks for confirmation and deletes the row being edited.</summary>
        public RelayCommand DeleteCommand { get; }

        /// <summary>File &gt; Ingest New Mappings: adds the new-mappings file's rows to the groupings file,
        /// asking before changing an existing row. Enabled when <see cref="NewMappingsAvailable"/>.</summary>
        public RelayCommand IngestNewMappingsCommand { get; }

        /// <summary>View &gt; Review List: shows or hides the review list.</summary>
        public RelayCommand ToggleReviewListCommand { get; }

        /// <summary>Edits the mapping of a <see cref="ReviewItem"/> (the command parameter), first asking to
        /// discard unsaved edits to another row.</summary>
        public RelayCommand SelectReviewItemCommand { get; }

        /// <summary>Clears the review date of the row being edited. Enabled when it has one.</summary>
        public RelayCommand MarkUnreviewedCommand { get; }

        /// <summary>Checks whether the new-mappings file has rows, for <see cref="IngestNewMappingsCommand"/>.
        /// The view calls this when the File menu opens.</summary>
        public void RefreshNewMappingsAvailable() {
            NewMappingsAvailable = _groupings != null && NewMappingsFile.HasRows(NewMappingsFile.PathFor(_groupings.FilePath));
            IngestNewMappingsCommand.RaiseCanExecuteChanged();
        }

        /// <summary>Fills in the names from a clicked <see cref="ListLine"/> (the command parameter), as
        /// given by its <see cref="ListLine.Pick"/>. Lines without one are ignored.</summary>
        public RelayCommand SelectLineCommand { get; }

        /// <inheritdoc/>
        public override async Task<bool> ConfirmDiscardAsync() =>
            !HasUnsavedChanges || await Dialogs.ConfirmAsync("Discard Changes",
                $"Discard your unsaved changes to {_editingRow!.Main} → {_editingRow.Simplified}?");

        /// <inheritdoc/>
        protected override string MissingCountsAdvice => "Working without counts; choose a file with File > Open Word Counts.";

        /// <inheritdoc/>
        protected override string CountsErrorText => "Could not load word counts (working without counts)";

        /// <inheritdoc/>
        protected override void RefreshForCounts() => RefreshAll();

        /// <inheritdoc/>
        protected override async Task ReloadAsync() {
            if (await ConfirmDiscardAsync()) await LoadAllAsync();
        }

        // Loads the word counts, then the remembered groupings file (or the default copy).
        private async Task LoadAllAsync() {
            ReloadDefaults();
            string? countsNote = JoinNotes(Defaults.Problem,
                await LoadCountsAsync(AppSettings.Choose(Settings.WordCountsPath, Defaults.WordCounts)));
            string path = AppSettings.Choose(Settings.GroupingsPath, Defaults.Groupings);
            if (path.Length == 0) {
                SetStatus(JoinLines("No groupings file is open. Use File > Open Groupings.", countsNote), StatusKind.Warning);
                RefreshAll(reloadFields: true);
                return;
            }
            await OpenGroupingsFileAsync(path, countsNote);
        }

        // Opens a groupings file and remembers it. If it cannot be opened, the previous file stays open,
        // unless it is the same file (reloaded after an outside change), which is closed so that stale
        // rows can never be saved over it.
        private async Task OpenGroupingsFileAsync(string path, string? countsNote = null) {
            try {
                _groupings = Groupings.Open(path);
                Settings.GroupingsPath = DefaultFiles.Remembered(path, Defaults.Groupings);
                SaveSettings();
                var ingest = await _ingester.IngestAsync(_groupings);
                SetStatus(JoinLines(JoinLines(DataNotes.Loaded($"{_groupings.Rows.Count:N0} groupings", Counts), countsNote), ingest?.Text),
                    Worst(countsNote == null ? StatusKind.Success : StatusKind.Warning, ingest?.Kind ?? StatusKind.Success));
            } catch (Exception ex) when (ex is IOException or GroupingsFileException or UnauthorizedAccessException) {
                if (_groupings != null && DefaultFiles.SamePath(_groupings.FilePath, path)) _groupings = null;
                string message = ex is FileNotFoundException ? $"The groupings file {path} does not exist."
                    : $"Could not open {Path.GetFileName(path)}. {ex.Message}";
                SetStatus(JoinLines(message, countsNote), StatusKind.Error);
                if (ex is GroupingsFileException { RowErrors.Count: > 0 } rowsEx) {
                    await Dialogs.ShowRowErrorsAsync("Invalid Groupings File",
                        $"{path} was not opened because it has {GroupingsFile.InvalidRows(rowsEx.RowErrors.Count)}. "
                        + "Fix the file in a text editor, then open it again.", rowsEx.RowErrors);
                } else if (ex is not FileNotFoundException) {
                    await Dialogs.ShowErrorAsync("Error Opening Groupings File", message);
                }
            }
            GroupingsPath = _groupings?.FilePath ?? "";
            RefreshNewMappingsAvailable();
            RefreshReviewList();
            RefreshAll(reloadFields: true);
        }

        private async Task IngestNewMappingsAsync() {
            if (!await ConfirmDiscardAsync()) return;
            var result = _groupings == null ? null : await _ingester.IngestAsync(_groupings);
            RefreshNewMappingsAvailable();
            RefreshReviewList();
            RefreshAll(reloadFields: true);
            SetStatus(result ?? new StatusMessage("There are no new mappings to ingest.", StatusKind.None));
        }

        private static StatusKind Worst(StatusKind a, StatusKind b) => (StatusKind)Math.Max((int)a, (int)b);

        /// <inheritdoc/>
        protected override async Task OpenGroupingsAsync() {
            if (!await ConfirmDiscardAsync()) return;
            string? path = await Dialogs.PickFileToOpenAsync("Open Groupings", CurrentGroupingsPath());
            if (path != null) await OpenGroupingsFileAsync(path);
        }

        private async Task NewGroupingsAsync() {
            if (!await ConfirmDiscardAsync()) return;
            string? path = await Dialogs.PickFileToSaveAsync("New Groupings", CurrentGroupingsPath(), GroupingsFile.DefaultFileName);
            if (path == null) return;
            if (File.Exists(path) && !await Dialogs.ConfirmAsync("Replace Groupings File",
                    $"{path} already exists. Replace it with an empty groupings file? A copy is saved as {Path.GetFileName(path)}.bak.")) {
                return;
            }
            try {
                Groupings.Create(path);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                SetStatus($"Could not create {path}. {ex.Message}", StatusKind.Error);
                await Dialogs.ShowErrorAsync("Error Creating Groupings File", ex.Message);
                return;
            }
            await OpenGroupingsFileAsync(path);
        }

        // Validates the two names and adds a new grouping row, then refreshes the view.
        private async Task AddAsync() {
            if (_groupings == null) {
                SetStatus("Open a groupings file first (File > Open Groupings).", StatusKind.Error);
                return;
            }
            if (!GroupingRow.TryParseSimilarity(SimilarityText, out decimal similarity)) {
                SetStatus(InvalidSimilarityMessage, StatusKind.Error);
                return;
            }
            string mainKey = Counts.GetKey(PrimaryInput);
            if (mainKey.Length == 0) {
                SetStatus("No primary name.", StatusKind.Error);
                return;
            }
            string memberKey = Counts.GetKey(SecondaryInput);
            if (memberKey.Length == 0) {
                SetStatus("No name to group.", StatusKind.Error);
                return;
            }
            if (mainKey == memberKey) {
                SetStatus("The main and simplified keys must differ.", StatusKind.Error);
                return;
            }

            string mainExample = _groupings.WithMain(mainKey).Select(r => r.MainExample).FirstOrDefault(e => e.Length > 0)
                ?? ExampleWord(mainKey, PrimaryInput);
            var row = new GroupingRow(mainKey, memberKey, similarity, Reason, mainExample,
                ExampleWord(memberKey, SecondaryInput), Note.Trim(), Today());
            if (!await TrySaveAsync(() => _groupings.Add(row), "added")) return;
            RefreshReviewList();
            RefreshAll(reloadFields: true);
            SetStatus($"Added {mainKey} → {memberKey} (.bak saved).", StatusKind.Success);
        }

        // Saves the row's changes, or marks an unchanged row reviewed; either way the row is stamped reviewed
        // today. With the review list shown, then moves on to the next unreviewed mapping.
        private async Task SaveAsync() {
            if (_groupings == null || _editingRow is not { } row || IsRepeatClick()) return;
            if (!GroupingRow.TryParseSimilarity(SimilarityText, out decimal similarity)) {
                SetStatus(InvalidSimilarityMessage, StatusKind.Error);
                return;
            }
            bool edited = HasUnsavedChanges;
            var saved = row with { Similarity = similarity, Reason = Reason, Note = Note.Trim(), Reviewed = Today() };
            if (!await TrySaveAsync(() => _groupings.Update(saved), edited ? "saved" : "marked reviewed")) return;
            MarkCommitted();
            RefreshReviewList();
            RefreshAll(reloadFields: true);
            string text = $"{(edited ? "Saved" : "Marked")} {row.Main} → {row.Simplified} reviewed {GroupingRow.FormatReviewed(saved.Reviewed)} (.bak saved).";
            if (IsReviewListVisible) {
                if (NextUnreviewed(saved) is { } next) SelectRow(next);
                else text += " Every mapping has been reviewed.";
            }
            SetStatus(text, StatusKind.Success);
        }

        // Clears the review date of the row being edited (any unsaved edits stay).
        private async Task MarkUnreviewedAsync() {
            if (_groupings == null || _editingRow is not { Reviewed: not null } row) return;
            if (!await TrySaveAsync(() => _groupings.Update(row with { Reviewed = null }), "marked unreviewed")) return;
            RefreshReviewList();
            RefreshAll();
            SetStatus($"Marked {row.Main} → {row.Simplified} unreviewed (.bak saved).", StatusKind.Success);
        }

        // The first unreviewed mapping after the given one in review order, wrapping around; null if none.
        private GroupingRow? NextUnreviewed(GroupingRow after) {
            var all = SortedForReview(_groupings?.Rows ?? []);
            int start = all.FindIndex(r => r.HasKeys(after.Main, after.Simplified));
            for (int i = 1; i <= all.Count; i++) {
                // start >= -1 and i >= 1, so start + i >= 0.
                var row = all[(start + i) % all.Count];
                if (row.Reviewed == null && !row.HasKeys(after.Main, after.Simplified)) return row;
            }
            return null;
        }

        // Edits a mapping from the review list, first asking to discard unsaved edits to another row.
        private async Task SelectReviewItemAsync(ReviewItem? item) {
            if (item == null || SameKeys(item.Row, _editingRow)) return;
            if (!await ConfirmDiscardAsync()) {
                OnPropertyChanged(nameof(CurrentReviewItem)); // puts the list's selection back
                return;
            }
            SelectRow(item.Row);
        }

        // Puts a row's names in the name boxes, so the edit area edits it.
        private void SelectRow(GroupingRow row) =>
            SetInputs(Counts.NameFor(row.Main, row.MainExample), Counts.NameFor(row.Simplified, row.Example));

        // Sets both name boxes programmatically and refreshes the panes, edit fields, and warnings.
        private void SetInputs(string primary, string secondary, bool reloadFields = true) {
            SetProperty(ref _primaryInput, primary, nameof(PrimaryInput));
            SetProperty(ref _secondaryInput, secondary, nameof(SecondaryInput));
            RefreshAll(reloadFields);
            UpdateWarnings();
        }

        // Rows in review order: by example words (the keys when a row has none), ignoring case, then keys.
        private static List<GroupingRow> SortedForReview(IEnumerable<GroupingRow> rows) =>
            [.. rows.OrderBy(r => r.MainExample.Length > 0 ? r.MainExample : r.Main, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Example.Length > 0 ? r.Example : r.Simplified, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Main, StringComparer.Ordinal)
                .ThenBy(r => r.Simplified, StringComparer.Ordinal)];

        // Rebuilds the review list from the rows. Call after the rows change.
        private void RefreshReviewList() {
            var rows = _groupings?.Rows ?? [];
            int unreviewed = rows.Count(r => r.Reviewed == null);
            ReviewSummary = _groupings == null ? ""
                : rows.Count == 0 ? "No mappings"
                : unreviewed == 0 ? $"All {rows.Count:N0} reviewed"
                : $"{unreviewed:N0} of {rows.Count:N0} unreviewed";
            ReviewItems = [.. SortedForReview(rows).Where(r => ShowAllMappings || r.Reviewed == null).Select(r => new ReviewItem(r))];
            UpdateCurrentReviewItem();
        }

        private void UpdateCurrentReviewItem() =>
            CurrentReviewItem = _editingRow == null ? null : ReviewItems.FirstOrDefault(i => i.Row.HasKeys(_editingRow.Main, _editingRow.Simplified));

        // Deletes the row being edited. With the review list shown, then moves on to the next unreviewed
        // mapping (as Save does), or clears the names if there is none; otherwise the names stay, ready to add
        // the row again.
        private async Task DeleteAsync() {
            if (_groupings == null || _editingRow is not { } row) return;
            if (!await Dialogs.ConfirmAsync("Delete Grouping", $"Delete the grouping {row.Main} → {row.Simplified}?")) return;
            var next = IsReviewListVisible ? NextUnreviewed(row) : null; // found while the row is still there
            if (!await TrySaveAsync(() => _groupings.Delete(row), "deleted")) return;
            RefreshReviewList();
            string text = $"Deleted {row.Main} → {row.Simplified} (.bak saved).";
            if (!IsReviewListVisible) {
                RefreshAll(reloadFields: true);
            } else if (next != null) {
                SelectRow(next);
            } else {
                SetInputs("", "");
                text += " Every mapping has been reviewed.";
            }
            SetStatus(text, StatusKind.Success);
        }

        // Makes the name to group head the primary key's group (see SwitchCommand).
        private async Task SwitchAsync() {
            if (_groupings == null || _editingRow is not { Reason: GroupingReason.Spelling } row) return;
            if (!await ConfirmDiscardAsync()) return;
            string oldMain = row.Main, newMain = row.Simplified;
            var clashes = _groupings.SwitchClashes(oldMain, newMain);
            if (clashes.Count > 0) {
                SetStatus($"Cannot switch: {newMain} already heads a group with {string.Join(", ", clashes)}, also in "
                    + $"the group {oldMain} heads. Delete or regroup {(clashes.Count == 1 ? "that mapping" : "those mappings")} first.",
                    StatusKind.Error);
                return;
            }
            if (!await Dialogs.ConfirmAsync("Switch Primary", Advisor.SwitchQuestion(oldMain, newMain), "Switch")) return;
            int moved = 0;
            if (!await TrySaveAsync(() => moved = _groupings.SwitchMain(oldMain, newMain, Today()), "switched")) return;
            var switched = _groupings.Find(newMain, oldMain)!;
            RefreshReviewList();
            SetInputs(Counts.NameFor(newMain, switched.MainExample), Counts.NameFor(oldMain, switched.Example));
            SetStatus($"{newMain} now heads the group: {moved} mapping{(moved == 1 ? "" : "s")} changed, "
                + $"including {newMain} → {oldMain} (.bak saved).", StatusKind.Success);
        }

        // Runs an edit that saves the file; if the save fails (and the edit is undone), shows why.
        private async Task<bool> TrySaveAsync(Action edit, string verb) {
            try {
                edit();
                return true;
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
                SetStatus($"Save failed, so the grouping was not {verb}: {ex.Message}", StatusKind.Error);
                await Dialogs.ShowErrorAsync("Error Saving Groupings File", ex.Message);
                return false;
            }
        }

        // Fills in the names from a clicked line, first asking to discard unsaved edits if the clicked
        // line is for a different grouping.
        private async Task SelectLineAsync(ListLine? line) {
            if (line?.Pick is not { } pick) return;
            string primary = pick.Primary ?? PrimaryInput;
            if (primary == PrimaryInput && pick.Secondary == SecondaryInput) return;
            if (_editingRow != null && !_editingRow.HasKeys(Counts.GetKey(primary), Counts.GetKey(pick.Secondary))
                    && !await ConfirmDiscardAsync()) {
                return;
            }
            SetInputs(primary, pick.Secondary, reloadFields: false);
        }

        // After a name is typed: updates the lists and the edit area. If that leaves a row with unsaved
        // edits, asks whether to discard them; if not, undoes the typing and restores the edits.
        private void OnNamesTyped(Action undoTyping) {
            var leftRow = _editingRow;
            bool hadEdits = HasUnsavedChanges;
            var edits = (Reason, SimilarityText, Note);
            RefreshAll();
            UpdateWarnings();
            if (hadEdits && !SameKeys(leftRow, _editingRow)) {
                _ = ConfirmOrRestoreAsync(leftRow!, edits, undoTyping);
            }
        }

        // Asks whether to discard unsaved edits after typing moved away from a row; restores typing and edits on cancel.
        private async Task ConfirmOrRestoreAsync(GroupingRow leftRow, (GroupingReason Reason, string Similarity, string Note) edits,
                Action undoTyping) {
            if (await Dialogs.ConfirmAsync("Discard Changes", $"Discard your unsaved changes to {leftRow.Main} → {leftRow.Simplified}?")) {
                return;
            }
            undoTyping();
            RefreshAll(reloadFields: true);
            SetEditFields(edits.Reason, edits.Similarity, edits.Note);
            OnEditFieldChanged();
            UpdateWarnings();
        }

        // Rebuilds both panes and sets the edit area's mode from the two names. The edit fields are
        // loaded from the row when a different row (or none) is now being edited, or when reloadFields.
        private void RefreshAll(bool reloadFields = false) {
            RefreshPrimary();
            RefreshSecondary();

            string mainKey = Counts.GetKey(PrimaryInput);
            string memberKey = Counts.GetKey(SecondaryInput);
            var row = mainKey.Length > 0 && memberKey.Length > 0 ? _groupings?.Find(mainKey, memberKey) : null;
            if (row != null && (reloadFields || !SameKeys(row, _editingRow))) {
                SetEditFields(row.Reason, GroupingRow.FormatSimilarity(row.Similarity), row.Note);
            } else if (row == null && _editingRow != null) {
                SetEditFields(GroupingReason.Spelling, DefaultSimilarityText(GroupingReason.Spelling), "");
            }
            _editingRow = row;
            OnPropertyChanged(nameof(IsEditMode));
            OnPropertyChanged(nameof(IsAddMode));
            OnPropertyChanged(nameof(CanSwitch));
            OnPropertyChanged(nameof(EditHeading));
            OnPropertyChanged(nameof(ReviewedText));
            UpdateCurrentReviewItem();
            OnEditFieldChanged();
        }

        // Sets the edit fields without the add-mode default similarity that choosing a reason applies.
        private void SetEditFields(GroupingReason reason, string similarity, string note) {
            SetProperty(ref _reason, reason, nameof(Reason));
            SetProperty(ref _similarityText, similarity, nameof(SimilarityText));
            SetProperty(ref _note, note, nameof(Note));
        }

        private void OnEditFieldChanged() {
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(SaveButtonText));
            RaiseCanExecuteChanged();
        }

        private static bool SameKeys(GroupingRow? a, GroupingRow? b) =>
            a == null ? b == null : b != null && a.HasKeys(b.Main, b.Simplified);

        // The bucket's most popular word with a count, else the normalized input, else the key.
        private string ExampleWord(string key, string input) {
            if (Counts.GetCanonicalWord(key) is { } canonical) return canonical.Word;
            string normalized = WordCounts.NormalizeInput(input);
            if (normalized.Length > 0) return normalized;
            var bucket = Counts.GetBucket(key);
            return bucket.Count > 0 ? bucket[0].Word : key;
        }

        // Rebuilds the primary name's key header, population note, lines and membership list.
        private void RefreshPrimary() {
            string key = Counts.GetKey(PrimaryInput);
            PrimaryHeader = NameHeader.ForKey(Counts, key);
            PopulationNote = Advisor.PopulationNote(key);
            PrimaryLines = Lines.ForPrimary(PrimaryInput, SecondaryInput);
            PrimaryMemberOf = Lines.MemberOf(key);
        }

        // Rebuilds the name to group's key header, lines and membership list.
        private void RefreshSecondary() {
            string key = Counts.GetKey(SecondaryInput);
            SecondaryHeader = NameHeader.ForKey(Counts, key);
            SecondaryLines = Lines.ForSecondary(SecondaryInput);
            SecondaryMemberOf = Lines.MemberOf(key);
        }

        // Shows why the current pair cannot be added, or warnings about it, replacing the status.
        private void UpdateWarnings() => SetStatus(IsEditMode ? StatusMessage.None
            : Advisor.CheckNewPair(Counts.GetKey(PrimaryInput), Counts.GetKey(SecondaryInput), Reason));

        private const string InvalidSimilarityMessage =
            "Invalid similarity (must be above 0 and up to 1, with at most two decimals, e.g. 0.85).";

        private static string DefaultSimilarityText(GroupingReason reason) =>
            GroupingRow.FormatSimilarity(GroupingRow.DefaultSimilarity(reason));

        private void SetStatus(StatusMessage message) => SetStatus(message.Text, message.Kind);

        private string CurrentGroupingsPath() => _groupings?.FilePath ?? AppSettings.Choose(Settings.GroupingsPath, Defaults.Groupings);

        private static string JoinLines(string first, string? second) =>
            string.IsNullOrEmpty(second) ? first : first + Environment.NewLine + second;

        // Joins two optional notes; null if there are none.
        private static string? JoinNotes(string? first, string? second) =>
            string.IsNullOrEmpty(first) ? second : JoinLines(first, second);
    }
}
