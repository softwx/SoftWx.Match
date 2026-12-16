// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;

namespace SoftWx.Match {
    /// <summary>Encodes name words with the Amphone (American phonetic) algorithm, which gives spellings of a
    /// name that sound alike in American English the same code.</summary>
    /// <remarks>
    /// <para>Amphone is meant for names collected in an English-language setting in the United States, including
    /// the Spanish, German, Arabic and other names common there. It is likely to be less useful the further the
    /// setting is from that.</para>
    /// <para>Each word has one code: its consonant sounds, then one letter for its first vowel if there is room.
    /// So <c>"john"</c> and <c>"jon"</c> give <c>JNO</c>, but <c>"jane"</c> gives <c>JNA</c> and <c>"jean"</c>
    /// gives <c>JNE</c>. Without the vowel, short names that sound nothing alike would share a code.</para>
    /// <list type="bullet">
    /// <item>Consonant sounds are <c>B F H J K L M N P R S T W X</c>. <c>F</c> includes v, <c>J</c> includes
    /// soft g and a y that starts the word, <c>S</c> includes z, <c>T</c> includes d and th, and <c>X</c> is the sh
    /// and ch sounds. <c>H</c> and <c>W</c> are used only at the start of the word.</item>
    /// <item><c>A</c> at the start means the word starts with a vowel.</item>
    /// <item>The vowel at the end is <c>A</c> for a (and er or err before a vowel, as in perry),
    /// <c>E</c> for e, i or y, and <c>O</c> for o, u, au, aw, eu or ew.</item>
    /// </list>
    /// <para>Codes are 5 characters long at most by default. A shorter maximum length gives the start of the
    /// longer code.</para>
    /// <para>Letters are compared without regard to case. Characters other than <c>A</c>–<c>Z</c>, <c>Ç</c>, and
    /// <c>Ñ</c> have no sound, but separate repeated sounds as a vowel does, so give it words normalized with
    /// <c>Transform.NormalizeString</c> or similar, one word at a time. <see langword="null"/> is treated the same
    /// as <c>""</c>.</para>
    /// <para>The methods are thread-safe and have no steady-state heap allocations, except for the string that
    /// <see cref="Encode(string?, int)"/> and <see cref="Encode(ReadOnlySpan{char}, int)"/> return.</para>
    /// <para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para>
    /// </remarks>
    public static class Amphone {
        /// <summary>The default maximum code length, 5.</summary>
        public const int DefaultMaxLength = 5;

        // Total stack buffer, in chars: all of it for the one code in Encode, half for each code in Match.
        // Larger sizes rent from ArrayPool.
        private const int StackLimit = 128;

        /// <summary>Gets a word's Amphone code.</summary>
        /// <param name="word">The word to encode.</param>
        /// <param name="maxLength">The maximum length of the code; a longer code is cut to this length.</param>
        /// <returns>The code, or <c>""</c> when the word has no letters to encode.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is less than 1.</exception>
        public static string Encode(string? word, int maxLength = DefaultMaxLength) => Encode(word.AsSpan(), maxLength);

        /// <inheritdoc cref="Encode(string?, int)"/>
        public static string Encode(ReadOnlySpan<char> word, int maxLength = DefaultMaxLength) {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
            // A code never has more than 2 characters for each character of the word.
            int size = (int)Math.Min(maxLength, 2L * word.Length);
            char[]? rented = null;
            Span<char> code = size <= StackLimit
                ? stackalloc char[StackLimit]
                : (rented = ArrayPool<char>.Shared.Rent(size));
            try {
                int length = Encode(word, code.Slice(0, size));
                return new string(code.Slice(0, length));
            } finally {
                if (rented != null) ArrayPool<char>.Shared.Return(rented);
            }
        }

        /// <summary>Compares two words by their Amphone codes.</summary>
        /// <param name="word1">One word.</param>
        /// <param name="word2">The other word.</param>
        /// <param name="maxLength">The maximum code length.</param>
        /// <returns><see langword="true"/> if the codes are the same. Words without codes (with no letters to
        /// encode) match nothing.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is less than 1.</exception>
        public static bool Match(string? word1, string? word2, int maxLength = DefaultMaxLength)
            => Match(word1.AsSpan(), word2.AsSpan(), maxLength);

        /// <inheritdoc cref="Match(string?, string?, int)"/>
        public static bool Match(ReadOnlySpan<char> word1, ReadOnlySpan<char> word2, int maxLength = DefaultMaxLength) {
            ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 1);
            int size = (int)Math.Min(maxLength, 2L * Math.Max(word1.Length, word2.Length));
            char[]? rented = null;
            Span<char> codes = size <= StackLimit / 2
                ? stackalloc char[StackLimit]
                : (rented = ArrayPool<char>.Shared.Rent(size * 2));
            try {
                Span<char> code1 = codes.Slice(0, size), code2 = codes.Slice(size, size);
                int length1 = Encode(word1, code1), length2 = Encode(word2, code2);
                return length1 > 0 && code1.Slice(0, length1).SequenceEqual(code2.Slice(0, length2));
            } finally {
                if (rented != null) ArrayPool<char>.Shared.Return(rented);
            }
        }

        /// <summary>Writes a word's Amphone code to a character span.</summary>
        /// <param name="word">The word to encode.</param>
        /// <param name="code">Receives the code. Its length is the maximum code length: a longer code is cut to
        /// fit. It must not overlap <paramref name="word"/>.</param>
        /// <returns>The number of characters written to <paramref name="code"/>.</returns>
        public static int Encode(ReadOnlySpan<char> word, Span<char> code) {
            if (word.IsEmpty) return 0;
            int length = 0;
            char previous = '\0';     // the last sound added, or '\0' after a vowel, so "nn" is one N but "nan" is two
            char firstVowel = '\0';

            (char startSound, int i) = EncodeStart(word);
            if (startSound != '\0') Add(code, ref length, ref previous, startSound);
            for (; i < word.Length && length < code.Length; i++) {
                char next = CharAt(word, i + 1);
                char sound;
                switch (Lower(word[i])) {
                    case 'a': case 'e': case 'i': case 'o': case 'u': case 'y':
                        previous = '\0';
                        if (firstVowel == '\0' && !IsSilentVowel(word, i)) firstVowel = VowelClass(word, i);
                        continue;
                    case 'b': sound = 'B'; break;
                    // Pass the EncodeX methods a copy of i: a ref to i itself can keep i on the stack for the whole loop.
                    case 'c': { int pos = i; sound = EncodeC(word, ref pos); i = pos; break; }
                    case 'ç': sound = 'S'; break;
                    case 'd':
                        if (next == 'j' || (next == 'g' && IsFrontVowel(CharAt(word, i + 2)))) {   // rodgers
                            sound = 'J';
                            i++;
                        } else {
                            sound = 'T';
                        }
                        break;
                    case 'f': case 'v': sound = 'F'; break;
                    case 'g': { int pos = i; sound = EncodeG(word, ref pos); i = pos; break; }
                    case 'h': case 'w': continue;   // silent after the start; unlike a vowel, doesn't separate repeated sounds
                    case 'j': sound = 'J'; break;
                    case 'k': case 'q': sound = 'K'; break;
                    case 'l': sound = 'L'; break;
                    case 'm':
                        sound = 'M';
                        if (next == 'b' && i + 2 == word.Length) i++;   // lamb
                        break;
                    case 'n': case 'ñ': sound = 'N'; break;
                    case 'p':
                        if (next == 'h') {
                            sound = 'F';
                            i++;
                        } else if (next is 'b' or 'f' || (next is 's' or 't' && CharAt(word, i - 1) == 'm')) {
                            continue;   // silent: campbell, pfeiffer, thompson
                        } else {
                            sound = 'P';
                        }
                        break;
                    case 'r': sound = 'R'; break;
                    case 's': { int pos = i; sound = EncodeS(word, ref pos); i = pos; break; }
                    case 't': { int pos = i; sound = EncodeT(word, ref pos); i = pos; break; }
                    case 'x':
                        if (next == 'x') continue;
                        // Silent at the end in French: breaux, roux, but not hux
                        if (next == '\0' && CharAt(word, i - 1) == 'u' && IsVowel(CharAt(word, i - 2))) continue;
                        Add(code, ref length, ref previous, 'K');
                        sound = 'S';
                        break;
                    case 'z': sound = next == 'h' ? 'X' : 'S'; break;   // zhao; the h is then silent
                    default:   // not a letter: no sound, but separates repeated sounds as a vowel does
                        previous = '\0';
                        continue;
                }
                if (sound != '\0') Add(code, ref length, ref previous, sound);
            }
            if (firstVowel != '\0' && length < code.Length) code[length++] = firstVowel;
            return length;
        }

        // Encodes the letters that sound different at the start of a word, returning the starting sound
        // (or '\0' if none) and the position of the next letter to encode.
        private static (char Sound, int Start) EncodeStart(ReadOnlySpan<char> word) {
            char first = Lower(word[0]), second = CharAt(word, 1);
            switch (first) {
                case 'a': case 'e': case 'i': case 'o': case 'u':
                    return ('A', 0);                               // the vowel itself is still to be read
                case 'y':
                    return IsVowel(second) ? ('J', 1) : ('A', 0);   // yolanda, but yvette starts with a vowel sound
                case 'g': case 'k':
                    return ('\0', second == 'n' ? 1 : 0);          // gnann, knight
                case 'p':
                    return ('\0', second is 'n' or 's' ? 1 : 0);   // psaila
                case 'h':
                    return IsVowel(second) ? ('H', 1) : ('\0', 1);
                case 'w':
                    return second == 'r' ? ('\0', 1) : ('W', 1);   // wright
                case 'x':
                    return (second == 'i' ? 'J' : 'S', 1);         // ximena, but not xavier
                default:
                    return ('\0', 0);
            }
        }

        // The EncodeX methods return the sound of the letter at i, or '\0' if it is silent, and move i to the last
        // letter that is part of that sound.

        // C: K by default, S before E, I or Y, and X (ch, sh) for most CH, for CCE and CCI, and for ICIA.
        private static char EncodeC(ReadOnlySpan<char> word, ref int i) {
            char before = CharAt(word, i - 1), next = CharAt(word, i + 1), after = CharAt(word, i + 2);
            if (i == 1 && before == 'm' && next is 'e' or 'h' or 'i') return 'K';   // mcewen, mchugh, mciver
            switch (next) {
                case 'h':
                    bool hard = IsHardCH(word, i, before, after);
                    i++;
                    return hard ? 'K' : 'X';
                case 'i' when i == 2 && before == 'a' && after == 'n' && CharAt(word, 0) == 'm':
                    return 'K';                                                     // macintyre
                case 'i' when before == 'i' && after == 'a':
                    return 'X';                                                     // patricia, but not garcia
                case 'e': case 'i': case 'y':
                    return 'S';
                case 'c':
                    if (after is not ('e' or 'i') || before is 'm' or 'a') return 'K';
                    i++;
                    return 'X';                                                     // ricci, but not mccey
                case 'z':
                    i++;
                    return 'S';
                case 'g': case 'k': case 'q':
                    i++;                                                            // beck, mcgee: the next letter is part of the K (so the g in mcgee isn't soft)
                    return 'K';
                default:
                    return 'K';
            }
        }

        // Whether the CH at i has a K sound: christine, michael, zachary.
        private static bool IsHardCH(ReadOnlySpan<char> word, int i, char before, char after) {
            switch (after) {
                case 'l': case 'n': case 'r': case 's': case 't': case 'w':
                    return true;                                                    // chloe, christine, richter
                case 'a' when before is 'i' or 'y':
                    return true;                                                    // michael
                case 'e' when before is 'i' or 'y':
                    return CharAt(word, word.Length - 1) == 'l';                    // micheal, michel, but not michelle
                case 'o' when IsVowel(before) && CharAt(word, i + 3) == 'l':
                    return true;                                                    // nicholas
                case '\0' when before == 'o':
                    return true;                                                    // koch
                case 'e' when before == 'a' && CharAt(word, i + 3) == 'r':
                    return true;                                                    // zachery, bacher
                case 'e' or 'i':
                    return false;                                                   // rachel
                default:
                    if (before != 'a') return false;
                    char start = CharAt(word, i - 2);
                    return !IsVowel(start) && start != 'r';                         // zachary, bach, but not roach or rachael
            }
        }

        // G: K by default, J for soft G, mostly before E, I or Y.
        private static char EncodeG(ReadOnlySpan<char> word, ref int i) {
            char before = CharAt(word, i - 1), next = CharAt(word, i + 1), after = CharAt(word, i + 2);
            bool atEnd = i + 3 >= word.Length;      // at most two letters follow the G
            switch (next) {
                case 'h':
                    i++;
                    // ghent, bergh, meghan, but not vaughan or hugh
                    return !IsVowel(before) || (IsVowel(after) && before != 'u') ? 'K' : '\0';
                case 'g':
                    i++;
                    return 'K';                     // peggy, higgins
                case 'n':
                    return after == '\0' ? '\0' : 'K';       // sign, but not agnes
                case 'l':
                    return after == 'i' && IsVowel(before) ? '\0' : 'K';            // tagliaro
                case 'y':
                    return 'J';
                case 'e':
                    if (after == 't') return 'K';                                   // getz, leget
                    if (i == 0) {                           // geiger, gerhard, but not gene
                        return after is 'b' or 'h' or 'i' || (after == 'r' && CharAt(word, 3) is 'b' or 'h' or 'k') ? 'K' : 'J';
                    }
                    // hagen, nagel, but not angel
                    if (atEnd && (after == 'n' || (after == 'l' && IsVowel(before)))) return 'K';
                    return after == 'r' && CharAt(word, i + 3) == 't' ? 'K' : 'J';   // hagerty
                case 'i':
                    if (i == 0) return after is 'a' or 'm' or 'n' or 'o' or 'r' or 'u' ? 'J' : 'K';             // gina, but not gibson
                    // Always K before IL, for surnames like cargill and magill, though virgil has a J sound.
                    if (after == 'l') return 'K';
                    return after == 'n' && (atEnd || CharAt(word, i + 3) is 'n' or 's') ? 'K' : 'J';   // hagins, but not virginia
                default:
                    return 'K';
            }
        }

        // S: X for SH and SCH, otherwise S.
        private static char EncodeS(ReadOnlySpan<char> word, ref int i) {
            char next = CharAt(word, i + 1), after = CharAt(word, i + 2);
            if (next == 'h') {
                i++;
                return 'X';
            }
            if (next == 'c') {
                if (after == 'h') {
                    i += 2;
                    return 'X';                                                     // schneider
                }
                if (IsFrontVowel(after)) i++;                                       // priscilla
            }
            return next == 's' && after == 'h' ? '\0' : 'S';   // ssh: the second s makes the sound
        }

        // T: T by default (TH too), X for TCH and ITIA, S for TS and TZ.
        private static char EncodeT(ReadOnlySpan<char> word, ref int i) {
            char next = CharAt(word, i + 1), after = CharAt(word, i + 2);
            if (next == 'c' && after == 'h') {
                i += 2;
                return 'X';                                                         // mitchell
            }
            if (next is 's' or 'z') {
                i++;
                return 'S';                                                         // fritz
            }
            if (next == 't' && after is 's' or 'z') return '\0';                    // potts: the second t makes the sound
            return next == 'i' && after == 'a' && CharAt(word, i - 1) == 'i' ? 'X' : 'T';   // letitia
        }

        // Adds a sound to the code, unless it repeats the one before it or the code is full.
        private static void Add(Span<char> code, ref int length, ref char previous, char sound) {
            if (sound == previous) return;
            previous = sound;
            if (length < code.Length) code[length++] = sound;
        }

        // The class of the vowel at i, which real spelling variants of a name seldom differ in.
        private static char VowelClass(ReadOnlySpan<char> word, int i) {
            char next = CharAt(word, i + 1), after = CharAt(word, i + 2);
            return CharAt(word, i) switch {
                'a' or 'e' when next is 'u' or 'w' => 'O',                                      // paul, lewis, reuben
                'a' => 'A',
                'e' when next == 'r' && IsVowel(after == 'r' ? CharAt(word, i + 3) : after) => 'A',   // perry, like parry, but not herrmann
                'e' when next == 'o' && i == 1 && CharAt(word, 0) == 'g' && CharAt(word, 3) == 'r' => 'O',   // george
                'e' or 'i' or 'y' => 'E',
                _ => 'O'
            };
        }

        // Whether the vowel at i isn't a sound of its own: the U in quinn and miguel, and the A in macgill, so that
        // it matches mcgill.
        private static bool IsSilentVowel(ReadOnlySpan<char> word, int i) {
            char before = CharAt(word, i - 1), next = CharAt(word, i + 1);
            return CharAt(word, i) switch {
                'u' => (before == 'q' && IsVowel(next)) || (before == 'g' && next is 'e' or 'i'),
                'a' => i == 1 && before == 'm' && IsMcSpelling(word),
                _ => false
            };
        }

        // Whether a word that starts with MAC or MAK is like one that starts with MC: macgill, mackenzie, and
        // makenna, but not mack, macy, or mach.
        private static bool IsMcSpelling(ReadOnlySpan<char> word) {
            char after = CharAt(word, 3);
            return CharAt(word, 2) switch {
                'c' => after == 'k' ? CharAt(word, 4) == 'e' : after is not ('h' or '\0') && !IsVowel(after),
                'k' => after == 'e' && CharAt(word, 4) == 'n',
                _ => false
            };
        }

        private static bool IsFrontVowel(char c) => c is 'e' or 'i' or 'y';

        private static bool IsVowel(char c) => c is 'a' or 'e' or 'i' or 'o' or 'u' or 'y';

        // The lower-cased character at i (see Lower), or '\0' outside the word.
        private static char CharAt(ReadOnlySpan<char> word, int i) =>
            (uint)i >= (uint)word.Length ? '\0' : Lower(word[i]);

        // Lower-cases ASCII A-Z, Ç and Ñ, leaving everything else unchanged; fast-paths lowercase a-z.
        private static char Lower(char c) {
            if ((uint)(c - 'a') <= 'z' - 'a') return c;
            return c is >= 'A' and <= 'Z' or 'Ç' or 'Ñ' ? (char)(c | 0x20) : c;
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
