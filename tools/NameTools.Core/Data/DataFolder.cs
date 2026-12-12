// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;

namespace SoftWx.Match {
    /// <summary>Finds the tools' shared <c>Data</c> folder (<c>tools/Data</c> in the repository), which
    /// holds the word counts, the groupings and the adjustments. The apps copy none of these files
    /// into their build folders: they search upward from the app's folder instead, so every build of
    /// both apps (bin folders and publish folders alike) uses the same files.</summary>
    public static class DataFolder {
        /// <summary>The data folder's name.</summary>
        public const string Name = "Data";

        /// <summary>Finds the nearest <c>Data</c> folder, at or above <paramref name="startFolder"/>,
        /// that holds any of the given files.</summary>
        /// <param name="startFolder">Where to start; the app's folder if <see langword="null"/>.</param>
        /// <param name="fileNames">The files to look for.</param>
        /// <returns>The folder's path, or <see langword="null"/> if there is none.</returns>
        public static string? FindFolder(string? startFolder, params string[] fileNames) {
            for (var dir = new DirectoryInfo(startFolder ?? AppContext.BaseDirectory); dir != null; dir = dir.Parent) {
                string data = Path.Combine(dir.FullName, Name);
                foreach (string fileName in fileNames) {
                    if (File.Exists(Path.Combine(data, fileName))) return data;
                }
            }
            return null;
        }

        /// <summary>Finds a file in the nearest <c>Data</c> folder at or above the app's folder.</summary>
        /// <param name="fileName">The file's name, such as <c>USCENSUSnamewordcounts.csv</c>.</param>
        /// <returns>The file's path, or <see langword="null"/> if it was not found.</returns>
        public static string? Find(string fileName) =>
            FindFolder(null, fileName) is { } folder ? Path.Combine(folder, fileName) : null;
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
