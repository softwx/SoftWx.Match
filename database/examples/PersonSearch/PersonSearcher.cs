// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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

