// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words linked by a reviewed name group, such as Bill and William.</summary>
    /// <param name="groupLinks">The links, keyed by the query word's and candidate word's simplified keys, or
    /// <see langword="null"/> for none.</param>
    /// <param name="penalty">The amount subtracted from every link's similarity.</param>
    /// <param name="shortKeyPenalty">Gives the extra penalty for the length of each word's simplified key, because short
    /// keys match more unrelated words.</param>
    public sealed class NameGroupComparer(
        IReadOnlyDictionary<(string QuerySimplified, string CandidateSimplified), GroupLink>? groupLinks,
        double penalty,
        Func<int, double> shortKeyPenalty) : IWordComparer {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (groupLinks == null
                || query.Simplified.Length == 0
                || candidate.Simplified.Length == 0
                || !groupLinks.TryGetValue((query.Simplified, candidate.Simplified), out GroupLink link)) {
                return WordPairScore.None;
            }
            double totalPenalty = penalty
                + shortKeyPenalty(query.Simplified.Length)
                + shortKeyPenalty(candidate.Simplified.Length);
            return new WordPairScore(
                SearchParameters.ApplyPenalty(link.Similarity, totalPenalty), WordMatchMethod.NameGroup, link.Reason);
        }
    }
}
