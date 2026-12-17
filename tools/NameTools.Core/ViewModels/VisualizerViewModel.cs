// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
    public sealed class VisualizerViewModel : ObservableObject, IDisposable {
        /// <summary>The app's display name.</summary>
        public const string AppName = "Word Match Visualizer";

        /// <summary>The most matches listed until the user picks another number.</summary>
        public const int DefaultMaxResults = 100;

        /// <summary>The largest number of matches that can be listed.</summary>
        public const int MaxResultsLimit = 10_000;

        /// <summary>The numbers offered in the max matches list; any other from 1 to
        /// <see cref="MaxResultsLimit"/> can be typed.</summary>
        public static IReadOnlyList<int> MaxResultsChoices { get; } = [25, 50, 100, 250, 500, 1000, 5000];

        private readonly IDialogService _dialogs;
        private readonly string _settingsPath;
        private readonly AppSettings _settings;
        private readonly RelayCommand[] _busyCommands;
        private WordCounts _counts = WordCounts.Empty;
        private NameGroupIndex _groups = NameGroupIndex.Empty;
        private MatchAdjustments _savedAdjustments = new();
        private PhoneticCodes _codes;
        private WordMatcher _matcher;
        private CancellationTokenSource? _searchCts;

        private string _title = AppName;
        private string _groupingsPath = "";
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
        private string _statusText = "";
        private StatusKind _statusKind;
        private bool _isBusy;
        private int _maxResults;
        private string _maxResultsText;
        private int _codeLength;
        private string _codeLengthText;
        private int _amphoneLength;
        private string _amphoneLengthText;
        private readonly DefaultFiles? _fixedDefaults;
        private readonly AdjustmentRow[] _allAdjustments;
        private DefaultFiles _defaults;
        private bool _adjustmentsLoadFailed;

        /// <summary>Creates the view model. Call <see cref="InitializeAsync"/> once the window is shown.</summary>
        /// <param name="dialogs">Shows dialogs for the view model.</param>
        /// <param name="settingsPath">The settings file, or <see langword="null"/> for the per-user
        /// default (see <see cref="AppSettings.GetFilePath"/>).</param>
        /// <param name="defaults">The default files, or <see langword="null"/> to read them from
        /// <see cref="DefaultFiles.FileName"/> at startup and on each reload.</param>
        public VisualizerViewModel(IDialogService dialogs, string? settingsPath = null, DefaultFiles? defaults = null) {
            _dialogs = dialogs;
            _fixedDefaults = defaults;
            _defaults = defaults ?? DefaultFiles.Load();
            _settingsPath = settingsPath ?? AppSettings.GetFilePath("WordMatchVisualizer");
            _settings = AppSettings.Load(_settingsPath);
            _maxResults = _settings.MaxResults is int saved and >= 1 and <= MaxResultsLimit ? saved : DefaultMaxResults;
            _maxResultsText = _maxResults.ToString(CultureInfo.CurrentCulture);
            _codeLength = _settings.CodeLength is int length && PhoneticCodes.IsValidLength(length) ? length : PhoneticCodes.DefaultCodeLength;
            _codeLengthText = _codeLength.ToString(CultureInfo.CurrentCulture);
            _amphoneLength = _settings.AmphoneLength is int amphone && PhoneticCodes.IsValidLength(amphone) ? amphone : Amphone.DefaultMaxLength;
            _amphoneLengthText = _amphoneLength.ToString(CultureInfo.CurrentCulture);
            _codes = PhoneticCodes.Create(_counts, _codeLength, _amphoneLength);
            var excluded = _settings.ExcludedMethods ?? [];
            Adjustments = [.. MatchAdjustments.Methods.Select(m => new AdjustmentRow(m, OnAdjustmentEdited, OnIncludedChanged,
                isIncluded: !excluded.Contains(m.ToString(), StringComparer.OrdinalIgnoreCase)))];
            ShortKeyAdjustments = [.. Enumerable.Range(1, MatchAdjustments.MaxShortKeyLength).Select(n => new AdjustmentRow(n, OnAdjustmentEdited))];
            _allAdjustments = [.. Adjustments, .. ShortKeyAdjustments];
            _matcher = new WordMatcher(_counts, _groups, _savedAdjustments, _codes,
                Adjustments.Where(a => !a.IsIncluded).Select(a => a.Method));
            OpenGroupingsCommand = new RelayCommand(OpenGroupingsAsync, () => !IsBusy);
            OpenWordCountsCommand = new RelayCommand(OpenWordCountsAsync, () => !IsBusy);
            UseDefaultWordCountsCommand = new RelayCommand(UseDefaultWordCountsAsync, () => !IsBusy);
            OpenAdjustmentsCommand = new RelayCommand(OpenAdjustmentsAsync, () => !IsBusy);
            ReloadCommand = new RelayCommand(ReloadAsync, () => !IsBusy);
            SetThemeCommand = new RelayCommand(p => {
                if (p is AppTheme theme) Theme = theme;
                else if (p is string s && Enum.TryParse(s, out AppTheme parsed)) Theme = parsed;
                return Task.CompletedTask;
            });
            SaveAdjustmentsCommand = new RelayCommand(SaveAdjustmentsAsync, () => HasUnsavedAdjustments && AdjustmentsValid);
            RevertAdjustmentsCommand = new RelayCommand(RevertAdjustments, () => HasUnsavedAdjustments);
            DefaultAdjustmentsCommand = new RelayCommand(DefaultAdjustments);
            _busyCommands = [OpenGroupingsCommand, OpenWordCountsCommand, UseDefaultWordCountsCommand,
                OpenAdjustmentsCommand, ReloadCommand];
            ShowAdjustments(_savedAdjustments);
        }

        /// <summary>The window title.</summary>
        public string Title { get => _title; private set => SetProperty(ref _title, value); }

        /// <summary>The groupings file in use (read only here: edit it with the Simplified Name Grouper).</summary>
        public string GroupingsPath { get => _groupingsPath; private set => SetProperty(ref _groupingsPath, value); }

        /// <summary>The adjustments file in use.</summary>
        public string AdjustmentsPath { get => _adjustmentsPath; private set => SetProperty(ref _adjustmentsPath, value); }

        /// <summary>The name word typed. Each change starts a new search.</summary>
        public string Input {
            get => _input;
            set {
                if (SetProperty(ref _input, value ?? "")) StartSearch();
            }
        }

        /// <summary>The most matches listed, remembered between sessions.</summary>
        public int MaxResults => _maxResults;

        /// <summary>The max matches as typed or picked. A whole number from 1 to
        /// <see cref="MaxResultsLimit"/> takes effect at once (and searches again); anything else is
        /// marked invalid and the last valid number stays in use.</summary>
        public string MaxResultsText {
            get => _maxResultsText;
            set {
                if (!SetProperty(ref _maxResultsText, value ?? "")) return;
                bool valid = TryParseMaxResults(_maxResultsText, out int max);
                if (valid != MaxResultsValid) {
                    MaxResultsValid = valid;
                    OnPropertyChanged(nameof(MaxResultsValid));
                }
                if (!valid || max == _maxResults) return;
                _maxResults = max;
                OnPropertyChanged(nameof(MaxResults));
                _settings.MaxResults = max == DefaultMaxResults ? null : max;
                SaveSettings();
                StartSearch();
            }
        }

        /// <summary>Whether <see cref="MaxResultsText"/> is a usable number.</summary>
        public bool MaxResultsValid { get; private set; } = true;

        private static bool TryParseMaxResults(string text, out int max) =>
            int.TryParse(text.Trim(), NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out max)
            && max >= 1 && max <= MaxResultsLimit;

        /// <summary>The Double Metaphone code length in use, remembered between sessions.</summary>
        public int CodeLength => _codeLength;

        /// <summary>The Double Metaphone code length as typed. A whole number from 1 to
        /// <see cref="PhoneticCodes.MaxCodeLength"/> takes effect at once: every word's codes are worked out
        /// again, then the search runs again. Anything else is marked invalid and the last valid length stays
        /// in use.</summary>
        public string CodeLengthText {
            get => _codeLengthText;
            set {
                if (!SetProperty(ref _codeLengthText, value ?? "")) return;
                bool valid = TryParseCodeLength(_codeLengthText, out int length);
                if (valid != CodeLengthValid) {
                    CodeLengthValid = valid;
                    OnPropertyChanged(nameof(CodeLengthValid));
                }
                if (!valid || length == _codeLength) return;
                _codeLength = length;
                OnPropertyChanged(nameof(CodeLength));
                _settings.CodeLength = length == PhoneticCodes.DefaultCodeLength ? null : length;
                SaveSettings();
                CodesCompletion = RecodeAsync();
            }
        }

        /// <summary>Whether <see cref="CodeLengthText"/> is a usable length.</summary>
        public bool CodeLengthValid { get; private set; } = true;

        private static bool TryParseCodeLength(string text, out int length) =>
            int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out length) && PhoneticCodes.IsValidLength(length);

        /// <summary>The Amphone code length in use, remembered between sessions.</summary>
        public int AmphoneLength => _amphoneLength;

        /// <summary>The Amphone code length as typed. It works as <see cref="CodeLengthText"/> does.</summary>
        public string AmphoneLengthText {
            get => _amphoneLengthText;
            set {
                if (!SetProperty(ref _amphoneLengthText, value ?? "")) return;
                bool valid = TryParseCodeLength(_amphoneLengthText, out int length);
                if (valid != AmphoneLengthValid) {
                    AmphoneLengthValid = valid;
                    OnPropertyChanged(nameof(AmphoneLengthValid));
                }
                if (!valid || length == _amphoneLength) return;
                _amphoneLength = length;
                OnPropertyChanged(nameof(AmphoneLength));
                _settings.AmphoneLength = length == Amphone.DefaultMaxLength ? null : length;
                SaveSettings();
                CodesCompletion = RecodeAsync();
            }
        }

        /// <summary>Whether <see cref="AmphoneLengthText"/> is a usable length.</summary>
        public bool AmphoneLengthValid { get; private set; } = true;

        /// <summary>The code lengths offered in both lists; any other from 1 to
        /// <see cref="PhoneticCodes.MaxCodeLength"/> can be typed.</summary>
        public static IReadOnlyList<int> CodeLengthChoices { get; } = [4, 5, 6, 7, 8, 10, 12];

        /// <summary>The latest change of either code length, for tests.</summary>
        internal Task CodesCompletion { get; private set; } = Task.CompletedTask;

        // Works out every word's codes again for a new length, off the UI thread, reusing the unchanged algorithm's
        // codes when only one length changed. The old codes stay in use until then, and a result is dropped if the
        // length or the words changed meanwhile.
        private async Task RecodeAsync() {
            var counts = _counts;
            var current = _codes;
            int length = _codeLength, amphoneLength = _amphoneLength;
            var codes = await Task.Run(() => current.WithCodeLength(length).WithAmphoneLength(amphoneLength));
            if (counts != _counts || length != _codeLength || amphoneLength != _amphoneLength) return;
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
        public bool HasUnsavedAdjustments => _savedAdjustments.ConvertedFromMultipliers
            || _allAdjustments.Any(a => a.Value is not { } v || v != a.ValueIn(_savedAdjustments));

        /// <summary>Whether every penalty is a number from 0 up to 1.</summary>
        public bool AdjustmentsValid => _allAdjustments.All(a => a.IsValid);

        /// <summary>The status message.</summary>
        public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }

        /// <summary>The kind of status message, which the view shows in a matching color.</summary>
        public StatusKind StatusKind { get => _statusKind; private set => SetProperty(ref _statusKind, value); }

        /// <summary>Whether files are loading.</summary>
        public bool IsBusy {
            get => _isBusy;
            private set {
                if (SetProperty(ref _isBusy, value)) {
                    foreach (var command in _busyCommands) command.RaiseCanExecuteChanged();
                }
            }
        }

        /// <summary>The color theme, remembered between sessions.</summary>
        public AppTheme Theme {
            get => _settings.Theme;
            set {
                if (_settings.Theme == value) return;
                _settings.Theme = value;
                SaveSettings();
                OnPropertyChanged();
            }
        }

        /// <summary>File &gt; Open Groupings.</summary>
        public RelayCommand OpenGroupingsCommand { get; }

        /// <summary>File &gt; Open Word Counts.</summary>
        public RelayCommand OpenWordCountsCommand { get; }

        /// <summary>File &gt; Use Default Word Counts.</summary>
        public RelayCommand UseDefaultWordCountsCommand { get; }

        /// <summary>File &gt; Open Adjustments.</summary>
        public RelayCommand OpenAdjustmentsCommand { get; }

        /// <summary>File &gt; Reload: reads every file again.</summary>
        public RelayCommand ReloadCommand { get; }

        /// <summary>View &gt; Theme; the parameter is an <see cref="AppTheme"/> or its name.</summary>
        public RelayCommand SetThemeCommand { get; }

        /// <summary>Saves the adjustments to their file.</summary>
        public RelayCommand SaveAdjustmentsCommand { get; }

        /// <summary>Puts back the saved adjustments.</summary>
        public RelayCommand RevertAdjustmentsCommand { get; }

        /// <summary>Puts in the default adjustments (not saved until Save).</summary>
        public RelayCommand DefaultAdjustmentsCommand { get; }

        /// <summary>The search in progress or last finished, for tests.</summary>
        internal Task SearchCompletion { get; private set; } = Task.CompletedTask;

        /// <summary>Loads the word counts, groupings and adjustments. Call once the window is shown.</summary>
        /// <returns>A task that completes when loading is done.</returns>
        public Task InitializeAsync() => ReloadCommand.ExecuteAsync();

        /// <summary>If the adjustments have unsaved changes, asks whether to discard them. The view calls
        /// this before the window closes.</summary>
        /// <returns><see langword="true"/> if there were no unsaved changes or the user chose to discard them.</returns>
        public async Task<bool> ConfirmDiscardAdjustmentsAsync() =>
            !HasUnsavedAdjustments || await _dialogs.ConfirmAsync("Discard Changes",
                "Discard your unsaved changes to the confidence penalties?");

        // Reloads defaults, word counts, groupings, and penalties from disk after confirming unsaved penalty edits.
        private async Task ReloadAsync() {
            if (!await ConfirmDiscardAdjustmentsAsync()) return;
            var notes = new List<string>();
            var kind = StatusKind.Success;
            void Note(string? note, StatusKind noteKind) {
                if (note == null) return;
                notes.Add(note);
                if (noteKind > kind) kind = noteKind;
            }
            // Read the defaults file again, so edits to it apply on File > Reload.
            _defaults = _fixedDefaults ?? DefaultFiles.Load();
            Note(_defaults.Problem, StatusKind.Warning);
            Note(await LoadCountsAsync(AppSettings.Choose(_settings.WordCountsPath, _defaults.WordCounts)), StatusKind.Warning);
            string groupingsPath = AppSettings.Choose(_settings.GroupingsPath, _defaults.Groupings);
            Note(groupingsPath.Length == 0 ? "No groupings file: name groups will not match. Use File > Open Groupings."
                : await LoadGroupingsAsync(groupingsPath), StatusKind.Warning);
            string adjustmentsPath = AppSettings.Choose(_settings.AdjustmentsPath, _defaults.Adjustments);
            Note(await LoadAdjustmentsAsync(adjustmentsPath), StatusKind.Warning);
            notes.Insert(0, DataNotes.Loaded(GroupCountText(), _counts));
            SetStatus(string.Join(Environment.NewLine, notes), kind);
            RebuildMatcher();
        }

        // Loads word counts off the UI thread; returns a note for the status if they could not be loaded.
        private async Task<string?> LoadCountsAsync(string path) {
            IsBusy = true;
            try {
                if (path.Length == 0 || !File.Exists(path)) {
                    SetCounts(WordCounts.Empty, PhoneticCodes.Create(WordCounts.Empty, _codeLength, _amphoneLength));
                    return DataNotes.MissingCounts(path) + " There is nothing to search until you choose one with File > Open Word Counts.";
                }
                SetStatus($"Loading word counts from {Path.GetFileName(path)}…", StatusKind.None);
                int length = _codeLength, amphoneLength = _amphoneLength;
                var (counts, codes) = await Task.Run(() => {
                    var loaded = WordCounts.Load(path);
                    return (loaded, PhoneticCodes.Create(loaded, length, amphoneLength));
                });
                // A length may have changed while loading; RecodeAsync then catches up.
                SetCounts(counts, codes);
                if (length != _codeLength || amphoneLength != _amphoneLength) CodesCompletion = RecodeAsync();
                return null;
            } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) {
                SetCounts(WordCounts.Empty, PhoneticCodes.Create(WordCounts.Empty, _codeLength, _amphoneLength));
                return $"Could not load word counts: {ex.Message}";
            } finally {
                IsBusy = false;
            }
        }

        private void SetCounts(WordCounts counts, PhoneticCodes codes) {
            _counts = counts;
            _codes = codes;
        }

        // Loads the groupings; returns a note for the status if they could not be loaded.
        private async Task<string?> LoadGroupingsAsync(string path) {
            _groupedRowCount = 0;
            try {
                var rows = GroupingsFile.Read(path);
                _groups = new NameGroupIndex(rows);
                _groupedRowCount = rows.Count;
                _settings.GroupingsPath = DefaultFiles.Remembered(path, _defaults.Groupings);
                SaveSettings();
                GroupingsPath = path;
                return null;
            } catch (Exception ex) when (ex is IOException or GroupingsFileException or UnauthorizedAccessException) {
                _groups = NameGroupIndex.Empty;
                GroupingsPath = "";
                string message = ex is FileNotFoundException ? $"The groupings file {path} does not exist."
                    : $"Could not open {Path.GetFileName(path)}: name groups will not match. {ex.Message}";
                if (ex is GroupingsFileException { RowErrors.Count: > 0 } rowsEx) {
                    await _dialogs.ShowRowErrorsAsync("Invalid Groupings File",
                        $"{path} was not opened because it has {GroupingsFile.InvalidRows(rowsEx.RowErrors.Count)}. "
                        + "Fix it in the Simplified Name Grouper or a text editor, then reload.", rowsEx.RowErrors);
                } else if (ex is not FileNotFoundException) {
                    await _dialogs.ShowErrorAsync("Error Opening Groupings File", message);
                }
                return message;
            } finally {
                Title = GroupingsPath.Length == 0 ? AppName : $"{AppName} — {Path.GetFileName(GroupingsPath)}";
            }
        }

        private int _groupedRowCount;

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
                    await _dialogs.ShowErrorAsync("Error Loading Penalties", note);
                }
            }
            ShowAdjustments(_savedAdjustments);
            return note;
        }

        private async Task OpenGroupingsAsync() {
            string? path = await _dialogs.PickFileToOpenAsync("Open Groupings", GroupingsPath.Length > 0 ? GroupingsPath : AppSettings.Choose(_settings.GroupingsPath, _defaults.Groupings));
            if (path == null) return;
            string? note = await LoadGroupingsAsync(path);
            SetStatus(note ?? $"Loaded {GroupCountText()} from {Path.GetFileName(path)}.", note == null ? StatusKind.Success : StatusKind.Error);
            RebuildMatcher();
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
            RebuildMatcher();
        }

        private async Task UseDefaultWordCountsAsync() {
            _settings.WordCountsPath = "";
            SaveSettings();
            string? note = await LoadCountsAsync(_defaults.WordCounts ?? "");
            SetStatus(note ?? $"Loaded {_counts.WordCount:N0} words from the default word counts.",
                note == null ? StatusKind.Success : StatusKind.Warning);
            RebuildMatcher();
        }

        private async Task OpenAdjustmentsAsync() {
            if (!await ConfirmDiscardAdjustmentsAsync()) return;
            string? path = await _dialogs.PickFileToOpenAsync("Open Penalties", AdjustmentsPath);
            if (path == null) return;
            string? note = await LoadAdjustmentsAsync(path);
            bool converted = _savedAdjustments.ConvertedFromMultipliers;
            if (note == null || converted) {
                _settings.AdjustmentsPath = DefaultFiles.Remembered(path, _defaults.Adjustments);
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
                string? picked = await _dialogs.PickFileToSaveAsync("Save Penalties", GroupingsPath, MatchAdjustments.DefaultFileName);
                if (picked == null) return;
                path = picked;
            } else if (_adjustmentsLoadFailed && !await _dialogs.ConfirmAsync(
                    "Replace Penalties File?",
                    $"{Path.GetFileName(path)} could not be loaded. Replace it with the current penalties?",
                    "Replace", "Cancel")) {
                return;
            }
            try {
                adjustments.Save(path);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                SetStatus($"Could not save the penalties: {ex.Message}", StatusKind.Error);
                await _dialogs.ShowErrorAsync("Error Saving Penalties", ex.Message);
                return;
            }
            _adjustmentsLoadFailed = false;
            _savedAdjustments = adjustments;
            if (path != AdjustmentsPath) {
                AdjustmentsPath = path;
                _settings.AdjustmentsPath = DefaultFiles.Remembered(path, _defaults.Adjustments);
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
            OnPropertyChanged(nameof(HasUnsavedAdjustments));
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
            _matcher = new WordMatcher(_counts, _groups, CurrentAdjustments() ?? _savedAdjustments, _codes,
                Adjustments.Where(a => !a.IsIncluded).Select(a => a.Method));
            StartSearch();
        }

        // A method was checked or unchecked: remember it per user (not in the penalties file) and search again.
        private void OnIncludedChanged() {
            var excluded = Adjustments.Where(a => !a.IsIncluded).Select(a => a.Method.ToString()).ToList();
            _settings.ExcludedMethods = excluded.Count > 0 ? excluded : null;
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
            string key = _counts.GetKey(Input);
            InputHeader = NameHeader.ForKey(_counts, key);
            string word = WordCounts.NormalizeInput(Input);
            InputCounts = word.Length == 0 || !_counts.IsLoaded ? ""
                : _counts.Find(word) is { } found ? $"{found.Word}: {found.Given:N0} given / {found.Family:N0} family"
                : $"{word}: not in the word counts";
            SearchCompletion = RunSearchAsync(_matcher, Input, cts);
        }

        // Executes matcher.Search on a background thread and applies results if still current.
        private async Task RunSearchAsync(WordMatcher matcher, string input, CancellationTokenSource cts) {
            WordSearchResult result;
            int max = _maxResults;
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

        private void SetStatus(string text, StatusKind kind) {
            StatusText = text;
            StatusKind = kind;
        }

        // Saving settings is best effort: failing to remember a path should not stop the app.
        private void SaveSettings() {
            try {
                _settings.Save(_settingsPath);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                // Ignored: the app keeps working with the paths in memory.
            }
        }

        internal static string FormatSimilarity(double value) => value.ToString("0.0000", CultureInfo.InvariantCulture);
    }

    /// <summary>One line of the results list.</summary>
    /// <param name="Rank">The 1-based rank.</param>
    /// <param name="NameWord">The matching word, with its key and counts.</param>
    /// <param name="SimilarityValue">The similarity after penalties.</param>
    /// <param name="Method">The name of the method that gave the similarity, or <c>Exact</c> for the typed word itself.</param>
    public sealed record MatchRow(int Rank, NameWord NameWord, double SimilarityValue, string Method) {
        /// <summary>The matching word.</summary>
        public string Word => NameWord.Word;

        /// <summary>The word's simplified key.</summary>
        public string Key => NameWord.Key;

        /// <summary>The similarity after penalties, such as <c>0.9600</c>.</summary>
        public string Similarity => VisualizerViewModel.FormatSimilarity(SimilarityValue);

        /// <summary>The word's popularity (given plus family count).</summary>
        public string Popularity => NameWord.Popularity.ToString("N0", CultureInfo.CurrentCulture);
    }

    /// <summary>How similar every method finds the selected match, ready to show.</summary>
    public sealed class MatchDetailView {
        /// <summary>Creates the view from a <see cref="MatchDetail"/>.</summary>
        /// <param name="detail">The similarities.</param>
        public MatchDetailView(MatchDetail detail) {
            ArgumentNullException.ThrowIfNull(detail);
            var c = detail.Candidate;
            Heading = $"{detail.Input} → {c.Word}";
            Keys = $"Simplified: {Show(detail.InputKey)} → {Show(c.Key)}";
            Counts = $"{c.Word}: {c.Given:N0} given / {c.Family:N0} family";
            Methods = [.. detail.Methods.Select(m => new MethodLine(m, m == detail.Best))];
            Best = detail.Best is { } best ? $"Best: {best.Method.DisplayName()} {VisualizerViewModel.FormatSimilarity(best.Similarity)}"
                : "Best: none (every method is unchecked)";
        }

        /// <summary>The two words, such as <c>william → bill</c>.</summary>
        public string Heading { get; }

        /// <summary>Both simplified keys.</summary>
        public string Keys { get; }

        /// <summary>The matching word's counts.</summary>
        public string Counts { get; }

        /// <summary>Each method's similarity and explanation.</summary>
        public IReadOnlyList<MethodLine> Methods { get; }

        /// <summary>The winning method and similarity.</summary>
        public string Best { get; }

        private static string Show(string key) => key.Length > 0 ? key : "{none}";
    }

    /// <summary>One method's line in the detail panel.</summary>
    /// <param name="Result">The method's result.</param>
    /// <param name="IsBest">Whether this method gave the match's similarity.</param>
    public sealed record MethodLine(MethodSimilarity Result, bool IsBest) {
        /// <summary>The method's name.</summary>
        public string Name => Result.Method.DisplayName();

        /// <summary>The calculation, such as <c>0.9000 − 0.15 = 0.7500</c>, marked <c>(not in list)</c> if the
        /// method is unchecked.</summary>
        public string Calculation => $"{VisualizerViewModel.FormatSimilarity(Result.RawSimilarity)} − {MatchAdjustments.Format(Result.Penalty)} = {VisualizerViewModel.FormatSimilarity(Result.Similarity)}"
            + (Result.Included ? "" : " (not in list)");

        /// <summary>Whether the method is included in the list.</summary>
        public bool IsIncluded => Result.Included;

        /// <summary>How the raw similarity was reached.</summary>
        public string Explanation => Result.Explanation;
    }

    /// <summary>An editable confidence penalty.</summary>
    public sealed class AdjustmentRow : ObservableObject {
        private readonly Action _edited;
        private string _text = "";
        private double? _value;
        private bool _suppress;

        /// <summary>Creates the row.</summary>
        /// <param name="method">The method.</param>
        /// <param name="edited">Called after the user edits the value.</param>
        /// <param name="includedChanged">Called after the user checks or unchecks the method.</param>
        /// <param name="isIncluded">Whether the method starts checked.</param>
        public AdjustmentRow(MatchMethod method, Action edited, Action? includedChanged = null, bool isIncluded = true) {
            Method = method;
            _edited = edited;
            _includedChanged = includedChanged;
            _isIncluded = isIncluded;
        }

        /// <summary>Creates a short-key penalty's row (see <see cref="MatchAdjustments.ShortKey(int)"/>). It has no
        /// checkbox and is always included.</summary>
        /// <param name="shortKeyLength">The key length, from 1 to <see cref="MatchAdjustments.MaxShortKeyLength"/>.</param>
        /// <param name="edited">Called after the user edits the value.</param>
        public AdjustmentRow(int shortKeyLength, Action edited) {
            ArgumentOutOfRangeException.ThrowIfLessThan(shortKeyLength, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(shortKeyLength, MatchAdjustments.MaxShortKeyLength);
            ShortKeyLength = shortKeyLength;
            _edited = edited;
            _isIncluded = true;
        }

        /// <summary>For a short-key penalty's row, the key length; 0 for a method's row.</summary>
        public int ShortKeyLength { get; }

        /// <summary>Whether this is a method's row, with a checkbox (not a short-key penalty's).</summary>
        public bool HasCheckBox => ShortKeyLength == 0;

        /// <summary>The penalty box's tooltip.</summary>
        public string PenaltyTip => ShortKeyLength == 0 ? "A number from 0 up to 1, subtracted from the method's raw similarity."
            : $"A number from 0 up to 1, added to the Simplified name penalty when the simplified key has {Letters}, "
              + $"and to the Name group penalty for each key of {Letters} the link joins.";

        private string Letters => ShortKeyLength == 1 ? "1 letter" : $"{ShortKeyLength} letters";

        // The row's value in a set of penalties.
        internal double ValueIn(MatchAdjustments adjustments) =>
            ShortKeyLength > 0 ? adjustments.ShortKey(ShortKeyLength) : adjustments[Method];

        // Puts the row's value into a set of penalties.
        internal void SetIn(MatchAdjustments adjustments, double value) {
            if (ShortKeyLength > 0) adjustments.SetShortKey(ShortKeyLength, value);
            else adjustments[Method] = value;
        }

        private readonly Action? _includedChanged;
        private bool _isIncluded;

        /// <summary>Whether the method is included in the match list (its checkbox). Unchecking it keeps the
        /// penalty, unlike a penalty of 1.</summary>
        public bool IsIncluded {
            get => _isIncluded;
            set {
                if (SetProperty(ref _isIncluded, value)) _includedChanged?.Invoke();
            }
        }

        /// <summary>The checkbox's tooltip, such as <c>Include Bigram in the match list</c>.</summary>
        public string IncludeTip => $"Include {Name} in the match list";

        /// <summary>The method (for a short-key penalty's row, not used).</summary>
        public MatchMethod Method { get; }

        /// <summary>The method's name, or for a short-key penalty, such as <c>2 letters</c>.</summary>
        public string Name => ShortKeyLength > 0 ? Letters : Method.DisplayName();

        /// <summary>The penalty as typed.</summary>
        public string Text {
            get => _text;
            set {
                if (!SetProperty(ref _text, value ?? "")) return;
                _value = double.TryParse(_text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v)
                    && MatchAdjustments.IsValid(v) ? v : null;
                OnPropertyChanged(nameof(IsValid));
                OnPropertyChanged(nameof(IsChanged));
                if (!_suppress) _edited();
            }
        }

        /// <summary>The penalty, or <see langword="null"/> if <see cref="Text"/> is not a number from 0 up to 1.</summary>
        public double? Value => _value;

        /// <summary>Whether <see cref="Text"/> is a number from 0 up to 1.</summary>
        public bool IsValid => _value != null;

        /// <summary>The value in the file.</summary>
        internal double SavedValue {
            get;
            set {
                field = value;
                OnPropertyChanged(nameof(IsChanged));
            }
        }

        /// <summary>Whether the value differs from the file.</summary>
        public bool IsChanged => _value != SavedValue;

        // Updates the displayed and saved values together without firing a per-row search.
        internal void SetValue(double value, double saved) {
            SavedValue = saved;
            _suppress = true;
            try {
                Text = MatchAdjustments.Format(value);
            } finally {
                _suppress = false;
            }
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
