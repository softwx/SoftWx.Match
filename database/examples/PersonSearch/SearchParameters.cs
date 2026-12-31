// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Editable tuning levers governing candidate blocking (Stage 1) and composite scoring (Stage 2).</summary>
    public sealed class SearchParameters {
        /// <summary>Minimum allowed value for <see cref="MaxNameCandidates"/>.</summary>
        public const int MaxNameCandidatesMin = 1;

        /// <summary>Maximum allowed value for <see cref="MaxNameCandidates"/>.</summary>
        public const int MaxNameCandidatesMax = 50_000;

        /// <summary>The <c>SimplifiedNameGroup.Reason</c> value of spelling groups.</summary>
        public const string GroupReasonSpelling = "Spelling";

        /// <summary>The <c>SimplifiedNameGroup.Reason</c> value of nickname groups.</summary>
        public const string GroupReasonNickname = "Nickname";

        /// <summary>The <c>SimplifiedNameGroup.Reason</c> value of abbreviation groups.</summary>
        public const string GroupReasonAbbreviation = "Abbreviation";

        /// <summary>The <c>SimplifiedNameGroup.Reason</c> value of cultural groups.</summary>
        public const string GroupReasonCultural = "Cultural";

        /// <summary>Minimum composite score (0..1) for a solid match.</summary>
        public double SolidMatchThreshold { get; set; } = 0.95;

        /// <summary>Minimum composite score (0..1) for a possible match.</summary>
        public double PossibleMatchThreshold { get; set; } = 0.80;

        /// <summary>Weight of the birthdate score (0..1) when a birthdate is provided; <see cref="NameWeight"/> is <c>1 - BirthdateWeight</c>.</summary>
        public double BirthdateWeight { get; set; } = 0.60;

        /// <summary>Weight of the name score when a birthdate is provided: <c>1 - BirthdateWeight</c>, rounded because in floating
        /// point 1 - 0.7 is 0.30000000000000004.</summary>
        public double NameWeight => Math.Round(1.0 - BirthdateWeight, SearchConstants.ScoreRoundingDecimals);

        /// <summary>The fewest people the database must have for matches on rare names to score a little higher, and matches
        /// on common names a little lower (see <see cref="NameRarity"/>). In a small database almost every name looks rare.
        /// 0 means always; a very large number turns it off.</summary>
        public int MinPeopleForRarity { get; set; } = 100_000;

        /// <summary>Score (0..1) when day and month are transposed (e.g., 1990-04-12 vs. 1990-12-04). Setting to 0 disables this variant.</summary>
        public double BirthdateTransposedDayMonthScore { get; set; } = 0.85;

        /// <summary>Score (0..1) when a two-digit day's digits are transposed (e.g., 12 vs. 21; no zero-padded swaps). Setting to 0 disables this variant.</summary>
        public double BirthdateTransposedDayDigitsScore { get; set; } = 0.85;

        /// <summary>Score (0..1) when the last two digits of the year are transposed (e.g., 1978 vs. 1987). Setting to 0 disables this variant.</summary>
        public double BirthdateTransposedYearDigitsScore { get; set; } = 0.85;

        /// <summary>Score (0..1) when day, month, or year is off by 1 without crossing boundaries. Setting to 0 disables off-by-1 variants.</summary>
        public double BirthdateOffByOneScore { get; set; } = 0.80;

        /// <summary>Score (0..1) when the year is off by 10 in the same century, with the same month and day (e.g., 1975 vs. 1985). Setting to 0 disables this variant.</summary>
        public double BirthdateYearOffByTenScore { get; set; } = 0.80;

        /// <summary>Score (0..1) when the search birthdate is in the future and the candidate's is 100 years earlier (e.g., 2030 vs. 1930). Setting to 0 disables this variant.</summary>
        public double BirthdateCenturyScore { get; set; } = 0.90;

        /// <summary>Penalty (0..1) reducing word match similarity when a given-name word matches a family-name word or vice versa.</summary>
        public double MismatchedNameTypePenalty { get; set; } = 0.25;

        /// <summary>Flat penalty (0..1) reducing word match similarity when matched words of the same field come in a different order in the two names. A word that is only shifted, because one before it is missing or is in the other field, has no penalty. Also applies when the given and family names are swapped; the order is then compared inside each field.</summary>
        public double MismatchedPositionPenalty { get; set; } = 0.10;

        /// <summary>Penalty (0..1) reducing word match similarity when a Given Name position-1 word matches a non-position-1 Given Name word (replaces <see cref="MismatchedPositionPenalty"/>). Also applies when the given and family names are swapped and the first word of a field matches a word that isn't first in the other field.</summary>
        public double MismatchedFirstNamePenalty { get; set; } = 0.50;

        /// <summary>Penalty (0..1) subtracted from the name score for each word or initial that conflicts with a different one in the
        /// same field. Low-weight words never conflict.</summary>
        public double MismatchedWordPenalty { get; set; } = 0.15;

        /// <summary>Penalty (0..1) for each word that is only missing from the other name, not mismatched. It is divided
        /// by the number of matched words, and low-weight words don't count.</summary>
        public double UnmatchedWordPenalty { get; set; } = 0.07;

        /// <summary>Minimum adjusted word-pair similarity (0..1) required for two words to count as a match; lower scores are treated as unmatched.</summary>
        public double MinWordMatchSimilarity { get; set; } = 0.50;

        /// <summary>Effective scoring weight (0..1) for single-character initials (defaults to 0.50, matching <c>lowweightwords.sql</c>).</summary>
        public double InitialWeight { get; set; } = 0.50;

        /// <summary>Penalty (0..1) subtracted from a word match when adjacent words were fused or split to match (e.g. <c>Mary Ann</c> ↔ <c>MaryAnn</c>).</summary>
        public double SpacedFusedPenalty { get; set; } = 0.05;

        // Word comparison settings. The defaults of the four method penalties match Data/matchadjustments.csv. The short-key
        // penalties there aren't used, because WordMatchingRules limits what short words can match instead.
        // WordSimilarityScorer.CreateDefault gives each comparer only its own settings. They are kept here, not in the
        // comparer classes, because finding candidates uses most of them too.

        /// <summary>Confidence penalty (0..1) subtracted from <c>SimplifiedWord</c> matches. When scoring,
        /// <see cref="SimplifiedNameComparer"/> also takes a little off for words that are spelled differently.</summary>
        public double SimplifiedNamePenalty { get; set; } = 0.08;

        /// <summary>Confidence penalty (0..1) subtracted from <c>SimplifiedNameGroup</c> matches. When scoring,
        /// <see cref="NameGroupComparer"/> also takes a little off for spelling links between words that are spelled
        /// differently.</summary>
        public double NameGroupPenalty { get; set; } = 0.09;

        /// <summary>Confidence penalty (0..1) subtracted from <c>DamerauOSA</c> matches.</summary>
        public double DamerauPenalty { get; set; } = 0.15;

        /// <summary>Confidence penalty (0..1) subtracted from <c>Amphone</c> matches. <see cref="AmphoneComparer"/> also takes some
        /// off for words that are spelled differently.</summary>
        public double AmphonePenalty { get; set; } = 0.22;

        /// <summary>The similarity (0..1) of an initial and a longer word that starts with it (<c>J</c> ↔ <c>John</c>). Two equal
        /// initials match exactly instead. A value below <see cref="MinWordMatchSimilarity"/> turns these matches off.</summary>
        /// <remarks>A matching initial should cost less than a missing one, so keep <see cref="InitialWeight"/> × (1 − this value)
        /// below <see cref="UnmatchedWordPenalty"/>.</remarks>
        public double InitialToNameSimilarity { get; set; } = 0.88;

        /// <summary>Whether reviewed <c>Spelling</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseSpellingGroups { get; set; } = true;

        /// <summary>Whether reviewed <c>Nickname</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseNicknameGroups { get; set; } = true;

        /// <summary>Whether reviewed <c>Abbreviation</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseAbbreviationGroups { get; set; } = true;

        /// <summary>Whether reviewed <c>Cultural</c> links in <c>SimplifiedNameGroup</c> are used.</summary>
        public bool UseCulturalGroups { get; set; } = true;

        /// <summary>Whether words that sound alike are used to find candidates, if they are similar enough to match when scored
        /// (see <see cref="MinWordMatchSimilarity"/>). Scoring compares them either way.</summary>
        public bool UseAmphoneBlocking { get; set; } = true;

        /// <summary>Whether two neighboring words can match one joined word (<c>Mary Ann</c> ↔ <c>Maryann</c>), both when finding
        /// candidates and when scoring them.</summary>
        public bool UseSpacedFusedMatching { get; set; } = true;

        /// <summary>How often a search word can appear in the database and still count as rare. A name-only search of two
        /// or more words normally needs two of them to match, but one rare word is enough. The count includes the word's
        /// other spellings and name-group links. 0 turns this off.</summary>
        public int RareWordMaxFrequency { get; set; } = 10;

        /// <summary>Maximum number of candidates returned by name blocking, from <see cref="MaxNameCandidatesMin"/> to
        /// <see cref="MaxNameCandidatesMax"/>.</summary>
        public int MaxNameCandidates { get; set; } = 1000;

        /// <summary>Creates settings with the default values.</summary>
        public static SearchParameters CreateDefault() => new();

        /// <summary>Copies the settings, so that changing one copy doesn't change the other.</summary>
        public SearchParameters Clone() => (SearchParameters)MemberwiseClone();

        // Subtracts a penalty from a similarity and rounds the result, which is never below 0.
        internal static double ApplyPenalty(double rawSimilarity, double penalty) =>
            Math.Max(0.0, Math.Round(rawSimilarity - penalty, SearchConstants.ScoreRoundingDecimals));

        /// <summary>Returns the list of enabled <c>SimplifiedNameGroup.Reason</c> values.</summary>
        public List<string> GetEnabledGroupReasons() {
            var reasons = new List<string>(4);
            if (UseSpellingGroups) reasons.Add(GroupReasonSpelling);
            if (UseNicknameGroups) reasons.Add(GroupReasonNickname);
            if (UseAbbreviationGroups) reasons.Add(GroupReasonAbbreviation);
            if (UseCulturalGroups) reasons.Add(GroupReasonCultural);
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
            if (MinPeopleForRarity < 0) errors.Add("Min people for rarity must be 0 or more.");
            CheckUnit(BirthdateTransposedDayMonthScore, nameof(BirthdateTransposedDayMonthScore), errors);
            CheckUnit(BirthdateTransposedDayDigitsScore, nameof(BirthdateTransposedDayDigitsScore), errors);
            CheckUnit(BirthdateTransposedYearDigitsScore, nameof(BirthdateTransposedYearDigitsScore), errors);
            CheckUnit(BirthdateOffByOneScore, nameof(BirthdateOffByOneScore), errors);
            CheckUnit(BirthdateYearOffByTenScore, nameof(BirthdateYearOffByTenScore), errors);
            CheckUnit(BirthdateCenturyScore, nameof(BirthdateCenturyScore), errors);
            CheckUnit(MismatchedNameTypePenalty, nameof(MismatchedNameTypePenalty), errors);
            CheckUnit(MismatchedPositionPenalty, nameof(MismatchedPositionPenalty), errors);
            CheckUnit(MismatchedFirstNamePenalty, nameof(MismatchedFirstNamePenalty), errors);
            CheckUnit(MismatchedWordPenalty, nameof(MismatchedWordPenalty), errors);
            CheckUnit(UnmatchedWordPenalty, nameof(UnmatchedWordPenalty), errors);
            CheckUnit(MinWordMatchSimilarity, nameof(MinWordMatchSimilarity), errors);
            CheckUnit(InitialWeight, nameof(InitialWeight), errors);
            CheckUnit(SpacedFusedPenalty, nameof(SpacedFusedPenalty), errors);
            CheckUnit(SimplifiedNamePenalty, nameof(SimplifiedNamePenalty), errors);
            CheckUnit(NameGroupPenalty, nameof(NameGroupPenalty), errors);
            CheckUnit(DamerauPenalty, nameof(DamerauPenalty), errors);
            CheckUnit(AmphonePenalty, nameof(AmphonePenalty), errors);
            CheckUnit(InitialToNameSimilarity, nameof(InitialToNameSimilarity), errors);
            if (RareWordMaxFrequency < 0) errors.Add("Rare-word max frequency must be 0 or more.");
            if (MaxNameCandidates is < MaxNameCandidatesMin or > MaxNameCandidatesMax) {
                errors.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Max name candidates must be between {MaxNameCandidatesMin:N0} and {MaxNameCandidatesMax:N0}."));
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
