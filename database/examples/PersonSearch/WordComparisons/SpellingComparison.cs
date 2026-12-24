// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Compares the spelling of two words with a <c>SoftWx.Match</c> similarity function, such as
    /// <c>Similarity.DamerauOSA</c>, <c>Similarity.JaroWinkler</c>, or <c>Similarity.Editex</c>.</summary>
    /// <param name="method">The method to report for a match.</param>
    /// <param name="similarity">The function, given the two words and the lowest similarity worth finding. It returns 0 when
    /// the similarity is below that.</param>
    /// <param name="penalty">The amount subtracted from every similarity.</param>
    public sealed class SpellingComparison(
        WordMatchMethod method,
        Func<string, string, double, double> similarity,
        double penalty) : IWordComparison {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            if (1.0 - penalty <= mustBeat) return WordPairScore.None;
            double raw = similarity(query.Word, candidate.Word, Math.Min(1.0, mustBeat + penalty));
            return raw > 0.0
                ? new WordPairScore(SearchParameters.ApplyPenalty(raw, penalty), method)
                : WordPairScore.None;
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

