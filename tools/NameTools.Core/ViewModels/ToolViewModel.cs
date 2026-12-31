// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>What the main windows of both apps have in common: the title, the status message, the busy flag,
    /// the color theme, the remembered settings, and loading the word counts.</summary>
    public abstract class ToolViewModel : ObservableObject {
        private readonly string _appName;
        private readonly string _settingsPath;
        private readonly DefaultFiles? _fixedDefaults;
        private string _title;
        private string _groupingsPath = "";
        private string _statusText = "";
        private StatusKind _statusKind;
        private bool _isBusy;

        /// <summary>Loads the user's settings and makes the commands both apps have.</summary>
        /// <param name="appName">The app's display name.</param>
        /// <param name="settingsFolder">The app's settings folder name (see <see cref="AppSettings.GetFilePath"/>).</param>
        /// <param name="dialogs">Shows the view's dialogs.</param>
        /// <param name="settingsPath">The settings file, or <see langword="null"/> for the user's default.</param>
        /// <param name="defaults">The default files, or <see langword="null"/> to read them from
        /// <see cref="DefaultFiles.FileName"/> at startup and on each reload.</param>
        protected ToolViewModel(string appName, string settingsFolder, IDialogService dialogs, string? settingsPath, DefaultFiles? defaults) {
            _appName = _title = appName;
            Dialogs = dialogs;
            _fixedDefaults = defaults;
            Defaults = defaults ?? DefaultFiles.Load();
            _settingsPath = settingsPath ?? AppSettings.GetFilePath(settingsFolder);
            Settings = AppSettings.Load(_settingsPath);
            OpenGroupingsCommand = new RelayCommand(OpenGroupingsAsync, () => !IsBusy);
            OpenWordCountsCommand = new RelayCommand(OpenWordCountsAsync, () => !IsBusy);
            UseDefaultWordCountsCommand = new RelayCommand(UseDefaultWordCountsAsync, () => !IsBusy);
            ReloadCommand = new RelayCommand(ReloadAsync, () => !IsBusy);
            SetThemeCommand = new RelayCommand(p => {
                if (p is AppTheme theme) Theme = theme;
                return Task.CompletedTask;
            });
            BusyCommands = [OpenGroupingsCommand, OpenWordCountsCommand, UseDefaultWordCountsCommand, ReloadCommand];
        }

        /// <summary>Shows the view's dialogs.</summary>
        protected IDialogService Dialogs { get; }

        /// <summary>The user's settings. Call <see cref="SaveSettings"/> after changing them.</summary>
        protected AppSettings Settings { get; }

        /// <summary>The files to open when the user has not chosen others.</summary>
        protected DefaultFiles Defaults { get; private set; }

        /// <summary>The commands that are disabled while files are loading.</summary>
        protected IReadOnlyList<RelayCommand> BusyCommands { get; init; }

        /// <summary>The window title, which names the open groupings file.</summary>
        public string Title { get => _title; private set => SetProperty(ref _title, value); }

        /// <summary>The open groupings file, or empty.</summary>
        public string GroupingsPath {
            get => _groupingsPath;
            protected set {
                SetProperty(ref _groupingsPath, value);
                Title = value.Length == 0 ? _appName : $"{_appName} — {Path.GetFileName(value)}";
            }
        }

        /// <summary>The word counts in use (possibly <see cref="WordCounts.Empty"/>).</summary>
        public WordCounts Counts { get; protected set; } = WordCounts.Empty;

        /// <summary>The status message.</summary>
        public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }

        /// <summary>The kind of status message, which the view shows in a matching color.</summary>
        public StatusKind StatusKind { get => _statusKind; private set => SetProperty(ref _statusKind, value); }

        /// <summary>Whether files are loading. <see cref="BusyCommands"/> are disabled meanwhile.</summary>
        public bool IsBusy {
            get => _isBusy;
            private set {
                if (SetProperty(ref _isBusy, value)) RaiseCanExecuteChanged();
            }
        }

        /// <summary>The color theme, remembered between sessions. The view applies it.</summary>
        public AppTheme Theme {
            get => Settings.Theme;
            set {
                if (Settings.Theme == value) return;
                Settings.Theme = value;
                SaveSettings();
                OnPropertyChanged();
            }
        }

        /// <summary>File &gt; Open Groupings (and the Browse button): asks for a groupings file and opens it.</summary>
        public RelayCommand OpenGroupingsCommand { get; }

        /// <summary>File &gt; Open Word Counts: asks for a word counts file and loads it.</summary>
        public RelayCommand OpenWordCountsCommand { get; }

        /// <summary>File &gt; Use Default Word Counts: loads the default word counts.</summary>
        public RelayCommand UseDefaultWordCountsCommand { get; }

        /// <summary>File &gt; Reload: reads every file again.</summary>
        public RelayCommand ReloadCommand { get; }

        /// <summary>View &gt; Theme: sets <see cref="Theme"/> to the command parameter (an <see cref="AppTheme"/>).</summary>
        public RelayCommand SetThemeCommand { get; }

        /// <summary>Loads every file. Call once the window is shown.</summary>
        /// <returns>A task that completes when loading is done.</returns>
        public Task InitializeAsync() => ReloadCommand.ExecuteAsync();

        /// <summary>Whether there are changes that closing the window would lose.</summary>
        public abstract bool HasUnsavedChanges { get; }

        /// <summary>If there are unsaved changes, asks whether to discard them. The view calls this before the
        /// window closes.</summary>
        /// <returns><see langword="true"/> if there were no unsaved changes or the user chose to discard them.</returns>
        public abstract Task<bool> ConfirmDiscardAsync();

        /// <summary>Asks for a groupings file and opens it.</summary>
        /// <returns>A task that completes when the file is open.</returns>
        protected abstract Task OpenGroupingsAsync();

        /// <summary>Reads every file again.</summary>
        /// <returns>A task that completes when loading is done.</returns>
        protected abstract Task ReloadAsync();

        /// <summary>What to say when there are no word counts, after explaining why they could not be loaded.</summary>
        protected abstract string MissingCountsAdvice { get; }

        /// <summary>Puts newly loaded word counts in use, by setting <see cref="Counts"/>.</summary>
        /// <param name="counts">The word counts, <see cref="WordCounts.Empty"/> if they could not be loaded.</param>
        /// <returns>A task that completes when they are in use.</returns>
        protected virtual Task UseCountsAsync(WordCounts counts) {
            Counts = counts;
            return Task.CompletedTask;
        }

        /// <summary>Shows the effect of word counts the user chose.</summary>
        protected abstract void RefreshForCounts();

        /// <summary>Reads the defaults file again, so edits to it apply on File &gt; Reload.</summary>
        protected void ReloadDefaults() => Defaults = _fixedDefaults ?? DefaultFiles.Load();

        /// <summary>Loads word counts off the UI thread.</summary>
        /// <param name="path">The word counts file, or empty if there is none.</param>
        /// <param name="keepOnFailure">Whether the word counts in use stay in use if these cannot be loaded. If
        /// not, there are none.</param>
        /// <returns>A note for the status if they could not be loaded, otherwise <see langword="null"/>.</returns>
        protected async Task<string?> LoadCountsAsync(string path, bool keepOnFailure = false) {
            ArgumentNullException.ThrowIfNull(path);
            IsBusy = true;
            try {
                string? problem = await TryLoadCountsAsync(path);
                if (problem == null) return null;
                if (keepOnFailure && Counts.IsLoaded) {
                    return $"{problem} The word counts from {Path.GetFileName(Counts.FilePath)} are still in use.";
                }
                await UseCountsAsync(WordCounts.Empty);
                return $"{problem} {MissingCountsAdvice}";
            } finally {
                IsBusy = false;
            }
        }

        // Puts the word counts from a file in use. If that fails, says why and leaves the ones in use alone.
        private async Task<string?> TryLoadCountsAsync(string path) {
            if (path.Length == 0 || !File.Exists(path)) return DataNotes.MissingCounts(path);
            SetStatus($"Loading word counts from {Path.GetFileName(path)}…", StatusKind.None);
            try {
                await UseCountsAsync(await Task.Run(() => WordCounts.Load(path)));
                return null;
            } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) {
                return $"Could not load word counts from {Path.GetFileName(path)}: {ex.Message}";
            }
        }

        private async Task OpenWordCountsAsync() {
            string? path = await Dialogs.PickFileToOpenAsync("Open Word Counts", AppSettings.Choose(Settings.WordCountsPath, Defaults.WordCounts));
            if (path != null) await ChangeCountsAsync(path, Path.GetFileName(path));
        }

        private Task UseDefaultWordCountsAsync() => ChangeCountsAsync(Defaults.WordCounts ?? "", "the default word counts");

        // Changes to the word counts the user chose and remembers the choice. If they cannot be loaded, nothing
        // changes: the word counts in use and the remembered file stay as they were.
        private async Task ChangeCountsAsync(string path, string name) {
            string? note = await LoadCountsAsync(path, keepOnFailure: true);
            if (note != null) {
                SetStatus(note, StatusKind.Error);
                await Dialogs.ShowErrorAsync("Error Loading Word Counts", note);
                return;
            }
            Settings.WordCountsPath = DefaultFiles.Remembered(path, Defaults.WordCounts);
            SaveSettings();
            SetStatus($"Loaded {Counts.WordCount:N0} words from {name}.", StatusKind.Success);
            RefreshForCounts();
        }

        /// <summary>Shows a status message.</summary>
        /// <param name="text">The text, empty for none.</param>
        /// <param name="kind">The kind of message.</param>
        protected void SetStatus(string text, StatusKind kind) {
            StatusText = text;
            StatusKind = kind;
        }

        /// <summary>Rechecks which of <see cref="BusyCommands"/> can run.</summary>
        protected void RaiseCanExecuteChanged() {
            foreach (var command in BusyCommands) command.RaiseCanExecuteChanged();
        }

        /// <summary>Saves <see cref="Settings"/>. This is best effort: failing to remember a path should not stop the
        /// app, which keeps working with the settings in memory.</summary>
        protected void SaveSettings() {
            try {
                Settings.Save(_settingsPath);
            } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                // Ignored: see the summary.
            }
        }
    }
}
