// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Matches words that sound alike, meaning they have the same <c>Amphone</c> code.</summary>
    /// <param name="penalty">The amount subtracted from every match.</param>
    public sealed class AmphoneComparison(double penalty) : IWordComparison {
        /// <inheritdoc/>
        public WordPairScore Compare(NameWord query, NameWord candidate, double mustBeat) {
            return !string.IsNullOrEmpty(query.PhoneticCode)
                && string.Equals(query.PhoneticCode, candidate.PhoneticCode, StringComparison.Ordinal)
                ? new WordPairScore(SearchParameters.ApplyPenalty(1.0, penalty), WordMatchMethod.Amphone)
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

