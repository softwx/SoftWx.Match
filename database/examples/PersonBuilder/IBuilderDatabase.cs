// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>The database being built. Everything that depends on the kind of database is behind this
    /// interface.</summary>
    internal interface IBuilderDatabase : IDisposable {
        /// <summary>Adds rows to <c>SimplifiedNameGroup</c>.</summary>
        void AddNameGroups(IReadOnlyCollection<NameGroupCsvRow> rows);

        /// <summary>Adds people in one transaction, with their names and <c>PersonBuilderTruth</c> rows, then builds the
        /// standardized names, words, and links from the names.</summary>
        /// <remarks><see cref="GeneratedPerson.AnchorIndex"/> counts all the people added so far, in the order they were
        /// added, so a person must be added after their anchor.</remarks>
        void AddPeople(IReadOnlyCollection<GeneratedPerson> people);

        /// <summary>Counts how often each word is used, after all people have been added.</summary>
        void UpdateFrequencies();

        /// <summary>Counts what the database holds.</summary>
        BuilderSummary GetSummary();
    }

    /// <summary>One row of <c>namegroups.csv</c>.</summary>
    internal readonly record struct NameGroupCsvRow(string Main, string Member, double Similarity, string Reason, string? Reviewed);

    /// <summary>The row counts printed at the end of a build.</summary>
    internal sealed record BuilderSummary(
        long PersonCount,
        long NameCount,
        long WordCount,
        long LinkCount,
        long DistinctBirthdateCount,
        long TruthCount);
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

