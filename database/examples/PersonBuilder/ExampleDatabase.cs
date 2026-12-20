// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>Resolves example database paths, guards against overwriting protected files, and initializes
    /// fresh SQLite sample databases with the schema, low-weight words, name groups, and truth table.</summary>
    internal static class ExampleDatabase {
        /// <summary>SQLite PRAGMA application_id marker ("SWPB") written to generated databases.</summary>
        public const int ApplicationId = 0x53575042;

        /// <summary>Environment variable that overrides the default example database path.</summary>
        public const string EnvVarName = "SOFTWX_EXAMPLE_DB";

        private static readonly string[] ExpectedNameGroupsHeader = [
            "main", "simplified", "similarity", "reason", "main_example", "example", "note", "reviewed"
        ];

        /// <summary>Resolves the target SQLite database path from CLI argument, environment variable, or
        /// <c>people.db</c> in the executable's folder (<see cref="AppContext.BaseDirectory"/>).</summary>
        public static string ResolveDatabasePath(string? cliDbPath, string? envDbPath = null) {
            if (!string.IsNullOrWhiteSpace(cliDbPath)) return Path.GetFullPath(cliDbPath);
            string? env = envDbPath ?? Environment.GetEnvironmentVariable(EnvVarName);
            if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
            string baseDir = !string.IsNullOrEmpty(AppContext.BaseDirectory)
                ? AppContext.BaseDirectory
                : Environment.CurrentDirectory;
            return Path.GetFullPath(Path.Combine(baseDir, "people.db"));
        }

        /// <summary>Walks up from the application directory (and current working directory) to locate the repository root.</summary>
        public static string? TryFindRepoRoot() {
            foreach (string startDir in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory }) {
                if (string.IsNullOrEmpty(startDir)) continue;
                for (DirectoryInfo? dir = new(startDir); dir != null; dir = dir.Parent) {
                    if (File.Exists(Path.Combine(dir.FullName, "Data", "NCnamewordcounts.csv"))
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
            if (File.Exists(Path.Combine(localData, "NCnamewordcounts.csv"))
                && File.Exists(Path.Combine(localData, "namegroups.csv"))) {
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
                throw new DirectoryNotFoundException($"NameData files (givennames.txt and familynames.txt) were not found in '{full}'.");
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
                throw new DirectoryNotFoundException($"NameData files (givennames.txt and familynames.txt) were not found in '{folder}'.");
            }
            return folder;
        }

        private static bool HasNameDataFiles(string folder) =>
            File.Exists(Path.Combine(folder, "givennames.txt"))
            && File.Exists(Path.Combine(folder, "familynames.txt"));

        /// <summary>Validates that <paramref name="dbPath"/> is safe to overwrite.</summary>
        /// <exception cref="InvalidOperationException">The path points to a protected schema folder or to an
        /// existing non-PersonBuilder file outside <c>database/examples/</c> without <paramref name="force"/>.</exception>
        public static void ValidateWritableTarget(string dbPath, bool force) {
            string fullPath = Path.GetFullPath(dbPath);
            if (TryFindRepoRoot() is string root) {
                string sqliteDir = Path.GetFullPath(Path.Combine(root, "database", "sqlite"));
                string sqlServerDir = Path.GetFullPath(Path.Combine(root, "database", "sqlserver"));
                if (IsInsideDirectory(fullPath, sqliteDir) || IsInsideDirectory(fullPath, sqlServerDir)) {
                    throw new InvalidOperationException(
                        $"Refusing to write to protected folder under database/sqlite or database/sqlserver: '{fullPath}'.");
                }
            }

            if (!File.Exists(fullPath) || force) return;

            if (TryFindRepoRoot() is string repoRoot) {
                string examplesDir = Path.GetFullPath(Path.Combine(repoRoot, "database", "examples"));
                if (IsInsideDirectory(fullPath, examplesDir)) return;
            }

            if (HasPersonBuilderMarker(fullPath)) return;

            throw new InvalidOperationException(
                $"Refusing to overwrite existing file '{fullPath}' because it is outside database/examples/ and was not created by PersonBuilder. " +
                "Pass --force to overwrite it, or choose another --db path.");
        }

        /// <summary>Creates a fresh SQLite database initialized with <c>sqlite/schema.sql</c>,
        /// <c>lowweightwords.sql</c>, <c>Data/namegroups.csv</c>, and the <c>PersonBuilderTruth</c> table.</summary>
        public static (SqliteConnection Connection, int NameGroupsLoaded) CreateFreshDatabase(string dbPath, string nameGroupsCsvPath, bool force) {
            string fullPath = Path.GetFullPath(dbPath);
            ValidateWritableTarget(fullPath, force);

            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            SqliteConnection.ClearAllPools();
            DeleteIfExists(fullPath);
            DeleteIfExists(fullPath + "-wal");
            DeleteIfExists(fullPath + "-shm");

            var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString());
            connection.Open();
            try {
                // Build-time pragmas are connection-scoped and safe while creating a brand-new reproducible file.
                Execute(connection, null, $"""
                    PRAGMA foreign_keys = ON;
                    PRAGMA synchronous = OFF;
                    PRAGMA temp_store = MEMORY;
                    PRAGMA cache_size = -64000;
                    PRAGMA application_id = {ApplicationId};
                    """);

                Execute(connection, null, ReadLinkedScript(Path.Combine("sqlite", "schema.sql")));
                Execute(connection, null, ReadLinkedScript("lowweightwords.sql"));
                SearchSql.ApplyViews(connection);

                // Compact truth table created only in PersonBuilder-generated DBs (sqlite/schema.sql stays untouched).
                Execute(connection, null, """
                    CREATE TABLE PersonBuilderTruth (
                        PersonId INTEGER NOT NULL PRIMARY KEY REFERENCES Person (PersonId),
                        AnchorPersonId INTEGER NOT NULL REFERENCES Person (PersonId),
                        Cohort TEXT NOT NULL,
                        BirthdateMatch TEXT NOT NULL CHECK (BirthdateMatch IN ('Exact', 'Fuzzy'))
                    );
                    CREATE INDEX IX_PersonBuilderTruth_AnchorPersonId ON PersonBuilderTruth (AnchorPersonId);
                    """);

                int groupCount = LoadNameGroups(connection, nameGroupsCsvPath);
                return (connection, groupCount);
            } catch {
                connection.Dispose();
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

        // Loads Data/namegroups.csv into SimplifiedNameGroup, validating the exact 8-column header and failing on bad rows.
        private static int LoadNameGroups(SqliteConnection connection, string csvPath) {
            using var reader = new StreamReader(csvPath, Encoding.UTF8);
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

            using SqliteTransaction transaction = connection.BeginTransaction();
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
                VALUES (@Main, @Member, @Similarity, @Reason, @Reviewed)
                """;
            SqliteParameter pMain = command.Parameters.Add("@Main", SqliteType.Text);
            SqliteParameter pMember = command.Parameters.Add("@Member", SqliteType.Text);
            SqliteParameter pSimilarity = command.Parameters.Add("@Similarity", SqliteType.Real);
            SqliteParameter pReason = command.Parameters.Add("@Reason", SqliteType.Text);
            SqliteParameter pReviewed = command.Parameters.Add("@Reviewed", SqliteType.Text);

            int count = 0;
            int lineNumber = 1;
            while (reader.ReadLine() is string line) {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line)) continue;
                List<string> fields = ParseCsvLine(line);
                if (fields.Count != ExpectedNameGroupsHeader.Length) {
                    throw new InvalidDataException($"Line {lineNumber} in '{csvPath}' has {fields.Count} columns; expected {ExpectedNameGroupsHeader.Length}.");
                }
                double similarity = double.Parse(fields[2], CultureInfo.InvariantCulture);
                pMain.Value = fields[0];
                pMember.Value = fields[1];
                pSimilarity.Value = similarity;
                pReason.Value = fields[3];
                pReviewed.Value = string.IsNullOrEmpty(fields[7]) ? DBNull.Value : fields[7];
                command.ExecuteNonQuery();
                count++;
            }
            transaction.Commit();
            return count;
        }

        private static string ReadLinkedScript(string relativePath) {
            string path = Path.Combine(AppContext.BaseDirectory, relativePath);
            if (!File.Exists(path)) {
                throw new FileNotFoundException($"Required SQL script '{relativePath}' was not found next to the executable.", path);
            }
            return File.ReadAllText(path, Encoding.UTF8);
        }

        private static bool HasPersonBuilderMarker(string fullPath) {
            try {
                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder {
                    DataSource = fullPath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString());
                conn.Open();
                using SqliteCommand cmd = conn.CreateCommand();
                cmd.CommandText = "PRAGMA application_id";
                return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) == ApplicationId;
            } catch (SqliteException) {
                return false;
            }
        }

        private static bool IsInsideDirectory(string fullPath, string directoryPath) {
            string dirWithSep = directoryPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return fullPath.StartsWith(dirWithSep, comparison);
        }

        private static void DeleteIfExists(string path) {
            if (File.Exists(path)) File.Delete(path);
        }

        private static void Execute(SqliteConnection connection, SqliteTransaction? transaction, string sql) {
            using SqliteCommand cmd = connection.CreateCommand();
            cmd.Transaction = transaction;
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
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

