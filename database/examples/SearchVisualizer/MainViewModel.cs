// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SoftWx.Match.NameDatabase;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    /// <summary>Status severity for styling the status bar.</summary>
    public enum StatusKind {
        /// <summary>Normal informational text.</summary>
        Normal,
        /// <summary>Positive completion status.</summary>
        Success,
        /// <summary>Non-fatal warning or notice.</summary>
        Warning,
        /// <summary>Error status.</summary>
        Error
    }

    /// <summary>Display row representing one blocked candidate person in the main candidate list.</summary>
    public sealed record CandidateRow(
        int PersonId,
        string GivenNames,
        string FamilyNames,
        string BirthdateText,
        string AlternateNamesText,
        string BlockedBy,
        bool IsRandomSource) {
        /// <summary>Formatted person ID for right-aligned display.</summary>
        public string PersonIdText => PersonId.ToString(CultureInfo.InvariantCulture);

        /// <summary>Builds a display row from a <see cref="CandidatePerson"/>.</summary>
        public static CandidateRow FromCandidate(CandidatePerson person, int? randomSourcePersonId) => new(
            person.PersonId,
            person.PrimaryName.GivenNames,
            person.PrimaryName.FamilyNames,
            person.BirthdateText,
            person.AlternateNamesText,
            person.BlockedBySummary,
            randomSourcePersonId.HasValue && person.PersonId == randomSourcePersonId.Value);
    }

    /// <summary>View model driving <see cref="MainWindow"/>: database loading, blocking searches, random mangled
    /// searches, and active <see cref="SearchParameters"/>.</summary>
    public sealed class MainViewModel : INotifyPropertyChanged {
        private string databasePath;
        private bool databaseReady;
        private string databaseStatsText = "";
        private string givenNames = "";
        private string familyNames = "";
        private string birthdateText = "";
        private bool isBirthdateValid = true;
        private string queryPreviewText = "";
        private string randomSearchBanner = "";
        private int? randomSourcePersonId;
        private bool isBusy;
        private string statusText = "Ready.";
        private StatusKind statusKind = StatusKind.Normal;
        private IReadOnlyList<CandidateRow> candidates = [];
        private int searchSequence;

        /// <summary>Initializes the view model, resolving the startup database path.</summary>
        public MainViewModel(string? startupDbArg = null) {
            Parameters = SearchParameters.CreateDefault();
            databasePath = CandidateBlocker.ResolveDefaultDatabasePath(startupDbArg);
            UpdateQueryPreview();
        }

        /// <inheritdoc/>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Active blocking/scoring levers (editable via the Parameters dialog).</summary>
        public SearchParameters Parameters { get; private set; }

        /// <summary>Current candidate rows displayed in the scrollable list (swapped atomically for 1 UI notification).</summary>
        public IReadOnlyList<CandidateRow> Candidates {
            get => candidates;
            private set => SetProperty(ref candidates, value);
        }

        /// <summary>Window title, including the active database filename when loaded.</summary>
        public string Title => string.IsNullOrWhiteSpace(databasePath)
            ? "SoftWx.Match — Search Visualizer"
            : $"SoftWx.Match — Search Visualizer ({Path.GetFileName(databasePath)})";

        /// <summary>Path to the active SQLite database file.</summary>
        public string DatabasePath {
            get => databasePath;
            set {
                if (SetProperty(ref databasePath, value)) {
                    OnPropertyChanged(nameof(Title));
                    OnPropertyChanged(nameof(CanSearch));
                }
            }
        }

        /// <summary>Whether the configured database opened and passed <c>DatabaseInfo</c> validation.</summary>
        public bool DatabaseReady {
            get => databaseReady;
            private set {
                if (SetProperty(ref databaseReady, value)) {
                    OnPropertyChanged(nameof(CanSearch));
                }
            }
        }

        /// <summary>Compact database row-count summary shown beside the database path.</summary>
        public string DatabaseStatsText {
            get => databaseStatsText;
            private set => SetProperty(ref databaseStatsText, value);
        }

        /// <summary>User-entered given name(s).</summary>
        public string GivenNames {
            get => givenNames;
            set {
                if (SetProperty(ref givenNames, value)) {
                    ClearRandomBannerOnManualEdit();
                    UpdateQueryPreview();
                }
            }
        }

        /// <summary>User-entered family name(s).</summary>
        public string FamilyNames {
            get => familyNames;
            set {
                if (SetProperty(ref familyNames, value)) {
                    ClearRandomBannerOnManualEdit();
                    UpdateQueryPreview();
                }
            }
        }

        /// <summary>User-entered birthdate (<c>YYYY-MM-DD</c> or <c>M/d/yyyy</c>, optional).</summary>
        public string BirthdateText {
            get => birthdateText;
            set {
                if (SetProperty(ref birthdateText, value)) {
                    ClearRandomBannerOnManualEdit();
                    ValidateBirthdateInput();
                    UpdateQueryPreview();
                }
            }
        }

        /// <summary>Whether <see cref="BirthdateText"/> is empty or a valid date.</summary>
        public bool IsBirthdateValid {
            get => isBirthdateValid;
            private set {
                if (SetProperty(ref isBirthdateValid, value)) {
                    OnPropertyChanged(nameof(CanSearch));
                }
            }
        }

        /// <summary>Live preview of standardized query tokens and active blocking mode.</summary>
        public string QueryPreviewText {
            get => queryPreviewText;
            private set => SetProperty(ref queryPreviewText, value);
        }

        /// <summary>Banner describing the source person and manglings of the most recent Random Search.</summary>
        public string RandomSearchBanner {
            get => randomSearchBanner;
            private set {
                if (SetProperty(ref randomSearchBanner, value)) {
                    OnPropertyChanged(nameof(HasRandomSearchBanner));
                }
            }
        }

        /// <summary>Whether <see cref="RandomSearchBanner"/> should be visible.</summary>
        public bool HasRandomSearchBanner => !string.IsNullOrEmpty(randomSearchBanner);

        /// <summary>Whether a background database operation is in flight.</summary>
        public bool IsBusy {
            get => isBusy;
            private set {
                if (SetProperty(ref isBusy, value)) {
                    OnPropertyChanged(nameof(CanSearch));
                }
            }
        }

        /// <summary>Whether the Search and Random buttons should be enabled.</summary>
        public bool CanSearch => DatabaseReady && !IsBusy && IsBirthdateValid;

        /// <summary>Status bar text.</summary>
        public string StatusText {
            get => statusText;
            private set => SetProperty(ref statusText, value);
        }

        /// <summary>Status bar severity.</summary>
        public StatusKind StatusKind {
            get => statusKind;
            private set {
                if (SetProperty(ref statusKind, value)) {
                    OnPropertyChanged(nameof(IsStatusSuccess));
                    OnPropertyChanged(nameof(IsStatusWarning));
                    OnPropertyChanged(nameof(IsStatusError));
                }
            }
        }

        /// <summary>True when status severity is Success.</summary>
        public bool IsStatusSuccess => statusKind == StatusKind.Success;

        /// <summary>True when status severity is Warning.</summary>
        public bool IsStatusWarning => statusKind == StatusKind.Warning;

        /// <summary>True when status severity is Error.</summary>
        public bool IsStatusError => statusKind == StatusKind.Error;

        private bool suppressRandomClear;

        /// <summary>Inspects and validates the database at <see cref="DatabasePath"/> asynchronously.</summary>
        public async Task LoadDatabaseAsync(string? newPath = null) {
            if (!string.IsNullOrWhiteSpace(newPath)) {
                DatabasePath = Path.GetFullPath(newPath);
            }
            int seq = ++searchSequence;
            string pathToLoad = DatabasePath;
            IsBusy = true;
            DatabaseReady = false;
            DatabaseStatsText = "";
            Candidates = [];
            RandomSearchBanner = "";
            randomSourcePersonId = null;

            if (!File.Exists(pathToLoad)) {
                IsBusy = false;
                SetStatus(
                    $"Database not found: {pathToLoad} — run PersonBuilder to generate people.db or click Browse...",
                    StatusKind.Warning);
                return;
            }

            SetStatus($"Opening {Path.GetFileName(pathToLoad)}...", StatusKind.Normal);
            try {
                DatabaseSummary summary = await Task.Run(() => CandidateBlocker.InspectDatabase(pathToLoad));
                if (seq != searchSequence) return;
                DatabaseReady = true;
                DatabaseStatsText = $"{summary.PersonCount:N0} people · {summary.PersonNameCount:N0} names · {summary.ReviewedGroupCount:N0} groups";
                SetStatus(
                    $"Ready — {summary.PersonCount:N0} people, {summary.NameWordCount:N0} words, {summary.ReviewedGroupCount:N0} reviewed name groups.",
                    StatusKind.Success);
            } catch (Exception ex) {
                if (seq != searchSequence) return;
                DatabaseReady = false;
                SetStatus($"Error opening database: {ex.Message}", StatusKind.Error);
            } finally {
                if (seq == searchSequence) {
                    IsBusy = false;
                    UpdateQueryPreview();
                }
            }
        }

        /// <summary>Replaces active parameters after the user clicks OK in the Parameters dialog, and re-runs
        /// the current search if inputs are present.</summary>
        public async Task ApplyParametersAsync(SearchParameters updated) {
            ArgumentNullException.ThrowIfNull(updated);
            Parameters = updated.Clone();
            UpdateQueryPreview();
            bool hasInput = !string.IsNullOrWhiteSpace(GivenNames)
                || !string.IsNullOrWhiteSpace(FamilyNames)
                || !string.IsNullOrWhiteSpace(BirthdateText);
            if (DatabaseReady && hasInput && IsBirthdateValid) {
                await ExecuteSearchAsync();
            } else {
                SetStatus("Parameters updated.", StatusKind.Normal);
            }
        }

        /// <summary>Clears all search inputs and results, cancelling any in-flight search cleanly.</summary>
        public void ClearInputs() {
            searchSequence++;
            IsBusy = false;
            suppressRandomClear = true;
            try {
                GivenNames = "";
                FamilyNames = "";
                BirthdateText = "";
            } finally {
                suppressRandomClear = false;
            }
            randomSourcePersonId = null;
            RandomSearchBanner = "";
            Candidates = [];
            UpdateQueryPreview();
            SetStatus(DatabaseReady ? "Cleared." : StatusText, StatusKind.Normal);
        }

        /// <summary>Picks a random person from the open database, mangles their name and/or birthdate, fills
        /// the search boxes, and runs the search.</summary>
        public async Task RunRandomSearchAsync() {
            if (!DatabaseReady || IsBusy) return;
            string dbPath = DatabasePath;
            SearchParameters snapshot = Parameters.Clone();
            IsBusy = true;
            SetStatus("Picking random person...", StatusKind.Normal);
            try {
                RandomSearchSample sample = await Task.Run(() => RandomSearchGenerator.Generate(dbPath, snapshot));
                suppressRandomClear = true;
                try {
                    GivenNames = sample.MangledQuery.GivenNames;
                    FamilyNames = sample.MangledQuery.FamilyNames;
                    BirthdateText = sample.MangledQuery.Birthdate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
                } finally {
                    suppressRandomClear = false;
                }
                randomSourcePersonId = sample.SourcePersonId;
                RandomSearchBanner = sample.Description;
                ValidateBirthdateInput();
                UpdateQueryPreview();
            } catch (Exception ex) {
                IsBusy = false;
                SetStatus($"Random search failed: {ex.Message}", StatusKind.Error);
                return;
            }

            IsBusy = false;
            await ExecuteSearchAsync();
        }

        /// <summary>Runs Stage-1 blocking asynchronously on a background thread, discarding stale results via sequence number.</summary>
        public async Task ExecuteSearchAsync() {
            if (!DatabaseReady) {
                SetStatus("Open a valid SQLite database first.", StatusKind.Warning);
                return;
            }

            DateOnly? parsedDob = null;
            if (!string.IsNullOrWhiteSpace(BirthdateText)) {
                if (!BirthdateVariants.TryParseInput(BirthdateText, out DateOnly dob)) {
                    IsBirthdateValid = false;
                    SetStatus("Invalid birthdate. Use YYYY-MM-DD or M/d/yyyy (or leave blank for name-only search).", StatusKind.Error);
                    return;
                }
                parsedDob = dob;
            }

            int seq = ++searchSequence;
            string dbPath = DatabasePath;
            var query = new SearchQuery(GivenNames, FamilyNames, parsedDob);
            SearchParameters snapshot = Parameters.Clone();
            int? highlightId = randomSourcePersonId;

            IsBusy = true;
            SetStatus("Searching...", StatusKind.Normal);

            try {
                (BlockingResult result, List<CandidateRow> rows, bool targetFound) = await Task.Run(() => {
                    BlockingResult blocked = CandidateBlocker.Block(dbPath, query, snapshot);
                    var builtRows = new List<CandidateRow>(blocked.Candidates.Count);
                    bool found = false;
                    foreach (CandidatePerson person in blocked.Candidates) {
                        bool isSource = highlightId.HasValue && person.PersonId == highlightId.Value;
                        if (isSource) found = true;
                        builtRows.Add(CandidateRow.FromCandidate(person, highlightId));
                    }
                    return (blocked, builtRows, found);
                });
                if (seq != searchSequence) return; // Discard stale result if a newer search or Clear occurred.

                Candidates = rows;

                if (!string.IsNullOrEmpty(result.Notice)) {
                    SetStatus(result.Notice, StatusKind.Warning);
                    return;
                }

                bool hasName = !string.IsNullOrEmpty(result.StandardizedGiven) || !string.IsNullOrEmpty(result.StandardizedFamily);
                string modeDesc = result.Mode switch {
                    BlockingMode.Birthdate => hasName
                        ? $"Birthdate blocking ({result.BirthdateVariantCount} dates, ≥1 name-word overlap across {result.ExpandedWordCount} words)"
                        : $"Birthdate blocking ({result.BirthdateVariantCount} dates)",
                    BlockingMode.NameOnly => $"Name blocking ({result.ExpandedWordCount} words, {result.FilteredPhoneticWordCount} phonetic filtered)",
                    _ => "None"
                };

                string countPart = result.Truncated
                    ? $"{result.Candidates.Count:N0}+ candidates (capped at {snapshot.MaxNameCandidates:N0})"
                    : $"{result.Candidates.Count:N0} candidate{(result.Candidates.Count == 1 ? "" : "s")}";

                string sourceHit = highlightId.HasValue
                    ? (targetFound ? $" · Target #{highlightId.Value} FOUND" : $" · Target #{highlightId.Value} NOT in candidates")
                    : "";

                StatusKind kind = result.Truncated || (highlightId.HasValue && !targetFound)
                    ? StatusKind.Warning
                    : StatusKind.Success;
                SetStatus($"{countPart} in {result.Elapsed.TotalMilliseconds:F1} ms — {modeDesc}{sourceHit}", kind);
            } catch (Exception ex) {
                if (seq != searchSequence) return;
                Candidates = [];
                SetStatus($"Search error: {ex.Message}", StatusKind.Error);
            } finally {
                if (seq == searchSequence) {
                    IsBusy = false;
                }
            }
        }

        // Clears the random-search banner whenever the user edits any search box manually.
        private void ClearRandomBannerOnManualEdit() {
            if (suppressRandomClear) return;
            randomSourcePersonId = null;
            RandomSearchBanner = "";
        }

        // Validates that BirthdateText is either empty or parseable as YYYY-MM-DD / M/d/yyyy.
        private void ValidateBirthdateInput() {
            IsBirthdateValid = string.IsNullOrWhiteSpace(BirthdateText)
                || BirthdateVariants.TryParseInput(BirthdateText, out _);
        }

        // Recomputes the standardized preview line and active blocking mode indicator.
        private void UpdateQueryPreview() {
            string stdGiven = PersonNameDatabase.Standardize(GivenNames ?? "");
            string stdFamily = PersonNameDatabase.Standardize(FamilyNames ?? "");
            DateOnly? dob = null;
            if (!string.IsNullOrWhiteSpace(BirthdateText) && BirthdateVariants.TryParseInput(BirthdateText, out DateOnly parsed)) {
                dob = parsed;
            }

            string keysGiven = string.Join(' ', PersonNameDatabase.SplitWords(stdGiven).Select(PersonNameDatabase.SimplifiedKey));
            string keysFamily = string.Join(' ', PersonNameDatabase.SplitWords(stdFamily).Select(PersonNameDatabase.SimplifiedKey));

            BlockingMode mode = CandidateBlocker.SelectBlockingMode(new SearchQuery(GivenNames ?? "", FamilyNames ?? "", dob));
            string modeLabel = mode switch {
                BlockingMode.Birthdate => (stdGiven.Length > 0 || stdFamily.Length > 0)
                    ? "Birthdate + ≥1 name-word overlap (Exact / Simplified / Reviewed Group / Amphone)"
                    : "Birthdate only (no name entered)",
                BlockingMode.NameOnly => "Name only (2-pass SQL; Name = 100% of score)",
                _ => "Enter a name and/or birthdate"
            };

            if (stdGiven.Length == 0 && stdFamily.Length == 0) {
                QueryPreviewText = $"Mode: {modeLabel}";
            } else {
                QueryPreviewText = $"Std: '{stdGiven}' | '{stdFamily}'  ·  Keys: '{keysGiven}' | '{keysFamily}'  ·  Mode: {modeLabel}";
            }
        }

        private void SetStatus(string text, StatusKind kind) {
            StatusText = text;
            StatusKind = kind;
        }

        private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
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

