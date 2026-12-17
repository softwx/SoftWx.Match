// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>A way two name words can match. The order is the order the apps list them in, and the
    /// order that breaks a tie between two methods with the same similarity after penalties.</summary>
    public enum MatchMethod {
        /// <summary>The words have the same <see cref="Transform.SimplifiedWord(string)"/> key.</summary>
        SimplifiedName,
        /// <summary>The words' keys are linked by a name group.</summary>
        NameGroup,
        /// <summary>Bigram (Sørensen-Dice) similarity.</summary>
        Bigram,
        /// <summary>Bigram similarity with each pair's letters sorted (so <c>th</c> matches <c>ht</c>) and the
        /// first letter counted as a bigram of its own.</summary>
        SortedBigram,
        /// <summary>Editex (Zobel and Dart) phonetic edit distance: an edit distance in which letters that can
        /// sound alike cost less to swap, and doubled letters are free.</summary>
        Editex,
        /// <summary>Damerau-Levenshtein (optimal string alignment) similarity.</summary>
        Damerau,
        /// <summary>Jaro-Winkler similarity (matching letters, transpositions and a common-prefix boost).</summary>
        JaroWinkler,
        /// <summary>The words' Amphone phonetic codes match: 1.0 if the codes are equal.</summary>
        Amphone,
        /// <summary>The words' Double Metaphone phonetic codes match: 1.0 if the primary codes are equal, 0.9 if
        /// one word's primary equals the other's alternate, 0.8 if only the alternates are equal.</summary>
        DoubleMetaphone,
    }

    /// <summary>Display names for <see cref="MatchMethod"/>.</summary>
    public static class MatchMethodNames {
        /// <summary>Gets a method's name as the apps show it, such as <c>Name group</c>.</summary>
        /// <param name="method">The method.</param>
        /// <returns>The name.</returns>
        public static string DisplayName(this MatchMethod method) => method switch {
            MatchMethod.SimplifiedName => "Simplified name",
            MatchMethod.NameGroup => "Name group",
            MatchMethod.Amphone => "Amphone",
            MatchMethod.DoubleMetaphone => "Double Metaphone",
            MatchMethod.Damerau => "Damerau",
            MatchMethod.Editex => "Editex",
            MatchMethod.Bigram => "Bigram",
            MatchMethod.SortedBigram => "Sorted bigram",
            MatchMethod.JaroWinkler => "Jaro-Winkler",
            _ => method.ToString(),
        };

        /// <summary>Gets a method's name as the apps show it, including the group reason (such as
        /// <c>Group-Nickname</c>) when <paramref name="method"/> is <see cref="MatchMethod.NameGroup"/> and
        /// <paramref name="groupReason"/> is present.</summary>
        /// <param name="method">The method.</param>
        /// <param name="groupReason">The group link's reason, if a single reason describes it.</param>
        /// <returns>The name.</returns>
        public static string DisplayName(this MatchMethod method, GroupingReason? groupReason) =>
            method == MatchMethod.NameGroup && groupReason is { } reason ? $"Group-{reason}" : method.DisplayName();
    }

    /// <summary>The confidence penalty for each <see cref="MatchMethod"/>: the penalty is subtracted from the
    /// method's raw similarity (a result below 0 counts as 0), because a raw similarity from one method is not as
    /// trustworthy as the same raw similarity from another. A method's similarity can be at most 1 − its penalty.</summary>
    /// <remarks>There is also a short-key penalty for simplified keys of 1, 2 and 3 letters, whose buckets hold
    /// together less well: it is added to the simplified name penalty for a short key, and to the name group
    /// penalty for each short key the link joins (see <see cref="ShortKey(int)"/>).
    /// <para>Stored as a CSV file with columns <c>method,penalty</c> (UTF-8, header row); the short-key penalties
    /// are the rows <c>ShortKey1</c>, <c>ShortKey2</c> and <c>ShortKey3</c>. Values missing from the file get
    /// their default.</para>
    /// <para>An older file with an <c>adjustment</c> column holds multipliers instead; it is read as penalties of
    /// 1 − the multiplier.</para></remarks>
    public sealed class MatchAdjustments {
        /// <summary>The file name of the adjustments the apps use.</summary>
        public const string DefaultFileName = "matchadjustments.csv";

        /// <summary>The longest simplified key with a short-key penalty.</summary>
        public const int MaxShortKeyLength = 3;

        private const string ShortKeyPrefix = "ShortKey";

        private readonly Dictionary<MatchMethod, double> _values;
        private readonly double[] _shortKey = [.. Enumerable.Range(0, MaxShortKeyLength + 1).Select(DefaultShortKey)];

        /// <summary>Creates penalties with the defaults: 0.04 for simplified name, 0.05 for name group, 0.12 for
        /// bigram and sorted bigram, 0.15 for Damerau and Editex, 0.22 for Jaro-Winkler and Amphone, and 0.25 for
        /// Double Metaphone;
        /// short-key penalties of 0.20, 0.10 and 0.05 for keys of 1, 2 and 3 letters.</summary>
        public MatchAdjustments() {
            _values = Methods.ToDictionary(m => m, Default);
        }

        /// <summary>The methods, in the order the apps list them.</summary>
        public static IReadOnlyList<MatchMethod> Methods { get; } = Enum.GetValues<MatchMethod>();

        /// <summary>Gets or sets a method's penalty, from 0 up to 1 (the method is ignored).</summary>
        /// <param name="method">The method.</param>
        /// <exception cref="ArgumentOutOfRangeException">The value is not from 0 up to 1.</exception>
        public double this[MatchMethod method] {
            get => _values[method];
            set => _values[method] = IsValid(value) ? value
                : throw new ArgumentOutOfRangeException(nameof(value), "A penalty must be from 0 up to 1.");
        }

        /// <summary>Gets a method's default penalty.</summary>
        /// <param name="method">The method.</param>
        /// <returns>The default penalty.</returns>
        public static double Default(MatchMethod method) => method switch {
            MatchMethod.Bigram => 0.12,
            MatchMethod.SortedBigram => 0.12,
            MatchMethod.Damerau => 0.15,
            MatchMethod.Editex => 0.15,
            MatchMethod.Amphone => 0.22,
            MatchMethod.DoubleMetaphone => 0.25,
            MatchMethod.JaroWinkler => 0.22,
            MatchMethod.SimplifiedName => 0.04,
            MatchMethod.NameGroup => 0.05,
            _ => 0,
        };

        /// <summary>Gets the short-key penalty for a simplified key length: an amount added to the simplified
        /// name penalty when the key is that long, and to the name group penalty for each key of that length the
        /// link joins. Keys longer than <see cref="MaxShortKeyLength"/> (or empty) have none.</summary>
        /// <param name="length">The key length.</param>
        /// <returns>The penalty, 0 for a length with none.</returns>
        public double ShortKey(int length) => length is >= 1 and <= MaxShortKeyLength ? _shortKey[length] : 0;

        /// <summary>Sets the short-key penalty for a simplified key length.</summary>
        /// <param name="length">The key length, from 1 to <see cref="MaxShortKeyLength"/>.</param>
        /// <param name="value">The penalty, from 0 up to 1.</param>
        /// <exception cref="ArgumentOutOfRangeException">The length or the value is out of range.</exception>
        public void SetShortKey(int length, double value) {
            ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(length, MaxShortKeyLength);
            _shortKey[length] = IsValid(value) ? value
                : throw new ArgumentOutOfRangeException(nameof(value), "A penalty must be from 0 up to 1.");
        }

        /// <summary>Gets the default short-key penalty: 0.20 for a 1-letter key (nearly all such words are initials,
        /// suffixes or junk), 0.10 for 2 letters, 0.05 for 3, and 0 otherwise.</summary>
        /// <param name="length">The key length.</param>
        /// <returns>The default.</returns>
        public static double DefaultShortKey(int length) => length switch { 1 => 0.20, 2 => 0.10, 3 => 0.05, _ => 0 };

        /// <summary>Gets the short-key penalty for a key: the one for its length.</summary>
        /// <param name="key">The simplified key.</param>
        /// <returns>The penalty, 0 for a key longer than <see cref="MaxShortKeyLength"/>.</returns>
        public double ShortKey(string? key) => ShortKey(key?.Length ?? 0);

        /// <summary>The name of a short-key penalty's row in the file, such as <c>ShortKey2</c>.</summary>
        /// <param name="length">The key length.</param>
        /// <returns>The name.</returns>
        public static string ShortKeyName(int length) => ShortKeyPrefix + length.ToString(CultureInfo.InvariantCulture);

        /// <summary>Applies a penalty to a raw similarity.</summary>
        /// <param name="raw">The method's raw similarity, 0 to 1.</param>
        /// <param name="penalty">The method's penalty.</param>
        /// <returns><paramref name="raw"/> − <paramref name="penalty"/>, or 0 if that is below 0. The result is
        /// rounded to 12 decimals, so that equal-looking similarities are equal: 0.95 − 0.05 is 0.9000000000000000
        /// rather than 0.8999999999999999, and ties with 1.0 − 0.10 like it should.</returns>
        public static double Apply(double raw, double penalty) => Math.Max(0, Math.Round(raw - penalty, 12));

        /// <summary>Whether the file these were loaded from held multipliers (an <c>adjustment</c> column), now
        /// converted to penalties. Saving writes them as penalties.</summary>
        public bool ConvertedFromMultipliers { get; private set; }

        /// <summary>Whether a value is a valid penalty: from 0 up to 1.</summary>
        /// <param name="value">The value.</param>
        /// <returns><see langword="true"/> if valid.</returns>
        public static bool IsValid(double value) => value is >= 0 and <= 1;

        /// <summary>Formats a penalty as written in the file, such as <c>0.15</c>.</summary>
        /// <param name="value">The penalty.</param>
        /// <returns>The text.</returns>
        public static string Format(double value) => value.ToString("0.00##", CultureInfo.InvariantCulture);

        /// <summary>Loads penalties from a CSV file. Methods missing from the file keep their defaults. A file with an
        /// <c>adjustment</c> column instead of <c>penalty</c> holds multipliers, which are converted to penalties
        /// of 1 − the multiplier (see <see cref="ConvertedFromMultipliers"/>).</summary>
        /// <param name="path">The file.</param>
        /// <returns>The penalties.</returns>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="InvalidDataException">A row names an unknown method or has an invalid value.</exception>
        public static MatchAdjustments Load(string path) {
            var result = new MatchAdjustments();
            var records = CsvCodec.ReadFile(path);
            if (records.Count == 0) return result;
            int methodCol = WordCounts.FindColumn(records[0].Fields, "method");
            int valueCol = WordCounts.FindColumn(records[0].Fields, "penalty");
            bool multipliers = false;
            if (valueCol < 0) {
                valueCol = WordCounts.FindColumn(records[0].Fields, "adjustment");
                multipliers = valueCol >= 0;
            }
            if (methodCol < 0 || valueCol < 0) {
                throw new InvalidDataException($"{Path.GetFileName(path)} must have 'method' and 'penalty' columns.");
            }
            result.ConvertedFromMultipliers = multipliers;
            string valueName = multipliers ? "adjustment" : "penalty";
            foreach (var record in records.Skip(1)) {
                string name = methodCol < record.Fields.Count ? record.Fields[methodCol].Trim() : "";
                string text = valueCol < record.Fields.Count ? record.Fields[valueCol].Trim() : "";
                int shortLength;
                MatchMethod method = default;
                if (!TryParseShortKeyLength(name, out shortLength) && !TryParseMethod(name, out method)) {
                    throw new InvalidDataException($"Line {record.LineNumber}: '{name}' is not one of {string.Join(", ", Names)}.");
                }
                if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) || !IsValid(value)) {
                    throw new InvalidDataException($"Line {record.LineNumber}: the {valueName} '{text}' is not a number from 0 up to 1.");
                }
                // A short-key penalty is always a penalty: an old multipliers file never had one.
                if (shortLength > 0) result._shortKey[shortLength] = value;
                else result._values[method] = multipliers ? Math.Round(1 - value, 4) : value;
            }
            return result;
        }

        // Matches ShortKey1..ShortKeyN case-insensitively and returns N.
        private static bool TryParseShortKeyLength(string name, out int length) {
            for (int n = 1; n <= MaxShortKeyLength; n++) {
                if (string.Equals(name, ShortKeyName(n), StringComparison.OrdinalIgnoreCase)) {
                    length = n;
                    return true;
                }
            }
            length = 0;
            return false;
        }

        // Matches an exact MatchMethod enum name case-insensitively.
        private static bool TryParseMethod(string name, out MatchMethod method) {
            foreach (var candidate in Methods) {
                if (string.Equals(name, candidate.ToString(), StringComparison.OrdinalIgnoreCase)) {
                    method = candidate;
                    return true;
                }
            }
            method = default;
            return false;
        }

        /// <summary>Saves the penalties to a CSV file, one row per method, then the short-key penalties,
        /// first copying any existing file to <c>&lt;file&gt;.bak</c>. The rows are written to a temporary
        /// file that then replaces the file, so a failed write leaves the file itself unchanged.</summary>
        /// <param name="path">The file to create or overwrite.</param>
        public void Save(string path) {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tempPath = path + ".tmp";
            try {
                CsvCodec.WriteFile(tempPath, Methods.Select(m => (IReadOnlyList<string>)[m.ToString(), Format(_values[m])])
                    .Concat(Enumerable.Range(1, MaxShortKeyLength).Select(n => (IReadOnlyList<string>)[ShortKeyName(n), Format(_shortKey[n])]))
                    .Prepend(["method", "penalty"]));
                if (File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
                File.Move(tempPath, path, overwrite: true);
            } catch {
                try { File.Delete(tempPath); } catch { /* Best-effort cleanup of temp file. */ }
                throw;
            }
        }

        // The row names a file may hold.
        private static IEnumerable<string> Names =>
            Methods.Select(m => m.ToString()).Concat(Enumerable.Range(1, MaxShortKeyLength).Select(ShortKeyName));

        /// <summary>Finds the adjustments file the apps use: <c>Data/matchadjustments.csv</c> in the
        /// nearest folder at or above the app's folder that has a <c>Data</c> folder with a groupings or
        /// adjustments file.</summary>
        /// <returns>The path (which may not exist yet), or <see langword="null"/> if there is no such folder.</returns>
        public static string? FindDefaultPath() =>
            DataFolder.FindFolder(null, DefaultFileName, GroupingsFile.DefaultFileName) is { } folder
                ? Path.Combine(folder, DefaultFileName) : null;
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
