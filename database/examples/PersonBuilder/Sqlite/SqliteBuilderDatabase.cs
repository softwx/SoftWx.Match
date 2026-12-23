// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;
using SoftWx.Match.PersonSearch;
using SoftWx.Match.PersonSearch.Sqlite;

namespace SoftWx.Match.PersonBuilder.Sqlite {
    /// <summary>Creates and fills a SQLite database file.</summary>
    internal sealed class SqliteBuilderDatabase : IBuilderDatabase {
        /// <summary>SQLite PRAGMA application_id marker ("SWPB") written to generated databases.</summary>
        public const int ApplicationId = 0x53575042;

        private const int UpdateBatchSize = 1_000;

        private readonly SqliteConnection connection;
        private readonly PersonNameDatabase namesDb;
        private readonly List<int> personIds = []; // in the order the people were added

        private SqliteBuilderDatabase(SqliteConnection connection) {
            this.connection = connection;
            namesDb = new PersonNameDatabase(connection, DatabaseKind.Sqlite);
        }

        /// <summary>Creates an empty database with its tables, views, and low-weight words, replacing any file at
        /// <paramref name="fullPath"/>.</summary>
        public static SqliteBuilderDatabase Create(string fullPath) {
            // Read the scripts before deleting any existing database so a missing one leaves the old file intact.
            string schemaSql = ReadLinkedScript(Path.Combine("sqlite", "schema.sql"));
            string lowWeightSql = ReadLinkedScript("lowweightwords.sql");

            SqliteConnection.ClearAllPools();
            File.Delete(fullPath);
            File.Delete(fullPath + "-wal");
            File.Delete(fullPath + "-shm");

            var connection = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString());
            try {
                connection.Open();
                // Build-time pragmas are connection-scoped and safe while creating a brand-new reproducible file.
                Execute(connection, $"""
                    PRAGMA foreign_keys = ON;
                    PRAGMA synchronous = OFF;
                    PRAGMA temp_store = MEMORY;
                    PRAGMA cache_size = -64000;
                    PRAGMA application_id = {ApplicationId};
                    """);

                Execute(connection, schemaSql);
                Execute(connection, lowWeightSql);
                SearchSql.ApplyViews(connection);

                // Compact truth table created only in PersonBuilder-generated DBs.
                Execute(connection, """
                    CREATE TABLE PersonBuilderTruth (
                        PersonId INTEGER NOT NULL PRIMARY KEY REFERENCES Person (PersonId),
                        AnchorPersonId INTEGER NOT NULL REFERENCES Person (PersonId),
                        Cohort TEXT NOT NULL,
                        BirthdateMatch TEXT NOT NULL CHECK (BirthdateMatch IN ('Exact', 'Fuzzy'))
                    );
                    CREATE INDEX IX_PersonBuilderTruth_AnchorPersonId ON PersonBuilderTruth (AnchorPersonId);
                    """);
                return new SqliteBuilderDatabase(connection);
            } catch {
                connection.Dispose();
                throw;
            }
        }

        /// <summary>Tells whether a file is a database that PersonBuilder created.</summary>
        public static bool IsPersonBuilderDatabase(string fullPath) {
            try {
                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder {
                    DataSource = fullPath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString());
                conn.Open();
                return QueryInt64(conn, "PRAGMA application_id") == ApplicationId;
            } catch (SqliteException) {
                return false;
            }
        }

        public void Dispose() => connection.Dispose();

        public void AddNameGroups(IReadOnlyCollection<NameGroupCsvRow> rows) {
            using SqliteTransaction transaction = connection.BeginTransaction();
            using SqliteCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
                VALUES (@Main, @Member, @Similarity, @Reason, @Reviewed)
                """;
            SqliteParameter pMain = command.Parameters.Add("@Main", SqliteType.Text);
            SqliteParameter pMember = command.Parameters.Add("@Member", SqliteType.Text);
            SqliteParameter pSimilarity = command.Parameters.Add("@Similarity", SqliteType.Real);
            SqliteParameter pReason = command.Parameters.Add("@Reason", SqliteType.Text);
            SqliteParameter pReviewed = command.Parameters.Add("@Reviewed", SqliteType.Text);

            foreach (NameGroupCsvRow row in rows) {
                pMain.Value = row.Main;
                pMember.Value = row.Member;
                pSimilarity.Value = row.Similarity;
                pReason.Value = row.Reason;
                pReviewed.Value = (object?)row.Reviewed ?? DBNull.Value;
                command.ExecuteNonQuery();
            }
            transaction.Commit();
        }

        // Inserts people and their raw names using reused parameterized commands, then lets
        // PersonNameDatabase.UpdatePendingNames build the standardized names, words, and links.
        public void AddPeople(IReadOnlyCollection<GeneratedPerson> people) {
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

                foreach (GeneratedPerson person in people) {
                    pBirthdate.Value = person.Birthdate.ToString(SearchConstants.IsoDateFormat, CultureInfo.InvariantCulture);
                    int personId = Convert.ToInt32(insertPerson.ExecuteScalar(), CultureInfo.InvariantCulture);
                    personIds.Add(personId);

                    foreach ((string given, string family) in person.Names) {
                        pNamePersonId.Value = personId;
                        pGiven.Value = given;
                        pFamily.Value = family;
                        insertName.ExecuteNonQuery();
                    }

                    // Base people always come before the people derived from them, so the anchor's ID is already known.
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
        }

        public void UpdateFrequencies() => namesDb.UpdateFrequencies();

        public BuilderSummary GetSummary() => new(
            QueryInt64(connection, "SELECT COUNT(*) FROM Person"),
            QueryInt64(connection, "SELECT COUNT(*) FROM PersonName"),
            QueryInt64(connection, "SELECT COUNT(*) FROM NameWord"),
            QueryInt64(connection, "SELECT COUNT(*) FROM PersonNameToNameWord"),
            QueryInt64(connection, "SELECT COUNT(DISTINCT Birthdate) FROM Person"),
            QueryInt64(connection, "SELECT COUNT(*) FROM PersonBuilderTruth"));

        private static string ReadLinkedScript(string relativePath) {
            string path = Path.Combine(AppContext.BaseDirectory, relativePath);
            if (!File.Exists(path)) {
                throw new FileNotFoundException($"Required SQL script '{relativePath}' was not found next to the executable.", path);
            }
            return File.ReadAllText(path, Encoding.UTF8);
        }

        private static void Execute(SqliteConnection connection, string sql) {
            using SqliteCommand cmd = connection.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        private static long QueryInt64(SqliteConnection connection, string sql) {
            using SqliteCommand cmd = connection.CreateCommand();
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

