// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Executes Stage-1 candidate blocking against a SQLite person-matching database using static
    /// SQL scripts (<c>Sql/*.sql</c>) and database views (<c>Sql/views.sql</c>), with zero custom SQL functions
    /// and zero temp tables.</summary>
    public static class CandidateBlocker {
        /// <summary>Environment variable overriding the default example database path.</summary>
        public const string EnvVarName = "SOFTWX_EXAMPLE_DB";

        internal const int GivenNameType = 1;
        internal const int FamilyNameType = 2;
        private const double SameNameTypeTiebreaker = 1e-6;
        private const int MaxPhoneticRowsPerCode = 2000;

        /// <summary>Resolves the default SQLite database path from CLI argument, <see cref="EnvVarName"/>, or
        /// <c>people.db</c> next to the running executable.</summary>
        public static string ResolveDefaultDatabasePath(string? cliDbPath = null, string? envDbPath = null) {
            if (!string.IsNullOrWhiteSpace(cliDbPath)) return Path.GetFullPath(cliDbPath);
            string? env = envDbPath ?? Environment.GetEnvironmentVariable(EnvVarName);
            if (!string.IsNullOrWhiteSpace(env)) return Path.GetFullPath(env);
            string baseDir = !string.IsNullOrEmpty(AppContext.BaseDirectory)
                ? AppContext.BaseDirectory
                : Environment.CurrentDirectory;
            return Path.GetFullPath(Path.Combine(baseDir, "people.db"));
        }

        /// <summary>Opens the database read-only (non-pooled), validates <c>DatabaseInfo</c>, and returns row counts.</summary>
        /// <param name="dbPath">Path to the SQLite database file.</param>
        /// <returns>The database summary.</returns>
        public static DatabaseSummary InspectDatabase(string dbPath) {
            using SqliteConnection conn = OpenReadOnly(dbPath);
            return InspectDatabase(conn, Path.GetFullPath(dbPath));
        }

        /// <summary>Validates <c>DatabaseInfo</c> and reads summary counts from an already-open connection.</summary>
        internal static DatabaseSummary InspectDatabase(SqliteConnection conn, string displayPath) {
            PersonNameDatabase.ValidateDatabaseInfo(conn);
            long persons = QueryInt64(conn, "SELECT COUNT(*) FROM Person");
            long names = QueryInt64(conn, "SELECT COUNT(*) FROM PersonName");
            long words = QueryInt64(conn, "SELECT COUNT(*) FROM NameWord");
            long groups = QueryInt64(conn, "SELECT COUNT(*) FROM SimplifiedNameGroup WHERE Reviewed IS NOT NULL");
            return new DatabaseSummary(displayPath, persons, names, words, groups);
        }

        /// <summary>Determines which blocking mode applies: <see cref="BlockingMode.Birthdate"/> whenever a birthdate
        /// is provided, <see cref="BlockingMode.NameOnly"/> when searching by name alone, or <see cref="BlockingMode.None"/>
        /// when both are blank.</summary>
        public static BlockingMode SelectBlockingMode(SearchQuery query) {
            ArgumentNullException.ThrowIfNull(query);
            if (query.Birthdate.HasValue) return BlockingMode.Birthdate;
            string stdGiven = PersonNameDatabase.Standardize(query.GivenNames ?? "");
            string stdFamily = PersonNameDatabase.Standardize(query.FamilyNames ?? "");
            return (stdGiven.Length > 0 || stdFamily.Length > 0) ? BlockingMode.NameOnly : BlockingMode.None;
        }

        /// <summary>Opens a fresh non-pooled read-only SQLite connection, validates <c>DatabaseInfo</c>, and runs
        /// Stage-1 candidate blocking.</summary>
        public static BlockingResult Block(string dbPath, SearchQuery query, SearchParameters parameters) {
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(parameters);
            using SqliteConnection conn = OpenReadOnly(dbPath);
            PersonNameDatabase.ValidateDatabaseInfo(conn);
            return Block(conn, query, parameters);
        }

        /// <summary>Runs Stage-1 candidate blocking on an already-open, validated SQLite connection.</summary>
        internal static BlockingResult Block(SqliteConnection conn, SearchQuery query, SearchParameters parameters) {
            ArgumentNullException.ThrowIfNull(conn);
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(parameters);
            parameters.EnsureValid();

            SearchSql.EnsureViewsAvailable(conn);

            var watch = Stopwatch.StartNew();
            string stdGiven = PersonNameDatabase.Standardize(query.GivenNames ?? "");
            string stdFamily = PersonNameDatabase.Standardize(query.FamilyNames ?? "");
            bool hasName = stdGiven.Length > 0 || stdFamily.Length > 0;

            BlockingMode mode = query.Birthdate.HasValue
                ? BlockingMode.Birthdate
                : (hasName ? BlockingMode.NameOnly : BlockingMode.None);

            if (mode == BlockingMode.None) {
                watch.Stop();
                return new BlockingResult([], BlockingMode.None, watch.Elapsed, 0, false, 0, 0, 0, stdGiven, stdFamily,
                    "Enter a name, a birthdate, or both to search.");
            }

            if (mode == BlockingMode.Birthdate) {
                IReadOnlyList<BirthdateVariant> variants = BirthdateVariants.GetVariants(query.Birthdate!.Value, parameters);
                HashSet<int>? nameWordIds = hasName
                    ? ExpandNameWordsForBirthdateFilter(conn, stdGiven, stdFamily, parameters)
                    : null;
                List<CandidatePerson> dobCandidates = BlockByBirthdate(conn, variants, nameWordIds);
                watch.Stop();
                return new BlockingResult(
                    dobCandidates,
                    mode,
                    watch.Elapsed,
                    dobCandidates.Count,
                    Truncated: false,
                    variants.Count,
                    ExpandedWordCount: nameWordIds?.Count ?? 0,
                    FilteredPhoneticWordCount: 0,
                    stdGiven,
                    stdFamily);
            }

            NameBlockOutput nameOutput = BlockByName(conn, stdGiven, stdFamily, parameters);
            watch.Stop();
            return new BlockingResult(
                nameOutput.Candidates,
                mode,
                watch.Elapsed,
                nameOutput.TotalReturned,
                nameOutput.Truncated,
                BirthdateVariantCount: 0,
                nameOutput.ExpandedWordCount,
                nameOutput.FilteredPhoneticWordCount,
                stdGiven,
                stdFamily,
                nameOutput.Notice);
        }

        // Opens a non-pooled read-only SQLite connection so Windows file handles close immediately on Dispose().
        internal static SqliteConnection OpenReadOnly(string dbPath) {
            if (string.IsNullOrWhiteSpace(dbPath)) {
                throw new ArgumentException("Database path must not be empty.", nameof(dbPath));
            }
            string fullPath = Path.GetFullPath(dbPath);
            if (!File.Exists(fullPath)) {
                throw new FileNotFoundException($"Database file not found: '{fullPath}'.", fullPath);
            }
            var conn = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = fullPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            try {
                conn.Open();
                return conn;
            } catch (SqliteException ex) {
                conn.Dispose();
                throw new InvalidOperationException(
                    $"Could not open '{fullPath}' read-only ({ex.Message}). " +
                    "If a previous write was interrupted, ensure no leftover journal file is locking the database.", ex);
            }
        }

        // Single-exact + single-expansion Pass-1 lookup for the >= 1 name-word overlap check during birthdate blocking.
        private static HashSet<int> ExpandNameWordsForBirthdateFilter(
            SqliteConnection conn,
            string stdGiven,
            string stdFamily,
            SearchParameters parameters) {
            string[] rawGiven = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdGiven));
            string[] rawFamily = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdFamily));
            if (rawGiven.Length == 0 && rawFamily.Length == 0) return [];

            // Query 1: fetch exact NameWord rows for all raw words, candidate fused pairs, and candidate split halves in one shot.
            HashSet<string> exactProbe = CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = FetchWordsByExact(conn, exactProbe);

            List<QueryToken> tokens = BuildTokens(rawGiven, rawFamily, exactRows);
            var substantive = tokens.Where(t => t.IsSubstantive).ToList();
            // When a user enters only an initial or particle alongside a birthdate (e.g., "J." + DOB), keep exact token matching.
            List<QueryToken> activeTokens = substantive.Count > 0 ? substantive : tokens;

            var matchedIds = new HashSet<int>();
            var simplifiedKeys = new HashSet<string>(StringComparer.Ordinal);
            var groupQueryKeys = new HashSet<string>(StringComparer.Ordinal);
            var phoneticCodes = new HashSet<string>(StringComparer.Ordinal);

            foreach (QueryToken tok in activeTokens) {
                if (exactRows.TryGetValue(tok.Word, out NameWordRow? row)) matchedIds.Add(row.Id);
                if (tok.Word.Length > 1) {
                    simplifiedKeys.Add(tok.Simplified);
                    groupQueryKeys.Add(tok.Simplified);
                }
                if (parameters.UseAmphoneBlocking && tok.Word.Length >= 3 && tok.PhoneticCode != null) {
                    phoneticCodes.Add(tok.PhoneticCode);
                }
            }

            if (parameters.UseSpacedFusedBlocking) {
                // Fused pairs expand via Exact + Simplified only (never Name Groups).
                foreach (FusedQueryToken ft in CollectAdjacentFusedTokens(tokens)) {
                    if (exactRows.TryGetValue(ft.Word, out NameWordRow? row)) matchedIds.Add(row.Id);
                    simplifiedKeys.Add(ft.Simplified);
                }
                // For particle-prefixed fused words (e.g. "Vanderberg"), include only the non-particle stem (never the particle alone).
                foreach (QueryToken tok in activeTokens) {
                    if (tok.Word.Length < 6) continue;
                    foreach ((string left, string right) in EnumerateCandidateSplits(tok.Word)) {
                        if (!exactRows.TryGetValue(left, out NameWordRow? leftRow)) continue;
                        if (!exactRows.TryGetValue(right, out NameWordRow? rightRow)) continue;
                        if (leftRow.Weight < 1.0 && right.Length >= 3) {
                            matchedIds.Add(rightRow.Id);
                        }
                    }
                }
            }

            // Query 2: single combined Pass-1 expansion (Simplified + Reviewed Groups + broad Amphone, no Damerau cutoff).
            if (simplifiedKeys.Count > 0 || phoneticCodes.Count > 0) {
                List<string> enabledReasons = parameters.GetEnabledGroupReasons();
                ExpandedWordSets expanded = ExpandNameWords(
                    conn,
                    simplifiedKeys,
                    groupQueryKeys: enabledReasons.Count > 0 ? groupQueryKeys : [],
                    enabledReasons,
                    phoneticCodes,
                    MaxPhoneticRowsPerCode);

                foreach (List<NameWordRow> list in expanded.BySimplified.Values) {
                    foreach (NameWordRow row in list) matchedIds.Add(row.Id);
                }
                foreach (var list in expanded.ByGroupQueryKey.Values) {
                    foreach ((NameWordRow row, _) in list) matchedIds.Add(row.Id);
                }
                foreach (List<NameWordRow> list in expanded.ByPhoneticCode.Values) {
                    foreach (NameWordRow row in list) matchedIds.Add(row.Id);
                }
            }

            return matchedIds;
        }

        // Executes Sql/block_by_birthdate.sql (zero temp tables, MatchIds materialized once, hits IX_Person_Birthdate).
        private static List<CandidatePerson> BlockByBirthdate(
            SqliteConnection conn,
            IReadOnlyList<BirthdateVariant> variants,
            HashSet<int>? nameWordIds) {
            if (variants.Count == 0) return [];
            if (nameWordIds != null && nameWordIds.Count == 0) return [];

            var variantByIso = new Dictionary<string, BirthdateVariant>(variants.Count, StringComparer.Ordinal);
            var isoDates = new List<string>(variants.Count);
            foreach (BirthdateVariant v in variants) {
                string iso = v.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                variantByIso[iso] = v;
                isoDates.Add(iso);
            }

            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = SearchSql.BlockByBirthdateSql;
            cmd.Parameters.AddWithValue("@DatesJson", SerializeStringArray(isoDates));
            cmd.Parameters.AddWithValue("@MatchWordIdsJson",
                nameWordIds == null ? DBNull.Value : SerializeIntArray(nameWordIds));

            var peopleById = new Dictionary<int, (DateOnly Dob, BirthdateVariant Variant, List<CandidateName> Names)>();
            var order = new List<int>();
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                int personId = reader.GetInt32(0);
                string dobIso = reader.GetString(1);
                var name = new CandidateName(
                    reader.GetInt32(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6),
                    reader.GetDouble(7));

                if (!peopleById.TryGetValue(personId, out var entry)) {
                    BirthdateVariant variant = variantByIso[dobIso];
                    entry = (variant.Date, variant, new List<CandidateName>(2));
                    peopleById[personId] = entry;
                    order.Add(personId);
                }
                entry.Names.Add(name);
            }

            BlockingSources sources = nameWordIds != null ? BlockingSources.Both : BlockingSources.Birthdate;
            var candidates = new List<CandidatePerson>(order.Count);
            foreach (int personId in order) {
                var entry = peopleById[personId];
                candidates.Add(new CandidatePerson(
                    personId,
                    entry.Dob,
                    entry.Names[0],
                    entry.Names,
                    sources,
                    entry.Variant,
                    MatchedNameSlots: 0,
                    NameBlockingChannels.None,
                    UsedRareWordRescue: false,
                    BlockingPriority: entry.Variant.Score));
            }
            candidates.Sort((a, b) => {
                int byScore = b.BlockingPriority.CompareTo(a.BlockingPriority);
                return byScore != 0 ? byScore : a.PersonId.CompareTo(b.PersonId);
            });
            return candidates;
        }

        // 2-pass pure-SQL name blocking in 3 SQL queries total (1 exact lookup + 1 combined expansion + 1 Pass-2 block).
        private static NameBlockOutput BlockByName(SqliteConnection conn, string stdGiven, string stdFamily, SearchParameters parameters) {
            string[] rawGiven = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdGiven));
            string[] rawFamily = DeduplicateFieldWords(PersonNameDatabase.SplitWords(stdFamily));
            if (rawGiven.Length == 0 && rawFamily.Length == 0) {
                return NameBlockOutput.Empty("Enter a name or birthdate to search.");
            }

            // Query 1: single exact lookup covering raw query words (for weights & exact hits), fused pairs, and split halves.
            HashSet<string> exactProbe = CollectExactProbeWords(rawGiven, rawFamily, parameters.UseSpacedFusedBlocking);
            Dictionary<string, NameWordRow> exactRows = FetchWordsByExact(conn, exactProbe);

            List<QueryToken> tokens = BuildTokens(rawGiven, rawFamily, exactRows);
            var substantiveTokens = tokens.Where(t => t.IsSubstantive).ToList();
            List<FusedQueryToken> fusedTokens = parameters.UseSpacedFusedBlocking ? CollectAdjacentFusedTokens(tokens) : [];

            if (substantiveTokens.Count == 0) {
                return NameBlockOutput.Empty("Enter at least one non-particle name word (2+ letters) or a birthdate.");
            }

            var slotByTokenIndex = new Dictionary<int, int>(substantiveTokens.Count);
            for (int i = 0; i < substantiveTokens.Count; i++) {
                slotByTokenIndex[substantiveTokens[i].TokenIndex] = i;
            }

            // Map each fused pair to its primary substantive slot. Use -1 for missing particle tokens so a leading particle
            // (e.g., "De La Cruz") never collides with slot 0. Mark IsFullFused only when a 2-word query fuses both words.
            var resolvedFused = new List<ResolvedFusedToken>(fusedTokens.Count);
            foreach (FusedQueryToken ft in fusedTokens) {
                int leftSlot = slotByTokenIndex.TryGetValue(ft.LeftTokenIndex, out int l) ? l : -1;
                int rightSlot = slotByTokenIndex.TryGetValue(ft.RightTokenIndex, out int r) ? r : -1;
                int primarySlot = leftSlot >= 0 ? leftSlot : rightSlot;
                if (primarySlot < 0) continue;
                bool isFullFused = substantiveTokens.Count == 2 && leftSlot >= 0 && rightSlot >= 0 && leftSlot != rightSlot;
                resolvedFused.Add(new ResolvedFusedToken(ft.Word, ft.Simplified, ft.NameType, primarySlot, isFullFused));
            }

            int minRequiredSlots = substantiveTokens.Count >= 2 ? 2 : 1;

            // Query 2: single combined Pass-1 expansion (Simplified + Reviewed Groups + per-code-capped Amphone).
            var allSimplifiedKeys = new HashSet<string>(StringComparer.Ordinal);
            var groupQueryKeys = new HashSet<string>(StringComparer.Ordinal);
            var phoneticCodes = new HashSet<string>(StringComparer.Ordinal);

            foreach (QueryToken tok in substantiveTokens) {
                allSimplifiedKeys.Add(tok.Simplified);
                groupQueryKeys.Add(tok.Simplified);
                if (parameters.UseAmphoneBlocking && tok.Word.Length >= 3 && tok.PhoneticCode != null) {
                    phoneticCodes.Add(tok.PhoneticCode);
                }
            }
            foreach (ResolvedFusedToken ft in resolvedFused) {
                allSimplifiedKeys.Add(ft.Simplified);
            }

            List<string> enabledReasons = parameters.GetEnabledGroupReasons();
            ExpandedWordSets expanded = ExpandNameWords(
                conn,
                allSimplifiedKeys,
                groupQueryKeys: enabledReasons.Count > 0 ? groupQueryKeys : [],
                enabledReasons,
                phoneticCodes,
                MaxPhoneticRowsPerCode);

            // --- BETWEEN PASSES (C#): DamerauOSA filter on Amphone-only hits, priority scoring, and query-slot rarity ---
            var matchByKey = new Dictionary<(int NameWordId, int SlotId), MatchWordEntry>();
            int filteredPhoneticCount = 0;

            void OfferMatch(int nameWordId, int slotId, NameBlockingChannels channel, double weight, int queryNameType, bool isRareSlot, bool isFullFused = false) {
                var key = (nameWordId, slotId);
                if (!matchByKey.TryGetValue(key, out MatchWordEntry existing)) {
                    matchByKey[key] = new MatchWordEntry(nameWordId, slotId, channel, weight, queryNameType, isRareSlot, isFullFused);
                    return;
                }
                matchByKey[key] = new MatchWordEntry(
                    nameWordId,
                    slotId,
                    existing.Channels | channel,
                    Math.Max(existing.ChannelWeight, weight),
                    existing.QueryNameType,
                    existing.IsRareSlot || isRareSlot,
                    existing.IsFullFused || isFullFused);
            }

            foreach (QueryToken tok in substantiveTokens) {
                int slotId = slotByTokenIndex[tok.TokenIndex];
                var strongWordIds = new HashSet<int>();
                var slotStrongFreqById = new Dictionary<int, int>();

                if (exactRows.TryGetValue(tok.Word, out NameWordRow? exactRow)) {
                    strongWordIds.Add(exactRow.Id);
                    slotStrongFreqById[exactRow.Id] = exactRow.Frequency;
                }

                if (expanded.BySimplified.TryGetValue(tok.Simplified, out List<NameWordRow>? simpList)) {
                    foreach (NameWordRow row in simpList) {
                        strongWordIds.Add(row.Id);
                        slotStrongFreqById[row.Id] = row.Frequency;
                    }
                }

                expanded.ByGroupQueryKey.TryGetValue(tok.Simplified, out List<(NameWordRow Row, double GroupSim)>? groupHits);
                if (groupHits != null) {
                    foreach ((NameWordRow row, _) in groupHits) {
                        strongWordIds.Add(row.Id);
                        slotStrongFreqById[row.Id] = row.Frequency;
                    }
                }

                long slotTotalFreq = 0;
                foreach (int freq in slotStrongFreqById.Values) slotTotalFreq += freq;
                bool isRareSlot = parameters.RareWordMaxFrequency > 0
                    && slotTotalFreq > 0
                    && slotTotalFreq <= parameters.RareWordMaxFrequency;

                // All substantive tokens have Weight == 1.0, so channel scores apply directly.
                if (exactRow != null) {
                    OfferMatch(exactRow.Id, slotId, NameBlockingChannels.Exact, 1.0, tok.NameType, isRareSlot);
                }

                if (simpList != null) {
                    double simpScore = SearchParameters.ApplyPenalty(1.0, parameters.SimplifiedNamePenalty + parameters.ShortKeyPenalty(tok.Simplified.Length));
                    foreach (NameWordRow row in simpList) {
                        if (exactRow != null && row.Id == exactRow.Id) continue;
                        OfferMatch(row.Id, slotId, NameBlockingChannels.Simplified, simpScore, tok.NameType, isRareSlot);
                    }
                }

                if (groupHits != null) {
                    double qShortPen = parameters.ShortKeyPenalty(tok.Simplified.Length);
                    foreach ((NameWordRow row, double groupSim) in groupHits) {
                        double grpScore = SearchParameters.ApplyPenalty(
                            groupSim,
                            parameters.NameGroupPenalty + qShortPen + parameters.ShortKeyPenalty(row.Simplified.Length));
                        OfferMatch(row.Id, slotId, NameBlockingChannels.Group, grpScore, tok.NameType, isRareSlot);
                    }
                }

                if (parameters.UseAmphoneBlocking && tok.Word.Length >= 3 && tok.PhoneticCode != null
                    && expanded.ByPhoneticCode.TryGetValue(tok.PhoneticCode, out List<NameWordRow>? phoneList)) {
                    foreach (NameWordRow row in phoneList) {
                        if (strongWordIds.Contains(row.Id)) continue;
                        if (string.Equals(row.Simplified, tok.Simplified, StringComparison.Ordinal)) continue;
                        double damSim = Similarity.DamerauOSA(tok.Word, row.Word);
                        if (damSim < parameters.PhoneticBlockingMinDamerau) {
                            filteredPhoneticCount++;
                            continue;
                        }
                        double phoneScore = SearchParameters.ApplyPenalty(damSim, parameters.AmphonePenalty);
                        OfferMatch(row.Id, slotId, NameBlockingChannels.Phonetic, Math.Max(0.05, phoneScore), tok.NameType, isRareSlot: false);
                    }
                }
            }

            foreach (ResolvedFusedToken ft in resolvedFused) {
                var fusedRows = new Dictionary<int, (NameWordRow Row, bool IsExact)>();
                if (exactRows.TryGetValue(ft.Word, out NameWordRow? exRow)) {
                    fusedRows[exRow.Id] = (exRow, true);
                }
                if (expanded.BySimplified.TryGetValue(ft.Simplified, out List<NameWordRow>? simpList)) {
                    foreach (NameWordRow row in simpList) {
                        if (!fusedRows.ContainsKey(row.Id)) fusedRows[row.Id] = (row, false);
                    }
                }
                if (fusedRows.Count == 0) continue;

                long fusedFreq = fusedRows.Values.Sum(v => (long)v.Row.Frequency);
                bool isRareFused = parameters.RareWordMaxFrequency > 0
                    && fusedFreq > 0
                    && fusedFreq <= parameters.RareWordMaxFrequency;
                double simpScore = SearchParameters.ApplyPenalty(1.0, parameters.SimplifiedNamePenalty + parameters.ShortKeyPenalty(ft.Simplified.Length));

                foreach ((NameWordRow row, bool isExact) in fusedRows.Values) {
                    NameBlockingChannels ch = (isExact ? NameBlockingChannels.Exact : NameBlockingChannels.Simplified) | NameBlockingChannels.SpacedFused;
                    double score = isExact ? 1.0 : simpScore;
                    OfferMatch(row.Id, ft.PrimarySlot, ch, score, ft.NameType, isRareFused, ft.IsFullFused);
                }
            }

            // Build split pairs directly from the exactRows already fetched in Query 1 (zero extra DB round-trips).
            List<SplitPairEntry> splitPairs = parameters.UseSpacedFusedBlocking
                ? BuildSplitPairs(exactRows, substantiveTokens, slotByTokenIndex)
                : [];

            if (matchByKey.Count == 0 && splitPairs.Count == 0) {
                return new NameBlockOutput([], 0, false, 0, filteredPhoneticCount, Notice: null);
            }

            // Query 3 (Pass 2): Static Sql/block_by_name.sql via json_each + CTEs (zero temp tables).
            var byPerson = new Dictionary<int, (DateOnly? Dob, int Slots, NameBlockingChannels Mask, bool Rare, double Score, List<CandidateName> Names)>();
            var orderedIds = new List<int>();

            using (SqliteCommand cmd = conn.CreateCommand()) {
                cmd.CommandText = SearchSql.BlockByNameSql;
                cmd.Parameters.AddWithValue("@MatchWordsJson", SerializeMatchWords(matchByKey.Values));
                cmd.Parameters.AddWithValue("@SplitPairsJson", SerializeSplitPairs(splitPairs));
                cmd.Parameters.AddWithValue("@Tie", SameNameTypeTiebreaker);
                cmd.Parameters.AddWithValue("@MinSlots", minRequiredSlots);
                cmd.Parameters.AddWithValue("@LimitPlusOne", parameters.MaxNameCandidates + 1);

                using SqliteDataReader reader = cmd.ExecuteReader();
                while (reader.Read()) {
                    int personId = reader.GetInt32(0);
                    DateOnly? dob = reader.IsDBNull(1)
                        ? null
                        : DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var name = new CandidateName(
                        reader.GetInt32(7),
                        reader.GetString(8),
                        reader.GetString(9),
                        reader.GetString(10),
                        reader.GetString(11),
                        reader.GetDouble(12));

                    if (!byPerson.TryGetValue(personId, out var entry)) {
                        entry = (
                            dob,
                            reader.GetInt32(3),
                            (NameBlockingChannels)reader.GetInt32(4),
                            reader.GetInt32(5) != 0,
                            reader.GetDouble(6),
                            new List<CandidateName>(2));
                        byPerson[personId] = entry;
                        orderedIds.Add(personId);
                    }
                    entry.Names.Add(name);
                }
            }

            bool truncated = orderedIds.Count > parameters.MaxNameCandidates;
            int returnCount = Math.Min(orderedIds.Count, parameters.MaxNameCandidates);
            var candidates = new List<CandidatePerson>(returnCount);
            for (int i = 0; i < returnCount; i++) {
                int personId = orderedIds[i];
                var e = byPerson[personId];
                candidates.Add(new CandidatePerson(
                    personId,
                    e.Dob,
                    e.Names[0],
                    e.Names,
                    BlockingSources.Name,
                    BirthdateMatch: null,
                    e.Slots,
                    e.Mask,
                    e.Rare,
                    e.Score));
            }

            int expandedDistinctWords = matchByKey.Keys.Select(k => k.NameWordId).Distinct().Count();
            return new NameBlockOutput(candidates, candidates.Count, truncated, expandedDistinctWords, filteredPhoneticCount, Notice: null);
        }

        // Collects raw query words, within-field adjacent fused pairs, and candidate split halves for a single exact SQL lookup.
        private static HashSet<string> CollectExactProbeWords(string[] rawGiven, string[] rawFamily, bool includeSpacedFused) {
            var probe = new HashSet<string>(StringComparer.Ordinal);
            void CollectField(string[] field) {
                for (int i = 0; i < field.Length; i++) {
                    string w = field[i];
                    probe.Add(w);
                    if (!includeSpacedFused) continue;
                    if (i + 1 < field.Length && w.Length > 1 && field[i + 1].Length > 1) {
                        string fused = w + field[i + 1];
                        if (fused.Length <= PersonNameDatabase.MaxWordLength) probe.Add(fused);
                    }
                    if (w.Length >= 6) {
                        foreach ((string left, string right) in EnumerateCandidateSplits(w)) {
                            probe.Add(left);
                            probe.Add(right);
                        }
                    }
                }
            }
            CollectField(rawGiven);
            CollectField(rawFamily);
            return probe;
        }

        // Generates candidate 2-part splits of a word (len >= 6): either both halves >= 3, or a 2-letter left prefix
        // (verified as a low-weight particle after NameWord lookup) with right >= 4.
        private static IEnumerable<(string Left, string Right)> EnumerateCandidateSplits(string word) {
            for (int splitAt = 2; splitAt <= word.Length - 2; splitAt++) {
                string left = word[..splitAt];
                string right = word[splitAt..];
                if (left.Length >= 3 && right.Length < 3) continue;
                yield return (left, right);
            }
        }

        // Qualifies a split pair: either both halves are at least 3 letters, or left is a known low-weight particle.
        private static bool IsQualifyingSplit(string left, NameWordRow leftRow, string right) =>
            (left.Length >= 3 && right.Length >= 3) || (leftRow.Weight < 1.0 && right.Length >= 2);

        // Removes duplicate tokens within a single name field while keeping first-occurrence order.
        private static string[] DeduplicateFieldWords(string[] words) {
            if (words.Length <= 1) return words;
            var seen = new HashSet<string>(words.Length, StringComparer.Ordinal);
            var unique = new List<string>(words.Length);
            foreach (string w in words) {
                if (seen.Add(w)) unique.Add(w);
            }
            return unique.ToArray();
        }

        // Builds classified query tokens for both name fields using weights fetched from NameWord.
        private static List<QueryToken> BuildTokens(string[] rawGiven, string[] rawFamily, Dictionary<string, NameWordRow> exactRows) {
            var tokens = new List<QueryToken>(rawGiven.Length + rawFamily.Length);
            AddFieldTokens(rawGiven, GivenNameType, exactRows, tokens);
            AddFieldTokens(rawFamily, FamilyNameType, exactRows, tokens);
            return tokens;
        }

        // Appends classified tokens for one name field (unseen words default to substantive Weight = 1.0).
        private static void AddFieldTokens(string[] fieldWords, int nameType, Dictionary<string, NameWordRow> exactRows, List<QueryToken> target) {
            for (int i = 0; i < fieldWords.Length; i++) {
                string word = fieldWords[i];
                double weight = exactRows.TryGetValue(word, out NameWordRow? row) ? row.Weight : 1.0;
                bool isSubstantive = word.Length > 1 && weight >= 1.0;
                string simplified = PersonNameDatabase.SimplifiedKey(word);
                string? phonetic = word.Length >= 3 ? PersonNameDatabase.PhoneticCode(word) : null;
                target.Add(new QueryToken(target.Count, word, simplified, phonetic, nameType, i + 1, isSubstantive));
            }
        }

        // Generates adjacent 2-word fused tokens strictly within one NameType (never crossing Given/Family).
        private static List<FusedQueryToken> CollectAdjacentFusedTokens(List<QueryToken> allTokens) {
            var result = new List<FusedQueryToken>();
            for (int i = 0; i < allTokens.Count - 1; i++) {
                QueryToken left = allTokens[i];
                QueryToken right = allTokens[i + 1];
                if (left.NameType != right.NameType) continue;
                if (left.Word.Length == 1 || right.Word.Length == 1) continue;
                if (!left.IsSubstantive && !right.IsSubstantive) continue;
                string fused = left.Word + right.Word;
                if (fused.Length > PersonNameDatabase.MaxWordLength) continue;
                result.Add(new FusedQueryToken(fused, PersonNameDatabase.SimplifiedKey(fused), left.NameType, left.TokenIndex, right.TokenIndex));
            }
            return result;
        }

        // Resolves valid adjacent split-word pairs from already-fetched exact NameWord rows.
        private static List<SplitPairEntry> BuildSplitPairs(
            Dictionary<string, NameWordRow> exactRows,
            List<QueryToken> substantiveTokens,
            Dictionary<int, int> slotByTokenIndex) {
            var pairs = new List<SplitPairEntry>();
            var dedupe = new HashSet<(int LeftId, int RightId, int SlotId)>();
            foreach (QueryToken tok in substantiveTokens) {
                if (tok.Word.Length < 6) continue;
                int slotId = slotByTokenIndex[tok.TokenIndex];
                foreach ((string left, string right) in EnumerateCandidateSplits(tok.Word)) {
                    if (!exactRows.TryGetValue(left, out NameWordRow? leftRow)) continue;
                    if (!exactRows.TryGetValue(right, out NameWordRow? rightRow)) continue;
                    if (!IsQualifyingSplit(left, leftRow, right)) continue;
                    if (dedupe.Add((leftRow.Id, rightRow.Id, slotId))) {
                        pairs.Add(new SplitPairEntry(leftRow.Id, rightRow.Id, slotId, 0.98, tok.NameType));
                    }
                }
            }
            return pairs;
        }

        // Fetches exact NameWord rows via Sql/fetch_words_by_exact.sql (shared with CandidateScorer).
        internal static Dictionary<string, NameWordRow> FetchWordsByExact(SqliteConnection conn, HashSet<string> words) {
            var result = new Dictionary<string, NameWordRow>(StringComparer.Ordinal);
            if (words.Count == 0) return result;
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = SearchSql.FetchWordsByExactSql;
            cmd.Parameters.AddWithValue("@WordsJson", SerializeStringArray(words));
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                string? phonetic = reader.IsDBNull(5) ? null : reader.GetString(5);
                var row = new NameWordRow(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetDouble(3), reader.GetInt32(4), phonetic);
                result[row.Word] = row;
            }
            return result;
        }

        // Executes Sql/expand_name_words.sql to fetch Simplified, Reviewed Group, and per-code-capped Amphone matches in one round-trip.
        private static ExpandedWordSets ExpandNameWords(
            SqliteConnection conn,
            IEnumerable<string> simplifiedKeys,
            IEnumerable<string> groupQueryKeys,
            IReadOnlyList<string> enabledReasons,
            IEnumerable<string> phoneticCodes,
            int maxPhoneticRowsPerCode) {
            var bySimplified = new Dictionary<string, List<NameWordRow>>(StringComparer.Ordinal);
            var byGroupQueryKey = new Dictionary<string, List<(NameWordRow Row, double GroupSim)>>(StringComparer.Ordinal);
            var byPhoneticCode = new Dictionary<string, List<NameWordRow>>(StringComparer.Ordinal);

            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = SearchSql.ExpandNameWordsSql;
            cmd.Parameters.AddWithValue("@SimplifiedKeysJson", SerializeStringArray(simplifiedKeys));
            cmd.Parameters.AddWithValue("@GroupQueryKeysJson", SerializeStringArray(groupQueryKeys));
            cmd.Parameters.AddWithValue("@ReasonsJson", SerializeStringArray(enabledReasons));
            cmd.Parameters.AddWithValue("@PhoneticCodesJson", SerializeStringArray(phoneticCodes));
            cmd.Parameters.AddWithValue("@MaxPhoneticRowsPerCode", maxPhoneticRowsPerCode);

            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read()) {
                int sourceKind = reader.GetInt32(0);
                string queryKey = reader.GetString(1);
                double groupSim = reader.GetDouble(2);
                var row = new NameWordRow(reader.GetInt32(3), reader.GetString(4), reader.GetString(5), reader.GetDouble(6), reader.GetInt32(7));
                switch (sourceKind) {
                    case 2:
                        AddToList(bySimplified, queryKey, row);
                        break;
                    case 3:
                        AddToList(byGroupQueryKey, queryKey, (row, groupSim));
                        break;
                    case 4:
                        AddToList(byPhoneticCode, queryKey, row);
                        break;
                }
            }
            return new ExpandedWordSets(bySimplified, byGroupQueryKey, byPhoneticCode);
        }

        private static void AddToList<T>(Dictionary<string, List<T>> map, string key, T value) {
            if (!map.TryGetValue(key, out List<T>? list)) {
                list = [];
                map[key] = list;
            }
            list.Add(value);
        }

        // Trim-safe, single-allocation JSON serializer backed by ArrayBufferWriter<byte> (compatible with PublishTrimmed=true).
        private static string SerializeJson(Action<Utf8JsonWriter> write) {
            var buffer = new ArrayBufferWriter<byte>(256);
            using (var writer = new Utf8JsonWriter(buffer)) {
                write(writer);
            }
            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }

        internal static string SerializeStringArray(IEnumerable<string> values) => SerializeJson(writer => {
            writer.WriteStartArray();
            foreach (string v in values) writer.WriteStringValue(v);
            writer.WriteEndArray();
        });

        internal static string SerializeIntArray(IEnumerable<int> values) => SerializeJson(writer => {
            writer.WriteStartArray();
            foreach (int v in values) writer.WriteNumberValue(v);
            writer.WriteEndArray();
        });

        private static string SerializeMatchWords(IEnumerable<MatchWordEntry> entries) => SerializeJson(writer => {
            writer.WriteStartArray();
            foreach (MatchWordEntry m in entries) {
                writer.WriteStartObject();
                writer.WriteNumber("id", m.NameWordId);
                writer.WriteNumber("slot", m.SlotId);
                writer.WriteNumber("mask", (int)m.Channels);
                writer.WriteNumber("weight", m.ChannelWeight);
                writer.WriteNumber("type", m.QueryNameType);
                writer.WriteNumber("rare", m.IsRareSlot ? 1 : 0);
                writer.WriteNumber("fullFused", m.IsFullFused ? 1 : 0);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        });

        private static string SerializeSplitPairs(IEnumerable<SplitPairEntry> entries) => SerializeJson(writer => {
            writer.WriteStartArray();
            foreach (SplitPairEntry sp in entries) {
                writer.WriteStartObject();
                writer.WriteNumber("left", sp.LeftWordId);
                writer.WriteNumber("right", sp.RightWordId);
                writer.WriteNumber("slot", sp.SlotId);
                writer.WriteNumber("weight", sp.ChannelWeight);
                writer.WriteNumber("type", sp.QueryNameType);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        });

        private static long QueryInt64(SqliteConnection conn, string sql) {
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        // Tokenized word from the search query with its NameWord-derived classification.
        private sealed record QueryToken(
            int TokenIndex,
            string Word,
            string Simplified,
            string? PhoneticCode,
            int NameType,
            int Position,
            bool IsSubstantive);

        // Candidate adjacent 2-word concatenation within a single name field.
        private sealed record FusedQueryToken(
            string Word,
            string Simplified,
            int NameType,
            int LeftTokenIndex,
            int RightTokenIndex);

        // Fused token mapped to its primary substantive slot (IsFullFused = true only on 2-word queries fusing both words).
        private sealed record ResolvedFusedToken(
            string Word,
            string Simplified,
            int NameType,
            int PrimarySlot,
            bool IsFullFused);

        // NameWord row projection returned by Pass-1 and Stage-2 SQL lookups.
        internal sealed record NameWordRow(
            int Id,
            string Word,
            string Simplified,
            double Weight,
            int Frequency,
            string? PhoneticCode = null);

        // Grouped Pass-1 expansion results returned by Sql/expand_name_words.sql.
        private sealed record ExpandedWordSets(
            Dictionary<string, List<NameWordRow>> BySimplified,
            Dictionary<string, List<(NameWordRow Row, double GroupSim)>> ByGroupQueryKey,
            Dictionary<string, List<NameWordRow>> ByPhoneticCode);

        // Deduplicated Pass-2 input row serialized into @MatchWordsJson.
        private readonly record struct MatchWordEntry(
            int NameWordId,
            int SlotId,
            NameBlockingChannels Channels,
            double ChannelWeight,
            int QueryNameType,
            bool IsRareSlot,
            bool IsFullFused);

        // Qualifying adjacent split-word pair serialized into @SplitPairsJson.
        private readonly record struct SplitPairEntry(
            int LeftWordId,
            int RightWordId,
            int SlotId,
            double ChannelWeight,
            int QueryNameType);

        // Internal Pass-2 return bundle before wrapping into BlockingResult.
        private sealed record NameBlockOutput(
            List<CandidatePerson> Candidates,
            int TotalReturned,
            bool Truncated,
            int ExpandedWordCount,
            int FilteredPhoneticWordCount,
            string? Notice) {
            public static NameBlockOutput Empty(string notice) => new([], 0, false, 0, 0, notice);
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
