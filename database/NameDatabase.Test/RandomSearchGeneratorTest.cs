// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SoftWx.Match.PersonSearch;
using SoftWx.Match.SearchVisualizer;
using SoftWx.Match.SearchVisualizer.Sqlite;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for the mix of errors that Random Search makes.</summary>
    [TestClass]
    public sealed class RandomSearchGeneratorTest {
        private const int Searches = 2_000;

        [TestMethod]
        public void AboutOneSearchInNineHasADifferentBirthdate() {
            var birthdate = new DateOnly(1984, 5, 17);
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxRandomSearchTest{Guid.NewGuid():N}.db");
            try {
                using (var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False")) {
                    connection.Open();
                    Script.Run(connection, Script.Read(Path.Combine("sqlite", "schema.sql")));
                    new PersonNameDatabase(connection, DatabaseKind.Sqlite).AddPerson(birthdate, "Robert James", "Miller");
                }

                using var database = new SqliteVisualizerDatabase(dbPath, null);
                SearchParameters parameters = SearchParameters.CreateDefault();
                var random = new Random(7);
                int changedBirthdates = 0;
                for (int i = 0; i < Searches; i++) {
                    RandomSearchSample sample = RandomSearchGenerator.Generate(database, parameters, random);
                    Assert.IsNotNull(sample.MangledQuery.Birthdate);
                    Assert.AreNotEqual(0, sample.AppliedManglings.Count, "Nothing was changed.");
                    if (sample.MangledQuery.Birthdate != birthdate) changedBirthdates++;
                }
                double share = (double)changedBirthdates / Searches;
                Assert.IsTrue(share is > 0.09 and < 0.145, $"{share:P1} of the searches have a different birthdate.");
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }
    }
}
