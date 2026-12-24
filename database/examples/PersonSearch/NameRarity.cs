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
        // A word that one person in this many has neither raises nor lowers the score.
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
            int frequency = Math.Max(1, Math.Max(query.Info.Frequency, candidate.Info.Frequency));
            return adjustmentPerTenfold * Math.Log10(neutralFrequency / frequency) * similarity;
        }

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
