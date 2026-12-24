// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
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
