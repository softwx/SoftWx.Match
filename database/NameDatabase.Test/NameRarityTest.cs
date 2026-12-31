// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SoftWx.Match.PersonSearch;
using SoftWx.Match.PersonSearch.Sqlite;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests that matches on rare names score a little higher, and matches on common names a little lower.</summary>
    [TestClass]
    public sealed class NameRarityTest {
        private const int People = 500_000;
        private const double Rounding = 1e-9;

        // How many of the 500,000 people have each word. Words that aren't listed aren't stored.
        private static readonly Dictionary<string, int> Frequencies = new() {
            ["john"] = 5_700, ["smith"] = 6_579, ["miller"] = 2_439, ["shanikqua"] = 2, ["shanikwa"] = 2, ["neutral"] = 1_000,
            ["marie"] = 7_900, ["gregory"] = 1_500, ["walton"] = 210, ["mariegregory"] = 1,
            ["dyke"] = 10, ["vandyke"] = 100, ["berg"] = 400, ["vanberg"] = 20
        };

        [TestMethod]
        [DataRow("john", "smith", "john albert", "smith", 0.955, 0.944, MatchTier.Possible)]
        [DataRow("shanikqua", "pinklewaite", "shanikqua marie", "pinklewaite", 0.955, 0.978, MatchTier.Solid)]
        [DataRow("shanikwa", "pinklewaite", "shanikqua", "pinklewaite", 0.946, 0.973, MatchTier.Solid)]
        [DataRow("shanikwa", "pinklewaite", "shanikqua marie", "pinklewaite", 0.905, 0.940, MatchTier.Possible)]
        [DataRow("jackwalen", "miller", "jackwalen marie", "miller", 0.955, 0.974, MatchTier.Solid)]
        public void RareNamesRaiseTheCombinedScoreAndCommonNamesLowerIt(
            string queryGiven, string queryFamily, string candidateGiven, string candidateFamily,
            double before, double after, MatchTier tier) {
            SearchParameters p = SearchParameters.CreateDefault();
            NameComparison plain = Compare(queryGiven, queryFamily, candidateGiven, candidateFamily, p, null);
            NameComparison adjusted = Compare(queryGiven, queryFamily, candidateGiven, candidateFamily, p);
            Assert.AreEqual(0.0, plain.RarityAdjustment);
            Assert.AreEqual(plain.Score, adjusted.Score, "Rarity changes the combined score, not the name score.");

            Assert.AreEqual(before, CandidateScorer.CombineScores(1.0, plain.Score, p, plain.RarityAdjustment).Score, 0.0005);
            (double score, MatchTier actualTier) = CandidateScorer.CombineScores(1.0, adjusted.Score, p, adjusted.RarityAdjustment);
            Assert.AreEqual(after, score, 0.0005);
            Assert.AreEqual(tier, actualTier);
        }

        [TestMethod]
        public void PerfectMatchesStayPerfectButPerfectNamesAreStillAdjusted() {
            SearchParameters p = SearchParameters.CreateDefault();
            NameComparison john = Compare("john", "smith", "john", "smith", p);
            NameComparison shanikqua = Compare("shanikqua", "pinklewaite", "shanikqua", "pinklewaite", p);
            Assert.AreEqual((1.0, 1.0), (john.Score, shanikqua.Score));
            Assert.IsTrue(john.RarityAdjustment < 0.0 && shanikqua.RarityAdjustment > 0.0);

            // With a birthdate and without one.
            Assert.AreEqual(1.0, CandidateScorer.CombineScores(1.0, john.Score, p, john.RarityAdjustment).Score);
            Assert.AreEqual(1.0, CandidateScorer.CombineScores(null, john.Score, p, john.RarityAdjustment).Score);
            Assert.AreEqual(1.0, CandidateScorer.CombineScores(1.0, shanikqua.Score, p, shanikqua.RarityAdjustment).Score);

            // The birthdate is a little off, so the match isn't perfect.
            Assert.AreEqual(0.88 + john.RarityAdjustment, CandidateScorer.CombineScores(0.8, 1.0, p, john.RarityAdjustment).Score, Rounding);
            Assert.AreEqual(0.88 + shanikqua.RarityAdjustment, CandidateScorer.CombineScores(0.8, 1.0, p, shanikqua.RarityAdjustment).Score, Rounding);

            // A boost closes at most half of the gap to 1, so only a perfect match scores 1.
            Assert.AreEqual(0.995, CandidateScorer.CombineScores(null, 0.99, p, 0.05).Score, Rounding);
            Assert.AreEqual(0.95, CandidateScorer.CombineScores(null, 0.90, p, 0.05).Score, Rounding);
            Assert.AreEqual(0.93, CandidateScorer.CombineScores(null, 0.90, p, 0.03).Score, Rounding);

            // Only the boost is limited that way, and the score never goes below 0.
            Assert.AreEqual(0.94, CandidateScorer.CombineScores(null, 0.99, p, -0.05).Score, Rounding);
            Assert.AreEqual(0.0, CandidateScorer.CombineScores(null, 0.01, p, -0.05).Score);
        }

        [TestMethod]
        public void EachPairCountsByItsMoreCommonWordAndItsSimilarity() {
            SearchParameters p = SearchParameters.CreateDefault();
            // The name is 0.4 of the score, and each tenfold step from 1 person in 500 is worth 0.0175 of that.
            const double tenfold = 0.4 * 0.0175;

            NameMatchDetails exact = Compare("neutral", "smith", "neutral", "smith", p).Details!;
            Assert.AreEqual(0.0, exact.Matches[0].RarityAdjustment);
            Assert.AreEqual(tenfold * Math.Log10(1_000.0 / 6_579), exact.Matches[1].RarityAdjustment, Rounding);

            // A word that isn't stored counts as one person.
            Assert.AreEqual(tenfold * 3, Compare("neutral", "zyzzwick", "neutral", "zyzzwick", p).RarityAdjustment, Rounding);

            // The misspelling is rare, but the word it matched is common.
            NameComparison typo = Compare("neutral", "smithe", "neutral", "smith", p);
            WordAlignmentDetail pair = typo.Details!.Matches[1];
            Assert.IsTrue(pair.AlignedSimilarity is > 0.5 and < 1.0);
            Assert.AreEqual(tenfold * Math.Log10(1_000.0 / 6_579) * pair.AlignedSimilarity, typo.RarityAdjustment, Rounding);
            Assert.AreEqual(typo.RarityAdjustment, Compare("neutral", "smith", "neutral", "smithe", p).RarityAdjustment);

            // Words in a different field or position lower the name score, but the names are just as rare.
            NameComparison inPlace = Compare("shanikqua smith", "miller", "shanikqua smith", "miller", p);
            foreach ((string given, string family) in new[] { ("miller", "shanikqua smith"), ("smith shanikqua", "miller"), ("shanikqua", "miller smith") }) {
                NameComparison moved = Compare("shanikqua smith", "miller", given, family, p);
                Assert.AreEqual(3, moved.Details!.Matches.Count);
                Assert.IsTrue(moved.Score < inPlace.Score);
                Assert.AreEqual(inPlace.RarityAdjustment, moved.RarityAdjustment, Rounding);
            }

            // A smaller name weight makes the adjustment smaller too.
            p.BirthdateWeight = 0.8;
            Assert.AreEqual(tenfold / 2 * 3, Compare("neutral", "zyzzwick", "neutral", "zyzzwick", p).RarityAdjustment, Rounding);
        }

        [TestMethod]
        public void UnmatchedWordsInitialsAndLowWeightWordsDontCount() {
            SearchParameters p = SearchParameters.CreateDefault();
            // Marie and Denise conflict, and so do John and Robert, but the words that match still count.
            NameComparison conflict = Compare("shanikqua marie", "pinklewaite", "shanikqua denise", "pinklewaite", p);
            Assert.IsTrue(conflict.ConflictCount > 0);
            Assert.AreEqual(Compare("shanikqua", "pinklewaite", "shanikqua", "pinklewaite", p).RarityAdjustment, conflict.RarityAdjustment);
            Assert.AreEqual(Compare("neutral", "smith", "neutral", "smith", p).RarityAdjustment,
                Compare("john", "smith", "robert", "smith", p).RarityAdjustment, Rounding);
            Assert.AreEqual(0.0, Compare("shanikqua", "pinklewaite", "john", "smith", p).RarityAdjustment);

            double pinklewaite = Compare("neutral", "pinklewaite", "neutral", "pinklewaite", p).RarityAdjustment;
            Assert.IsTrue(pinklewaite > 0.0);
            Assert.AreEqual(pinklewaite, Compare("s", "pinklewaite", "shanikqua", "pinklewaite", p).RarityAdjustment, Rounding);
            Assert.AreEqual(pinklewaite, Compare("neutral", "pinklewaite jr", "neutral", "pinklewaite jr", p).RarityAdjustment, Rounding);
        }

        [TestMethod]
        public void JoinedWordsAreAsRareAsTheTwoWordsTheyAreMadeOf() {
            SearchParameters p = SearchParameters.CreateDefault();
            const double tenfold = 0.4 * 0.0175;

            // Only one person has "mariegregory", but Marie and Gregory are both common.
            NameComparison spaced = Compare("marie gregory", "walton", "marie gregory", "walton", p);
            NameComparison joined = Compare("marie gregory", "walton", "mariegregory", "walton", p);
            WordAlignmentDetail pair = joined.Details!.Matches[0];
            Assert.IsTrue(pair.IsSpacedFused);
            Assert.AreEqual(
                tenfold * (Math.Log10(1_000.0 / 7_900) + Math.Log10(1_000.0 / 1_500)) * pair.BaseSimilarity, pair.RarityAdjustment, Rounding);
            Assert.AreEqual(joined.RarityAdjustment, Compare("mariegregory", "walton", "marie gregory", "walton", p).RarityAdjustment);

            // With a near-miss birthdate, the person whose name is written the same way comes first.
            double spacedScore = CandidateScorer.CombineScores(0.85, spaced.Score, p, spaced.RarityAdjustment).Score;
            double joinedScore = CandidateScorer.CombineScores(0.85, joined.Score, p, joined.RarityAdjustment).Score;
            Assert.IsTrue(joinedScore < spacedScore, $"{joinedScore} should be below {spacedScore}.");

            // Low-weight words such as "van" don't count, and the more common way to write the name decides.
            AssertFamilyRarity("van dyke", "vandyke", 100);
            AssertFamilyRarity("van berg", "vanberg", 400);

            void AssertFamilyRarity(string spacedFamily, string joinedFamily, int frequency) {
                NameComparison result = Compare("neutral", spacedFamily, "neutral", joinedFamily, p);
                WordAlignmentDetail family = result.Details!.Matches[1];
                Assert.IsTrue(family.IsSpacedFused);
                Assert.AreEqual(tenfold * Math.Log10(1_000.0 / frequency) * family.BaseSimilarity, family.RarityAdjustment, Rounding);
            }
        }

        [TestMethod]
        public void NamesWithManyWordsReachALimit() {
            SearchParameters p = SearchParameters.CreateDefault();
            string rare = "abelone brixtan corvane delphor ermintru fandrel";
            string common = string.Join(' ', Enumerable.Repeat("smith", 10));
            Assert.AreEqual(0.05, Compare(rare, "grimwald", rare, "grimwald", p).RarityAdjustment);
            Assert.AreEqual(-0.05, Compare(common, "smith", common, "smith", p).RarityAdjustment);
        }

        [TestMethod]
        public void SmallDatabasesAreNotAdjusted() {
            SearchParameters p = SearchParameters.CreateDefault();
            Assert.IsNull(NameRarity.Create(99_999, p));
            Assert.IsNotNull(NameRarity.Create(100_000, p));

            p.MinPeopleForRarity = 0;
            Assert.AreEqual(0, p.Validate().Count);
            Assert.IsNotNull(NameRarity.Create(1, p));
            Assert.IsNull(NameRarity.Create(0, p));

            p.MinPeopleForRarity = int.MaxValue;
            Assert.IsNull(NameRarity.Create(People, p));

            p.MinPeopleForRarity = -1;
            Assert.AreEqual(1, p.Validate().Count);
        }

        [TestMethod]
        public void SearchAdjustsScoresByTheFrequenciesInTheDatabase() {
            string dbPath = Path.Combine(Path.GetTempPath(), $"SoftWxRarityTest{Guid.NewGuid():N}.db");
            try {
                var dob = new DateOnly(1984, 9, 3);
                int idJohn, idJohnAlbert, idShanikqua, idTwoNames;
                using (var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False")) {
                    connection.Open();
                    Script.Run(connection, Script.Read(Path.Combine("sqlite", "schema.sql")));
                    Script.Run(connection, Script.Read("lowweightwords.sql"));
                    var db = new PersonNameDatabase(connection, DatabaseKind.Sqlite);
                    idJohn = db.AddPerson(dob, "John", "Smith").PersonId;
                    idJohnAlbert = db.AddPerson(dob, "John Albert", "Smith").PersonId;
                    idShanikqua = db.AddPerson(dob, "Shanikqua Marie", "Pinklewaite").PersonId;
                    idTwoNames = db.AddPerson(dob, "Neutral", "Lopez").PersonId;
                    db.AddName(idTwoNames, "Neutral", "Lopezz");
                    db.UpdateFrequencies();
                    // Nameless people bring the database to 100,000, and the common words get counts to suit it.
                    Script.Run(connection, """
                        INSERT INTO Person (Birthdate)
                        WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000 - 4)
                        SELECT NULL FROM n;
                        UPDATE NameWord SET Frequency = 1200 WHERE Word IN ('john', 'smith', 'lopez');
                        UPDATE NameWord SET Frequency = 200 WHERE Word = 'neutral';
                        """);
                }

                SearchParameters p = SearchParameters.CreateDefault();
                using var database = new SqliteSearchDatabase(dbPath);
                Assert.AreEqual(100_000, database.CountPeople());
                using (var counted = new SqliteSearchDatabase(dbPath, 12)) {
                    Assert.AreEqual(12, counted.CountPeople(), "A count that was already known isn't repeated.");
                }

                ScoredSearchResult johns = Search("John", "Smith", p);
                Assert.AreEqual(1.0, Of(johns, idJohn).CompositeScore);
                Assert.AreEqual(0.0, Of(johns, idJohn).RarityAdjustment);
                Assert.AreEqual(MatchTier.Possible, Of(johns, idJohnAlbert).Tier);
                Assert.IsTrue(Of(johns, idJohnAlbert).RarityAdjustment < 0.0);

                ScoredCandidate shanikqua = Of(Search("Shanikqua", "Pinklewaite", p), idShanikqua);
                Assert.IsTrue(shanikqua.RarityAdjustment > 0.0);
                double boost = shanikqua.BestNameComparison!.RarityAdjustment;
                Assert.AreEqual(boost, shanikqua.BestNameComparison.Details!.Matches.Sum(m => m.RarityAdjustment), Rounding);
                Assert.IsTrue(shanikqua.RarityAdjustment < boost, "The boost is limited, because the score is already close to 1.");
                Assert.AreEqual(1.0 - shanikqua.CompositeScore, shanikqua.RarityAdjustment, Rounding);

                // Both names match equally well, but the second is rarer, so the person is scored by it.
                ScoredCandidate twoNames = Of(Search("Neutral", "Lopes", p), idTwoNames);
                Assert.AreEqual("Lopezz", twoNames.BestName!.FamilyNames);
                Assert.IsTrue(twoNames.RarityAdjustment > 0.0);

                // With one person too few, nothing changes.
                p.MinPeopleForRarity = 100_001;
                Assert.AreEqual(MatchTier.Solid, Of(Search("John", "Smith", p), idJohnAlbert).Tier);
                Assert.IsTrue(Search("Shanikqua", "Pinklewaite", p).Candidates.All(c => c.RarityAdjustment == 0.0));
                Assert.AreEqual("Lopez", Of(Search("Neutral", "Lopes", p), idTwoNames).BestName!.FamilyNames);

                ScoredSearchResult Search(string given, string family, SearchParameters parameters) =>
                    PersonSearcher.Search(database, new SearchQuery(given, family, dob), parameters, SearchOutput.Everything);
                static ScoredCandidate Of(ScoredSearchResult result, int personId) =>
                    result.Candidates.Single(c => c.Candidate.PersonId == personId);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        private static NameComparison Compare(
            string queryGiven, string queryFamily, string candidateGiven, string candidateFamily, SearchParameters p) =>
            Compare(queryGiven, queryFamily, candidateGiven, candidateFamily, p, NameRarity.Create(People, p));

        private static NameComparison Compare(
            string queryGiven, string queryFamily, string candidateGiven, string candidateFamily, SearchParameters p, NameRarity? rarity) {
            return NameScorer.Score(Words(queryGiven), Words(queryFamily), Words(candidateGiven), Words(candidateFamily),
                WordSimilarityScorer.CreateDefault(p, null), p, rarity: rarity, includeWordDetails: true);

            static NameWord[] Words(string names) => [.. names.Split(' ').Select(w =>
                NameWord.Create(w, w is "jr" or "van" ? 0.1 : 1.0) with { Frequency = Frequencies.GetValueOrDefault(w) })];
        }
    }
}
