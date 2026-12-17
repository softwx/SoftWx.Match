// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
