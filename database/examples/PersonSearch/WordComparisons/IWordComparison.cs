// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

namespace SoftWx.Match.PersonSearch {
    /// <summary>One way to compare two full name words, such as by spelling or by sound.</summary>
    /// <remarks>Each comparison is given its own settings when it is created. <see cref="WordSimilarityScorer"/> tries every
    /// comparison in its list and keeps the best result.</remarks>
    public interface IWordComparison {
        /// <summary>Compares two different words of two or more letters.</summary>
        /// <param name="query">The word from the search.</param>
        /// <param name="candidate">The word from the stored name.</param>
        /// <param name="mustBeat">The best similarity found so far. A slow comparison can stop early when it can't beat
        /// it; others can ignore it.</param>
        /// <returns>The similarity after this comparison's penalty, or <see cref="WordPairScore.None"/> if the words don't
        /// match.</returns>
        WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat);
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

