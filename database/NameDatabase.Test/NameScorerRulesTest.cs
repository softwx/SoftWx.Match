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

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for the rules that depend on a whole name: initials in the other field, the order of the words, and
    /// neighboring words that match one joined word.</summary>
    [TestClass]
    public sealed class NameScorerRulesTest {
        private const double Tolerance = 0.0006;

        [TestMethod]
        [DataRow("maria g", "lopez", "maria", "garcia lopez", true)]
        [DataRow("linda k", "jones", "linda", "jones kelly", true)]
        [DataRow("linda k", "jones", "linda jones", "kelly", true)] // Jones is in the wrong field, but it matches.
        [DataRow("smith", "robert a", "robert allen", "smith", true)] // The two fields are swapped.
        [DataRow("michael r", "spencer", "michael", "resto", false)]
        [DataRow("linda k", "jones", "linda", "kelly", false)]
        [DataRow("maria g", "lopez jr", "maria", "garcia jr", false)] // A suffix isn't a family name.
        public void AnInitialMatchesANameInTheOtherFieldOnlyIfAFamilyNameMatches(
            string givenA, string familyA, string givenB, string familyB, bool expected) {
            foreach (NameComparison result in CompareBothWays(givenA, familyA, givenB, familyB)) {
                Assert.AreEqual(expected, result.Details!.Matches.Any(
                    m => m.Method == WordMatchMethod.Initial && m.QueryNameType != m.CandidateNameType));
            }
        }

        [TestMethod]
        public void AnInitialDoesNotHideThatTheFamilyNamesConflict() {
            NameComparison result = Compare("michael r", "spencer", "michael", "resto");
            Assert.AreEqual(1, result.ConflictCount);
            Assert.IsTrue(result.Score < Compare("michael", "spencer", "michael", "resto").Score);
            Assert.AreEqual(MatchTier.NoMatch, TierWithTheSameBirthdate(result));
        }

        [TestMethod]
        public void AnInitialThatLosesItsMatchCanStillMatchAnotherWord() {
            // With this penalty, R first pairs with Resto instead of Robert.
            SearchParameters p = SearchParameters.CreateDefault();
            p.MismatchedPositionPenalty = 0.5;
            NameComparison result = Compare("mary ann r", "spencer", "mary robert", "resto", p);
            Assert.AreEqual("robert", result.Details!.Matches.Single(m => m.QueryWord == "r").CandidateWord);
        }

        [TestMethod]
        [DataRow("john", "adam", "smith")]
        [DataRow("quynh", "adalmar", "van heule")]
        [DataRow("maria", "ana", "garcia lopez")]
        [DataRow("maria elena", "ana", "garcia lopez")]
        [DataRow("maria", "ana", "de la cruz garcia")]
        public void AMatchingMiddleInitialScoresHigherThanAMissingOne(string given, string middle, string family) {
            string withInitial = $"{given} {middle[0]}", withMiddle = $"{given} {middle}";
            double matching = CompareBothWays(withInitial, family, withMiddle, family)[0].Score;
            double initialMissing = CompareBothWays(withInitial, family, given, family)[0].Score;
            double middleMissing = CompareBothWays(withMiddle, family, given, family)[0].Score;
            Assert.IsTrue(matching > initialMissing && initialMissing > middleMissing, $"{matching}, {initialMissing}, {middleMissing}");
        }

        [TestMethod]
        [DataRow("maria garcia", "lopez", "maria", "garcia lopez", "", 0.917)] // the same order, split differently
        [DataRow("maria garcia", "lopez", "maria", "lopez garcia", "lopez", 0.883)]
        [DataRow("maria", "garcia lopez", "maria", "lopez garcia", "garcia lopez", 0.933)]
        [DataRow("maria", "garcia lopez", "maria", "garcia", "", 0.888)]
        [DataRow("maria", "garcia lopez", "maria", "lopez", "", 0.888)] // Garcia is only missing.
        [DataRow("james robert lee", "smith", "james lee", "smith", "", 0.950)]
        [DataRow("james robert lee", "smith", "james lee robert", "smith", "robert lee", 0.950)]
        [DataRow("maria", "de cruz", "maria", "cruz", "", 0.988)]
        [DataRow("smith", "john henry lee", "john lee", "smith", "", 0.706)] // swapped fields, and Henry is missing
        [DataRow("smith", "john henry lee", "john lee henry", "smith", "henry lee", 0.713)]
        public void WordsLoseSimilarityForTheirPositionOnlyIfTheOrderIsDifferent(
            string givenA, string familyA, string givenB, string familyB, string expectedWords, double expectedScore) {
            foreach (NameComparison result in CompareBothWays(givenA, familyA, givenB, familyB)) {
                string[] words = [.. result.Details!.Matches.Where(m => m.UsedPositionPenalty).Select(m => m.QueryWord)];
                CollectionAssert.AreEquivalent(expectedWords.Split(' ', StringSplitOptions.RemoveEmptyEntries), words);
                Assert.AreEqual(expectedScore, result.Score, Tolerance);
            }
        }

        [TestMethod]
        [DataRow("robert jr", "smith", "robert", "smith jr")]
        [DataRow("robert allen", "smith jones jr", "robert allen jr", "smith jones")]
        [DataRow("juan de", "cruz", "juan", "de cruz")]
        public void ALowWeightWordInTheOtherFieldDoesNotPutTheNamesOutOfOrder(
            string givenA, string familyA, string givenB, string familyB) {
            foreach (NameComparison result in CompareBothWays(givenA, familyA, givenB, familyB)) {
                Assert.IsFalse(result.Details!.Matches.Any(m => m.UsedPositionPenalty));
            }
        }

        [TestMethod]
        [DataRow("mary ann", "smith", "maryann", "smith", true)]
        [DataRow("lewis clemens", "lewis", "lewisclemens", "lewis", true)] // The family name is also one of the halves.
        [DataRow("mary ann", "smith", "maryann ann", "smith", false)] // Ann matches better on its own.
        [DataRow("ana", "mondock lopez", "ana", "montaguelopez", false)] // They only sound alike when joined.
        [DataRow("jo ann", "smith", "joanne", "smith", false)] // This needs a link.
        public void NeighborsAreJoinedToMatchTheSameWordOrKey(
            string givenA, string familyA, string givenB, string familyB, bool expected) {
            foreach (NameComparison result in CompareBothWays(givenA, familyA, givenB, familyB)) {
                Assert.AreEqual(expected, result.Details!.Matches.Any(m => m.IsSpacedFused));
            }
        }

        [TestMethod]
        [DataRow("cesar", "dela rosa dela torre", "cesar", "delarosa dela torre", 1)]
        [DataRow("cesar", "dela rosa dela torre", "cesar", "dela rosa delatorre", 1)]
        [DataRow("cesar", "dela rosa dela torre", "cesar", "delarosa delatorre", 2)]
        [DataRow("cesar", "dela rosa dela torre", "cesar", "dela rosa dela torre", 0)]
        [DataRow("mary ann ann", "smith", "maryann ann", "smith", 1)] // Each name has another Ann.
        [DataRow("mary ann", "smith ann", "maryann ann", "smith", 0)] // The other Ann is in a different field.
        public void ARepeatedWordDoesNotKeepNeighborsApart(
            string givenA, string familyA, string givenB, string familyB, int expectedJoined) {
            foreach (NameComparison result in CompareBothWays(givenA, familyA, givenB, familyB)) {
                NameMatchDetails details = result.Details!;
                Assert.AreEqual(expectedJoined, details.Matches.Count(m => m.IsSpacedFused));
                if (expectedJoined == 0) continue;
                Assert.AreEqual(0, result.ConflictCount);
                Assert.AreEqual(0, details.UnmatchedQueryWords.Count + details.UnmatchedCandidateWords.Count);
            }
        }

        [TestMethod]
        [DataRow("maria", "dela cruz dela cruz", "maria", "delacruz dela cruz")]
        [DataRow("maria", "dela cruz dela cruz", "maria", "dela cruz delacruz")]
        [DataRow("abdul aziz", "ibn abdul aziz", "abdulaziz", "ibn abdul aziz")] // The son and the father have the same name.
        [DataRow("abdul aziz", "ibn abdul aziz", "abdul aziz", "ibn abdulaziz")]
        public void AJoinedWordJoinsOnlyThePairThatFitsItBest(string givenA, string familyA, string givenB, string familyB) {
            foreach (NameComparison result in CompareBothWays(givenA, familyA, givenB, familyB)) {
                NameMatchDetails details = result.Details!;
                Assert.AreEqual(1, details.Matches.Count(m => m.IsSpacedFused));
                Assert.AreEqual(0, details.UnmatchedQueryWords.Count + details.UnmatchedCandidateWords.Count);
                Assert.IsFalse(details.Matches.Any(m => m.UsedPositionPenalty || m.QueryNameType != m.CandidateNameType));
                Assert.IsTrue(result.Score > 0.97, $"{result.Score}");
            }
        }

        [TestMethod]
        public void EachMissingSpaceLowersTheScoreALittle() {
            double same = Compare("cesar miguel", "dela rosa dela torre", "cesar miguel", "dela rosa dela torre").Score;
            double oneMissing = Compare("cesar miguel", "dela rosa dela torre", "cesar miguel", "delarosa dela torre").Score;
            double twoMissing = Compare("cesar miguel", "dela rosa dela torre", "cesar miguel", "delarosa delatorre").Score;
            Assert.IsTrue(same > oneMissing && oneMissing > twoMissing, $"{same}, {oneMissing}, {twoMissing}");
            Assert.AreEqual(0.975, twoMissing, Tolerance);
        }

        [TestMethod]
        [DataRow("jo ann", "joanne", SearchParameters.GroupReasonSpelling, 0.95, WordMatchMethod.NameGroup)]
        [DataRow("anna marie", "annemarie", SearchParameters.GroupReasonNickname, 0.60, WordMatchMethod.Amphone)] // The sound scores higher than the link.
        public void NeighborsAreJoinedToMatchAWordInTheSameNameGroup(
            string spaced, string joined, string reason, double similarity, WordMatchMethod expected) {
            SearchParameters p = SearchParameters.CreateDefault();
            string spacedKey = Key(spaced.Replace(" ", "")), joinedKey = Key(joined);
            Assert.AreNotEqual(spacedKey, joinedKey, "The test needs these to have different keys.");

            // The links are given only from the search's key to the stored one, as the database returns them.
            Check(Compare(spaced, "smith", joined, "smith", p, ((spacedKey, joinedKey), new GroupLink(similarity, reason))));
            Check(Compare(joined, "smith", spaced, "smith", p, ((joinedKey, spacedKey), new GroupLink(similarity, reason))));

            void Check(NameComparison result) {
                WordAlignmentDetail match = result.Details!.Matches.Single(m => m.IsSpacedFused);
                Assert.AreEqual(expected, match.Method);
                Assert.AreEqual(0, result.ConflictCount);
            }
        }

        [TestMethod]
        public void SearchesFindPeopleByTheNameGroupOfAJoinedName() {
            var dob = new DateOnly(1970, 5, 14);
            string dbPath = PersonSearchTest.CreateTempSqliteDb(out SqliteConnection connection);
            try {
                int idJoanne, idNearMiss;
                using (connection) {
                    PersonSearchTest.Execute(connection, """
                        INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
                        VALUES ('joan', 'joane', 0.95, 'Spelling', '2026-01-01')
                        """);
                    var names = new PersonNameDatabase(connection, DatabaseKind.Sqlite);
                    idJoanne = names.AddPerson(dob, "Joanne", "Smith").PersonId;
                    idNearMiss = names.AddPerson(dob.AddDays(1), "Joanne", "Miller").PersonId;
                    names.UpdateFrequencies();
                }
                Assert.AreEqual(("joan", "joane"), (Key("joann"), Key("joanne")), "The test needs these keys for its link.");

                SearchParameters p = SearchParameters.CreateDefault();
                p.RareWordMaxFrequency = 0; // Every word is rare in this small database.
                CollectionAssert.AreEqual(new[] { idJoanne }, FoundBy(new SearchQuery("Jo Ann", "Smith", null)));
                CollectionAssert.AreEquivalent(new[] { idJoanne, idNearMiss }, FoundBy(new SearchQuery("Jo Ann", "Taylor", dob)));

                ScoredCandidate best = PersonSearchTest.Search(dbPath, new SearchQuery("Jo Ann", "Smith", dob), p).Candidates[0];
                Assert.AreEqual((idJoanne, MatchTier.Solid), (best.Candidate.PersonId, best.Tier));

                p.UseSpellingGroupings = false;
                Assert.AreEqual(0, FoundBy(new SearchQuery("Jo Ann", "Smith", null)).Length);

                int[] FoundBy(SearchQuery query) =>
                    [.. PersonSearchTest.Block(dbPath, query, p).Candidates.Select(c => c.PersonId)];
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }

        private static string Key(string word) => PersonNameDatabase.SimplifiedKey(word);

        private static MatchTier TierWithTheSameBirthdate(NameComparison name) =>
            CandidateScorer.CombineScores(1.0, name.Score, SearchParameters.CreateDefault()).Tier;

        // Checks that the score is the same whichever name is searched for.
        private static NameComparison[] CompareBothWays(string givenA, string familyA, string givenB, string familyB) {
            NameComparison forward = Compare(givenA, familyA, givenB, familyB);
            NameComparison reverse = Compare(givenB, familyB, givenA, familyA);
            Assert.AreEqual(forward.Score, reverse.Score, 1e-9);
            return [forward, reverse];
        }

        private static NameComparison Compare(
            string queryGiven,
            string queryFamily,
            string candidateGiven,
            string candidateFamily,
            SearchParameters? parameters = null,
            params ((string QuerySimplified, string CandidateSimplified) Keys, GroupLink Link)[] links) {
            SearchParameters p = parameters ?? SearchParameters.CreateDefault();
            Dictionary<(string, string), GroupLink> groupLinks = links.ToDictionary(link => link.Keys, link => link.Link);
            return NameScorer.Score(Words(queryGiven), Words(queryFamily), Words(candidateGiven), Words(candidateFamily),
                WordSimilarityScorer.CreateDefault(p, groupLinks), p, includeWordDetails: true);

            static NameWord[] Words(string names) => [.. names.Split(' ').Select(w => NameWord.Create(w, w switch { "jr" or "de" => 0.1, "van" or "la" => 0.5, _ => 1.0 }))];
        }
    }
}
