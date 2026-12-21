// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Editable tuning levers governing candidate blocking (Stage 1) and composite scoring (Stage 2).</summary>
    public sealed class SearchParameters {
        /// <summary>Minimum composite score (0..1) for a solid match.</summary>
        public double SolidMatchThreshold { get; set; } = 0.95;

        /// <summary>Minimum composite score (0..1) for a possible match.</summary>
        public double PossibleMatchThreshold { get; set; } = 0.80;

        /// <summary>Weight of the birthdate score (0..1) when a birthdate is provided; <see cref="NameWeight"/> is <c>1 - BirthdateWeight</c>.</summary>
        public double BirthdateWeight { get; set; } = 0.60;

        /// <summary>Weight of the name score when a birthdate is provided (<c>1 - BirthdateWeight</c>, rounded to 12 decimals to prevent IEEE-754 drift).</summary>
        public double NameWeight => Math.Round(1.0 - BirthdateWeight, 12);

        /// <summary>Score (0..1) when day and month are transposed (e.g., 1990-04-12 vs. 1990-12-04). Setting to 0 disables this variant.</summary>
        public double BirthdateTransposedDayMonthScore { get; set; } = 0.85;

        /// <summary>Score (0..1) when a two-digit day's digits are transposed (e.g., 12 vs. 21; no zero-padded swaps). Setting to 0 disables this variant.</summary>
        public double BirthdateTransposedDayDigitsScore { get; set; } = 0.85;

        /// <summary>Score (0..1) when the last two digits of the year are transposed (e.g., 1978 vs. 1987). Setting to 0 disables this variant.</summary>
        public double BirthdateTransposedYearDigitsScore { get; set; } = 0.85;

        /// <summary>Score (0..1) when day, month, or year is off by 1 without crossing boundaries. Setting to 0 disables off-by-1 variants.</summary>
        public double BirthdateOffByOneScore { get; set; } = 0.80;

        /// <summary>Penalty (0..1) reducing word match similarity when a given-name word matches a family-name word or vice versa.</summary>
        public double MismatchedNameTypePenalty { get; set; } = 0.25;

        /// <summary>Flat penalty (0..1) reducing word match similarity when matched words appear at different positions within the same field (other than Given position 1).</summary>
        public double MismatchedPositionPenalty { get; set; } = 0.10;

        /// <summary>Penalty (0..1) reducing word match similarity when a Given Name position-1 word matches a non-position-1 Given Name word (replaces <see cref="MismatchedPositionPenalty"/>).</summary>
        public double MismatchedFirstNamePenalty { get; set; } = 0.50;

        /// <summary>Penalty (0..1) subtracted from the name score per conflicting unmatched word weight within the same field.</summary>
        public double MismatchedWordPenalty { get; set; } = 0.15;

        /// <summary>Minimum adjusted word-pair similarity (0..1) required for two words to count as a match; lower scores are treated as unmatched.</summary>
        public double MinWordMatchSimilarity { get; set; } = 0.50;

        /// <summary>Effective scoring weight (0..1) for single-character initials (defaults to 0.50, matching <c>lowweightwords.sql</c>).</summary>
        public double InitialWeight { get; set; } = 0.50;

        /// <summary>Penalty (0..1) subtracted from a word match when adjacent words were fused or split to match (e.g. <c>Mary Ann</c> ↔ <c>MaryAnn</c>).</summary>
        public double SpacedFusedPenalty { get; set; } = 0.02;

        /// <summary>Confidence penalty (0..1) subtracted from <c>SimplifiedWord</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double SimplifiedNamePenalty { get; set; } = 0.04;

        /// <summary>Confidence penalty (0..1) subtracted from <c>SimplifiedNameGroup</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double NameGroupPenalty { get; set; } = 0.05;

        /// <summary>Confidence penalty (0..1) subtracted from <c>BigramDice</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double BigramPenalty { get; set; } = 0.12;

        /// <summary>Confidence penalty (0..1) subtracted from sorted <c>BigramDice</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double SortedBigramPenalty { get; set; } = 0.12;

        /// <summary>Confidence penalty (0..1) subtracted from <c>Editex</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double EditexPenalty { get; set; } = 0.15;

        /// <summary>Confidence penalty (0..1) subtracted from <c>DamerauOSA</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double DamerauPenalty { get; set; } = 0.15;

        /// <summary>Confidence penalty (0..1) subtracted from <c>JaroWinkler</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double JaroWinklerPenalty { get; set; } = 0.22;

        /// <summary>Confidence penalty (0..1) subtracted from <c>Amphone</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double AmphonePenalty { get; set; } = 0.22;

        /// <summary>Confidence penalty (0..1) subtracted from <c>DoubleMetaphone</c> matches (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double DoubleMetaphonePenalty { get; set; } = 0.25;

        /// <summary>Additional penalty (0..1) for 1-letter simplified keys (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double ShortKey1Penalty { get; set; } = 0.20;

        /// <summary>Additional penalty (0..1) for 2-letter simplified keys (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double ShortKey2Penalty { get; set; } = 0.10;

        /// <summary>Additional penalty (0..1) for 3-letter simplified keys (matches <c>Data/matchadjustments.csv</c>).</summary>
        public double ShortKey3Penalty { get; set; } = 0.05;

        /// <summary>Whether reviewed <c>Spelling</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseSpellingGroupings { get; set; } = true;

        /// <summary>Whether reviewed <c>Nickname</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseNicknames { get; set; } = true;

        /// <summary>Whether reviewed <c>Abbreviation</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseAbbreviationGroupings { get; set; } = true;

        /// <summary>Whether reviewed <c>Cultural</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseCultureGroupings { get; set; } = true;

        /// <summary>Whether <c>Amphone</c> phonetic code lookup (filtered by <see cref="PhoneticBlockingMinDamerau"/>) is included in name blocking.</summary>
        public bool UseAmphoneBlocking { get; set; } = true;

        /// <summary>Minimum <c>DamerauOSA</c> similarity (0..1) required for an <c>Amphone</c>-only word to survive Pass 1 of name blocking.</summary>
        public double PhoneticBlockingMinDamerau { get; set; } = 0.65;

        /// <summary>Whether spaced-vs-fused word expansion (adjacent pair fusion and long-word splitting) is enabled during name blocking.</summary>
        public bool UseSpacedFusedBlocking { get; set; } = true;

        /// <summary>Maximum total query-slot frequency for single-rare-word rescue during multi-word name blocking; 0 disables rare-word rescue.</summary>
        public int RareWordMaxFrequency { get; set; } = 10;

        /// <summary>Maximum number of candidates returned by name blocking (1..50,000).</summary>
        public int MaxNameCandidates { get; set; } = 1000;

        /// <summary>Creates a new instance populated with default lever values.</summary>
        public static SearchParameters CreateDefault() => new();

        /// <summary>Creates an independent copy of this parameter set.</summary>
        public SearchParameters Clone() => (SearchParameters)MemberwiseClone();

        /// <summary>Resets every lever back to its default value.</summary>
        public void ResetToDefaults() {
            SearchParameters defaults = CreateDefault();
            SolidMatchThreshold = defaults.SolidMatchThreshold;
            PossibleMatchThreshold = defaults.PossibleMatchThreshold;
            BirthdateWeight = defaults.BirthdateWeight;
            BirthdateTransposedDayMonthScore = defaults.BirthdateTransposedDayMonthScore;
            BirthdateTransposedDayDigitsScore = defaults.BirthdateTransposedDayDigitsScore;
            BirthdateTransposedYearDigitsScore = defaults.BirthdateTransposedYearDigitsScore;
            BirthdateOffByOneScore = defaults.BirthdateOffByOneScore;
            MismatchedNameTypePenalty = defaults.MismatchedNameTypePenalty;
            MismatchedPositionPenalty = defaults.MismatchedPositionPenalty;
            MismatchedFirstNamePenalty = defaults.MismatchedFirstNamePenalty;
            MismatchedWordPenalty = defaults.MismatchedWordPenalty;
            MinWordMatchSimilarity = defaults.MinWordMatchSimilarity;
            InitialWeight = defaults.InitialWeight;
            SpacedFusedPenalty = defaults.SpacedFusedPenalty;
            SimplifiedNamePenalty = defaults.SimplifiedNamePenalty;
            NameGroupPenalty = defaults.NameGroupPenalty;
            BigramPenalty = defaults.BigramPenalty;
            SortedBigramPenalty = defaults.SortedBigramPenalty;
            EditexPenalty = defaults.EditexPenalty;
            DamerauPenalty = defaults.DamerauPenalty;
            JaroWinklerPenalty = defaults.JaroWinklerPenalty;
            AmphonePenalty = defaults.AmphonePenalty;
            DoubleMetaphonePenalty = defaults.DoubleMetaphonePenalty;
            ShortKey1Penalty = defaults.ShortKey1Penalty;
            ShortKey2Penalty = defaults.ShortKey2Penalty;
            ShortKey3Penalty = defaults.ShortKey3Penalty;
            UseSpellingGroupings = defaults.UseSpellingGroupings;
            UseNicknames = defaults.UseNicknames;
            UseAbbreviationGroupings = defaults.UseAbbreviationGroupings;
            UseCultureGroupings = defaults.UseCultureGroupings;
            UseAmphoneBlocking = defaults.UseAmphoneBlocking;
            PhoneticBlockingMinDamerau = defaults.PhoneticBlockingMinDamerau;
            UseSpacedFusedBlocking = defaults.UseSpacedFusedBlocking;
            RareWordMaxFrequency = defaults.RareWordMaxFrequency;
            MaxNameCandidates = defaults.MaxNameCandidates;
        }

        /// <summary>Gets the short-key penalty for a simplified key length (1..3), or 0 for longer/empty keys.</summary>
        /// <param name="keyLength">The simplified key length.</param>
        /// <returns>The short-key penalty.</returns>
        public double ShortKeyPenalty(int keyLength) => keyLength switch {
            1 => ShortKey1Penalty,
            2 => ShortKey2Penalty,
            3 => ShortKey3Penalty,
            _ => 0.0
        };

        /// <summary>Subtracts a penalty from a raw similarity, clamped to [0, 1] and rounded to 12 decimals.</summary>
        /// <param name="rawSimilarity">Raw similarity in [0, 1].</param>
        /// <param name="penalty">Penalty to subtract.</param>
        /// <returns>The adjusted similarity.</returns>
        public static double ApplyPenalty(double rawSimilarity, double penalty) =>
            Math.Max(0.0, Math.Round(rawSimilarity - penalty, 12));

        /// <summary>Returns the list of enabled <c>SimplifiedNameGroup.Reason</c> values.</summary>
        public List<string> GetEnabledGroupReasons() {
            var reasons = new List<string>(4);
            if (UseSpellingGroupings) reasons.Add("Spelling");
            if (UseNicknames) reasons.Add("Nickname");
            if (UseAbbreviationGroupings) reasons.Add("Abbreviation");
            if (UseCultureGroupings) reasons.Add("Cultural");
            return reasons;
        }

        /// <summary>Validates all levers and returns a list of human-readable errors (empty if valid).</summary>
        public List<string> Validate() {
            var errors = new List<string>();
            CheckUnit(SolidMatchThreshold, nameof(SolidMatchThreshold), errors);
            CheckUnit(PossibleMatchThreshold, nameof(PossibleMatchThreshold), errors);
            if (PossibleMatchThreshold > SolidMatchThreshold) {
                errors.Add("Possible match threshold cannot exceed solid match threshold.");
            }
            CheckUnit(BirthdateWeight, nameof(BirthdateWeight), errors);
            CheckUnit(BirthdateTransposedDayMonthScore, nameof(BirthdateTransposedDayMonthScore), errors);
            CheckUnit(BirthdateTransposedDayDigitsScore, nameof(BirthdateTransposedDayDigitsScore), errors);
            CheckUnit(BirthdateTransposedYearDigitsScore, nameof(BirthdateTransposedYearDigitsScore), errors);
            CheckUnit(BirthdateOffByOneScore, nameof(BirthdateOffByOneScore), errors);
            CheckUnit(MismatchedNameTypePenalty, nameof(MismatchedNameTypePenalty), errors);
            CheckUnit(MismatchedPositionPenalty, nameof(MismatchedPositionPenalty), errors);
            CheckUnit(MismatchedFirstNamePenalty, nameof(MismatchedFirstNamePenalty), errors);
            CheckUnit(MismatchedWordPenalty, nameof(MismatchedWordPenalty), errors);
            CheckUnit(MinWordMatchSimilarity, nameof(MinWordMatchSimilarity), errors);
            CheckUnit(InitialWeight, nameof(InitialWeight), errors);
            CheckUnit(SpacedFusedPenalty, nameof(SpacedFusedPenalty), errors);
            CheckUnit(SimplifiedNamePenalty, nameof(SimplifiedNamePenalty), errors);
            CheckUnit(NameGroupPenalty, nameof(NameGroupPenalty), errors);
            CheckUnit(BigramPenalty, nameof(BigramPenalty), errors);
            CheckUnit(SortedBigramPenalty, nameof(SortedBigramPenalty), errors);
            CheckUnit(EditexPenalty, nameof(EditexPenalty), errors);
            CheckUnit(DamerauPenalty, nameof(DamerauPenalty), errors);
            CheckUnit(JaroWinklerPenalty, nameof(JaroWinklerPenalty), errors);
            CheckUnit(AmphonePenalty, nameof(AmphonePenalty), errors);
            CheckUnit(DoubleMetaphonePenalty, nameof(DoubleMetaphonePenalty), errors);
            CheckUnit(ShortKey1Penalty, nameof(ShortKey1Penalty), errors);
            CheckUnit(ShortKey2Penalty, nameof(ShortKey2Penalty), errors);
            CheckUnit(ShortKey3Penalty, nameof(ShortKey3Penalty), errors);
            CheckUnit(PhoneticBlockingMinDamerau, nameof(PhoneticBlockingMinDamerau), errors);
            if (RareWordMaxFrequency is < 0 or > 1_000_000) {
                errors.Add("Rare-word max frequency must be between 0 and 1,000,000.");
            }
            if (MaxNameCandidates is < 1 or > 50_000) {
                errors.Add("Max name candidates must be between 1 and 50,000.");
            }
            return errors;
        }

        /// <summary>Throws <see cref="ArgumentException"/> if any parameter is out of range.</summary>
        public void EnsureValid() {
            List<string> errors = Validate();
            if (errors.Count > 0) {
                throw new ArgumentException(string.Join(" ", errors));
            }
        }

        private static void CheckUnit(double value, string name, List<string> errors) {
            if (double.IsNaN(value) || value < 0.0 || value > 1.0) {
                errors.Add($"{name} must be between 0.0 and 1.0.");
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

