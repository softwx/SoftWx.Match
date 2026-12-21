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
        private string solidMatchThreshold = "";
        private string possibleMatchThreshold = "";
        private string birthdateWeight = "";
        private string birthdateTransposedDayMonthScore = "";
        private string birthdateTransposedDayDigitsScore = "";
        private string birthdateTransposedYearDigitsScore = "";
        private string birthdateOffByOneScore = "";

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
        private string doubleMetaphonePenalty = "";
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

        /// <inheritdoc/>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Solid match threshold (0..1).</summary>
        public string SolidMatchThreshold { get => solidMatchThreshold; set => SetField(ref solidMatchThreshold, value); }
        /// <summary>Possible match threshold (0..1).</summary>
        public string PossibleMatchThreshold { get => possibleMatchThreshold; set => SetField(ref possibleMatchThreshold, value); }
        /// <summary>Birthdate scoring weight (0..1).</summary>
        public string BirthdateWeight { get => birthdateWeight; set => SetField(ref birthdateWeight, value); }
        /// <summary>Read-only computed Name scoring weight (<c>1.0 - BirthdateWeight</c>).</summary>
        public string NameWeightDisplay { get => nameWeightDisplay; private set => SetRaw(ref nameWeightDisplay, value); }

        /// <summary>Birthdate transposed day/month score (0..1).</summary>
        public string BirthdateTransposedDayMonthScore { get => birthdateTransposedDayMonthScore; set => SetField(ref birthdateTransposedDayMonthScore, value); }
        /// <summary>Birthdate transposed day digits score (0..1).</summary>
        public string BirthdateTransposedDayDigitsScore { get => birthdateTransposedDayDigitsScore; set => SetField(ref birthdateTransposedDayDigitsScore, value); }
        /// <summary>Birthdate transposed year last-2 digits score (0..1).</summary>
        public string BirthdateTransposedYearDigitsScore { get => birthdateTransposedYearDigitsScore; set => SetField(ref birthdateTransposedYearDigitsScore, value); }
        /// <summary>Birthdate off-by-1 score (0..1).</summary>
        public string BirthdateOffByOneScore { get => birthdateOffByOneScore; set => SetField(ref birthdateOffByOneScore, value); }

        /// <summary>Use reviewed Spelling groups.</summary>
        public bool UseSpellingGroupings { get => useSpellingGroupings; set => SetRaw(ref useSpellingGroupings, value); }
        /// <summary>Use reviewed Nickname groups.</summary>
        public bool UseNicknames { get => useNicknames; set => SetRaw(ref useNicknames, value); }
        /// <summary>Use reviewed Abbreviation groups.</summary>
        public bool UseAbbreviationGroupings { get => useAbbreviationGroupings; set => SetRaw(ref useAbbreviationGroupings, value); }
        /// <summary>Use reviewed Cultural groups.</summary>
        public bool UseCultureGroupings { get => useCultureGroupings; set => SetRaw(ref useCultureGroupings, value); }

        /// <summary>Include Amphone phonetic code lookup in name blocking.</summary>
        public bool UseAmphoneBlocking { get => useAmphoneBlocking; set => SetRaw(ref useAmphoneBlocking, value); }
        /// <summary>Minimum DamerauOSA similarity for Amphone-only blocking words (0..1).</summary>
        public string PhoneticBlockingMinDamerau { get => phoneticBlockingMinDamerau; set => SetField(ref phoneticBlockingMinDamerau, value); }
        /// <summary>Enable spaced-vs-fused word expansion in name blocking.</summary>
        public bool UseSpacedFusedBlocking { get => useSpacedFusedBlocking; set => SetRaw(ref useSpacedFusedBlocking, value); }
        /// <summary>Max total query-slot frequency for rare-word rescue (0 = disabled).</summary>
        public string RareWordMaxFrequency { get => rareWordMaxFrequency; set => SetField(ref rareWordMaxFrequency, value); }
        /// <summary>Max candidates returned by name blocking (1..50,000).</summary>
        public string MaxNameCandidates { get => maxNameCandidates; set => SetField(ref maxNameCandidates, value); }

        /// <summary>Mismatched name type penalty (0..1).</summary>
        public string MismatchedNameTypePenalty { get => mismatchedNameTypePenalty; set => SetField(ref mismatchedNameTypePenalty, value); }
        /// <summary>Flat mismatched position penalty within same field (0..1).</summary>
        public string MismatchedPositionPenalty { get => mismatchedPositionPenalty; set => SetField(ref mismatchedPositionPenalty, value); }
        /// <summary>Mismatched first given name position penalty (0..1).</summary>
        public string MismatchedFirstNamePenalty { get => mismatchedFirstNamePenalty; set => SetField(ref mismatchedFirstNamePenalty, value); }
        /// <summary>Mismatched word penalty per conflicting unmatched word weight (0..1).</summary>
        public string MismatchedWordPenalty { get => mismatchedWordPenalty; set => SetField(ref mismatchedWordPenalty, value); }
        /// <summary>Minimum word-pair similarity to count as a match (0..1).</summary>
        public string MinWordMatchSimilarity { get => minWordMatchSimilarity; set => SetField(ref minWordMatchSimilarity, value); }
        /// <summary>Effective scoring weight for single-character initials (0..1).</summary>
        public string InitialWeight { get => initialWeight; set => SetField(ref initialWeight, value); }
        /// <summary>Penalty subtracted from spaced/fused word matches (0..1).</summary>
        public string SpacedFusedPenalty { get => spacedFusedPenalty; set => SetField(ref spacedFusedPenalty, value); }

        /// <summary>SimplifiedName confidence penalty (0..1).</summary>
        public string SimplifiedNamePenalty { get => simplifiedNamePenalty; set => SetField(ref simplifiedNamePenalty, value); }
        /// <summary>NameGroup confidence penalty (0..1).</summary>
        public string NameGroupPenalty { get => nameGroupPenalty; set => SetField(ref nameGroupPenalty, value); }
        /// <summary>Bigram confidence penalty (0..1).</summary>
        public string BigramPenalty { get => bigramPenalty; set => SetField(ref bigramPenalty, value); }
        /// <summary>SortedBigram confidence penalty (0..1).</summary>
        public string SortedBigramPenalty { get => sortedBigramPenalty; set => SetField(ref sortedBigramPenalty, value); }
        /// <summary>Editex confidence penalty (0..1).</summary>
        public string EditexPenalty { get => editexPenalty; set => SetField(ref editexPenalty, value); }
        /// <summary>Damerau confidence penalty (0..1).</summary>
        public string DamerauPenalty { get => damerauPenalty; set => SetField(ref damerauPenalty, value); }
        /// <summary>JaroWinkler confidence penalty (0..1).</summary>
        public string JaroWinklerPenalty { get => jaroWinklerPenalty; set => SetField(ref jaroWinklerPenalty, value); }
        /// <summary>Amphone confidence penalty (0..1).</summary>
        public string AmphonePenalty { get => amphonePenalty; set => SetField(ref amphonePenalty, value); }
        /// <summary>DoubleMetaphone confidence penalty (0..1).</summary>
        public string DoubleMetaphonePenalty { get => doubleMetaphonePenalty; set => SetField(ref doubleMetaphonePenalty, value); }
        /// <summary>1-letter simplified key extra penalty (0..1).</summary>
        public string ShortKey1Penalty { get => shortKey1Penalty; set => SetField(ref shortKey1Penalty, value); }
        /// <summary>2-letter simplified key extra penalty (0..1).</summary>
        public string ShortKey2Penalty { get => shortKey2Penalty; set => SetField(ref shortKey2Penalty, value); }
        /// <summary>3-letter simplified key extra penalty (0..1).</summary>
        public string ShortKey3Penalty { get => shortKey3Penalty; set => SetField(ref shortKey3Penalty, value); }

        /// <summary>Validation error summary (empty when all levers are valid).</summary>
        public string ValidationSummary { get => validationSummary; private set => SetRaw(ref validationSummary, value); }

        /// <summary>Whether OK is enabled (all fields parse and pass validation).</summary>
        public bool CanAccept { get => canAccept; private set => SetRaw(ref canAccept, value); }

        /// <summary>Resets all dialog fields to default lever values.</summary>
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

            p.UseSpellingGroupings = UseSpellingGroupings;
            p.UseNicknames = UseNicknames;
            p.UseAbbreviationGroupings = UseAbbreviationGroupings;
            p.UseCultureGroupings = UseCultureGroupings;
            p.UseAmphoneBlocking = UseAmphoneBlocking;
            p.PhoneticBlockingMinDamerau = ParseUnit(PhoneticBlockingMinDamerau, "Phonetic min Damerau", errors);
            p.UseSpacedFusedBlocking = UseSpacedFusedBlocking;
            p.RareWordMaxFrequency = ParseIntRange(RareWordMaxFrequency, "Rare-word max frequency", 0, 1_000_000, errors);
            p.MaxNameCandidates = ParseIntRange(MaxNameCandidates, "Max name candidates", 1, 50_000, errors);

            p.MismatchedNameTypePenalty = ParseUnit(MismatchedNameTypePenalty, "Mismatched name type penalty", errors);
            p.MismatchedPositionPenalty = ParseUnit(MismatchedPositionPenalty, "Mismatched position penalty", errors);
            p.MismatchedFirstNamePenalty = ParseUnit(MismatchedFirstNamePenalty, "Mismatched first name penalty", errors);
            p.MismatchedWordPenalty = ParseUnit(MismatchedWordPenalty, "Mismatched word penalty", errors);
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
            p.DoubleMetaphonePenalty = ParseUnit(DoubleMetaphonePenalty, "Double Metaphone penalty", errors);
            p.ShortKey1Penalty = ParseUnit(ShortKey1Penalty, "Short key (1) penalty", errors);
            p.ShortKey2Penalty = ParseUnit(ShortKey2Penalty, "Short key (2) penalty", errors);
            p.ShortKey3Penalty = ParseUnit(ShortKey3Penalty, "Short key (3) penalty", errors);

            if (p.PossibleMatchThreshold > p.SolidMatchThreshold) {
                errors.Add("Possible match threshold cannot exceed solid match threshold.");
            }
            if (errors.Count == 0) {
                errors.AddRange(p.Validate());
            }

            errorSummary = errors.Count switch {
                0 => "",
                <= 3 => string.Join(" ", errors),
                _ => string.Join(" ", errors.GetRange(0, 3)) + $" (+{errors.Count - 3} more)"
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
            doubleMetaphonePenalty = FormatDecimal(p.DoubleMetaphonePenalty);
            shortKey1Penalty = FormatDecimal(p.ShortKey1Penalty);
            shortKey2Penalty = FormatDecimal(p.ShortKey2Penalty);
            shortKey3Penalty = FormatDecimal(p.ShortKey3Penalty);

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
            Revalidate();
        }

        private void Revalidate() {
            if (double.TryParse(BirthdateWeight, NumberStyles.Float, CultureInfo.InvariantCulture, out double bw) && bw is >= 0.0 and <= 1.0) {
                NameWeightDisplay = FormatDecimal(Math.Round(1.0 - bw, 12));
            } else {
                NameWeightDisplay = "—";
            }
            SearchParameters? built = TryBuildParameters(out string error);
            ValidationSummary = error;
            CanAccept = built != null;
        }

        private void SetField(ref string field, string value, [CallerMemberName] string? propertyName = null) {
            if (string.Equals(field, value, StringComparison.Ordinal)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            Revalidate();
        }

        private void SetRaw<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private static double ParseUnit(string text, string label, List<string> errors) {
            if (double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v is >= 0.0 and <= 1.0) {
                return v;
            }
            errors.Add($"{label} must be a number from 0.0 to 1.0.");
            return 0.0;
        }

        private static int ParseIntRange(string text, string label, int min, int max, List<string> errors) {
            if (int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= min && v <= max) {
                return v;
            }
            errors.Add($"{label} must be an integer from {min:N0} to {max:N0}.");
            return min;
        }

        private static string FormatDecimal(double value) => value.ToString("0.00##", CultureInfo.InvariantCulture);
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

