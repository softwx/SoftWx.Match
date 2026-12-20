// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonBuilder {
    /// <summary>Parsed command-line options for <c>PersonBuilder</c>.</summary>
    internal sealed record BuilderOptions(
        int Count,
        string DatabasePath,
        int Seed,
        string? NameDataFolder,
        bool Force,
        bool ShowHelp);

    /// <summary>Console entry point that creates and populates a realistic SQLite sample database for SoftWx.Match.</summary>
    internal static class Program {
        private const int DefaultCount = 10_000;
        private const int DefaultSeed = 42;
        private const int InsertChunkSize = 10_000;
        private const int UpdateBatchSize = 1_000;

        /// <summary>Runs the PersonBuilder CLI.</summary>
        public static int Main(string[] args) {
            if (!TryParseArgs(args, out BuilderOptions? options, out string? error)) {
                Console.Error.WriteLine(error);
                Console.Error.WriteLine("Run with --help for usage.");
                return 1;
            }
            if (options!.ShowHelp) {
                PrintUsage();
                return 0;
            }

            try {
                ExampleDatabase.ValidateWritableTarget(options.DatabasePath, options.Force);
                if (!ConfirmOverwrite(options.DatabasePath, options.Force, Console.In, Console.Out)) {
                    return 0;
                }
                Build(options, Console.Out);
                return 0;
            } catch (Exception ex) {
                Console.Error.WriteLine($"Error: {ex.Message}");
                return 1;
            }
        }

        // Prompts for y/N confirmation when the target database already exists and --force was not passed.
        internal static bool ConfirmOverwrite(string databasePath, bool force, TextReader input, TextWriter output) {
            if (force || !File.Exists(databasePath)) return true;
            output.Write($"Overwrite existing database '{databasePath}'? [y/N] ");
            output.Flush();
            string? response = input.ReadLine();
            if (response == null) output.WriteLine();
            bool confirmed = response != null &&
                (response.Trim().Equals("y", StringComparison.OrdinalIgnoreCase)
                 || response.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));
            if (!confirmed) output.WriteLine("Cancelled.");
            return confirmed;
        }

        /// <summary>Parses command-line arguments into <see cref="BuilderOptions"/>.</summary>
        internal static bool TryParseArgs(string[] args, out BuilderOptions? options, out string? error) {
            int count = DefaultCount;
            bool countSet = false;
            string? dbPath = null;
            int seed = DefaultSeed;
            string? nameDataFolder = null;
            bool force = false;

            for (int i = 0; i < args.Length; i++) {
                string arg = args[i];
                switch (arg) {
                    case "-h":
                    case "--help":
                        options = new BuilderOptions(count, ExampleDatabase.ResolveDatabasePath(dbPath), seed, nameDataFolder, force, ShowHelp: true);
                        error = null;
                        return true;
                    case "--count":
                        if (i + 1 >= args.Length || !int.TryParse(args[++i], CultureInfo.InvariantCulture, out count)) {
                            options = null;
                            error = "--count requires an integer value.";
                            return false;
                        }
                        countSet = true;
                        break;
                    case "--db":
                        if (i + 1 >= args.Length) {
                            options = null;
                            error = "--db requires a file path.";
                            return false;
                        }
                        dbPath = args[++i];
                        break;
                    case "--seed":
                        if (i + 1 >= args.Length || !int.TryParse(args[++i], CultureInfo.InvariantCulture, out seed)) {
                            options = null;
                            error = "--seed requires an integer value.";
                            return false;
                        }
                        break;
                    case "--namedata":
                        if (i + 1 >= args.Length) {
                            options = null;
                            error = "--namedata requires a folder path.";
                            return false;
                        }
                        nameDataFolder = args[++i];
                        break;
                    case "--force":
                        force = true;
                        break;
                    default:
                        if (!arg.StartsWith('-') && !countSet && int.TryParse(arg, CultureInfo.InvariantCulture, out count)) {
                            countSet = true;
                            break;
                        }
                        options = null;
                        error = $"Unrecognized argument: '{arg}'.";
                        return false;
                }
            }

            if (count < 1 || count > NameGenerator.MaxPeople) {
                options = null;
                error = $"Count must be between 1 and {NameGenerator.MaxPeople:N0} (got {count:N0}).";
                return false;
            }

            options = new BuilderOptions(count, ExampleDatabase.ResolveDatabasePath(dbPath), seed, nameDataFolder, force, ShowHelp: false);
            error = null;
            return true;
        }

        /// <summary>Executes the full build pipeline, writing step timings and a summary to <paramref name="output"/>.</summary>
        internal static void Build(BuilderOptions options, TextWriter output, NameDataSources? preloadedSources = null) {
            var totalWatch = Stopwatch.StartNew();

            NameDataSources sources = preloadedSources ?? RunStep(output, "Loading name datasets", () => {
                string dataFolder = ExampleDatabase.FindDataFolder();
                string nameDataFolder = ExampleDatabase.FindNameDataFolder(options.NameDataFolder);
                return NameDataSources.Load(dataFolder, nameDataFolder);
            });
            if (preloadedSources == null) {
                output.WriteLine(
                    $"  NC words: {sources.GivenWords.Length:N0} given / {sources.FamilyWords.Length:N0} family; " +
                    $"Wikidata raw: {sources.WikidataGivenCount:N0} given / {sources.WikidataFamilyCount:N0} family.");
            }

            (SqliteConnection connection, int nameGroupsLoaded) = RunStep(output,
                $"Initializing SQLite database ({options.DatabasePath})",
                () => ExampleDatabase.CreateFreshDatabase(options.DatabasePath, sources.NameGroupsCsvPath, options.Force));

            using (connection) {
                int days = NameGenerator.ComputeDateRangeDays(options.Count);
                List<GeneratedPerson> people = RunStep(output,
                    $"Generating {options.Count:N0} people (seed {options.Seed}, {days:N0} birthdates ending {NameGenerator.EndDate:yyyy-MM-dd})",
                    () => new NameGenerator(sources).Generate(options.Count, options.Seed));

                var namesDb = new PersonNameDatabase(connection, DatabaseKind.Sqlite);
                RunStep(output, "Inserting and indexing people", () => {
                    InsertAndIndexPeople(connection, namesDb, people, output);
                    return 0;
                });

                RunStep(output, "Updating word frequencies", () => {
                    namesDb.UpdateFrequencies();
                    return 0;
                });

                totalWatch.Stop();
                PrintSummary(connection, options, people, nameGroupsLoaded, totalWatch.Elapsed, output);
            }
        }

        // Inserts people in chunks using reused parameterized commands, then runs PersonNameDatabase.UpdatePendingNames.
        private static void InsertAndIndexPeople(
            SqliteConnection connection,
            PersonNameDatabase namesDb,
            List<GeneratedPerson> people,
            TextWriter output) {
            int[] personIds = new int[people.Count];
            int totalChunks = (people.Count + InsertChunkSize - 1) / InsertChunkSize;

            for (int start = 0; start < people.Count; start += InsertChunkSize) {
                int end = Math.Min(start + InsertChunkSize, people.Count);
                var chunkWatch = Stopwatch.StartNew();

                using (SqliteTransaction transaction = connection.BeginTransaction()) {
                    using SqliteCommand insertPerson = connection.CreateCommand();
                    insertPerson.Transaction = transaction;
                    insertPerson.CommandText = "INSERT INTO Person (Birthdate) VALUES (@Birthdate); SELECT last_insert_rowid();";
                    SqliteParameter pBirthdate = insertPerson.Parameters.Add("@Birthdate", SqliteType.Text);

                    using SqliteCommand insertName = connection.CreateCommand();
                    insertName.Transaction = transaction;
                    insertName.CommandText = "INSERT INTO PersonName (PersonId, GivenNames, FamilyNames) VALUES (@PersonId, @Given, @Family)";
                    SqliteParameter pNamePersonId = insertName.Parameters.Add("@PersonId", SqliteType.Integer);
                    SqliteParameter pGiven = insertName.Parameters.Add("@Given", SqliteType.Text);
                    SqliteParameter pFamily = insertName.Parameters.Add("@Family", SqliteType.Text);

                    using SqliteCommand insertTruth = connection.CreateCommand();
                    insertTruth.Transaction = transaction;
                    insertTruth.CommandText = """
                        INSERT INTO PersonBuilderTruth (PersonId, AnchorPersonId, Cohort, BirthdateMatch)
                        VALUES (@PersonId, @AnchorPersonId, @Cohort, @BirthdateMatch)
                        """;
                    SqliteParameter pTruthPersonId = insertTruth.Parameters.Add("@PersonId", SqliteType.Integer);
                    SqliteParameter pTruthAnchorId = insertTruth.Parameters.Add("@AnchorPersonId", SqliteType.Integer);
                    SqliteParameter pTruthCohort = insertTruth.Parameters.Add("@Cohort", SqliteType.Text);
                    SqliteParameter pTruthDobMatch = insertTruth.Parameters.Add("@BirthdateMatch", SqliteType.Text);

                    for (int i = start; i < end; i++) {
                        GeneratedPerson person = people[i];
                        pBirthdate.Value = person.Birthdate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        int personId = Convert.ToInt32(insertPerson.ExecuteScalar(), CultureInfo.InvariantCulture);
                        personIds[i] = personId;

                        foreach ((string given, string family) in person.Names) {
                            pNamePersonId.Value = personId;
                            pGiven.Value = given;
                            pFamily.Value = family;
                            insertName.ExecuteNonQuery();
                        }

                        if (person.AnchorIndex is int anchorIdx) {
                            pTruthPersonId.Value = personId;
                            pTruthAnchorId.Value = personIds[anchorIdx];
                            pTruthCohort.Value = person.Cohort!;
                            pTruthDobMatch.Value = person.BirthdateMatch!;
                            insertTruth.ExecuteNonQuery();
                        }
                    }
                    transaction.Commit();
                }

                namesDb.UpdatePendingNames(UpdateBatchSize);
                if (totalChunks > 1) {
                    output.WriteLine($"  Processed {end:N0} / {people.Count:N0} people ({chunkWatch.Elapsed.TotalSeconds:F2}s)");
                    output.Flush();
                }
            }
        }

        private static T RunStep<T>(TextWriter output, string label, Func<T> work) {
            output.Write($"{label}... ");
            output.Flush();
            var watch = Stopwatch.StartNew();
            T result = work();
            watch.Stop();
            output.WriteLine($"done ({watch.Elapsed.TotalSeconds:F2}s)");
            output.Flush();
            return result;
        }

        private static void PrintSummary(
            SqliteConnection connection,
            BuilderOptions options,
            List<GeneratedPerson> people,
            int nameGroupsLoaded,
            TimeSpan totalElapsed,
            TextWriter output) {
            long personCount = QueryInt64(connection, "SELECT COUNT(*) FROM Person");
            long nameCount = QueryInt64(connection, "SELECT COUNT(*) FROM PersonName");
            long wordCount = QueryInt64(connection, "SELECT COUNT(*) FROM NameWord");
            long linkCount = QueryInt64(connection, "SELECT COUNT(*) FROM PersonNameToNameWord");
            long distinctDates = QueryInt64(connection, "SELECT COUNT(DISTINCT Birthdate) FROM Person");
            long truthCount = QueryInt64(connection, "SELECT COUNT(*) FROM PersonBuilderTruth");
            long sizeBytes = new FileInfo(options.DatabasePath).Length;

            output.WriteLine();
            output.WriteLine($"Completed in {totalElapsed.TotalSeconds:F2}s — {options.DatabasePath} ({sizeBytes / (1024.0 * 1024.0):F2} MB)");
            output.WriteLine(
                $"  Person: {personCount:N0} | PersonName: {nameCount:N0} | NameWord: {wordCount:N0} | " +
                $"Links: {linkCount:N0} | NameGroups: {nameGroupsLoaded:N0} | Truth rows: {truthCount:N0}");
            output.WriteLine($"  Distinct birthdates: {distinctDates:N0} (avg {(double)personCount / Math.Max(1, distinctDates):F1} people/date)");

            // Print cohort breakdown and one sample pair from each derived cohort for quick ad-hoc testing.
            var cohorts = people
                .Where(p => p.Cohort != null)
                .GroupBy(p => p.Cohort!)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToList();
            if (cohorts.Count > 0) {
                output.WriteLine("  Sample derived pairs:");
                foreach (IGrouping<string, GeneratedPerson> group in cohorts) {
                    GeneratedPerson sample = group.First();
                    GeneratedPerson anchor = people[sample.AnchorIndex!.Value];
                    (string aGiven, string aFamily) = anchor.Names[0];
                    (string sGiven, string sFamily) = sample.Names[0];
                    output.WriteLine(
                        $"    [{group.Key}, {group.Count():N0}] ({sample.BirthdateMatch} DOB) " +
                        $"'{aGiven} | {aFamily}' ({anchor.Birthdate:yyyy-MM-dd}) <-> '{sGiven} | {sFamily}' ({sample.Birthdate:yyyy-MM-dd})");
                }
            }
        }

        private static long QueryInt64(SqliteConnection connection, string sql) {
            using SqliteCommand cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        private static void PrintUsage() {
            Console.WriteLine("""
                PersonBuilder — creates and populates a sample SQLite person-matching database.

                Usage:
                  PersonBuilder [count] [--count <n>] [--db <path>] [--seed <int>] [--namedata <dir>] [--force]

                Options:
                  count, --count <n>  Number of people to generate (1..500,000; default: 10,000)
                  --db <path>         SQLite output file (default: SOFTWX_EXAMPLE_DB or people.db next to the executable)
                  --seed <int>        Random seed for reproducible generation (default: 42)
                  --namedata <dir>    Folder containing givennames.txt and familynames.txt (default: SoftWx.Match.Test/NameData)
                  --force             Overwrite an existing database without prompting (also allows files outside database/examples/)
                  -h, --help          Show this help message
                """);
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

