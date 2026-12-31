// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Finds the people worth scoring for a search (Stage 1), by birthdate if the search has one and otherwise by
    /// name.</summary>
    public static class CandidateBlocker {
        /// <summary>Determines which blocking mode applies: <see cref="BlockingMode.Birthdate"/> whenever a birthdate
        /// is provided, <see cref="BlockingMode.NameOnly"/> when searching by name alone, or <see cref="BlockingMode.None"/>
        /// when both are blank.</summary>
        public static BlockingMode SelectBlockingMode(SearchQuery query) {
            ArgumentNullException.ThrowIfNull(query);
            bool hasName = PersonNameDatabase.Standardize(query.GivenNames ?? "").Length > 0
                || PersonNameDatabase.Standardize(query.FamilyNames ?? "").Length > 0;
            return SelectBlockingMode(query.Birthdate.HasValue, hasName);
        }

        private static BlockingMode SelectBlockingMode(bool hasBirthdate, bool hasName) =>
            hasBirthdate ? BlockingMode.Birthdate
            : hasName ? BlockingMode.NameOnly
            : BlockingMode.None;

        /// <summary>Finds the candidate people for a search (Stage 1).</summary>
        /// <remarks>
        /// <para>With a birthdate, finds everyone born on that date or one of its likely typo forms (see
        /// <see cref="BirthdateVariants"/>). When a name was entered, people born on a typo form are kept only if a
        /// word of their name is the same as one in the query, or related to it by simplified key, name group, or phonetic
        /// code. Everyone born on the exact date is kept, because their name can be badly misspelled and still score high
        /// enough to be a possible match.</para>
        /// <para>With only a name, finds people whose names match at least two of the query's words, or one word that
        /// is rare enough, through exact words, simplified keys, reviewed name groups, phonetic codes, and spaced/fused
        /// forms as the parameters allow, keeping at most <see cref="SearchParameters.MaxNameCandidates"/> people.</para>
        /// </remarks>
        /// <param name="database">The database to search.</param>
        /// <param name="query">The search.</param>
        /// <param name="parameters">The blocking settings.</param>
        /// <returns>The candidates, with the mode used and timing.</returns>
        /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="parameters"/> are not valid.</exception>
        public static BlockingResult Block(ISearchDatabase database, SearchQuery query, SearchParameters parameters) {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(parameters);
            parameters.EnsureValid();

            var watch = Stopwatch.StartNew();
            string stdGiven = PersonNameDatabase.Standardize(query.GivenNames ?? "");
            string stdFamily = PersonNameDatabase.Standardize(query.FamilyNames ?? "");
            bool hasName = stdGiven.Length > 0 || stdFamily.Length > 0;
            BlockingMode mode = SelectBlockingMode(query.Birthdate.HasValue, hasName);

            if (mode == BlockingMode.None) {
                watch.Stop();
                return new BlockingResult([], BlockingMode.None, watch.Elapsed, false, 0, 0, 0, stdGiven, stdFamily,
                    "Enter a name, a birthdate, or both to search.");
            }

            if (mode == BlockingMode.Birthdate) {
                IReadOnlyList<BirthdateVariant> variants = BirthdateVariants.GetVariants(query.Birthdate!.Value, parameters);
                HashSet<int>? nameWordIds = hasName
                    ? BirthdateBlocker.FindSharedNameWords(database, stdGiven, stdFamily, parameters)
                    : null;
                List<CandidatePerson> dobCandidates = BirthdateBlocker.FindPeople(database, query.Birthdate.Value, variants, nameWordIds);
                watch.Stop();
                return new BlockingResult(
                    dobCandidates,
                    mode,
                    watch.Elapsed,
                    Truncated: false,
                    variants.Count,
                    ExpandedWordCount: nameWordIds?.Count ?? 0,
                    FilteredPhoneticWordCount: 0,
                    stdGiven,
                    stdFamily);
            }

            NameBlockOutput nameOutput = NameBlocker.FindPeople(database, stdGiven, stdFamily, parameters);
            watch.Stop();
            return new BlockingResult(
                nameOutput.Candidates,
                mode,
                watch.Elapsed,
                nameOutput.Truncated,
                BirthdateVariantCount: 0,
                nameOutput.ExpandedWordCount,
                nameOutput.FilteredPhoneticWordCount,
                stdGiven,
                stdFamily,
                nameOutput.Notice);
        }
    }
}
