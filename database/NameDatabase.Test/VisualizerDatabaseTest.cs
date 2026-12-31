// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SoftWx.Match.SearchVisualizer.Sqlite;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for the queries that SearchVisualizer adds to a search database.</summary>
    [TestClass]
    public sealed class VisualizerDatabaseTest {
        [TestMethod]
        [DataRow("Cultural,Nickname,Spelling", 10, "isabella Cultural;betty Group;beth Group")]
        [DataRow("Cultural,Nickname,Spelling", 2, "isabella Cultural;betty Group")]
        [DataRow("Spelling", 10, "isabella Spelling")]
        [DataRow("Nickname", 10, "")]
        [DataRow("", 10, "")]
        public void GroupVariantsListEachWordOnceWithTheReasonOfItsBestLink(string reasons, int limit, string expected) {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxVariantsTest{Guid.NewGuid():N}.db");
            try {
                using (var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False")) {
                    connection.Open();
                    Script.Run(connection, Script.Read(Path.Combine("sqlite", "schema.sql")));
                    var names = new PersonNameDatabase(connection, DatabaseKind.Sqlite);
                    foreach (string given in new[] { "Isabel", "Isabella", "Betty", "Beth", "Carlos" }) names.AddPerson(null, given, "");
                    // Isabella is linked to Isabel directly for two reasons, one of them more similar than the other.
                    // Betty and Beth are linked to her only through Elizabeth, for a different reason on each side.
                    Script.Run(connection, $"""
                        INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed) VALUES
                            ('{Key("elizabeth")}', '{Key("isabel")}', 0.85, 'Cultural', '2026-01-01'),
                            ('{Key("elizabeth")}', '{Key("betty")}', 0.90, 'Nickname', '2026-01-01'),
                            ('{Key("elizabeth")}', '{Key("beth")}', 0.90, 'Nickname', '2026-01-01'),
                            ('{Key("isabel")}', '{Key("isabella")}', 0.95, 'Cultural', '2026-01-01'),
                            ('{Key("isabella")}', '{Key("isabel")}', 0.80, 'Spelling', '2026-01-01');
                        UPDATE NameWord SET Frequency = 30 WHERE Word = 'isabella';
                        UPDATE NameWord SET Frequency = 20 WHERE Word = 'betty';
                        UPDATE NameWord SET Frequency = 10 WHERE Word = 'beth';
                        """);
                }

                using var database = new SqliteVisualizerDatabase(dbPath, null);
                var variants = database.GetGroupVariants(
                    Key("isabel"), "isabel", reasons.Split(',', StringSplitOptions.RemoveEmptyEntries), limit);
                Assert.AreEqual(expected, string.Join(";", variants.Select(v => $"{v.Word} {v.Reason}")));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void SpellingVariantsLeaveOutWordsTooShortToMatchBySimplifiedKey() {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxVariantsTest{Guid.NewGuid():N}.db");
            try {
                using (var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False")) {
                    connection.Open();
                    Script.Run(connection, Script.Read(Path.Combine("sqlite", "schema.sql")));
                    var names = new PersonNameDatabase(connection, DatabaseKind.Sqlite);
                    foreach (string given in new[] { "An", "Ann", "Anh", "Carlos" }) names.AddPerson(null, given, "");
                }

                using var database = new SqliteVisualizerDatabase(dbPath, null);
                Assert.AreEqual(Key("an"), Key("ann"), "The test needs these to have the same key.");
                CollectionAssert.AreEqual(new[] { "anh" }, database.GetSpellingVariants(Key("ann"), "ann", 10));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        private static string Key(string word) => PersonNameDatabase.SimplifiedKey(word);
    }
}
