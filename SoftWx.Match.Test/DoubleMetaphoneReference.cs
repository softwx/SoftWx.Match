// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Text;

namespace SoftWx.Match.Test {
    /// <summary>
    /// Literal port of Lawrence Philips' Double Metaphone C++ code (C/C++ Users Journal, June 2000), with
    /// the fixes Kevin Atkinson made to it for GNU Aspell: a negative start position never matches, and
    /// codes can be longer than 4 characters (they are cut to maxLength at the end). It keeps the original's
    /// structure: the word is upper-cased and padded with 5 spaces, so a space after the last letter marks
    /// the end of the word. The only conventions added are null treated as "" and an alternate code equal
    /// to the primary code when the word has no alternate. Slow but easy to check against the original,
    /// it is used to test DoubleMetaphone and as a benchmark baseline.
    /// </summary>
    internal static class DoubleMetaphoneReference {
        public static (string Primary, string Alternate) Encode(string? word, int maxLength = 4) {
            var m = new MString(word ?? "");
            m.DoubleMetaphone(out string primary, out string alternate);
            if (primary.Length > maxLength) primary = primary.Substring(0, maxLength);
            if (alternate.Length > maxLength) alternate = alternate.Substring(0, maxLength);
            return (primary, alternate);
        }

        private sealed class MString {
            private string s;
            private int length, last;
            private bool alternate;
            private readonly StringBuilder primary = new StringBuilder(), secondary = new StringBuilder();

            public MString(string s) { this.s = s; }

            private char GetAt(int at) => s[at];

            private bool SlavoGermanic() =>
                s.Contains('W') || s.Contains('K') || s.Contains("CZ", StringComparison.Ordinal) || s.Contains("WITZ", StringComparison.Ordinal);

            private void MetaphAdd(string main) {
                if (main.Length > 0) {
                    primary.Append(main);
                    secondary.Append(main);
                }
            }

            private void MetaphAdd(string main, string alt) {
                if (main.Length > 0) primary.Append(main);
                if (alt.Length > 0) {
                    alternate = true;
                    if (alt[0] != ' ') secondary.Append(alt);
                } else if (main.Length > 0 && main[0] != ' ') {
                    secondary.Append(main);
                }
            }

            private bool IsVowel(int at) {
                if (at < 0 || at >= length) return false;
                char it = GetAt(at);
                return it == 'A' || it == 'E' || it == 'I' || it == 'O' || it == 'U' || it == 'Y';
            }

            // CString::Mid returns what is left when fewer than length characters remain.
            private bool StringAt(int start, int length, params string[] strings) {
                if (start < 0) return false;
                string target = start >= s.Length ? "" : s.Substring(start, Math.Min(length, s.Length - start));
                foreach (var test in strings) {
                    if (test.Length > 0 && target == test) return true;
                }
                return false;
            }

            public void DoubleMetaphone(out string metaph, out string metaph2) {
                int current = 0;
                length = s.Length;
                if (length < 1) {
                    metaph = metaph2 = "";
                    return;
                }
                last = length - 1;
                alternate = false;
                s = s.ToUpperInvariant();
                s += "     ";

                if (StringAt(0, 2, "GN", "KN", "PN", "WR", "PS")) current += 1;
                if (GetAt(0) == 'X') {
                    MetaphAdd("S");
                    current += 1;
                }

                while (true) {
                    if (current >= length) break;
                    switch (GetAt(current)) {
                        case 'A':
                        case 'E':
                        case 'I':
                        case 'O':
                        case 'U':
                        case 'Y':
                            if (current == 0) MetaphAdd("A");
                            current += 1;
                            break;

                        case 'B':
                            MetaphAdd("P");
                            if (GetAt(current + 1) == 'B') current += 2;
                            else current += 1;
                            break;

                        case 'Ç':
                            MetaphAdd("S");
                            current += 1;
                            break;

                        case 'C':
                            if (current > 1
                                && !IsVowel(current - 2)
                                && StringAt(current - 1, 3, "ACH")
                                && (GetAt(current + 2) != 'I' && (GetAt(current + 2) != 'E'
                                    || StringAt(current - 2, 6, "BACHER", "MACHER")))) {
                                MetaphAdd("K");
                                current += 2;
                                break;
                            }
                            if (current == 0 && StringAt(current, 6, "CAESAR")) {
                                MetaphAdd("S");
                                current += 2;
                                break;
                            }
                            if (StringAt(current, 4, "CHIA")) {
                                MetaphAdd("K");
                                current += 2;
                                break;
                            }
                            if (StringAt(current, 2, "CH")) {
                                if (current > 0 && StringAt(current, 4, "CHAE")) {
                                    MetaphAdd("K", "X");
                                    current += 2;
                                    break;
                                }
                                if (current == 0
                                    && (StringAt(current + 1, 5, "HARAC", "HARIS")
                                        || StringAt(current + 1, 3, "HOR", "HYM", "HIA", "HEM"))
                                    && !StringAt(0, 5, "CHORE")) {
                                    MetaphAdd("K");
                                    current += 2;
                                    break;
                                }
                                if ((StringAt(0, 4, "VAN ", "VON ") || StringAt(0, 3, "SCH"))
                                    || StringAt(current - 2, 6, "ORCHES", "ARCHIT", "ORCHID")
                                    || StringAt(current + 2, 1, "T", "S")
                                    || ((StringAt(current - 1, 1, "A", "O", "U", "E") || current == 0)
                                        && StringAt(current + 2, 1, "L", "R", "N", "M", "B", "H", "F", "V", "W", " "))) {
                                    MetaphAdd("K");
                                } else {
                                    if (current > 0) {
                                        if (StringAt(0, 2, "MC")) MetaphAdd("K");
                                        else MetaphAdd("X", "K");
                                    } else {
                                        MetaphAdd("X");
                                    }
                                }
                                current += 2;
                                break;
                            }
                            if (StringAt(current, 2, "CZ") && !StringAt(current - 2, 4, "WICZ")) {
                                MetaphAdd("S", "X");
                                current += 2;
                                break;
                            }
                            if (StringAt(current + 1, 3, "CIA")) {
                                MetaphAdd("X");
                                current += 3;
                                break;
                            }
                            if (StringAt(current, 2, "CC") && !(current == 1 && GetAt(0) == 'M')) {
                                if (StringAt(current + 2, 1, "I", "E", "H") && !StringAt(current + 2, 2, "HU")) {
                                    if ((current == 1 && GetAt(current - 1) == 'A')
                                        || StringAt(current - 1, 5, "UCCEE", "UCCES")) {
                                        MetaphAdd("KS");
                                    } else {
                                        MetaphAdd("X");
                                    }
                                    current += 3;
                                    break;
                                } else {
                                    MetaphAdd("K");
                                    current += 2;
                                    break;
                                }
                            }
                            if (StringAt(current, 2, "CK", "CG", "CQ")) {
                                MetaphAdd("K");
                                current += 2;
                                break;
                            }
                            if (StringAt(current, 2, "CI", "CE", "CY")) {
                                if (StringAt(current, 3, "CIO", "CIE", "CIA")) MetaphAdd("S", "X");
                                else MetaphAdd("S");
                                current += 2;
                                break;
                            }
                            MetaphAdd("K");
                            if (StringAt(current + 1, 2, " C", " Q", " G")) {
                                current += 3;
                            } else if (StringAt(current + 1, 1, "C", "K", "Q")
                                && !StringAt(current + 1, 2, "CE", "CI")) {
                                current += 2;
                            } else {
                                current += 1;
                            }
                            break;

                        case 'D':
                            if (StringAt(current, 2, "DG")) {
                                if (StringAt(current + 2, 1, "I", "E", "Y")) {
                                    MetaphAdd("J");
                                    current += 3;
                                    break;
                                } else {
                                    MetaphAdd("TK");
                                    current += 2;
                                    break;
                                }
                            }
                            if (StringAt(current, 2, "DT", "DD")) {
                                MetaphAdd("T");
                                current += 2;
                                break;
                            }
                            MetaphAdd("T");
                            current += 1;
                            break;

                        case 'F':
                            if (GetAt(current + 1) == 'F') current += 2;
                            else current += 1;
                            MetaphAdd("F");
                            break;

                        case 'G':
                            if (GetAt(current + 1) == 'H') {
                                if (current > 0 && !IsVowel(current - 1)) {
                                    MetaphAdd("K");
                                    current += 2;
                                    break;
                                }
                                if (current < 3) {
                                    if (current == 0) {
                                        if (GetAt(current + 2) == 'I') MetaphAdd("J");
                                        else MetaphAdd("K");
                                        current += 2;
                                        break;
                                    }
                                }
                                if ((current > 1 && StringAt(current - 2, 1, "B", "H", "D"))
                                    || (current > 2 && StringAt(current - 3, 1, "B", "H", "D"))
                                    || (current > 3 && StringAt(current - 4, 1, "B", "H"))) {
                                    current += 2;
                                    break;
                                } else {
                                    if (current > 2
                                        && GetAt(current - 1) == 'U'
                                        && StringAt(current - 3, 1, "C", "G", "L", "R", "T")) {
                                        MetaphAdd("F");
                                    } else if (current > 0 && GetAt(current - 1) != 'I') {
                                        MetaphAdd("K");
                                    }
                                    current += 2;
                                    break;
                                }
                            }
                            if (GetAt(current + 1) == 'N') {
                                if (current == 1 && IsVowel(0) && !SlavoGermanic()) {
                                    MetaphAdd("KN", "N");
                                } else if (!StringAt(current + 2, 2, "EY")
                                    && GetAt(current + 1) != 'Y' && !SlavoGermanic()) {
                                    MetaphAdd("N", "KN");
                                } else {
                                    MetaphAdd("KN");
                                }
                                current += 2;
                                break;
                            }
                            if (StringAt(current + 1, 2, "LI") && !SlavoGermanic()) {
                                MetaphAdd("KL", "L");
                                current += 2;
                                break;
                            }
                            if (current == 0
                                && (GetAt(current + 1) == 'Y'
                                    || StringAt(current + 1, 2, "ES", "EP", "EB", "EL", "EY", "IB", "IL", "IN", "IE", "EI", "ER"))) {
                                MetaphAdd("K", "J");
                                current += 2;
                                break;
                            }
                            if ((StringAt(current + 1, 2, "ER") || GetAt(current + 1) == 'Y')
                                && !StringAt(0, 6, "DANGER", "RANGER", "MANGER")
                                && !StringAt(current - 1, 1, "E", "I")
                                && !StringAt(current - 1, 3, "RGY", "OGY")) {
                                MetaphAdd("K", "J");
                                current += 2;
                                break;
                            }
                            if (StringAt(current + 1, 1, "E", "I", "Y") || StringAt(current - 1, 4, "AGGI", "OGGI")) {
                                if ((StringAt(0, 4, "VAN ", "VON ") || StringAt(0, 3, "SCH"))
                                    || StringAt(current + 1, 2, "ET")) {
                                    MetaphAdd("K");
                                } else if (StringAt(current + 1, 4, "IER ")) {
                                    MetaphAdd("J");
                                } else {
                                    MetaphAdd("J", "K");
                                }
                                current += 2;
                                break;
                            }
                            if (GetAt(current + 1) == 'G') current += 2;
                            else current += 1;
                            MetaphAdd("K");
                            break;

                        case 'H':
                            if ((current == 0 || IsVowel(current - 1)) && IsVowel(current + 1)) {
                                MetaphAdd("H");
                                current += 2;
                            } else {
                                current += 1;
                            }
                            break;

                        case 'J':
                            if (StringAt(current, 4, "JOSE") || StringAt(0, 4, "SAN ")) {
                                if ((current == 0 && GetAt(current + 4) == ' ') || StringAt(0, 4, "SAN ")) {
                                    MetaphAdd("H");
                                } else {
                                    MetaphAdd("J", "H");
                                }
                                current += 1;
                                break;
                            }
                            if (current == 0 && !StringAt(current, 4, "JOSE")) {
                                MetaphAdd("J", "A");
                            } else if (IsVowel(current - 1)
                                && !SlavoGermanic()
                                && (GetAt(current + 1) == 'A' || GetAt(current + 1) == 'O')) {
                                MetaphAdd("J", "H");
                            } else if (current == last) {
                                MetaphAdd("J", " ");
                            } else if (!StringAt(current + 1, 1, "L", "T", "K", "S", "N", "M", "B", "Z")
                                && !StringAt(current - 1, 1, "S", "K", "L")) {
                                MetaphAdd("J");
                            }
                            if (GetAt(current + 1) == 'J') current += 2;
                            else current += 1;
                            break;

                        case 'K':
                            if (GetAt(current + 1) == 'K') current += 2;
                            else current += 1;
                            MetaphAdd("K");
                            break;

                        case 'L':
                            if (GetAt(current + 1) == 'L') {
                                if ((current == length - 3
                                        && StringAt(current - 1, 4, "ILLO", "ILLA", "ALLE"))
                                    || ((StringAt(last - 1, 2, "AS", "OS") || StringAt(last, 1, "A", "O"))
                                        && StringAt(current - 1, 4, "ALLE"))) {
                                    MetaphAdd("L", " ");
                                    current += 2;
                                    break;
                                }
                                current += 2;
                            } else {
                                current += 1;
                            }
                            MetaphAdd("L");
                            break;

                        case 'M':
                            if ((StringAt(current - 1, 3, "UMB")
                                    && (current + 1 == last || StringAt(current + 2, 2, "ER")))
                                || GetAt(current + 1) == 'M') {
                                current += 2;
                            } else {
                                current += 1;
                            }
                            MetaphAdd("M");
                            break;

                        case 'N':
                            if (GetAt(current + 1) == 'N') current += 2;
                            else current += 1;
                            MetaphAdd("N");
                            break;

                        case 'Ñ':
                            current += 1;
                            MetaphAdd("N");
                            break;

                        case 'P':
                            if (GetAt(current + 1) == 'H') {
                                MetaphAdd("F");
                                current += 2;
                                break;
                            }
                            if (StringAt(current + 1, 1, "P", "B")) current += 2;
                            else current += 1;
                            MetaphAdd("P");
                            break;

                        case 'Q':
                            if (GetAt(current + 1) == 'Q') current += 2;
                            else current += 1;
                            MetaphAdd("K");
                            break;

                        case 'R':
                            if (current == last
                                && !SlavoGermanic()
                                && StringAt(current - 2, 2, "IE")
                                && !StringAt(current - 4, 2, "ME", "MA")) {
                                MetaphAdd("", "R");
                            } else {
                                MetaphAdd("R");
                            }
                            if (GetAt(current + 1) == 'R') current += 2;
                            else current += 1;
                            break;

                        case 'S':
                            if (StringAt(current - 1, 3, "ISL", "YSL")) {
                                current += 1;
                                break;
                            }
                            if (current == 0 && StringAt(current, 5, "SUGAR")) {
                                MetaphAdd("X", "S");
                                current += 1;
                                break;
                            }
                            if (StringAt(current, 2, "SH")) {
                                if (StringAt(current + 1, 4, "HEIM", "HOEK", "HOLM", "HOLZ")) MetaphAdd("S");
                                else MetaphAdd("X");
                                current += 2;
                                break;
                            }
                            if (StringAt(current, 3, "SIO", "SIA") || StringAt(current, 4, "SIAN")) {
                                if (!SlavoGermanic()) MetaphAdd("S", "X");
                                else MetaphAdd("S");
                                current += 3;
                                break;
                            }
                            if ((current == 0 && StringAt(current + 1, 1, "M", "N", "L", "W"))
                                || StringAt(current + 1, 1, "Z")) {
                                MetaphAdd("S", "X");
                                if (StringAt(current + 1, 1, "Z")) current += 2;
                                else current += 1;
                                break;
                            }
                            if (StringAt(current, 2, "SC")) {
                                if (GetAt(current + 2) == 'H') {
                                    if (StringAt(current + 3, 2, "OO", "ER", "EN", "UY", "ED", "EM")) {
                                        if (StringAt(current + 3, 2, "ER", "EN")) MetaphAdd("X", "SK");
                                        else MetaphAdd("SK");
                                        current += 3;
                                        break;
                                    } else {
                                        if (current == 0 && !IsVowel(3) && GetAt(3) != 'W') MetaphAdd("X", "S");
                                        else MetaphAdd("X");
                                        current += 3;
                                        break;
                                    }
                                }
                                if (StringAt(current + 2, 1, "I", "E", "Y")) {
                                    MetaphAdd("S");
                                    current += 3;
                                    break;
                                }
                                MetaphAdd("SK");
                                current += 3;
                                break;
                            }
                            if (current == last && StringAt(current - 2, 2, "AI", "OI")) MetaphAdd("", "S");
                            else MetaphAdd("S");
                            if (StringAt(current + 1, 1, "S", "Z")) current += 2;
                            else current += 1;
                            break;

                        case 'T':
                            if (StringAt(current, 4, "TION")) {
                                MetaphAdd("X");
                                current += 3;
                                break;
                            }
                            if (StringAt(current, 3, "TIA", "TCH")) {
                                MetaphAdd("X");
                                current += 3;
                                break;
                            }
                            if (StringAt(current, 2, "TH") || StringAt(current, 3, "TTH")) {
                                if (StringAt(current + 2, 2, "OM", "AM")
                                    || StringAt(0, 4, "VAN ", "VON ")
                                    || StringAt(0, 3, "SCH")) {
                                    MetaphAdd("T");
                                } else {
                                    MetaphAdd("0", "T");
                                }
                                current += 2;
                                break;
                            }
                            if (StringAt(current + 1, 1, "T", "D")) current += 2;
                            else current += 1;
                            MetaphAdd("T");
                            break;

                        case 'V':
                            if (GetAt(current + 1) == 'V') current += 2;
                            else current += 1;
                            MetaphAdd("F");
                            break;

                        case 'W':
                            if (StringAt(current, 2, "WR")) {
                                MetaphAdd("R");
                                current += 2;
                                break;
                            }
                            if (current == 0 && (IsVowel(current + 1) || StringAt(current, 2, "WH"))) {
                                if (IsVowel(current + 1)) MetaphAdd("A", "F");
                                else MetaphAdd("A");
                            }
                            if ((current == last && IsVowel(current - 1))
                                || StringAt(current - 1, 5, "EWSKI", "EWSKY", "OWSKI", "OWSKY")
                                || StringAt(0, 3, "SCH")) {
                                MetaphAdd("", "F");
                                current += 1;
                                break;
                            }
                            if (StringAt(current, 4, "WICZ", "WITZ")) {
                                MetaphAdd("TS", "FX");
                                current += 4;
                                break;
                            }
                            current += 1;
                            break;

                        case 'X':
                            if (!(current == last
                                && (StringAt(current - 3, 3, "IAU", "EAU") || StringAt(current - 2, 2, "AU", "OU")))) {
                                MetaphAdd("KS");
                            }
                            if (StringAt(current + 1, 1, "C", "X")) current += 2;
                            else current += 1;
                            break;

                        case 'Z':
                            if (GetAt(current + 1) == 'H') {
                                MetaphAdd("J");
                                current += 2;
                                break;
                            } else if (StringAt(current + 1, 2, "ZO", "ZI", "ZA")
                                || (SlavoGermanic() && current > 0 && GetAt(current - 1) != 'T')) {
                                MetaphAdd("S", "TS");
                            } else {
                                MetaphAdd("S");
                            }
                            if (GetAt(current + 1) == 'Z') current += 2;
                            else current += 1;
                            break;

                        default:
                            current += 1;
                            break;
                    }
                }
                metaph = primary.ToString();
                metaph2 = alternate ? secondary.ToString() : metaph;
            }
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
