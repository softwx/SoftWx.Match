// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoftWx.Match {
    /// <summary>The app's color theme.</summary>
    public enum AppTheme {
        /// <summary>Follow the operating system's light or dark setting.</summary>
        System,
        /// <summary>Always light.</summary>
        Light,
        /// <summary>Always dark.</summary>
        Dark,
    }

    /// <summary>Per-user app settings, stored as JSON in the user's local application data folder
    /// (<c>%LOCALAPPDATA%\SoftWx\&lt;app&gt;</c> on Windows, <c>~/.local/share/SoftWx/&lt;app&gt;</c>
    /// on Linux).</summary>
    public sealed class AppSettings {
        private static readonly JsonSerializerOptions JsonOptions = new() {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
        };

        /// <summary>The groupings file the user opened. Empty means use the default
        /// (<see cref="DefaultFiles.Groupings"/>).</summary>
        public string GroupingsPath { get; set; } = "";

        /// <summary>The word counts file the user opened. Empty means use the default
        /// (<see cref="DefaultFiles.WordCounts"/>).</summary>
        public string WordCountsPath { get; set; } = "";

        /// <summary>The match adjustments file the user opened (Word Match Visualizer). Empty means use
        /// the default (<see cref="DefaultFiles.Adjustments"/>).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public string? AdjustmentsPath { get; set; }

        /// <summary>The most matches the Word Match Visualizer lists. Empty means its default.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int? MaxResults { get; set; }

        /// <summary>The Double Metaphone code length the Word Match Visualizer uses. Empty means its default.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int? CodeLength { get; set; }

        /// <summary>The Amphone code length the Word Match Visualizer uses. Empty means its default.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public int? AmphoneLength { get; set; }

        /// <summary>The match methods the Word Match Visualizer leaves out of its list (unchecked), by
        /// <see cref="MatchMethod"/> name. Empty means all are included; unknown names are ignored.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? ExcludedMethods { get; set; }

        /// <summary>Whether the Grouper shows its review list.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ReviewListVisible { get; set; }

        /// <summary>Whether the Grouper's review list shows reviewed mappings too, not only unreviewed ones.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ReviewShowAll { get; set; }

        /// <summary>The color theme.</summary>
        [JsonConverter(typeof(JsonStringEnumConverter<AppTheme>))]
        public AppTheme Theme { get; set; } = AppTheme.System;

        /// <summary>The file to open: the user's choice, or else the default; empty if there is neither.</summary>
        /// <param name="chosen">The remembered choice, such as <see cref="WordCountsPath"/>.</param>
        /// <param name="defaultPath">The default, such as <see cref="DefaultFiles.WordCounts"/>.</param>
        /// <returns>The path, or empty.</returns>
        public static string Choose(string? chosen, string? defaultPath) =>
            !string.IsNullOrWhiteSpace(chosen) ? chosen : defaultPath ?? "";

        /// <summary>Gets the settings file for an app.</summary>
        /// <param name="appName">The app's folder name, such as <c>SimplifiedNameGrouper</c>.</param>
        /// <returns>The settings file path.</returns>
        public static string GetFilePath(string appName) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
            "SoftWx", appName, "settings.json");

        /// <summary>Loads settings, or returns defaults if the file is missing or unreadable.</summary>
        /// <param name="path">The settings file.</param>
        /// <returns>The settings.</returns>
        public static AppSettings Load(string path) {
            try {
                if (File.Exists(path)) {
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) ?? new AppSettings();
                }
            } catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) {
                // Fall through to defaults: losing remembered paths is better than not starting.
            }
            return new AppSettings();
        }

        /// <summary>Saves the settings, creating the folder if needed.</summary>
        /// <param name="path">The settings file.</param>
        public void Save(string path) {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
        }

        /// <summary>Finds the groupings copy the apps work on: <c>Data/namegroups.csv</c> in the nearest
        /// folder at or above the app's folder. When run from a build folder, this is the
        /// repository's <c>Data</c> folder.</summary>
        /// <returns>The file path, or <see langword="null"/> if there is no such file.</returns>
        public static string? FindDefaultGroupingsPath() => DataFolder.Find(GroupingsFile.DefaultFileName);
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
