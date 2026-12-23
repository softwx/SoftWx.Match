// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;

namespace SoftWx.Match.Examples {
    // Finds the example database for PersonBuilder and SearchVisualizer. This file is compiled into both apps.
    internal static class ExampleDatabasePath {
        // Used when no path is given and the environment variable is not set.
        public const string DefaultFileName = "people.db";

        // Environment variable that overrides the default database path.
        public const string EnvVarName = "SOFTWX_EXAMPLE_DB";

        // Returns the full path from the command line, else the environment variable, else people.db next to the
        // running program. envPath stands in for the environment variable in tests.
        public static string Resolve(string? cliPath, string? envPath = null) {
            if (!string.IsNullOrWhiteSpace(cliPath)) return Path.GetFullPath(cliPath);
            string? env = envPath ?? Environment.GetEnvironmentVariable(EnvVarName);
            if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
            string baseDir = !string.IsNullOrEmpty(AppContext.BaseDirectory)
                ? AppContext.BaseDirectory
                : Environment.CurrentDirectory;
            return Path.GetFullPath(Path.Combine(baseDir, DefaultFileName));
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

