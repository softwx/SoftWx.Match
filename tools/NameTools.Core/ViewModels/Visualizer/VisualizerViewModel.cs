// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>The Word Match Visualizer's main window: type a name word to see the words that match it
    /// best, and how each match method rates a chosen word. Holds no UI types, so any UI framework
    /// can bind to it.</summary>
    public sealed class VisualizerViewModel : ToolViewModel, IDisposable {
        /// <summary>The app's display name.</summary>
        public const string AppName = "Word Match Visualizer";

        /// <summary>The most matches listed until the user picks another number.</summary>
        public const int DefaultMaxResults = 100;

        /// <summary>The largest number of matches that can be listed.</summary>
        public const int MaxResultsLimit = 10_000;

        /// <summary>The numbers offered in the max matches list; any other from 1 to
        /// <see cref="MaxResultsLimit"/> can be typed.</summary>
        public static IReadOnlyList<int> MaxResultsChoices { get; } = [25, 50, 100, 250, 500, 1000, 5000];

        /// <summary>The code lengths offered in both lists; any other from 1 to
        /// <see cref="PhoneticCodes.MaxCodeLength"/> can be typed.</summary>
        public static IReadOnlyList<int> CodeLengthChoices { get; } = [4, 5, 6, 7, 8, 10, 12];

        private NameGroupIndex _groups = NameGroupIndex.Empty;
        private MatchAdjustments _savedAdjustments = new();
        private PhoneticCodes _codes;
        private WordMatcher _matcher;
        private CancellationTokenSource? _searchCts;

        private string _adjustmentsPath = "";
        private string _input = "";
        private NameHeader _inputHeader = NameHeader.None;
        private string _inputCounts = "";
        private IReadOnlyList<MatchRow> _results = [];
        private MatchRow? _selectedResult;
        private MatchDetailView? _detail;
        private NameWord? _detailWord;
        private string _detailInput = "";
        private string _searchInfo = "";
        private readonly AdjustmentRow[] _allAdjustments;
        private bool _adjustmentsLoadFailed;
        private int _groupedRowCount;

        /// <summary>Creates the view model. Call <see cref="ToolViewModel.InitializeAsync"/> once the window is shown.</summary>
        /// <param name="dialogs">Shows dialogs for the view model.</param>
        /// <param name="settingsPath">The settings file, or <see langword="null"/> for the per-user
        /// default (see <see cref="AppSettings.GetFilePath"/>).</param>
        /// <param name="defaults">The default files, or <see langword="null"/> to read them from
        /// <see cref="DefaultFiles.FileName"/> at startup and on each reload.</param>
        public VisualizerViewModel(IDialogService dialogs, string? settingsPath = null, DefaultFiles? defaults = null)
                : base(AppName, "WordMatchVisualizer", dialogs, settingsPath, defaults) {
            MaxResults = new NumberBox(Settings.MaxResults, DefaultMaxResults, MaxResultsLimit, saved => {
                Settings.MaxResults = saved;
                SaveSettings();
                StartSearch();
            }, NumberStyles.AllowThousands);
            CodeLength = new NumberBox(Settings.CodeLength, PhoneticCodes.DefaultCodeLength, PhoneticCodes.MaxCodeLength, saved => {
                Settings.CodeLength = saved;
                SaveSettings();
                CodesCompletion = RecodeAsync();
            });
            AmphoneLength = new NumberBox(Settings.AmphoneLength, Amphone.DefaultMaxLength, PhoneticCodes.MaxCodeLength, saved => {
                Settings.AmphoneLength = saved;
                SaveSettings();
                CodesCompletion = RecodeAsync();
            });
            _codes = PhoneticCodes.Create(Counts, CodeLength.Value, AmphoneLength.Value);
            var excluded = Settings.ExcludedMethods ?? [];
            Adjustments = [.. MatchAdjustments.Methods.Select(m => new AdjustmentRow(m, OnAdjustmentEdited, OnIncludedChanged,
                isIncluded: !excluded.Contains(m.ToString(), StringComparer.OrdinalIgnoreCase)))];
            ShortKeyAdjustments = [.. Enumerable.Range(1, MatchAdjustments.MaxShortKeyLength).Select(n => new AdjustmentRow(n, OnAdjustmentEdited))];
            _allAdjustments = [.. Adjustments, .. ShortKeyAdjustments];
            _matcher = new WordMatcher(Counts, _groups, _savedAdjustments, _codes,
                Adjustments.Where(a => !a.IsIncluded).Select(a => a.Method));
            OpenAdjustmentsCommand = new RelayCommand(OpenAdjustmentsAsync, () => !IsBusy);
            SaveAdjustmentsCommand = new RelayCommand(SaveAdjustmentsAsync, () => HasUnsavedChanges && AdjustmentsValid);
            RevertAdjustmentsCommand = new RelayCommand(RevertAdjustments, () => HasUnsavedChanges);
            DefaultAdjustmentsCommand = new RelayCommand(DefaultAdjustments);
            BusyCommands = [.. BusyCommands, OpenAdjustmentsCommand];
            ShowAdjustments(_savedAdjustments);
        }

        /// <summary>The adjustments file in use.</summary>
        public string AdjustmentsPath { get => _adjustmentsPath; private set => SetProperty(ref _adjustmentsPath, value); }

        /// <summary>The name word typed. Each change starts a new search.</summary>
        public string Input {
            get => _input;
            set {
                if (SetProperty(ref _input, value ?? "")) StartSearch();
            }
        }

        /// <summary>The most matches listed, from 1 to <see cref="MaxResultsLimit"/>. A change searches again.</summary>
        public NumberBox MaxResults { get; }

        /// <summary>The Double Metaphone code length, from 1 to <see cref="PhoneticCodes.MaxCodeLength"/>. A change
        /// works out every word's codes again, then searches again.</summary>
        public NumberBox CodeLength { get; }

        /// <summary>The Amphone code length. It works as <see cref="CodeLength"/> does.</summary>
        public NumberBox AmphoneLength { get; }

        /// <summary>The latest change of either code length, for tests.</summary>
        internal Task CodesCompletion { get; private set; } = Task.CompletedTask;

        // Works out every word's codes again for a new length, off the UI thread, reusing the unchanged algorithm's
        // codes when only one length changed. The old codes stay in use until then, and a result is dropped if the
        // length or the words changed meanwhile.
        private async Task RecodeAsync() {
            var counts = Counts;
            var current = _codes;
            int length = CodeLength.Value, amphoneLength = AmphoneLength.Value;
            var codes = await Task.Run(() => current.WithCodeLength(length).WithAmphoneLength(amphoneLength));
            if (counts != Counts || length != CodeLength.Value || amphoneLength != AmphoneLength.Value) return;
            _codes = codes;
            RebuildMatcher();
        }

        /// <summary>The typed word's simplified key and its bucket's counts.</summary>
        public NameHeader InputHeader { get => _inputHeader; private set => SetProperty(ref _inputHeader, value); }

        /// <summary>The typed word's own counts, such as <c>william: 3,456 given / 12 family</c>.</summary>
        public string InputCounts { get => _inputCounts; private set => SetProperty(ref _inputCounts, value); }

        /// <summary>The typed word itself if it is in the word counts (method <c>Exact</c>), then the best matches,
        /// highest similarity first.</summary>
        public IReadOnlyList<MatchRow> Results { get => _results; private set => SetProperty(ref _results, value); }

        /// <summary>The match whose details are shown.</summary>
        public MatchRow? SelectedResult {
            get => _selectedResult;
            set {
                if (!SetProperty(ref _selectedResult, value) || value == null) return;
                _detailWord = value.NameWord;
                _detailInput = WordCounts.NormalizeInput(Input);
                UpdateDetail();
            }
        }

        /// <summary>How similar every method finds the selected match, or <see langword="null"/> if none is selected.
        /// It stays while the typed word is unchanged, even if new adjustments drop the word from the list.</summary>
        public MatchDetailView? Detail { get => _detail; private set => SetProperty(ref _detail, value); }

        /// <summary>A summary of the last search, such as <c>100 matches from 195,209 words in 45 ms</c>.</summary>
        public string SearchInfo { get => _searchInfo; private set => SetProperty(ref _searchInfo, value); }

        /// <summary>The confidence penalty for each method, editable.</summary>
        public IReadOnlyList<AdjustmentRow> Adjustments { get; }

        /// <summary>The short-key penalties (for simplified keys of 1, 2 and 3 letters), editable. They have no
        /// checkbox.</summary>
        public IReadOnlyList<AdjustmentRow> ShortKeyAdjustments { get; }

        /// <summary>Whether the penalties differ from the saved file, or the file held old-style multipliers that
        /// were converted to penalties and not yet saved.</summary>
        public override bool HasUnsavedChanges => _savedAdjustments.ConvertedFromMultipliers
            || _allAdjustments.Any(a => a.Value is not { } v || v != a.ValueIn(_savedAdjustments));

        /// <summary>Whether every penalty is a number from 0 up to 1.</summary>
        public bool AdjustmentsValid => _allAdjustments.All(a => a.IsValid);

        /// <summary>File &gt; Open Adjustments.</summary>
        public RelayCommand OpenAdjustmentsCommand { get; }

        /// <summary>Saves the adjustments to their file.</summary>
        public RelayCommand SaveAdjustmentsCommand { get; }

        /// <summary>Puts back the saved adjustments.</summary>
        public RelayCommand RevertAdjustmentsCommand { get; }

        /// <summary>Puts in the default adjustments (not saved until Save).</summary>
        public RelayCommand DefaultAdjustmentsCommand { get; }

        /// <summary>The search in progress or last finished, for tests.</summary>
        internal Task SearchCompletion { get; private set; } = Task.CompletedTask;

        /// <inheritdoc/>
        public override async Task<bool> ConfirmDiscardAsync() =>
            !HasUnsavedChanges || await Dialogs.ConfirmAsync("Discard Changes",
                "Discard your unsaved changes to the confidence penalties?");

        /// <inheritdoc/>
        protected override string MissingCountsAdvice =>
            "There is nothing to search until you choose one with File > Open Word Counts.";

        /// <inheritdoc/>
        protected override void RefreshForCounts() => RebuildMatcher();

        /// <inheritdoc/>
        protected override async Task ReloadAsync() {
            if (!await ConfirmDiscardAsync()) return;
            var notes = new List<string>();
            var kind = StatusKind.Success;
            void Note(string? note, StatusKind noteKind) {
                if (note == null) return;
                notes.Add(note);
                if (noteKind > kind) kind = noteKind;
            }
            ReloadDefaults();
            Note(Defaults.Problem, StatusKind.Warning);
            Note(await LoadCountsAsync(AppSettings.Choose(Settings.WordCountsPath, Defaults.WordCounts)), StatusKind.Warning);
            string groupingsPath = AppSettings.Choose(Settings.GroupingsPath, Defaults.Groupings);
            Note(groupingsPath.Length == 0 ? "No groupings file: name groups will not match. Use File > Open Groupings."
                : await LoadGroupingsAsync(groupingsPath), StatusKind.Warning);
            string adjustmentsPath = AppSettings.Choose(Settings.AdjustmentsPath, Defaults.Adjustments);
            Note(await LoadAdjustmentsAsync(adjustmentsPath), StatusKind.Warning);
            notes.Insert(0, DataNotes.Loaded(GroupCountText(), Counts));
            SetStatus(string.Join(Environment.NewLine, notes), kind);
            RebuildMatcher();
        }

        /// <summary>Puts new word counts in use together with their phonetic codes, which are worked out off the UI
        /// thread.</summary>
        /// <param name="counts">The word counts.</param>
        /// <returns>A task that completes when they are in use.</returns>
        protected override async Task UseCountsAsync(WordCounts counts) {
            int length = CodeLength.Value, amphoneLength = AmphoneLength.Value;
            var codes = await Task.Run(() => PhoneticCodes.Create(counts, length, amphoneLength));
            Counts = counts;
            _codes = codes;
            // A length may have changed meanwhile; RecodeAsync then catches up.
            if (length != CodeLength.Value || amphoneLength != AmphoneLength.Value) CodesCompletion = RecodeAsync();
        }

        // Loads the groupings; returns a note for the status if they could not be loaded.
        private async Task<string?> LoadGroupingsAsync(string path) {
            _groupedRowCount = 0;
            try {
                var rows = GroupingsFile.Read(path);
                _groups = new NameGroupIndex(rows);
                _groupedRowCount = rows.Count;
                Settings.GroupingsPath = DefaultFiles.Remembered(path, Defaults.Groupings);
                SaveSettings();
                GroupingsPath = path;
                return null;
            } catch (Exception ex) when (ex is IOException or GroupingsFileException or UnauthorizedAccessException) {
                _groups = NameGroupIndex.Empty;
                GroupingsPath = "";
                string message = ex is FileNotFoundException ? $"The groupings file {path} does not exist."
                    : $"Could not open {Path.GetFileName(path)}: name groups will not match. {ex.Message}";
                if (ex is GroupingsFileException { RowErrors.Count: > 0 } rowsEx) {
                    await Dialogs.ShowRowErrorsAsync("Invalid Groupings File",
                        $"{path} was not opened because it has {GroupingsFile.InvalidRows(rowsEx.RowErrors.Count)}. "
                        + "Fix it in the Simplified Name Grouper or a text editor, then reload.", rowsEx.RowErrors);
                } else if (ex is not FileNotFoundException) {
                    await Dialogs.ShowErrorAsync("Error Opening Groupings File", message);
                }
                return message;
            }
        }

        private string GroupCountText() => GroupingsPath.Length == 0 ? "no groupings" : $"{_groupedRowCount:N0} groupings";

        // Loads the adjustments (defaults if the file does not exist yet); returns a note if it was invalid.
        private async Task<string?> LoadAdjustmentsAsync(string path) {
            AdjustmentsPath = path;
            string? note = null;
            if (path.Length == 0) {
                _adjustmentsLoadFailed = false;
                _savedAdjustments = new MatchAdjustments();
                note = "No penalties file: using the defaults.";
            } else if (!File.Exists(path)) {
                _adjustmentsLoadFailed = false;
                _savedAdjustments = new MatchAdjustments();
            } else {
                try {
                    _savedAdjustments = MatchAdjustments.Load(path);
                    _adjustmentsLoadFailed = false;
                    if (_savedAdjustments.ConvertedFromMultipliers) {
                        note = $"{Path.GetFileName(path)} held multipliers, converted to penalties of 1 − the multiplier. Save to write them as penalties.";
                    }
                } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) {
                    _adjustmentsLoadFailed = true;
                    _savedAdjustments = new MatchAdjustments();
                    note = $"Could not load {Path.GetFileName(path)}, so the defaults are in use: {ex.Message}";
                    await Dialogs.ShowErrorAsync("Error Loading Penalties", note);
                }
            }
            ShowAdjustments(_savedAdjustments);
            return note;
        }

        /// <inheritdoc/>
        protected override async Task OpenGroupingsAsync() {
            string? path = await Dialogs.PickFileToOpenAsync("Open Groupings", GroupingsPath.Length > 0 ? GroupingsPath : AppSettings.Choose(Settings.GroupingsPath, Defaults.Groupings));
            if (path == null) return;
            string? note = await LoadGroupingsAsync(path);
            SetStatus(note ?? $"Loaded {GroupCountText()} from {Path.GetFileName(path)}.", note == null ? StatusKind.Success : StatusKind.Error);
            RebuildMatcher();
        }

        private async Task OpenAdjustmentsAsync() {
            if (!await ConfirmDiscardAsync()) return;
            string? path = await Dialogs.PickFileToOpenAsync("Open Penalties", AdjustmentsPath);
            if (path == null) return;
            string? note = await LoadAdjustmentsAsync(path);
            bool converted = _savedAdjustments.ConvertedFromMultipliers;
            if (note == null || converted) {
                Settings.AdjustmentsPath = DefaultFiles.Remembered(path, Defaults.Adjustments);
                SaveSettings();
            }
            SetStatus(note ?? $"Loaded the penalties from {Path.GetFileName(path)}.",
                note == null ? StatusKind.Success : converted ? StatusKind.Warning : StatusKind.Error);
            RebuildMatcher();
        }

        // Saves the current penalties to AdjustmentsPath (asking first if the file failed to load or picking a path if none).
        private async Task SaveAdjustmentsAsync() {
            var adjustments = CurrentAdjustments();
            if (adjustments == null) return;
            string path = AdjustmentsPath;
            if (path.Length == 0) {
                string? picked = await Dialogs.PickFileToSaveAsync("Save Penalties", GroupingsPath, MatchAdjustments.DefaultFileName);
                if (picked == null) return;
                path = picked;
            } else if (_adjustmentsLoadFailed && !await Dialogs.ConfirmAsync(
                    "Replace Penalties File?",
                    $"{Path.GetFileName(path)} could not be loaded. Replace it with the current penalties?",
                    "Replace", "Cancel")) {
                return;
            }
            try {
                adjustments.Save(path);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                SetStatus($"Could not save the penalties: {ex.Message}", StatusKind.Error);
                await Dialogs.ShowErrorAsync("Error Saving Penalties", ex.Message);
                return;
            }
            _adjustmentsLoadFailed = false;
            _savedAdjustments = adjustments;
            if (path != AdjustmentsPath) {
                AdjustmentsPath = path;
                Settings.AdjustmentsPath = DefaultFiles.Remembered(path, Defaults.Adjustments);
                SaveSettings();
            }
            ShowAdjustments(adjustments);
            SetStatus($"Saved the penalties to {Path.GetFileName(path)}.", StatusKind.Success);
        }

        private void RevertAdjustments() {
            ShowAdjustments(_savedAdjustments);
            RebuildMatcher();
        }

        private void DefaultAdjustments() {
            ShowAdjustments(new MatchAdjustments());
            RebuildMatcher();
        }

        // Shows adjustments in the editable rows without searching once per row.
        private void ShowAdjustments(MatchAdjustments adjustments) {
            foreach (var row in _allAdjustments) row.SetValue(row.ValueIn(adjustments), row.ValueIn(_savedAdjustments));
            OnAdjustmentsChanged();
        }

        private void OnAdjustmentEdited() {
            OnAdjustmentsChanged();
            if (AdjustmentsValid) RebuildMatcher();
        }

        private void OnAdjustmentsChanged() {
            OnPropertyChanged(nameof(HasUnsavedChanges));
            OnPropertyChanged(nameof(AdjustmentsValid));
            SaveAdjustmentsCommand.RaiseCanExecuteChanged();
            RevertAdjustmentsCommand.RaiseCanExecuteChanged();
        }

        private MatchAdjustments? CurrentAdjustments() {
            var adjustments = new MatchAdjustments();
            foreach (var row in _allAdjustments) {
                if (row.Value is not { } value) return null;
                row.SetIn(adjustments, value);
            }
            return adjustments;
        }

        // Makes a matcher from the current files, adjustments and included methods, then searches again.
        private void RebuildMatcher() {
            _matcher = new WordMatcher(Counts, _groups, CurrentAdjustments() ?? _savedAdjustments, _codes,
                Adjustments.Where(a => !a.IsIncluded).Select(a => a.Method));
            StartSearch();
        }

        // A method was checked or unchecked: remember it per user (not in the penalties file) and search again.
        private void OnIncludedChanged() {
            var excluded = Adjustments.Where(a => !a.IsIncluded).Select(a => a.Method.ToString()).ToList();
            Settings.ExcludedMethods = excluded.Count > 0 ? excluded : null;
            SaveSettings();
            RebuildMatcher();
        }

        /// <summary>Cancels any search in progress.</summary>
        public void Dispose() {
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            _searchCts = null;
        }

        // Cancels any prior search, updates input headers, and starts a background search.
        private void StartSearch() {
            _searchCts?.Cancel();
            _searchCts?.Dispose();
            var cts = _searchCts = new CancellationTokenSource();
            string key = Counts.GetKey(Input);
            InputHeader = NameHeader.ForKey(Counts, key);
            string word = WordCounts.NormalizeInput(Input);
            InputCounts = word.Length == 0 || !Counts.IsLoaded ? ""
                : Counts.Find(word) is { } found ? $"{found.Word}: {found.Given:N0} given / {found.Family:N0} family"
                : $"{word}: not in the word counts";
            SearchCompletion = RunSearchAsync(_matcher, Input, cts);
        }

        // Executes matcher.Search on a background thread and applies results if still current.
        private async Task RunSearchAsync(WordMatcher matcher, string input, CancellationTokenSource cts) {
            WordSearchResult result;
            int max = MaxResults.Value;
            try {
                result = await Task.Run(() => matcher.Search(input, max, cts.Token), cts.Token);
            } catch (OperationCanceledException) {
                return;
            }
            if (cts != _searchCts) return;
            // The search leaves out the word itself, so it goes first here and counts toward the most to list.
            var rows = result.Matches.Select(m => (m.Word, m.Similarity, Method: m.Method.DisplayName(m.GroupReason)));
            if (matcher.Counts.Find(result.Input) is { } exact) rows = rows.Prepend((exact, 1.0, "Exact")).Take(max);
            Results = [.. rows.Select((r, i) => new MatchRow(i + 1, r.Word, r.Similarity, r.Method))];
            SearchInfo = result.Input.Length == 0 ? ""
                : $"{Results.Count:N0} matches from {result.WordsSearched:N0} words in {result.Elapsed.TotalMilliseconds:N0} ms";
            // Keep the same word selected if it is still listed (it is a new row object either way) and its
            // details are still shown, which they are not once a different word is typed.
            UpdateDetail();
            _selectedResult = Results.FirstOrDefault(r => r.Word == _detailWord?.Word);
            OnPropertyChanged(nameof(SelectedResult));
        }

        // Recomputes the method-by-method explanation for the selected word when it matches the current input.
        private void UpdateDetail() {
            if (_detailWord == null || _detailInput != WordCounts.NormalizeInput(Input)) {
                _detailWord = null;
                Detail = null;
                return;
            }
            Detail = new MatchDetailView(_matcher.Explain(Input, _detailWord));
        }
    }
}
