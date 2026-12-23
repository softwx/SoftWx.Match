// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SoftWx.Match.Examples;
using SoftWx.Match.PersonBuilder;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for the <c>PersonBuilder</c> sample database generator.</summary>
    [TestClass]
    public sealed class PersonBuilderTest {
        private static NameDataSources sharedSources = null!;

        [ClassInitialize]
        public static void LoadSourcesOnce(TestContext _) {
            sharedSources = NameDataSources.Load(ExampleDatabase.FindDataFolder(), ExampleDatabase.FindNameDataFolder());
        }

        [TestMethod]
        public void ComputeDateRangeDaysMatchesFivePercentCappedAt100() {
            Assert.AreEqual(1, NameGenerator.ComputeDateRangeDays(1));
            Assert.AreEqual(10, NameGenerator.ComputeDateRangeDays(10));
            Assert.AreEqual(20, NameGenerator.ComputeDateRangeDays(20));
            Assert.AreEqual(20, NameGenerator.ComputeDateRangeDays(100));
            Assert.AreEqual(20, NameGenerator.ComputeDateRangeDays(1_000));
            Assert.AreEqual(20, NameGenerator.ComputeDateRangeDays(2_000));
            Assert.AreEqual(21, NameGenerator.ComputeDateRangeDays(2_001)); // Ceiling keeps average <= 100
            Assert.AreEqual(100, NameGenerator.ComputeDateRangeDays(10_000));
            Assert.AreEqual(5_000, NameGenerator.ComputeDateRangeDays(500_000));
            foreach (int n in new[] { 20, 100, 1_000, 2_000, 2_001, 10_000, 500_000 }) {
                double avg = (double)n / NameGenerator.ComputeDateRangeDays(n);
                Assert.IsTrue(avg <= 100.0 + 1e-9, $"Average {avg} exceeded 100 for count={n}.");
            }
        }

        [TestMethod]
        public void FuzzyBirthdateIsAlwaysValidDistinctAndNotInFuture() {
            var random = new Random(123);
            // Exhaustively test every day across a 20-year span including leap years (1996, 2000, 2004) and 2001..2005.
            DateOnly date = new(1986, 1, 1);
            while (date <= NameGenerator.EndDate) {
                for (int trial = 0; trial < 3; trial++) {
                    DateOnly fuzzy = NameGenerator.CreateFuzzyBirthdate(date, random);
                    Assert.AreNotEqual(date, fuzzy, $"No-op fuzzy birthdate for {date:yyyy-MM-dd}.");
                    Assert.IsTrue(fuzzy <= NameGenerator.EndDate, $"Future fuzzy birthdate {fuzzy:yyyy-MM-dd} from {date:yyyy-MM-dd}.");
                }
                date = date.AddDays(1);
            }
        }

        [TestMethod]
        public void PreStandardizationFormattingRulesRoundTripIdentically() {
            var random = new Random(7);
            foreach ((string ncWord, string accented) in NameGenerator.AccentedForms) {
                Assert.AreEqual(ncWord, Standardize(accented), $"Accented form '{accented}' did not round-trip to '{ncWord}'.");
            }
            foreach ((string ncWord, string apostrophe) in NameGenerator.ApostropheForms) {
                Assert.AreEqual(ncWord, Standardize(apostrophe), $"Apostrophe form '{apostrophe}' did not round-trip to '{ncWord}'.");
            }
            foreach ((string ncWord, string saintRoot) in NameGenerator.SaintNames) {
                foreach (string variant in new[] { $"St. {saintRoot}", $"St {saintRoot}", $"St{saintRoot}" }) {
                    Assert.AreEqual(ncWord, Standardize(variant), $"Saint form '{variant}' did not round-trip to '{ncWord}'.");
                }
            }
            foreach ((string joined, string spaced) in NameGenerator.ParticlePairs) {
                Assert.AreEqual(joined, Standardize(spaced), $"Particle pair '{spaced}' did not round-trip to '{joined}'.");
            }
            foreach (string root in NameGenerator.AbdulRoots) {
                string expected = $"abdul {root.ToLowerInvariant()}";
                for (int i = 0; i < 10; i++) {
                    string formatted = NameGenerator.FormatAbdulName(root, random);
                    Assert.AreEqual(expected, Standardize(formatted), $"Abdul form '{formatted}' did not round-trip to '{expected}'.");
                }
            }
            foreach (string mcWord in new[] { "mcdonald", "mcgee", "mckenzie", "mcintosh", "mclaughlin" }) {
                for (int i = 0; i < 10; i++) {
                    string formatted = NameGenerator.FormatNcWord(mcWord, random);
                    Assert.AreEqual(mcWord, Standardize(formatted), $"Mc form '{formatted}' did not round-trip to '{mcWord}'.");
                }
            }
        }

        [TestMethod]
        public void GenerationIsDeterministicWithFixedSeed() {
            List<GeneratedPerson> run1 = new NameGenerator(sharedSources).Generate(250, seed: 42);
            List<GeneratedPerson> run2 = new NameGenerator(sharedSources).Generate(250, seed: 42);
            Assert.AreEqual(250, run1.Count);
            Assert.AreEqual(run1.Count, run2.Count);
            for (int i = 0; i < run1.Count; i++) {
                Assert.AreEqual(run1[i].Birthdate, run2[i].Birthdate);
                Assert.AreEqual(run1[i].AnchorIndex, run2[i].AnchorIndex);
                Assert.AreEqual(run1[i].Cohort, run2[i].Cohort);
                Assert.AreEqual(run1[i].BirthdateMatch, run2[i].BirthdateMatch);
                CollectionAssert.AreEqual(run1[i].Names, run2[i].Names);
            }
        }

        [TestMethod]
        public void CliValidationRejectsInvalidCountsAndFlags() {
            Assert.IsFalse(Program.TryParseArgs(["0"], out _, out _));
            Assert.IsFalse(Program.TryParseArgs(["-5"], out _, out _));
            Assert.IsFalse(Program.TryParseArgs([(NameGenerator.MaxPeople + 1).ToString(CultureInfo.InvariantCulture)], out _, out _));
            Assert.IsFalse(Program.TryParseArgs(["--bogus"], out _, out _));
            Assert.IsTrue(Program.TryParseArgs(["500", "--seed", "99"], out BuilderOptions? opts, out _));
            Assert.AreEqual(500, opts!.Count);
            Assert.AreEqual(99, opts.Seed);
            Assert.AreEqual(
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "people.db")),
                ExampleDatabasePath.Resolve(null, envPath: ""));
        }

        [TestMethod]
        public void RefusesProtectedPathsAndUnmarkedExternalFilesWithoutForce() {
            string repoRoot = ExampleDatabase.TryFindRepoRoot()!;
            string protectedExample = Path.Combine(repoRoot, "database", "sqlite", "example.db");
            Assert.ThrowsException<InvalidOperationException>(() => ExampleDatabase.ValidateWritableTarget(protectedExample, force: true));
            string protectedSqlServer = Path.Combine(repoRoot, "database", "sqlserver", "test.db");
            Assert.ThrowsException<InvalidOperationException>(() => ExampleDatabase.ValidateWritableTarget(protectedSqlServer, force: true));

            string tempFile = Path.Combine(Path.GetTempPath(), $"SoftWxForeign{Guid.NewGuid():N}.db");
            try {
                File.WriteAllText(tempFile, "not a PersonBuilder database");
                Assert.ThrowsException<InvalidOperationException>(() => ExampleDatabase.ValidateWritableTarget(tempFile, force: false));
                // Passing --force allows overwriting a non-protected external file.
                ExampleDatabase.ValidateWritableTarget(tempFile, force: true);
            } finally {
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [TestMethod]
        public void ConfirmOverwritePromptsOnlyWhenFileExistsWithoutForce() {
            string missingPath = Path.Combine(Path.GetTempPath(), $"SoftWxMissing{Guid.NewGuid():N}.db");
            string existingPath = Path.Combine(Path.GetTempPath(), $"SoftWxExisting{Guid.NewGuid():N}.db");
            try {
                // Missing file proceeds without prompting.
                using (var output = new StringWriter()) {
                    Assert.IsTrue(Program.ConfirmOverwrite(missingPath, force: false, new StringReader(""), output));
                    Assert.AreEqual("", output.ToString());
                }

                File.WriteAllText(existingPath, "existing");

                // --force bypasses prompting even when the file exists.
                using (var output = new StringWriter()) {
                    Assert.IsTrue(Program.ConfirmOverwrite(existingPath, force: true, new StringReader(""), output));
                    Assert.AreEqual("", output.ToString());
                }

                // Empty input, EOF, or 'n' cancels overwrite.
                foreach (string reply in new[] { "", "\n", "n\n", "no\n", "nope\n" }) {
                    using var output = new StringWriter();
                    Assert.IsFalse(Program.ConfirmOverwrite(existingPath, force: false, new StringReader(reply), output));
                    StringAssert.Contains(output.ToString(), "[y/N]");
                    StringAssert.Contains(output.ToString(), "Cancelled.");
                }

                // 'y' or 'yes' (case-insensitive) confirms overwrite.
                foreach (string reply in new[] { "y\n", "Y\n", " yes \n", "YES\n" }) {
                    using var output = new StringWriter();
                    Assert.IsTrue(Program.ConfirmOverwrite(existingPath, force: false, new StringReader(reply), output));
                    StringAssert.Contains(output.ToString(), "[y/N]");
                }
            } finally {
                if (File.Exists(existingPath)) File.Delete(existingPath);
            }
        }

        [TestMethod]
        public void EndToEndBuildProducesValidDatabaseWithCohortsAndTruth() {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxPersonBuilder{Guid.NewGuid():N}.db");
            try {
                var options = new BuilderOptions(Count: 200, DatabasePath: dbPath, Seed: 42, NameDataFolder: null, Force: true, ShowHelp: false);
                using var log = new StringWriter();
                Program.Build(options, log, sharedSources);

                // Subsequent overwrite without --force succeeds because the generated DB carries the application_id marker.
                ExampleDatabase.ValidateWritableTarget(dbPath, force: false);

                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder {
                    DataSource = dbPath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString());
                conn.Open();

                Assert.AreEqual("ok", QueryScalar(conn, "PRAGMA integrity_check"));
                Assert.AreEqual(0L, QueryInt64(conn, "SELECT COUNT(*) FROM pragma_foreign_key_check"));
                Assert.AreEqual(200L, QueryInt64(conn, "SELECT COUNT(*) FROM Person"));
                Assert.AreEqual(0L, QueryInt64(conn, "SELECT COUNT(*) FROM Person WHERE Birthdate IS NULL"));
                Assert.AreEqual(0L, QueryInt64(conn, "SELECT COUNT(*) FROM PersonName WHERE NeedsUpdate <> 0"));
                Assert.IsTrue(QueryInt64(conn, "SELECT COUNT(*) FROM PersonName") > 200, "Expected multi-name people.");
                Assert.AreEqual(0L, QueryInt64(conn, """
                    SELECT COUNT(*) FROM PersonName pn
                    WHERE NOT EXISTS (SELECT 1 FROM PersonNameToNameWord nw WHERE nw.PersonNameId = pn.PersonNameId)
                    """));
                Assert.IsTrue(QueryInt64(conn, "SELECT COUNT(*) FROM SimplifiedNameGroup") > 500, "Expected Data/namegroups.csv loaded.");
                Assert.AreEqual(50L, QueryInt64(conn, "SELECT COUNT(*) FROM PersonBuilderTruth")); // 25% of 200
                Assert.IsTrue(QueryInt64(conn, "SELECT COUNT(DISTINCT Cohort) FROM PersonBuilderTruth") >= 5);
                Assert.IsTrue(QueryInt64(conn, "SELECT COUNT(*) FROM NameWord WHERE Frequency > 0") > 50);
                // Generational suffixes belong in GivenNames (NameType = 1), never FamilyNames (except full transpositions).
                Assert.AreEqual(0L, QueryInt64(conn, """
                    SELECT COUNT(*) FROM PersonNameToNameWord nw
                    JOIN NameWord w ON w.NameWordId = nw.NameWordId
                    JOIN PersonName pn ON pn.PersonNameId = nw.PersonNameId
                    LEFT JOIN PersonBuilderTruth t ON t.PersonId = pn.PersonId
                    WHERE nw.NameType = 2 AND w.Word IN ('jr', 'sr', 'ii', 'iii', 'iv')
                      AND (t.Cohort IS NULL OR t.Cohort <> 'FullTransposition')
                    """));

                // PersonNameDatabase accepts the built database with zero settings mismatch.
                _ = new PersonNameDatabase(conn, DatabaseKind.Sqlite);
            } finally {
                SqliteConnection.ClearAllPools();
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void MalformedNameGroupsCsvPreservesExistingDatabase() {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxPreserveDb{Guid.NewGuid():N}.db");
            string badCsv = Path.Combine(Path.GetTempPath(), $"SoftWxBadGroups{Guid.NewGuid():N}.csv");
            try {
                File.WriteAllText(dbPath, "original-db-sentinel");
                File.WriteAllText(badCsv, "main,simplified,similarity,reason,main_example,example,note,reviewed\nfoo,bar,notanumber,Spelling,,,,\n");

                Assert.ThrowsException<InvalidDataException>(() =>
                    ExampleDatabase.CreateFreshDatabase(dbPath, badCsv, force: true));
                Assert.IsTrue(File.Exists(dbPath), "Existing database file must not be deleted when CSV validation fails.");
                Assert.AreEqual("original-db-sentinel", File.ReadAllText(dbPath));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
                if (File.Exists(badCsv)) File.Delete(badCsv);
            }
        }

        private static string Standardize(string text) =>
            text.NormalizeString(DigitHandling.CommonTypos).StandardizeName();

        private static string QueryScalar(SqliteConnection conn, string sql) {
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
        }

        private static long QueryInt64(SqliteConnection conn, string sql) {
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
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

