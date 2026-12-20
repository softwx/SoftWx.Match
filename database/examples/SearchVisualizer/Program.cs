// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using Avalonia;

namespace SoftWx.Match.SearchVisualizer {
    /// <summary>Desktop entry point for <c>SearchVisualizer</c>.</summary>
    internal static class Program {
        /// <summary>Optional <c>--db</c> path parsed from command-line arguments.</summary>
        internal static string? StartupDatabaseArg { get; private set; }

        [STAThread]
        public static void Main(string[] args) {
            StartupDatabaseArg = ParseDbArgument(args);
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        /// <summary>Builds the Avalonia application (also used by the IDE designer).</summary>
        public static AppBuilder BuildAvaloniaApp() =>
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();

        private static string? ParseDbArgument(string[] args) {
            for (int i = 0; i < args.Length; i++) {
                if (string.Equals(args[i], "--db", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) {
                    return args[i + 1];
                }
                if (!args[i].StartsWith('-') && i == 0) {
                    return args[i];
                }
            }
            return null;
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

