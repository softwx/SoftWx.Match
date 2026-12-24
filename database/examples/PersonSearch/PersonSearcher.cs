// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Searches a person-matching database for the people who best match a name, a birthdate, or
    /// both.</summary>
    /// <remarks>
    /// <para>A search runs in two stages: <see cref="CandidateBlocker"/> quickly finds the people worth comparing,
    /// and <see cref="CandidateScorer"/> scores each of them and sorts them best first. Call those directly to change
    /// one stage, or use <see cref="NameScorer"/>, <see cref="WordSimilarityScorer"/>, and
    /// <see cref="BirthdateVariants"/> to build a different search.</para>
    /// <para>Nothing here depends on the kind of database. Open one with <see cref="Sqlite.SqliteSearchDatabase"/>, or
    /// write your own <see cref="ISearchDatabase"/>.</para>
    /// </remarks>
    public static class PersonSearcher {
        /// <summary>Finds and scores the people who match a search, best first.</summary>
        /// <param name="database">The open database to search.</param>
        /// <param name="query">The name, birthdate, or both to search for.</param>
        /// <param name="parameters">The search settings.</param>
        /// <param name="output">What to return beyond the Solid and Possible candidates and their scores.</param>
        /// <returns>The scored candidates, best first, with the Stage 1 result and timing.</returns>
        /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="parameters"/> are not valid.</exception>
        public static ScoredSearchResult Search(
            ISearchDatabase database,
            SearchQuery query,
            SearchParameters parameters,
            SearchOutput output = SearchOutput.MatchesOnly) {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(parameters);
            BlockingResult blocked = CandidateBlocker.Block(database, query, parameters);
            return CandidateScorer.Score(database, query, blocked, parameters, output);
        }
    }
}
