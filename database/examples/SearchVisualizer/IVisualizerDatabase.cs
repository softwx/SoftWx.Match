// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    // What the app asks its database beyond searching: row counts, and random people and word variants for the Random
    // Search button. Everything that depends on the kind of database is behind this interface and ISearchDatabase.
    internal interface IVisualizerDatabase : ISearchDatabase, IDisposable {
        // Counts the rows shown in the status bar.
        DatabaseSummary GetSummary();

        // Picks a random person with a birthdate and returns them with their first name.
        // Throws InvalidOperationException if there are none.
        RandomPerson PickRandomPerson(Random random);

        // Gets the most common words with the given simplified key, other than the word itself.
        List<string> GetSpellingVariants(string simplified, string word, int limit);

        // Gets the most common words linked to the given simplified key by a reviewed name group with one of the given
        // reasons, other than the word itself. Each word is listed once, with the reason of its best link (see GetGroupLinks).
        List<(string Word, string Reason)> GetGroupVariants(
            string simplified, string word, IReadOnlyCollection<string> groupReasons, int limit);
    }

    // Row counts shown in the status bar after a database opens.
    internal sealed record DatabaseSummary(int PersonCount, long PersonNameCount, long NameWordCount, long ReviewedGroupCount);

    // A person picked for a random search.
    internal readonly record struct RandomPerson(int PersonId, DateOnly Birthdate, string GivenNames, string FamilyNames);
}
