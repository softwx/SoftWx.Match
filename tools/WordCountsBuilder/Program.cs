// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace SoftWx.Match {
    /// <summary>Command line: <c>WordCountsBuilder &lt;names.csv&gt; &lt;wordcounts.csv&gt; [--min-total N]</c>.</summary>
    internal static class Program {
        private const string Usage = """
            Builds a word counts file (word,given,family) from a CSV of person names.

            Usage: WordCountsBuilder <names.csv> <wordcounts.csv> [--min-total N]

              names.csv       A CSV with a header row that has givenNames and familyNames columns
                              (other columns are ignored). One row per person.
              wordcounts.csv  The file to create or overwrite.
              --min-total N   Leave out words whose given plus family count is below N (default 1).

            Each name is normalized and standardized with the SoftWx.Match Transform functions
            (family names as family names), then split on spaces. A word counts once per person
            per field. The placeholders NMN and NMI are skipped; suffixes such as JR are kept.
            """;

        // Exit codes: 0 = success, 1 = runtime or file error, 2 = invalid usage or arguments.
        private static int Main(string[] args) {
            if (args.Length is not (2 or 4) || (args.Length == 4 && args[2] != "--min-total")
                    || args[0] is "-h" or "--help" or "/?") {
                Console.Error.WriteLine(Usage);
                return 2;
            }
            long minTotal = 1;
            if (args.Length == 4 && (!long.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out minTotal) || minTotal < 1)) {
                Console.Error.WriteLine($"--min-total must be a whole number of 1 or more, not {args[3]}.");
                return 2;
            }
            string input;
            string output;
            try {
                input = Path.GetFullPath(args[0]);
                output = Path.GetFullPath(args[1]);
            } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) {
                Console.Error.WriteLine($"The path is not valid: {ex.Message}");
                return 2;
            }
            if (!File.Exists(input)) {
                Console.Error.WriteLine($"The names file {input} does not exist.");
                return 1;
            }
            if (DefaultFiles.SamePath(input, output)) {
                Console.Error.WriteLine("The output file must not be the names file.");
                return 2;
            }
            try {
                var watch = Stopwatch.StartNew();
                var s = WordCountsBuilder.BuildFile(input, output, minTotal);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"Read {s.People:N0} people from {input}"));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"Wrote {s.WordsWritten:N0} of {s.Words:N0} words to {output} in {watch.Elapsed.TotalSeconds:0.0} s"));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"People with no given words: {s.NoGivenWords:N0}; no family words: {s.NoFamilyWords:N0}; placeholders skipped: {s.PlaceholdersSkipped:N0}"));
                return 0;
            } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException) {
                Console.Error.WriteLine($"Error: {ex.Message}");
                return 1;
            }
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
