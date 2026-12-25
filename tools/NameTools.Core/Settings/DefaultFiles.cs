// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoftWx.Match {
    /// <summary>The files the apps open when the user has not chosen others: the word counts, the
    /// groupings and the Visualizer's penalties.</summary>
    /// <remarks>
    /// <para>They are read from <see cref="FileName"/>, a JSON text file found in the app's folder or
    /// the nearest folder above it (in this repository, the tools folder), so they can be changed
    /// without rebuilding. Comments (<c>//</c>) and trailing commas are allowed. Each path is relative
    /// to that file's folder, or absolute.</para>
    /// <para>A path the file leaves out or leaves empty, or every path if there is no such file or it
    /// cannot be read, falls back to the built-in default: the named file in the nearest <c>Data</c>
    /// folder (see <see cref="DataFolder"/>).</para>
    /// </remarks>
    public sealed class DefaultFiles {
        /// <summary>The defaults file's name.</summary>
        public const string FileName = "NameTools.defaults.json";

        private static readonly JsonSerializerOptions JsonOptions = new() {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };

        private DefaultFiles(string? configPath, string? wordCounts, string? groupings, string? penalties, string? problem) {
            ConfigPath = configPath;
            WordCounts = wordCounts;
            Groupings = groupings;
            Penalties = penalties;
            Problem = problem;
        }

        /// <summary>The defaults file that was read, or <see langword="null"/> if none was found.</summary>
        public string? ConfigPath { get; }

        /// <summary>The default word counts file, or <see langword="null"/> if there is none.</summary>
        public string? WordCounts { get; }

        /// <summary>The default groupings file, or <see langword="null"/> if there is none.</summary>
        public string? Groupings { get; }

        /// <summary>The default penalties file (it may not exist yet), or <see langword="null"/>.</summary>
        public string? Penalties { get; }

        /// <summary>Why the defaults file could not be used, or <see langword="null"/> if it was fine
        /// (or there was none).</summary>
        public string? Problem { get; }

        /// <summary>Finds and reads the defaults file. Never throws: a problem is reported in
        /// <see cref="Problem"/> and the built-in defaults are used.</summary>
        /// <param name="startFolder">Where to start looking; the app's folder if <see langword="null"/>.</param>
        /// <returns>The defaults.</returns>
        public static DefaultFiles Load(string? startFolder = null) {
            string? configPath = Find(startFolder ?? AppContext.BaseDirectory);
            Entries? entries = null;
            string? problem = null;
            if (configPath != null) {
                try {
                    entries = JsonSerializer.Deserialize<Entries>(File.ReadAllText(configPath), JsonOptions);
                } catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) {
                    problem = $"Could not read {configPath}, so the built-in default files are in use: {ex.Message}";
                }
            }
            string baseFolder = configPath != null ? Path.GetDirectoryName(configPath)! : "";
            string? Resolve(string? value, Func<string?> builtIn) =>
                string.IsNullOrWhiteSpace(value) ? builtIn() : Path.GetFullPath(Path.Combine(baseFolder, value.Trim()));
            return new DefaultFiles(configPath,
                Resolve(entries?.WordCounts, global::SoftWx.Match.WordCounts.FindDefaultPath),
                Resolve(entries?.Groupings, AppSettings.FindDefaultGroupingsPath),
                Resolve(entries?.Penalties, MatchPenalties.FindDefaultPath),
                problem);
        }

        /// <summary>Whether two paths name the same file (ignoring case on Windows).</summary>
        /// <param name="a">A path, or <see langword="null"/>.</param>
        /// <param name="b">Another path, or <see langword="null"/>.</param>
        /// <returns>Whether both are given and name the same file.</returns>
        public static bool SamePath(string? a, string? b) =>
            !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b)
            && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        /// <summary>What to remember for a file the user opened: empty if it is the default (so later
        /// changes to the defaults file apply), otherwise the path.</summary>
        /// <param name="path">The file opened.</param>
        /// <param name="defaultPath">The default for that kind of file.</param>
        /// <returns>The value to store in the settings.</returns>
        public static string Remembered(string path, string? defaultPath) => SamePath(path, defaultPath) ? "" : path;

        // Walks up from startFolder until it finds NameTools.defaults.json, or returns null.
        private static string? Find(string startFolder) {
            for (var dir = new DirectoryInfo(startFolder); dir != null; dir = dir.Parent) {
                string candidate = Path.Combine(dir.FullName, FileName);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        private sealed class Entries {
            public string? WordCounts { get; set; }
            public string? Groupings { get; set; }
            // Keeps its older name, so that existing defaults files still work.
            [JsonPropertyName("Adjustments")]
            public string? Penalties { get; set; }
        }
    }
}
