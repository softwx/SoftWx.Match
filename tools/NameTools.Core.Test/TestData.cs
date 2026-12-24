// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match {
    /// <summary>Data files the tests use.</summary>
    internal static class TestData {
        /// <summary>The US Census word counts in the repository's Data folder. Tests that check counts or
        /// populations use these, whatever the apps' default word counts are.</summary>
        public static string CensusPath { get; } = DataFolder.Find(WordCounts.CensusFileName)
            ?? throw new System.IO.FileNotFoundException($"No {DataFolder.Name}/{WordCounts.CensusFileName} above the test's build folder.");
    }
}
