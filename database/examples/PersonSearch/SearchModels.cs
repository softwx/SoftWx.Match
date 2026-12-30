// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>How a whole search looks people up. A search with a birthdate always uses the birthdate, so there is no
    /// mode for both. See <see cref="BlockingSources"/> for why one candidate was included.</summary>
    public enum BlockingMode {
        /// <summary>No search could run, because neither a birthdate nor a name was entered.</summary>
        None,
        /// <summary>Blocked by birthdate. When a name is also supplied, people born on a near-miss date must share at
        /// least one name word with it.</summary>
        Birthdate,
        /// <summary>Blocked by name because no birthdate was supplied.</summary>
        NameOnly
    }

    /// <summary>What qualified one candidate to be included: a birthdate, a name, or both.</summary>
    [Flags]
    public enum BlockingSources {
        /// <summary>Nothing.</summary>
        None = 0,
        /// <summary>The birthdate alone: an exact match, or a near-miss date when no name was searched.</summary>
        Birthdate = 1,
        /// <summary>The name alone, in a search with no birthdate.</summary>
        Name = 2,
        /// <summary>A near-miss birthdate and at least one shared name word, which such dates need when a name was
        /// searched.</summary>
        Both = Birthdate | Name
    }

    /// <summary>Specifies what a search returns beyond its Solid and Possible candidates and their scores.</summary>
    [Flags]
    public enum SearchOutput {
        /// <summary>Only Solid and Possible candidates, with their scores and name totals.</summary>
        MatchesOnly = 0,
        /// <summary>Also return candidates that scored below <see cref="SearchParameters.PossibleMatchThreshold"/>.
        /// They are counted in <see cref="ScoredSearchResult.NoMatchCount"/> either way.</summary>
        NonMatches = 1,
        /// <summary>Also return the word-by-word breakdown of each returned candidate's best name in
        /// <see cref="NameComparison.Details"/>.</summary>
        WordDetails = 2,
        /// <summary>Everything: non-matches and word details.</summary>
        Everything = NonMatches | WordDetails
    }

    /// <summary>User-supplied search criteria.</summary>
    public sealed record SearchQuery(string GivenNames, string FamilyNames, DateOnly? Birthdate);

    /// <summary>One <c>PersonName</c> row belonging to a retrieved candidate person.</summary>
    public sealed record CandidateName(int PersonNameId, string GivenNames, string FamilyNames);

    /// <summary>One candidate <c>Person</c> returned by Stage 1, carrying its best/primary name and any alternate names.</summary>
    /// <param name="PrimaryName">Highest-priority (or first) name row for display.</param>
    /// <param name="Sources">Whether the birthdate, the name, or both found this person.</param>
    /// <param name="BirthdateMatch">How the birthdate matched, or <see langword="null"/> in a name-only search.</param>
    /// <param name="MatchedNameSlots">How many of the search's words the name matched; 0 in a birthdate search. The number
    /// can be too high when the search has three or more words.</param>
    /// <param name="UsedRareWordRescue">True when a multi-word query surfaced this candidate via rare-word rescue.</param>
    /// <param name="BlockingPriority">Stage 1 ranking priority used when capping candidates.</param>
    public sealed record CandidatePerson(
        int PersonId,
        DateOnly? Birthdate,
        CandidateName PrimaryName,
        IReadOnlyList<CandidateName> AllNames,
        BlockingSources Sources,
        BirthdateVariant? BirthdateMatch,
        int MatchedNameSlots,
        bool UsedRareWordRescue,
        double BlockingPriority);

    /// <summary>The Stage 1 result, including timing and diagnostic counters.</summary>
    /// <param name="Truncated">True when name blocking hit <see cref="SearchParameters.MaxNameCandidates"/>.</param>
    /// <param name="BirthdateVariantCount">Number of birthdate variants probed (0 for name-only mode).</param>
    /// <param name="ExpandedWordCount">How many different stored words were looked for: the search's words and related ones.</param>
    /// <param name="FilteredPhoneticWordCount">How many words that sound alike were left out for being spelled too differently.</param>
    /// <param name="Notice">A message for the user when the search couldn't be run as entered, or <see langword="null"/>.</param>
    public sealed record BlockingResult(
        IReadOnlyList<CandidatePerson> Candidates,
        BlockingMode Mode,
        TimeSpan Elapsed,
        bool Truncated,
        int BirthdateVariantCount,
        int ExpandedWordCount,
        int FilteredPhoneticWordCount,
        string StandardizedGiven,
        string StandardizedFamily,
        string? Notice = null);

    /// <summary>The rating of a scored candidate, from its composite score and the <see cref="SearchParameters"/>
    /// thresholds.</summary>
    public enum MatchTier {
        /// <summary>Composite score meets or exceeds <see cref="SearchParameters.SolidMatchThreshold"/>, and the given name isn't
        /// matched only by initials (see <see cref="NameComparison.GivenNameUnconfirmed"/>).</summary>
        Solid = 0,
        /// <summary>Composite score meets or exceeds <see cref="SearchParameters.PossibleMatchThreshold"/>, but the match isn't
        /// Solid.</summary>
        Possible = 1,
        /// <summary>Composite score falls below <see cref="SearchParameters.PossibleMatchThreshold"/>.</summary>
        NoMatch = 2
    }

    /// <summary>Word-level comparison method that produced the winning similarity for a matched word pair.</summary>
    /// <remarks><see cref="WordSimilarityScorer.CreateDefault"/> doesn't use <see cref="Bigram"/>, <see cref="SortedBigram"/>,
    /// <see cref="Levenshtein"/>, <see cref="JaroWinkler"/>, or <see cref="Editex"/>. They are here so that you can add
    /// them to its list.</remarks>
    public enum WordMatchMethod {
        /// <summary>The words don't match.</summary>
        None = 0,
        /// <summary>The words are the same.</summary>
        Exact = 1,
        /// <summary>One word is an initial, and the other starts with it.</summary>
        Initial = 2,
        /// <summary>The words have the same simplified key.</summary>
        SimplifiedName = 3,
        /// <summary>A reviewed name group links the words.</summary>
        NameGroup = 4,
        /// <summary>The words sound alike and are spelled similarly.</summary>
        Amphone = 5,
        /// <summary>The words are compared with <c>BigramDice</c>.</summary>
        Bigram = 6,
        /// <summary>The words are compared with <c>BigramDice</c>, using its <c>sortPairs</c> option.</summary>
        SortedBigram = 7,
        /// <summary>The words are compared with <c>DamerauOSA</c>.</summary>
        Damerau = 8,
        /// <summary>The words are compared with <c>Levenshtein</c>.</summary>
        Levenshtein = 9,
        /// <summary>The words are compared with <c>JaroWinkler</c>.</summary>
        JaroWinkler = 10,
        /// <summary>The words are compared with <c>Editex</c>.</summary>
        Editex = 11
    }

    /// <summary>One matched pair of words in a <see cref="NameMatchDetails"/>.</summary>
    /// <param name="QueryNameType">The query field the word comes from.</param>
    /// <param name="CandidateNameType">The candidate field the word comes from.</param>
    /// <param name="BaseSimilarity">Word-pair similarity before alignment penalties (including spaced/fused penalty).</param>
    /// <param name="AlignedSimilarity">Final word similarity after name-type, position, and first-name penalties.</param>
    /// <param name="EffectiveWeight">Effective pair weight (<c>min(queryWeight, candidateWeight)</c>).</param>
    /// <param name="GroupReason">Reviewed group reason when <see cref="Method"/> is <see cref="WordMatchMethod.NameGroup"/>.</param>
    /// <param name="IsSpacedFused">True when either side is a collapsed adjacent spaced/fused pair.</param>
    /// <param name="UsedFirstNamePenalty">True when <see cref="SearchParameters.MismatchedFirstNamePenalty"/> applied.</param>
    /// <param name="UsedPositionPenalty">True when <see cref="SearchParameters.MismatchedPositionPenalty"/> applied.</param>
    /// <param name="RarityAdjustment">The pair's part of <see cref="NameComparison.RarityAdjustment"/>, before its limit.</param>
    public sealed record WordAlignmentDetail(
        string QueryWord,
        NameType QueryNameType,
        int QueryPosition,
        string CandidateWord,
        NameType CandidateNameType,
        int CandidatePosition,
        double BaseSimilarity,
        double AlignedSimilarity,
        double EffectiveWeight,
        WordMatchMethod Method,
        string? GroupReason,
        bool IsSpacedFused,
        bool UsedFirstNamePenalty = false,
        bool UsedPositionPenalty = false,
        double RarityAdjustment = 0.0);

    /// <summary>The result of comparing two full names with <see cref="NameScorer"/>.</summary>
    /// <param name="Score">The name score from 0 to 1, after the mismatched- and unmatched-word penalties.</param>
    /// <param name="MatchedScore">The sum of each word pair's similarity times its weight.</param>
    /// <param name="Denominator">The total weight <paramref name="MatchedScore"/> is divided by; it grows with
    /// unmatched words on either side.</param>
    /// <param name="ConflictCount">The number of unmatched full words and initials that conflict with one in the same field
    /// on the other side, each costing <see cref="SearchParameters.MismatchedWordPenalty"/>.</param>
    /// <param name="MismatchedPenalty">The amount subtracted from the score for <paramref name="ConflictCount"/>.</param>
    /// <param name="UnmatchedPenalty">The amount subtracted from the score for unmatched words with no conflicting word
    /// on the other side. Each costs <see cref="SearchParameters.UnmatchedWordPenalty"/> divided by the number of matched
    /// words; low-weight words cost nothing.</param>
    /// <param name="GivenNameUnconfirmed">Whether an initial was matched to a full given name (such as J to John) and no
    /// full given name was matched to another. Such a match is never rated better than
    /// <see cref="MatchTier.Possible"/>.</param>
    /// <param name="RarityAdjustment">An amount to add to the combined score, not to <paramref name="Score"/>: above 0 when
    /// the matched words are rare names, and below 0 when they are common ones (see <see cref="NameRarity"/>).</param>
    /// <param name="Details">The word-by-word breakdown, or <see langword="null"/> unless word details were
    /// requested.</param>
    public sealed record NameComparison(
        double Score,
        double MatchedScore,
        double Denominator,
        int ConflictCount,
        double MismatchedPenalty,
        double UnmatchedPenalty,
        bool GivenNameUnconfirmed,
        double RarityAdjustment,
        NameMatchDetails? Details);

    /// <summary>The word-by-word breakdown of a <see cref="NameComparison"/>.</summary>
    /// <param name="Matches">The word pairs that were matched, in query word order.</param>
    /// <param name="UnmatchedQueryWords">Query words that matched nothing.</param>
    /// <param name="UnmatchedCandidateWords">Candidate words that matched nothing.</param>
    public sealed record NameMatchDetails(
        IReadOnlyList<WordAlignmentDetail> Matches,
        IReadOnlyList<string> UnmatchedQueryWords,
        IReadOnlyList<string> UnmatchedCandidateWords);

    /// <summary>One candidate person after Stage 2 scoring.</summary>
    /// <param name="Candidate">The candidate as Stage 1 found it.</param>
    /// <param name="BestName">The candidate's name that best matched the query, or <see langword="null"/> if the
    /// search had no name.</param>
    /// <param name="BestNameComparison">How <paramref name="BestName"/> matched the query, word by word.</param>
    /// <param name="BirthdateScore">The birthdate score, or <see langword="null"/> if the search had no birthdate.</param>
    /// <param name="NameScore">The best name score, or <see langword="null"/> if the search had no name.</param>
    /// <param name="CompositeScore">The combined score (see <see cref="CandidateScorer.CombineScores"/>).</param>
    /// <param name="RarityAdjustment">How much <paramref name="CompositeScore"/> was raised, or lowered if below 0, because
    /// the matched words are rare or common names.</param>
    /// <param name="Tier">The candidate's rating.</param>
    public sealed record ScoredCandidate(
        CandidatePerson Candidate,
        CandidateName? BestName,
        NameComparison? BestNameComparison,
        double? BirthdateScore,
        double? NameScore,
        double CompositeScore,
        double RarityAdjustment,
        MatchTier Tier) {
        /// <summary>The name to show for the candidate: the best-matching name, or Stage 1's primary name when the
        /// search had no name.</summary>
        public CandidateName DisplayName => BestName ?? Candidate.PrimaryName;
    }

    /// <summary>The result of a search: the Stage 1 result and the scored candidates, best first.</summary>
    /// <param name="Blocking">The Stage 1 result the candidates were scored from.</param>
    /// <param name="Candidates">The scored candidates, best first. Non-matches are included only when asked for.</param>
    /// <param name="ScoringElapsed">The time Stage 2 took.</param>
    /// <param name="SolidCount">The number of Solid candidates.</param>
    /// <param name="PossibleCount">The number of Possible candidates.</param>
    /// <param name="NoMatchCount">The number of candidates that scored too low, counted even when they are not in
    /// <paramref name="Candidates"/>.</param>
    public sealed record ScoredSearchResult(
        BlockingResult Blocking,
        IReadOnlyList<ScoredCandidate> Candidates,
        TimeSpan ScoringElapsed,
        int SolidCount,
        int PossibleCount,
        int NoMatchCount) {
        /// <summary>The time Stage 1 and Stage 2 took together.</summary>
        public TimeSpan TotalElapsed => Blocking.Elapsed + ScoringElapsed;
    }
}
