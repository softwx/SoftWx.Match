// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Text;

namespace SoftWx.Match.Test {
    /// <summary>
    /// Literal port of strcmp95 (version 2, U.S. Census Bureau, a public domain U.S. Government work),
    /// William Winkler's Jaro-Winkler string comparator, written from the logic of Bill Winkler, George
    /// McLaughlin, and Matt Jaro with modifications by Maureen Lynch. Each option of the original can be
    /// switched off, and RefJaroWinkler applies the library's conventions on top of it. RefJaro is a separate,
    /// independent implementation of plain Jaro similarity written from Jaro's definition.
    /// </summary>
    internal static class JaroWinklerReference {
        // Plain Jaro similarity written directly from Jaro's definition, independently of strcmp95, so tests
        // can confirm that a prefix scale of 0 gives plain Jaro. Characters match when equal and no farther
        // apart than half the longer length minus one, each pairing with the first unmatched candidate.
        // Transpositions are half the matched characters that are out of order. Departure from the textbook
        // definition: like strcmp95, the half is taken with integer division, so 3 out-of-order characters
        // count as 1 transposition, not 1.5. Uses the library's conventions: ordinal comparison, null treated
        // as "", and two empty strings equal.
        public static double RefJaro(string? s, string? t, double minSimilarity = 0) {
            s ??= ""; t ??= "";
            double similarity;
            if (s.Length == 0 && t.Length == 0) {
                similarity = 1.0;
            } else {
                int window = Math.Max(0, Math.Max(s.Length, t.Length) / 2 - 1);
                var tTaken = new bool[t.Length];
                var sMatchedChars = new StringBuilder();
                for (int i = 0; i < s.Length; i++) {
                    for (int j = Math.Max(0, i - window); j < Math.Min(t.Length, i + window + 1); j++) {
                        if (!tTaken[j] && s[i] == t[j]) {
                            tTaken[j] = true;
                            sMatchedChars.Append(s[i]);
                            break;
                        }
                    }
                }
                var tMatchedChars = new StringBuilder();
                for (int j = 0; j < t.Length; j++) {
                    if (tTaken[j]) tMatchedChars.Append(t[j]);
                }
                int m = sMatchedChars.Length;
                if (m == 0) {
                    similarity = 0.0;
                } else {
                    int outOfOrder = 0;
                    for (int k = 0; k < m; k++) {
                        if (sMatchedChars[k] != tMatchedChars[k]) outOfOrder++;
                    }
                    int transpositions = outOfOrder / 2;
                    similarity = (m / (double)s.Length + m / (double)t.Length + (m - transpositions) / (double)m) / 3.0;
                }
            }
            return (similarity >= minSimilarity) ? similarity : -1;
        }

        // The library's Jaro-Winkler: Winkler's core comparator (no similar-character credit, no long-string
        // adjustment), compared ordinally without case folding or trimming, with null treated as "", two
        // empty strings as equal. The 0.7 boost threshold keeps strcmp95's floating-point comparison.
        public static double RefJaroWinkler(string? s, string? t, double prefixScale = 0.1, double minSimilarity = 0) {
            s ??= ""; t ??= "";
            double similarity = (s.Length == 0 && t.Length == 0) ? 1.0
                : Strcmp95(s, t, prefixScale, adjustSimilar: false, adjustLong: false, toUpper: false, trim: false);
            return (similarity >= minSimilarity) ? similarity : -1;
        }

        // Partial credit (3, counted as 0.3 of a match) for unmatched characters that are known phonetic or
        // character recognition confusions. The original declares 39 pairs but only uses the first 36.
        private static readonly int[,] SimilarWeights = BuildSimilarWeights();

        // Builds the symmetric similar-character weight table indexed up to 'Z' (90).
        private static int[,] BuildSimilarWeights() {
            char[,] pairs = {
                {'A','E'}, {'A','I'}, {'A','O'}, {'A','U'}, {'B','V'}, {'E','I'}, {'E','O'}, {'E','U'},
                {'I','O'}, {'I','U'}, {'O','U'}, {'I','Y'}, {'E','Y'}, {'C','G'}, {'E','F'},
                {'W','U'}, {'W','V'}, {'X','K'}, {'S','Z'}, {'X','S'}, {'Q','C'}, {'U','V'},
                {'M','N'}, {'L','I'}, {'Q','O'}, {'P','R'}, {'I','J'}, {'2','Z'}, {'5','S'},
                {'8','B'}, {'1','I'}, {'1','L'}, {'0','O'}, {'0','Q'}, {'C','K'}, {'G','J'},
            };
            var weights = new int[91, 91];
            for (int i = 0; i < pairs.GetLength(0); i++) {
                weights[pairs[i, 0], pairs[i, 1]] = 3;
                weights[pairs[i, 1], pairs[i, 0]] = 3;
            }
            return weights;
        }

        private static bool NotNum(char c) => c > '9' || c < '0';
        // Checks whether c can index SimilarWeights, since strcmp95 only scores characters up to 'Z'.
        private static bool InRange(char c) => c > 0 && c < 91;

        // strcmp95 with its options: adjustSimilar (the similar-character credit), adjustLong (ind_c[0]),
        // toUpper (ind_c[1]), and trim (stripping leading and trailing spaces). The original has all of them on.
        public static double Strcmp95(string ying, string yang, double prefixScale = 0.1, bool adjustSimilar = true,
            bool adjustLong = true, bool toUpper = true, bool trim = true) {
            if (trim) { ying = ying.Trim(' '); yang = yang.Trim(' '); }
            int yingLength = ying.Length, yangLength = yang.Length;
            if (yingLength <= 0 || yangLength <= 0) return 0.0;

            char[] yingHold = ying.ToCharArray(), yangHold = yang.ToCharArray();
            int searchRange, minv;
            if (yingLength > yangLength) { searchRange = yingLength; minv = yangLength; }
            else { searchRange = yangLength; minv = yingLength; }

            char[] yingFlag = new char[searchRange], yangFlag = new char[searchRange];
            Array.Fill(yingFlag, ' ');
            Array.Fill(yangFlag, ' ');
            searchRange = (searchRange / 2) - 1;
            if (searchRange < 0) searchRange = 0;

            if (toUpper) {
                for (int i = 0; i < yingLength; i++) if (yingHold[i] >= 'a' && yingHold[i] <= 'z') yingHold[i] -= (char)32;
                for (int j = 0; j < yangLength; j++) if (yangHold[j] >= 'a' && yangHold[j] <= 'z') yangHold[j] -= (char)32;
            }

            // Looking only within the search range, count and flag the matched pairs
            int numCom = 0;
            int yl1 = yangLength - 1;
            for (int i = 0; i < yingLength; i++) {
                int lowlim = (i >= searchRange) ? i - searchRange : 0;
                int hilim = ((i + searchRange) <= yl1) ? (i + searchRange) : yl1;
                for (int j = lowlim; j <= hilim; j++) {
                    if (yangFlag[j] != '1' && yangHold[j] == yingHold[i]) {
                        yangFlag[j] = '1';
                        yingFlag[i] = '1';
                        numCom++;
                        break;
                    }
                }
            }
            if (numCom == 0) return 0.0;

            // Count the number of transpositions
            int nTrans = 0;
            for (int i = 0, k = 0; i < yingLength; i++) {
                if (yingFlag[i] == '1') {
                    int j;
                    for (j = k; j < yangLength; j++) {
                        if (yangFlag[j] == '1') {
                            k = j + 1;
                            break;
                        }
                    }
                    if (yingHold[i] != yangHold[j]) nTrans++;
                }
            }
            nTrans /= 2;

            // Adjust for similarities in nonmatched characters
            int nSimi = 0;
            if (adjustSimilar && minv > numCom) {
                for (int i = 0; i < yingLength; i++) {
                    if (yingFlag[i] == ' ' && InRange(yingHold[i])) {
                        for (int j = 0; j < yangLength; j++) {
                            if (yangFlag[j] == ' ' && InRange(yangHold[j]) && SimilarWeights[yingHold[i], yangHold[j]] > 0) {
                                nSimi += SimilarWeights[yingHold[i], yangHold[j]];
                                yangFlag[j] = '2';
                                break;
                            }
                        }
                    }
                }
            }
            double numSim = nSimi / 10.0 + numCom;

            double weight = numSim / yingLength + numSim / yangLength + ((double)(numCom - nTrans)) / numCom;
            weight /= 3.0;

            // Continue to boost the weight if the strings are similar
            if (weight > 0.7) {
                // Adjust for having up to the first 4 characters in common
                int j = (minv >= 4) ? 4 : minv;
                int i;
                for (i = 0; i < j && yingHold[i] == yangHold[i] && NotNum(yingHold[i]); i++) { }
                if (i > 0) weight += i * prefixScale * (1.0 - weight);

                // Optionally adjust for long strings. After agreeing beginning chars, at least two more must
                // agree and the agreeing characters must be > .5 of remaining characters.
                if (adjustLong && minv > 4 && numCom > i + 1 && 2 * numCom >= minv + i && NotNum(yingHold[0])) {
                    weight += (1.0 - weight) * ((double)(numCom - i - 1) / (yingLength + yangLength - i * 2 + 2));
                }
            }
            return weight;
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
