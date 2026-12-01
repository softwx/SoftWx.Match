// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    // Opt-in check of the Transform name pipeline over the names in the NameData folder: each name is
    // normalized (folded, common digit typos) and standardized, and each unique word of the results is
    // simplified. The results are compared with the recorded expected files.
    //
    // It only runs when the SOFTWX_NAMECHECK environment variable is set (otherwise it is skipped):
    //   SOFTWX_NAMECHECK=1       compare, and fail with the differences if any
    //   SOFTWX_NAMECHECK=accept  record the current results as the new expected files
    [TestClass]
    public class NameCheckTest {
        private const string ModeVariable = "SOFTWX_NAMECHECK";
        private const int MessageLineLimit = 30;

        [TestMethod]
        public void NameDataShouldMatchExpectedValues() {
            string? mode = Environment.GetEnvironmentVariable(ModeVariable);
            if (string.IsNullOrEmpty(mode)) {
                Assert.Inconclusive($"Opt-in check. Set {ModeVariable}=1 to compare, or {ModeVariable}=accept to record the expected files.");
            }
            bool accept = mode == "accept";
            string folder = Path.Combine(FindTestProjectFolder(), "NameData");

            var differences = new List<string>();
            foreach (var (nameFile, wordFile, isFamilyName) in new[] {
                ("givennames", "givenwords", false), ("familynames", "familywords", true) }) {
                var standardized = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string line in File.ReadLines(Path.Combine(folder, nameFile + ".txt"))) {
                    if (line.Length == 0) continue;
                    int tab = line.IndexOf('\t');
                    string name = (tab < 0) ? line : line.Substring(0, tab);
                    standardized[name] = name.NormalizeString(true, DigitHandling.CommonTypos)!.StandardizeName(isFamilyName)!;
                }
                var simplified = standardized.Values
                    .SelectMany(s => s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    .Distinct(StringComparer.Ordinal)
                    .ToDictionary(w => w, w => w.SimplifiedWord()!, StringComparer.Ordinal);

                foreach (var (file, actual) in new[] { (nameFile, standardized), (wordFile, simplified) }) {
                    string path = Path.Combine(folder, file + ".expected.txt");
                    if (accept) {
                        WritePairs(path, actual);
                    } else {
                        Compare(file, ReadPairs(path), actual, differences);
                    }
                }
            }

            if (differences.Count > 0) {
                string reportPath = Path.Combine(AppContext.BaseDirectory, "name-check.txt");
                File.WriteAllLines(reportPath, differences);
                Assert.Fail($"{differences.Count} difference(s) from the expected values:" + Environment.NewLine
                    + string.Join(Environment.NewLine, differences.Take(MessageLineLimit))
                    + Environment.NewLine + "Full report: " + reportPath);
            }
        }

        private static void Compare(string label, Dictionary<string, string> expected, Dictionary<string, string> actual,
                                    List<string> differences) {
            foreach (var pair in actual) {
                if (!expected.TryGetValue(pair.Key, out string? old)) {
                    differences.Add($"{label} added: \"{pair.Key}\" -> \"{pair.Value}\"");
                } else if (old != pair.Value) {
                    differences.Add($"{label} changed: \"{pair.Key}\": \"{old}\" -> \"{pair.Value}\"");
                }
            }
            foreach (var pair in expected) {
                if (!actual.ContainsKey(pair.Key)) differences.Add($"{label} removed: \"{pair.Key}\" (was \"{pair.Value}\")");
            }
        }

        private static Dictionary<string, string> ReadPairs(string path) {
            var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadLines(path)) {
                int tab = line.IndexOf('\t');
                if (tab >= 0) pairs[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
            return pairs;
        }

        // Writes key<TAB>value lines in ordinal key order, so recorded files diff cleanly.
        private static void WritePairs(string path, Dictionary<string, string> pairs) {
            var text = new StringBuilder();
            foreach (string key in pairs.Keys.OrderBy(k => k, StringComparer.Ordinal)) {
                text.Append(key).Append('\t').Append(pairs[key]).Append('\n');
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        }

        private static string FindTestProjectFolder() {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent) {
                if (File.Exists(Path.Combine(dir.FullName, "SoftWx.Match.Test.csproj"))) return dir.FullName;
            }
            throw new DirectoryNotFoundException("SoftWx.Match.Test project folder not found above " + AppContext.BaseDirectory);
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
