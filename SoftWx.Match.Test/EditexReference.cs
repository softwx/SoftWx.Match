// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Linq;

namespace SoftWx.Match.Test {
    /// <summary>
    /// Literal implementation of Zobel and Dart's Editex recurrence (SIGIR 1996, Figures 5 and 6) with a full
    /// DP table, for checking <see cref="Editex"/>. The paper leaves the first character's d(s0, s1) undefined.
    /// Letters are upper-cased (A-Z only) and each string is given a leading character that matches nothing,
    /// so the first character costs 2 to insert or delete.
    /// </summary>
    internal static class EditexReference {
        private static readonly string[] Groups = ["AEIOUY", "BP", "CKQ", "DT", "LR", "MN", "GJ", "FPV", "SXZ", "CSZ"];

        // Stands for the character before the first one; it is in no group and equals no input character.
        private const char Start = '\uffff';

        private static char Upper(char c) => c is >= 'a' and <= 'z' ? (char)(c - 32) : c;

        // SameGroup[a, b] for upper-case letters a and b: whether some group contains both (computed once,
        // so the long-string tests stay fast).
        private static readonly bool[,] SameGroup = BuildSameGroup();

        private static bool[,] BuildSameGroup() {
            var same = new bool[26, 26];
            foreach (string g in Groups) {
                foreach (char a in g) foreach (char b in g) same[a - 'A', b - 'A'] = true;
            }
            return same;
        }

        // r(a, b): 0 if the same, 1 if they share a group, otherwise 2.
        private static int R(char a, char b) =>
            a == b ? 0 : (a is >= 'A' and <= 'Z' && b is >= 'A' and <= 'Z' && SameGroup[a - 'A', b - 'A']) ? 1 : 2;

        // d(a, b): as r(a, b), except 1 if a is H or W and differs from b.
        private static int D(char a, char b) =>
            a != b && (a == 'H' || a == 'W') ? 1 : R(a, b);

        public static int Distance(string s, string t, int maxDistance = int.MaxValue) {
            if (maxDistance < 0) maxDistance = 0;
            s = Start + new string(s.Select(Upper).ToArray());
            t = Start + new string(t.Select(Upper).ToArray());
            int n = s.Length - 1, m = t.Length - 1;
            var edit = new int[n + 1, m + 1];
            for (int i = 1; i <= n; i++) edit[i, 0] = edit[i - 1, 0] + D(s[i - 1], s[i]);
            for (int j = 1; j <= m; j++) edit[0, j] = edit[0, j - 1] + D(t[j - 1], t[j]);
            for (int i = 1; i <= n; i++) {
                for (int j = 1; j <= m; j++) {
                    edit[i, j] = Math.Min(Math.Min(
                        edit[i - 1, j] + D(s[i - 1], s[i]),
                        edit[i, j - 1] + D(t[j - 1], t[j])),
                        edit[i - 1, j - 1] + R(s[i], t[j]));
                }
            }
            int distance = edit[n, m];
            return distance <= maxDistance ? distance : -1;
        }

        // The length with each run of the same character (ignoring case) counted once.
        public static int Collapsed(string s) {
            s = new string(s.Select(Upper).ToArray());
            int count = 0;
            for (int i = 0; i < s.Length; i++) {
                if (i == 0 || s[i] != s[i - 1]) count++;
            }
            return count;
        }

        public static double Similarity(string s, string t, double minSimilarity = 0) {
            int maxCost = 2 * Math.Max(Collapsed(s), Collapsed(t));
            if (maxCost == 0) return 1.0;
            double similarity = 1 - (Distance(s, t) / (double)maxCost);
            return similarity >= minSimilarity ? similarity : -1;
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
