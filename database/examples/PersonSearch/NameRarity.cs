// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Raises a match's score a little when its matched words are rare names, and lowers it a little when they are
    /// common ones, because two people are more likely to share the name John Smith than Shanikqua Pinklewaite.</summary>
    /// <remarks>Give an instance to <see cref="NameScorer"/> to get <see cref="NameComparison.RarityAdjustment"/>, which
    /// <see cref="CandidateScorer.CombineScores"/> adds to the combined score, not to the name score.</remarks>
    public sealed class NameRarity {
        // The formula, for one matched pair of words, when 1 person in N has the word (the more common one, if they differ):
        //
        //     adjustment = SharePerTenfold × name weight × similarity × log10(N / NeutralPeoplePerUse)
        //
        // With the default name weight of 0.4 and two words that are the same (similarity 1), that comes to:
        //
        //     1 person in 50 has the word:       -0.007
        //     1 person in 500 has the word:       0
        //     1 person in 5,000 has the word:    +0.007
        //     1 person in 50,000 has the word:   +0.014
        //
        // When two words were joined to match one, such as "mary ann" and "maryann", the log10 parts of the two are added.
        // Otherwise a rare way to write two common names would look like a rare name.
        //
        // The adjustments of a name's pairs are added together and kept within ±MaxAdjustment. The total is added to the
        // combined score, but a boost closes at most MaxShareOfGap of the gap to 1, and a perfect match stays 1.
        //
        // The log10(N) part is a standard formula called inverse document frequency (IDF), which search engines use to make
        // rare words count for more. The rest is not standard. Dividing N by NeutralPeoplePerUse is what makes common words
        // lower the score, because plain IDF is never below 0.

        // A word that one person in this many has, will neither raise nor lower the score.
        private const double NeutralPeoplePerUse = 500.0;

        // How much of the name's part of the score one matched word is worth each time it is ten times rarer or more common.
        private const double SharePerTenfold = 0.0175;

        // The most the words of one name can add or subtract together. Only names with many words get near it.
        private const double MaxAdjustment = 0.05;

        // The most of the gap between the combined score and 1 that rare names can close, so that only a perfect match scores 1.
        private const double MaxShareOfGap = 0.5;

        private readonly double neutralFrequency;
        private readonly double adjustmentPerTenfold;

        private NameRarity(int peopleCount, SearchParameters parameters) {
            neutralFrequency = peopleCount / NeutralPeoplePerUse;
            adjustmentPerTenfold = SharePerTenfold * parameters.NameWeight;
        }

        /// <summary>Creates the adjustment for a database.</summary>
        /// <param name="peopleCount">The number of people in the database.</param>
        /// <param name="parameters">The settings that give the name weight and
        /// <see cref="SearchParameters.MinPeopleForRarity"/>.</param>
        /// <returns>The adjustment, or <see langword="null"/> if the database has too few people to tell which names are
        /// rare.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
        public static NameRarity? Create(int peopleCount, SearchParameters parameters) {
            ArgumentNullException.ThrowIfNull(parameters);
            return peopleCount > 0 && peopleCount >= parameters.MinPeopleForRarity
                ? new NameRarity(peopleCount, parameters)
                : null;
        }

        // The part of the adjustment that comes from one matched pair of words: above 0 when both are rare, and below 0 when
        // either is common. The less similar the words are, the less the pair counts, because they may not be the same name.
        // Initials and low-weight words such as "de" say nothing about rarity.
        internal double ForPair(ScoredToken query, ScoredToken candidate, double similarity) {
            if (!query.IsFullName || !candidate.IsFullName) return 0.0;
            return adjustmentPerTenfold * Math.Min(TenfoldsRarer(query), TenfoldsRarer(candidate)) * similarity;
        }

        // The log10 part of the formula above, which is below 0 for a common word.
        private double TenfoldsRarer(ScoredToken token) => token.JoinedFrom is { } pair
            ? TenfoldsRarer(pair.Left) + TenfoldsRarer(pair.Right)
            : TenfoldsRarer(token.Info);

        // neutralFrequency / frequency is the same as N / NeutralPeoplePerUse in the formula. A word that isn't stored counts
        // as if one person had it.
        private double TenfoldsRarer(NameWord word) => word.Weight < SearchConstants.FullWordWeight
            ? 0.0
            : Math.Log10(neutralFrequency / Math.Max(1, word.Frequency));

        // The adjustment for a whole name, from the sum of its matched pairs. Unmatched words don't count here; the name score
        // already has penalties for them.
        internal static double ForName(double pairTotal) =>
            Math.Round(Math.Clamp(pairTotal, -MaxAdjustment, MaxAdjustment), SearchConstants.ScoreRoundingDecimals);

        // Adds a name's adjustment to the combined score. A perfect match stays 1, however common the name is.
        internal static double AdjustScore(double score, double rarityAdjustment) {
            if (score >= 1.0) return score;
            double adjusted = score + Math.Min(rarityAdjustment, (1.0 - score) * MaxShareOfGap);
            return Math.Max(0.0, Math.Round(adjusted, SearchConstants.ScoreRoundingDecimals));
        }
    }
}
