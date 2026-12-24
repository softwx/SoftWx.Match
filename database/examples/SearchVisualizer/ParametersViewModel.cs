// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    /// <summary>View model for the tabbed <see cref="ParametersWindow"/> dialog, exposing all blocking and scoring
    /// levers with live validation, computed <c>NameWeight</c>, and Reset to Defaults.</summary>
    public sealed class ParametersViewModel : INotifyPropertyChanged {
        private const int MaxVisibleValidationErrors = 3;

        private string solidMatchThreshold = "";
        private string possibleMatchThreshold = "";
        private string birthdateWeight = "";
        private string birthdateTransposedDayMonthScore = "";
        private string birthdateTransposedDayDigitsScore = "";
        private string birthdateTransposedYearDigitsScore = "";
        private string birthdateOffByOneScore = "";
        private string birthdateYearOffByTenScore = "";
        private string birthdateCenturyScore = "";

        private bool useSpellingGroupings;
        private bool useNicknames;
        private bool useAbbreviationGroupings;
        private bool useCultureGroupings;
        private bool useAmphoneBlocking;
        private string phoneticBlockingMinDamerau = "";
        private bool useSpacedFusedBlocking;
        private string rareWordMaxFrequency = "";
        private string maxNameCandidates = "";

        private string mismatchedNameTypePenalty = "";
        private string mismatchedPositionPenalty = "";
        private string mismatchedFirstNamePenalty = "";
        private string mismatchedWordPenalty = "";
        private string unmatchedWordPenalty = "";
        private string minWordMatchSimilarity = "";
        private string initialWeight = "";
        private string spacedFusedPenalty = "";

        private string simplifiedNamePenalty = "";
        private string nameGroupPenalty = "";
        private string bigramPenalty = "";
        private string sortedBigramPenalty = "";
        private string editexPenalty = "";
        private string damerauPenalty = "";
        private string jaroWinklerPenalty = "";
        private string amphonePenalty = "";
        private string shortKey1Penalty = "";
        private string shortKey2Penalty = "";
        private string shortKey3Penalty = "";

        private string nameWeightDisplay = "";
        private string validationSummary = "";
        private bool canAccept = true;

        /// <summary>Creates a view model initialized from <paramref name="current"/>.</summary>
        public ParametersViewModel(SearchParameters current) {
            ArgumentNullException.ThrowIfNull(current);
            LoadFrom(current);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string SolidMatchThreshold { get => solidMatchThreshold; set => SetField(ref solidMatchThreshold, value); }
        public string PossibleMatchThreshold { get => possibleMatchThreshold; set => SetField(ref possibleMatchThreshold, value); }
        public string BirthdateWeight { get => birthdateWeight; set => SetField(ref birthdateWeight, value); }
        public string NameWeightDisplay { get => nameWeightDisplay; private set => SetRaw(ref nameWeightDisplay, value); }

        public string BirthdateTransposedDayMonthScore { get => birthdateTransposedDayMonthScore; set => SetField(ref birthdateTransposedDayMonthScore, value); }
        public string BirthdateTransposedDayDigitsScore { get => birthdateTransposedDayDigitsScore; set => SetField(ref birthdateTransposedDayDigitsScore, value); }
        public string BirthdateTransposedYearDigitsScore { get => birthdateTransposedYearDigitsScore; set => SetField(ref birthdateTransposedYearDigitsScore, value); }
        public string BirthdateOffByOneScore { get => birthdateOffByOneScore; set => SetField(ref birthdateOffByOneScore, value); }
        public string BirthdateYearOffByTenScore { get => birthdateYearOffByTenScore; set => SetField(ref birthdateYearOffByTenScore, value); }
        public string BirthdateCenturyScore { get => birthdateCenturyScore; set => SetField(ref birthdateCenturyScore, value); }

        public bool UseSpellingGroupings { get => useSpellingGroupings; set => SetRaw(ref useSpellingGroupings, value); }
        public bool UseNicknames { get => useNicknames; set => SetRaw(ref useNicknames, value); }
        public bool UseAbbreviationGroupings { get => useAbbreviationGroupings; set => SetRaw(ref useAbbreviationGroupings, value); }
        public bool UseCultureGroupings { get => useCultureGroupings; set => SetRaw(ref useCultureGroupings, value); }

        public bool UseAmphoneBlocking { get => useAmphoneBlocking; set => SetRaw(ref useAmphoneBlocking, value); }
        public string PhoneticBlockingMinDamerau { get => phoneticBlockingMinDamerau; set => SetField(ref phoneticBlockingMinDamerau, value); }
        public bool UseSpacedFusedBlocking { get => useSpacedFusedBlocking; set => SetRaw(ref useSpacedFusedBlocking, value); }
        public string RareWordMaxFrequency { get => rareWordMaxFrequency; set => SetField(ref rareWordMaxFrequency, value); }
        public string MaxNameCandidates { get => maxNameCandidates; set => SetField(ref maxNameCandidates, value); }

        public string MismatchedNameTypePenalty { get => mismatchedNameTypePenalty; set => SetField(ref mismatchedNameTypePenalty, value); }
        public string MismatchedPositionPenalty { get => mismatchedPositionPenalty; set => SetField(ref mismatchedPositionPenalty, value); }
        public string MismatchedFirstNamePenalty { get => mismatchedFirstNamePenalty; set => SetField(ref mismatchedFirstNamePenalty, value); }
        public string MismatchedWordPenalty { get => mismatchedWordPenalty; set => SetField(ref mismatchedWordPenalty, value); }
        public string UnmatchedWordPenalty { get => unmatchedWordPenalty; set => SetField(ref unmatchedWordPenalty, value); }
        public string MinWordMatchSimilarity { get => minWordMatchSimilarity; set => SetField(ref minWordMatchSimilarity, value); }
        public string InitialWeight { get => initialWeight; set => SetField(ref initialWeight, value); }
        public string SpacedFusedPenalty { get => spacedFusedPenalty; set => SetField(ref spacedFusedPenalty, value); }

        public string SimplifiedNamePenalty { get => simplifiedNamePenalty; set => SetField(ref simplifiedNamePenalty, value); }
        public string NameGroupPenalty { get => nameGroupPenalty; set => SetField(ref nameGroupPenalty, value); }
        public string BigramPenalty { get => bigramPenalty; set => SetField(ref bigramPenalty, value); }
        public string SortedBigramPenalty { get => sortedBigramPenalty; set => SetField(ref sortedBigramPenalty, value); }
        public string EditexPenalty { get => editexPenalty; set => SetField(ref editexPenalty, value); }
        public string DamerauPenalty { get => damerauPenalty; set => SetField(ref damerauPenalty, value); }
        public string JaroWinklerPenalty { get => jaroWinklerPenalty; set => SetField(ref jaroWinklerPenalty, value); }
        public string AmphonePenalty { get => amphonePenalty; set => SetField(ref amphonePenalty, value); }
        public string ShortKey1Penalty { get => shortKey1Penalty; set => SetField(ref shortKey1Penalty, value); }
        public string ShortKey2Penalty { get => shortKey2Penalty; set => SetField(ref shortKey2Penalty, value); }
        public string ShortKey3Penalty { get => shortKey3Penalty; set => SetField(ref shortKey3Penalty, value); }

        /// <summary>Validation error summary (empty when all levers are valid).</summary>
        public string ValidationSummary { get => validationSummary; private set => SetRaw(ref validationSummary, value); }

        /// <summary>Whether OK is enabled (all fields parse and pass validation).</summary>
        public bool CanAccept { get => canAccept; private set => SetRaw(ref canAccept, value); }

        public void ResetToDefaults() => LoadFrom(SearchParameters.CreateDefault());

        /// <summary>Builds a validated <see cref="SearchParameters"/> instance, or returns <see langword="null"/> if invalid.</summary>
        public SearchParameters? TryBuildParameters(out string errorSummary) {
            var p = new SearchParameters();
            var errors = new List<string>();

            p.SolidMatchThreshold = ParseUnit(SolidMatchThreshold, "Solid match threshold", errors);
            p.PossibleMatchThreshold = ParseUnit(PossibleMatchThreshold, "Possible match threshold", errors);
            p.BirthdateWeight = ParseUnit(BirthdateWeight, "Birthdate weight", errors);
            p.BirthdateTransposedDayMonthScore = ParseUnit(BirthdateTransposedDayMonthScore, "Transposed day/month score", errors);
            p.BirthdateTransposedDayDigitsScore = ParseUnit(BirthdateTransposedDayDigitsScore, "Transposed day digits score", errors);
            p.BirthdateTransposedYearDigitsScore = ParseUnit(BirthdateTransposedYearDigitsScore, "Transposed year digits score", errors);
            p.BirthdateOffByOneScore = ParseUnit(BirthdateOffByOneScore, "Birthdate off-by-1 score", errors);
            p.BirthdateYearOffByTenScore = ParseUnit(BirthdateYearOffByTenScore, "Year off-by-10 score", errors);
            p.BirthdateCenturyScore = ParseUnit(BirthdateCenturyScore, "Future date century score", errors);

            p.UseSpellingGroupings = UseSpellingGroupings;
            p.UseNicknames = UseNicknames;
            p.UseAbbreviationGroupings = UseAbbreviationGroupings;
            p.UseCultureGroupings = UseCultureGroupings;
            p.UseAmphoneBlocking = UseAmphoneBlocking;
            p.PhoneticBlockingMinDamerau = ParseUnit(PhoneticBlockingMinDamerau, "Phonetic min Damerau", errors);
            p.UseSpacedFusedBlocking = UseSpacedFusedBlocking;
            p.RareWordMaxFrequency = ParseIntRange(RareWordMaxFrequency, "Rare-word max frequency", errors, 0);
            p.MaxNameCandidates = ParseIntRange(
                MaxNameCandidates, "Max name candidates", errors, SearchParameters.MaxNameCandidatesMin, SearchParameters.MaxNameCandidatesMax);

            p.MismatchedNameTypePenalty = ParseUnit(MismatchedNameTypePenalty, "Mismatched name type penalty", errors);
            p.MismatchedPositionPenalty = ParseUnit(MismatchedPositionPenalty, "Mismatched position penalty", errors);
            p.MismatchedFirstNamePenalty = ParseUnit(MismatchedFirstNamePenalty, "Mismatched first name penalty", errors);
            p.MismatchedWordPenalty = ParseUnit(MismatchedWordPenalty, "Mismatched word penalty", errors);
            p.UnmatchedWordPenalty = ParseUnit(UnmatchedWordPenalty, "Unmatched word penalty", errors);
            p.MinWordMatchSimilarity = ParseUnit(MinWordMatchSimilarity, "Min word match similarity", errors);
            p.InitialWeight = ParseUnit(InitialWeight, "Initial weight", errors);
            p.SpacedFusedPenalty = ParseUnit(SpacedFusedPenalty, "Spaced / fused penalty", errors);

            p.SimplifiedNamePenalty = ParseUnit(SimplifiedNamePenalty, "Simplified name penalty", errors);
            p.NameGroupPenalty = ParseUnit(NameGroupPenalty, "Name group penalty", errors);
            p.BigramPenalty = ParseUnit(BigramPenalty, "Bigram penalty", errors);
            p.SortedBigramPenalty = ParseUnit(SortedBigramPenalty, "Sorted bigram penalty", errors);
            p.EditexPenalty = ParseUnit(EditexPenalty, "Editex penalty", errors);
            p.DamerauPenalty = ParseUnit(DamerauPenalty, "Damerau penalty", errors);
            p.JaroWinklerPenalty = ParseUnit(JaroWinklerPenalty, "Jaro-Winkler penalty", errors);
            p.AmphonePenalty = ParseUnit(AmphonePenalty, "Amphone penalty", errors);
            p.ShortKey1Penalty = ParseUnit(ShortKey1Penalty, "Short key (1) penalty", errors);
            p.ShortKey2Penalty = ParseUnit(ShortKey2Penalty, "Short key (2) penalty", errors);
            p.ShortKey3Penalty = ParseUnit(ShortKey3Penalty, "Short key (3) penalty", errors);

            if (errors.Count == 0) {
                errors.AddRange(p.Validate());
            }

            errorSummary = errors.Count switch {
                0 => "",
                <= MaxVisibleValidationErrors => string.Join(" ", errors),
                _ => string.Create(CultureInfo.InvariantCulture,
                    $"{string.Join(" ", errors.GetRange(0, MaxVisibleValidationErrors))} (+{errors.Count - MaxVisibleValidationErrors} more)")
            };
            return errors.Count == 0 ? p : null;
        }

        private void LoadFrom(SearchParameters p) {
            solidMatchThreshold = FormatDecimal(p.SolidMatchThreshold);
            possibleMatchThreshold = FormatDecimal(p.PossibleMatchThreshold);
            birthdateWeight = FormatDecimal(p.BirthdateWeight);
            birthdateTransposedDayMonthScore = FormatDecimal(p.BirthdateTransposedDayMonthScore);
            birthdateTransposedDayDigitsScore = FormatDecimal(p.BirthdateTransposedDayDigitsScore);
            birthdateTransposedYearDigitsScore = FormatDecimal(p.BirthdateTransposedYearDigitsScore);
            birthdateOffByOneScore = FormatDecimal(p.BirthdateOffByOneScore);
            birthdateYearOffByTenScore = FormatDecimal(p.BirthdateYearOffByTenScore);
            birthdateCenturyScore = FormatDecimal(p.BirthdateCenturyScore);

            useSpellingGroupings = p.UseSpellingGroupings;
            useNicknames = p.UseNicknames;
            useAbbreviationGroupings = p.UseAbbreviationGroupings;
            useCultureGroupings = p.UseCultureGroupings;
            useAmphoneBlocking = p.UseAmphoneBlocking;
            phoneticBlockingMinDamerau = FormatDecimal(p.PhoneticBlockingMinDamerau);
            useSpacedFusedBlocking = p.UseSpacedFusedBlocking;
            rareWordMaxFrequency = p.RareWordMaxFrequency.ToString(CultureInfo.InvariantCulture);
            maxNameCandidates = p.MaxNameCandidates.ToString(CultureInfo.InvariantCulture);

            mismatchedNameTypePenalty = FormatDecimal(p.MismatchedNameTypePenalty);
            mismatchedPositionPenalty = FormatDecimal(p.MismatchedPositionPenalty);
            mismatchedFirstNamePenalty = FormatDecimal(p.MismatchedFirstNamePenalty);
            mismatchedWordPenalty = FormatDecimal(p.MismatchedWordPenalty);
            unmatchedWordPenalty = FormatDecimal(p.UnmatchedWordPenalty);
            minWordMatchSimilarity = FormatDecimal(p.MinWordMatchSimilarity);
            initialWeight = FormatDecimal(p.InitialWeight);
            spacedFusedPenalty = FormatDecimal(p.SpacedFusedPenalty);

            simplifiedNamePenalty = FormatDecimal(p.SimplifiedNamePenalty);
            nameGroupPenalty = FormatDecimal(p.NameGroupPenalty);
            bigramPenalty = FormatDecimal(p.BigramPenalty);
            sortedBigramPenalty = FormatDecimal(p.SortedBigramPenalty);
            editexPenalty = FormatDecimal(p.EditexPenalty);
            damerauPenalty = FormatDecimal(p.DamerauPenalty);
            jaroWinklerPenalty = FormatDecimal(p.JaroWinklerPenalty);
            amphonePenalty = FormatDecimal(p.AmphonePenalty);
            shortKey1Penalty = FormatDecimal(p.ShortKey1Penalty);
            shortKey2Penalty = FormatDecimal(p.ShortKey2Penalty);
            shortKey3Penalty = FormatDecimal(p.ShortKey3Penalty);

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            Revalidate();
        }

        private void Revalidate() {
            if (double.TryParse(BirthdateWeight, NumberStyles.Float, CultureInfo.InvariantCulture, out double bw) && bw is >= 0.0 and <= 1.0) {
                NameWeightDisplay = FormatDecimal(Math.Round(1.0 - bw, SearchConstants.ScoreRoundingDecimals));
            } else {
                NameWeightDisplay = "—";
            }
            SearchParameters? built = TryBuildParameters(out string error);
            ValidationSummary = error;
            CanAccept = built != null;
        }

        private void SetField(ref string field, string? value, [CallerMemberName] string? propertyName = null) {
            string normalized = value ?? "";
            if (string.Equals(field, normalized, StringComparison.Ordinal)) return;
            field = normalized;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            Revalidate();
        }

        private void SetRaw<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private static double ParseUnit(string text, string label, List<string> errors) {
            if (double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v is >= 0.0 and <= 1.0) {
                return v;
            }
            errors.Add($"{label} must be a number from 0.0 to 1.0.");
            return 0.0;
        }

        private static int ParseIntRange(string text, string label, List<string> errors, int min, int max = int.MaxValue) {
            if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= min && v <= max) {
                return v;
            }
            errors.Add(max == int.MaxValue
                ? string.Create(CultureInfo.InvariantCulture, $"{label} must be a whole number, {min:N0} or more.")
                : string.Create(CultureInfo.InvariantCulture, $"{label} must be a whole number from {min:N0} to {max:N0}."));
            return min;
        }

        internal static string FormatDecimal(double value) => value.ToString("0.00##", CultureInfo.InvariantCulture);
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

