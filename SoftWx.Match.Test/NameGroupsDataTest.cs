// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    // Checks the shared name groups file (Data/namegroups.csv, edited with the tools' Grouper) against
    // Transform.SimplifiedWord. Rows are keyed by simplified words, so a SimplifiedWord change that moves
    // an example word to a different key strands its row; this test catches that before it ships.
    [TestClass]
    public class NameGroupsDataTest {
        [TestMethod]
        public void NameGroupKeysShouldMatchSimplifiedExamples() {
            string path = Path.Combine(TestHelper.FindDataFolder(), "namegroups.csv");
            var failures = new List<string>();
            var pairs = new HashSet<(string, string)>();
            int line = 1, rows = 0;
            foreach (string text in File.ReadLines(path, Encoding.UTF8).Skip(1)) {
                line++;
                if (text.Length == 0) continue;
                List<string> f = SplitCsv(text);
                if (f.Count < 6) { failures.Add($"line {line}: {f.Count} fields"); continue; }
                rows++;
                string main = f[0], member = f[1];
                if (main == member) failures.Add($"line {line}: main and simplified are both '{main}'");
                if (!pairs.Add((main, member))) failures.Add($"line {line}: duplicate {main} -> {member}");
                if (!double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double similarity) || similarity <= 0 || similarity > 1) {
                    failures.Add($"line {line}: similarity '{f[2]}' is not above 0 and at most 1");
                }
                string mainKey = Transform.SimplifiedWord(f[4]), memberKey = Transform.SimplifiedWord(f[5]);
                if (mainKey != main) failures.Add($"line {line}: main '{main}' but SimplifiedWord('{f[4]}') is '{mainKey}'");
                if (memberKey != member) failures.Add($"line {line}: simplified '{member}' but SimplifiedWord('{f[5]}') is '{memberKey}'");
            }
            Assert.IsTrue(rows > 0, "No rows in " + path);
            Assert.AreEqual(0, failures.Count, $"{failures.Count} problems in {path}:\n" + string.Join("\n", failures.Take(20)));
        }

        // Splits one RFC 4180 line (quoted fields may hold commas and doubled quotes, not line breaks).
        private static List<string> SplitCsv(string line) {
            var fields = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++) {
                char c = line[i];
                if (quoted) {
                    if (c != '"') field.Append(c);
                    else if (i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                } else if (c == '"') quoted = true;
                else if (c == ',') { fields.Add(field.ToString()); field.Clear(); }
                else field.Append(c);
            }
            fields.Add(field.ToString());
            return fields;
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
