// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
        // reasons, other than the word itself.
        List<(string Word, string Reason)> GetGroupVariants(
            string simplified, string word, IReadOnlyCollection<string> groupReasons, int limit);
    }

    // Row counts shown in the status bar after a database opens.
    internal sealed record DatabaseSummary(long PersonCount, long PersonNameCount, long NameWordCount, long ReviewedGroupCount);

    // A person picked for a random search.
    internal readonly record struct RandomPerson(int PersonId, DateOnly Birthdate, string GivenNames, string FamilyNames);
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

