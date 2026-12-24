// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using Avalonia;

namespace SoftWx.Match.SearchVisualizer {
    internal static class Program {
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
            if (args.Length > 0 && !args[0].StartsWith('-')) {
                return args[0];
            }
            for (int i = 0; i < args.Length - 1; i++) {
                if (string.Equals(args[i], "--db", StringComparison.OrdinalIgnoreCase)) {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
