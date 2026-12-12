// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Text;

namespace SoftWx.Match {
    /// <summary>Command line: <c>transform "full name" ...</c> or <c>transform -g"given" -f"family" ...</c>;
    /// with no names, reads one line at a time from the keyboard or a pipe.</summary>
    internal static class Program {
        // Exit codes: 0 = success, 2 = invalid arguments.
        private static int Main(string[] args) {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (Console.IsInputRedirected) {
                Console.InputEncoding = new UTF8Encoding(false);
            } else if (OperatingSystem.IsWindows()) {
                // UTF-16 makes .NET read the Windows console with ReadConsoleW, which handles any letter.
                Console.InputEncoding = Encoding.Unicode;
            }

            if (!TransformCommand.TryParse(args, out var request, out string? error)) {
                Console.Error.WriteLine(error);
                Console.Error.WriteLine("Use transform -h for help.");
                return 2;
            }
            if (request.Help) {
                Console.WriteLine(TransformCommand.Usage);
                return 0;
            }
            if (request.Names.Count > 0) {
                Write(request);
                return 0;
            }
            return ReadLines();
        }

        // Transforms each line's names until the input ends or the user types exit. A line takes the same
        // arguments as the command line.
        private static int ReadLines() {
            bool interactive = !Console.IsInputRedirected;
            if (interactive) Console.WriteLine("Type a name, or -g\"given\" -f\"family\" (exit to stop).");
            int status = 0;
            while (true) {
                if (interactive) Console.Write("> ");
                string? line = Console.ReadLine();
                if (line == null || (interactive && line.Trim() is "exit" or "quit")) break;
                if (!TransformCommand.TryParseLine(line, out var request, out string? error)) {
                    Console.Error.WriteLine(error);
                    status = 2;
                    continue;
                }
                if (request.Help) {
                    Console.WriteLine(TransformCommand.Usage);
                    continue;
                }
                Write(request);
            }
            return status;
        }

        private static void Write(TransformRequest request) {
            foreach (string line in TransformCommand.Format(TransformCommand.Run(request))) {
                Console.WriteLine(line);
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
