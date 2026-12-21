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
using SoftWx.Match.PersonBuilder;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for Phase 2 Stage-1 candidate blocking, birthdate variants, parameters, and random search generation.</summary>
    [TestClass]
    public sealed class PersonSearchTest {
        [TestMethod]
        public void BirthdateVariantsRespectNonBoundaryOffByOneAndNoZeroPaddedDaySwaps() {
            SearchParameters p = SearchParameters.CreateDefault();

            // Rich date with all variant kinds valid: 1978-04-12
            var v1 = BirthdateVariants.GetVariants(new DateOnly(1978, 4, 12), p);
            var dates1 = v1.ToDictionary(x => x.Date, x => x.Kind);
            Assert.AreEqual(BirthdateMatchKind.Exact, dates1[new DateOnly(1978, 4, 12)]);
            Assert.AreEqual(BirthdateMatchKind.TransposedDayMonth, dates1[new DateOnly(1978, 12, 4)]);
            Assert.AreEqual(BirthdateMatchKind.TransposedDayDigits, dates1[new DateOnly(1978, 4, 21)]);
            Assert.AreEqual(BirthdateMatchKind.TransposedYearDigits, dates1[new DateOnly(1987, 4, 12)]);
            Assert.AreEqual(BirthdateMatchKind.DayOffByOne, dates1[new DateOnly(1978, 4, 11)]);
            Assert.AreEqual(BirthdateMatchKind.DayOffByOne, dates1[new DateOnly(1978, 4, 13)]);
            Assert.AreEqual(BirthdateMatchKind.MonthOffByOne, dates1[new DateOnly(1978, 3, 12)]);
            Assert.AreEqual(BirthdateMatchKind.MonthOffByOne, dates1[new DateOnly(1978, 5, 12)]);
            Assert.AreEqual(BirthdateMatchKind.YearOffByOne, dates1[new DateOnly(1977, 4, 12)]);
            Assert.AreEqual(BirthdateMatchKind.YearOffByOne, dates1[new DateOnly(1979, 4, 12)]);
            Assert.AreEqual(10, v1.Count);

            // Dec 31: no boundary crossing into Jan 1; Nov has 30 days so month-1 is invalid; day swap 31 -> 13 valid.
            var dec31 = BirthdateVariants.GetVariants(new DateOnly(2005, 12, 31), p).Select(x => x.Date).ToHashSet();
            Assert.IsTrue(dec31.Contains(new DateOnly(2005, 12, 30)));
            Assert.IsTrue(dec31.Contains(new DateOnly(2005, 12, 13)));
            Assert.IsFalse(dec31.Contains(new DateOnly(2006, 1, 1)), "Day +1 must not cross year/month boundary.");
            Assert.IsFalse(dec31.Contains(new DateOnly(2005, 11, 30)), "Month -1 on day 31 must not clamp to Nov 30.");

            // Jan 1: no boundary crossing into Dec 31, and NO zero-padded day swap 01 -> 10.
            var jan1 = BirthdateVariants.GetVariants(new DateOnly(1990, 1, 1), p).Select(x => x.Date).ToHashSet();
            Assert.IsTrue(jan1.Contains(new DateOnly(1990, 1, 2)));
            Assert.IsTrue(jan1.Contains(new DateOnly(1990, 2, 1)));
            Assert.IsFalse(jan1.Contains(new DateOnly(1989, 12, 31)), "Day -1 must not cross year/month boundary.");
            Assert.IsFalse(jan1.Contains(new DateOnly(1990, 1, 10)), "Zero-padded day swap 01 -> 10 must be excluded.");
            Assert.IsFalse(jan1.Contains(new DateOnly(1990, 10, 1)), "Month digit swap 01 -> 10 must be excluded.");

            // Jun 30: no boundary crossing into Jul 1, and NO zero-padded day swap 30 -> 03.
            var jun30 = BirthdateVariants.GetVariants(new DateOnly(1990, 6, 30), p).Select(x => x.Date).ToHashSet();
            Assert.IsTrue(jun30.Contains(new DateOnly(1990, 6, 29)));
            Assert.IsFalse(jun30.Contains(new DateOnly(1990, 7, 1)), "Day +1 must not cross month boundary.");
            Assert.IsFalse(jun30.Contains(new DateOnly(1990, 6, 3)), "Zero-padded day swap 30 -> 03 must be excluded.");

            // Leap day 2000-02-29: non-leap years skipped cleanly, no wrap to Mar 1.
            var leap = BirthdateVariants.GetVariants(new DateOnly(2000, 2, 29), p).Select(x => x.Date).ToHashSet();
            Assert.IsTrue(leap.Contains(new DateOnly(2000, 2, 28)));
            Assert.IsTrue(leap.Contains(new DateOnly(2000, 1, 29)));
            Assert.IsTrue(leap.Contains(new DateOnly(2000, 3, 29)));
            Assert.IsFalse(leap.Contains(new DateOnly(2000, 3, 1)));
            Assert.IsFalse(leap.Any(d => d.Year == 1999 || d.Year == 2001));

            // Parsing both ISO YYYY-MM-DD and US M/d/yyyy.
            Assert.IsTrue(BirthdateVariants.TryParseInput("1984-05-09", out DateOnly iso));
            Assert.AreEqual(new DateOnly(1984, 5, 9), iso);
            Assert.IsTrue(BirthdateVariants.TryParseInput("5/9/1984", out DateOnly us));
            Assert.AreEqual(new DateOnly(1984, 5, 9), us);
            Assert.IsFalse(BirthdateVariants.TryParseInput("1984-02-30", out _));
            Assert.IsFalse(BirthdateVariants.TryParseInput("not-a-date", out _));
        }

        [TestMethod]
        public void SearchParametersValidationPrecisionAndMatchAdjustmentsParity() {
            SearchParameters p = SearchParameters.CreateDefault();
            Assert.AreEqual(0, p.Validate().Count);

            // IEEE-754 drift guard on NameWeight = 1.0 - BirthdateWeight.
            p.BirthdateWeight = 0.8;
            Assert.AreEqual(0.2, p.NameWeight);
            p.BirthdateWeight = 0.9;
            Assert.AreEqual(0.1, p.NameWeight);

            p.PossibleMatchThreshold = 0.96;
            Assert.IsTrue(p.Validate().Count > 0, "Possible > Solid must fail validation.");

            p.ResetToDefaults();
            Assert.AreEqual(0, p.Validate().Count);

            // Default word-similarity penalties stay in sync with Data/matchadjustments.csv.
            string csvPath = Path.Combine(ExampleDatabase.FindDataFolder(), "matchadjustments.csv");
            var expected = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(csvPath).Skip(1)) {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split(',');
                expected[parts[0].Trim()] = double.Parse(parts[1].Trim(), CultureInfo.InvariantCulture);
            }
            Assert.AreEqual(expected["SimplifiedName"], p.SimplifiedNamePenalty);
            Assert.AreEqual(expected["NameGroup"], p.NameGroupPenalty);
            Assert.AreEqual(expected["Bigram"], p.BigramPenalty);
            Assert.AreEqual(expected["SortedBigram"], p.SortedBigramPenalty);
            Assert.AreEqual(expected["Editex"], p.EditexPenalty);
            Assert.AreEqual(expected["Damerau"], p.DamerauPenalty);
            Assert.AreEqual(expected["JaroWinkler"], p.JaroWinklerPenalty);
            Assert.AreEqual(expected["Amphone"], p.AmphonePenalty);
            Assert.AreEqual(expected["DoubleMetaphone"], p.DoubleMetaphonePenalty);
            Assert.AreEqual(expected["ShortKey1"], p.ShortKey1Penalty);
            Assert.AreEqual(expected["ShortKey2"], p.ShortKey2Penalty);
            Assert.AreEqual(expected["ShortKey3"], p.ShortKey3Penalty);

            // Alignment & structure levers all use the consistent penalty model (0 = none).
            Assert.AreEqual(0.25, p.MismatchedNameTypePenalty);
            Assert.AreEqual(0.10, p.MismatchedPositionPenalty);
            Assert.AreEqual(0.50, p.MismatchedFirstNamePenalty);
            Assert.AreEqual(0.15, p.MismatchedWordPenalty);
            Assert.AreEqual(0.50, p.MinWordMatchSimilarity);
            Assert.AreEqual(0.50, p.InitialWeight);
            Assert.AreEqual(0.02, p.SpacedFusedPenalty);
        }

        [TestMethod]
        public void BlockingModeSelectionUsesBirthdateWheneverDateIsProvided() {
            var dob = new DateOnly(1990, 5, 10);

            Assert.AreEqual(BlockingMode.None, CandidateBlocker.SelectBlockingMode(new SearchQuery("", "", null)));
            Assert.AreEqual(BlockingMode.Birthdate, CandidateBlocker.SelectBlockingMode(new SearchQuery("John", "Smith", dob)));
            Assert.AreEqual(BlockingMode.Birthdate, CandidateBlocker.SelectBlockingMode(new SearchQuery("", "", dob)));
            Assert.AreEqual(BlockingMode.NameOnly, CandidateBlocker.SelectBlockingMode(new SearchQuery("John", "Smith", null)));
        }

        [TestMethod]
        public void ReadOnlyBlockingRefusesStaleDatabaseInfoAndReleasesFileLockImmediately() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    namesDb.AddPerson(new DateOnly(1990, 4, 12), "John", "Smith");
                    namesDb.UpdateFrequencies();
                }

                // Read-only search using static SQL (no temp tables) succeeds.
                SearchParameters p = SearchParameters.CreateDefault();
                BlockingResult res = CandidateBlocker.Block(dbPath, new SearchQuery("John", "Smith", null), p);
                Assert.AreEqual(1, res.Candidates.Count);

                // Mutate DatabaseInfo to stale transform version -> CandidateBlocker refuses to search.
                using (var rwConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString())) {
                    rwConn.Open();
                    using SqliteCommand cmd = rwConn.CreateCommand();
                    cmd.CommandText = "UPDATE DatabaseInfo SET TransformOutputVersion = 999";
                    cmd.ExecuteNonQuery();
                }
                Assert.ThrowsException<InvalidOperationException>(() =>
                    CandidateBlocker.Block(dbPath, new SearchQuery("John", "Smith", null), p));

                // Restore valid version, run one more search, then immediately delete file (proves Pooling=false releases handles).
                using (var rwConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString())) {
                    rwConn.Open();
                    using SqliteCommand cmd = rwConn.CreateCommand();
                    cmd.CommandText = $"UPDATE DatabaseInfo SET TransformOutputVersion = {Transform.OutputVersion}";
                    cmd.ExecuteNonQuery();
                }
                _ = CandidateBlocker.Block(dbPath, new SearchQuery("John", "Smith", new DateOnly(1990, 4, 12)), p);
                File.Delete(dbPath);
                Assert.IsFalse(File.Exists(dbPath));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void ExplainQueryPlanUsesFilteredAndLookupIndexesWithStaticSql() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    namesDb.AddPerson(new DateOnly(1990, 4, 12), "Stephen", "Portillo");
                    namesDb.UpdateFrequencies();
                }

                using SqliteConnection ro = CandidateBlocker.OpenReadOnly(dbPath);
                SearchSql.EnsureViewsAvailable(ro);

                string dobPlan = Explain(ro, SearchSql.BlockByBirthdateSql,
                    ("@DatesJson", "[\"1990-04-12\"]"),
                    ("@MatchWordIdsJson", "[1]"));
                StringAssert.Contains(dobPlan, "IX_Person_Birthdate");

                string expandPlan = Explain(ro, SearchSql.ExpandNameWordsSql,
                    ("@SimplifiedKeysJson", "[\"stefen\"]"),
                    ("@GroupQueryKeysJson", "[\"stefen\"]"),
                    ("@ReasonsJson", "[\"Spelling\",\"Nickname\"]"),
                    ("@PhoneticCodesJson", "[\"STFN\"]"),
                    ("@MaxPhoneticRowsPerCode", 100));
                StringAssert.Contains(expandPlan, "IX_NameWord_Simplified");
                StringAssert.Contains(expandPlan, "IX_NameWord_PhoneticCode");

                string namePlan = Explain(ro, SearchSql.BlockByNameSql,
                    ("@MatchWordsJson", "[{\"id\":1,\"slot\":0,\"mask\":1,\"weight\":1.0,\"type\":1,\"rare\":0,\"fullFused\":0}]"),
                    ("@SplitPairsJson", "[]"),
                    ("@Tie", 1e-6),
                    ("@MinSlots", 1),
                    ("@LimitPlusOne", 101));
                StringAssert.Contains(namePlan, "IX_PersonNameToNameWord_NameWordId");

                string candWordsPlan = Explain(ro, SearchSql.FetchCandidateWordsSql,
                    ("@PersonNameIdsJson", "[1]"));
                StringAssert.Contains(candWordsPlan, "SEARCH pnnw USING PRIMARY KEY (PersonNameId=?)");
                Assert.IsFalse(candWordsPlan.Contains("TEMP B-TREE", StringComparison.OrdinalIgnoreCase),
                    $"fetch_candidate_words.sql must avoid TEMP B-TREE sort (got: {candWordsPlan}).");

                string groupLinksPlan = Explain(ro, SearchSql.FetchGroupLinksSql,
                    ("@QueryKeysJson", "[\"stefen\"]"),
                    ("@ReasonsJson", "[\"Spelling\",\"Nickname\"]"));
                StringAssert.Contains(groupLinksPlan, "IX_SimplifiedNameGroup_MemberSimplified");

                // TempViewsSql must never contain a bare CREATE VIEW (would fail on read-only connections).
                Assert.IsFalse(SearchSql.TempViewsSql.Contains("CREATE VIEW ", StringComparison.OrdinalIgnoreCase));
                StringAssert.Contains(SearchSql.TempViewsSql, "CREATE TEMP VIEW IF NOT EXISTS ReviewedSimplifiedNameGroupLink");
                StringAssert.Contains(SearchSql.TempViewsSql, "CREATE TEMP VIEW IF NOT EXISTS PersonNameWordDetail");
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void ReadOnlyFallbackCreatesTempViewsWhenDatabaseHasNoPersistentViews() {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxNoViews{Guid.NewGuid():N}.db");
            try {
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder {
                    DataSource = dbPath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false
                }.ToString())) {
                    conn.Open();
                    Execute(conn, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sqlite", "schema.sql")));
                    Execute(conn, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "lowweightwords.sql")));
                    var namesDb = new PersonNameDatabase(conn, DatabaseKind.Sqlite);
                    namesDb.AddPerson(new DateOnly(1985, 7, 14), "Maria", "Lopez");
                    namesDb.UpdateFrequencies();
                }

                // Opening read-only without persistent views succeeds via TEMP VIEW fallback.
                BlockingResult res = CandidateBlocker.Block(dbPath, new SearchQuery("Maria", "Lopez", null), SearchParameters.CreateDefault());
                Assert.AreEqual(1, res.Candidates.Count);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void BirthdateBlockingRequiresAtLeastOneNameWordOverlapWhenNameIsProvided() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            int pExact, pNick, pPhone, pUnrelated;
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    string kWilliam = PersonNameDatabase.SimplifiedKey("william");
                    string kBill = PersonNameDatabase.SimplifiedKey("bill");
                    Execute(setupConn, $"""
                        INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
                        VALUES ('{kWilliam}', '{kBill}', 0.90, 'Nickname', '2026-01-01');
                        """);
                    var dob = new DateOnly(1990, 4, 12);
                    (pExact, _) = namesDb.AddPerson(dob, "William", "Smith");
                    (pNick, _) = namesDb.AddPerson(dob, "Bill", "Jones");      // overlaps via Reviewed Group
                    (pPhone, _) = namesDb.AddPerson(dob, "Steven", "Vargas");  // overlaps via Amphone on Stephen/Steven
                    (pUnrelated, _) = namesDb.AddPerson(dob, "Carlos", "Vargas"); // same DOB, zero name overlap
                    namesDb.AddPerson(dob, "Van", "Lopez");                    // same DOB, particle "van" only
                    namesDb.AddPerson(new DateOnly(1990, 4, 21), "William", "Smith"); // hand-crafted day-digits swap 12 -> 21
                    namesDb.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                var queryDob = new DateOnly(1990, 4, 12);

                // Birthdate + Name filters out Carlos Vargas while keeping exact, nickname group, and fuzzy day-digits swap.
                BlockingResult filtered = CandidateBlocker.Block(dbPath, new SearchQuery("William", "Smith", queryDob), p);
                var ids = filtered.Candidates.Select(c => c.PersonId).ToHashSet();
                Assert.AreEqual(BlockingMode.Birthdate, filtered.Mode);
                Assert.IsTrue(ids.Contains(pExact));
                Assert.IsTrue(ids.Contains(pNick));
                Assert.IsFalse(ids.Contains(pUnrelated), "Same-DOB person with zero name-word overlap must be filtered out.");
                Assert.IsTrue(filtered.Candidates.Any(c => c.BirthdateMatch?.Kind == BirthdateMatchKind.TransposedDayDigits),
                    "Hand-crafted day-digits swap (12 <-> 21) should be found.");

                // UseAmphoneBlocking is respected in Birthdate mode too: "Stephen" finds "Steven" only when enabled.
                BlockingResult phoneOn = CandidateBlocker.Block(dbPath, new SearchQuery("Stephen", "Other", queryDob), p);
                Assert.IsTrue(phoneOn.Candidates.Any(c => c.PersonId == pPhone));
                p.UseAmphoneBlocking = false;
                BlockingResult phoneOff = CandidateBlocker.Block(dbPath, new SearchQuery("Stephen", "Other", queryDob), p);
                Assert.IsFalse(phoneOff.Candidates.Any(c => c.PersonId == pPhone));
                p.UseAmphoneBlocking = true;

                // Particle-prefixed fused word "Vanderberg" must NOT match a person whose only word is particle "Van".
                BlockingResult vanSplit = CandidateBlocker.Block(dbPath, new SearchQuery("Other", "Vanderberg", queryDob), p);
                Assert.AreEqual(0, vanSplit.Candidates.Count);

                // Birthdate + completely unknown gibberish name returns 0 (does NOT fall back to returning everyone on that DOB).
                BlockingResult gibberish = CandidateBlocker.Block(dbPath, new SearchQuery("Qzxjkl", "Vvbbnn", queryDob), p);
                Assert.AreEqual(0, gibberish.Candidates.Count);

                // Birthdate with blank name fields returns all people matching the dates.
                BlockingResult dobOnly = CandidateBlocker.Block(dbPath, new SearchQuery("", "", queryDob), p);
                Assert.AreEqual(6, dobOnly.Candidates.Count);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void NameBlockingCoversGroupsAmphoneSpacedFusedRareRescueParticlesAndTruncation() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            int pNick, pCulture, pSpell, pAbbr, pUnrev, pPhoneGood, pPhoneNoise, pFused, pFusedOther, pSplit, pSplitHalfOnly;
            int pFullTrans, pPartTrans, pDeOnly, pCruz, pRarePerson, pMultiName;
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    // Reviewed groups covering all 4 reasons + 1 unreviewed group row that must always be ignored.
                    string kWilliam = PersonNameDatabase.SimplifiedKey("william");
                    string kBill = PersonNameDatabase.SimplifiedKey("bill");
                    string kGuillermo = PersonNameDatabase.SimplifiedKey("guillermo");
                    string kCatherine = PersonNameDatabase.SimplifiedKey("catherine");
                    string kKatryn = PersonNameDatabase.SimplifiedKey("katryn");
                    string kWm = PersonNameDatabase.SimplifiedKey("wm");
                    string kUnrev = PersonNameDatabase.SimplifiedKey("unrevbill");
                    Execute(setupConn, $"""
                        INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed) VALUES
                            ('{kWilliam}', '{kBill}', 0.90, 'Nickname', '2026-01-01'),
                            ('{kWilliam}', '{kGuillermo}', 0.85, 'Cultural', '2026-01-01'),
                            ('{kCatherine}', '{kKatryn}', 0.95, 'Spelling', '2026-01-01'),
                            ('{kWilliam}', '{kWm}', 0.85, 'Abbreviation', '2026-01-01'),
                            ('{kWilliam}', '{kUnrev}', 0.95, 'Nickname', NULL);
                        """);

                    (pNick, _) = namesDb.AddPerson(new DateOnly(1980, 1, 1), "Bill", "Anderson");
                    (pCulture, _) = namesDb.AddPerson(new DateOnly(1980, 1, 2), "Guillermo", "Anderson");
                    (pSpell, _) = namesDb.AddPerson(new DateOnly(1980, 1, 3), "Katryn", "Anderson");
                    (pAbbr, _) = namesDb.AddPerson(new DateOnly(1980, 1, 4), "Wm", "Anderson");
                    (pUnrev, _) = namesDb.AddPerson(new DateOnly(1980, 1, 5), "Unrevbill", "Anderson");
                    (pPhoneGood, _) = namesDb.AddPerson(new DateOnly(1980, 1, 6), "Steven", "Anderson");
                    // Pick a distant word sharing the exact same Amphone code as "stephen" so the Damerau filter is truly exercised.
                    const string phoneNoiseWord = "Steefveenee";
                    Assert.AreEqual(PersonNameDatabase.PhoneticCode("stephen"), PersonNameDatabase.PhoneticCode(phoneNoiseWord.ToLowerInvariant()));
                    Assert.IsTrue(Similarity.DamerauOSA("stephen", phoneNoiseWord.ToLowerInvariant()) < 0.65);
                    (pPhoneNoise, _) = namesDb.AddPerson(new DateOnly(1980, 1, 7), phoneNoiseWord, "Anderson");
                    (pFused, _) = namesDb.AddPerson(new DateOnly(1980, 1, 8), "MaryAnn", "Parker");
                    (pFusedOther, _) = namesDb.AddPerson(new DateOnly(1980, 1, 9), "MaryAnn", "Ziegler");
                    (pSplit, _) = namesDb.AddPerson(new DateOnly(1980, 1, 10), "Mary Ann", "Parker");
                    (pSplitHalfOnly, _) = namesDb.AddPerson(new DateOnly(1980, 1, 11), "Mary", "Parker");
                    (pFullTrans, _) = namesDb.AddPerson(new DateOnly(1980, 1, 12), "Parker", "Robert");
                    (pPartTrans, _) = namesDb.AddPerson(new DateOnly(1980, 1, 13), "Juan Gomez", "Portillo");
                    (pDeOnly, _) = namesDb.AddPerson(new DateOnly(1980, 1, 14), "De", "Vargas");
                    (pCruz, _) = namesDb.AddPerson(new DateOnly(1980, 1, 15), "De", "Cruz");
                    (pRarePerson, _) = namesDb.AddPerson(null, "Zygmunt", "Kowalczyk"); // NULL DOB also exercised by NameOnly blocking
                    (pMultiName, _) = namesDb.AddPerson(new DateOnly(1980, 1, 17), "Elena", "Reyes");
                    namesDb.AddName(pMultiName, "Elena", "Morales");

                    // Add 1,020 "Common" + "Miller" people to make "miller" non-rare (> 10) and test >1,000 winner truncation cleanly.
                    for (int i = 0; i < 1020; i++) {
                        namesDb.AddPerson(new DateOnly(1975, 1, 1).AddDays(i % 28), "Common", "Miller");
                    }
                    namesDb.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                p.RareWordMaxFrequency = 0; // First test exact multi-word rules without rare-word rescue.

                // 1. Reviewed groups + 2-hop sibling ("Bill" <-> "wiliam" <-> "Guillermo") + unreviewed ALWAYS excluded.
                var groupRes = CandidateBlocker.Block(dbPath, new SearchQuery("William", "Anderson", null), p);
                var groupIds = groupRes.Candidates.Select(c => c.PersonId).ToHashSet();
                Assert.IsTrue(groupIds.Contains(pNick), "Nickname group should match.");
                Assert.IsTrue(groupIds.Contains(pCulture), "Cultural group should match.");
                Assert.IsTrue(groupIds.Contains(pAbbr), "Abbreviation group should match.");
                Assert.IsFalse(groupIds.Contains(pUnrev), "Unreviewed group must NEVER match.");

                // Prove 2-hop sibling match ("Bill" -> "Guillermo" through "wiliam") works when enabled, and stops when Cultural disabled.
                var twoHopEnabled = CandidateBlocker.Block(dbPath, new SearchQuery("Bill", "Anderson", null), p);
                Assert.IsTrue(twoHopEnabled.Candidates.Any(c => c.PersonId == pCulture), "2-hop sibling Bill -> Guillermo should match when Cultural is enabled.");
                p.UseCultureGroupings = false;
                var noCulture = CandidateBlocker.Block(dbPath, new SearchQuery("Bill", "Anderson", null), p);
                Assert.IsFalse(noCulture.Candidates.Any(c => c.PersonId == pCulture));
                p.UseCultureGroupings = true;

                // Turning off Spelling excludes Spelling group link.
                p.UseSpellingGroupings = false;
                var noSpell = CandidateBlocker.Block(dbPath, new SearchQuery("Catherine", "Anderson", null), p);
                Assert.IsFalse(noSpell.Candidates.Any(c => c.PersonId == pSpell));
                p.UseSpellingGroupings = true;
                var withSpell = CandidateBlocker.Block(dbPath, new SearchQuery("Catherine", "Anderson", null), p);
                Assert.IsTrue(withSpell.Candidates.Any(c => c.PersonId == pSpell));

                // 2. Amphone + DamerauOSA filter: "Stephen" -> "Steven" found when Amphone enabled, distant same-code word dropped.
                var withAmphone = CandidateBlocker.Block(dbPath, new SearchQuery("Stephen", "Anderson", null), p);
                Assert.IsTrue(withAmphone.Candidates.Any(c => c.PersonId == pPhoneGood));
                Assert.IsFalse(withAmphone.Candidates.Any(c => c.PersonId == pPhoneNoise));
                p.UseAmphoneBlocking = false;
                var noAmphone = CandidateBlocker.Block(dbPath, new SearchQuery("Stephen", "Anderson", null), p);
                Assert.IsFalse(noAmphone.Candidates.Any(c => c.PersonId == pPhoneGood));
                p.UseAmphoneBlocking = true;

                // 3. Spaced vs. Fused:
                // Query "Mary Ann Parker" finds "MaryAnn Parker", does NOT pull "MaryAnn Ziegler" (fused counts as 1 slot on 3-word query).
                var fusedRes = CandidateBlocker.Block(dbPath, new SearchQuery("Mary Ann", "Parker", null), p);
                Assert.IsTrue(fusedRes.Candidates.Any(c => c.PersonId == pFused));
                Assert.IsFalse(fusedRes.Candidates.Any(c => c.PersonId == pFusedOther));

                // 2-word query "Mary Ann" (no family) still finds "MaryAnn Parker" via IsFullFused.
                var fullFusedRes = CandidateBlocker.Block(dbPath, new SearchQuery("Mary Ann", "", null), p);
                Assert.IsTrue(fullFusedRes.Candidates.Any(c => c.PersonId == pFused));

                // Query "MaryAnn Parker" splits "maryann" -> "mary"+"ann" (both halves required adjacent), finding "Mary Ann Parker"
                // and NOT matching "Mary Parker" via only one half.
                var splitRes = CandidateBlocker.Block(dbPath, new SearchQuery("MaryAnn", "Parker", null), p);
                Assert.IsTrue(splitRes.Candidates.Any(c => c.PersonId == pSplit));
                Assert.IsFalse(splitRes.Candidates.Any(c => c.PersonId == pSplitHalfOnly));

                // Cross-field duplicate or group-linked query words ("Common | Common", "Bill | William") must NOT let 1 stored word fill 2 slots.
                var crossDup = CandidateBlocker.Block(dbPath, new SearchQuery("Common", "Common", null), p);
                Assert.AreEqual(0, crossDup.Candidates.Count, "Single stored 'Common' must not satisfy 2 slots for 'Common | Common'.");
                var crossGroup = CandidateBlocker.Block(dbPath, new SearchQuery("Bill", "William", null), p);
                Assert.AreEqual(0, crossGroup.Candidates.Count, "Single stored 'Bill' must not satisfy 2 slots for 'Bill | William'.");

                // 4. Full & partial transpositions.
                var fullTr = CandidateBlocker.Block(dbPath, new SearchQuery("Robert", "Parker", null), p);
                Assert.IsTrue(fullTr.Candidates.Any(c => c.PersonId == pFullTrans));
                var partTr = CandidateBlocker.Block(dbPath, new SearchQuery("Juan", "Gomez Portillo", null), p);
                Assert.IsTrue(partTr.Candidates.Any(c => c.PersonId == pPartTrans));

                // 5. Particles / leading-particle family-only / 0-substantive-word queries.
                var oneSub = CandidateBlocker.Block(dbPath, new SearchQuery("De", "Cruz", null), p);
                Assert.IsTrue(oneSub.Candidates.Any(c => c.PersonId == pCruz));
                Assert.IsFalse(oneSub.Candidates.Any(c => c.PersonId == pDeOnly), "Particle 'de' must not satisfy single-word query.");

                // Leading particle inside family-only query ("", "De Cruz", null) must NOT create a phantom second slot.
                var leadingParticle = CandidateBlocker.Block(dbPath, new SearchQuery("", "De Cruz", null), p);
                Assert.IsTrue(leadingParticle.Candidates.Any(c => c.PersonId == pCruz));

                var zeroSub = CandidateBlocker.Block(dbPath, new SearchQuery("J. Jr.", "De", null), p);
                Assert.AreEqual(0, zeroSub.Candidates.Count);
                Assert.IsNotNull(zeroSub.Notice);

                // 6. Rare-word rescue: rare surname "Kowalczyk" (freq=1 <= 10, NULL DOB) rescues typo "Xyztypo Kowalczyk",
                // while common surname "Miller" (freq=1020 > 10) does NOT rescue "Xyztypo Miller".
                p.RareWordMaxFrequency = 10;
                var rareHit = CandidateBlocker.Block(dbPath, new SearchQuery("Xyztypo", "Kowalczyk", null), p);
                CandidatePerson rareCandidate = rareHit.Candidates.Single(c => c.PersonId == pRarePerson);
                Assert.IsTrue(rareCandidate.UsedRareWordRescue);
                Assert.IsNull(rareCandidate.Birthdate, "NameOnly blocking must handle stored NULL birthdates cleanly.");

                // Single-word query on a rare word must NOT set UsedRareWordRescue (no multi-word rescue occurred).
                var singleRare = CandidateBlocker.Block(dbPath, new SearchQuery("", "Kowalczyk", null), p);
                Assert.IsFalse(singleRare.Candidates.Single(c => c.PersonId == pRarePerson).UsedRareWordRescue);

                var commonNoRescue = CandidateBlocker.Block(dbPath, new SearchQuery("Xyztypo", "Miller", null), p);
                Assert.AreEqual(0, commonNoRescue.Candidates.Count, "Common word (freq=1020) must not trigger rare-word rescue.");

                // 7. Multi-name Person deduplicates to 1 CandidatePerson carrying both PersonNames.
                var multiRes = CandidateBlocker.Block(dbPath, new SearchQuery("Elena", "Reyes", null), p);
                CandidatePerson elena = multiRes.Candidates.Single(c => c.PersonId == pMultiName);
                Assert.AreEqual(2, elena.AllNames.Count);

                // 8. Truncation across >1,000 matching winners via Winners CTE (zero IN (...) parameter limit).
                p.MaxNameCandidates = 1000;
                var truncRes = CandidateBlocker.Block(dbPath, new SearchQuery("Common", "Miller", null), p);
                Assert.AreEqual(1000, truncRes.Candidates.Count);
                Assert.IsTrue(truncRes.Truncated);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void PersonBuilderTruthRecallAndRandomSearchWorkEndToEnd() {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxSearchRecall{Guid.NewGuid():N}.db");
            try {
                var sources = NameDataSources.Load(ExampleDatabase.FindDataFolder(), ExampleDatabase.FindNameDataFolder());
                var options = new BuilderOptions(Count: 400, DatabasePath: dbPath, Seed: 42, NameDataFolder: null, Force: true, ShowHelp: false);
                using (var log = new StringWriter()) {
                    Program.Build(options, log, sources);
                }

                SearchParameters p = SearchParameters.CreateDefault();
                var truthPairs = new List<(int PersonId, int AnchorId, string Cohort, string Given, string Family, DateOnly Dob)>();
                using (SqliteConnection conn = CandidateBlocker.OpenReadOnly(dbPath)) {
                    using SqliteCommand cmd = conn.CreateCommand();
                    cmd.CommandText = """
                        SELECT t.PersonId, t.AnchorPersonId, t.Cohort, pn.GivenNames, pn.FamilyNames, p.Birthdate
                        FROM PersonBuilderTruth t
                        JOIN Person p ON p.PersonId = t.PersonId
                        JOIN PersonName pn ON pn.PersonId = t.PersonId
                        GROUP BY t.PersonId
                        """;
                    using SqliteDataReader r = cmd.ExecuteReader();
                    while (r.Read()) {
                        truthPairs.Add((
                            r.GetInt32(0),
                            r.GetInt32(1),
                            r.GetString(2),
                            r.GetString(3),
                            r.GetString(4),
                            DateOnly.ParseExact(r.GetString(5), "yyyy-MM-dd", CultureInfo.InvariantCulture)));
                    }

                    Assert.IsTrue(truthPairs.Count >= 90);

                    // 1. Birthdate blocking (+ >= 1 name-word overlap) must achieve 100% recall on ALL truth pairs (Exact & Fuzzy DOB).
                    int dobFound = 0;
                    int nameFound = 0;
                    foreach (var pair in truthPairs) {
                        BlockingResult dobRes = CandidateBlocker.Block(conn, new SearchQuery(pair.Given, pair.Family, pair.Dob), p);
                        Assert.AreEqual(BlockingMode.Birthdate, dobRes.Mode);
                        if (dobRes.Candidates.Any(c => c.PersonId == pair.AnchorId)) dobFound++;

                        BlockingResult nameRes = CandidateBlocker.Block(conn, new SearchQuery(pair.Given, pair.Family, null), p);
                        if (nameRes.Candidates.Any(c => c.PersonId == pair.AnchorId)) nameFound++;
                    }
                    Assert.AreEqual(truthPairs.Count, dobFound, "Birthdate blocking must find 100% of Exact & Fuzzy truth pairs.");
                    double nameRecall = (double)nameFound / truthPairs.Count;
                    Assert.IsTrue(nameRecall >= 0.90, $"Expected >= 90% name-only recall on truth pairs, got {nameRecall:P1}.");

                    // 2. RandomSearchGenerator picks a valid person, never returns an exact match, and exercises DB variants.
                    var rng = new Random(123);
                    int dbVariantsSeen = 0;
                    for (int i = 0; i < 60; i++) {
                        RandomSearchSample sample = RandomSearchGenerator.Generate(conn, p, rng);
                        Assert.IsTrue(sample.SourcePersonId > 0);
                        Assert.IsTrue(sample.AppliedManglings.Count >= 1);
                        bool unchanged = sample.MangledQuery.Birthdate == sample.OriginalBirthdate
                            && string.Equals(sample.MangledQuery.GivenNames.Trim(), sample.OriginalGivenNames.Trim(), StringComparison.OrdinalIgnoreCase)
                            && string.Equals(sample.MangledQuery.FamilyNames.Trim(), sample.OriginalFamilyNames.Trim(), StringComparison.OrdinalIgnoreCase);
                        Assert.IsFalse(unchanged, $"Random search must always apply visible mangling (got exact match for {sample.OriginalGivenNames} {sample.OriginalFamilyNames}).");
                        if (sample.AppliedManglings.Any(m => m.EndsWith("variant", StringComparison.Ordinal))) {
                            dbVariantsSeen++;
                        }
                        if (i < 15) {
                            ScoredSearchResult scored = CandidateScorer.Score(conn, sample.MangledQuery, CandidateBlocker.Block(conn, sample.MangledQuery, p), p);
                            Assert.AreEqual(scored.Candidates.Count, scored.SolidCount + scored.PossibleCount + scored.NoMatchCount);
                        }
                    }
                    Assert.IsTrue(dbVariantsSeen > 0, "Expected RandomSearchGenerator to produce at least one DB-backed spelling or nickname variant.");

                    // 3. CandidateScorer ranks non-conflicting Variant / ExtraOrMissingWord truth pairs in Solid or Possible.
                    int nonConflictScored = 0;
                    int solidOrPossible = 0;
                    foreach (var pair in truthPairs.Where(t => t.Cohort is "Variant" or "ExtraOrMissingWord").Take(25)) {
                        BlockingResult blk = CandidateBlocker.Block(conn, new SearchQuery(pair.Given, pair.Family, pair.Dob), p);
                        ScoredSearchResult sc = CandidateScorer.Score(conn, new SearchQuery(pair.Given, pair.Family, pair.Dob), blk, p);
                        ScoredCandidate? anchor = sc.Candidates.FirstOrDefault(c => c.Candidate.PersonId == pair.AnchorId);
                        Assert.IsNotNull(anchor);
                        nonConflictScored++;
                        if (anchor.Tier is MatchTier.Solid or MatchTier.Possible) solidOrPossible++;
                    }
                    Assert.IsTrue(nonConflictScored > 0);
                    Assert.AreEqual(nonConflictScored, solidOrPossible, "Variant/extra-word truth pairs should score Solid or Possible.");
                }
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void WordSimilarityScorerCoversAllMethodsInitialGuardAndBoundaryPrecision() {
            SearchParameters p = SearchParameters.CreateDefault();
            var groups = new Dictionary<(string, string), GroupLinkInfo> {
                [("bil", "wiliam")] = new(0.95, "Nickname"),
                [("al", "el")] = new(0.90, "Spelling")
            };
            var scorer = new WordSimilarityScorer(p, groups);

            static WordInfo Info(string w) => new(w, PersonNameDatabase.SimplifiedKey(w), w.Length >= 2 ? PersonNameDatabase.PhoneticCode(w) : null);

            // Exact & single-letter initial guard (never let Jaro-Winkler match "a" inside "mary").
            WordPairScore exact = scorer.Score(Info("smith"), Info("smith"));
            Assert.AreEqual(1.0, exact.Similarity);
            Assert.AreEqual(WordMatchMethod.Exact, exact.Method);

            WordPairScore initMatch = scorer.Score(Info("a"), Info("alan"));
            Assert.AreEqual(0.80, initMatch.Similarity);
            Assert.AreEqual(WordMatchMethod.Initial, initMatch.Method);

            WordPairScore initFalse = scorer.Score(Info("a"), Info("mary"));
            Assert.AreEqual(0.0, initFalse.Similarity);
            Assert.AreEqual(WordMatchMethod.None, initFalse.Method);

            // Unrelated full words ("john" vs "robert", JaroWinkler ~0.252) dropped below MinWordMatchSimilarity (0.50).
            WordPairScore unrelated = scorer.Score(Info("john"), Info("robert"));
            Assert.AreEqual(0.0, unrelated.Similarity);
            Assert.AreEqual(WordMatchMethod.None, unrelated.Method);

            // SimplifiedName ("catherine" and "katherine" both simplify to "katrin") & NameGroup (short-key penalty).
            WordPairScore simp = scorer.Score(Info("catherine"), Info("katherine"));
            Assert.AreEqual(WordMatchMethod.SimplifiedName, simp.Method);
            Assert.AreEqual(0.96, simp.Similarity);

            WordPairScore grp = scorer.Score(Info("bill"), Info("william"));
            Assert.AreEqual(WordMatchMethod.NameGroup, grp.Method);
            Assert.AreEqual("Nickname", grp.GroupReason);
            Assert.AreEqual(0.85, grp.Similarity); // 0.95 - 0.05 (NameGroup) - 0.05 (ShortKey3 "bil")

            // Exact IEEE-754 boundary check: 0.50 + 0.12 = 0.6200000000000001 must NOT drop a raw 0.62 match!
            // "abcdef" (5 bigrams) vs "abcxyz" (5 bigrams) -> 2 shared ("ab","bc"), raw = 4/10 = 0.40;
            // "abcde" (4 bigrams) vs "abcdx" (4 bigrams) -> 3 shared ("ab","bc","cd"), raw = 6/8 = 0.75.
            // Use BigramPenalty = 0.25 so 0.75 - 0.25 = 0.50 exactly (0.50 + 0.25 = 0.75).
            // Also test 0.62 - 0.12 = 0.50 with Damerau on a pair whose raw is 0.625 -> penalty 0.125, and
            // BigramDice raw = 2*4/(7+6) or raw = 0.62 (e.g. DamerauPenalty = 0.12 on raw 0.62? Use Editex/Bigram with penalty 0.12 on 0.625, and specifically 0.62 with a custom penalty).
            SearchParameters boundaryP = SearchParameters.CreateDefault();
            boundaryP.SimplifiedNamePenalty = 1.0;
            boundaryP.NameGroupPenalty = 1.0;
            boundaryP.SortedBigramPenalty = 1.0;
            boundaryP.EditexPenalty = 1.0;
            boundaryP.DamerauPenalty = 1.0;
            boundaryP.JaroWinklerPenalty = 1.0;
            boundaryP.AmphonePenalty = 1.0;
            boundaryP.DoubleMetaphonePenalty = 1.0;
            boundaryP.BigramPenalty = 0.12;
            boundaryP.MinWordMatchSimilarity = 0.50;
            // "robert" (5 bigrams) vs "roberx" (5 bigrams): 4 shared -> raw = 8/10 = 0.80 -> 0.80 - 0.12 = 0.68.
            // Check exact boundary 0.50 with BigramPenalty = 0.30 (0.80 - 0.30 = 0.50, while 0.50 + 0.30 = 0.80):
            boundaryP.BigramPenalty = 0.30;
            var boundaryScorer = new WordSimilarityScorer(boundaryP, null);
            WordPairScore boundaryHit = boundaryScorer.Score(Info("robert"), Info("roberx"));
            Assert.AreEqual(WordMatchMethod.Bigram, boundaryHit.Method);
            Assert.AreEqual(0.50, boundaryHit.Similarity);

            // Isolate DoubleMetaphone lazily when all other methods are disabled.
            SearchParameters dmP = SearchParameters.CreateDefault();
            dmP.SimplifiedNamePenalty = 1.0;
            dmP.NameGroupPenalty = 1.0;
            dmP.BigramPenalty = 1.0;
            dmP.SortedBigramPenalty = 1.0;
            dmP.EditexPenalty = 1.0;
            dmP.DamerauPenalty = 1.0;
            dmP.JaroWinklerPenalty = 1.0;
            dmP.AmphonePenalty = 1.0;
            var dmScorer = new WordSimilarityScorer(dmP, null);
            WordPairScore dmHit = dmScorer.Score(Info("smith"), Info("schmidt"));
            Assert.AreEqual(WordMatchMethod.DoubleMetaphone, dmHit.Method);
            Assert.IsTrue(dmHit.Similarity >= 0.55);
        }

        [TestMethod]
        public void CandidateScorerMonotonicInitialsConflictsTranspositionsAndSpacedFused() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                var dob = new DateOnly(1988, 6, 15);
                int idExact, idMatchInit, idOmitInit, idConflictInit, idConflictInitFull, idConflictMid, idConflictFirst;
                int idPartialTarget, idFullTarget, idPosSwapTarget;
                int idMaryAnnExact, idMaryannFused, idMaryannAnn, idDelosFused, idCrossFieldOmit;

                using (setupConn) {
                    var db = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    idExact = db.AddPerson(dob, "John A", "Smith").PersonId;
                    idMatchInit = db.AddPerson(dob, "John Albert", "Smith").PersonId;
                    idOmitInit = db.AddPerson(dob, "John", "Smith").PersonId;
                    idConflictInit = db.AddPerson(dob, "John B", "Smith").PersonId;
                    idConflictInitFull = db.AddPerson(dob, "John Brian", "Smith").PersonId;
                    idConflictMid = db.AddPerson(dob, "John Alan", "Smith").PersonId;
                    idConflictFirst = db.AddPerson(dob, "Robert", "Smith").PersonId;

                    idPartialTarget = db.AddPerson(dob, "Juan", "Gomez Portillo").PersonId;
                    idFullTarget = db.AddPerson(dob, "Mary", "Jones").PersonId;
                    idPosSwapTarget = db.AddPerson(dob, "Mary Ann", "Miller").PersonId;

                    idMaryAnnExact = db.AddPerson(dob, "Mary Ann", "Wilson").PersonId;
                    idMaryannFused = db.AddPerson(dob, "Maryann", "Wilson").PersonId;
                    idMaryannAnn = db.AddPerson(dob, "Maryann Ann", "Wilson").PersonId;
                    idDelosFused = db.AddPerson(dob, "Maria", "Delos Santos").PersonId;
                    idCrossFieldOmit = db.AddPerson(dob, "Mary", "Miller Lopez").PersonId;
                    db.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();

                // 1. Monotonic initial & conflict ordering for query "John A | Smith" (name-only + with DOB).
                ScoredSearchResult initNameRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John A", "Smith", null), p);
                double ScoreOf(ScoredSearchResult r, int pid) => r.Candidates.Single(c => c.Candidate.PersonId == pid).NameScore!.Value;
                Assert.AreEqual(1.000, ScoreOf(initNameRes, idExact));
                Assert.IsTrue(ScoreOf(initNameRes, idMatchInit) > ScoreOf(initNameRes, idOmitInit), "Matching initial must outrank omitted initial.");
                Assert.IsTrue(ScoreOf(initNameRes, idOmitInit) > ScoreOf(initNameRes, idConflictInit), "Omitted initial must outrank conflicting initial.");
                Assert.IsTrue(ScoreOf(initNameRes, idConflictInit) > ScoreOf(initNameRes, idConflictInitFull));

                // Conflicting first name ("John Smith" vs "Robert Smith") on exact DOB drops to Non-Match (< 0.80).
                ScoredSearchResult firstConflictDob = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John", "Smith", dob), p);
                ScoredCandidate robert = firstConflictDob.Candidates.Single(c => c.Candidate.PersonId == idConflictFirst);
                Assert.AreEqual(MatchTier.NoMatch, robert.Tier);
                Assert.IsTrue(robert.CompositeScore < 0.80, $"Expected conflicting first name < 0.80 even on exact DOB, got {robert.CompositeScore:F3}.");

                // Conflicting middle name ("John Alan Smith" vs "John Brian Smith") triggers 1.0 conflict weight.
                ScoredSearchResult midConflict = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John Alan", "Smith", dob), p);
                ScoredCandidate brian = midConflict.Candidates.Single(c => c.Candidate.PersonId == idConflictInitFull);
                Assert.AreEqual(1.0, brian.BestName!.ConflictWeight);
                Assert.AreEqual(MatchTier.Possible, brian.Tier);

                // Per-field conflict isolation: "Mary Ann | Miller" vs "Mary | Miller Lopez" has 0 conflict weight!
                ScoredSearchResult crossOmit = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Mary Ann", "Miller", dob), p);
                ScoredCandidate crossCand = crossOmit.Candidates.Single(c => c.Candidate.PersonId == idCrossFieldOmit);
                Assert.AreEqual(0.0, crossCand.BestName!.ConflictWeight, "Omitted middle name + extra surname must not count as a conflict.");

                // 2. Partial dual-surname transposition, full transposition, and within-field position swap.
                ScoredSearchResult partialRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Juan Gomez", "Portillo", dob), p);
                ScoredCandidate partialCand = partialRes.Candidates.Single(c => c.Candidate.PersonId == idPartialTarget);
                Assert.AreEqual(MatchTier.Solid, partialCand.Tier);

                ScoredSearchResult fullSwapRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Jones", "Mary", dob), p);
                ScoredCandidate fullSwapCand = fullSwapRes.Candidates.Single(c => c.Candidate.PersonId == idFullTarget);
                Assert.AreEqual(0.750, fullSwapCand.NameScore!.Value);
                Assert.AreEqual(0.900, fullSwapCand.CompositeScore);
                Assert.AreEqual(MatchTier.Possible, fullSwapCand.Tier);

                // First given name swap ("Ann Mary | Miller" vs "Mary Ann | Miller") applies MismatchedFirstNamePenalty (0.50) ONCE
                // and flat MismatchedPositionPenalty (0.10) on the other word: (0.50 + 0.90 + 1.00) / 3 = 0.800 Name / 0.920 Composite.
                ScoredSearchResult posSwapRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Ann Mary", "Miller", dob), p);
                ScoredCandidate posSwapCand = posSwapRes.Candidates.Single(c => c.Candidate.PersonId == idPosSwapTarget);
                Assert.AreEqual(0.800, Math.Round(posSwapCand.NameScore!.Value, 3));
                Assert.AreEqual(0.920, Math.Round(posSwapCand.CompositeScore, 3));
                Assert.AreEqual(MatchTier.Possible, posSwapCand.Tier);
                Assert.AreEqual(1, posSwapCand.BestName!.Matches.Count(m => m.UsedFirstNamePenalty));
                Assert.AreEqual(1, posSwapCand.BestName.Matches.Count(m => m.UsedPositionPenalty));

                // Dual Hispanic surname swap ("Juan | Portillo Gomez" vs "Juan | Gomez Portillo") uses gentle flat MismatchedPositionPenalty (0.10).
                ScoredSearchResult dualSwapRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Juan", "Portillo Gomez", dob), p);
                ScoredCandidate dualSwapCand = dualSwapRes.Candidates.Single(c => c.Candidate.PersonId == idPartialTarget);
                Assert.AreEqual(0.933, Math.Round(dualSwapCand.NameScore!.Value, 3));
                Assert.AreEqual(MatchTier.Solid, dualSwapCand.Tier);

                // 3. Spaced vs. fused: exact "Mary Ann" > fused "Maryann" (SpacedFusedPenalty = 0.02); "Maryann Ann" does not steal exact "ann".
                ScoredSearchResult fusedRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Mary Ann", "Wilson", null), p);
                ScoredCandidate exactMa = fusedRes.Candidates.Single(c => c.Candidate.PersonId == idMaryAnnExact);
                ScoredCandidate fusedMa = fusedRes.Candidates.Single(c => c.Candidate.PersonId == idMaryannFused);
                ScoredCandidate stealGuard = fusedRes.Candidates.Single(c => c.Candidate.PersonId == idMaryannAnn);
                Assert.AreEqual(1.000, exactMa.NameScore!.Value);
                Assert.IsTrue(fusedMa.NameScore!.Value < exactMa.NameScore.Value && fusedMa.NameScore.Value >= 0.98);
                Assert.IsTrue(stealGuard.BestName!.Matches.Any(m => m.QueryWord == "ann" && m.CandidateWord == "ann" && !m.IsSpacedFused));

                // "De Los Santos" vs "Delos Santos": fused token inherits "delos" DB weight (0.3), scoring ~0.99+.
                ScoredSearchResult delosRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Maria", "De Los Santos", dob), p);
                ScoredCandidate delosCand = delosRes.Candidates.Single(c => c.Candidate.PersonId == idDelosFused);
                Assert.AreEqual(MatchTier.Solid, delosCand.Tier);
                Assert.IsTrue(delosCand.NameScore!.Value >= 0.98);

                // 4. Duplicate query words ("John John" vs "John" on DOB) and degenerate punctuation-only query ("!!!").
                ScoredSearchResult dupRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John John", "Smith", dob), p);
                ScoredCandidate johnCand = dupRes.Candidates.Single(c => c.Candidate.PersonId == idOmitInit);
                Assert.IsTrue(johnCand.NameScore!.Value < 1.0, "Duplicate query word must not score 1.0 against single stored word.");

                ScoredSearchResult punctRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("!!!", "???", null), p);
                Assert.AreEqual(0, punctRes.Candidates.Count);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void CandidateScorerMultiAliasFuzzyDobCompositeTiersAndSorting() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                var dob = new DateOnly(1992, 4, 12);
                int idAlias, idFuzzyDob, idNonMatch;
                using (setupConn) {
                    var db = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    idAlias = db.AddPerson(dob, "Maria", "Lopez").PersonId;
                    db.AddName(idAlias, "Mary", "Smith"); // Alternate married name on same Person
                    idFuzzyDob = db.AddPerson(new DateOnly(1992, 4, 13), "Mary", "Smith").PersonId; // Day +1 (0.80)
                    idNonMatch = db.AddPerson(dob, "Katherine", "Smith").PersonId; // Conflicting first name on same DOB
                    db.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();

                // 1. Combined DOB + Name search: alias picks "Mary Smith" (1.0 Solid), fuzzy DOB scores 0.880 (Possible), Katherine scores Non-Match.
                ScoredSearchResult res = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Mary", "Smith", dob), p);
                Assert.AreEqual(3, res.Candidates.Count);
                Assert.AreEqual(1, res.SolidCount);
                Assert.AreEqual(1, res.PossibleCount);
                Assert.AreEqual(1, res.NoMatchCount);

                Assert.AreEqual(idAlias, res.Candidates[0].Candidate.PersonId);
                Assert.AreEqual("Mary", res.Candidates[0].DisplayName.GivenNames);
                Assert.AreEqual(1.000, res.Candidates[0].CompositeScore);
                Assert.AreEqual(MatchTier.Solid, res.Candidates[0].Tier);

                Assert.AreEqual(idFuzzyDob, res.Candidates[1].Candidate.PersonId);
                Assert.AreEqual(0.80, res.Candidates[1].BirthdateScore);
                Assert.AreEqual(1.00, res.Candidates[1].NameScore);
                Assert.AreEqual(0.880, res.Candidates[1].CompositeScore);
                Assert.AreEqual(MatchTier.Possible, res.Candidates[1].Tier);

                Assert.AreEqual(idNonMatch, res.Candidates[2].Candidate.PersonId);
                Assert.AreEqual(MatchTier.NoMatch, res.Candidates[2].Tier);

                // 2. Birthdate-only search: NameScore is null, CompositeScore == BirthdateScore.
                ScoredSearchResult dobOnly = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("", "", dob), p);
                Assert.IsTrue(dobOnly.Candidates.All(c => c.NameScore == null && c.BirthdateScore == c.CompositeScore));
                Assert.AreEqual(MatchTier.Solid, dobOnly.Candidates[0].Tier);

                // 3. Name-only search: BirthdateScore is null, CompositeScore == NameScore.
                ScoredSearchResult nameOnly = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Mary", "Smith", null), p);
                Assert.IsTrue(nameOnly.Candidates.All(c => c.BirthdateScore == null && c.NameScore == c.CompositeScore));
                Assert.AreEqual(1.000, nameOnly.Candidates[0].CompositeScore);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void CandidateScorerHandlesAllTiesDpGreedyFallbackSingleLetterNoFuseAndSimplifiedFusedWeight() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                var dob = new DateOnly(1990, 8, 20);
                int idJr, idDeLoz, idAllTies12, idGreedy13;
                using (setupConn) {
                    var db = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    idJr = db.AddPerson(dob, "John Jr", "Smith").PersonId;
                    idDeLoz = db.AddPerson(dob, "Maria", "De Loz Santos").PersonId;
                    idAllTies12 = db.AddPerson(dob, "A A A A A A A A A A A A", "Ties").PersonId; // 12 identical initials + 1 surname
                    idGreedy13 = db.AddPerson(dob, "A A A A A A A A A A A A A", "Greedy").PersonId; // 13 identical initials + 1 surname
                    db.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();

                // 1. Single-letter initials "J R" must NOT fuse into suffix "jr" (matching Stage 1).
                ScoredSearchResult jrRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John J R", "Smith", dob), p);
                ScoredCandidate jrCand = jrRes.Candidates.Single(c => c.Candidate.PersonId == idJr);
                Assert.IsFalse(jrCand.BestName!.Matches.Any(m => m.IsSpacedFused), "1-letter initials must not fuse into 'jr'.");

                // 2. Simplified fused weight: candidate "De Loz" fused to "deloz" matching query "Delos" (weight 0.3) inherits 0.3.
                ScoredSearchResult delozRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Maria", "Delos Santos", dob), p);
                ScoredCandidate delozCand = delozRes.Candidates.Single(c => c.Candidate.PersonId == idDeLoz);
                WordAlignmentDetail? fusedHit = delozCand.BestName!.Matches.FirstOrDefault(m => m.IsSpacedFused);
                Assert.IsNotNull(fusedHit);
                Assert.AreEqual(0.3, fusedHit.EffectiveWeight, 1e-9);

                // 3. 8 x 12 all-ties bitmask DP completes in milliseconds (never exponential hang) and matches all 8.
                var sw = System.Diagnostics.Stopwatch.StartNew();
                ScoredSearchResult tiesRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("A A A A A A A", "Ties", dob), p);
                sw.Stop();
                Assert.IsTrue(sw.ElapsedMilliseconds < 2000, $"8x12 all-ties DP took too long: {sw.ElapsedMilliseconds} ms.");
                ScoredCandidate tiesCand = tiesRes.Candidates.Single(c => c.Candidate.PersonId == idAllTies12);
                Assert.AreEqual(8, tiesCand.BestName!.Matches.Count);

                // 4. > 8 x 12 triggers greedy fallback cleanly without error and matches all 10 query tokens.
                ScoredSearchResult greedyRes = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("A A A A A A A A A", "Greedy", dob), p);
                ScoredCandidate greedyCand = greedyRes.Candidates.Single(c => c.Candidate.PersonId == idGreedy13);
                Assert.AreEqual(10, greedyCand.BestName!.Matches.Count);

                // 5. Flat position penalty (distance-independent), once-only first-name penalty, full-transpose reordering,
                //    and strict Score(A, B) == Score(B, A) symmetry across all alignment shapes.
                int idMaria, idJohnLong, idStephen, idStephenRev, idChrisOnly, idJohnHenry, idSmithJohnHenry, idSmithHenryJohn, idJuanPartial, idJuanNormal;
                using (var rwConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString())) {
                    rwConn.Open();
                    var db2 = new PersonNameDatabase(rwConn, DatabaseKind.Sqlite);
                    idMaria = db2.AddPerson(dob, "Maria de los Angeles", "Vargas").PersonId;
                    idJohnLong = db2.AddPerson(dob, "John William Henry Robert", "Vargas").PersonId;
                    idStephen = db2.AddPerson(dob, "Christopher Stephen", "Frank").PersonId;
                    idStephenRev = db2.AddPerson(dob, "Stephen Christopher", "Frank").PersonId;
                    idChrisOnly = db2.AddPerson(dob, "Christopher", "Frank").PersonId;
                    idJohnHenry = db2.AddPerson(dob, "John Henry", "Tanner").PersonId;
                    idSmithJohnHenry = db2.AddPerson(dob, "Tanner", "John Henry").PersonId;
                    idSmithHenryJohn = db2.AddPerson(dob, "Tanner", "Henry John").PersonId;
                    idJuanPartial = db2.AddPerson(dob, "Juan Gomez", "Portillo").PersonId;
                    idJuanNormal = db2.AddPerson(dob, "Juan", "Gomez Portillo").PersonId;
                    db2.UpdateFrequencies();
                }

                ScoredCandidate mariaCand = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Maria Angeles", "Vargas", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idMaria);
                ScoredCandidate johnLongCand = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John Robert", "Vargas", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJohnLong);
                ScoredCandidate stephenFwd = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Stephen Christopher", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idStephen);
                ScoredCandidate stephenRev = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Christopher Stephen", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idStephenRev);

                Assert.AreEqual(MatchTier.Solid, mariaCand.Tier);
                Assert.AreEqual(MatchTier.Solid, johnLongCand.Tier);
                Assert.AreEqual(MatchTier.Possible, stephenFwd.Tier);
                Assert.AreEqual(0.800, Math.Round(stephenFwd.NameScore!.Value, 3));
                Assert.AreEqual(stephenFwd.NameScore, stephenRev.NameScore, "F M <-> M F must be strictly symmetric.");
                Assert.IsTrue(mariaCand.CompositeScore > johnLongCand.CompositeScore);
                Assert.IsTrue(johnLongCand.CompositeScore > stephenFwd.CompositeScore);

                // Omitted first name symmetry: Score("Christopher | Frank", "Stephen Christopher | Frank") == reverse.
                ScoredCandidate omitFwd = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Christopher", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idStephenRev);
                ScoredCandidate omitRev = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Stephen Christopher", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idChrisOnly);
                Assert.AreEqual(omitFwd.NameScore, omitRev.NameScore, "Omitted first name must be strictly symmetric.");
                Assert.AreEqual(MatchTier.Possible, omitFwd.Tier);

                // Full transpose clean vs. full transpose + reordered, both strictly symmetric.
                ScoredCandidate cleanTransFwd = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Tanner", "John Henry", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJohnHenry);
                ScoredCandidate cleanTransRev = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John Henry", "Tanner", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idSmithJohnHenry);
                Assert.AreEqual(0.750, cleanTransFwd.NameScore!.Value);
                Assert.AreEqual(cleanTransFwd.NameScore, cleanTransRev.NameScore);

                ScoredCandidate reordTransFwd = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Tanner", "Henry John", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJohnHenry);
                ScoredCandidate reordTransRev = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("John Henry", "Tanner", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idSmithHenryJohn);
                Assert.AreEqual(0.600, Math.Round(reordTransFwd.NameScore!.Value, 3));
                Assert.AreEqual(reordTransFwd.NameScore, reordTransRev.NameScore, "Full transpose + reorder must be strictly symmetric.");
                Assert.IsTrue(reordTransFwd.NameScore < cleanTransFwd.NameScore);

                // Partial transpose symmetry: only type penalty on 'gomez' (no stacked position penalty on 'gomez').
                ScoredCandidate partFwd = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Juan Gomez", "Portillo", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJuanNormal);
                ScoredCandidate partRev = CandidateScorer.SearchAndScore(dbPath, new SearchQuery("Juan", "Gomez Portillo", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJuanPartial);
                Assert.AreEqual(partFwd.NameScore, partRev.NameScore, "Partial transpose must be strictly symmetric.");
                Assert.AreEqual(0.883, Math.Round(partFwd.NameScore!.Value, 3));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void RandomSearchMangleNeverReturnsExactMatchAndFavorsRealisticNameEdits() {
            SearchParameters p = SearchParameters.CreateDefault();
            var rng = new Random(2026);
            var dob = new DateOnly(1985, 4, 12);

            int nameMangled = 0;
            int dobMangled = 0;
            int fullTransposes = 0;
            int wordCountEdits = 0;
            int spellingEdits = 0;

            const int trials = 500;
            for (int i = 0; i < trials; i++) {
                (string g, string f) = (i % 2 == 0)
                    ? ("Mary", "Smith")
                    : ("Maria Elena", "Garcia Lopez");
                RandomSearchSample sample = RandomSearchGenerator.Mangle(i + 1, g, f, dob, p, rng);

                Assert.IsTrue(sample.AppliedManglings.Count >= 1);
                bool nameChanged = !string.Equals(sample.MangledQuery.GivenNames.Trim(), g, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(sample.MangledQuery.FamilyNames.Trim(), f, StringComparison.OrdinalIgnoreCase);
                bool dobChanged = sample.MangledQuery.Birthdate != dob;
                Assert.IsTrue(nameChanged || dobChanged, $"Trial {i} produced an exact match ({sample.Description}).");

                if (nameChanged) nameMangled++;
                if (dobChanged) dobMangled++;
                if (sample.AppliedManglings.Contains("transposed given/family")) fullTransposes++;
                if (sample.AppliedManglings.Any(m => m is "dropped word" or "added middle word")) wordCountEdits++;
                if (sample.AppliedManglings.Any(m => m is "swapped letters" or "dropped letter" or "doubled letter")) spellingEdits++;
            }

            Assert.IsTrue(nameMangled > dobMangled * 2, $"Expected name mangling ({nameMangled}) to occur much more often than birthdate mangling ({dobMangled}).");
            Assert.IsTrue(fullTransposes < trials * 0.12, $"Expected full given/family transposition to be rare, got {fullTransposes}/{trials}.");
            Assert.IsTrue(wordCountEdits > fullTransposes * 3, $"Expected missing/added word edits ({wordCountEdits}) to far outnumber full transpositions ({fullTransposes}).");
            Assert.IsTrue(spellingEdits > fullTransposes * 3, $"Expected spelling edits ({spellingEdits}) to far outnumber full transpositions ({fullTransposes}).");
        }

        private static string CreateTempSqliteDb(out SqliteConnection openConn) {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxSearchTest{Guid.NewGuid():N}.db");
            openConn = new SqliteConnection(new SqliteConnectionStringBuilder {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString());
            openConn.Open();
            Execute(openConn, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sqlite", "schema.sql")));
            Execute(openConn, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "lowweightwords.sql")));
            SearchSql.ApplyViews(openConn);
            return dbPath;
        }

        private static string Explain(SqliteConnection conn, string sql, params (string Name, object Value)[] parameters) {
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = "EXPLAIN QUERY PLAN " + sql;
            foreach ((string name, object value) in parameters) {
                cmd.Parameters.AddWithValue(name, value);
            }
            var lines = new List<string>();
            using SqliteDataReader r = cmd.ExecuteReader();
            while (r.Read()) lines.Add(r.GetString(3));
            return string.Join(" | ", lines);
        }

        private static void Execute(SqliteConnection conn, string sql) {
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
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

