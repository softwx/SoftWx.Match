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
using SoftWx.Match.PersonSearch;
using SoftWx.Match.PersonSearch.Sqlite;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for what short words, sound-alikes, and generation suffixes can match, both when finding candidates and
    /// when scoring them.</summary>
    [TestClass]
    public sealed class WordMatchingRulesTest {
        private const string Reviewed = "2026-01-01";

        [TestMethod]
        // Two letters: name groups and spelling only.
        [DataRow("li", "ly", WordMatchMethod.None)]
        [DataRow("vu", "vo", WordMatchMethod.None)]
        [DataRow("an", "ann", WordMatchMethod.Damerau)]
        [DataRow("lu", "lou", WordMatchMethod.Damerau)]
        [DataRow("ed", "edward", WordMatchMethod.NameGroup)]
        [DataRow("wm", "william", WordMatchMethod.NameGroup)]
        // Three letters: the same simplified key too, but not sound.
        [DataRow("jon", "john", WordMatchMethod.SimplifiedName)]
        [DataRow("lyn", "lynn", WordMatchMethod.SimplifiedName)]
        [DataRow("ray", "rae", WordMatchMethod.SimplifiedName)]
        [DataRow("mia", "mya", WordMatchMethod.SimplifiedName)]
        [DataRow("lee", "liu", WordMatchMethod.None)]
        [DataRow("sue", "zoe", WordMatchMethod.None)]
        [DataRow("lee", "leigh", WordMatchMethod.None)]
        [DataRow("dan", "tan", WordMatchMethod.Damerau)]
        [DataRow("joe", "joy", WordMatchMethod.Damerau)]
        // Four or more letters: sound too, unless they are spelled very differently.
        [DataRow("stephen", "steven", WordMatchMethod.Amphone)]
        [DataRow("john", "joann", WordMatchMethod.Amphone)]
        [DataRow("dean", "diane", WordMatchMethod.Amphone)]
        [DataRow("dawn", "tony", WordMatchMethod.None)]
        [DataRow("dean", "tina", WordMatchMethod.None)]
        // Generation suffixes: only the same one.
        [DataRow("ii", "ii", WordMatchMethod.Exact)]
        [DataRow("ii", "iii", WordMatchMethod.None)]
        [DataRow("iii", "iv", WordMatchMethod.None)]
        [DataRow("jr", "sr", WordMatchMethod.None)]
        [DataRow("yi", "ii", WordMatchMethod.None)]
        // Initials.
        [DataRow("j", "j", WordMatchMethod.Exact)]
        [DataRow("j", "john", WordMatchMethod.Initial)]
        [DataRow("j", "jr", WordMatchMethod.None)]
        [DataRow("s", "sr", WordMatchMethod.None)]
        [DataRow("i", "yi", WordMatchMethod.None)]
        [DataRow("i", "ii", WordMatchMethod.None)]
        public void TheShorterWordLimitsHowTwoWordsMatch(string first, string second, WordMatchMethod expected) {
            var links = new Dictionary<(string, string), GroupLink>();
            foreach ((string a, string b) in new[] { ("ed", "edward"), ("wm", "william") }) {
                links[(Key(a), Key(b))] = links[(Key(b), Key(a))] = new GroupLink(0.90, SearchParameters.GroupReasonNickname);
            }
            var scorer = WordSimilarityScorer.CreateDefault(SearchParameters.CreateDefault(), links);
            WordPairScore score = scorer.Score(NameWord.Create(first), NameWord.Create(second));
            Assert.AreEqual(expected, score.Method);
            Assert.AreEqual(score, scorer.Score(NameWord.Create(second), NameWord.Create(first)));
        }

        [TestMethod]
        [DataRow("allen", "allan", 1, 5)]
        [DataRow("allen", "alan", 2, 5)]
        [DataRow("jon", "john", 1, 4)]
        [DataRow("ray", "rae", 1, 3)]
        [DataRow("mcgee", "maggie", 3, 6)]
        [DataRow("cruz", "kraus", 3, 5)]
        [DataRow("casey", "kacie", 4, 5)]
        [DataRow("christina", "krystyna", 4, 9)]
        public void SimplifiedNamesLoseTheirSquaredEditRatioDividedByTheLongerLength(
            string first, string second, int edits, int longerLength) {
            SearchParameters p = SearchParameters.CreateDefault();
            WordPairScore score = WordSimilarityScorer.CreateDefault(p, null).Score(NameWord.Create(first), NameWord.Create(second));
            double editRatio = (double)edits / longerLength;
            Assert.AreEqual(WordMatchMethod.SimplifiedName, score.Method);
            Assert.AreEqual(1.0 - (editRatio * editRatio / longerLength) - p.SimplifiedNamePenalty, score.Similarity, 1e-9);
        }

        [TestMethod]
        public void SimplifiedNamesCountForMoreWhenTheyAreCloserOrLonger() {
            var scorer = WordSimilarityScorer.CreateDefault(SearchParameters.CreateDefault(), null);
            double Similarity(string first, string second) {
                WordPairScore score = scorer.Score(NameWord.Create(first), NameWord.Create(second));
                Assert.AreEqual(WordMatchMethod.SimplifiedName, score.Method, $"{first}/{second}");
                return score.Similarity;
            }

            // Closer spellings of one name rank higher.
            Assert.IsTrue(Similarity("casey", "kasey") > Similarity("casey", "cassie"));
            Assert.IsTrue(Similarity("casey", "cassie") > Similarity("casey", "kacie"));

            // A third of the letters differ in both pairs, but the longer pair keeps more.
            Assert.IsTrue(Similarity("maggie", "magee") > Similarity("kay", "kai"));
        }

        [TestMethod]
        [DataRow("steven", "stephen", 0.98, 2, 7)]
        [DataRow("catherine", "kathryn", 1.0, 4, 9)]
        [DataRow("lee", "leigh", 0.95, 3, 5)]
        public void SpellingLinksLoseTheSameShareAsSimplifiedNames(string first, string second, double link, int edits, int longerLength) {
            SearchParameters p = SearchParameters.CreateDefault();
            WordPairScore score = ScorerWithLink(p, first, second, link, SearchParameters.GroupReasonSpelling)
                .Score(NameWord.Create(first), NameWord.Create(second));
            double editRatio = (double)edits / longerLength;
            Assert.AreEqual(WordMatchMethod.NameGroup, score.Method);
            Assert.AreEqual(link * (1.0 - (editRatio * editRatio / longerLength)) - p.NameGroupPenalty, score.Similarity, 1e-9);
        }

        [TestMethod]
        [DataRow("bill", "william", SearchParameters.GroupReasonNickname)]
        [DataRow("guillermo", "william", SearchParameters.GroupReasonCultural)]
        [DataRow("wm", "william", SearchParameters.GroupReasonAbbreviation)]
        public void OtherLinksDoNotDependOnSpelling(string first, string second, string reason) {
            SearchParameters p = SearchParameters.CreateDefault();
            WordPairScore score = ScorerWithLink(p, first, second, 0.90, reason).Score(NameWord.Create(first), NameWord.Create(second));
            Assert.AreEqual(new WordPairScore(0.81, WordMatchMethod.NameGroup, reason), score);
        }

        [TestMethod]
        public void ALinkedSpellingDoesNotBeatACloserOneWithTheSameKey() {
            var scorer = ScorerWithLink(SearchParameters.CreateDefault(), "lin", "lynne", 1.0, SearchParameters.GroupReasonSpelling);
            WordPairScore sameKey = scorer.Score(NameWord.Create("lin"), NameWord.Create("lynn"));
            WordPairScore linked = scorer.Score(NameWord.Create("lin"), NameWord.Create("lynne"));
            Assert.AreEqual((WordMatchMethod.SimplifiedName, WordMatchMethod.NameGroup), (sameKey.Method, linked.Method));
            Assert.IsTrue(sameKey.Similarity > linked.Similarity);
        }

        [TestMethod]
        public void MemberToMemberLinksDependOnSpellingOnlyIfBothAreSpellingLinks() {
            WithDatabase(names => {
                names.AddPerson(null, "Nacole", "Miller");
                names.AddPerson(null, "Nikki", "Miller");
            }, dbPath => {
                SearchParameters p = SearchParameters.CreateDefault();
                var similarities = PersonSearchTest.Search(dbPath, new SearchQuery("Necole", "Miller", null), p).Candidates.ToDictionary(
                    c => c.BestName!.GivenNames,
                    c => c.BestNameComparison!.Details!.Matches.Single(m => m.Method == WordMatchMethod.NameGroup).BaseSimilarity);
                double editRatio = 1.0 / 6.0; // necole and nacole
                Assert.AreEqual(0.98 * 0.96 * (1.0 - (editRatio * editRatio / 6.0)) - p.NameGroupPenalty, similarities["Nacole"], 1e-9);
                Assert.AreEqual(0.98 * 0.90 - p.NameGroupPenalty, similarities["Nikki"], 1e-9);
            }, setupSql: $"""
                INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed) VALUES
                    ('{Key("nicole")}', '{Key("necole")}', 0.98, 'Spelling', '{Reviewed}'),
                    ('{Key("nicole")}', '{Key("nacole")}', 0.96, 'Spelling', '{Reviewed}'),
                    ('{Key("nicole")}', '{Key("nikki")}', 0.90, 'Nickname', '{Reviewed}');
                """);
        }

        [TestMethod]
        [DataRow("robert", "roberta", 1, 7)]
        [DataRow("andrew", "andrea", 1, 6)]
        [DataRow("paul", "paula", 1, 5)]
        [DataRow("michelle", "mitchell", 2, 8)]
        [DataRow("brian", "brianna", 2, 7)]
        [DataRow("allen", "aileen", 2, 6)]
        [DataRow("john", "joann", 2, 5)]
        public void AmphoneMatchesLoseTheirSquaredEditRatioAndStillBeatDamerau(
            string first, string second, int edits, int longerLength) {
            SearchParameters p = SearchParameters.CreateDefault();
            WordPairScore score = WordSimilarityScorer.CreateDefault(p, null).Score(NameWord.Create(first), NameWord.Create(second));
            double editRatio = (double)edits / longerLength;
            Assert.AreEqual(WordMatchMethod.Amphone, score.Method);
            Assert.AreEqual(1.0 - (editRatio * editRatio) - p.AmphonePenalty, score.Similarity, 1e-9);
            Assert.IsTrue(score.Similarity > 1.0 - editRatio - p.DamerauPenalty);
        }

        [TestMethod]
        [DataRow(double.NaN)]
        [DataRow(-0.1)]
        [DataRow(5.0)]
        public void ScoringWordsDirectlyRejectsSettingsOutOfRange(double minimum) {
            SearchParameters p = SearchParameters.CreateDefault();
            p.MinWordMatchSimilarity = minimum;
            Assert.ThrowsExactly<ArgumentException>(() => WordSimilarityScorer.CreateDefault(p, null));
        }

        [TestMethod]
        public void InitialToNameSimilarityAppliesOnlyToAnInitialAndAFullWord() {
            SearchParameters p = SearchParameters.CreateDefault();
            p.InitialToNameSimilarity = 0.65;
            var scorer = WordSimilarityScorer.CreateDefault(p, null);
            Assert.AreEqual(0.65, scorer.Score(NameWord.Create("j"), NameWord.Create("john")).Similarity);
            Assert.AreEqual(1.0, scorer.Score(NameWord.Create("j"), NameWord.Create("j")).Similarity);
            Assert.AreEqual(WordMatchMethod.SimplifiedName, scorer.Score(NameWord.Create("jon"), NameWord.Create("john")).Method);

            p.InitialToNameSimilarity = p.MinWordMatchSimilarity - 0.01;
            scorer = WordSimilarityScorer.CreateDefault(p, null);
            Assert.AreEqual(WordPairScore.None, scorer.Score(NameWord.Create("j"), NameWord.Create("john")));
            Assert.AreEqual(1.0, scorer.Score(NameWord.Create("j"), NameWord.Create("j")).Similarity);
        }

        [TestMethod]
        [DataRow("Stephen", "Steven", 0.6984)]
        [DataRow("John", "Joann", 0.62)]
        [DataRow("Dean", "Tina", 0.2175)]
        public void WordsThatSoundAlikeFindPeopleOnlyIfTheyMatchWhenScored(string given, string storedGiven, double similarity) {
            WithDatabase(names => {
                names.AddPerson(new DateOnly(1990, 4, 12), storedGiven, "Miller");
            }, dbPath => {
                SearchParameters p = TwoWordsNeeded();
                foreach (double minimum in new[] { 0.21, 0.22, 0.50, 0.61, 0.63, 0.69, 0.70 }) {
                    p.MinWordMatchSimilarity = minimum;
                    WordPairScore score = WordSimilarityScorer.CreateDefault(p, null).Score(
                        NameWord.Create(given.ToLowerInvariant()), NameWord.Create(storedGiven.ToLowerInvariant()));
                    int expected = similarity >= minimum ? 1 : 0;
                    Assert.AreEqual(expected == 1 ? WordMatchMethod.Amphone : WordMatchMethod.None, score.Method, $"scoring with {minimum}");
                    Assert.AreEqual(expected, Found(new SearchQuery(given, "Miller", null)), $"by name with {minimum}");
                    Assert.AreEqual(expected, Found(new SearchQuery(given, "Other", new DateOnly(1990, 4, 13))), $"on a near-miss date with {minimum}");
                }

                int Found(SearchQuery query) => PersonSearchTest.Block(dbPath, query, p).Candidates.Count;
            });
        }

        [TestMethod]
        public void NameGroupLinksTooWeakToMatchStillFindPeople() {
            const double weakLink = 0.55;
            WithDatabase(names => names.AddPerson(null, "Ivan", "Miller"), dbPath => {
                SearchParameters p = TwoWordsNeeded();
                Assert.IsTrue(weakLink - p.NameGroupPenalty < p.MinWordMatchSimilarity);
                // Ian matches Ivan by its spelling, which isn't used to find people, so the link is what finds this one.
                Assert.AreEqual(WordMatchMethod.Damerau, ScorerWithLink(p, "ian", "ivan", weakLink, SearchParameters.GroupReasonCultural)
                    .Score(NameWord.Create("ian"), NameWord.Create("ivan")).Method);
                Assert.AreEqual(1, PersonSearchTest.Block(dbPath, new SearchQuery("Ian", "Miller", null), p).Candidates.Count);
                p.UseCulturalGroups = false;
                Assert.AreEqual(0, PersonSearchTest.Block(dbPath, new SearchQuery("Ian", "Miller", null), p).Candidates.Count);
            }, setupSql: $"""
                INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed) VALUES
                    ('{Key("ivan")}', '{Key("ian")}', {weakLink.ToString(CultureInfo.InvariantCulture)}, 'Cultural', '{Reviewed}');
                """);
        }

        [TestMethod]
        public void SoundAlikesThatScoreAsPossibleAreFoundByNameAlone() {
            WithDatabase(names => names.AddPerson(null, "Joann", "Smith"), dbPath => {
                ScoredCandidate match = PersonSearchTest.Search(dbPath, new SearchQuery("John", "Smith", null), TwoWordsNeeded()).Candidates.Single();
                Assert.AreEqual(MatchTier.Possible, match.Tier);
                Assert.AreEqual(0.81, match.CompositeScore, 1e-9);
            });
        }

        [TestMethod]
        public void CandidatesAreFoundOnlyThroughWordsTheRulesAllow() {
            (string First, string Second, bool Related)[] pairs = [
                ("Ed", "Edward", true), ("Wm", "William", true),
                ("Jon", "John", true), ("Lyn", "Lynn", true), ("Ray", "Rae", true), ("Mia", "Mya", true), ("Stephen", "Steven", true),
                ("Dean", "Diane", true),
                ("Li", "Ly", false), ("Vu", "Vo", false), ("An", "Ann", false), ("Lu", "Lou", false), ("Yi", "II", false),
                ("Lee", "Liu", false), ("Lee", "Leigh", false), ("Sue", "Zoe", false), ("Dan", "Tan", false), ("Joe", "Joy", false),
                ("Dawn", "Tony", false), ("Dean", "Tina", false), ("II", "III", false),
                ("Ivanna", "Anna", false), // not "iv" and "anna"
            ];
            var dob = new DateOnly(1990, 4, 12);
            var ids = new Dictionary<string, int>();
            WithDatabase(names => {
                foreach (string word in pairs.SelectMany(pair => new[] { pair.First, pair.Second }).Distinct()) {
                    ids[word] = names.AddPerson(dob, word, "Miller").PersonId;
                }
            }, dbPath => {
                SearchParameters p = TwoWordsNeeded();
                foreach ((string first, string second, bool related) in pairs) {
                    foreach ((string word, string other) in new[] { (first, second), (second, first) }) {
                        // Suffixes don't count as words of the search, so a name-only search with one is a search for "Miller".
                        if (!WordMatchingRules.IsGenerationSuffix(word.ToLowerInvariant())) {
                            Assert.AreEqual(related, Finds(new SearchQuery(word, "Miller", null), other), $"{word} finding {other} by name");
                        }
                        Assert.AreEqual(related, Finds(new SearchQuery(word, "Other", dob.AddDays(1)), other), $"{word} finding {other} on a near-miss date");
                    }
                }
                bool Finds(SearchQuery query, string stored) =>
                    PersonSearchTest.Block(dbPath, query, p).Candidates.Any(c => c.PersonId == ids[stored]);
            });
        }

        [TestMethod]
        public void OneSearchWordDoesNotUseTheRulesOfAnotherWithTheSameKey() {
            WithDatabase(names => names.AddPerson(null, "Ann", "Anh"), dbPath => {
                SearchParameters p = TwoWordsNeeded();
                Assert.AreEqual(1, PersonSearchTest.Block(dbPath, new SearchQuery("Ahn", "Ann", null), p).Candidates.Count);
                // "ann" matches either stored word, but "an" is too short to match the other one.
                Assert.AreEqual(0, PersonSearchTest.Block(dbPath, new SearchQuery("An", "Ann", null), p).Candidates.Count);
            });
        }

        [TestMethod]
        [DataRow("Minh", "Vu", "Minh", "Vo", MatchTier.NoMatch)]
        [DataRow("David", "Lee", "David", "Liu", MatchTier.NoMatch)]
        [DataRow("Sue", "Miller", "Zoe", "Miller", MatchTier.NoMatch)]
        [DataRow("Dawn", "Miller", "Tony", "Miller", MatchTier.NoMatch)]
        [DataRow("Dean", "Miller", "Tina", "Miller", MatchTier.NoMatch)]
        [DataRow("Dean", "Miller", "Diane", "Miller", MatchTier.Possible)] // sound alike, and two letters of five different
        [DataRow("Dan", "Miller", "Tan", "Miller", MatchTier.Possible)] // one letter different
        [DataRow("Joe", "Miller", "Joy", "Miller", MatchTier.Possible)]
        [DataRow("Jon", "Miller", "John", "Miller", MatchTier.Solid)]
        [DataRow("Andrew", "Miller", "Andrea", "Miller", MatchTier.Solid)] // sound alike, and one letter of six different
        [DataRow("Paul", "Miller", "Paula", "Miller", MatchTier.Possible)] // one of five
        [DataRow("Stephen", "Miller", "Steven", "Miller", MatchTier.Possible)] // Solid with their link in Data/namegroups.csv
        [DataRow("John", "Miller II", "John", "Miller III", MatchTier.Solid)] // like Jr. and Sr. with the same birthdate
        public void PeopleWithTheSameBirthdateAreRatedByTheseRules(
            string given, string family, string storedGiven, string storedFamily, MatchTier expected) {
            var dob = new DateOnly(1990, 4, 12);
            WithDatabase(names => names.AddPerson(dob, storedGiven, storedFamily), dbPath =>
                Assert.AreEqual(expected, PersonSearchTest.Search(dbPath, new SearchQuery(given, family, dob), SearchParameters.CreateDefault())
                    .Candidates.Single().Tier));
        }

        [TestMethod]
        public void DifferentGenerationSuffixesScoreAlike() {
            WithDatabase(names => {
                foreach (string suffix in new[] { "SR", "III", "IV" }) names.AddPerson(null, "John", $"Smith {suffix}");
            }, dbPath => {
                Assert.AreEqual(ScoreAgainst("JR", "SR"), ScoreAgainst("II", "III"));
                Assert.AreEqual(ScoreAgainst("JR", "SR"), ScoreAgainst("III", "IV"));
                Assert.AreEqual(1.0, ScoreAgainst("IV", "IV"));

                double ScoreAgainst(string suffix, string storedSuffix) => PersonSearchTest
                    .Search(dbPath, new SearchQuery("John", $"Smith {suffix}", null), SearchParameters.CreateDefault())
                    .Candidates.Single(c => c.BestName!.FamilyNames.EndsWith(" " + storedSuffix, StringComparison.Ordinal))
                    .CompositeScore;
            });
        }

        [TestMethod]
        public void GenerationSuffixesAreNeverJoinedToTheNameBeforeThem() {
            Assert.AreEqual(Key("daily"), Key("dailyii"), "The test needs these to have the same key.");
            WithDatabase(names => names.AddPerson(null, "John", "Daily"), dbPath => {
                ScoredCandidate match = PersonSearchTest
                    .Search(dbPath, new SearchQuery("John", "Daily II", null), SearchParameters.CreateDefault()).Candidates.Single();
                CollectionAssert.AreEqual(
                    new[] { WordMatchMethod.Exact, WordMatchMethod.Exact },
                    match.BestNameComparison!.Details!.Matches.Select(m => m.Method).ToArray());
            });
        }

        [TestMethod]
        public void SuffixesStoredAsFullWordsAreStillNotNames() {
            var dob = new DateOnly(1990, 4, 12);
            int idJohn = 0;
            WithDatabase(names => {
                (idJohn, _) = names.AddPerson(dob, "John IV", "Smith");
                names.AddPerson(null, "John", "Taylor IV");
            }, dbPath => {
                using (var database = new SqliteSearchDatabase(dbPath)) {
                    Assert.AreEqual(1.0, database.FindWords(["iv"])["iv"].Weight, "The test needs a database made without a low weight for this.");
                }

                // Two of the search's words must match, and "iv" isn't one of them.
                BlockingResult byName = PersonSearchTest.Block(dbPath, new SearchQuery("John", "Smith IV", null), TwoWordsNeeded());
                CollectionAssert.AreEqual(new[] { idJohn }, byName.Candidates.Select(c => c.PersonId).ToArray());

                // It doesn't confirm that J is John either.
                ScoredCandidate initial = PersonSearchTest
                    .Search(dbPath, new SearchQuery("J IV", "Smith", dob), SearchParameters.CreateDefault()).Candidates.Single();
                Assert.IsTrue(initial.BestNameComparison!.GivenNameUnconfirmed);
                Assert.AreEqual(MatchTier.Possible, initial.Tier);
            }, setupSql: "DELETE FROM NameWord WHERE Word = 'iv';");
        }

        private static string Key(string word) => PersonNameDatabase.SimplifiedKey(word);

        private static WordSimilarityScorer ScorerWithLink(SearchParameters p, string first, string second, double similarity, string reason) {
            var link = new GroupLink(similarity, reason);
            return WordSimilarityScorer.CreateDefault(p, new Dictionary<(string, string), GroupLink> {
                [(Key(first), Key(second))] = link, [(Key(second), Key(first))] = link
            });
        }

        // Turns off finding people by one rare word, because every word is rare in these small databases.
        private static SearchParameters TwoWordsNeeded() {
            SearchParameters p = SearchParameters.CreateDefault();
            p.RareWordMaxFrequency = 0;
            return p;
        }

        // Makes a temporary database, with Ed and Wm linked to Edward and William, and deletes it afterward.
        private static void WithDatabase(
            Action<PersonNameDatabase> addPeople, Action<string> test, string? setupSql = null) {
            string dbPath = PersonSearchTest.CreateTempSqliteDb(out SqliteConnection connection);
            try {
                using (connection) {
                    if (setupSql != null) PersonSearchTest.Execute(connection, setupSql);
                    PersonSearchTest.Execute(connection, $"""
                        INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed) VALUES
                            ('{Key("edward")}', '{Key("ed")}', 0.90, 'Nickname', '{Reviewed}'),
                            ('{Key("william")}', '{Key("wm")}', 0.85, 'Abbreviation', '{Reviewed}');
                        """);
                    var names = new PersonNameDatabase(connection, DatabaseKind.Sqlite);
                    addPeople(names);
                    names.UpdateFrequencies();
                }
                test(dbPath);
            } finally {
                if (File.Exists(dbPath)) File.Delete(dbPath);
            }
        }
    }
}
