// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Loads static SQL scripts and view definitions embedded from <c>PersonSearch/Sql/*.sql</c>.</summary>
    public static class SearchSql {
        /// <summary>SQL script defining the helper views (<c>ReviewedSimplifiedNameGroupLink</c>, <c>PersonNameWordDetail</c>).</summary>
        public static string ViewsSql { get; } = Load("Sql/views.sql");

        /// <summary>Static SQL query for fetching <c>NameWord</c> rows by exact standardized word.</summary>
        public static string FetchWordsByExactSql { get; } = Load("Sql/fetch_words_by_exact.sql");

        /// <summary>Static SQL query combining Simplified, reviewed NameGroup, and Amphone Pass-1 lookups in one round-trip.</summary>
        public static string ExpandNameWordsSql { get; } = Load("Sql/expand_name_words.sql");

        /// <summary>Static SQL query for birthdate blocking with optional ≥ 1 name-word overlap.</summary>
        public static string BlockByBirthdateSql { get; } = Load("Sql/block_by_birthdate.sql");

        /// <summary>Static SQL query for Pass-2 name-only blocking using <c>json_each</c> and CTEs (no temp tables).</summary>
        public static string BlockByNameSql { get; } = Load("Sql/block_by_name.sql");

        /// <summary>Static SQL query fetching all tokenized <c>NameWord</c> rows for a batch of candidate <c>PersonNameId</c>s.</summary>
        public static string FetchCandidateWordsSql { get; } = Load("Sql/fetch_candidate_words.sql");

        /// <summary>Static SQL query fetching reviewed 1-hop and 2-hop <c>SimplifiedNameGroup</c> links with deterministic tie-breaking.</summary>
        public static string FetchGroupLinksSql { get; } = Load("Sql/fetch_group_links.sql");

        // Temp-view fallback derived from views.sql for databases created without views.sql (e.g. sqlite/example.db).
        internal static readonly string TempViewsSql =
            ViewsSql.Replace("CREATE VIEW IF NOT EXISTS", "CREATE TEMP VIEW IF NOT EXISTS", StringComparison.Ordinal);

        /// <summary>Creates the persistent helper views in a writable SQLite database (called by <c>PersonBuilder</c>).</summary>
        /// <param name="connection">An open writable SQLite connection.</param>
        public static void ApplyViews(SqliteConnection connection) {
            ArgumentNullException.ThrowIfNull(connection);
            using SqliteCommand cmd = connection.CreateCommand();
            cmd.CommandText = ViewsSql;
            cmd.ExecuteNonQuery();
        }

        /// <summary>Ensures both search helper views are available on <paramref name="connection"/>; if either view is
        /// missing (for example, on <c>sqlite/example.db</c>), registers them as read-only session <c>TEMP VIEW</c>s.</summary>
        internal static void EnsureViewsAvailable(SqliteConnection connection) {
            using SqliteCommand check = connection.CreateCommand();
            check.CommandText = """
                SELECT COUNT(*) FROM sqlite_master
                WHERE type = 'view'
                  AND name IN ('ReviewedSimplifiedNameGroupLink', 'PersonNameWordDetail')
                """;
            if (Convert.ToInt32(check.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 2) return;

            using SqliteCommand create = connection.CreateCommand();
            create.CommandText = TempViewsSql;
            create.ExecuteNonQuery();
        }

        // Reads an embedded SQL resource by logical name.
        private static string Load(string resourceName) {
            using Stream stream = typeof(SearchSql).Assembly.GetManifestResourceStream(resourceName)
                ?? throw new FileNotFoundException($"Embedded SQL script '{resourceName}' was not found.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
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
