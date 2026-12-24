// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.IO;

namespace SoftWx.Match {
    /// <summary>Finds the tools' shared <c>Data</c> folder (at the root of the repository), which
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
