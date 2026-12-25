// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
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
        internal static string ViewsSql { get; } = Load("Sqlite/views.sql");
        internal static string FetchWordsByExactSql { get; } = Load("Sqlite/fetch_words_by_exact.sql");
        internal static string ExpandNameWordsSql { get; } = Load("Sqlite/expand_name_words.sql");
        internal static string BlockByBirthdateSql { get; } = Load("Sqlite/block_by_birthdate.sql");
        internal static string BlockByNameSql { get; } = Load("Sqlite/block_by_name.sql");
        internal static string BlockByNameSingleSql { get; } = Load("Sqlite/block_by_name_single.sql");
        internal static string FetchCandidateWordsSql { get; } = Load("Sqlite/fetch_candidate_words.sql");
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
