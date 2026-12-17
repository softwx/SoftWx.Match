// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
    public sealed class GrouperViewModel : ObservableObject {
        /// <summary>The app's name, used in the window title and the settings folder.</summary>
        public const string AppName = "Simplified Name Grouper";

        // How many zero-count words to list per bucket before summarizing the rest.
        private const int MaxZeroCountWordsShown = 25;

        private readonly IDialogService _dialogs;
        private readonly string _settingsPath;
        private readonly AppSettings _settings;
        private readonly RelayCommand[] _busyCommands;

        private WordCounts _counts = WordCounts.Empty;
        private Groupings? _groupings;
        private GroupingRow? _editingRow;

        private string _title = AppName;
        private string _groupingsPath = "";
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
        private string _statusText = "";
        private IReadOnlyList<ReviewItem> _reviewItems = [];
        private ReviewItem? _currentReviewItem;
        private string _reviewSummary = "";
        private bool _newMappingsAvailable;
        private StatusKind _statusKind;
        private bool _isBusy;
        private readonly DefaultFiles? _fixedDefaults;
        private DefaultFiles _defaults;

        /// <summary>Creates the view model, loading the user's settings. Call <see cref="InitializeAsync"/>
        /// once the window is shown.</summary>
        /// <param name="dialogs">Shows the view's dialogs.</param>
        /// <param name="settingsPath">The settings file, or <see langword="null"/> for the user's
        /// default (see <see cref="AppSettings.GetFilePath"/>).</param>
        /// <param name="groupingsPathOverride">A groupings file to open instead of the remembered one,
        /// such as one given on the command line.</param>
        /// <param name="defaults">The default files, or <see langword="null"/> to read them from
        /// <see cref="DefaultFiles.FileName"/> at startup and on each reload.</param>
        public GrouperViewModel(IDialogService dialogs, string? settingsPath = null, string? groupingsPathOverride = null,
                DefaultFiles? defaults = null) {
            _dialogs = dialogs;
            _fixedDefaults = defaults;
            _defaults = defaults ?? DefaultFiles.Load();
            _settingsPath = settingsPath ?? AppSettings.GetFilePath("SimplifiedNameGrouper");
            _settings = AppSettings.Load(_settingsPath);
            if (!string.IsNullOrWhiteSpace(groupingsPathOverride)) {
                _settings.GroupingsPath = Path.GetFullPath(groupingsPathOverride);
            }

            OpenGroupingsCommand = new RelayCommand(OpenGroupingsAsync, () => !IsBusy);
            NewGroupingsCommand = new RelayCommand(NewGroupingsAsync, () => !IsBusy);
            OpenWordCountsCommand = new RelayCommand(OpenWordCountsAsync, () => !IsBusy);
            UseDefaultWordCountsCommand = new RelayCommand(UseDefaultWordCountsAsync, () => !IsBusy);
            ReloadCommand = new RelayCommand(ReloadAsync, () => !IsBusy);
            SetThemeCommand = new RelayCommand(p => {
                if (p is AppTheme theme) Theme = theme;
                return Task.CompletedTask;
            });
            AddCommand = new RelayCommand(AddAsync, () => !IsBusy && !IsEditMode);
            SaveCommand = new RelayCommand(SaveAsync, () => !IsBusy && _editingRow != null && (HasUnsavedEdits || _editingRow.Reviewed == null));
            DeleteCommand = new RelayCommand(DeleteAsync, () => !IsBusy && IsEditMode);
            SelectLineCommand = new RelayCommand(p => SelectLineAsync(p as ListLine), () => !IsBusy);
            IngestNewMappingsCommand = new RelayCommand(IngestNewMappingsAsync, () => !IsBusy && NewMappingsAvailable);
            ToggleReviewListCommand = new RelayCommand(() => IsReviewListVisible = !IsReviewListVisible);
            SelectReviewItemCommand = new RelayCommand(p => SelectReviewItemAsync(p as ReviewItem), () => !IsBusy);
            MarkUnreviewedCommand = new RelayCommand(MarkUnreviewedAsync, () => !IsBusy && _editingRow?.Reviewed != null);
            SwitchCommand = new RelayCommand(SwitchAsync, () => !IsBusy && CanSwitch);
            _busyCommands = [OpenGroupingsCommand, NewGroupingsCommand, OpenWordCountsCommand, UseDefaultWordCountsCommand,
                ReloadCommand, AddCommand, SaveCommand, DeleteCommand, SelectLineCommand, IngestNewMappingsCommand,
                SelectReviewItemCommand, MarkUnreviewedCommand, SwitchCommand];
        }

        /// <summary>The window title, which names the open groupings file.</summary>
        public string Title { get => _title; private set => SetProperty(ref _title, value); }

        /// <summary>The open groupings file, or empty.</summary>
        public string GroupingsPath { get => _groupingsPath; private set => SetProperty(ref _groupingsPath, value); }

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
            ? $"Editing {Describe(row.Main, row.MainExample)} → {Describe(row.Simplified, row.Example)}"
            : "New grouping";

        /// <summary>Whether the row being edited has changes that are not saved.</summary>
        public bool HasUnsavedEdits => _editingRow is { } row
            && (Reason != row.Reason || Note.Trim() != row.Note
                || !GroupingRow.TryParseSimilarity(SimilarityText, out decimal similarity) || similarity != row.Similarity);

        /// <summary>The text of the edit area's Save button: <c>Save</c> when the row has changes, otherwise
        /// <c>Reviewed</c> (which marks an unchanged row reviewed today; disabled if it already is).</summary>
        public string SaveButtonText => HasUnsavedEdits ? "Save" : "Reviewed";

        /// <summary>When the row being edited was reviewed, such as <c>Reviewed 2026-12-10</c>, or
        /// <c>Not reviewed</c>; empty when adding.</summary>
        public string ReviewedText => _editingRow is not { } row ? ""
            : row.Reviewed is { } date ? $"Reviewed {GroupingRow.FormatReviewed(date)}" : "Not reviewed";

        /// <summary>Today's date, for review dates. Tests replace it.</summary>
        internal Func<DateOnly> Today { get; set; } = () => DateOnly.FromDateTime(DateTime.Now);

        /// <summary>How soon after a Save or Reviewed another one is ignored, in milliseconds. With the review
        /// list shown, each moves on to the next unreviewed mapping and leaves the button enabled, so without
        /// this a double click, or a mouse button that bounces, would also review the next mapping.</summary>
        public const int RepeatClickMilliseconds = 400;

        /// <summary>A clock in milliseconds, for <see cref="RepeatClickMilliseconds"/>. Tests replace it.</summary>
        internal Func<long> Milliseconds { get; set; } = () => Environment.TickCount64;

        private long _lastCommitTime = long.MinValue / 2;

        // Whether a Save comes too soon after the last one finished (see RepeatClickMilliseconds).
        private bool IsRepeatClick() => Milliseconds() - _lastCommitTime < RepeatClickMilliseconds;

        private void MarkCommitted() => _lastCommitTime = Milliseconds();

        /// <summary>Whether the review list is shown (View &gt; Review List), remembered in the settings.</summary>
        public bool IsReviewListVisible {
            get => _settings.ReviewListVisible;
            set {
                if (_settings.ReviewListVisible == value) return;
                _settings.ReviewListVisible = value;
                SaveSettings();
                OnPropertyChanged();
            }
        }

        /// <summary>Whether the review list shows every mapping; otherwise only unreviewed ones.
        /// Remembered in the settings.</summary>
        public bool ShowAllMappings {
            get => _settings.ReviewShowAll;
            set {
                if (_settings.ReviewShowAll == value) return;
                _settings.ReviewShowAll = value;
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

        /// <summary>The similarity's up and down arrows move it to the next multiple of this.</summary>
        public const decimal SimilarityStep = 0.05m;

        /// <summary>The mouse wheel moves the similarity to the next multiple of this.</summary>
        public const decimal SimilarityFineStep = 0.01m;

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
            current = Math.Round(current, 2, MidpointRounding.AwayFromZero);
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

        /// <summary>The status message.</summary>
        public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }

        /// <summary>The kind of status message, for its color.</summary>
        public StatusKind StatusKind { get => _statusKind; private set => SetProperty(ref _statusKind, value); }

        /// <summary>Whether files are loading. Commands are disabled meanwhile.</summary>
        public bool IsBusy {
            get => _isBusy;
            private set {
                if (SetProperty(ref _isBusy, value)) RaiseCanExecuteChanged();
            }
        }

        /// <summary>The color theme, remembered in the settings. The view applies it.</summary>
        public AppTheme Theme {
            get => _settings.Theme;
            set {
                if (_settings.Theme == value) return;
                _settings.Theme = value;
                SaveSettings();
                OnPropertyChanged();
            }
        }

        /// <summary>The word counts in use (possibly <see cref="WordCounts.Empty"/>).</summary>
        public WordCounts Counts => _counts;

        /// <summary>The open groupings, or <see langword="null"/> if none is open.</summary>
        public Groupings? Groupings => _groupings;

        /// <summary>File &gt; Open Groupings (and the Browse button): asks for a groupings file and opens it.</summary>
        public RelayCommand OpenGroupingsCommand { get; }

        /// <summary>File &gt; New Groupings: asks for a file name and creates an empty groupings file.</summary>
        public RelayCommand NewGroupingsCommand { get; }

        /// <summary>File &gt; Open Word Counts: asks for a word counts file and loads it.</summary>
        public RelayCommand OpenWordCountsCommand { get; }

        /// <summary>File &gt; Use Default Word Counts: loads the word counts that ship with the app.</summary>
        public RelayCommand UseDefaultWordCountsCommand { get; }

        /// <summary>File &gt; Reload: reloads the word counts and the groupings file.</summary>
        public RelayCommand ReloadCommand { get; }

        /// <summary>View &gt; Theme: sets <see cref="Theme"/> to the command parameter (an <see cref="AppTheme"/>).</summary>
        public RelayCommand SetThemeCommand { get; }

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

        /// <summary>Loads the word counts and the remembered groupings file. Call once the window is shown.</summary>
        /// <returns>A task that completes when loading is done.</returns>
        public Task InitializeAsync() => ReloadCommand.ExecuteAsync();

        /// <summary>If the row being edited has unsaved changes, asks whether to discard them. The view
        /// calls this before the window closes.</summary>
        /// <returns><see langword="true"/> if there were no unsaved changes or the user chose to discard them.</returns>
        public async Task<bool> ConfirmDiscardEditsAsync() =>
            !HasUnsavedEdits || await _dialogs.ConfirmAsync("Discard Changes",
                $"Discard your unsaved changes to {_editingRow!.Main} → {_editingRow.Simplified}?");

        private async Task ReloadAsync() {
            if (await ConfirmDiscardEditsAsync()) await LoadAllAsync();
        }

        // Loads the word counts, then the remembered groupings file (or the default copy).
        private async Task LoadAllAsync() {
            // Read the defaults file again, so edits to it apply on File > Reload.
            _defaults = _fixedDefaults ?? DefaultFiles.Load();
            string? countsNote = JoinNotes(_defaults.Problem,
                await LoadCountsAsync(AppSettings.Choose(_settings.WordCountsPath, _defaults.WordCounts)));
            string path = AppSettings.Choose(_settings.GroupingsPath, _defaults.Groupings);
            if (path.Length == 0) {
                SetStatus(JoinLines("No groupings file is open. Use File > Open Groupings.", countsNote), StatusKind.Warning);
                RefreshAll(reloadFields: true);
                return;
            }
            await OpenGroupingsFileAsync(path, countsNote);
        }

        // Loads word counts off the UI thread; returns a note for the status if they could not be loaded.
        private async Task<string?> LoadCountsAsync(string path) {
            IsBusy = true;
            try {
                if (path.Length == 0 || !File.Exists(path)) {
                    _counts = WordCounts.Empty;
                    return DataNotes.MissingCounts(path) + " Working without counts; choose a file with File > Open Word Counts.";
                }
                SetStatus($"Loading word counts from {Path.GetFileName(path)}…", StatusKind.None);
                _counts = await Task.Run(() => WordCounts.Load(path));
                return null;
            } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) {
                _counts = WordCounts.Empty;
                return $"Could not load word counts (working without counts): {ex.Message}";
            } finally {
                IsBusy = false;
            }
        }

        // Opens a groupings file and remembers it. If it cannot be opened, the previous file stays open,
        // unless it is the same file (reloaded after an outside change), which is closed so that stale
        // rows can never be saved over it.
        private async Task OpenGroupingsFileAsync(string path, string? countsNote = null) {
            try {
                _groupings = Groupings.Open(path);
                _settings.GroupingsPath = DefaultFiles.Remembered(path, _defaults.Groupings);
                SaveSettings();
                var ingest = await IngestAsync();
                SetStatus(JoinLines(JoinLines(DataNotes.Loaded($"{_groupings.Rows.Count:N0} groupings", _counts), countsNote), ingest?.Text),
                    Worst(countsNote == null ? StatusKind.Success : StatusKind.Warning, ingest?.Kind ?? StatusKind.Success));
            } catch (Exception ex) when (ex is IOException or GroupingsFileException or UnauthorizedAccessException) {
                if (_groupings != null && DefaultFiles.SamePath(_groupings.FilePath, path)) _groupings = null;
                string message = ex is FileNotFoundException ? $"The groupings file {path} does not exist."
                    : $"Could not open {Path.GetFileName(path)}. {ex.Message}";
                SetStatus(JoinLines(message, countsNote), StatusKind.Error);
                if (ex is GroupingsFileException { RowErrors.Count: > 0 } rowsEx) {
                    await _dialogs.ShowRowErrorsAsync("Invalid Groupings File",
                        $"{path} was not opened because it has {GroupingsFile.InvalidRows(rowsEx.RowErrors.Count)}. "
                        + "Fix the file in a text editor, then open it again.", rowsEx.RowErrors);
                } else if (ex is not FileNotFoundException) {
                    await _dialogs.ShowErrorAsync("Error Opening Groupings File", message);
                }
            }
            GroupingsPath = _groupings?.FilePath ?? "";
            Title = _groupings == null ? AppName : $"{AppName} — {Path.GetFileName(_groupings.FilePath)}";
            RefreshNewMappingsAvailable();
            RefreshReviewList();
            RefreshAll(reloadFields: true);
        }

        private async Task IngestNewMappingsAsync() {
            if (!await ConfirmDiscardEditsAsync()) return;
            var result = await IngestAsync();
            RefreshNewMappingsAvailable();
            RefreshReviewList();
            RefreshAll(reloadFields: true);
            if (result is { } r) SetStatus(r.Text, r.Kind);
            else SetStatus("There are no new mappings to ingest.", StatusKind.None);
        }

        // Ingests the new-mappings file, if it has rows: new rows are added, unchanged ones dropped, and a
        // row that would change an existing one replaces it only if the user agrees. Then the file is
        // renamed to .bak. Returns the status to show, or null if there was nothing to ingest.
        private async Task<(string Text, StatusKind Kind)?> IngestAsync() {
            if (_groupings == null) return null;
            string path = NewMappingsFile.PathFor(_groupings.FilePath);
            if (!NewMappingsFile.HasRows(path)) return null;
            string name = Path.GetFileName(path);
            List<GroupingRow> rows;
            try {
                rows = NewMappingsFile.Read(path);
            } catch (GroupingsFileException ex) {
                string message = $"{name} was not ingested. {ex.Message}";
                if (ex.RowErrors.Count > 0) {
                    await _dialogs.ShowRowErrorsAsync("Invalid New Mappings File",
                        $"{path} was not ingested because it has {GroupingsFile.InvalidRows(ex.RowErrors.Count)}. "
                        + "Fix the file in a text editor, then use File > Ingest New Mappings.", ex.RowErrors);
                } else {
                    await _dialogs.ShowErrorAsync("Invalid New Mappings File", message);
                }
                return (message, StatusKind.Error);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                string message = $"Could not read {name}: {ex.Message}";
                await _dialogs.ShowErrorAsync("Error Reading New Mappings", message);
                return (message, StatusKind.Error);
            }

            var plan = _groupings.PlanIngest(rows);
            var replacements = new List<GroupingRow>();
            foreach (var conflict in plan.Conflicts) {
                if (await _dialogs.ConfirmAsync("Replace Mapping?", ConflictQuestion(name, conflict), "Replace", "Keep Existing")) {
                    replacements.Add(conflict.Incoming);
                }
            }
            int kept = plan.Conflicts.Count - replacements.Count;
            try {
                _groupings.Merge(plan.Added, replacements);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
                string message = $"Could not ingest {name}, so nothing was added: {ex.Message}";
                await _dialogs.ShowErrorAsync("Error Ingesting New Mappings", message);
                return (message, StatusKind.Error);
            }

            string text = FormatIngestSummary(name, plan, replacements.Count, kept);
            try {
                NewMappingsFile.MarkIngested(path);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                return (text + $" But {name} could not be renamed to {name}.bak, so it will be ingested again "
                    + $"(rows already present are skipped): {ex.Message}", StatusKind.Warning);
            }
            return (text + $" It is kept as {name}.bak.", StatusKind.Success);
        }

        // Formats the status summary after an ingest merge succeeds.
        private static string FormatIngestSummary(string fileName, IngestPlan plan, int replaced, int kept) {
            var parts = new List<string>();
            if (plan.Added.Count > 0) parts.Add($"{plan.Added.Count:N0} added");
            if (replaced > 0) parts.Add($"{replaced:N0} replaced");
            if (plan.Unchanged.Count > 0) parts.Add($"{plan.Unchanged.Count:N0} already present");
            if (kept > 0) parts.Add($"{kept:N0} not applied (existing kept)");
            return $"Ingested {fileName}: {string.Join(", ", parts)}"
                + (plan.Added.Count + replaced > 0 ? " (.bak saved)." : ".");
        }

        // Formats the confirmation prompt comparing an existing mapping with an incoming replacement.
        private static string ConflictQuestion(string fileName, IngestConflict conflict) {
            static string Describe(GroupingRow r) =>
                $"{r.Reason}, {GroupingRow.FormatSimilarity(r.Similarity)}, examples {Show(r.MainExample)} → {Show(r.Example)}"
                + (r.Note.Length > 0 ? $", note \"{r.Note}\"" : "")
                + (r.Reviewed is { } d ? $", reviewed {GroupingRow.FormatReviewed(d)}" : ", not reviewed");
            static string Show(string s) => s.Length > 0 ? s : "(none)";
            var e = conflict.Existing;
            return $"{fileName} changes the existing mapping {e.Main} → {e.Simplified}.{Environment.NewLine}{Environment.NewLine}"
                + $"Existing: {Describe(e)}{Environment.NewLine}"
                + $"New:      {Describe(conflict.Incoming with { Reviewed = null })}{Environment.NewLine}{Environment.NewLine}"
                + "Replace the existing mapping with the new one? It will then need review. "
                + "Keep Existing leaves the mapping as it is and drops the new one.";
        }

        private static StatusKind Worst(StatusKind a, StatusKind b) => (StatusKind)Math.Max((int)a, (int)b);

        private async Task OpenGroupingsAsync() {
            if (!await ConfirmDiscardEditsAsync()) return;
            string? path = await _dialogs.PickFileToOpenAsync("Open Groupings", CurrentGroupingsPath());
            if (path != null) await OpenGroupingsFileAsync(path);
        }

        private async Task NewGroupingsAsync() {
            if (!await ConfirmDiscardEditsAsync()) return;
            string? path = await _dialogs.PickFileToSaveAsync("New Groupings", CurrentGroupingsPath(), GroupingsFile.DefaultFileName);
            if (path == null) return;
            if (File.Exists(path) && !await _dialogs.ConfirmAsync("Replace Groupings File",
                    $"{path} already exists. Replace it with an empty groupings file? A copy is saved as {Path.GetFileName(path)}.bak.")) {
                return;
            }
            try {
                Groupings.Create(path);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                SetStatus($"Could not create {path}. {ex.Message}", StatusKind.Error);
                await _dialogs.ShowErrorAsync("Error Creating Groupings File", ex.Message);
                return;
            }
            await OpenGroupingsFileAsync(path);
        }

        private async Task OpenWordCountsAsync() {
            string? path = await _dialogs.PickFileToOpenAsync("Open Word Counts", AppSettings.Choose(_settings.WordCountsPath, _defaults.WordCounts));
            if (path == null) return;
            string? note = await LoadCountsAsync(path);
            if (note != null) {
                SetStatus(note, StatusKind.Error);
                await _dialogs.ShowErrorAsync("Error Loading Word Counts", note);
            } else {
                _settings.WordCountsPath = DefaultFiles.Remembered(path, _defaults.WordCounts);
                SaveSettings();
                SetStatus($"Loaded {_counts.WordCount:N0} words from {Path.GetFileName(path)}.", StatusKind.Success);
            }
            RefreshAll();
        }

        private async Task UseDefaultWordCountsAsync() {
            _settings.WordCountsPath = "";
            SaveSettings();
            string? note = await LoadCountsAsync(_defaults.WordCounts ?? "");
            SetStatus(note ?? $"Loaded {_counts.WordCount:N0} words from the default word counts.",
                note == null ? StatusKind.Success : StatusKind.Warning);
            RefreshAll();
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
            string mainKey = _counts.GetKey(PrimaryInput);
            if (mainKey.Length == 0) {
                SetStatus("No primary name.", StatusKind.Error);
                return;
            }
            string memberKey = _counts.GetKey(SecondaryInput);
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
            bool edited = HasUnsavedEdits;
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
            if (!await ConfirmDiscardEditsAsync()) {
                OnPropertyChanged(nameof(CurrentReviewItem)); // puts the list's selection back
                return;
            }
            SelectRow(item.Row);
        }

        // Puts a row's names in the name boxes, so the edit area edits it.
        private void SelectRow(GroupingRow row) =>
            SetInputs(NameFor(row.Main, row.MainExample), NameFor(row.Simplified, row.Example));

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
            if (!await _dialogs.ConfirmAsync("Delete Grouping", $"Delete the grouping {row.Main} → {row.Simplified}?")) return;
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
            if (!await ConfirmDiscardEditsAsync()) return;
            string oldMain = row.Main, newMain = row.Simplified;
            var clashes = _groupings.SwitchClashes(oldMain, newMain);
            if (clashes.Count > 0) {
                SetStatus($"Cannot switch: {newMain} already heads a group with {string.Join(", ", clashes)}, also in "
                    + $"the group {oldMain} heads. Delete or regroup {(clashes.Count == 1 ? "that mapping" : "those mappings")} first.",
                    StatusKind.Error);
                return;
            }
            if (!await _dialogs.ConfirmAsync("Switch Primary", SwitchQuestion(oldMain, newMain), "Switch")) return;
            int moved = 0;
            if (!await TrySaveAsync(() => moved = _groupings.SwitchMain(oldMain, newMain, Today()), "switched")) return;
            var switched = _groupings.Find(newMain, oldMain)!;
            RefreshReviewList();
            SetInputs(NameFor(newMain, switched.MainExample), NameFor(oldMain, switched.Example));
            SetStatus($"{newMain} now heads the group: {moved} mapping{(moved == 1 ? "" : "s")} changed, "
                + $"including {newMain} → {oldMain} (.bak saved).", StatusKind.Success);
        }

        // The Switch confirmation, adding the populations when the new head's canonical word is not the
        // group's most popular.
        private string SwitchQuestion(string oldMain, string newMain) {
            int others = _groupings!.WithMain(oldMain).Count() - 1;
            string text = $"Make {newMain} the primary of the group instead of {oldMain}?\n\n{oldMain} will be grouped to {newMain} (Spelling)"
                + (others == 0 ? "." : $", and {others} other mapping{(others == 1 ? "" : "s")} will move from {oldMain} to {newMain}.");
            if (!_counts.IsLoaded) return text;
            // The group's names after the switch: the old head and its Spelling members.
            var candidates = new[] { oldMain }.Concat(SpellingMembers(oldMain));
            var leader = candidates.Select(k => (Key: k, Word: Canonical(k)))
                .Where(c => c.Word != null).OrderByDescending(c => c.Word!.Popularity).FirstOrDefault();
            var target = Canonical(newMain);
            if (leader.Word == null || leader.Key == newMain || leader.Word.Popularity <= (target?.Popularity ?? 0)) return text;
            return text + "\n\nThis makes a lower-population name the primary:\n"
                + $"    {target?.Word ?? newMain} ({newMain}): {Population(target)}, the new primary\n"
                + $"    {leader.Word.Word} ({leader.Key}): {Population(leader.Word)}, the highest in the group";
        }

        // A bucket's canonical (most popular) word, or null if no word in it has a count.
        private NameWord? Canonical(string key) {
            if (key.Length == 0) return null;
            var bucket = _counts.GetBucket(key);
            return bucket.Count > 0 && bucket[0].Popularity > 0 ? bucket[0] : null;
        }

        private static string Population(NameWord? word) =>
            word == null ? "no count" : word.Popularity.ToString("N0", CultureInfo.CurrentCulture);

        // Member keys grouped to mainKey as Spelling variants.
        private IEnumerable<string> SpellingMembers(string mainKey) =>
            _groupings!.WithMain(mainKey).Where(r => r.Reason == GroupingReason.Spelling).Select(r => r.Simplified);

        // The note shown when a Spelling member of the key's group has a more popular canonical word than the key.
        private ListLine? CreatePopulationNote(string key) {
            if (!_counts.IsLoaded || _groupings == null) return null;
            var primary = Canonical(key);
            var leader = SpellingMembers(key).Select(Canonical).Where(w => w != null).MaxBy(w => w!.Popularity);
            if (leader == null || leader.Popularity <= (primary?.Popularity ?? 0)) return null;
            return new ListLine("", leader.Word, $" has the highest population in the group: {Population(leader)}, vs "
                + $"{Population(primary)} for {primary?.Word ?? key}.", TextEmphasis.Bold, new NamePick(null, leader.Word));
        }

        // Runs an edit that saves the file; if the save fails (and the edit is undone), shows why.
        private async Task<bool> TrySaveAsync(Action edit, string verb) {
            try {
                edit();
                return true;
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
                SetStatus($"Save failed, so the grouping was not {verb}: {ex.Message}", StatusKind.Error);
                await _dialogs.ShowErrorAsync("Error Saving Groupings File", ex.Message);
                return false;
            }
        }

        // Fills in the names from a clicked line, first asking to discard unsaved edits if the clicked
        // line is for a different grouping.
        private async Task SelectLineAsync(ListLine? line) {
            if (line?.Pick is not { } pick) return;
            string primary = pick.Primary ?? PrimaryInput;
            if (primary == PrimaryInput && pick.Secondary == SecondaryInput) return;
            if (_editingRow != null && !_editingRow.HasKeys(_counts.GetKey(primary), _counts.GetKey(pick.Secondary))
                    && !await ConfirmDiscardEditsAsync()) {
                return;
            }
            SetInputs(primary, pick.Secondary, reloadFields: false);
        }

        // After a name is typed: updates the lists and the edit area. If that leaves a row with unsaved
        // edits, asks whether to discard them; if not, undoes the typing and restores the edits.
        private void OnNamesTyped(Action undoTyping) {
            var leftRow = _editingRow;
            bool hadEdits = HasUnsavedEdits;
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
            if (await _dialogs.ConfirmAsync("Discard Changes", $"Discard your unsaved changes to {leftRow.Main} → {leftRow.Simplified}?")) {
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

            string mainKey = _counts.GetKey(PrimaryInput);
            string memberKey = _counts.GetKey(SecondaryInput);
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
            OnPropertyChanged(nameof(HasUnsavedEdits));
            OnPropertyChanged(nameof(SaveButtonText));
            RaiseCanExecuteChanged();
        }

        private void RaiseCanExecuteChanged() {
            foreach (var command in _busyCommands) command.RaiseCanExecuteChanged();
        }

        private static bool SameKeys(GroupingRow? a, GroupingRow? b) =>
            a == null ? b == null : b != null && a.HasKeys(b.Main, b.Simplified);

        // The bucket's most popular word with a count, else the normalized input, else the key.
        private string ExampleWord(string key, string input) {
            var bucket = _counts.GetBucket(key);
            if (bucket.Count > 0 && bucket[0].Popularity > 0) return bucket[0].Word;
            string normalized = WordCounts.NormalizeInput(input);
            if (normalized.Length > 0) return normalized;
            return bucket.Count > 0 ? bucket[0].Word : key;
        }

        // A name to type for a key: the row's example word if it has that key, else the bucket's most
        // popular word, else the key itself.
        private string NameFor(string key, string example) {
            if (example.Length > 0 && _counts.GetKey(example) == key) return example;
            var bucket = _counts.GetBucket(key);
            return bucket.Count > 0 ? bucket[0].Word : key;
        }

        // Rebuilds the primary name's key header, population note, bucket/group lines, and membership list.
        private void RefreshPrimary() {
            string key = _counts.GetKey(PrimaryInput);
            PrimaryHeader = NameHeader.ForKey(_counts, key);
            PopulationNote = key.Length == 0 ? null : CreatePopulationNote(key);
            if (key.Length == 0) {
                PrimaryLines = [];
                PrimaryMemberOf = [];
                return;
            }
            var lines = new List<ListLine> { BucketTitleLine(key) };
            AddBucketWords(lines, key, WordCounts.NormalizeInput(PrimaryInput), pickable: false);
            var groupRows = (_groupings?.WithMain(key) ?? [])
                .OrderBy(r => r.Reason)
                .ThenByDescending(r => r.Similarity)
                .ThenByDescending(r => _counts.GetTotals(r.Simplified).Total)
                .ThenBy(r => r.Simplified, StringComparer.Ordinal)
                .ToList();
            // If the name to group's key is a member of this group, it matches every other member
            // through the main key: show that similarity under each of them.
            string secondaryKey = _counts.GetKey(SecondaryInput);
            var secondaryRow = groupRows.Find(r => r.Simplified == secondaryKey);
            foreach (var row in groupRows) {
                lines.Add(ListLine.Plain(""));
                lines.Add(HeadedGroupLine(row));
                if (secondaryRow != null && row != secondaryRow) lines.Add(SharedGroupLine(secondaryRow, row));
                AddBucketWords(lines, row.Simplified, row.Example, pickable: true);
            }
            PrimaryLines = lines;
            PrimaryMemberOf = MemberOfLines(key);
        }

        // Rebuilds the secondary name's key header, bucket lines, and membership list.
        private void RefreshSecondary() {
            string key = _counts.GetKey(SecondaryInput);
            SecondaryHeader = NameHeader.ForKey(_counts, key);
            if (key.Length == 0) {
                SecondaryLines = [];
                SecondaryMemberOf = [];
                return;
            }
            var lines = new List<ListLine> { BucketTitleLine(key) };
            AddBucketWords(lines, key, WordCounts.NormalizeInput(SecondaryInput), pickable: false);
            SecondaryLines = lines;
            SecondaryMemberOf = MemberOfLines(key);
        }

        private ListLine BucketTitleLine(string key) {
            var totals = _counts.GetTotals(key);
            string suffix = !_counts.IsLoaded ? ""
                : totals.Total == 0 ? "  (no count)"
                : $"  ({totals.Total:N0} total: {totals.Given:N0} given, {totals.Family:N0} family)";
            return new ListLine("", key, suffix, TextEmphasis.Italic);
        }

        // Adds a bucket's words, the canonical (most popular) one in bold, then at most
        // MaxZeroCountWordsShown words with no count. Without counts, shows only fallbackWord.
        // Pickable words fill in the Name to Group box when clicked.
        private void AddBucketWords(List<ListLine> lines, string key, string fallbackWord, bool pickable) {
            NamePick? Pick(string word) => pickable ? new NamePick(null, word) : null;
            if (!_counts.IsLoaded) {
                if (!string.IsNullOrWhiteSpace(fallbackWord)) lines.Add(new ListLine("  " + fallbackWord, "", "", Pick: Pick(fallbackWord)));
                return;
            }
            var words = _counts.GetBucket(key);
            if (words.Count == 0) {
                lines.Add(string.IsNullOrWhiteSpace(fallbackWord) ? ListLine.Plain("  (no count)")
                    : new ListLine($"  {fallbackWord}  (no count)", "", "", Pick: Pick(fallbackWord)));
                return;
            }
            int withCount = 0, zeroShown = 0, zeroSkipped = 0;
            foreach (var word in words) {
                if (word.Popularity > 0) {
                    string suffix = $"  ({word.Popularity:N0} | g: {word.Given:N0}, f: {word.Family:N0})";
                    lines.Add(withCount++ == 0
                        ? new ListLine("  ", word.Word, suffix, TextEmphasis.Bold, Pick(word.Word))
                        : new ListLine("  " + word.Word + suffix, "", "", Pick: Pick(word.Word)));
                } else if (zeroShown < MaxZeroCountWordsShown) {
                    zeroShown++;
                    lines.Add(new ListLine($"  {word.Word}  (0)", "", "", Pick: Pick(word.Word)));
                } else {
                    zeroSkipped++;
                }
            }
            if (zeroSkipped > 0) lines.Add(ListLine.Plain($"  ... (+{zeroSkipped:N0} more with 0 count)"));
        }

        // A group the primary key heads: the member key in italic, then the row's details. Clicking it
        // puts the member key's example word in the Name to Group box.
        private ListLine HeadedGroupLine(GroupingRow row) {
            string example = string.IsNullOrWhiteSpace(row.Example) ? "" : $", ex={row.Example}";
            string counts = "";
            if (_counts.IsLoaded) {
                var totals = _counts.GetTotals(row.Simplified);
                counts = totals.Total > 0 ? $", {totals.Total:N0} ({totals.Given:N0}g / {totals.Family:N0}f)" : ", no count";
            }
            string suffix = $"  ({row.Reason}, {GroupingRow.FormatSimilarity(row.Similarity)}{example}{counts}){NotePart(row)}";
            return new ListLine("", row.Simplified, suffix, TextEmphasis.Italic, new NamePick(null, NameFor(row.Simplified, row.Example)));
        }

        // The similarity between two members of the same group: the product of their similarities to the
        // main key. The listed member comes first, then the name to group's member, such as
        // "bil ↔ wilaim = 0.931  (0.95 × 0.98)".
        private static ListLine SharedGroupLine(GroupingRow from, GroupingRow to) {
            static string Format(decimal value) => value.ToString("0.00##", CultureInfo.InvariantCulture);
            return new ListLine($"  {to.Simplified} ↔ {from.Simplified} = {Format(to.Similarity * from.Similarity)}"
                + $"  ({Format(to.Similarity)} × {Format(from.Similarity)})", "", "", IsDerived: true);
        }

        // The groups a key is a member of. Clicking one puts both of its names in the name boxes.
        private List<ListLine> MemberOfLines(string key) =>
            _groupings?.WithMember(key).Select(row => new ListLine("", Describe(row.Main, row.MainExample),
                $" → {row.Simplified}  ({row.Reason}, {GroupingRow.FormatSimilarity(row.Similarity)}){NotePart(row)}",
                TextEmphasis.Italic, new NamePick(NameFor(row.Main, row.MainExample), NameFor(row.Simplified, row.Example))))
                .ToList() ?? [];

        private static string NotePart(GroupingRow row) => string.IsNullOrWhiteSpace(row.Note) ? "" : " — " + row.Note;

        // A key, followed by its example word in parentheses (omitted only if the row has none).
        private static string Describe(string key, string example) =>
            string.IsNullOrWhiteSpace(example) ? key : $"{key} ({example})";

        // Shows why the current pair cannot be added, or warnings about it, replacing the status.
        private void UpdateWarnings() {
            string mainKey = _counts.GetKey(PrimaryInput);
            string memberKey = _counts.GetKey(SecondaryInput);
            if (IsEditMode) {
                SetStatus("", StatusKind.None);
                return;
            }
            if (mainKey.Length > 0 && mainKey == memberKey) {
                SetStatus("The main and simplified keys are the same (cannot add).", StatusKind.Error);
                return;
            }
            var warnings = new List<string>();
            bool memberHeads = memberKey.Length > 0 && _groupings?.IsMain(memberKey) == true;
            // A Spelling grouping whose member's canonical word is more popular than the main key's.
            var (mainWord, memberWord) = (Canonical(mainKey), Canonical(memberKey));
            bool morePopular = Reason == GroupingReason.Spelling && mainKey.Length > 0 && memberWord != null
                && memberWord.Popularity > (mainWord?.Popularity ?? 0);
            string mainName = mainWord?.Word ?? mainKey;
            if (mainKey.Length > 0 && _groupings?.Find(memberKey, mainKey) is { } reverse) {
                // The pair is already grouped the other way: say that rather than suggest it.
                warnings.Add($"Warning: {memberKey} → {mainKey} ({reverse.Reason}, {GroupingRow.FormatSimilarity(reverse.Similarity)}) "
                    + "already exists: this pair the other way round (allowed).");
            } else if (memberHeads && morePopular) {
                warnings.Add($"Warning: '{memberKey}' already heads a group and {memberWord!.Word} is more popular "
                    + $"({Population(memberWord)} vs {Population(mainWord)} for {mainName}). "
                    + $"Consider grouping {mainName} to {memberWord.Word} instead (allowed).");
            } else if (memberHeads) {
                warnings.Add($"Warning: '{memberKey}' already heads a group (allowed).");
            } else if (morePopular) {
                warnings.Add($"Warning: {memberWord!.Word} ({Population(memberWord)}) is more popular than {mainName} "
                    + $"({Population(mainWord)}). Consider making {memberWord.Word} the primary (allowed).");
            }
            if (mainKey.Length > 0 && _groupings?.IsMember(mainKey) == true) {
                warnings.Add($"Warning: '{mainKey}' is already a member of another group. Prefer grouping to the canonical key (allowed).");
            }
            SetStatus(string.Join(Environment.NewLine, warnings),
                warnings.Count > 0 ? StatusKind.Warning : StatusKind.None);
        }

        private const string InvalidSimilarityMessage =
            "Invalid similarity (must be above 0 and up to 1, with at most two decimals, e.g. 0.85).";

        private static string DefaultSimilarityText(GroupingReason reason) =>
            GroupingRow.FormatSimilarity(GroupingRow.DefaultSimilarity(reason));

        private void SetStatus(string text, StatusKind kind) {
            StatusText = text;
            StatusKind = kind;
        }

        private string CurrentGroupingsPath() => _groupings?.FilePath ?? AppSettings.Choose(_settings.GroupingsPath, _defaults.Groupings);

        // Saving settings is best effort: failing to remember a path should not stop the app.
        private void SaveSettings() {
            try {
                _settings.Save(_settingsPath);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                // Ignored: the app keeps working with the paths in memory.
            }
        }

        private static string JoinLines(string first, string? second) =>
            string.IsNullOrEmpty(second) ? first : first + Environment.NewLine + second;

        // Joins two optional notes; null if there are none.
        private static string? JoinNotes(string? first, string? second) =>
            string.IsNullOrEmpty(first) ? second : JoinLines(first, second);
    }

    /// <summary>One mapping in the Grouper's review list.</summary>
    /// <param name="Row">The mapping.</param>
    public sealed record ReviewItem(GroupingRow Row) {
        /// <summary>The example words, such as <c>michael → mike</c> (the keys when a row has none).</summary>
        public string Names => $"{(Row.MainExample.Length > 0 ? Row.MainExample : Row.Main)} → {(Row.Example.Length > 0 ? Row.Example : Row.Simplified)}";

        /// <summary>The keys, reason and similarity, and the review date if any, such as
        /// <c>michel → mike · Nickname 0.90 · reviewed 2026-12-10</c>.</summary>
        public string Details => $"{Row.Main} → {Row.Simplified} · {Row.Reason} {GroupingRow.FormatSimilarity(Row.Similarity)}"
            + (Row.Reviewed is { } d ? $" · reviewed {GroupingRow.FormatReviewed(d)}" : "");

        /// <summary>Whether the mapping has been reviewed.</summary>
        public bool IsReviewed => Row.Reviewed != null;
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
