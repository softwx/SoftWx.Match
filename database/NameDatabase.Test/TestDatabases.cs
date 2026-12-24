// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Data.Common;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Runs the SQL scripts of the database folder.</summary>
    internal static class Script {
        // With LF line endings, as in example.db, because git may check the scripts out with CRLF.
        public static string Read(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file)).ReplaceLineEndings("\n");

        /// <summary>Runs SQL text, one batch at a time if GO lines separate them.</summary>
        public static void Run(DbConnection connection, string script) {
            foreach (string batch in Regex.Split(script, @"^GO\s*$", RegexOptions.Multiline)) {
                if (string.IsNullOrWhiteSpace(batch)) continue;
                using DbCommand command = connection.CreateCommand();
                command.CommandText = batch;
                command.ExecuteNonQuery();
            }
        }
    }

    /// <summary>A new SQL Server database for one test, which must drop it afterwards. Needs a connection string to a server in
    /// the SOFTWX_TEST_SQLSERVER environment variable; without it, the test is skipped.</summary>
    internal sealed class SqlServerDatabase {
        private static readonly string? Server = Environment.GetEnvironmentVariable("SOFTWX_TEST_SQLSERVER");
        private readonly string name = $"SoftWxNames{Guid.NewGuid():N}";

        public SqlServerDatabase() {
            if (string.IsNullOrEmpty(Server)) Assert.Inconclusive("SOFTWX_TEST_SQLSERVER is not set.");
            OnServer($"CREATE DATABASE {name}");
        }

        public SqlConnection Open() {
            var connection = new SqlConnection(new SqlConnectionStringBuilder(Server) { InitialCatalog = name, Pooling = false }.ConnectionString);
            connection.Open();
            return connection;
        }

        public void Drop() => OnServer($"DROP DATABASE {name}");

        private static void OnServer(string sql) {
            using var connection = new SqlConnection(Server);
            connection.Open();
            Script.Run(connection, sql);
        }
    }
}
