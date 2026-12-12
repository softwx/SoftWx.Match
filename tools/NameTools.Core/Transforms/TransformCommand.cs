// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Text;

namespace SoftWx.Match {
    /// <summary>One string to transform, and the kind of name it is.</summary>
    /// <param name="Part">The kind of name.</param>
    /// <param name="Text">The name as given.</param>
    public sealed record TransformName(NamePart Part, string Text);

    /// <summary>What a <c>transform</c> command line asks for.</summary>
    /// <param name="Names">The names to transform, in the order given.</param>
    /// <param name="Help">Show the usage text (<c>-h</c>).</param>
    public sealed record TransformRequest(IReadOnlyList<TransformName> Names, bool Help);

    /// <summary>The command-line side of the <c>transform</c> tool: parses its arguments and formats its
    /// output, so the console app only reads and writes lines.</summary>
    public static class TransformCommand {
        /// <summary>The usage text.</summary>
        public const string Usage = """
            Shows what the SoftWx.Match Transform functions make of person names.

            Usage: transform "full name" ["another full name" ...]
                   transform -g"given names" -f"family names" [...]
                   transform                    (one line at a time from the keyboard or a pipe)

              -g, --given NAME   Given names (first and middle names).
              -f, --family NAME  Family names. Standardizing joins particles such as "de la cruz".
              -h, --help         Show this text.

            Each name, full, given or family, is transformed on its own, in the order given, and shown
            in four lines: the name as given (full name=, given= or family=), its normalized and
            standardized forms, and the SimplifiedWord key of each word (simplifiedWords=). A full
            name is standardized with the given-name rules, so give the family names with -f when
            particles matter. Quote a name that has spaces: each argument is one name.
            A line read from the keyboard or a pipe is one full name, unless it has options or quotes:
            then it takes the same arguments as the command line. Type exit to stop.
            """;

        /// <summary>Parses command-line arguments.</summary>
        /// <param name="args">The arguments. Each argument that is not an option is one full name; each
        /// <c>-g</c> or <c>-f</c> value is one given or family name. Any number of each may be given, mixed.</param>
        /// <param name="request">The parsed request, when parsing succeeds.</param>
        /// <param name="error">Why parsing failed, when it fails.</param>
        /// <returns><see langword="true"/> if the arguments are valid.</returns>
        public static bool TryParse(IReadOnlyList<string> args, out TransformRequest request, out string? error) {
            ArgumentNullException.ThrowIfNull(args);
            request = new TransformRequest([], false);
            List<TransformName> names = [];
            bool help = false;
            for (int i = 0; i < args.Count; i++) {
                string arg = args[i];
                if (arg is "-h" or "--help" or "/?") {
                    help = true;
                } else if (TryGetValue(args, ref i, "-g", "--given", out string? value, out error)) {
                    if (error != null) return false;
                    names.Add(new TransformName(NamePart.Given, value!));
                } else if (TryGetValue(args, ref i, "-f", "--family", out value, out error)) {
                    if (error != null) return false;
                    names.Add(new TransformName(NamePart.Family, value!));
                } else if (arg.Length > 1 && arg[0] == '-') {
                    error = $"Unknown option {arg}.";
                    return false;
                } else {
                    names.Add(new TransformName(NamePart.Full, arg));
                }
            }
            request = new TransformRequest(names, help);
            error = null;
            return true;
        }

        /// <summary>Parses a typed or piped line. A line with no options and no quotes is one full name, so
        /// <c>María Portillo-Gómez</c> needs no quotes; otherwise it is split like a command line
        /// (<see cref="SplitLine"/>) and parsed with <see cref="TryParse"/>.</summary>
        /// <param name="line">The line.</param>
        /// <param name="request">The parsed request, when parsing succeeds.</param>
        /// <param name="error">Why parsing failed, when it fails.</param>
        /// <returns><see langword="true"/> if the line is valid.</returns>
        public static bool TryParseLine(string line, out TransformRequest request, out string? error) {
            ArgumentNullException.ThrowIfNull(line);
            string trimmed = line.Trim();
            if (trimmed.Length == 0) return TryParse([], out request, out error);
            bool commandLike = trimmed[0] == '-' || trimmed == "/?" || trimmed.Contains('"', StringComparison.Ordinal);
            return TryParse(commandLike ? SplitLine(trimmed) : [trimmed], out request, out error);
        }

        /// <summary>Splits a typed or piped line into arguments, the way a shell would: on spaces, with
        /// double quotes keeping spaces inside an argument (<c>-g"Mary Ann"</c>).</summary>
        /// <param name="line">The line to split.</param>
        /// <returns>The arguments, quotes removed.</returns>
        public static IReadOnlyList<string> SplitLine(string line) {
            ArgumentNullException.ThrowIfNull(line);
            List<string> args = [];
            var current = new StringBuilder();
            // Track whether any character or quote was seen so empty quotes ("") still produce an argument.
            bool inQuotes = false, any = false;
            foreach (char c in line) {
                if (c == '"') {
                    inQuotes = !inQuotes;
                    any = true;
                } else if (char.IsWhiteSpace(c) && !inQuotes) {
                    if (any) args.Add(current.ToString());
                    current.Clear();
                    any = false;
                } else {
                    current.Append(c);
                    any = true;
                }
            }
            if (any) args.Add(current.ToString());
            return args;
        }

        /// <summary>Transforms each name of the request, in order.</summary>
        /// <param name="request">The request.</param>
        /// <returns>One result per name.</returns>
        public static IReadOnlyList<NameTransformResult> Run(TransformRequest request) {
            ArgumentNullException.ThrowIfNull(request);
            var results = new NameTransformResult[request.Names.Count];
            for (int i = 0; i < results.Length; i++) results[i] = NameTransform.Apply(request.Names[i].Text, request.Names[i].Part);
            return results;
        }

        /// <summary>Formats results as output lines, four for each name: the original text, labeled
        /// <c>full name=</c>, <c>given=</c> or <c>family=</c>, then <c>normalized=</c>, <c>standardized=</c>
        /// and <c>simplifiedWords=</c>.</summary>
        /// <param name="results">The results to format.</param>
        /// <returns>The output lines.</returns>
        public static IReadOnlyList<string> Format(IReadOnlyList<NameTransformResult> results) {
            ArgumentNullException.ThrowIfNull(results);
            List<string> lines = [];
            foreach (var r in results) {
                string label = r.Part switch { NamePart.Given => "given", NamePart.Family => "family", _ => "full name" };
                lines.Add($"{label}={r.Text}");
                lines.Add($"normalized={r.Normalized}");
                lines.Add($"standardized={r.Standardized}");
                lines.Add($"simplifiedWords={string.Join(", ", r.SimplifiedWords)}");
            }
            return lines;
        }

        // Reads an option's value: attached (-gMaria, --given=Maria) or the next argument (-g Maria).
        // Returns false if args[i] is not this option; error is set when the value is missing, including
        // when the next argument is another option (as when -g"" reaches the program as a bare -g).
        private static bool TryGetValue(IReadOnlyList<string> args, ref int i, string shortName, string longName,
                out string? value, out string? error) {
            string arg = args[i];
            value = null;
            error = null;
            if (arg == shortName || arg == longName) {
                if (i + 1 >= args.Count || (args[i + 1].Length > 1 && args[i + 1][0] == '-')) {
                    error = $"{arg} needs a name after it.";
                    return true;
                }
                value = args[++i];
            } else if (arg.StartsWith(shortName, StringComparison.Ordinal) && !arg.StartsWith("--", StringComparison.Ordinal)) {
                value = arg[shortName.Length..];
            } else if (arg.StartsWith(longName + "=", StringComparison.Ordinal)) {
                value = arg[(longName.Length + 1)..];
            } else {
                return false;
            }
            return true;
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
