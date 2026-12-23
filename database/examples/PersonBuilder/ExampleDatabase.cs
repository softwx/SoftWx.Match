// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SoftWx.Match.PersonBuilder.Sqlite;

namespace SoftWx.Match.PersonBuilder {
    internal static class ExampleDatabase {
        internal const string NcWordCountsFileName = "NCnamewordcounts.csv";
        internal const string NameGroupsFileName = "namegroups.csv";
        internal const string GivenNamesFileName = "givennames.txt";
        internal const string FamilyNamesFileName = "familynames.txt";

        private static readonly string[] ExpectedNameGroupsHeader = [
            "main", "simplified", "similarity", "reason", "main_example", "example", "note", "reviewed"
        ];

        /// <summary>Walks up from the application directory (and current working directory) to locate the repository root.</summary>
        public static string? TryFindRepoRoot() {
            foreach (string startDir in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory }) {
                if (string.IsNullOrEmpty(startDir)) continue;
                for (DirectoryInfo? dir = new(startDir); dir != null; dir = dir.Parent) {
                    if (File.Exists(Path.Combine(dir.FullName, "Data", NcWordCountsFileName))
                        && Directory.Exists(Path.Combine(dir.FullName, "database"))) {
                        return dir.FullName;
                    }
                }
            }
            return null;
        }

        /// <summary>Locates the <c>Data/</c> folder beside the executable first, then walks up to the repository root.</summary>
        public static string FindDataFolder() {
            string localData = Path.Combine(AppContext.BaseDirectory, "Data");
            if (File.Exists(Path.Combine(localData, NcWordCountsFileName))
                && File.Exists(Path.Combine(localData, NameGroupsFileName))) {
                return localData;
            }
            string? root = TryFindRepoRoot();
            if (root != null) {
                string data = Path.Combine(root, "Data");
                if (Directory.Exists(data)) return data;
            }
            throw new DirectoryNotFoundException("Could not locate the Data/ folder (checked next to the executable and above it).");
        }

        /// <summary>Locates the raw Wikidata name data folder (<paramref name="overrideFolder"/>, beside the executable,
        /// or <c>SoftWx.Match.Test/NameData</c> above it), failing clearly if absent.</summary>
        public static string FindNameDataFolder(string? overrideFolder = null) {
            if (!string.IsNullOrWhiteSpace(overrideFolder)) {
                string full = Path.GetFullPath(overrideFolder);
                if (HasNameDataFiles(full)) return full;
                throw new DirectoryNotFoundException($"NameData files ({GivenNamesFileName} and {FamilyNamesFileName}) were not found in '{full}'.");
            }

            foreach (string candidate in new[] {
                Path.Combine(AppContext.BaseDirectory, "Data", "NameData"),
                Path.Combine(AppContext.BaseDirectory, "NameData"),
                Path.Combine(AppContext.BaseDirectory, "Data")
            }) {
                if (HasNameDataFiles(candidate)) return candidate;
            }

            string repoRoot = TryFindRepoRoot()
                ?? throw new DirectoryNotFoundException("Could not locate NameData files (checked next to the executable and above it).");
            string folder = Path.Combine(repoRoot, "SoftWx.Match.Test", "NameData");
            if (!HasNameDataFiles(folder)) {
                throw new DirectoryNotFoundException($"NameData files ({GivenNamesFileName} and {FamilyNamesFileName}) were not found in '{folder}'.");
            }
            return folder;
        }

        private static bool HasNameDataFiles(string folder) =>
            File.Exists(Path.Combine(folder, GivenNamesFileName))
            && File.Exists(Path.Combine(folder, FamilyNamesFileName));

        /// <summary>Validates that <paramref name="dbPath"/> is safe to overwrite.</summary>
        /// <exception cref="InvalidOperationException">The path points to a protected schema folder or to an
        /// existing non-PersonBuilder file outside <c>database/examples/</c> without <paramref name="force"/>.</exception>
        public static void ValidateWritableTarget(string dbPath, bool force) {
            string fullPath = Path.GetFullPath(dbPath);
            string? repoRoot = TryFindRepoRoot();
            if (repoRoot != null) {
                string sqliteDir = Path.GetFullPath(Path.Combine(repoRoot, "database", "sqlite"));
                string sqlServerDir = Path.GetFullPath(Path.Combine(repoRoot, "database", "sqlserver"));
                if (IsInsideDirectory(fullPath, sqliteDir) || IsInsideDirectory(fullPath, sqlServerDir)) {
                    throw new InvalidOperationException(
                        $"Refusing to write to protected folder under database/sqlite or database/sqlserver: '{fullPath}'.");
                }
            }

            if (!File.Exists(fullPath) || force) return;

            if (repoRoot != null) {
                string examplesDir = Path.GetFullPath(Path.Combine(repoRoot, "database", "examples"));
                if (IsInsideDirectory(fullPath, examplesDir)) return;
            }

            if (SqliteBuilderDatabase.IsPersonBuilderDatabase(fullPath)) return;

            throw new InvalidOperationException(
                $"Refusing to overwrite existing file '{fullPath}' because it is outside database/examples/ and was not created by PersonBuilder. " +
                "Pass --force to overwrite it, or choose another --db path.");
        }

        /// <summary>Creates a new database at <paramref name="dbPath"/> and loads the name groups into it. This is the only
        /// place that says which kind of database PersonBuilder creates.</summary>
        public static (IBuilderDatabase Database, int NameGroupsLoaded) CreateFreshDatabase(string dbPath, string nameGroupsCsvPath, bool force) {
            string fullPath = Path.GetFullPath(dbPath);
            ValidateWritableTarget(fullPath, force);
            if (!File.Exists(nameGroupsCsvPath)) {
                throw new FileNotFoundException($"{NameGroupsFileName} was not found.", nameGroupsCsvPath);
            }
            // Read the name groups before replacing any existing database so a malformed CSV leaves the old file intact.
            List<NameGroupCsvRow> nameGroups = ReadNameGroups(nameGroupsCsvPath);

            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var database = SqliteBuilderDatabase.Create(fullPath);
            try {
                database.AddNameGroups(nameGroups);
                return (database, nameGroups.Count);
            } catch {
                database.Dispose();
                throw;
            }
        }

        /// <summary>Parses a single RFC-4180 CSV line into fields.</summary>
        public static List<string> ParseCsvLine(string line) {
            var fields = new List<string>(8);
            var current = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++) {
                char c = line[i];
                if (inQuotes) {
                    if (c == '"') {
                        if (i + 1 < line.Length && line[i + 1] == '"') {
                            current.Append('"');
                            i++;
                        } else {
                            inQuotes = false;
                        }
                    } else {
                        current.Append(c);
                    }
                } else if (c == ',') {
                    fields.Add(current.ToString());
                    current.Clear();
                } else if (c == '"' && current.Length == 0) {
                    inQuotes = true;
                } else {
                    current.Append(c);
                }
            }
            if (inQuotes) throw new FormatException($"Unterminated quoted field in CSV line: {line}");
            fields.Add(current.ToString());
            return fields;
        }

        // Reads and validates every row of namegroups.csv up front before any existing database file is overwritten.
        private static List<NameGroupCsvRow> ReadNameGroups(string csvPath) {
            using var reader = new StreamReader(csvPath, Encoding.UTF8);
            ValidateNameGroupsHeader(reader, csvPath);

            var rows = new List<NameGroupCsvRow>(1024);
            int lineNumber = 1;
            while (reader.ReadLine() is string line) {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line)) continue;
                List<string> fields = ParseCsvLine(line);
                if (fields.Count != ExpectedNameGroupsHeader.Length) {
                    throw new InvalidDataException($"Line {lineNumber} in '{csvPath}' has {fields.Count} columns; expected {ExpectedNameGroupsHeader.Length}.");
                }
                if (!double.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double similarity)
                    || similarity <= 0.0 || similarity > 1.0) {
                    throw new InvalidDataException($"Line {lineNumber} in '{csvPath}' has invalid similarity '{fields[2]}' (expected 0 < similarity <= 1).");
                }
                string reason = fields[3];
                if (reason is not ("Spelling" or "Nickname" or "Cultural" or "Abbreviation")) {
                    throw new InvalidDataException($"Line {lineNumber} in '{csvPath}' has unknown reason '{reason}'.");
                }
                rows.Add(new NameGroupCsvRow(fields[0], fields[1], similarity, reason, string.IsNullOrEmpty(fields[7]) ? null : fields[7]));
            }
            return rows;
        }

        private static void ValidateNameGroupsHeader(StreamReader reader, string csvPath) {
            string? headerLine = reader.ReadLine() ?? throw new InvalidDataException($"'{csvPath}' is empty.");
            List<string> header = ParseCsvLine(headerLine);
            if (header.Count != ExpectedNameGroupsHeader.Length) {
                throw new InvalidDataException($"Expected {ExpectedNameGroupsHeader.Length} columns in '{csvPath}', found {header.Count}.");
            }
            for (int i = 0; i < ExpectedNameGroupsHeader.Length; i++) {
                if (!string.Equals(header[i], ExpectedNameGroupsHeader[i], StringComparison.Ordinal)) {
                    throw new InvalidDataException(
                        $"Unexpected header column {i} in '{csvPath}': expected '{ExpectedNameGroupsHeader[i]}', found '{header[i]}'.");
                }
            }
        }

        private static bool IsInsideDirectory(string fullPath, string directoryPath) {
            string dirWithSep = directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return fullPath.StartsWith(dirWithSep, comparison);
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

