// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    // Regression test of the Transform name pipeline over real names: each name is normalized
    // (folded, common digit typos) and standardized, and each unique word of the results is simplified.
    // Results are compared with recorded expected files keyed by name and by word, so names can be
    // added to or removed from the input files without breaking the comparison; those show up as added
    // or removed entries, which make the test inconclusive until the new results are accepted.
    //
    // The span and Try* overloads are also checked against the string overloads for every input.
    //
    // The sample test runs the committed NameData folder. The full test runs the git-ignored
    // FullNameData folder, or the folder named by the SOFTWX_NAMEDATA environment variable, and is
    // skipped when neither holds the full name files. Set
    // SOFTWX_NAMEDATA_ACCEPT=1 to record the current results as the new expected results. A missing
    // expected file is always recorded. A full report is written next to the test assembly.
    //
    // Expected files record Transform.OutputVersion, and the summary warns when results change under
    // the recorded version, as a reminder to bump it for a release that changes output.
    [TestClass]
    public class NameRegressionTest {
        private const string DataFolderVariable = "SOFTWX_NAMEDATA";
        private const string AcceptVariable = "SOFTWX_NAMEDATA_ACCEPT";
        private const int MessageLineLimit = 20;
        private const string VersionHeader = "# Transform.OutputVersion ";

        private delegate bool TryTransform(ReadOnlySpan<char> source, Span<char> destination, out int charsWritten);

        // How many names an entry covers, and their total census frequency (0 for names not in the census).
        private readonly record struct Usage(int Names, long Frequency);

        private sealed class Report {
            public readonly List<string> Summary = new();
            public readonly List<string> Failures = new();  // changed results and overload mismatches
            public readonly List<string> Notes = new();     // added, removed, and accepted entries
            public bool OutputVersionWarning;               // results changed under the recorded OutputVersion
        }

        [TestMethod]
        public void NameSampleShouldMatchExpectedResults() {
            Run(Path.Combine(TestHelper.FindTestProjectFolder(), "NameData"), "sample");
        }

        [TestMethod]
        public void FullNameDataShouldMatchExpectedResults() {
            string? folder = Environment.GetEnvironmentVariable(DataFolderVariable);
            if (string.IsNullOrEmpty(folder)) folder = Path.Combine(TestHelper.FindTestProjectFolder(), "FullNameData");
            if (!File.Exists(Path.Combine(folder, "givennames.txt"))) {
                Assert.Inconclusive($"No full name data in {folder}. Copy the full name files there, or set {DataFolderVariable} to their folder.");
            }
            Run(folder, "full");
        }

        private static void Run(string folder, string label) {
            bool accept = Environment.GetEnvironmentVariable(AcceptVariable) == "1";
            var report = new Report();
            foreach (var (nameFile, wordFile) in new[] {
                ("givennames", "givenwords"), ("familynames", "familywords") }) {
                Dictionary<string, Usage> names = ReadNames(Path.Combine(folder, nameFile + ".txt"), report);
                var standardized = new Dictionary<string, string>(StringComparer.Ordinal);
                var words = new Dictionary<string, Usage>(StringComparer.Ordinal);
                foreach (var (name, usage) in names) {
                    string result = Standardize(name, report);
                    standardized[name] = result;
                    foreach (string word in result.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct()) {
                        words.TryGetValue(word, out Usage u);
                        words[word] = new Usage(u.Names + 1, u.Frequency + usage.Frequency);
                    }
                }
                var simplified = words.Keys.ToDictionary(w => w, w => Simplify(w, report), StringComparer.Ordinal);
                Compare(Path.Combine(folder, nameFile + ".expected.txt"), nameFile, standardized, names, accept, report);
                Compare(Path.Combine(folder, wordFile + ".expected.txt"), wordFile, simplified, words, accept, report);
            }

            string reportPath = Path.Combine(AppContext.BaseDirectory, $"name-regression-{label}.txt");
            File.WriteAllLines(reportPath, report.Summary.Concat(report.Failures).Concat(report.Notes));
            string summary = string.Join(Environment.NewLine, report.Summary) + Environment.NewLine;
            if (report.Failures.Count > 0) {
                Assert.Fail(summary + string.Join(Environment.NewLine, report.Failures.Take(MessageLineLimit))
                    + Environment.NewLine + "Full report: " + reportPath);
            }
            if (accept && report.OutputVersionWarning) {
                Assert.Inconclusive(summary + "The changed results were accepted. Full report: " + reportPath);
            }
            if (report.Notes.Count > 0 && !accept) {
                Assert.Inconclusive(summary + $"Set {AcceptVariable}=1 to accept the added and removed entries. Full report: " + reportPath);
            }
        }

        private static string Standardize(string name, Report report) {
            string normalized = name.NormalizeString(DigitHandling.CommonTypos)!;
            string result = normalized.StandardizeName()!;
            CheckSpan(report, "NormalizeString", name, normalized, name.AsSpan().NormalizeString(DigitHandling.CommonTypos));
            CheckTry(report, "TryNormalizeString", name, normalized,
                (ReadOnlySpan<char> s, Span<char> d, out int w) => Transform.TryNormalizeString(s, d, out w, DigitHandling.CommonTypos));
            CheckSpan(report, "StandardizeName", normalized, result, normalized.AsSpan().StandardizeName());
            CheckTry(report, "TryStandardizeName", normalized, result, Transform.TryStandardizeName);
            return result;
        }

        private static string Simplify(string word, Report report) {
            string result = word.SimplifiedWord()!;
            CheckSpan(report, "SimplifiedWord", word, result, word.AsSpan().SimplifiedWord());
            CheckTry(report, "TrySimplifiedWord", word, result, Transform.TrySimplifiedWord);
            return result;
        }

        private static void CheckSpan(Report report, string method, string input, string expected, string actual) {
            if (actual != expected) {
                report.Failures.Add($"{method}(span) gives \"{actual}\" for \"{input}\", but the string overload gives \"{expected}\"");
            }
        }

        // Checks a Try* overload with an exact-size destination, a large one (which takes the fast
        // paths), and one that is a char too small (which must fail).
        private static void CheckTry(Report report, string method, string input, string expected, TryTransform tryTransform) {
            foreach (int size in new[] { expected.Length, expected.Length + (4 * input.Length) + 16 }) {
                var destination = new char[size];
                if (!tryTransform(input, destination, out int written) || !destination.AsSpan(0, written).SequenceEqual(expected)) {
                    report.Failures.Add($"{method} with destination length {size} doesn't give \"{expected}\" for \"{input}\"");
                }
            }
            if (expected.Length > 0 && tryTransform(input, new char[expected.Length - 1], out _)) {
                report.Failures.Add($"{method} succeeds with a destination too small for \"{expected}\" from \"{input}\"");
            }
        }

        // Compares results with the expected file and reports changed, added, and removed entries. Writes
        // the results as the new expected file when accepting or when the file doesn't exist yet.
        private static void Compare(string path, string label, Dictionary<string, string> actual,
                                    Dictionary<string, Usage> usage, bool accept, Report report) {
            int? recordedVersion = null;
            Dictionary<string, string>? expected = File.Exists(path) ? ReadPairs(path, out recordedVersion) : null;
            if (expected == null) {
                report.Notes.Add($"{label}: recorded new expected file {path}");
            } else {
                List<string> changes = accept ? report.Notes : report.Failures;
                int changed = 0, added = 0;
                long changedFrequency = 0;
                foreach (var (key, value) in actual) {
                    if (!expected.TryGetValue(key, out string? old)) {
                        added++;
                        report.Notes.Add($"{label} added: \"{key}\" -> \"{value}\"");
                    } else if (old != value) {
                        changed++;
                        changedFrequency += usage[key].Frequency;
                        changes.Add($"{label} changed: \"{key}\" ({Describe(usage[key])}): \"{old}\" -> \"{value}\"");
                    }
                }
                var removed = expected.Keys.Where(k => !actual.ContainsKey(k)).ToList();
                foreach (string key in removed) report.Notes.Add($"{label} removed: \"{key}\" (was \"{expected[key]}\")");
                long totalFrequency = usage.Values.Sum(u => u.Frequency);
                string share = (changed > 0 && totalFrequency > 0) ? $" ({100.0 * changedFrequency / totalFrequency:0.###}% of census frequency)" : "";
                report.Summary.Add($"{label}: {actual.Count} entries, {changed} changed{share}, {added} added, {removed.Count} removed");
                if (changed > 0 && recordedVersion == Transform.OutputVersion) {
                    report.OutputVersionWarning = true;
                    report.Summary.Add($"{label}: output changed under the recorded Transform.OutputVersion {recordedVersion}; "
                        + "bump OutputVersion before accepting, unless that version is still unreleased");
                }
            }
            if (accept || expected == null) WritePairs(path, actual);
        }

        private static string Describe(Usage usage) {
            string names = (usage.Names == 1) ? "" : $"in {usage.Names} names, ";
            return (usage.Frequency > 0) ? $"{names}census {usage.Frequency}" : (names.Length > 0) ? names.TrimEnd(',', ' ') : "not in census";
        }

        // Reads name<TAB>census frequency lines (frequency may be empty).
        private static Dictionary<string, Usage> ReadNames(string path, Report report) {
            var names = new Dictionary<string, Usage>(StringComparer.Ordinal);
            foreach (string line in File.ReadLines(path)) {
                if (line.Length == 0) continue;
                int tab = line.IndexOf('\t');
                string name = (tab < 0) ? line : line.Substring(0, tab);
                string field = (tab < 0) ? "" : line.Substring(tab + 1);
                long frequency = (field.Length == 0) ? 0 : long.Parse(field, CultureInfo.InvariantCulture);
                if (!names.TryAdd(name, new Usage(1, frequency))) report.Notes.Add($"{Path.GetFileName(path)}: duplicate name \"{name}\"");
            }
            return names;
        }

        // Reads key<TAB>value lines, and the Transform.OutputVersion from the header line, if any.
        private static Dictionary<string, string> ReadPairs(string path, out int? version) {
            var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
            version = null;
            foreach (string line in File.ReadLines(path)) {
                if (line.StartsWith(VersionHeader, StringComparison.Ordinal)) {
                    version = int.Parse(line.AsSpan(VersionHeader.Length), CultureInfo.InvariantCulture);
                    continue;
                }
                int tab = line.IndexOf('\t');
                if (tab >= 0) pairs[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
            return pairs;
        }

        // Writes a Transform.OutputVersion header, then key<TAB>value lines in ordinal key order, so
        // recorded files diff cleanly. Before overwriting an existing file whose contents changed, saves
        // the previous contents to <path>.bak so unversioned FullNameData baselines are not lost. Writes
        // via temporary files because the net8.0 and net10.0 test runs can record at the same time.
        private static void WritePairs(string path, Dictionary<string, string> pairs) {
            var text = new StringBuilder();
            text.Append(VersionHeader).Append(Transform.OutputVersion.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (string key in pairs.Keys.OrderBy(k => k, StringComparer.Ordinal)) {
                text.Append(key).Append('\t').Append(pairs[key]).Append('\n');
            }
            string content = text.ToString();
            var utf8 = new UTF8Encoding(false);
            if (File.Exists(path)) {
                string existing = File.ReadAllText(path, utf8);
                if (string.Equals(existing, content, StringComparison.Ordinal)) return;
                string tempBak = path + "." + Guid.NewGuid().ToString("N") + ".bak.tmp";
                File.WriteAllText(tempBak, existing, utf8);
                File.Move(tempBak, path + ".bak", overwrite: true);
            }
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, content, utf8);
            File.Move(temp, path, overwrite: true);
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
