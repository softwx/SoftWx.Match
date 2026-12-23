// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;

namespace SoftWx.Match.PersonSearch.Sqlite {
    /// <summary>Provides the SQL scripts embedded from <c>PersonSearch/Sqlite/*.sql</c>; only the helper views are
    /// needed outside the search.</summary>
    public static class SearchSql {
        // <summary>SQL script defining the helper views (<c>ReviewedSimplifiedNameGroupLink</c>, <c>PersonNameWordDetail</c>).</summary>
        internal static string ViewsSql { get; } = Load("Sqlite/views.sql");

        // <summary>Static SQL query fetching <c>NameWord</c> rows by exact standardized word via <c>UX_NameWord_Word</c>.</summary>
        internal static string FetchWordsByExactSql { get; } = Load("Sqlite/fetch_words_by_exact.sql");

        // <summary>Static SQL query combining Simplified, reviewed NameGroup, and Amphone Pass-1 lookups in one round-trip.</summary>
        internal static string ExpandNameWordsSql { get; } = Load("Sqlite/expand_name_words.sql");

        // <summary>Static SQL query for birthdate blocking, with ≥ 1 name-word overlap required on fuzzy dates.</summary>
        internal static string BlockByBirthdateSql { get; } = Load("Sqlite/block_by_birthdate.sql");

        // <summary>Static SQL query for Pass-2 name-only blocking using <c>json_each</c> and CTEs (no temp tables).</summary>
        internal static string BlockByNameSql { get; } = Load("Sqlite/block_by_name.sql");

        // <summary>Static SQL query for single-slot Pass-2 name-only blocking (skips multi-slot CTEs when only one substantive word is searched).</summary>
        internal static string BlockByNameSingleSql { get; } = Load("Sqlite/block_by_name_single.sql");

        // <summary>Static SQL query batch-fetching tokenized <c>NameWord</c> rows for candidate <c>PersonNameId</c>s in PK order.</summary>
        internal static string FetchCandidateWordsSql { get; } = Load("Sqlite/fetch_candidate_words.sql");

        // <summary>Static SQL query fetching reviewed 1-hop and 2-hop <c>SimplifiedNameGroup</c> links with deterministic tie-breaking.</summary>
        internal static string FetchGroupLinksSql { get; } = Load("Sqlite/fetch_group_links.sql");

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

        // Creates TEMP helper views on read-only connections when the database was not initialized with views.sql.
        internal static void EnsureViewsAvailable(SqliteConnection connection) {
            using SqliteCommand check = connection.CreateCommand();
            check.CommandText = """
                SELECT COUNT(*) FROM sqlite_master
                WHERE type = 'view'
                  AND name IN ('ReviewedSimplifiedNameGroupLink', 'PersonNameWordDetail')
                """;
            if (Convert.ToInt32(check.ExecuteScalar(), CultureInfo.InvariantCulture) == 2) return;

            using SqliteCommand create = connection.CreateCommand();
            create.CommandText = TempViewsSql;
            create.ExecuteNonQuery();
        }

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
