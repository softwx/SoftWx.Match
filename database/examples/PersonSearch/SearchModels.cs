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

