// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    // Formats search results for the candidate list and its tooltips.
    internal static class DisplayText {
        public static string Birthdate(DateOnly? date) =>
            date?.ToString(SearchConstants.IsoDateFormat, CultureInfo.InvariantCulture) ?? "";

        // "+1 alt" when the person has other names.
        public static string AlternateNames(CandidatePerson person) =>
            person.AllNames.Count > 1 ? $"+{person.AllNames.Count - 1} alt" : "";

        public static string BirthdateMatch(BirthdateVariant variant) => variant.Kind switch {
            BirthdateMatchKind.Exact => "Exact DOB",
            BirthdateMatchKind.TransposedDayMonth => "DOB Day/Month swap",
            BirthdateMatchKind.TransposedDayDigits => "DOB Day digits swap",
            BirthdateMatchKind.TransposedYearDigits => "DOB Year digits swap",
            BirthdateMatchKind.DayOffByOne => "DOB Day ±1",
            BirthdateMatchKind.MonthOffByOne => "DOB Month ±1",
            BirthdateMatchKind.YearOffByOne => "DOB Year ±1",
            BirthdateMatchKind.YearOffByTen => "DOB Year ±10",
            BirthdateMatchKind.CenturyOff => "DOB Century −100",
            _ => variant.Kind.ToString()
        };

        // How Stage 1 found the candidate, such as "DOB Day ±1 + Name overlap" or "Name (2 words)".
        public static string BlockedBy(CandidatePerson person) {
            string? dobPart = person.BirthdateMatch is { } variant ? BirthdateMatch(variant) : null;
            string? namePart = null;
            if ((person.Sources & BlockingSources.Name) != 0) {
                namePart = person.UsedRareWordRescue
                    ? "Name (rare word)"
                    : person.MatchedNameSlots switch {
                        0 => "Name overlap",
                        1 => "Name (1 word)",
                        int count => $"Name ({count} words)"
                    };
            }
            return (dobPart, namePart) switch {
                (not null, not null) => $"{dobPart} + {namePart}",
                (not null, null) => dobPart,
                (null, not null) => namePart,
                _ => ""
            };
        }

        // Short name of the method that matched a word pair, such as "Nickname" or "Damerau".
        public static string MethodLabel(WordAlignmentDetail match) => match.Method switch {
            WordMatchMethod.Exact => match.IsSpacedFused ? "Fused" : "Exact",
            WordMatchMethod.Initial => "Initial",
            WordMatchMethod.SimplifiedName => match.IsSpacedFused ? "Fused+Simp" : "Simplified",
            WordMatchMethod.NameGroup => string.IsNullOrEmpty(match.GroupReason) ? "Group" : match.GroupReason,
            WordMatchMethod.None => "None",
            _ => match.Method.ToString()
        };

        // One word pair, such as "smith=smith" or "bill≈william (Nickname 0.85 [1st])".
        public static string WordMatch(WordAlignmentDetail match) {
            bool swappedType = match.QueryNameType != match.CandidateNameType;
            string alignTag = (swappedType, match.UsedFirstNamePenalty, match.UsedPositionPenalty) switch {
                (true, true, _) => " [G↔F, 1st]",
                (true, false, true) => " [G↔F, pos]",
                (true, false, false) => " [G↔F]",
                (false, true, _) => " [1st]",
                (false, false, true) => " [pos]",
                _ => ""
            };
            if (match.Method == WordMatchMethod.Exact && !match.IsSpacedFused && alignTag.Length == 0) {
                return $"{match.QueryWord}={match.CandidateWord}";
            }
            return string.Create(CultureInfo.InvariantCulture,
                $"{match.QueryWord}≈{match.CandidateWord} ({MethodLabel(match)} {match.AlignedSimilarity:0.00}{alignTag})");
        }

        // One line for the Match Details column. heldBackByGivenName means the score is high enough for Solid, but an
        // initial standing in for the given name kept the match Possible.
        public static string MatchSummary(ScoredCandidate scored, bool heldBackByGivenName) {
            var parts = new List<string>(7);
            if (heldBackByGivenName) parts.Add("Insufficient given name");
            if (scored.Candidate.BirthdateMatch is { } dobMatch) {
                parts.Add(BirthdateMatch(dobMatch));
            } else if (scored.BirthdateScore.HasValue) {
                parts.Add("DOB mismatch");
            }
            if (scored.BestNameComparison?.Details is { } details) {
                foreach (WordAlignmentDetail m in details.Matches) {
                    parts.Add(WordMatch(m));
                }
                if (details.UnmatchedQueryWords.Count > 0) {
                    parts.Add($"-{string.Join(", -", details.UnmatchedQueryWords)}");
                }
                if (details.UnmatchedCandidateWords.Count > 0) {
                    parts.Add($"+{string.Join(", +", details.UnmatchedCandidateWords)}");
                }
            }
            return string.Join(" · ", parts);
        }

        // One penalty for the tooltip's name line, or nothing when there is none.
        private static string Penalty(string label, double amount) =>
            amount > 0.0 ? string.Create(CultureInfo.InvariantCulture, $", {label} −{amount:0.000}") : "";

        // How the composite score was computed, such as "(1.000 × 0.60) + (0.927 × 0.40) + 0.015", or null when it is simply
        // the birthdate score or the name score.
        private static string? Calculation(ScoredCandidate scored, SearchParameters parameters) {
            string? scores = (scored.BirthdateScore, scored.NameScore) switch {
                (double birthdate, double name) => string.Create(CultureInfo.InvariantCulture,
                    $"({birthdate:0.000} × {parameters.BirthdateWeight:0.00##}) + ({name:0.000} × {parameters.NameWeight:0.00##})"),
                (null, double name) when scored.RarityAdjustment != 0.0 => name.ToString("0.000", CultureInfo.InvariantCulture),
                _ => null
            };
            return scores == null || scored.RarityAdjustment == 0.0
                ? scores
                : $"{scores} {Signed(scored.RarityAdjustment, " ")}";
        }

        // A number with its sign, such as "+0.015". A format string with a plus sign would show a tiny negative number as "-+0.000".
        private static string Signed(double value, string afterSign = "") =>
            string.Create(CultureInfo.InvariantCulture, $"{(value < 0.0 ? '−' : '+')}{afterSign}{Math.Abs(value):0.000}");

        // The tooltip's lines for how rare or common the matched words are, first in total and then for each word pair. Says so
        // when the composite score was changed by less than the total.
        private static IEnumerable<string> RarityAdjustment(ScoredCandidate scored) {
            var parts = new List<string>();
            double total = 0.0;
            foreach (WordAlignmentDetail m in scored.BestNameComparison?.Details?.Matches ?? []) {
                if (m.RarityAdjustment == 0.0) continue;
                total += m.RarityAdjustment;
                string words = m.QueryWord == m.CandidateWord ? m.QueryWord : $"{m.QueryWord}≈{m.CandidateWord}";
                parts.Add($"{words} {Signed(m.RarityAdjustment)}");
            }
            string totalText = Signed(total);
            string usedText = Signed(scored.RarityAdjustment);
            yield return $"Rarity adjustment: {totalText}{(usedText == totalText ? "" : $" (limited to {usedText})")}";
            yield return $"  • {string.Join(", ", parts)}";
        }

        // The multi-line breakdown shown in a row's tooltip.
        public static string MatchTooltip(ScoredCandidate scored, SearchParameters parameters) {
            var lines = new List<string>(8) {
                string.Create(CultureInfo.InvariantCulture, $"Composite: {scored.CompositeScore:0.000} ({scored.Tier})")
            };
            if (Calculation(scored, parameters) is { } calculation) lines.Add($"  {calculation}");
            if (scored.BirthdateScore.HasValue) {
                string dobDetail = scored.Candidate.BirthdateMatch is { } variant ? BirthdateMatch(variant) : "No match";
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"Birthdate: {scored.BirthdateScore.Value:0.000} ({dobDetail})"));
            }
            if (scored.BestNameComparison is { } name) {
                lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Name: {name.Score:0.000} (matched {name.MatchedScore:0.00} / denom {name.Denominator:0.00}{Penalty("mismatched", name.MismatchedPenalty)}{Penalty("unmatched", name.UnmatchedPenalty)})"));
                if (name.GivenNameUnconfirmed) {
                    lines.Add("  • Insufficient given name: only an initial matches a full given name, so Possible at best");
                }
                if (name.Details is { } details) {
                    foreach (WordAlignmentDetail m in details.Matches) {
                        lines.Add(string.Create(CultureInfo.InvariantCulture, $"  • {WordMatch(m)} [wt {m.EffectiveWeight:0.00}]"));
                    }
                    if (details.UnmatchedQueryWords.Count > 0) {
                        lines.Add($"  • Unmatched query: {string.Join(", ", details.UnmatchedQueryWords)}");
                    }
                    if (details.UnmatchedCandidateWords.Count > 0) {
                        lines.Add($"  • Extra candidate: {string.Join(", ", details.UnmatchedCandidateWords)}");
                    }
                }
            }
            if (scored.RarityAdjustment != 0.0) lines.AddRange(RarityAdjustment(scored));
            string blockedBy = BlockedBy(scored.Candidate);
            if (!string.IsNullOrEmpty(blockedBy)) {
                lines.Add($"Found by: {blockedBy}");
            }
            return string.Join(Environment.NewLine, lines);
        }
    }
}
