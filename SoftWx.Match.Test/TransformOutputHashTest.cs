// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    // Detects any change in Transform output over fixed, exhaustive generated inputs:
    // - NormalizeString: every UTF-16 char except surrogates and the few in NewerThanNet8 (plus a few
    //   surrogate cases), in every DigitHandling mode
    // - SimplifiedWord: every a-z word of 1 to 4 letters
    // - StandardizeName: every string of a-z and space of 1 to 3 chars, and every 1 to 3 word
    //   combination of a list of particles, abd forms, and ordinary words (plus a 4-word idempotency test)
    // Each section's input<TAB>output lines are hashed (SHA-256) and compared with the hashes recorded in
    // TransformOutputHashes.txt. Most inputs are nonsense; the point is complete coverage of everything
    // short, which real-name tests (NameRegressionTest) can't give.
    //
    // Each section's outputs are saved once per hash, gzipped, to the git-ignored TransformOutputs folder
    // (CI uploads that folder when the tests fail). When a hash later doesn't match, the saved outputs of the recorded hash
    // are compared with the current ones, and the failure lists the inputs whose output changed.
    // Set SOFTWX_TRANSFORM_ACCEPT=1 to record the current hashes. A missing hash file is always recorded.
    // When a new .NET major version is added to the test targets, or CI runs on a newer ICU, newer Unicode
    // data can change NormalizeString output for newly assigned code points: update NewerThanNet8 rather
    // than the hashes.
    [TestClass]
    public class TransformOutputHashTest {
        private const string AcceptVariable = "SOFTWX_TRANSFORM_ACCEPT";
        private const string HashFileName = "TransformOutputHashes.txt";
        private const string OutputsFolderName = "TransformOutputs";
        private const string VersionHeader = "# Transform.OutputVersion ";
        private const int ExamplesPerSection = 10;

        // BMP code points unassigned in .NET 8's Unicode data whose output depends on the runtime or platform, so
        // they are skipped:
        // - marks and symbols assigned by .NET 10's data: NormalizeString keeps unassigned code points but deletes
        //   symbols
        // - uppercase letters from Unicode 16 and later: they are lowercased only by an ICU version that knows
        //   them (not Windows' ICU 72)
        // If a newer runtime or ICU makes this test fail on newly assigned code points, add them here.
        private static readonly HashSet<char> NewerThanNet8 = [
            '\u0897', // Arabic pepet
            '\u1B4E', '\u1B4F', '\u1B7F', // Balinese punctuation
            '\u2427', '\u2428', '\u2429', // control pictures
            '\u2FFC', '\u2FFD', '\u2FFE', '\u2FFF', // ideographic description characters
            '\u31E4', '\u31E5', '\u31EF', // CJK strokes
            '\u1C89', // Cyrillic capital tje
            '\uA7CB', '\uA7CC', '\uA7CE', '\uA7D2', '\uA7D4', '\uA7DA', '\uA7DC', // Latin capital letters
        ];

        [TestMethod]
        public void TransformOutputShouldMatchRecordedHashes() {
            string projectFolder = TestHelper.FindTestProjectFolder();
            string hashPath = Path.Combine(projectFolder, HashFileName);
            string outputsFolder = Path.Combine(projectFolder, OutputsFolderName);
            bool accept = Environment.GetEnvironmentVariable(AcceptVariable) == "1";
            int? recordedVersion = null;
            Dictionary<string, string>? recorded = File.Exists(hashPath) ? ReadHashes(hashPath, out recordedVersion) : null;

            var current = new Dictionary<string, string>(StringComparer.Ordinal);
            var failures = new List<string>();
            var report = new List<string>();
            foreach (var (section, lines) in BuildSections()) {
                string hash = Hash(lines);
                current[section] = hash;
                string? expected = null;
                if (recorded != null && !recorded.TryGetValue(section, out expected)) {
                    failures.Add($"{section}: not in {HashFileName}");
                } else if (expected != null && expected != hash) {
                    failures.Add(DescribeChange(section, lines, Path.Combine(outputsFolder, expected + ".txt.gz"), report));
                }
                SaveOutputs(Path.Combine(outputsFolder, hash + ".txt.gz"), lines);
            }

            if (recorded == null || accept) WriteHashes(hashPath, current);
            if (failures.Count == 0) return;

            string reportPath = Path.Combine(AppContext.BaseDirectory, "transform-output-changes.txt");
            File.WriteAllLines(reportPath, report);
            string message = string.Join(Environment.NewLine, failures) + Environment.NewLine + "Full list: " + reportPath;
            if (recordedVersion == Transform.OutputVersion) {
                message += Environment.NewLine + $"Output changed under the recorded Transform.OutputVersion {recordedVersion}; "
                    + "bump OutputVersion before accepting, unless that version is still unreleased.";
            }
            if (accept) Assert.Inconclusive("The changed hashes were accepted." + Environment.NewLine + message);
            Assert.Fail(message + Environment.NewLine + $"If the changes are intended, set {AcceptVariable}=1 and run again to record them.");
        }

        // Generates each section's input<TAB>output lines, in a fixed order.
        private static IEnumerable<(string Section, List<string> Lines)> BuildSections() {
            foreach (DigitHandling digits in Enum.GetValues<DigitHandling>()) {
                var lines = new List<string>(63_488);
                for (int c = 0; c <= char.MaxValue; c++) {
                    if (char.IsSurrogate((char)c) || NewerThanNet8.Contains((char)c)) continue;
                    // Letters and a digit around the char, and the char twice, to show how it joins neighbors
                    string input = "Ab" + (char)c + "9x" + (char)c;
                    lines.Add(Line(input, () => input.NormalizeString(digits)));
                }
                // Unpaired surrogates, and pairs for a letter and an emoji outside the BMP
                foreach (string input in new[] { "Ab\uD800 9x\uDC00", "\uDC00\uD800", "Ab\U00020000 9x\U0001F600" }) {
                    lines.Add(Line(input, () => input.NormalizeString(digits)));
                }
                yield return ($"NormalizeString digitHandling={digits}", lines);
            }

            var words = new List<string>();
            AddAllStrings("abcdefghijklmnopqrstuvwxyz", 4, "", words);
            yield return ("SimplifiedWord", words.Select(w => Line(w, () => w.SimplifiedWord())).ToList());

            // Short strings with spaces cover word splitting; every 1 to 3 word combination of NameWords covers
            // each particle, prefix, and abd rule next to every other kind of word, in every position
            var names = BuildStandardizeNames();
            yield return ("StandardizeName",
                names.Select(n => Line(n, () => n.StandardizeName())).ToList());
        }

        [TestMethod]
        public void StandardizeNameShouldBeStrictlyIdempotent() {
            // Check every 1..3 char string and every 1..3 word combination of NameWords.
            foreach (string input in BuildStandardizeNames()) {
                string pass1 = input.StandardizeName()!;
                string pass2 = pass1.StandardizeName()!;
                Assert.AreEqual(pass1, pass2, $"Not idempotent: '{input}' -> '{pass1}' -> '{pass2}'");
            }

            // Separate 4-word idempotency loop over particle, prefix, and abd triggers to cover 4-token
            // lookahead and overlap sequences ("st van de la", "mc van de la", "van de la cruz", etc.)
            // without bloating the hashed corpus.
            string[] fourWordTokens = [
                "van", "von", "de", "la", "los", "las", "der", "den", "mc", "st",
                "dela", "vander", "vande", "al", "abd", "abdur", "allah", "cruz",
            ];
            Span<char> buf1 = stackalloc char[128];
            Span<char> buf2 = stackalloc char[128];
            foreach (string w1 in fourWordTokens) {
                foreach (string w2 in fourWordTokens) {
                    foreach (string w3 in fourWordTokens) {
                        foreach (string w4 in fourWordTokens) {
                            string input = w1 + " " + w2 + " " + w3 + " " + w4;
                            Assert.IsTrue(Transform.TryStandardizeName(input.AsSpan(), buf1, out int len1));
                            ReadOnlySpan<char> pass1 = buf1.Slice(0, len1);
                            Assert.IsTrue(Transform.TryStandardizeName(pass1, buf2, out int len2));
                            ReadOnlySpan<char> pass2 = buf2.Slice(0, len2);
                            if (!pass1.SequenceEqual(pass2)) {
                                Assert.Fail($"Not idempotent: '{input}' -> '{new string(pass1)}' -> '{new string(pass2)}'");
                            }
                        }
                    }
                }
            }
        }

        // Builds the 1..3 char and 1..3 word StandardizeName corpus in a fixed order.
        private static List<string> BuildStandardizeNames() {
            var names = new List<string>();
            AddAllStrings("abcdefghijklmnopqrstuvwxyz ", 3, "", names);
            foreach (string w1 in NameWords) {
                names.Add(w1);
                foreach (string w2 in NameWords) {
                    names.Add(w1 + " " + w2);
                    foreach (string w3 in NameWords) names.Add(w1 + " " + w2 + " " + w3);
                }
            }
            return names;
        }

        // Words that StandardizeName rules react to, plus ordinary words and initials to combine them with.
        // Changing this list changes the StandardizeName hash.
        private static readonly string[] NameWords = [
            // particles and prefixes
            "van", "von", "de", "da", "di", "du", "la", "le", "al", "el", "del", "san", "mac", "dela", "delos",
            "delas", "della", "santa", "vander", "vanden", "vande", "vonder", "mc", "st",
            // compound second words, and split forms
            "der", "den", "los", "las", "derpool", "lacruz",
            // abd forms and the words they combine with
            "abd", "adb", "abdul", "abdel", "abdur", "abdus", "abdoul", "abdou", "abdi", "abdelrahman",
            "abdurrahman", "abdullah", "abduallah", "abdiallah", "allah", "lah", "ellah", "ar", "as", "us",
            "ash", "rahman", "salam", "shakur",
            // ordinary words and initials
            "cruz", "maria", "x",
        ];

        // Adds every string of 1 to maxLength chars from alphabet, in a fixed order.
        private static void AddAllStrings(string alphabet, int maxLength, string prefix, List<string> strings) {
            foreach (char c in alphabet) {
                string s = prefix + c;
                strings.Add(s);
                if (s.Length < maxLength) AddAllStrings(alphabet, maxLength, s, strings);
            }
        }

        // Formats one result line; an exception is recorded as part of the output.
        private static string Line(string input, Func<string?> transform) {
            string output;
            try {
                output = transform() ?? "(null)";
            } catch (Exception e) {
                output = "(" + e.GetType().Name + ")";
            }
            return Escape(input) + "\t" + Escape(output);
        }

        // Escapes control chars, backslash, and non-ASCII chars as \uXXXX, so each line is plain readable ASCII.
        private static string Escape(string s) {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) {
                if (c >= ' ' && c < 0x7F && c != '\\') sb.Append(c);
                else sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static string Hash(List<string> lines) {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (string line in lines) hash.AppendData(Encoding.UTF8.GetBytes(line + "\n"));
            return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        }

        // Lists the inputs whose output differs from the saved outputs of the recorded hash, shortest
        // inputs first, and returns a summary with the first few examples.
        private static string DescribeChange(string section, List<string> lines, string savedPath, List<string> report) {
            if (!File.Exists(savedPath)) {
                return $"{section}: output changed, but the outputs of the recorded hash weren't saved, so the changed inputs "
                    + "can't be listed. To list them: stash your changes (git stash), run this test to save the recorded "
                    + "outputs, restore your changes (git stash pop), and run it again.";
            }
            List<string> saved = ReadOutputs(savedPath);
            if (saved.Count != lines.Count) {
                return $"{section}: output changed, and the saved outputs have {saved.Count} lines instead of {lines.Count}, "
                    + "so the inputs themselves changed and can't be compared.";
            }
            var changes = new List<(string Input, string Old, string New)>();
            for (int i = 0; i < lines.Count; i++) {
                if (saved[i] == lines[i]) continue;
                int tab = lines[i].IndexOf('\t');
                changes.Add((lines[i].Substring(0, tab), saved[i].Substring(saved[i].IndexOf('\t') + 1), lines[i].Substring(tab + 1)));
            }
            changes.Sort((a, b) => (a.Input.Length != b.Input.Length) ? a.Input.Length - b.Input.Length : string.CompareOrdinal(a.Input, b.Input));
            var formatted = changes.Select(c => $"  \"{c.Input}\": \"{c.Old}\" -> \"{c.New}\"").ToList();
            report.Add($"{section}: {changes.Count} inputs changed");
            report.AddRange(formatted);
            return $"{section}: {changes.Count} inputs changed, for example:" + Environment.NewLine
                + string.Join(Environment.NewLine, formatted.Take(ExamplesPerSection));
        }

        // Saves a section's outputs under their hash, whether or not it matches, so the outputs of another
        // machine (such as a CI artifact) can be compared with these. It's only a cache, so a failure to write
        // (such as the net8.0 and net10.0 test runs saving the same file at once) is ignored.
        private static void SaveOutputs(string path, List<string> lines) {
            if (File.Exists(path)) return;
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var writer = new StreamWriter(new GZipStream(File.Create(temp), CompressionLevel.Optimal), new UTF8Encoding(false))) {
                    foreach (string line in lines) writer.Write(line + "\n");
                }
                File.Move(temp, path, overwrite: true);
            } catch (IOException) {
            }
        }

        private static List<string> ReadOutputs(string path) {
            var lines = new List<string>();
            using var reader = new StreamReader(new GZipStream(File.OpenRead(path), CompressionMode.Decompress), Encoding.UTF8);
            while (reader.ReadLine() is string line) lines.Add(line);
            return lines;
        }

        // Reads section<TAB>hash lines, and the Transform.OutputVersion from the header line.
        private static Dictionary<string, string> ReadHashes(string path, out int? version) {
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            version = null;
            foreach (string line in File.ReadLines(path)) {
                if (line.StartsWith(VersionHeader, StringComparison.Ordinal)) {
                    version = int.Parse(line.AsSpan(VersionHeader.Length), CultureInfo.InvariantCulture);
                    continue;
                }
                int tab = line.IndexOf('\t');
                if (tab >= 0) hashes[line.Substring(0, tab)] = line.Substring(tab + 1);
            }
            return hashes;
        }

        // Writes the hashes through a temporary file because the net8.0 and net10.0 test runs can record at once.
        private static void WriteHashes(string path, Dictionary<string, string> hashes) {
            var text = new StringBuilder();
            text.Append(VersionHeader).Append(Transform.OutputVersion.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var (section, hash) in hashes) text.Append(section).Append('\t').Append(hash).Append('\n');
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temp, text.ToString(), new UTF8Encoding(false));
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
