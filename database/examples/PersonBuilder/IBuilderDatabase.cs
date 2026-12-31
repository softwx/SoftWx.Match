// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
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

    /// <summary>The counts printed at the end of a build. <paramref name="AverageOthersSharingBirthdate"/> is how many other
    /// people have the same birthdate as a person, averaged over the people. An average over the birthdates would be
    /// much lower, because a few near-duplicates are alone on birthdates outside the usual range.</summary>
    internal sealed record BuilderSummary(
        long PersonCount,
        long NameCount,
        long WordCount,
        long LinkCount,
        long DistinctBirthdateCount,
        double AverageOthersSharingBirthdate,
        long TruthCount);
}
