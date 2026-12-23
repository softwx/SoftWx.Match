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
using SoftWx.Match.Examples;
using SoftWx.Match.NameDatabase;
using SoftWx.Match.PersonSearch;
using SoftWx.Match.SearchVisualizer.Sqlite;

namespace SoftWx.Match.SearchVisualizer {
    /// <summary>Status severity for styling the status bar.</summary>
    public enum StatusKind {
        Normal,
        Success,
        Warning,
        Error
    }

    /// <summary>Base type for items rendered inside the virtualized candidate list (tier dividers and candidate rows).</summary>
    public abstract record ResultListItem;

    /// <summary>Section divider bar separating the Solid, Possible, and No Match candidates.</summary>
    public sealed record TierDividerRow(MatchTier Tier, string HeaderText) : ResultListItem {
        public bool IsSolid => Tier == MatchTier.Solid;
        public bool IsPossible => Tier == MatchTier.Possible;
        public bool IsNoMatch => Tier == MatchTier.NoMatch;
    }

    /// <summary>Display row representing one scored candidate person in the main candidate list.
    /// Computes <see cref="MatchDetails"/> and <see cref="MatchTooltip"/> lazily so off-screen rows in large
    /// virtualized lists allocate no explanation strings.</summary>
    public sealed record CandidateRow : ResultListItem {
        internal const string CompositeScoreFormat = "0.000";
        private const string ComponentScoreFormat = "0.00";

        private readonly ScoredCandidate scored;
        private readonly bool heldBackByGivenName;
        private string? matchDetails;
        private string? matchTooltip;

        private CandidateRow(ScoredCandidate scored, bool isRandomSource, bool heldBackByGivenName) {
            this.scored = scored;
            IsRandomSource = isRandomSource;
            this.heldBackByGivenName = heldBackByGivenName;
        }

        /// <summary>Formatted composite score (<c>0.000</c>).</summary>
        public string ScoreText => scored.CompositeScore.ToString(CompositeScoreFormat, CultureInfo.InvariantCulture);

        /// <summary>Formatted birthdate score (<c>0.00</c>) or dash when no birthdate was entered.</summary>
        public string DobScoreText => scored.BirthdateScore?.ToString(ComponentScoreFormat, CultureInfo.InvariantCulture) ?? "—";

        /// <summary>Formatted name score (<c>0.00</c>) or dash when no name was entered.</summary>
        public string NameScoreText => scored.NameScore?.ToString(ComponentScoreFormat, CultureInfo.InvariantCulture) ?? "—";

        /// <summary>Formatted person ID for right-aligned display.</summary>
        public string PersonIdText => scored.Candidate.PersonId.ToString(CultureInfo.InvariantCulture);

        public string GivenNames => scored.DisplayName.GivenNames;

        public string FamilyNames => scored.DisplayName.FamilyNames;

        /// <summary>Formatted birthdate (<c>yyyy-MM-dd</c>) or empty.</summary>
        public string BirthdateText => DisplayText.Birthdate(scored.Candidate.Birthdate);

        /// <summary>Alternate name indicator (e.g. <c>+1 alt</c>).</summary>
        public string AlternateNamesText => DisplayText.AlternateNames(scored.Candidate);

        public string MatchDetails => matchDetails ??= DisplayText.MatchSummary(scored, heldBackByGivenName);

        public string MatchTooltip => matchTooltip ??= DisplayText.MatchTooltip(scored);

        /// <summary>True when this row is the source person picked by Random Search.</summary>
        public bool IsRandomSource { get; }

        public static CandidateRow FromScored(ScoredCandidate scored, int? randomSourcePersonId, double solidMatchThreshold) =>
            new(scored,
                randomSourcePersonId.HasValue && scored.Candidate.PersonId == randomSourcePersonId.Value,
                scored.Tier == MatchTier.Possible && scored.CompositeScore >= solidMatchThreshold);
    }

    /// <summary>View model driving <see cref="MainWindow"/>: database loading, blocking &amp; scoring searches,
    /// random mangled searches, and active <see cref="SearchParameters"/>.</summary>
    public sealed class MainViewModel : INotifyPropertyChanged {
        private const string WindowTitlePrefix = "SoftWx.Match — Search Visualizer";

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
        private IReadOnlyList<ResultListItem> candidates = [];
        private int searchSequence;
        private int loadSequence;
        private bool isLoadingDatabase;

        /// <summary>Initializes the view model, resolving the startup database path.</summary>
        public MainViewModel(string? startupDbArg = null) {
            Parameters = SearchParameters.CreateDefault();
            databasePath = ResolveStartupPath(startupDbArg);
            UpdateQueryPreview();
        }

        // Fall back to the raw string on invalid paths so the error surfaces during load instead of crashing startup.
        private static string ResolveStartupPath(string? startupDbArg) {
            try {
                return ExampleDatabasePath.Resolve(startupDbArg);
            } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
                return (startupDbArg ?? Environment.GetEnvironmentVariable(ExampleDatabasePath.EnvVarName))?.Trim() ?? "";
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Active blocking/scoring levers (editable via the Parameters dialog).</summary>
        public SearchParameters Parameters { get; private set; }

        /// <summary>Current candidate rows and tier dividers displayed in the scrollable list (swapped atomically for 1 UI notification).</summary>
        public IReadOnlyList<ResultListItem> Candidates {
            get => candidates;
            private set => SetProperty(ref candidates, value);
        }

        /// <summary>Window title, including the active database filename when loaded.</summary>
        public string Title => string.IsNullOrWhiteSpace(databasePath)
            ? WindowTitlePrefix
            : $"{WindowTitlePrefix} ({Path.GetFileName(databasePath)})";

        public string DatabasePath {
            get => databasePath;
            set {
                if (SetProperty(ref databasePath, value)) {
                    OnPropertyChanged(nameof(Title));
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

        public string GivenNames {
            get => givenNames;
            set {
                if (SetProperty(ref givenNames, value ?? "")) {
                    ClearRandomBannerOnManualEdit();
                    UpdateQueryPreview();
                }
            }
        }

        public string FamilyNames {
            get => familyNames;
            set {
                if (SetProperty(ref familyNames, value ?? "")) {
                    ClearRandomBannerOnManualEdit();
                    UpdateQueryPreview();
                }
            }
        }

        /// <summary>User-entered birthdate (<c>YYYY-MM-DD</c> or <c>M/d/yyyy</c>, optional).</summary>
        public string BirthdateText {
            get => birthdateText;
            set {
                if (SetProperty(ref birthdateText, value ?? "")) {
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

        public string StatusText {
            get => statusText;
            private set => SetProperty(ref statusText, value);
        }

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

        public bool IsStatusSuccess => statusKind == StatusKind.Success;

        public bool IsStatusWarning => statusKind == StatusKind.Warning;

        public bool IsStatusError => statusKind == StatusKind.Error;

        /// <summary>Inspects and validates the database at <see cref="DatabasePath"/> asynchronously.</summary>
        public async Task LoadDatabaseAsync(string? newPath = null) {
            int loadSeq = ++loadSequence;
            searchSequence++;
            isLoadingDatabase = true;
            IsBusy = true;
            DatabaseReady = false;
            DatabaseStatsText = "";
            Candidates = [];
            RandomSearchBanner = "";
            randomSourcePersonId = null;

            string rawPath = !string.IsNullOrWhiteSpace(newPath) ? newPath : DatabasePath;
            string pathToLoad;
            try {
                pathToLoad = Path.GetFullPath(rawPath);
                DatabasePath = pathToLoad;
            } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
                DatabasePath = rawPath;
                isLoadingDatabase = false;
                IsBusy = false;
                SetStatus($"Invalid database path: {ex.Message}", StatusKind.Error);
                return;
            }

            if (!File.Exists(pathToLoad)) {
                isLoadingDatabase = false;
                IsBusy = false;
                SetStatus(
                    $"Database not found: {pathToLoad} — run PersonBuilder to generate people.db or click Browse...",
                    StatusKind.Warning);
                return;
            }

            SetStatus($"Opening {Path.GetFileName(pathToLoad)}...", StatusKind.Normal);
            try {
                DatabaseSummary summary = await Task.Run(() => {
                    using var database = OpenDatabase(pathToLoad);
                    return database.GetSummary();
                });
                if (loadSeq != loadSequence) return;
                DatabaseReady = true;
                DatabaseStatsText = $"{summary.PersonCount:N0} people · {summary.PersonNameCount:N0} names · {summary.ReviewedGroupCount:N0} groups";
                SetStatus(
                    $"Ready — {summary.PersonCount:N0} people, {summary.NameWordCount:N0} words, {summary.ReviewedGroupCount:N0} reviewed name groups.",
                    StatusKind.Success);
            } catch (Exception ex) {
                if (loadSeq != loadSequence) return;
                DatabaseReady = false;
                SetStatus($"Error opening database: {ex.Message}", StatusKind.Error);
            } finally {
                if (loadSeq == loadSequence) {
                    isLoadingDatabase = false;
                    IsBusy = false;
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

        /// <summary>Clears all search inputs and results, cancelling any in-flight search without interrupting a database load.</summary>
        public void ClearInputs() {
            searchSequence++;
            if (!isLoadingDatabase) {
                IsBusy = false;
            }
            SetQueryFields("", "", "");
            randomSourcePersonId = null;
            RandomSearchBanner = "";
            Candidates = [];
            if (DatabaseReady && !isLoadingDatabase) {
                SetStatus("Cleared.", StatusKind.Normal);
            }
        }

        /// <summary>Picks a random person from the open database, mangles their name and/or birthdate, fills
        /// the search boxes, and runs the search.</summary>
        public async Task RunRandomSearchAsync() {
            if (!DatabaseReady || IsBusy) return;
            int seq = ++searchSequence;
            string dbPath = DatabasePath;
            SearchParameters snapshot = Parameters.Clone();
            IsBusy = true;
            SetStatus("Picking random person...", StatusKind.Normal);
            try {
                RandomSearchSample sample = await Task.Run(() => {
                    using var database = OpenDatabase(dbPath);
                    return RandomSearchGenerator.Generate(database, snapshot);
                });
                if (seq != searchSequence) return; // Discard if Clear or Reload occurred while generating.
                SetQueryFields(
                    sample.MangledQuery.GivenNames,
                    sample.MangledQuery.FamilyNames,
                    sample.MangledQuery.Birthdate?.ToString(SearchConstants.IsoDateFormat, CultureInfo.InvariantCulture) ?? "");
                randomSourcePersonId = sample.SourcePersonId;
                RandomSearchBanner = sample.Description;
            } catch (Exception ex) {
                if (seq != searchSequence) return;
                IsBusy = false;
                SetStatus($"Random search failed: {ex.Message}", StatusKind.Error);
                return;
            }

            if (seq != searchSequence) return;
            IsBusy = false;
            await ExecuteSearchAsync();
        }

        /// <summary>Runs Stage-1 blocking and Stage-2 scoring asynchronously on a background thread, discarding stale results via sequence number.</summary>
        public async Task ExecuteSearchAsync() {
            if (!DatabaseReady) {
                SetStatus("Open a valid SQLite database first.", StatusKind.Warning);
                return;
            }

            if (!TryParseOptionalBirthdate(BirthdateText, out DateOnly? parsedDob)) {
                IsBirthdateValid = false;
                SetStatus("Invalid birthdate. Use YYYY-MM-DD or M/d/yyyy (or leave blank for name-only search).", StatusKind.Error);
                return;
            }

            int seq = ++searchSequence;
            string dbPath = DatabasePath;
            var query = new SearchQuery(GivenNames, FamilyNames, parsedDob);
            SearchParameters snapshot = Parameters.Clone();
            int? highlightId = randomSourcePersonId;

            IsBusy = true;
            SetStatus("Searching...", StatusKind.Normal);

            try {
                (ScoredSearchResult scored, List<ResultListItem> items, int targetRank, ScoredCandidate? targetMatch) = await Task.Run(() => {
                    using var database = OpenDatabase(dbPath);
                    ScoredSearchResult res = PersonSearcher.Search(database, query, snapshot, SearchOutput.Everything);
                    (List<ResultListItem> builtItems, int rank, ScoredCandidate? match) = BuildTieredItems(res, snapshot, highlightId);
                    return (res, builtItems, rank, match);
                });
                if (seq != searchSequence) return; // Discard stale result if a newer search or Clear occurred.

                Candidates = items;
                (string statusMsg, StatusKind statusSeverity) = FormatSearchStatus(scored, snapshot, highlightId, targetRank, targetMatch);
                SetStatus(statusMsg, statusSeverity);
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

        // Opens the database read-only, which also checks its DatabaseInfo. This is the only place that says which kind of
        // database the app uses.
        private static SqliteVisualizerDatabase OpenDatabase(string path) => new(path);

        private static (string Text, StatusKind Kind) FormatSearchStatus(
            ScoredSearchResult scored,
            SearchParameters parameters,
            int? highlightId,
            int targetRank,
            ScoredCandidate? targetMatch) {
            BlockingResult blocking = scored.Blocking;
            if (!string.IsNullOrEmpty(blocking.Notice)) {
                return (blocking.Notice, StatusKind.Warning);
            }

            bool hasName = !string.IsNullOrEmpty(blocking.StandardizedGiven) || !string.IsNullOrEmpty(blocking.StandardizedFamily);
            string modeDesc = blocking.Mode switch {
                BlockingMode.Birthdate => hasName
                    ? $"Birthdate ({blocking.BirthdateVariantCount} dates, near-miss dates need a shared name word)"
                    : $"Birthdate only ({blocking.BirthdateVariantCount} dates)",
                BlockingMode.NameOnly => $"Name only ({blocking.ExpandedWordCount} words, {blocking.FilteredPhoneticWordCount} phonetic)",
                _ => "None"
            };

            string countPart = blocking.Truncated
                ? $"{scored.Candidates.Count:N0}+ candidates (capped at {parameters.MaxNameCandidates:N0})"
                : $"{scored.Candidates.Count:N0} candidate{(scored.Candidates.Count == 1 ? "" : "s")}";
            string tiersPart = $"({scored.SolidCount:N0} solid · {scored.PossibleCount:N0} possible · {scored.NoMatchCount:N0} no match)";
            string timingPart = $"{scored.TotalElapsed.TotalMilliseconds:F1} ms (block {blocking.Elapsed.TotalMilliseconds:F1}, score {scored.ScoringElapsed.TotalMilliseconds:F1})";

            string sourceHit = "";
            if (highlightId.HasValue) {
                sourceHit = targetMatch != null
                    ? $" · Target #{highlightId.Value} ranked #{targetRank} ({FormatTierName(targetMatch.Tier)}, {targetMatch.CompositeScore.ToString(CandidateRow.CompositeScoreFormat, CultureInfo.InvariantCulture)})"
                    : $" · Target #{highlightId.Value} NOT in candidates";
            }

            StatusKind kind = blocking.Truncated || (highlightId.HasValue && targetMatch == null)
                ? StatusKind.Warning
                : StatusKind.Success;
            return ($"{countPart} {tiersPart} in {timingPart} — {modeDesc}{sourceHit}", kind);
        }

        // Requires scored.Candidates to be ordered Solid -> Possible -> NoMatch (grouped by tier, highest score first).
        private static (List<ResultListItem> Items, int TargetRank, ScoredCandidate? TargetMatch) BuildTieredItems(
            ScoredSearchResult scored,
            SearchParameters parameters,
            int? highlightId) {
            if (scored.Candidates.Count == 0) return ([], -1, null);

            var items = new List<ResultListItem>(scored.Candidates.Count + 3);
            int idx = 0;
            int targetRank = -1;
            ScoredCandidate? targetMatch = null;

            (MatchTier Tier, int Count)[] tiers = [
                (MatchTier.Solid, scored.SolidCount),
                (MatchTier.Possible, scored.PossibleCount),
                (MatchTier.NoMatch, scored.NoMatchCount)
            ];

            foreach ((MatchTier tier, int count) in tiers) {
                items.Add(new TierDividerRow(tier, $"{FormatTierName(tier)} — {count:N0}"));
                while (idx < scored.Candidates.Count && scored.Candidates[idx].Tier == tier) {
                    ScoredCandidate cand = scored.Candidates[idx];
                    if (highlightId.HasValue && cand.Candidate.PersonId == highlightId.Value) {
                        targetRank = idx + 1;
                        targetMatch = cand;
                    }
                    items.Add(CandidateRow.FromScored(cand, highlightId, parameters.SolidMatchThreshold));
                    idx++;
                }
            }

            return (items, targetRank, targetMatch);
        }

        private static string FormatTierName(MatchTier tier) => tier switch {
            MatchTier.Solid => "Solid",
            MatchTier.Possible => "Possible",
            _ => "No Match"
        };

        private void ClearRandomBannerOnManualEdit() {
            randomSourcePersonId = null;
            RandomSearchBanner = "";
        }

        // Updates the three query fields programmatically without clearing the random-search banner.
        private void SetQueryFields(string given, string family, string birthdate) {
            SetProperty(ref givenNames, given, nameof(GivenNames));
            SetProperty(ref familyNames, family, nameof(FamilyNames));
            SetProperty(ref birthdateText, birthdate, nameof(BirthdateText));
            ValidateBirthdateInput();
            UpdateQueryPreview();
        }

        private void ValidateBirthdateInput() {
            IsBirthdateValid = TryParseOptionalBirthdate(BirthdateText, out _);
        }

        private void UpdateQueryPreview() {
            string stdGiven = PersonNameDatabase.Standardize(GivenNames);
            string stdFamily = PersonNameDatabase.Standardize(FamilyNames);
            _ = TryParseOptionalBirthdate(BirthdateText, out DateOnly? dob);

            string keysGiven = string.Join(' ', PersonNameDatabase.SplitWords(stdGiven).Select(PersonNameDatabase.SimplifiedKey));
            string keysFamily = string.Join(' ', PersonNameDatabase.SplitWords(stdFamily).Select(PersonNameDatabase.SimplifiedKey));

            BlockingMode mode = CandidateBlocker.SelectBlockingMode(new SearchQuery(GivenNames, FamilyNames, dob));
            string modeLabel = mode switch {
                BlockingMode.Birthdate => (stdGiven.Length > 0 || stdFamily.Length > 0)
                    ? "Birthdate; near-miss dates need ≥1 shared name word (Exact / Simplified / Reviewed Group / Amphone)"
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

        // Returns false only when text is non-blank and cannot be parsed as a birthdate.
        private static bool TryParseOptionalBirthdate(string text, out DateOnly? date) {
            if (string.IsNullOrWhiteSpace(text)) {
                date = null;
                return true;
            }
            if (BirthdateVariants.TryParseInput(text, out DateOnly parsed)) {
                date = parsed;
                return true;
            }
            date = null;
            return false;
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

