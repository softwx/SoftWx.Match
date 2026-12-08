// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System.Collections.Generic;

namespace SoftWx.Match.Test {
    /// <summary>Straightforward bigram similarity that the library implementation is tested against.</summary>
    internal static class BigramDiceReference {
        /// <summary>Sørensen-Dice coefficient over lists of bigrams, with -1 for results below minSimilarity.</summary>
        public static double RefBigramDice(string s1, string s2, bool sortPairs = false, double minSimilarity = 0) {
            List<string> bigrams1 = Bigrams(s1, sortPairs);
            List<string> bigrams2 = Bigrams(s2, sortPairs);
            int total = bigrams1.Count + bigrams2.Count;
            int shared = 0;
            foreach (string bigram in bigrams1) {
                if (bigrams2.Remove(bigram)) shared++;
            }
            double similarity = (s1 == s2) ? 1.0
                : (total == 0) ? 0.0
                : 2.0 * shared / total;
            return (similarity >= minSimilarity) ? similarity : -1;
        }

        // With sortPairs, the first character alone stands for the start-of-string bigram.
        private static List<string> Bigrams(string s, bool sortPairs) {
            var bigrams = new List<string>();
            if (sortPairs && s.Length > 0) bigrams.Add(s[..1]);
            for (int i = 0; i + 1 < s.Length; i++) {
                string bigram = s.Substring(i, 2);
                bigrams.Add((sortPairs && bigram[0] > bigram[1]) ? $"{bigram[1]}{bigram[0]}" : bigram);
            }
            return bigrams;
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
