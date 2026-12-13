// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
