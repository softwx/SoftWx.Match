// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match {
    /// <summary>Status text about data files, shared by both apps' view models.</summary>
    internal static class DataNotes {
        /// <summary>Explains why no word counts were loaded from <paramref name="path"/>.</summary>
        /// <param name="path">The file that was tried, or empty if no default copy was found.</param>
        /// <returns>The note.</returns>
        public static string MissingCounts(string path) => path.Length == 0
            ? $"No word counts were found: {DefaultFiles.FileName} names none, and there is no {DataFolder.Name}/{WordCounts.DefaultFileName} in the app's folder or any folder above it."
            : $"The word counts file {path} does not exist.";

        /// <summary>The status after loading, such as
        /// <c>Loaded 182 groupings and 195,209 words (C:\Tools\Data\USCENSUSnamewordcounts.csv).</c></summary>
        /// <param name="groupings">The groupings part, such as <c>182 groupings</c> or <c>no groupings</c>.</param>
        /// <param name="counts">The word counts loaded (possibly <see cref="WordCounts.Empty"/>).</param>
        /// <returns>The status text.</returns>
        public static string Loaded(string groupings, WordCounts counts) =>
            $"Loaded {groupings} and {counts.WordCount:N0} words" + (counts.IsLoaded ? $" ({counts.FilePath})." : ".");
    }
}
