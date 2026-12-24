// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
    public sealed class NameGroupComparison(
        IReadOnlyDictionary<(string QuerySimplified, string CandidateSimplified), GroupLink>? groupLinks,
        double penalty,
        Func<int, double> shortKeyPenalty) : IWordComparison {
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

