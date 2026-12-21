// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Which blocking strategy was executed for a search.</summary>
    public enum BlockingMode {
        /// <summary>No search could run (empty or particle/initial-only query without birthdate).</summary>
        None,
        /// <summary>Blocked by birthdate (with ≥ 1 name-word overlap whenever a name is also supplied).</summary>
        Birthdate,
        /// <summary>Blocked strictly by name because no birthdate was supplied.</summary>
        NameOnly
    }

    /// <summary>Which blocker(s) retrieved a given candidate.</summary>
    [Flags]
    public enum BlockingSources {
        /// <summary>None.</summary>
        None = 0,
        /// <summary>Retrieved by birthdate blocking.</summary>
        Birthdate = 1,
        /// <summary>Retrieved by name blocking.</summary>
        Name = 2,
        /// <summary>Retrieved by both birthdate and name blocking.</summary>
        Both = Birthdate | Name
    }

    /// <summary>Bitflags of name-blocking channels that matched a candidate.</summary>
    [Flags]
    public enum NameBlockingChannels {
        /// <summary>No name channel matched.</summary>
        None = 0,
        /// <summary>Matched via exact <c>NameWord.Word</c>.</summary>
        Exact = 1,
        /// <summary>Matched via <c>NameWord.Simplified</c>.</summary>
        Simplified = 2,
        /// <summary>Matched via reviewed <c>SimplifiedNameGroup</c>.</summary>
        Group = 4,
        /// <summary>Matched via <c>NameWord.PhoneticCode</c> passing the Damerau filter.</summary>
        Phonetic = 8,
        /// <summary>Matched via a split-word adjacent pair or fused adjacent pair.</summary>
        SpacedFused = 16
    }

    /// <summary>User-supplied search criteria.</summary>
    /// <param name="GivenNames">Raw given name(s) text (may be empty).</param>
    /// <param name="FamilyNames">Raw family name(s) text (may be empty).</param>
    /// <param name="Birthdate">Optional birthdate.</param>
    public sealed record SearchQuery(string GivenNames, string FamilyNames, DateOnly? Birthdate);

    /// <summary>One <c>PersonName</c> row belonging to a retrieved candidate person.</summary>
    public sealed record CandidateName(
        int PersonNameId,
        string GivenNames,
        string FamilyNames,
        string StandardizedGivenNames,
        string StandardizedFamilyNames,
        double TotalWeight);

    /// <summary>One candidate <c>Person</c> returned by Stage-1 blocking, carrying its best/primary name and any alternate names.</summary>
    public sealed record CandidatePerson(
        int PersonId,
        DateOnly? Birthdate,
        CandidateName PrimaryName,
        IReadOnlyList<CandidateName> AllNames,
        BlockingSources Sources,
        BirthdateVariant? BirthdateMatch,
        int MatchedNameSlots,
        NameBlockingChannels MatchedChannels,
        bool UsedRareWordRescue,
        double BlockingPriority) {
        /// <summary>Formatted birthdate text (<c>yyyy-MM-dd</c>) or empty when null.</summary>
        public string BirthdateText => Birthdate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

        /// <summary>Short indicator when the person has alternate names (e.g., <c>+1 alt</c>).</summary>
        public string AlternateNamesText => AllNames.Count > 1 ? $"+{AllNames.Count - 1} alt" : "";

        /// <summary>Human-readable summary of how Stage-1 blocking found this candidate.</summary>
        public string BlockedBySummary {
            get {
                string? dobPart = BirthdateMatch?.DisplayLabel;
                string? namePart = null;
                if ((Sources & BlockingSources.Name) != 0) {
                    var channels = new List<string>(5);
                    if ((MatchedChannels & NameBlockingChannels.Exact) != 0) channels.Add("Exact");
                    if ((MatchedChannels & NameBlockingChannels.Simplified) != 0) channels.Add("Simplified");
                    if ((MatchedChannels & NameBlockingChannels.Group) != 0) channels.Add("Group");
                    if ((MatchedChannels & NameBlockingChannels.Phonetic) != 0) channels.Add("Phonetic");
                    if ((MatchedChannels & NameBlockingChannels.SpacedFused) != 0) channels.Add("Spaced/Fused");
                    string detail = channels.Count > 0 ? string.Join(", ", channels) : "Word";
                    namePart = UsedRareWordRescue
                        ? $"Name (rare: {detail})"
                        : (MatchedNameSlots > 0 ? $"Name ({MatchedNameSlots}w: {detail})" : $"Name overlap");
                }
                return (dobPart, namePart) switch {
                    (not null, not null) => $"{dobPart} + {namePart}",
                    (not null, null) => dobPart,
                    (null, not null) => namePart,
                    _ => ""
                };
            }
        }
    }

    /// <summary>Metadata summary of an opened person-matching SQLite database.</summary>
    public sealed record DatabaseSummary(
        string DatabasePath,
        long PersonCount,
        long PersonNameCount,
        long NameWordCount,
        long ReviewedGroupCount);

    /// <summary>Output of Stage-1 candidate blocking, including timing and diagnostic counters.</summary>
    public sealed record BlockingResult(
        IReadOnlyList<CandidatePerson> Candidates,
        BlockingMode Mode,
        TimeSpan Elapsed,
        int TotalBeforeCap,
        bool Truncated,
        int BirthdateVariantCount,
        int ExpandedWordCount,
        int FilteredPhoneticWordCount,
        string StandardizedGiven,
        string StandardizedFamily,
        string? Notice = null);

    /// <summary>Composite-score tier classifying a scored candidate against <see cref="SearchParameters"/> thresholds.</summary>
    public enum MatchTier {
        /// <summary>Composite score meets or exceeds <see cref="SearchParameters.SolidMatchThreshold"/>.</summary>
        Solid = 0,
        /// <summary>Composite score meets or exceeds <see cref="SearchParameters.PossibleMatchThreshold"/> (below Solid).</summary>
        Possible = 1,
        /// <summary>Composite score falls below <see cref="SearchParameters.PossibleMatchThreshold"/>.</summary>
        NoMatch = 2
    }

    /// <summary>Word-level comparison method that produced the winning similarity for a matched word pair.</summary>
    public enum WordMatchMethod {
        /// <summary>Words did not meet <see cref="SearchParameters.MinWordMatchSimilarity"/>.</summary>
        None = 0,
        /// <summary>Exact standardized word match.</summary>
        Exact = 1,
        /// <summary>Single-letter initial matching the first letter of a full word.</summary>
        Initial = 2,
        /// <summary>Same <c>Transform.SimplifiedWord</c> key.</summary>
        SimplifiedName = 3,
        /// <summary>Linked by a reviewed <c>SimplifiedNameGroup</c> edge (1-hop or 2-hop).</summary>
        NameGroup = 4,
        /// <summary>Standard Sørensen-Dice bigram similarity.</summary>
        Bigram = 5,
        /// <summary>Sorted-pair Sørensen-Dice bigram similarity.</summary>
        SortedBigram = 6,
        /// <summary>Editex phonetic edit similarity.</summary>
        Editex = 7,
        /// <summary>Damerau-Levenshtein (OSA) similarity.</summary>
        Damerau = 8,
        /// <summary>Jaro-Winkler similarity.</summary>
        JaroWinkler = 9,
        /// <summary>Matching <c>Amphone</c> phonetic code.</summary>
        Amphone = 10,
        /// <summary>Matching <c>DoubleMetaphone</c> code.</summary>
        DoubleMetaphone = 11
    }

    /// <summary>One aligned query-to-candidate word match inside a scored <see cref="CandidateName"/>.</summary>
    public sealed record WordAlignmentDetail(
        string QueryWord,
        int QueryNameType,
        int QueryPosition,
        string CandidateWord,
        int CandidateNameType,
        int CandidatePosition,
        double BaseSimilarity,
        double AlignedSimilarity,
        double EffectiveWeight,
        WordMatchMethod Method,
        string? GroupReason,
        bool IsSpacedFused,
        bool UsedFirstNamePenalty = false,
        bool UsedPositionPenalty = false) {
        /// <summary>Short display label for the winning method (e.g., <c>Exact</c>, <c>Nickname</c>, <c>Damerau</c>).</summary>
        public string MethodLabel => Method switch {
            WordMatchMethod.Exact => IsSpacedFused ? "Fused" : "Exact",
            WordMatchMethod.Initial => "Initial",
            WordMatchMethod.SimplifiedName => IsSpacedFused ? "Fused+Simp" : "Simplified",
            WordMatchMethod.NameGroup => string.IsNullOrEmpty(GroupReason) ? "Group" : GroupReason,
            WordMatchMethod.Bigram => "Bigram",
            WordMatchMethod.SortedBigram => "SortedBigram",
            WordMatchMethod.Editex => "Editex",
            WordMatchMethod.Damerau => "Damerau",
            WordMatchMethod.JaroWinkler => "JaroWinkler",
            WordMatchMethod.Amphone => "Amphone",
            WordMatchMethod.DoubleMetaphone => "DoubleMetaphone",
            _ => "None"
        };

        /// <summary>Compact inline token description (e.g., <c>smith=smith</c> or <c>bill≈william (Nickname 0.95)</c>).</summary>
        public string CompactText {
            get {
                bool swappedType = QueryNameType != CandidateNameType;
                string alignTag = (swappedType, UsedFirstNamePenalty, UsedPositionPenalty) switch {
                    (true, true, _) => " [G↔F, 1st]",
                    (true, false, true) => " [G↔F, pos]",
                    (true, false, false) => " [G↔F]",
                    (false, true, _) => " [1st]",
                    (false, false, true) => " [pos]",
                    _ => ""
                };
                if (Method == WordMatchMethod.Exact && !IsSpacedFused && alignTag.Length == 0) {
                    return $"{QueryWord}={CandidateWord}";
                }
                return $"{QueryWord}≈{CandidateWord} ({MethodLabel} {AlignedSimilarity.ToString("0.00", CultureInfo.InvariantCulture)}{alignTag})";
            }
        }
    }

    /// <summary>Detailed name-scoring breakdown for a single <see cref="CandidateName"/>.</summary>
    public sealed record ScoredNameResult(
        CandidateName Name,
        double NameScore,
        double MatchedScore,
        double Denominator,
        double ConflictWeight,
        IReadOnlyList<WordAlignmentDetail> Matches,
        IReadOnlyList<string> UnmatchedQueryWords,
        IReadOnlyList<string> UnmatchedCandidateWords);

    /// <summary>One candidate <c>Person</c> after Stage-2 scoring and tier classification.</summary>
    public sealed record ScoredCandidate(
        CandidatePerson Candidate,
        ScoredNameResult? BestName,
        double? BirthdateScore,
        double? NameScore,
        double CompositeScore,
        MatchTier Tier) {
        /// <summary>Winning display name (highest-scoring <c>PersonName</c> when name scoring ran, else Stage-1 primary).</summary>
        public CandidateName DisplayName => BestName?.Name ?? Candidate.PrimaryName;

        /// <summary>Compact one-line summary shown in the <c>Match Details</c> column.</summary>
        public string MatchSummary {
            get {
                var parts = new List<string>(6);
                if (Candidate.BirthdateMatch is { } dobMatch) {
                    parts.Add(dobMatch.DisplayLabel);
                } else if (BirthdateScore.HasValue) {
                    parts.Add("DOB mismatch");
                }
                if (BestName != null) {
                    foreach (WordAlignmentDetail m in BestName.Matches) {
                        parts.Add(m.CompactText);
                    }
                    if (BestName.UnmatchedQueryWords.Count > 0) {
                        parts.Add($"-{string.Join(", -", BestName.UnmatchedQueryWords)}");
                    }
                    if (BestName.UnmatchedCandidateWords.Count > 0) {
                        parts.Add($"+{string.Join(", +", BestName.UnmatchedCandidateWords)}");
                    }
                }
                return string.Join(" · ", parts);
            }
        }

        /// <summary>Multi-line breakdown shown in the row tooltip.</summary>
        public string MatchTooltip {
            get {
                var lines = new List<string>(8) {
                    $"Composite: {CompositeScore.ToString("0.000", CultureInfo.InvariantCulture)} ({Tier})"
                };
                if (BirthdateScore.HasValue) {
                    string dobDetail = Candidate.BirthdateMatch?.DisplayLabel ?? "No match";
                    lines.Add($"Birthdate: {BirthdateScore.Value.ToString("0.000", CultureInfo.InvariantCulture)} ({dobDetail})");
                }
                if (BestName != null) {
                    lines.Add($"Name: {BestName.NameScore.ToString("0.000", CultureInfo.InvariantCulture)} (matched {BestName.MatchedScore.ToString("0.00", CultureInfo.InvariantCulture)} / denom {BestName.Denominator.ToString("0.00", CultureInfo.InvariantCulture)}, conflict wt {BestName.ConflictWeight.ToString("0.00", CultureInfo.InvariantCulture)})");
                    foreach (WordAlignmentDetail m in BestName.Matches) {
                        lines.Add($"  • {m.CompactText} [wt {m.EffectiveWeight.ToString("0.00", CultureInfo.InvariantCulture)}]");
                    }
                    if (BestName.UnmatchedQueryWords.Count > 0) {
                        lines.Add($"  • Unmatched query: {string.Join(", ", BestName.UnmatchedQueryWords)}");
                    }
                    if (BestName.UnmatchedCandidateWords.Count > 0) {
                        lines.Add($"  • Extra candidate: {string.Join(", ", BestName.UnmatchedCandidateWords)}");
                    }
                }
                if (!string.IsNullOrEmpty(Candidate.BlockedBySummary)) {
                    lines.Add($"Blocked by: {Candidate.BlockedBySummary}");
                }
                return string.Join(Environment.NewLine, lines);
            }
        }
    }

    /// <summary>Complete output of Stage-1 blocking plus Stage-2 scoring, sorted by composite score descending.</summary>
    public sealed record ScoredSearchResult(
        BlockingResult Blocking,
        IReadOnlyList<ScoredCandidate> Candidates,
        TimeSpan ScoringElapsed,
        int SolidCount,
        int PossibleCount,
        int NoMatchCount) {
        /// <summary>Combined Stage-1 blocking + Stage-2 scoring wall time.</summary>
        public TimeSpan TotalElapsed => Blocking.Elapsed + ScoringElapsed;
    }

    /// <summary>A randomly selected database person with intentional mangling applied for ad-hoc testing.</summary>
    public sealed record RandomSearchSample(
        int SourcePersonId,
        string OriginalGivenNames,
        string OriginalFamilyNames,
        DateOnly? OriginalBirthdate,
        SearchQuery MangledQuery,
        IReadOnlyList<string> AppliedManglings) {
        /// <summary>Concise one-line description of the source person and manglings applied.</summary>
        public string Description {
            get {
                string dob = OriginalBirthdate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "no DOB";
                string mangles = AppliedManglings.Count > 0 ? string.Join(", ", AppliedManglings) : "none";
                return $"Random from #{SourcePersonId} ('{OriginalGivenNames} | {OriginalFamilyNames}', {dob}) — {mangles}";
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

