// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;

namespace SoftWx.Match {
    /// <summary>How closely two words' Double Metaphone codes match, from <see cref="None"/> to
    /// <see cref="Strong"/>.</summary>
    public enum DoubleMetaphoneMatch : byte {
        /// <summary>No code of one word equals a code of the other.</summary>
        None = 0,
        /// <summary>Only the alternate codes are equal.</summary>
        Minimal,
        /// <summary>One word's primary code equals the other word's alternate code.</summary>
        Normal,
        /// <summary>The primary codes are equal.</summary>
        Strong
    }

    /// <summary>Encodes words with Lawrence Philips' Double Metaphone phonetic algorithm, and compares words
    /// by their codes.</summary>
    /// <remarks>
    /// <para>Double Metaphone gives a word a primary code for its most likely pronunciation and an alternate
    /// code for another one, so that words that may sound alike get a code in common: <c>"smith"</c> gives
    /// <c>SM0</c> and <c>XMT</c>, and <c>"schmidt"</c> gives <c>XMT</c> and <c>SMT</c>. Codes use the letters
    /// <c>A F H J K L M N P R S T X</c>, with <c>0</c> (zero) for the <c>th</c> sound, <c>X</c> for the
    /// <c>sh</c> and <c>ch</c> sounds, and <c>A</c> for a vowel at the start of the word. Other vowels are left
    /// out. When a word has only one pronunciation, its alternate code is the same as its primary code.</para>
    /// <para>The codes are the same as those of Philips' original C++ code (C/C++ Users Journal, June 2000),
    /// with Kevin Atkinson's fixes, and of most other implementations. They are 4 characters long at most by
    /// default; longer codes tell more words apart.</para>
    /// <para>Letters are compared without regard to case. Letters other than <c>A</c>–<c>Z</c>, <c>Ç</c>, and
    /// <c>Ñ</c> are skipped, so give it words normalized with <c>Transform.NormalizeString</c> or
    /// similar. Spaces matter to a few rules for names written as several words, such as <c>"san jacinto"</c>
    /// and <c>"mac gregor"</c>. <see langword="null"/> is treated the same as <c>""</c>.</para>
    /// <para>The methods are thread-safe and have no steady-state heap allocations, except for the strings that
    /// <see cref="Encode(string?, int)"/> and <see cref="Encode(ReadOnlySpan{char}, int)"/> return.</para>
    /// <para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para>
    /// </remarks>
    public static class DoubleMetaphone {
        /// <summary>The default maximum code length, 4, as in Philips' original.</summary>
        public const int DefaultMaxLength = 4;

        // Total stack buffer, in chars, shared by all output codes: up to 64 per code in Encode, 32 in Match.
        // Larger sizes rent from ArrayPool.
        private const int StackLimit = 128;

        /// <summary>Gets a word's primary and alternate Double Metaphone codes.</summary>
        /// <param name="word">The word to encode.</param>
        /// <param name="maxLength">The maximum length of each code; longer codes are cut to this length.</param>
        /// <returns>The primary and alternate codes. The alternate code is the same as the primary code when the
        /// word has only one pronunciation. Both are <c>""</c> when the word has no letters to encode.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is less than 1.</exception>
        public static (string Primary, string Alternate) Encode(string? word, int maxLength = DefaultMaxLength)
            => Encode(word.AsSpan(), maxLength);

        /// <inheritdoc cref="Encode(string?, int)"/>
        public static (string Primary, string Alternate) Encode(ReadOnlySpan<char> word, int maxLength = DefaultMaxLength) {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
            // A code never has more than 2 characters for each character of the word.
            int size = (int)Math.Min(maxLength, 2L * word.Length);
            char[]? rented = null;
            Span<char> codes = size <= StackLimit / 2
                ? stackalloc char[StackLimit]
                : (rented = ArrayPool<char>.Shared.Rent(size * 2));
            try {
                Span<char> primary = codes.Slice(0, size), alternate = codes.Slice(size, size);
                Encode(word, primary, alternate, out int primaryLength, out int alternateLength);
                ReadOnlySpan<char> primaryCode = primary.Slice(0, primaryLength), alternateCode = alternate.Slice(0, alternateLength);
                string primaryString = new string(primaryCode);
                return (primaryString, alternateCode.SequenceEqual(primaryCode) ? primaryString : new string(alternateCode));
            } finally {
                if (rented != null) ArrayPool<char>.Shared.Return(rented);
            }
        }

        /// <summary>Writes a word's primary and alternate Double Metaphone codes to character spans.</summary>
        /// <remarks><paramref name="primary"/> and <paramref name="alternate"/> must not overlap each other or <paramref name="word"/>.</remarks>
        /// <param name="word">The word to encode.</param>
        /// <param name="primary">Receives the primary code. Its length is the maximum code length: a longer code
        /// is cut to fit.</param>
        /// <param name="alternate">Receives the alternate code, which is the same as the primary code when the
        /// word has only one pronunciation. Its length is the maximum code length: a longer code is cut to
        /// fit.</param>
        /// <param name="primaryLength">The number of characters written to <paramref name="primary"/>.</param>
        /// <param name="alternateLength">The number of characters written to <paramref name="alternate"/>.</param>
        public static void Encode(ReadOnlySpan<char> word, Span<char> primary, Span<char> alternate,
            out int primaryLength, out int alternateLength) {
            var encoder = new Encoder(word, primary, alternate);
            encoder.Run();
            primaryLength = encoder.PrimaryLength;
            alternateLength = encoder.AlternateLength;
        }

        /// <summary>Compares two words by their Double Metaphone codes.</summary>
        /// <param name="word1">One word.</param>
        /// <param name="word2">The other word.</param>
        /// <param name="maxLength">The maximum code length.</param>
        /// <returns>How closely the codes match. Words without codes (with no letters to encode) match
        /// nothing.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is less than 1.</exception>
        public static DoubleMetaphoneMatch Match(string? word1, string? word2, int maxLength = DefaultMaxLength)
            => Match(word1.AsSpan(), word2.AsSpan(), maxLength);

        /// <inheritdoc cref="Match(string?, string?, int)"/>
        public static DoubleMetaphoneMatch Match(ReadOnlySpan<char> word1, ReadOnlySpan<char> word2, int maxLength = DefaultMaxLength) {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
            int size = (int)Math.Min(maxLength, 2L * Math.Max(word1.Length, word2.Length));
            char[]? rented = null;
            Span<char> codes = size <= StackLimit / 4
                ? stackalloc char[StackLimit]
                : (rented = ArrayPool<char>.Shared.Rent(size * 4));
            try {
                Span<char> primary1 = codes.Slice(0, size), alternate1 = codes.Slice(size, size);
                Span<char> primary2 = codes.Slice(size * 2, size), alternate2 = codes.Slice(size * 3, size);
                Encode(word1, primary1, alternate1, out int primaryLength1, out int alternateLength1);
                Encode(word2, primary2, alternate2, out int primaryLength2, out int alternateLength2);
                return Match(primary1.Slice(0, primaryLength1), alternate1.Slice(0, alternateLength1),
                    primary2.Slice(0, primaryLength2), alternate2.Slice(0, alternateLength2));
            } finally {
                if (rented != null) ArrayPool<char>.Shared.Return(rented);
            }
        }

        /// <summary>Compares two words by Double Metaphone codes already computed, for example by
        /// <see cref="Encode(string?, int)"/>.</summary>
        /// <param name="codes1">One word's primary and alternate codes.</param>
        /// <param name="codes2">The other word's primary and alternate codes.</param>
        /// <returns>How closely the codes match. Empty codes match nothing.</returns>
        public static DoubleMetaphoneMatch Match((string? Primary, string? Alternate) codes1, (string? Primary, string? Alternate) codes2)
            => Match(codes1.Primary.AsSpan(), codes1.Alternate.AsSpan(), codes2.Primary.AsSpan(), codes2.Alternate.AsSpan());

        // Compares two pairs of codes from Strong down to Minimal; empty codes never match.
        private static DoubleMetaphoneMatch Match(ReadOnlySpan<char> primary1, ReadOnlySpan<char> alternate1,
            ReadOnlySpan<char> primary2, ReadOnlySpan<char> alternate2) {
            if (Same(primary1, primary2)) return DoubleMetaphoneMatch.Strong;
            if (Same(primary1, alternate2) || Same(alternate1, primary2)) return DoubleMetaphoneMatch.Normal;
            if (Same(alternate1, alternate2)) return DoubleMetaphoneMatch.Minimal;
            return DoubleMetaphoneMatch.None;

            static bool Same(ReadOnlySpan<char> code1, ReadOnlySpan<char> code2) => code1.Length > 0 && code1.SequenceEqual(code2);
        }

        // Upper-cases only ASCII a-z, ç, and ñ (ignoring culture); other characters are returned unchanged and skipped by the rules.
        private static char ToUpper(char c) => c switch {
            >= 'a' and <= 'z' => (char)(c - ('a' - 'A')),
            'ç' => 'Ç',
            'ñ' => 'Ñ',
            _ => c
        };

        // Applies the rules to a word, converting letters to upper case as they are read. Each Encode... method
        // handles the letter at position i and returns the position of the next letter to encode. Positions past
        // the end of the word read as spaces, as in the original, which pads the word with spaces; positions
        // before the start never match.
        private ref struct Encoder {
            private readonly ReadOnlySpan<char> word;
            private readonly int last;
            private sbyte slavoGermanic; // 0 = unknown, 1 = false, 2 = true
            private readonly Span<char> primary, alternate;
            public int PrimaryLength, AlternateLength;

            public Encoder(ReadOnlySpan<char> word, Span<char> primary, Span<char> alternate) {
                this.word = word;
                last = word.Length - 1;
                this.primary = primary;
                this.alternate = alternate;
                PrimaryLength = AlternateLength = 0;
            }

            // Encodes the whole word, stopping early once both codes are full.
            public void Run() {
                if (word.IsEmpty) return;
                int i = 0;
                if (AtAny(0, "GN|KN|PN|WR|PS")) i = 1;   // silent first letter
                if (ToUpper(word[0]) == 'X') {            // Xavier
                    Add('S');
                    i = 1;
                }
                while (i < word.Length && (PrimaryLength < primary.Length || AlternateLength < alternate.Length)) {
                    switch (ToUpper(word[i])) {
                        case 'A': case 'E': case 'I': case 'O': case 'U': case 'Y':
                            if (i == 0) Add('A');
                            i++;
                            break;
                        case 'B':
                            Add('P');
                            i += CharAt(i + 1) == 'B' ? 2 : 1;
                            break;
                        case 'Ç':
                            Add('S');
                            i++;
                            break;
                        case 'C': i = EncodeC(i); break;
                        case 'D': i = EncodeD(i); break;
                        case 'F':
                            Add('F');
                            i += CharAt(i + 1) == 'F' ? 2 : 1;
                            break;
                        case 'G': i = EncodeG(i); break;
                        case 'H':
                            // Kept only at the start or after a vowel, and before a vowel.
                            if ((i == 0 || IsVowel(i - 1)) && IsVowel(i + 1)) {
                                Add('H');
                                i += 2;
                            } else {
                                i++;
                            }
                            break;
                        case 'J': i = EncodeJ(i); break;
                        case 'K':
                            Add('K');
                            i += CharAt(i + 1) == 'K' ? 2 : 1;
                            break;
                        case 'L': i = EncodeL(i); break;
                        case 'M':
                            Add('M');
                            // dumb, thumb, plumber
                            bool silentB = At(i - 1, "UMB") && (i + 1 == last || At(i + 2, "ER"));
                            i += silentB || CharAt(i + 1) == 'M' ? 2 : 1;
                            break;
                        case 'N':
                            Add('N');
                            i += CharAt(i + 1) == 'N' ? 2 : 1;
                            break;
                        case 'Ñ':
                            Add('N');
                            i++;
                            break;
                        case 'P':
                            if (CharAt(i + 1) == 'H') {
                                Add('F');
                                i += 2;
                            } else {
                                Add('P');
                                i += In(i + 1, "PB") ? 2 : 1;   // Campbell, raspberry
                            }
                            break;
                        case 'Q':
                            Add('K');
                            i += CharAt(i + 1) == 'Q' ? 2 : 1;
                            break;
                        case 'R':
                            // French: Rogier, but not Hochmeier
                            if (i == last && At(i - 2, "IE") && !IsSlavoGermanic() && !AtAny(i - 4, "ME|MA")) Add("", "R");
                            else Add('R');
                            i += CharAt(i + 1) == 'R' ? 2 : 1;
                            break;
                        case 'S': i = EncodeS(i); break;
                        case 'T': i = EncodeT(i); break;
                        case 'V':
                            Add('F');
                            i += CharAt(i + 1) == 'V' ? 2 : 1;
                            break;
                        case 'W': i = EncodeW(i); break;
                        case 'X':
                            // Silent at the end in French: Breaux
                            if (!(i == last && (AtAny(i - 3, "IAU|EAU") || AtAny(i - 2, "AU|OU")))) Add("KS");
                            i += In(i + 1, "CX") ? 2 : 1;
                            break;
                        case 'Z': i = EncodeZ(i); break;
                        default:
                            i++;
                            break;
                    }
                }
            }

            // C: K by default, S before E, I or Y, and X (sh) in Italian forms. CH is left to EncodeCH.
            private int EncodeC(int i) {
                // Germanic: Bacher, Macher, but not Bachi or Bache
                if (i > 1 && !IsVowel(i - 2) && At(i - 1, "ACH")
                    && CharAt(i + 2) != 'I' && (CharAt(i + 2) != 'E' || AtAny(i - 2, "BACHER|MACHER"))) {
                    Add('K');
                    return i + 2;
                }
                if (i == 0 && At(0, "CAESAR")) {
                    Add('S');
                    return i + 2;
                }
                if (At(i, "CHIA")) {   // Chianti
                    Add('K');
                    return i + 2;
                }
                if (At(i, "CH")) return EncodeCH(i);
                if (At(i, "CZ") && !At(i - 2, "WICZ")) {   // Czerny
                    Add('S', 'X');
                    return i + 2;
                }
                if (At(i + 1, "CIA")) {   // focaccia
                    Add('X');
                    return i + 3;
                }
                if (At(i, "CC") && !(i == 1 && ToUpper(word[0]) == 'M')) {   // but not McClellan
                    // Bellocchio, but not Bacchus
                    if (In(i + 2, "IEH") && !At(i + 2, "HU")) {
                        // accident, accede, succeed; or Bacci, Bertucci, and other Italian
                        if ((i == 1 && ToUpper(word[0]) == 'A') || AtAny(i - 1, "UCCEE|UCCES")) Add("KS");
                        else Add('X');
                        return i + 3;
                    }
                    Add('K');
                    return i + 2;
                }
                if (AtAny(i, "CK|CG|CQ")) {
                    Add('K');
                    return i + 2;
                }
                if (AtAny(i, "CI|CE|CY")) {
                    // Italian or English
                    if (AtAny(i, "CIO|CIE|CIA")) Add('S', 'X');
                    else Add('S');
                    return i + 2;
                }
                Add('K');
                if (AtAny(i + 1, " C| Q| G")) return i + 3;   // Mac Caffrey, Mac Gregor
                if (In(i + 1, "CKQ") && !AtAny(i + 1, "CE|CI")) return i + 2;
                return i + 1;
            }

            // CH: K in Greek and Germanic words, otherwise X (ch), usually with K as the other code.
            private int EncodeCH(int i) {
                if (i > 0 && At(i, "CHAE")) {   // Michael
                    Add('K', 'X');
                    return i + 2;
                }
                // Greek roots: chemistry, chorus
                if (i == 0 && AtAny(1, "HARAC|HARIS|HOR|HYM|HIA|HEM") && !At(0, "CHORE")) {
                    Add('K');
                    return i + 2;
                }
                // Germanic, Greek, or otherwise a kh sound: architect but not arch, orchestra, orchid;
                // Wachtler, Wechsler, but not Tichner
                if (IsGermanic() || AtAny(i - 2, "ORCHES|ARCHIT|ORCHID") || In(i + 2, "TS")
                    || ((i == 0 || In(i - 1, "AOUE")) && In(i + 2, "LRNMBHFVW "))) {
                    Add('K');
                } else if (i == 0) {
                    Add('X');
                } else if (At(0, "MC")) {   // McHugh
                    Add('K');
                } else {
                    Add('X', 'K');
                }
                return i + 2;
            }

            // D: T, or J for a soft DG (edge).
            private int EncodeD(int i) {
                if (At(i, "DG")) {
                    if (In(i + 2, "IEY")) {   // edge
                        Add('J');
                        return i + 3;
                    }
                    Add("TK");   // Edgar
                    return i + 2;
                }
                Add('T');
                return AtAny(i, "DT|DD") ? i + 2 : i + 1;
            }

            // G: K by default, J where it may be soft, and the GN and Italian GLI forms. GH is left to EncodeGH.
            private int EncodeG(int i) {
                if (CharAt(i + 1) == 'H') return EncodeGH(i);
                if (CharAt(i + 1) == 'N') {
                    // The original also tests that the letter after G isn't Y, which is always true here.
                    if (i == 1 && IsVowel(0) && !IsSlavoGermanic()) Add("KN", "N");
                    else if (!At(i + 2, "EY") && !IsSlavoGermanic()) Add("N", "KN");   // but not Cagney
                    else Add("KN");
                    return i + 2;
                }
                if (At(i + 1, "LI") && !IsSlavoGermanic()) {   // Tagliaro
                    Add("KL", "L");
                    return i + 2;
                }
                // ges-, gep-, gel-, gie- at the start
                if (i == 0 && (CharAt(1) == 'Y' || AtAny(1, "ES|EP|EB|EL|EY|IB|IL|IN|IE|EI|ER"))) {
                    Add('K', 'J');
                    return i + 2;
                }
                // -ger-, -gy-
                if ((At(i + 1, "ER") || CharAt(i + 1) == 'Y') && !AtAny(0, "DANGER|RANGER|MANGER")
                    && !In(i - 1, "EI") && !AtAny(i - 1, "RGY|OGY")) {
                    Add('K', 'J');
                    return i + 2;
                }
                // Italian: Biaggi
                if (In(i + 1, "EIY") || AtAny(i - 1, "AGGI|OGGI")) {
                    if (IsGermanic() || At(i + 1, "ET")) Add('K');
                    else if (At(i + 1, "IER ")) Add('J');   // French ending
                    else Add('J', 'K');
                    return i + 2;
                }
                Add('K');
                return CharAt(i + 1) == 'G' ? i + 2 : i + 1;
            }

            // GH: K, F (laugh), J (Ghislane), or silent (Hugh), depending on the letters before it.
            private int EncodeGH(int i) {
                if (i > 0 && !IsVowel(i - 1)) {
                    Add('K');
                } else if (i == 0) {
                    Add(CharAt(2) == 'I' ? 'J' : 'K');   // Ghislane, Ghiradelli
                } else if ((i > 1 && In(i - 2, "BHD")) || (i > 2 && In(i - 3, "BHD")) || (i > 3 && In(i - 4, "BH"))) {
                    // Parker's rule, with refinements: Hugh, bough, Broughton
                } else if (i > 2 && ToUpper(word[i - 1]) == 'U' && In(i - 3, "CGLRT")) {
                    Add('F');   // laugh, McLaughlin, cough, Gough, rough, tough
                } else if (ToUpper(word[i - 1]) != 'I') {
                    Add('K');
                }
                return i + 2;
            }

            // J: J, with A as the alternate at the start of a word, and H as the alternate or only code in Spanish names.
            private int EncodeJ(int i) {
                // Obviously Spanish: Jose, San Jacinto
                if (At(i, "JOSE") || At(0, "SAN ")) {
                    if ((i == 0 && CharAt(i + 4) == ' ') || At(0, "SAN ")) Add('H');
                    else Add('J', 'H');
                    return i + 1;
                }
                if (i == 0) Add('J', 'A');   // Yankelovich, Jankelowicz
                else if (IsVowel(i - 1) && In(i + 1, "AO") && !IsSlavoGermanic()) Add('J', 'H');   // Spanish: bajador
                else if (i == last) Add("J", "");
                else if (!In(i + 1, "LTKSNMBZ") && !In(i - 1, "SKL")) Add('J');
                return CharAt(i + 1) == 'J' ? i + 2 : i + 1;
            }

            // L: L, except that a Spanish LL (Cabrillo) is silent in the alternate code.
            private int EncodeL(int i) {
                if (CharAt(i + 1) != 'L') {
                    Add('L');
                    return i + 1;
                }
                // Spanish: Cabrillo, Gallegos
                if ((i == word.Length - 3 && AtAny(i - 1, "ILLO|ILLA|ALLE"))
                    || ((AtAny(last - 1, "AS|OS") || In(last, "AO")) && At(i - 1, "ALLE"))) {
                    Add("L", "");
                } else {
                    Add('L');
                }
                return i + 2;
            }

            // S: S, X (sh) for SH, and silent or double-coded in some French, Italian and Germanic forms. SC is left to
            // EncodeSC.
            private int EncodeS(int i) {
                if (AtAny(i - 1, "ISL|YSL")) return i + 1;   // island, isle, Carlisle, Carlysle
                if (i == 0 && At(0, "SUGAR")) {
                    Add('X', 'S');
                    return i + 1;
                }
                if (At(i, "SH")) {
                    Add(AtAny(i + 1, "HEIM|HOEK|HOLM|HOLZ") ? 'S' : 'X');   // Germanic
                    return i + 2;
                }
                if (AtAny(i, "SIO|SIA")) {   // Italian and Armenian
                    if (IsSlavoGermanic()) Add('S');
                    else Add('S', 'X');
                    return i + 3;
                }
                // German and anglicized: Smith matches Schmidt, Snider matches Schneider. Also Slavic -sz-,
                // although it is pronounced s in Hungarian.
                if ((i == 0 && In(1, "MNLW")) || CharAt(i + 1) == 'Z') {
                    Add('S', 'X');
                    return CharAt(i + 1) == 'Z' ? i + 2 : i + 1;
                }
                if (At(i, "SC")) return EncodeSC(i);
                if (i == last && AtAny(i - 2, "AI|OI")) Add("", "S");   // French: Resnais, Artois
                else Add('S');
                return In(i + 1, "SZ") ? i + 2 : i + 1;
            }

            // SC: S before E, I or Y, otherwise SK; SCH is X (sh), or SK in Dutch words (school).
            private int EncodeSC(int i) {
                if (CharAt(i + 2) == 'H') {   // Schlesinger's rule
                    if (AtAny(i + 3, "OO|ER|EN|UY|ED|EM")) {   // Dutch: school, schooner
                        if (AtAny(i + 3, "ER|EN")) Add("X", "SK");   // Schermerhorn, Schenker
                        else Add("SK");
                    } else if (i == 0 && !IsVowel(3) && CharAt(3) != 'W') {
                        Add('X', 'S');
                    } else {
                        Add('X');
                    }
                } else if (In(i + 2, "IEY")) {
                    Add('S');
                } else {
                    Add("SK");
                }
                return i + 3;
            }

            // T: T, X for TIA, TCH and TION, and 0 (th) for TH except in Germanic words and names like Thomas.
            private int EncodeT(int i) {
                if (At(i, "TION") || AtAny(i, "TIA|TCH")) {
                    Add('X');
                    return i + 3;
                }
                if (At(i, "TH") || At(i, "TTH")) {
                    // Thomas, Thames, or Germanic
                    if (AtAny(i + 2, "OM|AM") || IsGermanic()) Add('T');
                    else Add('0', 'T');
                    return i + 2;
                }
                Add('T');
                return In(i + 1, "TD") ? i + 2 : i + 1;
            }

            // W: usually silent. R for WR, a vowel code at the start of a word, an F alternate after a final vowel and
            // in -EWSKI, -OWSKI and SCH words, and TS or FX for -WICZ and -WITZ.
            private int EncodeW(int i) {
                if (At(i, "WR")) {
                    Add('R');
                    return i + 2;
                }
                if (i == 0 && IsVowel(1)) Add('A', 'F');   // Wasserman matches Vasserman (alternate F); Womo matches Uomo (primary A)
                else if (i == 0 && CharAt(1) == 'H') Add('A');   // Initial WH sounds like a vowel (White, Wheeler): A, with no F alternate
                // Arnow matches Arnoff
                if ((i == last && IsVowel(i - 1)) || AtAny(i - 1, "EWSKI|EWSKY|OWSKI|OWSKY") || At(0, "SCH")) {
                    Add("", "F");
                    return i + 1;
                }
                if (AtAny(i, "WICZ|WITZ")) {   // Polish: Filipowicz
                    Add("TS", "FX");
                    return i + 4;
                }
                return i + 1;
            }

            // Z: S, with TS as an alternate in Italian and Slavic forms, or J for the pinyin ZH.
            private int EncodeZ(int i) {
                if (CharAt(i + 1) == 'H') {   // Chinese pinyin: Zhao
                    Add('J');
                    return i + 2;
                }
                if (AtAny(i + 1, "ZO|ZI|ZA") || (i > 0 && ToUpper(word[i - 1]) != 'T' && IsSlavoGermanic())) Add("S", "TS");
                else Add('S');
                return CharAt(i + 1) == 'Z' ? i + 2 : i + 1;
            }

            // Whether the word starts with a Germanic prefix: "VAN ", "VON ", or "SCH".
            private readonly bool IsGermanic() => AtAny(0, "VAN |VON |SCH");

            // Lazily checks and caches whether the word has Slavic or Germanic markers (W, K, or CZ).
            private bool IsSlavoGermanic() {
                if (slavoGermanic == 0) {
                    slavoGermanic = (word.IndexOfAny("WwKk") >= 0 || word.IndexOf("CZ", StringComparison.OrdinalIgnoreCase) >= 0) ? (sbyte)2 : (sbyte)1;
                }
                return slavoGermanic == 2;
            }

            // The upper-case character at a position, a space past the end, or '\0' before the start.
            private readonly char CharAt(int i) => (uint)i < (uint)word.Length ? ToUpper(word[i]) : i < 0 ? '\0' : ' ';

            // Whether the character at a position is a vowel (Y counts); false outside the word.
            private readonly bool IsVowel(int i) => (uint)i < (uint)word.Length && ToUpper(word[i]) is 'A' or 'E' or 'I' or 'O' or 'U' or 'Y';

            // Whether the character at a position is one of the given characters.
            private readonly bool In(int i, string chars) => i >= 0 && chars.Contains(CharAt(i));

            // Whether the text at a position is any of the given texts, separated by '|'.
            private readonly bool AtAny(int i, string texts) {
                if (i < 0) return false;
                int k = 0; // offset matched so far in the current text, or -1 after a mismatch
                foreach (char c in texts) {
                    if (c == '|') {
                        if (k >= 0) return true;
                        k = 0;
                    } else if (k >= 0) {
                        k = CharAt(i + k) == c ? k + 1 : -1;
                    }
                }
                return k >= 0;
            }

            // Whether the text at a position is the given text.
            private readonly bool At(int i, ReadOnlySpan<char> text) {
                if (i < 0) return false;
                for (int k = 0; k < text.Length; k++) {
                    if (CharAt(i + k) != text[k]) return false;
                }
                return true;
            }

            private void Add(char both) => Add(both, both);

            // Adds one character to each code, cutting each at its maximum length.
            private void Add(char toPrimary, char toAlternate) {
                if (PrimaryLength < primary.Length) primary[PrimaryLength++] = toPrimary;
                if (AlternateLength < alternate.Length) alternate[AlternateLength++] = toAlternate;
            }

            private void Add(string both) => Add(both, both);

            // Adds to each code, cutting each at its maximum length. "" adds nothing.
            private void Add(string toPrimary, string toAlternate) {
                foreach (char c in toPrimary) {
                    if (PrimaryLength < primary.Length) primary[PrimaryLength++] = c;
                }
                foreach (char c in toAlternate) {
                    if (AlternateLength < alternate.Length) alternate[AlternateLength++] = c;
                }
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
