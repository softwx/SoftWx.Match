// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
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
        private const int SamplePeople = 50_000;

        private static NameDataSources sharedSources = null!;
        private static List<GeneratedPerson> samplePeople = null!;

        [ClassInitialize]
        public static void LoadSourcesOnce(TestContext _) {
            sharedSources = NameDataSources.Load(ExampleDatabase.FindDataFolder());
            samplePeople = new NameGenerator(sharedSources).Generate(SamplePeople, seed: 7);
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
            foreach (string root in AbdulNames.TheophoricRoots.SelectMany(spellings => spellings)) {
                string expected = $"abdul {root.ToLowerInvariant()}";
                for (int i = 0; i < 50; i++) {
                    string formatted = AbdulNames.Format(root, random);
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
        public void NoWordIsAllCapitals() {
            foreach ((string given, string family) in samplePeople.SelectMany(person => person.Names)) {
                foreach (string word in $"{given} {family}".Split(' ', '-')) {
                    string letters = string.Concat(word.Where(char.IsLetter));
                    if (letters.Length < 2 || letters is "II" or "III" or "IV") continue;
                    Assert.IsFalse(letters.All(char.IsUpper), $"'{word}' is all capitals in '{given} | {family}'.");
                }
            }
        }

        [TestMethod]
        public void NearDuplicatesNeverRepeatTheOriginalName() {
            foreach (GeneratedPerson person in samplePeople) {
                if (person.AnchorIndex is not int anchorIndex) continue;
                Assert.AreNotEqual(samplePeople[anchorIndex].Names[0], person.Names[0], $"{person.Cohort} changed nothing.");
            }
        }

        [TestMethod]
        public void ConflictingFamilyNamesReplaceTheWholeLastPart() {
            // "St. Martin" is one part, so replacing only "Martin" would make up a name such as "St. Lopez".
            int changedCount = 0;
            foreach (GeneratedPerson person in samplePeople.Where(person => person.Cohort == "ConflictingComponent")) {
                string family = person.Names[0].FamilyNames, originalFamily = samplePeople[person.AnchorIndex!.Value].Names[0].FamilyNames;
                if (family == originalFamily || ArabicNames.IsArabicFamilyName(originalFamily)) continue;
                string[] originalParts = NameUnits.Split(originalFamily, splitHyphens: true);
                Assert.IsTrue(originalParts.Length >= 2, $"'{originalFamily}' is one part, but became '{family}'.");
                string keptParts = string.Join(' ', originalParts[..^1]) + " ";
                Assert.IsTrue(family.StartsWith(keptParts, StringComparison.Ordinal), $"'{originalFamily}' became '{family}'.");
                changedCount++;
            }
            Assert.IsTrue(changedCount > 0, "No family name was changed.");
        }

        [TestMethod]
        public void ConflictingCopiesAreMadeOnlyFromNamesWithAPartToReplace() {
            // With one given name and one family name, there is nothing to replace that leaves the rest of the name the same.
            // Abdul names and Arabic family names are different: part of the one name is replaced.
            foreach (GeneratedPerson person in samplePeople.Where(person => person.Cohort == "ConflictingComponent")) {
                (string given, string family) = samplePeople[person.AnchorIndex!.Value].Names[0];
                if (AbdulNames.GetRoot(given) != null || ArabicNames.IsArabicFamilyName(family)) continue;
                int partCount = NameUnits.Split(given, splitHyphens: false).Length + NameUnits.Split(family, splitHyphens: true).Length;
                Assert.IsTrue(partCount > 2, $"'{given} | {family}' became '{person.Names[0].GivenNames} | {person.Names[0].FamilyNames}'.");
            }
        }

        [TestMethod]
        public void AbdulIsCompletedByANameOfGodOrStandsAlone() {
            (string Given, string Family)[] names = samplePeople.SelectMany(person => person.Names).ToArray();
            foreach ((string given, string family) in names) {
                Assert.IsTrue(AbdulNames.IsAcceptable(given, family), $"'{given} | {family}'");
            }
            string[] roots = names.Select(name => AbdulNames.GetRoot(name.Given)).OfType<string>().ToArray();
            Assert.IsTrue(roots.Count(AbdulNames.IsTheophoricRoot) > SamplePeople / 100, "Too few theophoric names.");
            Assert.IsTrue(names.Any(name => Standardize(name.Given) == "abdul"), "Abdul is never a given name by itself.");
        }

        [TestMethod]
        public void AbdulNamesMostlyHaveArabicFamilyNames() {
            // About a tenth of the Arabic family names have no article ("Masri"), so aren't recognized here.
            string[] families = samplePeople
                .Where(person => person.Cohort == null && AbdulNames.GetRoot(person.Names[0].GivenNames) is string root && AbdulNames.IsTheophoricRoot(root))
                .Select(person => person.Names[0].FamilyNames)
                .ToArray();
            double arabicShare = (double)families.Count(ArabicNames.IsArabicFamilyName) / families.Length;
            Assert.IsTrue(arabicShare is > 0.55 and < 0.85, $"{arabicShare:P1} of abdul names have a recognizably Arabic family name.");
        }

        [TestMethod]
        public void NoWikidataNameIsPickedFarMoreThanOthers() {
            var mostPicked = samplePeople
                .Where(person => person.Cohort == null && person.Source == NameSource.Wikidata)
                .GroupBy(person => person.Names[0].GivenNames, (name, uses) => (Name: name, Count: uses.Count()))
                .MaxBy(use => use.Count);
            Assert.IsTrue(mostPicked.Count < 10, $"'{mostPicked.Name}' was picked {mostPicked.Count} times.");
        }

        [TestMethod]
        public void AboutFivePercentOfOrdinaryNamesComeFromWikidata() {
            // Ordinary names are 91% of the base people, so 5% of those is about 4.6% of all base people.
            GeneratedPerson[] basePeople = samplePeople.Where(person => person.Cohort == null).ToArray();
            double wikidataShare = (double)basePeople.Count(person => person.Source == NameSource.Wikidata) / basePeople.Length;
            Assert.IsTrue(wikidataShare is > 0.040 and < 0.051, $"{wikidataShare:P1} of the base people have a Wikidata name.");
        }

        [TestMethod]
        public void WikidataNamesAreOnlyMixedWithWikidataNames() {
            // Variant spellings come from the North Carolina data, and fused words aren't in either source. "Abdul" names
            // get Arabic names added to them, and an Arabic family name is changed to another one.
            HashSet<string> wikidataWords = sharedSources.WikidataGiven.Concat(sharedSources.WikidataFamily)
                .SelectMany(name => Standardize(name).Split(' '))
                .ToHashSet(StringComparer.Ordinal);
            string[] cohorts = ["ExtraOrMissingWord", "ConflictingComponent", "FullTransposition", "PartialTransposition"];
            GeneratedPerson[] people = samplePeople
                .Where(person => person.Source == NameSource.Wikidata && (person.Cohort == null || cohorts.Contains(person.Cohort)))
                .ToArray();
            Assert.IsTrue(cohorts.All(cohort => people.Any(person => person.Cohort == cohort)), "A cohort has no Wikidata names.");
            foreach (GeneratedPerson person in people) {
                (string given, string family) = person.Names[0];
                if (AbdulNames.GetRoot(given) != null || AbdulNames.GetRoot(family) != null) continue;
                if (person.Cohort == "ConflictingComponent" && ArabicNames.IsArabicFamilyName(family)) continue;
                foreach (string word in Standardize($"{given} {family}").Split(' ')) {
                    Assert.IsTrue(word.Length == 1 || wikidataWords.Contains(word), $"'{word}' in '{given} | {family}' isn't from Wikidata.");
                }
            }
        }

        [TestMethod]
        public void UncommonDiacriticsAreOnlyInWikidataNames() {
            // The other names only have the accents added to common Spanish and French names.
            HashSet<char> commonLetters = NameGenerator.AccentedForms.Values.SelectMany(name => name).Append('ü').ToHashSet();
            foreach (GeneratedPerson person in samplePeople.Where(person => person.Source != NameSource.Wikidata)) {
                foreach ((string given, string family) in person.Names) {
                    Assert.IsTrue($"{given}{family}".All(c => char.IsAscii(c) || commonLetters.Contains(c)), $"'{given} | {family}'");
                }
            }
        }

        [TestMethod]
        public void PeoplePerBirthdateSetsTheNumberOfBirthdates() {
            Assert.AreEqual(10_000, NameGenerator.ComputeDateRangeDays(1_000_000));
            Assert.AreEqual(20_000, NameGenerator.ComputeDateRangeDays(1_000_000, 50));
            Assert.AreEqual(4, NameGenerator.ComputeDateRangeDays(1_000, 300)); // Rounded up, so the average is at most 300
            Assert.AreEqual(1, NameGenerator.ComputeDateRangeDays(10, 300));

            // The birthdates never start before 1900.
            foreach (int count in new[] { 1, 38_717, 38_718, 500_000, 1_000_000 }) {
                int min = NameGenerator.ComputeMinPeoplePerBirthdate(count);
                DateOnly Start(int average) => NameGenerator.EndDate.AddDays(1 - NameGenerator.ComputeDateRangeDays(count, average));
                Assert.IsTrue(Start(min) >= NameGenerator.EarliestDate);
                Assert.IsTrue(min == 1 || NameGenerator.ComputeDateRangeDays(count, min - 1) > NameGenerator.ComputeDateRangeDays(count, min));
            }
            Assert.AreEqual(26, NameGenerator.ComputeMinPeoplePerBirthdate(1_000_000));

            // People made without a partner are born within the range; some partners' birthdates are a little off.
            List<GeneratedPerson> people = new NameGenerator(sharedSources).Generate(1_000, seed: 5, peoplePerBirthdate: 200);
            DateOnly[] birthdates = people.Where(person => person.Cohort == null).Select(person => person.Birthdate).Distinct().ToArray();
            Assert.AreEqual(5, birthdates.Length);
            Assert.AreEqual(NameGenerator.EndDate.AddDays(-4), birthdates.Min());
        }

        [TestMethod]
        public void CliReadsPeoplePerBirthdate() {
            Assert.IsTrue(Program.TryParseArgs(["1000"], out BuilderOptions? options, out _));
            Assert.IsNull(options!.PeoplePerBirthdate);
            Assert.IsTrue(Program.TryParseArgs(["--people-per-birthdate", "26", "1000000"], out options, out _));
            Assert.AreEqual((1_000_000, 26), (options!.Count, options.PeoplePerBirthdate!.Value));

            Assert.IsFalse(Program.TryParseArgs(["--people-per-birthdate", "25", "1000000"], out _, out string? error));
            StringAssert.Contains(error, "at least 26");
            Assert.IsFalse(Program.TryParseArgs(["--people-per-birthdate", "0"], out _, out _));
            Assert.IsFalse(Program.TryParseArgs(["--people-per-birthdate", "many"], out _, out _));
            Assert.IsFalse(Program.TryParseArgs(["--people-per-birthdate"], out _, out _));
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
                var options = new BuilderOptions(Count: 200, DatabasePath: dbPath, Seed: 42, Force: true, ShowHelp: false);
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

                long sharedPairs = QueryInt64(conn, "SELECT COUNT(*) FROM Person a JOIN Person b ON b.Birthdate = a.Birthdate AND b.PersonId <> a.PersonId");
                StringAssert.Contains(log.ToString(), $"(a typical person shares theirs with {sharedPairs / (double)options.Count:N0} others)");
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
        [DataRow("notanumber")]
        [DataRow("NaN")]
        [DataRow("0")]
        [DataRow("1.01")]
        public void MalformedNameGroupsCsvPreservesExistingDatabase(string similarity) {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxPreserveDb{Guid.NewGuid():N}.db");
            string badCsv = Path.Combine(Path.GetTempPath(), $"SoftWxBadGroups{Guid.NewGuid():N}.csv");
            try {
                File.WriteAllText(dbPath, "original-db-sentinel");
                File.WriteAllText(badCsv, $"main,simplified,similarity,reason,main_example,example,note,reviewed\nfoo,bar,{similarity},Spelling,,,,\n");

                InvalidDataException error = Assert.ThrowsException<InvalidDataException>(() =>
                    ExampleDatabase.CreateFreshDatabase(dbPath, badCsv, force: true));
                StringAssert.Contains(error.Message, $"Line 2 in '{badCsv}' has invalid similarity '{similarity}'");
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
