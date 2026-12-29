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
using SoftWx.Match.PersonBuilder;
using SoftWx.Match.PersonSearch;
using SoftWx.Match.PersonSearch.Sqlite;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for candidate blocking (Stage 1), birthdate variants, parameters, and random search generation.</summary>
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
            Assert.AreEqual(BirthdateMatchKind.YearOffByTen, dates1[new DateOnly(1968, 4, 12)]);
            Assert.AreEqual(BirthdateMatchKind.YearOffByTen, dates1[new DateOnly(1988, 4, 12)]);
            Assert.AreEqual(12, v1.Count);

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
            Assert.IsFalse(leap.Any(d => d.Year == 1990 || d.Year == 2010), "Year ±10 has no Feb 29 and must be skipped.");
            var leap1980 = BirthdateVariants.GetVariants(new DateOnly(1980, 2, 29), p).Select(x => x.Date).ToHashSet();
            Assert.IsTrue(leap1980.Contains(new DateOnly(1970, 2, 28)) == false && leap1980.Contains(new DateOnly(1990, 3, 1)) == false,
                "Year ±10 on Feb 29 into a non-leap year must not clamp or wrap.");

            // Year ±10 stays in the same century.
            foreach ((int year, int[] expected) in new (int, int[])[] {
                (1995, [1985]), (1990, [1980]), (1989, [1979, 1999]), (2005, [2015]), (2009, [2019]), (2010, [2000, 2020]) }) {
                int[] years = [.. BirthdateVariants.GetVariants(new DateOnly(year, 5, 14), p, new DateOnly(2030, 1, 1))
                    .Where(v => v.Kind == BirthdateMatchKind.YearOffByTen).Select(v => v.Date.Year).Order()];
                CollectionAssert.AreEqual(expected, years, $"Year ±10 of {year}.");
            }

            // Parsing both ISO YYYY-MM-DD and US M/d/yyyy.
            Assert.IsTrue(BirthdateVariants.TryParseInput("1984-05-09", out DateOnly iso));
            Assert.AreEqual(new DateOnly(1984, 5, 9), iso);
            Assert.IsTrue(BirthdateVariants.TryParseInput("5/9/1984", out DateOnly us));
            Assert.AreEqual(new DateOnly(1984, 5, 9), us);
            Assert.IsFalse(BirthdateVariants.TryParseInput("1984-02-30", out _));
            Assert.IsFalse(BirthdateVariants.TryParseInput("not-a-date", out _));
        }

        [TestMethod]
        [DataRow("0001-01-01", "0001-01-01,0001-01-02,0001-02-01,0002-01-01,0010-01-01,0011-01-01")]
        [DataRow("0010-06-05", "0001-06-05,0009-06-05,0010-05-05,0010-05-06,0010-06-04,0010-06-05,0010-06-06,0010-07-05,0011-06-05,0020-06-05")]
        [DataRow("9999-12-31", "9899-12-31,9989-12-31,9998-12-31,9999-12-13,9999-12-30,9999-12-31")]
        public void BirthdateVariantsStayWithinTheYearsThatExist(string birthdate, string expected) {
            IEnumerable<string> dates = BirthdateVariants
                .GetVariants(DateOnly.ParseExact(birthdate, "yyyy-MM-dd"), SearchParameters.CreateDefault(), new DateOnly(2026, 6, 1))
                .Select(v => v.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            Assert.AreEqual(expected, string.Join(",", dates.Order(StringComparer.Ordinal)));
        }

        [TestMethod]
        public void FutureBirthdateGetsCenturyVariantOnly() {
            SearchParameters p = SearchParameters.CreateDefault();
            var today = new DateOnly(2026, 6, 1);

            // A birthdate after today also gets year -100; it is the only CenturyOff variant.
            var future = BirthdateVariants.GetVariants(new DateOnly(2030, 5, 14), p, today);
            BirthdateVariant century = future.Single(v => v.Kind == BirthdateMatchKind.CenturyOff);
            Assert.AreEqual(new DateOnly(1930, 5, 14), century.Date);
            Assert.AreEqual(p.BirthdateCenturyScore, century.Score);
            Assert.IsFalse(future.Any(v => v.Date.Year == 2130), "Year +100 is never offered.");

            // Today itself and past birthdates get no century variant.
            Assert.IsFalse(BirthdateVariants.GetVariants(today, p, today).Any(v => v.Kind == BirthdateMatchKind.CenturyOff));
            Assert.IsFalse(BirthdateVariants.GetVariants(new DateOnly(1930, 5, 14), p, today).Any(v => v.Kind == BirthdateMatchKind.CenturyOff));

            // Feb 29: offered when year -100 is a leap year (2096 -> 1996), skipped when it is not (2400 -> 2300).
            Assert.IsTrue(BirthdateVariants.GetVariants(new DateOnly(2096, 2, 29), p, today)
                .Any(v => v.Kind == BirthdateMatchKind.CenturyOff && v.Date == new DateOnly(1996, 2, 29)));
            Assert.IsFalse(BirthdateVariants.GetVariants(new DateOnly(2400, 2, 29), p, today).Any(v => v.Kind == BirthdateMatchKind.CenturyOff));

            // Setting the scores to 0 disables both new variants.
            p.BirthdateCenturyScore = 0.0;
            p.BirthdateYearOffByTenScore = 0.0;
            var disabled = BirthdateVariants.GetVariants(new DateOnly(2030, 5, 14), p, today);
            Assert.IsFalse(disabled.Any(v => v.Kind is BirthdateMatchKind.CenturyOff or BirthdateMatchKind.YearOffByTen));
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

            p = SearchParameters.CreateDefault();
            Assert.AreEqual(0, p.Validate().Count);

            p.RareWordMaxFrequency = -1;
            Assert.AreEqual(1, p.Validate().Count, "A negative rare-word frequency must fail validation.");
            p.RareWordMaxFrequency = 0;
            Assert.AreEqual(0, p.Validate().Count);
            p = SearchParameters.CreateDefault();

            // Default penalties of the matching methods stay in sync with Data/matchadjustments.csv. Its short-key penalties
            // aren't used here, because WordMatchingRules limits what short words can match instead.
            string csvPath = Path.Combine(ExampleDatabase.FindDataFolder(), "matchadjustments.csv");
            var expected = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(csvPath).Skip(1)) {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split(',');
                expected[parts[0].Trim()] = double.Parse(parts[1].Trim(), CultureInfo.InvariantCulture);
            }
            Assert.AreEqual(expected["SimplifiedName"], p.SimplifiedNamePenalty);
            Assert.AreEqual(expected["NameGroup"], p.NameGroupPenalty);
            Assert.AreEqual(expected["Damerau"], p.DamerauPenalty);
            Assert.AreEqual(expected["Amphone"], p.AmphonePenalty);
            Assert.AreEqual(0.88, p.InitialToNameSimilarity);

            // Alignment & structure levers all use the consistent penalty model (0 = none).
            Assert.AreEqual(0.25, p.MismatchedNameTypePenalty);
            Assert.AreEqual(0.10, p.MismatchedPositionPenalty);
            Assert.AreEqual(0.50, p.MismatchedFirstNamePenalty);
            Assert.AreEqual(0.15, p.MismatchedWordPenalty);
            Assert.AreEqual(0.07, p.UnmatchedWordPenalty);
            Assert.AreEqual(0.50, p.MinWordMatchSimilarity);
            Assert.AreEqual(0.50, p.InitialWeight);
            Assert.AreEqual(0.05, p.SpacedFusedPenalty);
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
                BlockingResult res = Block(dbPath, new SearchQuery("John", "Smith", null), p);
                Assert.AreEqual(1, res.Candidates.Count);

                // Mutate DatabaseInfo to stale transform version -> CandidateBlocker refuses to search.
                using (var rwConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString())) {
                    rwConn.Open();
                    using SqliteCommand cmd = rwConn.CreateCommand();
                    cmd.CommandText = "UPDATE DatabaseInfo SET TransformOutputVersion = 999";
                    cmd.ExecuteNonQuery();
                }
                Assert.ThrowsException<InvalidOperationException>(() =>
                    Block(dbPath, new SearchQuery("John", "Smith", null), p));

                // Restore valid version, run one more search, then immediately delete file (proves Pooling=false releases handles).
                using (var rwConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString())) {
                    rwConn.Open();
                    using SqliteCommand cmd = rwConn.CreateCommand();
                    cmd.CommandText = $"UPDATE DatabaseInfo SET TransformOutputVersion = {Transform.OutputVersion}";
                    cmd.ExecuteNonQuery();
                }
                _ = Block(dbPath, new SearchQuery("John", "Smith", new DateOnly(1990, 4, 12)), p);
                File.Delete(dbPath);
                Assert.IsFalse(File.Exists(dbPath));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void SearchesMapTheFileIntoMemoryAndReleaseItAfterward() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                using (setupConn) {
                    new PersonNameDatabase(setupConn, DatabaseKind.Sqlite).AddPerson(new DateOnly(1990, 4, 12), "John", "Smith");
                }
                using (var database = new SqliteSearchDatabase(dbPath)) {
                    using SqliteCommand cmd = database.Connection.CreateCommand();
                    cmd.CommandText = "PRAGMA mmap_size";
                    Assert.AreEqual(SqliteSearchDatabase.MaxMappedBytes, cmd.ExecuteScalar());
                    Assert.AreEqual(1, PersonSearcher.Search(database, new SearchQuery("John", "Smith", null), SearchParameters.CreateDefault()).Candidates.Count);
                }
                File.Delete(dbPath);
                Assert.IsFalse(File.Exists(dbPath), "A mapped file must not stay in use after the search.");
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

                using var database = new SqliteSearchDatabase(dbPath);
                SqliteConnection ro = database.Connection;

                string dobPlan = Explain(ro, SearchSql.BlockByBirthdateSql,
                    ("@DatesJson", "[\"1990-04-12\"]"),
                    ("@ExactDate", "1990-04-12"),
                    ("@MatchWordIdsJson", "[1]"));
                StringAssert.Contains(dobPlan, "IX_Person_Birthdate");
                StringAssert.Contains(dobPlan, "SEARCH pnnw USING PRIMARY KEY (PersonNameId=?)");
                Assert.IsFalse(dobPlan.Contains("IX_PersonNameToNameWord_NameWordId", StringComparison.OrdinalIgnoreCase),
                    $"block_by_birthdate.sql should seek pnnw by PRIMARY KEY rather than IX_PersonNameToNameWord_NameWordId (got: {dobPlan}).");

                string expandPlan = Explain(ro, SearchSql.ExpandNameWordsSql,
                    ("@SimplifiedKeysJson", "[\"stefen\"]"),
                    ("@GroupQueryKeysJson", "[\"stefen\"]"),
                    ("@ReasonsJson", "[\"Spelling\",\"Nickname\"]"),
                    ("@PhoneticPairsJson", "[{\"code\":\"STFN\",\"key\":\"stefen\"}]"));
                StringAssert.Contains(expandPlan, "IX_NameWord_Simplified");
                StringAssert.Contains(expandPlan, "IX_NameWord_PhoneticCode");

                string namePlan = Explain(ro, SearchSql.BlockByNameSql,
                    ("@MatchWordsJson", "[{\"id\":1,\"slot\":0,\"mask\":1,\"weight\":1.0,\"type\":1,\"rare\":0,\"fullFused\":0}]"),
                    ("@SplitPairsJson", "[]"),
                    ("@Tie", 1e-6),
                    ("@MinSlots", 2),
                    ("@LimitPlusOne", 101));
                StringAssert.Contains(namePlan, "IX_PersonNameToNameWord_NameWordId");
                StringAssert.Contains(namePlan, "SEARCH pnnw USING PRIMARY KEY (PersonNameId=?)");

                string singleNamePlan = Explain(ro, SearchSql.BlockByNameSingleSql,
                    ("@MatchWordsJson", "[{\"id\":1,\"slot\":0,\"mask\":1,\"weight\":1.0,\"type\":1,\"rare\":0,\"fullFused\":0}]"),
                    ("@SplitPairsJson", "[]"),
                    ("@Tie", 1e-6),
                    ("@LimitPlusOne", 101));
                StringAssert.Contains(singleNamePlan, "IX_PersonNameToNameWord_NameWordId");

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
        public void NameWordsComeInTheOrderTheyAppearInEachName() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                int first, second;
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    first = namesDb.AddPerson(null, "Zoe Marie Ann", "Young Adams").PersonNameId;
                    second = namesDb.AddPerson(null, "Ann Zoe", "").PersonNameId;
                }
                using var database = new SqliteSearchDatabase(dbPath);
                var words = database.GetNameWords([second, first]);
                Assert.AreEqual(2, words.Count);
                Assert.AreEqual("zoe marie ann|young adams", Text(first));
                Assert.AreEqual("ann zoe|", Text(second));

                string Text(int personNameId) =>
                    $"{string.Join(' ', words[personNameId].Given.Select(w => w.Word))}|{string.Join(' ', words[personNameId].Family.Select(w => w.Word))}";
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
                BlockingResult res = Block(dbPath, new SearchQuery("Maria", "Lopez", null), SearchParameters.CreateDefault());
                Assert.AreEqual(1, res.Candidates.Count);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void BirthdateBlockingRequiresNameWordOverlapOnNearMissDatesOnly() {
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
                var nearDob = new DateOnly(1990, 4, 13); // off by one day from the people's birthdate

                // The exact date keeps everyone born on it, whatever their name, plus the fuzzy day-digits swap.
                BlockingResult exact = Block(dbPath, new SearchQuery("William", "Smith", queryDob), p);
                Assert.AreEqual(6, exact.Candidates.Count);
                Assert.IsTrue(exact.Candidates.Any(c => c.PersonId == pUnrelated), "Everyone born on the exact date must be kept.");
                Assert.IsTrue(exact.Candidates.Any(c => c.BirthdateMatch?.Kind == BirthdateMatchKind.TransposedDayDigits),
                    "Hand-crafted day-digits swap (12 <-> 21) should be found.");

                // A name with a typo in every word shares no name word, but still makes a possible match on the exact date.
                BlockingResult typos = Block(dbPath, new SearchQuery("Wislliam", "Smnith", nearDob), p);
                Assert.IsFalse(typos.Candidates.Any(c => c.PersonId == pExact), "The test needs a name that shares no name word.");
                ScoredCandidate typoMatch = Search(dbPath, new SearchQuery("Wislliam", "Smnith", queryDob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == pExact);
                Assert.AreEqual(MatchTier.Possible, typoMatch.Tier);

                // A near-miss date filters out Carlos Vargas while keeping the exact name and nickname group.
                BlockingResult filtered = Block(dbPath, new SearchQuery("William", "Smith", nearDob), p);
                var ids = filtered.Candidates.Select(c => c.PersonId).ToHashSet();
                Assert.AreEqual(BlockingMode.Birthdate, filtered.Mode);
                Assert.IsTrue(ids.Contains(pExact));
                Assert.IsTrue(ids.Contains(pNick));
                Assert.IsFalse(ids.Contains(pUnrelated), "Person born on a near-miss date with zero name-word overlap must be filtered out.");

                // UseAmphoneBlocking is respected in Birthdate mode too: "Stephen" finds "Steven" only when enabled.
                BlockingResult phoneOn = Block(dbPath, new SearchQuery("Stephen", "Other", nearDob), p);
                Assert.IsTrue(phoneOn.Candidates.Any(c => c.PersonId == pPhone));
                p.UseAmphoneBlocking = false;
                BlockingResult phoneOff = Block(dbPath, new SearchQuery("Stephen", "Other", nearDob), p);
                Assert.IsFalse(phoneOff.Candidates.Any(c => c.PersonId == pPhone));
                p.UseAmphoneBlocking = true;

                // Particle-prefixed fused word "Vanderberg" must NOT match a person whose only word is particle "Van".
                BlockingResult vanSplit = Block(dbPath, new SearchQuery("Other", "Vanderberg", nearDob), p);
                Assert.AreEqual(0, vanSplit.Candidates.Count);

                // A completely unknown gibberish name returns nobody born on a near-miss date (does NOT turn the filter off).
                BlockingResult gibberish = Block(dbPath, new SearchQuery("Qzxjkl", "Vvbbnn", nearDob), p);
                Assert.AreEqual(0, gibberish.Candidates.Count);
                Assert.AreEqual(5, Block(dbPath, new SearchQuery("Qzxjkl", "Vvbbnn", queryDob), p).Candidates.Count);

                // Birthdate with blank name fields returns all people matching the dates.
                BlockingResult dobOnly = Block(dbPath, new SearchQuery("", "", queryDob), p);
                Assert.AreEqual(6, dobOnly.Candidates.Count);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void NearMissBirthdatesCountTheRarerHalfOfAJoinedWordAsShared() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                var dob = new DateOnly(1990, 4, 12);
                int idJoined, idSon;
                using (setupConn) {
                    var db = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    idJoined = db.AddPerson(dob, "Kathleen Joseph", "Winstead").PersonId;
                    db.AddPerson(dob, "John", "Vargas");
                    idSon = db.AddPerson(dob, "Son", "Lopez").PersonId;
                    db.AddPerson(new DateOnly(1950, 1, 1), "John", "Parker"); // makes "john" more common than "son"
                    db.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                var nearDob = new DateOnly(1990, 4, 13);
                int[] Found(string given, string family) =>
                    [.. Block(dbPath, new SearchQuery(given, family, nearDob), p).Candidates.Select(c => c.PersonId)];

                // The family name is misspelled too, so only half of the joined name is shared.
                CollectionAssert.AreEqual(new[] { idJoined }, Found("Kathleenjoseph", "Wisntead"));
                ScoredCandidate match = Search(dbPath, new SearchQuery("Kathleenjoseph", "Wisntead", nearDob), p).Candidates.Single();
                Assert.AreEqual(MatchTier.Possible, match.Tier);

                // "johnson" could be "john son", but John alone isn't enough.
                CollectionAssert.AreEqual(new[] { idSon }, Found("Other", "Johnson"));

                p.UseSpacedFusedBlocking = false;
                Assert.AreEqual(0, Found("Kathleenjoseph", "Wisntead").Length);
                Assert.AreEqual(0, Found("Other", "Johnson").Length);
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
                    // Pick a distant word sharing the exact same Amphone code as "stephen" so that only its spelling can rule it out.
                    const string phoneNoiseWord = "Steefveenee";
                    Assert.AreEqual(PersonNameDatabase.PhoneticCode("stephen"), PersonNameDatabase.PhoneticCode(phoneNoiseWord.ToLowerInvariant()));
                    Assert.AreEqual(WordPairScore.None, WordSimilarityScorer.CreateDefault(SearchParameters.CreateDefault(), null)
                        .Score(NameWord.Create("stephen"), NameWord.Create(phoneNoiseWord.ToLowerInvariant())));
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
                var groupRes = Block(dbPath, new SearchQuery("William", "Anderson", null), p);
                var groupIds = groupRes.Candidates.Select(c => c.PersonId).ToHashSet();
                Assert.IsTrue(groupIds.Contains(pNick), "Nickname group should match.");
                Assert.IsTrue(groupIds.Contains(pCulture), "Cultural group should match.");
                Assert.IsTrue(groupIds.Contains(pAbbr), "Abbreviation group should match.");
                Assert.IsFalse(groupIds.Contains(pUnrev), "Unreviewed group must NEVER match.");

                // Prove 2-hop sibling match ("Bill" -> "Guillermo" through "wiliam") works when enabled, and stops when Cultural disabled.
                var twoHopEnabled = Block(dbPath, new SearchQuery("Bill", "Anderson", null), p);
                Assert.IsTrue(twoHopEnabled.Candidates.Any(c => c.PersonId == pCulture), "2-hop sibling Bill -> Guillermo should match when Cultural is enabled.");
                p.UseCultureGroupings = false;
                var noCulture = Block(dbPath, new SearchQuery("Bill", "Anderson", null), p);
                Assert.IsFalse(noCulture.Candidates.Any(c => c.PersonId == pCulture));
                p.UseCultureGroupings = true;

                // Turning off Spelling excludes Spelling group link.
                p.UseSpellingGroupings = false;
                var noSpell = Block(dbPath, new SearchQuery("Catherine", "Anderson", null), p);
                Assert.IsFalse(noSpell.Candidates.Any(c => c.PersonId == pSpell));
                p.UseSpellingGroupings = true;
                var withSpell = Block(dbPath, new SearchQuery("Catherine", "Anderson", null), p);
                Assert.IsTrue(withSpell.Candidates.Any(c => c.PersonId == pSpell));

                // 2. Amphone: "Stephen" -> "Steven" found when Amphone enabled, distant same-code word dropped.
                var withAmphone = Block(dbPath, new SearchQuery("Stephen", "Anderson", null), p);
                Assert.IsTrue(withAmphone.Candidates.Any(c => c.PersonId == pPhoneGood));
                Assert.IsFalse(withAmphone.Candidates.Any(c => c.PersonId == pPhoneNoise));
                p.UseAmphoneBlocking = false;
                var noAmphone = Block(dbPath, new SearchQuery("Stephen", "Anderson", null), p);
                Assert.IsFalse(noAmphone.Candidates.Any(c => c.PersonId == pPhoneGood));
                p.UseAmphoneBlocking = true;

                // 3. Spaced vs. Fused:
                // Query "Mary Ann Parker" finds "MaryAnn Parker", does NOT pull "MaryAnn Ziegler" (fused counts as 1 slot on 3-word query).
                var fusedRes = Block(dbPath, new SearchQuery("Mary Ann", "Parker", null), p);
                Assert.IsTrue(fusedRes.Candidates.Any(c => c.PersonId == pFused));
                Assert.IsFalse(fusedRes.Candidates.Any(c => c.PersonId == pFusedOther));

                // 2-word query "Mary Ann" (no family) still finds "MaryAnn Parker" via IsFullFused.
                var fullFusedRes = Block(dbPath, new SearchQuery("Mary Ann", "", null), p);
                Assert.IsTrue(fullFusedRes.Candidates.Any(c => c.PersonId == pFused));

                // Query "MaryAnn Parker" splits "maryann" -> "mary"+"ann" (both halves required adjacent), finding "Mary Ann Parker"
                // and NOT matching "Mary Parker" via only one half.
                var splitRes = Block(dbPath, new SearchQuery("MaryAnn", "Parker", null), p);
                Assert.IsTrue(splitRes.Candidates.Any(c => c.PersonId == pSplit));
                Assert.IsFalse(splitRes.Candidates.Any(c => c.PersonId == pSplitHalfOnly));

                // Single-word fused query "MaryAnn" (no family, single-slot path) also splits to find "Mary Ann Parker" and not "Mary Parker".
                var singleSplitRes = Block(dbPath, new SearchQuery("MaryAnn", "", null), p);
                Assert.IsTrue(singleSplitRes.Candidates.Any(c => c.PersonId == pSplit));
                Assert.IsFalse(singleSplitRes.Candidates.Any(c => c.PersonId == pSplitHalfOnly));

                // Cross-field duplicate or group-linked query words ("Common | Common", "Bill | William") must NOT let 1 stored word fill 2 slots.
                var crossDup = Block(dbPath, new SearchQuery("Common", "Common", null), p);
                Assert.AreEqual(0, crossDup.Candidates.Count, "Single stored 'Common' must not satisfy 2 slots for 'Common | Common'.");
                var crossGroup = Block(dbPath, new SearchQuery("Bill", "William", null), p);
                Assert.AreEqual(0, crossGroup.Candidates.Count, "Single stored 'Bill' must not satisfy 2 slots for 'Bill | William'.");

                // 4. Full & partial transpositions.
                var fullTr = Block(dbPath, new SearchQuery("Robert", "Parker", null), p);
                Assert.IsTrue(fullTr.Candidates.Any(c => c.PersonId == pFullTrans));
                var partTr = Block(dbPath, new SearchQuery("Juan", "Gomez Portillo", null), p);
                Assert.IsTrue(partTr.Candidates.Any(c => c.PersonId == pPartTrans));

                // 5. Particles / leading-particle family-only / 0-substantive-word queries.
                var oneSub = Block(dbPath, new SearchQuery("De", "Cruz", null), p);
                Assert.IsTrue(oneSub.Candidates.Any(c => c.PersonId == pCruz));
                Assert.IsFalse(oneSub.Candidates.Any(c => c.PersonId == pDeOnly), "Particle 'de' must not satisfy single-word query.");

                // Leading particle inside family-only query ("", "De Cruz", null) must NOT create a phantom second slot.
                var leadingParticle = Block(dbPath, new SearchQuery("", "De Cruz", null), p);
                Assert.IsTrue(leadingParticle.Candidates.Any(c => c.PersonId == pCruz));

                // A lone low-weight word (plus an initial) is refused; two low-weight words fill two slots instead.
                var zeroSub = Block(dbPath, new SearchQuery("J.", "De", null), p);
                Assert.AreEqual(0, zeroSub.Candidates.Count);
                Assert.IsNotNull(zeroSub.Notice);
                var twoLowWeight = Block(dbPath, new SearchQuery("J. Jr.", "De", null), p);
                Assert.IsNull(twoLowWeight.Notice, "Two low-weight words must be searchable.");
                Assert.IsFalse(twoLowWeight.Candidates.Any(c => c.PersonId == pDeOnly || c.PersonId == pCruz),
                    "People matching only one of the two low-weight words must not qualify.");

                // 6. Rare-word rescue: rare surname "Kowalczyk" (freq=1 <= 10, NULL DOB) rescues typo "Xyztypo Kowalczyk",
                // while common surname "Miller" (freq=1020 > 10) does NOT rescue "Xyztypo Miller".
                p.RareWordMaxFrequency = 10;
                var rareHit = Block(dbPath, new SearchQuery("Xyztypo", "Kowalczyk", null), p);
                CandidatePerson rareCandidate = rareHit.Candidates.Single(c => c.PersonId == pRarePerson);
                Assert.IsTrue(rareCandidate.UsedRareWordRescue);
                Assert.IsNull(rareCandidate.Birthdate, "NameOnly blocking must handle stored NULL birthdates cleanly.");

                // Single-word query on a rare word must NOT set UsedRareWordRescue (no multi-word rescue occurred).
                var singleRare = Block(dbPath, new SearchQuery("", "Kowalczyk", null), p);
                Assert.IsFalse(singleRare.Candidates.Single(c => c.PersonId == pRarePerson).UsedRareWordRescue);

                var commonNoRescue = Block(dbPath, new SearchQuery("Xyztypo", "Miller", null), p);
                Assert.AreEqual(0, commonNoRescue.Candidates.Count, "Common word (freq=1020) must not trigger rare-word rescue.");

                // 7. Multi-name Person deduplicates to 1 CandidatePerson carrying both PersonNames.
                var multiRes = Block(dbPath, new SearchQuery("Elena", "Reyes", null), p);
                CandidatePerson elena = multiRes.Candidates.Single(c => c.PersonId == pMultiName);
                Assert.AreEqual(2, elena.AllNames.Count);

                // 8. Truncation across >1,000 matching winners via Winners CTE (zero IN (...) parameter limit).
                p.MaxNameCandidates = 1000;
                var truncRes = Block(dbPath, new SearchQuery("Common", "Miller", null), p);
                Assert.AreEqual(1000, truncRes.Candidates.Count);
                Assert.IsTrue(truncRes.Truncated);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void ARepeatedWordOfTheSearchIsJoinedWithEachNeighbor() {
            DateOnly dob = new(1980, 3, 4), nearMissDob = new(1980, 4, 3);
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            int idJoined, idCruz;
            try {
                using (setupConn) {
                    var db = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    idJoined = db.AddPerson(dob, "Lena", "Vandyke Vanhorn").PersonId;
                    idCruz = db.AddPerson(dob, "Tomas", "Cruzcruz").PersonId;
                    db.AddPerson(dob, "Peter", "Dykehorn"); // Dyke and Horn aren't neighbors in the search.
                    db.AddPerson(dob, "Paul", "Vanhorn");
                    db.UpdateFrequencies();
                }
                SearchParameters p = SearchParameters.CreateDefault();
                p.RareWordMaxFrequency = 0;

                CollectionAssert.AreEqual(new[] { idJoined }, Found("", "Van Dyke Van Horn", null));
                ScoredCandidate match = Search(dbPath, new SearchQuery("", "Van Dyke Van Horn", null), p).Candidates.Single();
                Assert.AreEqual(2, match.BestNameComparison!.Details!.Matches.Count(m => m.IsSpacedFused));

                // With the day and month swapped, sharing a joined word is enough.
                Assert.AreEqual(2, Found("Anna", "Van Bergen Van Horn", nearMissDob).Length);

                // The joined word is one word of the search, not both of them.
                CollectionAssert.AreEqual(new[] { idCruz }, Found("", "Cruz Cruz", null));
                Assert.AreEqual(0, Found("Maria", "Cruz Cruz", null).Length);

                int[] Found(string given, string family, DateOnly? birthdate) =>
                    [.. Block(dbPath, new SearchQuery(given, family, birthdate), p).Candidates.Select(c => c.PersonId)];
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void NameBlockingLetsLowWeightWordsFillMissingSlots() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            int pAlBin, pAlOnly, pBinOnly, pAlbinFused, pCruzNoDe, pDeCruz, pBinSmith;
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    (pAlBin, _) = namesDb.AddPerson(null, "Al", "Bin");
                    (pAlOnly, _) = namesDb.AddPerson(null, "Al", "Haddad");
                    (pBinOnly, _) = namesDb.AddPerson(null, "Omar", "Bin");
                    (pAlbinFused, _) = namesDb.AddPerson(null, "Karim", "Albin");
                    (pCruzNoDe, _) = namesDb.AddPerson(null, "Maria", "Cruz");
                    (pDeCruz, _) = namesDb.AddPerson(null, "Rosa", "De Cruz");
                    // Eight "Smith" people fill a cap of 5, so the one stored with "bin" is cut from a one-slot search.
                    for (int i = 0; i < 8; i++) namesDb.AddPerson(null, "Common", "Smith");
                    (pBinSmith, _) = namesDb.AddPerson(null, "Bin", "Smith");
                    namesDb.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                p.RareWordMaxFrequency = 0;

                // Only low-weight words: "al" and "bin" fill the two slots.
                var alBin = Block(dbPath, new SearchQuery("Al", "Bin", null), p);
                Assert.IsNull(alBin.Notice);
                var alBinIds = alBin.Candidates.Select(c => c.PersonId).ToHashSet();
                Assert.IsTrue(alBinIds.Contains(pAlBin));
                Assert.IsFalse(alBinIds.Contains(pAlOnly), "Matching only 'al' must not qualify.");
                Assert.IsFalse(alBinIds.Contains(pBinOnly), "Matching only 'bin' must not qualify.");
                Assert.AreEqual(2, alBin.Candidates.Single(c => c.PersonId == pAlBin).MatchedNameSlots);

                // Within one field, the fused "albin" counts as the whole two-word name.
                var alBinFamily = Block(dbPath, new SearchQuery("", "Al Bin", null), p);
                Assert.IsTrue(alBinFamily.Candidates.Any(c => c.PersonId == pAlbinFused), "Fused 'albin' should match the whole two-word search.");
                Assert.IsTrue(alBinFamily.Candidates.Any(c => c.PersonId == pAlBin));

                // One substantive word under the cap: the particle isn't required, so "Maria Cruz" stays a candidate.
                var deCruz = Block(dbPath, new SearchQuery("", "De Cruz", null), p);
                Assert.IsFalse(deCruz.Truncated);
                Assert.IsTrue(deCruz.Candidates.Any(c => c.PersonId == pCruzNoDe));
                Assert.IsTrue(deCruz.Candidates.Any(c => c.PersonId == pDeCruz));

                // One substantive word over the cap: the search is narrowed by also requiring the low-weight word.
                p.MaxNameCandidates = 5;
                var smithOnly = Block(dbPath, new SearchQuery("", "Smith", null), p);
                Assert.IsTrue(smithOnly.Truncated);
                Assert.IsFalse(smithOnly.Candidates.Any(c => c.PersonId == pBinSmith), "The test needs this person cut by the cap.");
                var binSmith = Block(dbPath, new SearchQuery("Bin", "Smith", null), p);
                Assert.IsFalse(binSmith.Truncated);
                Assert.AreEqual(pBinSmith, binSmith.Candidates.Single().PersonId);
                Assert.AreEqual(2, binSmith.Candidates[0].MatchedNameSlots);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void PersonBuilderTruthPairsAreFoundAndScoredEndToEnd() {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxSearchRecall{Guid.NewGuid():N}.db");
            try {
                var sources = NameDataSources.Load(ExampleDatabase.FindDataFolder());
                var options = new BuilderOptions(Count: 400, DatabasePath: dbPath, Seed: 42, Force: true, ShowHelp: false);
                using (var log = new StringWriter()) {
                    Program.Build(options, log, sources);
                }

                SearchParameters p = SearchParameters.CreateDefault();
                var truthPairs = new List<(int PersonId, int AnchorId, string Cohort, string Given, string Family, DateOnly Dob)>();
                using (var database = new SqliteSearchDatabase(dbPath)) {
                    using SqliteCommand cmd = database.Connection.CreateCommand();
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
                        BlockingResult dobRes = CandidateBlocker.Block(database, new SearchQuery(pair.Given, pair.Family, pair.Dob), p);
                        Assert.AreEqual(BlockingMode.Birthdate, dobRes.Mode);
                        if (dobRes.Candidates.Any(c => c.PersonId == pair.AnchorId)) dobFound++;

                        BlockingResult nameRes = CandidateBlocker.Block(database, new SearchQuery(pair.Given, pair.Family, null), p);
                        if (nameRes.Candidates.Any(c => c.PersonId == pair.AnchorId)) nameFound++;
                    }
                    Assert.AreEqual(truthPairs.Count, dobFound, "Birthdate blocking must find 100% of Exact & Fuzzy truth pairs.");
                    double nameRecall = (double)nameFound / truthPairs.Count;
                    Assert.IsTrue(nameRecall >= 0.90, $"Expected >= 90% name-only recall on truth pairs, got {nameRecall:P1}.");

                    // 2. CandidateScorer ranks non-conflicting Variant / ExtraOrMissingWord truth pairs in Solid or Possible.
                    int nonConflictScored = 0;
                    int solidOrPossible = 0;
                    foreach (var pair in truthPairs.Where(t => t.Cohort is "Variant" or "ExtraOrMissingWord").Take(25)) {
                        BlockingResult blk = CandidateBlocker.Block(database, new SearchQuery(pair.Given, pair.Family, pair.Dob), p);
                        ScoredSearchResult sc = CandidateScorer.Score(database, new SearchQuery(pair.Given, pair.Family, pair.Dob), blk, p, SearchOutput.NonMatches);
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
            var groups = new Dictionary<(string, string), GroupLink> {
                [("bil", "wiliam")] = new(0.95, "Nickname"),
                [("al", "el")] = new(0.90, "Spelling")
            };
            var scorer = WordSimilarityScorer.CreateDefault(p, groups);

            static NameWord Info(string w) => new(w, PersonNameDatabase.SimplifiedKey(w), w.Length >= 2 ? PersonNameDatabase.PhoneticCode(w) : null, 1.0);

            // Exact & single-letter initial guard (never match "a" inside "mary").
            WordPairScore exact = scorer.Score(Info("smith"), Info("smith"));
            Assert.AreEqual(1.0, exact.Similarity);
            Assert.AreEqual(WordMatchMethod.Exact, exact.Method);

            WordPairScore initMatch = scorer.Score(Info("a"), Info("alan"));
            Assert.AreEqual(0.88, initMatch.Similarity);
            Assert.AreEqual(WordMatchMethod.Initial, initMatch.Method);

            WordPairScore initFalse = scorer.Score(Info("a"), Info("mary"));
            Assert.AreEqual(0.0, initFalse.Similarity);
            Assert.AreEqual(WordMatchMethod.None, initFalse.Method);

            // Unrelated full words ("john" vs "robert") dropped below MinWordMatchSimilarity (0.50).
            WordPairScore unrelated = scorer.Score(Info("john"), Info("robert"));
            Assert.AreEqual(0.0, unrelated.Similarity);
            Assert.AreEqual(WordMatchMethod.None, unrelated.Method);

            // SimplifiedName ("catherine" and "katherine" both simplify to "katrin") & NameGroup.
            WordPairScore simp = scorer.Score(Info("catherine"), Info("katherine"));
            Assert.AreEqual(WordMatchMethod.SimplifiedName, simp.Method);
            Assert.AreEqual(1.0 - (1.0 / 81.0 / 9.0) - 0.04, simp.Similarity, 1e-9); // 1 edit in 9 letters

            WordPairScore grp = scorer.Score(Info("bill"), Info("william"));
            Assert.AreEqual(WordMatchMethod.NameGroup, grp.Method);
            Assert.AreEqual("Nickname", grp.GroupReason);
            Assert.AreEqual(0.90, grp.Similarity); // 0.95 - 0.05

            // A similarity exactly at the minimum counts: "abcde" / "abcdx" is 0.80 raw, and 0.80 - 0.30 = 0.50. The early
            // stop inside the comparison must not drop it through floating-point rounding.
            SearchParameters boundaryP = SearchParameters.CreateDefault();
            boundaryP.DamerauPenalty = 0.30;
            boundaryP.MinWordMatchSimilarity = 0.50;
            WordPairScore boundaryHit = WordSimilarityScorer.CreateDefault(boundaryP, null).Score(Info("abcde"), Info("abcdx"));
            Assert.AreEqual(WordMatchMethod.Damerau, boundaryHit.Method);
            Assert.AreEqual(0.50, boundaryHit.Similarity);
        }

        [TestMethod]
        public void WordSimilarityScorerKeepsTheBestComparisonAndTheEarlierOneOnATie() {
            SearchParameters p = SearchParameters.CreateDefault();
            NameWord smith = NameWord.Create("smith"), smyth = NameWord.Create("smyth");
            static SimilarityComparer Fixed(WordMatchMethod method, double similarity) => new(method, (_, _, _) => similarity, 0.0);

            var scorer = new WordSimilarityScorer(p, [
                Fixed(WordMatchMethod.Damerau, 0.6), Fixed(WordMatchMethod.Amphone, 0.7), Fixed(WordMatchMethod.NameGroup, 0.7)]);
            Assert.AreEqual(new WordPairScore(0.7, WordMatchMethod.Amphone), scorer.Score(smith, smyth));

            // Exact matches, initials, and the minimum similarity don't depend on the list.
            var empty = new WordSimilarityScorer(p, []);
            Assert.AreEqual(new WordPairScore(1.0, WordMatchMethod.Exact), empty.Score(smith, smith));
            Assert.AreEqual(new WordPairScore(0.88, WordMatchMethod.Initial), empty.Score(NameWord.Create("s"), smith));
            Assert.AreEqual(WordPairScore.None, empty.Score(smith, smyth));
            Assert.AreEqual(WordPairScore.None, new WordSimilarityScorer(p, [Fixed(WordMatchMethod.Damerau, 0.49)]).Score(smith, smyth));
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
                ScoredSearchResult initNameRes = Search(dbPath, new SearchQuery("John A", "Smith", null), p);
                double ScoreOf(ScoredSearchResult r, int pid) => r.Candidates.Single(c => c.Candidate.PersonId == pid).NameScore!.Value;
                Assert.AreEqual(1.000, ScoreOf(initNameRes, idExact));
                Assert.IsTrue(ScoreOf(initNameRes, idMatchInit) > ScoreOf(initNameRes, idOmitInit), "Matching initial must outrank omitted initial.");
                Assert.IsTrue(ScoreOf(initNameRes, idOmitInit) > ScoreOf(initNameRes, idConflictInit), "Omitted initial must outrank conflicting initial.");
                Assert.IsTrue(ScoreOf(initNameRes, idConflictInit) > ScoreOf(initNameRes, idConflictInitFull));

                // Conflicting first name ("John Smith" vs "Robert Smith") on exact DOB drops to Non-Match (< 0.80).
                ScoredSearchResult firstConflictDob = Search(dbPath, new SearchQuery("John", "Smith", dob), p);
                ScoredCandidate robert = firstConflictDob.Candidates.Single(c => c.Candidate.PersonId == idConflictFirst);
                Assert.AreEqual(MatchTier.NoMatch, robert.Tier);
                Assert.IsTrue(robert.CompositeScore < 0.80, $"Expected conflicting first name < 0.80 even on exact DOB, got {robert.CompositeScore:F3}.");

                // Conflicting middle name ("John Alan Smith" vs "John Brian Smith") is one conflict.
                ScoredSearchResult midConflict = Search(dbPath, new SearchQuery("John Alan", "Smith", dob), p);
                ScoredCandidate brian = midConflict.Candidates.Single(c => c.Candidate.PersonId == idConflictInitFull);
                Assert.AreEqual(1, brian.BestNameComparison!.ConflictCount);
                Assert.AreEqual(MatchTier.Possible, brian.Tier);

                // Per-field conflict isolation: "Mary Ann | Miller" vs "Mary | Miller Lopez" has no conflicts!
                ScoredSearchResult crossOmit = Search(dbPath, new SearchQuery("Mary Ann", "Miller", dob), p);
                ScoredCandidate crossCand = crossOmit.Candidates.Single(c => c.Candidate.PersonId == idCrossFieldOmit);
                Assert.AreEqual(0, crossCand.BestNameComparison!.ConflictCount, "Omitted middle name + extra surname must not count as a conflict.");

                // 2. Partial dual-surname transposition, full transposition, and within-field position swap.
                ScoredSearchResult partialRes = Search(dbPath, new SearchQuery("Juan Gomez", "Portillo", dob), p);
                ScoredCandidate partialCand = partialRes.Candidates.Single(c => c.Candidate.PersonId == idPartialTarget);
                Assert.AreEqual(MatchTier.Solid, partialCand.Tier);

                ScoredSearchResult fullSwapRes = Search(dbPath, new SearchQuery("Jones", "Mary", dob), p);
                ScoredCandidate fullSwapCand = fullSwapRes.Candidates.Single(c => c.Candidate.PersonId == idFullTarget);
                Assert.AreEqual(0.750, fullSwapCand.NameScore!.Value);
                Assert.AreEqual(0.900, fullSwapCand.CompositeScore);
                Assert.AreEqual(MatchTier.Possible, fullSwapCand.Tier);

                // First given name swap ("Ann Mary | Miller" vs "Mary Ann | Miller") applies MismatchedFirstNamePenalty (0.50) ONCE
                // and flat MismatchedPositionPenalty (0.10) on the other word: (0.50 + 0.90 + 1.00) / 3 = 0.800 Name / 0.920 Composite.
                ScoredSearchResult posSwapRes = Search(dbPath, new SearchQuery("Ann Mary", "Miller", dob), p);
                ScoredCandidate posSwapCand = posSwapRes.Candidates.Single(c => c.Candidate.PersonId == idPosSwapTarget);
                Assert.AreEqual(0.800, Math.Round(posSwapCand.NameScore!.Value, 3));
                Assert.AreEqual(0.920, Math.Round(posSwapCand.CompositeScore, 3));
                Assert.AreEqual(MatchTier.Possible, posSwapCand.Tier);
                Assert.AreEqual(1, posSwapCand.BestNameComparison!.Details!.Matches.Count(m => m.UsedFirstNamePenalty));
                Assert.AreEqual(1, posSwapCand.BestNameComparison.Details!.Matches.Count(m => m.UsedPositionPenalty));

                // Dual Hispanic surname swap ("Juan | Portillo Gomez" vs "Juan | Gomez Portillo") uses gentle flat MismatchedPositionPenalty (0.10).
                ScoredSearchResult dualSwapRes = Search(dbPath, new SearchQuery("Juan", "Portillo Gomez", dob), p);
                ScoredCandidate dualSwapCand = dualSwapRes.Candidates.Single(c => c.Candidate.PersonId == idPartialTarget);
                Assert.AreEqual(0.933, Math.Round(dualSwapCand.NameScore!.Value, 3));
                Assert.AreEqual(MatchTier.Solid, dualSwapCand.Tier);

                // 3. Spaced vs. fused: exact "Mary Ann" > fused "Maryann" (SpacedFusedPenalty = 0.05); "Maryann Ann" does not steal exact "ann".
                ScoredSearchResult fusedRes = Search(dbPath, new SearchQuery("Mary Ann", "Wilson", null), p);
                ScoredCandidate exactMa = fusedRes.Candidates.Single(c => c.Candidate.PersonId == idMaryAnnExact);
                ScoredCandidate fusedMa = fusedRes.Candidates.Single(c => c.Candidate.PersonId == idMaryannFused);
                ScoredCandidate stealGuard = fusedRes.Candidates.Single(c => c.Candidate.PersonId == idMaryannAnn);
                Assert.AreEqual(1.000, exactMa.NameScore!.Value);
                Assert.AreEqual(0.975, fusedMa.NameScore!.Value, 1e-9); // (0.95 + 1.00) / 2
                Assert.IsTrue(stealGuard.BestNameComparison!.Details!.Matches.Any(m => m.QueryWord == "ann" && m.CandidateWord == "ann" && !m.IsSpacedFused));

                // "De Los Santos" vs "Delos Santos": fused token inherits "delos" DB weight (0.3), scoring ~0.99+.
                ScoredSearchResult delosRes = Search(dbPath, new SearchQuery("Maria", "De Los Santos", dob), p);
                ScoredCandidate delosCand = delosRes.Candidates.Single(c => c.Candidate.PersonId == idDelosFused);
                Assert.AreEqual(MatchTier.Solid, delosCand.Tier);
                Assert.IsTrue(delosCand.NameScore!.Value >= 0.98);

                // 4. Duplicate query words ("John John" vs "John" on DOB) and degenerate punctuation-only query ("!!!").
                ScoredSearchResult dupRes = Search(dbPath, new SearchQuery("John John", "Smith", dob), p);
                ScoredCandidate johnCand = dupRes.Candidates.Single(c => c.Candidate.PersonId == idOmitInit);
                Assert.IsTrue(johnCand.NameScore!.Value < 1.0, "Duplicate query word must not score 1.0 against single stored word.");

                ScoredSearchResult punctRes = Search(dbPath, new SearchQuery("!!!", "???", null), p);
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
                ScoredSearchResult res = Search(dbPath, new SearchQuery("Mary", "Smith", dob), p);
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
                ScoredSearchResult dobOnly = Search(dbPath, new SearchQuery("", "", dob), p);
                Assert.IsTrue(dobOnly.Candidates.All(c => c.NameScore == null && c.BirthdateScore == c.CompositeScore));
                Assert.AreEqual(MatchTier.Solid, dobOnly.Candidates[0].Tier);

                // 3. Name-only search: BirthdateScore is null, CompositeScore == NameScore.
                ScoredSearchResult nameOnly = Search(dbPath, new SearchQuery("Mary", "Smith", null), p);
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
                ScoredSearchResult jrRes = Search(dbPath, new SearchQuery("John J R", "Smith", dob), p);
                ScoredCandidate jrCand = jrRes.Candidates.Single(c => c.Candidate.PersonId == idJr);
                Assert.IsFalse(jrCand.BestNameComparison!.Details!.Matches.Any(m => m.IsSpacedFused), "1-letter initials must not fuse into 'jr'.");

                // 2. Simplified fused weight: candidate "De Loz" fused to "deloz" matching query "Delos" (weight 0.3) inherits 0.3.
                ScoredSearchResult delozRes = Search(dbPath, new SearchQuery("Maria", "Delos Santos", dob), p);
                ScoredCandidate delozCand = delozRes.Candidates.Single(c => c.Candidate.PersonId == idDeLoz);
                WordAlignmentDetail? fusedHit = delozCand.BestNameComparison!.Details!.Matches.FirstOrDefault(m => m.IsSpacedFused);
                Assert.IsNotNull(fusedHit);
                Assert.AreEqual(0.3, fusedHit.EffectiveWeight, 1e-9);

                // 3. 8 x 12 all-ties bitmask DP completes in milliseconds (never exponential hang) and matches all 8.
                var sw = System.Diagnostics.Stopwatch.StartNew();
                ScoredSearchResult tiesRes = Search(dbPath, new SearchQuery("A A A A A A A", "Ties", dob), p);
                sw.Stop();
                Assert.IsTrue(sw.ElapsedMilliseconds < 2000, $"8x12 all-ties DP took too long: {sw.ElapsedMilliseconds} ms.");
                ScoredCandidate tiesCand = tiesRes.Candidates.Single(c => c.Candidate.PersonId == idAllTies12);
                Assert.AreEqual(8, tiesCand.BestNameComparison!.Details!.Matches.Count);

                // 4. Tied repeated words ("Gonzales Gonzalez" against "Gonzalez Gonzalez") must match BOTH stored positions
                //    (with rare-word rescue off), while single stored "Gonzalez Miller" is still rejected.
                int idGonzDup, idGonzSingle;
                using (var rwConn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString())) {
                    rwConn.Open();
                    var db2 = new PersonNameDatabase(rwConn, DatabaseKind.Sqlite);
                    idGonzDup = db2.AddPerson(null, "Ana", "Gonzalez Gonzalez").PersonId;
                    idGonzSingle = db2.AddPerson(null, "Ana", "Gonzalez Miller").PersonId;
                    db2.UpdateFrequencies();
                }
                SearchParameters noRare = SearchParameters.CreateDefault();
                noRare.RareWordMaxFrequency = 0;
                BlockingResult gonzRes = Block(dbPath, new SearchQuery("", "Gonzales Gonzalez", null), noRare);
                Assert.IsTrue(gonzRes.Candidates.Any(c => c.PersonId == idGonzDup), "Tied repeated words should match distinct stored positions.");
                Assert.IsFalse(gonzRes.Candidates.Any(c => c.PersonId == idGonzSingle), "Single stored Gonzalez must not satisfy both query slots.");

                // 5. A name of more than 12 words triggers the greedy fallback cleanly without error and matches all 10 query tokens.
                ScoredSearchResult greedyRes = Search(dbPath, new SearchQuery("A A A A A A A A A", "Greedy", dob), p);
                ScoredCandidate greedyCand = greedyRes.Candidates.Single(c => c.Candidate.PersonId == idGreedy13);
                Assert.AreEqual(10, greedyCand.BestNameComparison!.Details!.Matches.Count);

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

                ScoredCandidate mariaCand = Search(dbPath, new SearchQuery("Maria Angeles", "Vargas", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idMaria);
                ScoredCandidate johnLongCand = Search(dbPath, new SearchQuery("John Robert", "Vargas", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJohnLong);
                ScoredCandidate stephenFwd = Search(dbPath, new SearchQuery("Stephen Christopher", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idStephen);
                ScoredCandidate stephenRev = Search(dbPath, new SearchQuery("Christopher Stephen", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idStephenRev);

                Assert.AreEqual(MatchTier.Solid, mariaCand.Tier);
                Assert.AreEqual(MatchTier.Solid, johnLongCand.Tier);
                Assert.AreEqual(MatchTier.Possible, stephenFwd.Tier);
                Assert.AreEqual(0.800, Math.Round(stephenFwd.NameScore!.Value, 3));
                Assert.AreEqual(stephenFwd.NameScore, stephenRev.NameScore, "F M <-> M F must be strictly symmetric.");
                Assert.IsTrue(mariaCand.CompositeScore > johnLongCand.CompositeScore);
                Assert.IsTrue(johnLongCand.CompositeScore > stephenFwd.CompositeScore);

                // Omitted first name symmetry: Score("Christopher | Frank", "Stephen Christopher | Frank") == reverse.
                ScoredCandidate omitFwd = Search(dbPath, new SearchQuery("Christopher", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idStephenRev);
                ScoredCandidate omitRev = Search(dbPath, new SearchQuery("Stephen Christopher", "Frank", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idChrisOnly);
                Assert.AreEqual(omitFwd.NameScore, omitRev.NameScore, "Omitted first name must be strictly symmetric.");
                Assert.AreEqual(MatchTier.Possible, omitFwd.Tier);

                // Full transpose clean vs. full transpose + reordered, both strictly symmetric.
                ScoredCandidate cleanTransFwd = Search(dbPath, new SearchQuery("Tanner", "John Henry", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJohnHenry);
                ScoredCandidate cleanTransRev = Search(dbPath, new SearchQuery("John Henry", "Tanner", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idSmithJohnHenry);
                Assert.AreEqual(0.750, cleanTransFwd.NameScore!.Value);
                Assert.AreEqual(cleanTransFwd.NameScore, cleanTransRev.NameScore);

                ScoredCandidate reordTransFwd = Search(dbPath, new SearchQuery("Tanner", "Henry John", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJohnHenry);
                ScoredCandidate reordTransRev = Search(dbPath, new SearchQuery("John Henry", "Tanner", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idSmithHenryJohn);
                Assert.AreEqual(0.600, Math.Round(reordTransFwd.NameScore!.Value, 3));
                Assert.AreEqual(reordTransFwd.NameScore, reordTransRev.NameScore, "Full transpose + reorder must be strictly symmetric.");
                Assert.IsTrue(reordTransFwd.NameScore < cleanTransFwd.NameScore);

                // Partial transpose symmetry: only type penalty on 'gomez'. The words are in the same order, so neither gets a position penalty.
                ScoredCandidate partFwd = Search(dbPath, new SearchQuery("Juan Gomez", "Portillo", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJuanNormal);
                ScoredCandidate partRev = Search(dbPath, new SearchQuery("Juan", "Gomez Portillo", dob), p)
                    .Candidates.Single(c => c.Candidate.PersonId == idJuanPartial);
                Assert.AreEqual(partFwd.NameScore, partRev.NameScore, "Partial transpose must be strictly symmetric.");
                Assert.AreEqual(0.917, Math.Round(partFwd.NameScore!.Value, 3));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void SingleWordAssignmentBreaksTiesBySameNameTypeAndPositionDelta() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            int pSameTypeTie, pPosDeltaTie, pSingleWordCand;
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    // Candidate 1 has "Smith" in Given pos 1 and Family pos 1; query ("", "Smith") must pick Family (SameNameType).
                    (pSameTypeTie, _) = namesDb.AddPerson(new DateOnly(1990, 1, 1), "Smith", "Smith");
                    // Candidate 2 has duplicate "Smith" at Family pos 1 and pos 2; query ("", "Smith") must pick pos 1 (smaller PosDelta).
                    (pPosDeltaTie, _) = namesDb.AddPerson(new DateOnly(1990, 1, 2), "John", "Smith Smith");
                    // Candidate 3 has only 1 word ("", "Smith"); multi-word query ("Smith", "Smith") exercises transpose == true.
                    (pSingleWordCand, _) = namesDb.AddPerson(new DateOnly(1990, 1, 3), "", "Smith");
                    namesDb.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                // Disable penalties so contribution ties strictly test SameNameType and PosDelta tie-breaking.
                p.MismatchedNameTypePenalty = 0.0;
                p.MismatchedPositionPenalty = 0.0;
                p.MismatchedFirstNamePenalty = 0.0;

                ScoredSearchResult res = Search(dbPath, new SearchQuery("", "Smith", null), p);

                ScoredCandidate sameTypeCand = res.Candidates.Single(c => c.Candidate.PersonId == pSameTypeTie);
                WordAlignmentDetail sameTypeMatch = sameTypeCand.BestNameComparison!.Details!.Matches.Single();
                Assert.AreEqual(NameType.Family, sameTypeMatch.CandidateNameType,
                    "1-row tie-break must prefer SameNameType.");

                ScoredCandidate posDeltaCand = res.Candidates.Single(c => c.Candidate.PersonId == pPosDeltaTie);
                WordAlignmentDetail posMatch = posDeltaCand.BestNameComparison!.Details!.Matches.Single();
                Assert.AreEqual(1, posMatch.CandidatePosition,
                    "1-row tie-break must prefer smaller PosDelta (pos 1 over pos 2).");

                // Multi-word query ("Smith", "Smith") vs 1-word candidate ("", "Smith") exercises transpose == true (qCount > cCount == 1).
                ScoredSearchResult transposedRes = Search(dbPath, new SearchQuery("Smith", "Smith", new DateOnly(1990, 1, 3)), p);
                ScoredCandidate transposedCand = transposedRes.Candidates.Single(c => c.Candidate.PersonId == pSingleWordCand);
                WordAlignmentDetail transposedMatch = transposedCand.BestNameComparison!.Details!.Matches.Single();
                Assert.AreEqual(NameType.Family, transposedMatch.QueryNameType,
                    "Transposed 1-row tie-break must prefer SameNameType query token.");
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void BlockByNameSingleSqlMatchesBlockByNameSqlForSingleSlotQueries() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            int wMary, wAnn, wSmith, wSmyth, wSmithe;
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    (int multiPersonId, _) = namesDb.AddPerson(new DateOnly(1980, 1, 1), "John", "Smith");
                    namesDb.AddName(multiPersonId, "John", "Smyth");
                    namesDb.AddPerson(new DateOnly(1980, 1, 2), "Smith", "Jones");
                    namesDb.AddPerson(new DateOnly(1980, 1, 3), "Jane", "Smithe");
                    namesDb.AddPerson(new DateOnly(1980, 1, 4), "Mary Ann", "Parker");
                    namesDb.AddPerson(new DateOnly(1980, 1, 5), "Mary", "Parker");
                    namesDb.UpdateFrequencies();

                    wMary = QueryWordId(setupConn, "mary");
                    wAnn = QueryWordId(setupConn, "ann");
                    wSmith = QueryWordId(setupConn, "smith");
                    wSmyth = QueryWordId(setupConn, "smyth");
                    wSmithe = QueryWordId(setupConn, "smithe");
                }

                using var database = new SqliteSearchDatabase(dbPath);
                SqliteConnection ro = database.Connection;

                string mwJson = $"[{{\"id\":{wSmith},\"slot\":0,\"mask\":1,\"weight\":1.0,\"type\":2,\"rare\":0,\"fullFused\":0}}," +
                    $"{{\"id\":{wSmyth},\"slot\":0,\"mask\":2,\"weight\":0.9,\"type\":2,\"rare\":0,\"fullFused\":0}}," +
                    $"{{\"id\":{wSmithe},\"slot\":0,\"mask\":8,\"weight\":0.7,\"type\":2,\"rare\":0,\"fullFused\":0}}]";
                string spJson = $"[{{\"left\":{wMary},\"right\":{wAnn},\"slot\":0,\"weight\":0.95,\"type\":1}}]";

                foreach (int limit in new[] { 101, 3 }) {
                    List<string> multiRows = RunBlockSql(ro, SearchSql.BlockByNameSql, mwJson, spJson, limit, includeMinSlots: true);
                    List<string> singleRows = RunBlockSql(ro, SearchSql.BlockByNameSingleSql, mwJson, spJson, limit, includeMinSlots: false);
                    CollectionAssert.AreEqual(multiRows, singleRows, $"Mismatch between BlockByNameSql and BlockByNameSingleSql at limit={limit}.");
                    Assert.IsTrue(singleRows.Count >= 3);
                }
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }

            static int QueryWordId(SqliteConnection conn, string word) {
                using SqliteCommand cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT NameWordId FROM NameWord WHERE Word = @w";
                cmd.Parameters.AddWithValue("@w", word);
                return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }

            static List<string> RunBlockSql(SqliteConnection conn, string sql, string mwJson, string spJson, int limitPlusOne, bool includeMinSlots) {
                var rows = new List<string>();
                using SqliteCommand cmd = conn.CreateCommand();
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("@MatchWordsJson", mwJson);
                cmd.Parameters.AddWithValue("@SplitPairsJson", spJson);
                cmd.Parameters.AddWithValue("@Tie", 1e-6);
                if (includeMinSlots) cmd.Parameters.AddWithValue("@MinSlots", 1);
                cmd.Parameters.AddWithValue("@LimitPlusOne", limitPlusOne);
                using SqliteDataReader r = cmd.ExecuteReader();
                while (r.Read()) {
                    rows.Add($"{r.GetInt32(0)}|{r.GetInt32(2)}|{r.GetInt32(3)}|{r.GetInt32(4)}|{r.GetInt32(5)}|{r.GetDouble(6):R}|{r.GetInt32(7)}");
                }
                return rows;
            }
        }

        [TestMethod]
        public void SlightlyWrongSearchesStillFindTheRightPerson() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            var catherineDob = new DateOnly(1980, 6, 15);
            var williamDob = new DateOnly(1975, 3, 22);
            int catherine, william;
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    Execute(setupConn, $"""
                        INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
                        VALUES ('{PersonNameDatabase.SimplifiedKey("william")}', '{PersonNameDatabase.SimplifiedKey("bill")}', 0.90, 'Nickname', '2026-01-01');
                        """);
                    (catherine, _) = namesDb.AddPerson(catherineDob, "Catherine Ann", "Johnson");
                    (william, _) = namesDb.AddPerson(williamDob, "William Robert", "Anderson");
                    // Other people born on the same dates or with similar names, so the search must pick the right one.
                    namesDb.AddPerson(catherineDob, "Carlos", "Mendez");
                    namesDb.AddPerson(williamDob, "Wilma", "Andrews");
                    namesDb.AddPerson(new DateOnly(1982, 1, 9), "Kathryn", "Jameson");
                    namesDb.AddPerson(new DateOnly(1979, 8, 30), "Robert", "Anders");
                    namesDb.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                var cases = new (string Error, SearchQuery Query, int ExpectedPersonId)[] {
                    ("dropped letter", new("Catherne Ann", "Johnson", catherineDob), catherine),
                    ("swapped letters", new("Catherine Ann", "Jonhson", catherineDob), catherine),
                    ("doubled letter", new("Catherine Ann", "Johnsson", catherineDob), catherine),
                    ("nickname", new("Bill Robert", "Anderson", williamDob), william),
                    ("dropped middle name", new("Catherine", "Johnson", catherineDob), catherine),
                    ("added middle name", new("William Robert James", "Anderson", williamDob), william),
                    ("given/family swap", new("Johnson", "Catherine Ann", catherineDob), catherine),
                    ("birthdate day off by one", new("William Robert", "Anderson", williamDob.AddDays(1)), william),
                    ("birthdate year off by ten", new("Catherine Ann", "Johnson", catherineDob.AddYears(10)), catherine),
                    ("misspelled, no birthdate", new("Wiliam Robert", "Andersen", null), william),
                };
                foreach ((string error, SearchQuery query, int expectedPersonId) in cases) {
                    ScoredSearchResult res = Search(dbPath, query, p);
                    Assert.IsTrue(res.Candidates.Count > 0, $"{error}: nobody found.");
                    ScoredCandidate top = res.Candidates[0];
                    Assert.AreEqual(expectedPersonId, top.Candidate.PersonId, $"{error}: wrong person ranked first.");
                    Assert.AreNotEqual(MatchTier.NoMatch, top.Tier,
                        string.Create(CultureInfo.InvariantCulture, $"{error}: scored only {top.CompositeScore:0.000}."));
                }
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void SearchLeavesOutNonMatchesAndWordDetailsUnlessAsked() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            var dob = new DateOnly(1984, 9, 3);
            try {
                using (setupConn) {
                    var namesDb = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    namesDb.AddPerson(dob, "John", "Smith");
                    namesDb.AddPerson(dob, "John", "Smyth");
                    namesDb.AddPerson(dob, "Robert", "Smith"); // conflicting first name: a non-match even on the same birthdate
                    namesDb.AddPerson(dob, "John Alan", "Smith");
                    namesDb.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                var query = new SearchQuery("John", "Smith", dob);
                using var database = new SqliteSearchDatabase(dbPath);
                ScoredSearchResult full = PersonSearcher.Search(database, query, p, SearchOutput.Everything);
                ScoredSearchResult lean = PersonSearcher.Search(database, query, p);

                Assert.IsTrue(full.NoMatchCount > 0, "The test needs at least one non-match.");
                Assert.AreEqual(full.SolidCount, lean.SolidCount);
                Assert.AreEqual(full.PossibleCount, lean.PossibleCount);
                Assert.AreEqual(full.NoMatchCount, lean.NoMatchCount, "Non-matches are counted even when left out.");
                Assert.AreEqual(full.Candidates.Count, full.SolidCount + full.PossibleCount + full.NoMatchCount);
                Assert.AreEqual(lean.SolidCount + lean.PossibleCount, lean.Candidates.Count);

                List<ScoredCandidate> expected = full.Candidates.Where(c => c.Tier != MatchTier.NoMatch).ToList();
                Assert.AreEqual(expected.Count, lean.Candidates.Count);
                for (int i = 0; i < expected.Count; i++) {
                    ScoredCandidate f = expected[i];
                    ScoredCandidate l = lean.Candidates[i];
                    Assert.AreEqual(f.Candidate.PersonId, l.Candidate.PersonId);
                    Assert.AreEqual(f.CompositeScore, l.CompositeScore);
                    Assert.AreEqual(f.Tier, l.Tier);
                    Assert.AreEqual(f.BirthdateScore, l.BirthdateScore);
                    Assert.AreEqual(f.NameScore, l.NameScore);
                    Assert.AreEqual(f.BestName!.PersonNameId, l.BestName!.PersonNameId);
                    NameComparison fn = f.BestNameComparison!;
                    NameComparison ln = l.BestNameComparison!;
                    Assert.AreEqual((fn.Score, fn.MatchedScore, fn.Denominator, fn.ConflictCount, fn.MismatchedPenalty, fn.UnmatchedPenalty, fn.GivenNameUnconfirmed),
                        (ln.Score, ln.MatchedScore, ln.Denominator, ln.ConflictCount, ln.MismatchedPenalty, ln.UnmatchedPenalty, ln.GivenNameUnconfirmed));
                    Assert.IsNotNull(fn.Details);
                    Assert.IsNull(ln.Details);
                }

                // NameScorer on its own: same totals with or without details.
                var scorer = WordSimilarityScorer.CreateDefault(p, null);
                NameWord[] john = [NameWord.Create("john")], alan = [NameWord.Create("john"), NameWord.Create("alan")];
                NameWord[] smith = [NameWord.Create("smith")];
                NameComparison bare = NameScorer.Score(john, smith, alan, smith, scorer, p);
                NameComparison detailed = NameScorer.Score(john, smith, alan, smith, scorer, p, includeWordDetails: true);
                Assert.IsNull(bare.Details);
                Assert.AreEqual(bare with { Details = null }, detailed with { Details = null });
                CollectionAssert.AreEqual(new[] { "alan" }, detailed.Details!.UnmatchedCandidateWords.ToArray());
                Assert.AreEqual(2, detailed.Details.Matches.Count);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void NameScorerFindsTheBestPairingWhenBothNamesAreLong() {
            // "bob" goes with both "zuzana" and "frey", but "kim" goes only with "zuzana". Taking the best pair first gives
            // "zuzana" to "bob" (same position), which leaves "kim" with nothing.
            string bob = PersonNameDatabase.SimplifiedKey("bob"), kim = PersonNameDatabase.SimplifiedKey("kim");
            string zuzana = PersonNameDatabase.SimplifiedKey("zuzana"), frey = PersonNameDatabase.SimplifiedKey("frey");
            var links = new Dictionary<(string QuerySimplified, string CandidateSimplified), GroupLink> {
                [(bob, zuzana)] = new(0.9, "Nickname"),
                [(bob, frey)] = new(0.9, "Nickname"),
                [(kim, zuzana)] = new(0.9, "Nickname")
            };
            SearchParameters p = SearchParameters.CreateDefault();
            var scorer = WordSimilarityScorer.CreateDefault(p, links);
            string[] shared = ["alan", "peter", "hector", "douglas", "vincent", "oswald", "theodore", "gregory", "samuel"];
            NameWord[] family = [NameWord.Create("smith")];

            foreach (int sharedCount in new[] { 0, 6, 9 }) { // 3, 9, and 12 words on each side
                NameWord[] query = [.. new[] { "bob", "kim" }.Concat(shared.Take(sharedCount)).Select(w => NameWord.Create(w))];
                NameWord[] candidate = [.. new[] { "zuzana", "frey" }.Concat(shared.Take(sharedCount)).Select(w => NameWord.Create(w))];
                NameMatchDetails details = NameScorer.Score(query, family, candidate, family, scorer, p, includeWordDetails: true).Details!;
                Assert.AreEqual(sharedCount + 3, details.Matches.Count, $"{sharedCount + 3} words: every word should be paired.");
                Assert.AreEqual("frey", details.Matches.Single(m => m.QueryWord == "bob").CandidateWord);
                Assert.AreEqual("zuzana", details.Matches.Single(m => m.QueryWord == "kim").CandidateWord);
            }
        }

        // Expected totals assume an exact birthdate: 0.6 for the birthdate plus 0.4 times the name score.
        [TestMethod]
        [DataRow("j", "smith", "john", "smith", 0.946, MatchTier.Possible)]
        [DataRow("j", "smith", "james robert", "smith", 0.900, MatchTier.Possible)]
        [DataRow("c b", "mccaskill", "chendle b draco", "mccaskill", 0.941, MatchTier.Possible)]
        [DataRow("mary j", "smith", "mary jane", "smith", 0.980, MatchTier.Solid)]
        [DataRow("mary", "smith", "mary jane", "smith", 0.955, MatchTier.Solid)]
        [DataRow("mary", "smith", "mary jane ann", "smith", 0.928, MatchTier.Possible)]
        public void NameScorerCountsTheFullWeightOfEveryWordInBothNames(
            string givenA, string familyA, string givenB, string familyB, double expectedTotal, MatchTier expectedTier) {
            SearchParameters p = SearchParameters.CreateDefault();
            foreach (double nameScore in new[] { ScoreNames(givenA, familyA, givenB, familyB, p), ScoreNames(givenB, familyB, givenA, familyA, p) }) {
                double total = p.BirthdateWeight + p.NameWeight * nameScore;
                Assert.AreEqual(expectedTotal, total, 0.0006);
                Assert.AreEqual(expectedTier, total >= p.SolidMatchThreshold ? MatchTier.Solid : MatchTier.Possible);
            }
        }

        [TestMethod]
        [DataRow("mary", "smith", "mary jane", "smith", 0, 1)]
        [DataRow("mary j", "smith", "mary", "smith", 0, 1)]
        [DataRow("mary", "smith", "mary jane ann", "smith", 0, 2)]
        [DataRow("john alan", "smith", "john brian", "smith", 1, 0)]
        [DataRow("john alan", "smith", "john brian lee", "smith", 1, 1)]
        [DataRow("john a", "smith", "john brian", "smith", 1, 0)] // An initial conflicts as much as a full word.
        [DataRow("john a", "smith", "john b", "smith", 1, 0)]
        [DataRow("john a c", "smith", "john brian", "smith", 1, 1)]
        [DataRow("john robert", "smith", "john", "smith miller", 0, 2)]
        [DataRow("john", "smith", "john jr", "smith", 0, 0)]
        [DataRow("mary de", "smith", "mary jr", "smith", 0, 0)] // Low-weight words never conflict.
        public void NameScorerPenalizesMissingWordsSeparatelyFromMismatchedWords(
            string givenA, string familyA, string givenB, string familyB, int expectedConflicts, int expectedMissing) {
            SearchParameters p = SearchParameters.CreateDefault();
            SearchParameters noPenalty = p.Clone();
            noPenalty.UnmatchedWordPenalty = 0.0;
            foreach ((string qg, string qf, string cg, string cf) in new[] { (givenA, familyA, givenB, familyB), (givenB, familyB, givenA, familyA) }) {
                NameComparison result = CompareNames(qg, qf, cg, cf, p);
                Assert.AreEqual(expectedConflicts, result.ConflictCount);
                Assert.AreEqual(expectedConflicts * 0.15, result.MismatchedPenalty, 1e-9);
                double expectedPenalty = expectedMissing * 0.07 / result.Details!.Matches.Count;
                Assert.AreEqual(expectedPenalty, result.UnmatchedPenalty, 1e-9);
                Assert.AreEqual(CompareNames(qg, qf, cg, cf, noPenalty).Score - expectedPenalty, result.Score, 0.0001);
            }
        }

        [TestMethod]
        [DataRow("j d", "smith", "j d", "smith", false)] // A legal given name of "J D" can match itself.
        [DataRow("j d", "smith", "j", "smith", false)]
        [DataRow("j d", "smith", "j david", "smith", true)]
        [DataRow("j d", "smith", "john david", "smith", true)]
        [DataRow("j", "garcia lopez", "juan", "garcia lopez", true)]
        [DataRow("c b d", "mccaskill", "chendle b draco", "mccaskill", true)]
        [DataRow("mary j", "smith", "mary jane", "smith", false)]
        [DataRow("j david", "smith", "john david", "smith", false)]
        [DataRow("mary", "s", "mary", "smith", false)] // Only given names count.
        [DataRow("j", "smith", "jr", "smith", false)] // An initial never matches a generation suffix.
        [DataRow("d", "smith", "de", "smith", false)] // "de" is a low-weight word, not a full name.
        [DataRow("mary", "smith", "mary", "smith", false)]
        public void NameScorerReportsGivenNamesMatchedOnlyByInitials(
            string givenA, string familyA, string givenB, string familyB, bool expected) {
            SearchParameters p = SearchParameters.CreateDefault();
            Assert.AreEqual(expected, CompareNames(givenA, familyA, givenB, familyB, p).GivenNameUnconfirmed);
            Assert.AreEqual(expected, CompareNames(givenB, familyB, givenA, familyA, p).GivenNameUnconfirmed);
        }

        [TestMethod]
        public void InitialsStandingInForAFullGivenNameAreNeverSolid() {
            string dbPath = CreateTempSqliteDb(out SqliteConnection setupConn);
            try {
                var dob = new DateOnly(1988, 6, 15);
                int idJuan, idTypo, idTwoNames;
                using (setupConn) {
                    var db = new PersonNameDatabase(setupConn, DatabaseKind.Sqlite);
                    idJuan = db.AddPerson(dob, "Juan", "Garcia Lopez").PersonId;
                    idTypo = db.AddPerson(dob, "J", "Garcia Lopaz").PersonId;
                    idTwoNames = db.AddPerson(dob, "Juan", "Garcia Lopez").PersonId;
                    db.AddName(idTwoNames, "J", "Garcia Lopaz");
                    db.UpdateFrequencies();
                }

                SearchParameters p = SearchParameters.CreateDefault();
                ScoredSearchResult result = Search(dbPath, new SearchQuery("J", "Garcia Lopez", dob), p);
                ScoredCandidate Of(int personId) => result.Candidates.Single(c => c.Candidate.PersonId == personId);

                Assert.IsTrue(Of(idJuan).CompositeScore > p.SolidMatchThreshold);
                Assert.AreEqual(MatchTier.Possible, Of(idJuan).Tier);
                Assert.AreEqual(MatchTier.Solid, Of(idTypo).Tier);

                // The higher-scoring name can't be Solid, so the person is rated by the other one.
                Assert.IsTrue(Of(idTwoNames).CompositeScore < Of(idJuan).CompositeScore);
                Assert.AreEqual(MatchTier.Solid, Of(idTwoNames).Tier);

                // Solid matches come first even when a Possible match has a higher score.
                Assert.AreEqual(MatchTier.Possible, result.Candidates[^1].Tier);
                Assert.AreEqual((2, 1), (result.SolidCount, result.PossibleCount));
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        [TestMethod]
        public void OnlyAConflictingInitialAndTheFamilyNameAreNotAMatch() {
            // The birthdate is the same, but A can't be Robert.
            SearchParameters p = SearchParameters.CreateDefault();
            double total = p.BirthdateWeight + p.NameWeight * ScoreNames("a", "smith", "robert", "smith", p);
            Assert.IsTrue(total < p.PossibleMatchThreshold, $"Expected no match, got {total:F3}.");
        }

        [TestMethod]
        public void NameScorerDoesNotMakeAnnAndJaneASolidMatch() {
            // Double Metaphone gives "ann" and "jane" a code in common, which once made these two people a solid match.
            SearchParameters p = SearchParameters.CreateDefault();
            double total = p.BirthdateWeight + p.NameWeight * ScoreNames("mary ann", "smith", "mary jane", "smith", p);
            Assert.IsTrue(total < p.SolidMatchThreshold, $"Expected less than a solid match, got {total:F3}.");
        }

        private static double ScoreNames(string queryGiven, string queryFamily, string candidateGiven, string candidateFamily, SearchParameters p) =>
            CompareNames(queryGiven, queryFamily, candidateGiven, candidateFamily, p).Score;

        private static NameComparison CompareNames(string queryGiven, string queryFamily, string candidateGiven, string candidateFamily, SearchParameters p) {
            return NameScorer.Score(Words(queryGiven), Words(queryFamily), Words(candidateGiven), Words(candidateFamily),
                WordSimilarityScorer.CreateDefault(p, null), p, includeWordDetails: true);

            static NameWord[] Words(string names) => [.. names.Split(' ').Select(w => NameWord.Create(w, w is "jr" or "de" ? 0.1 : 1.0))];
        }

        // Opens the database the way the apps do (which checks DatabaseInfo) and runs Stage 1.
        internal static BlockingResult Block(string dbPath, SearchQuery query, SearchParameters parameters) {
            using var database = new SqliteSearchDatabase(dbPath);
            return CandidateBlocker.Block(database, query, parameters);
        }

        // Opens the database the way the apps do and runs a full search returning everything, as SearchVisualizer does.
        internal static ScoredSearchResult Search(string dbPath, SearchQuery query, SearchParameters parameters) {
            using var database = new SqliteSearchDatabase(dbPath);
            return PersonSearcher.Search(database, query, parameters, SearchOutput.Everything);
        }

        internal static string CreateTempSqliteDb(out SqliteConnection openConn) {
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

        internal static void Execute(SqliteConnection conn, string sql) {
            using SqliteCommand cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
