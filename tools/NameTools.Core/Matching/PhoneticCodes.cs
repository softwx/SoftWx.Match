// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>The Double Metaphone and Amphone codes of every word in a <see cref="WordCounts"/>, worked out
    /// once so a search only compares numbers.</summary>
    /// <remarks>Each Double Metaphone code is packed into a <see cref="ulong"/>, 4 bits per character, so two codes are equal
    /// exactly when their numbers are, and an empty code is 0. That limits codes to
    /// <see cref="MaxCodeLength"/> characters. Amphone codes use more letters, so they are packed 8 bits per
    /// character into a <see cref="UInt128"/>, which has the same limit.</remarks>
    public sealed class PhoneticCodes {
        /// <summary>The Double Metaphone code length used until the user picks another.</summary>
        public const int DefaultCodeLength = 6;

        /// <summary>The longest code length that can be packed, for either algorithm.</summary>
        public const int MaxCodeLength = 16;

        // Index + 1 is a character's 4-bit value; 0 marks the end of a code.
        private const string Symbols = "AFHJKLMNPRSTX0";

        private readonly ulong[] _primary;
        private readonly ulong[] _alternate;
        private readonly UInt128[] _amphone;

        private PhoneticCodes(WordCounts counts, int codeLength, int amphoneLength, ulong[] primary, ulong[] alternate, UInt128[] amphone) {
            Counts = counts;
            CodeLength = codeLength;
            AmphoneLength = amphoneLength;
            _primary = primary;
            _alternate = alternate;
            _amphone = amphone;
        }

        /// <summary>The words the codes are for, in the same order as <see cref="WordCounts.Words"/>.</summary>
        public WordCounts Counts { get; }

        /// <summary>The maximum Double Metaphone code length.</summary>
        public int CodeLength { get; }

        /// <summary>The maximum Amphone code length.</summary>
        public int AmphoneLength { get; }

        /// <summary>Whether a number is a usable code length: from 1 to <see cref="MaxCodeLength"/>.</summary>
        /// <param name="length">The length.</param>
        /// <returns><see langword="true"/> if usable.</returns>
        public static bool IsValidLength(int length) => length is >= 1 and <= MaxCodeLength;

        // Throws ArgumentOutOfRangeException if codeLength is outside 1..MaxCodeLength.
        private static void ValidateCodeLength(int codeLength) {
            if (!IsValidLength(codeLength)) {
                throw new ArgumentOutOfRangeException(nameof(codeLength), $"The code length must be from 1 to {MaxCodeLength}.");
            }
        }

        /// <summary>Works out the codes of every word.</summary>
        /// <param name="counts">The words.</param>
        /// <param name="codeLength">The maximum Double Metaphone code length, from 1 to <see cref="MaxCodeLength"/>.</param>
        /// <param name="amphoneLength">The maximum Amphone code length, from 1 to <see cref="MaxCodeLength"/>.</param>
        /// <returns>The codes.</returns>
        /// <exception cref="ArgumentOutOfRangeException">A code length is out of range.</exception>
        public static PhoneticCodes Create(WordCounts counts, int codeLength = DefaultCodeLength,
                int amphoneLength = Amphone.DefaultMaxLength) {
            ArgumentNullException.ThrowIfNull(counts);
            ValidateCodeLength(codeLength);
            ValidateCodeLength(amphoneLength);
            var words = counts.Words;
            var primary = new ulong[words.Count];
            var alternate = new ulong[words.Count];
            var amphone = new UInt128[words.Count];
            Parallel.For(0, words.Count, () => new char[codeLength * 2], (i, _, buffer) => {
                (primary[i], alternate[i]) = Encode(words[i].Word, codeLength, buffer);
                amphone[i] = EncodeAmphone(words[i].Word, amphoneLength);
                return buffer;
            }, _ => { });
            return new PhoneticCodes(counts, codeLength, amphoneLength, primary, alternate, amphone);
        }

        /// <summary>Gets a word's packed Amphone code.</summary>
        /// <param name="word">The word.</param>
        /// <param name="codeLength">The maximum code length, from 1 to <see cref="MaxCodeLength"/>.</param>
        /// <returns>The packed code, 0 if the word has none.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="codeLength"/> is out of range.</exception>
        public static UInt128 EncodeAmphone(string word, int codeLength) {
            ValidateCodeLength(codeLength);
            Span<char> code = stackalloc char[codeLength];
            UInt128 packed = 0;
            foreach (char c in code[..Amphone.Encode(word, code)]) packed = packed << 8 | c;
            return packed;
        }

        /// <summary>Gets a word's packed primary and alternate codes.</summary>
        /// <param name="word">The word.</param>
        /// <param name="codeLength">The maximum code length, from 1 to <see cref="MaxCodeLength"/>.</param>
        /// <returns>The packed codes.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="codeLength"/> is out of range.</exception>
        public static (ulong Primary, ulong Alternate) Encode(string word, int codeLength) {
            ValidateCodeLength(codeLength);
            return Encode(word, codeLength, new char[codeLength * 2]);
        }

        // Encodes word into the caller's scratch buffer and packs both codes into ulongs.
        private static (ulong, ulong) Encode(string word, int codeLength, char[] buffer) {
            Span<char> primary = buffer.AsSpan(0, codeLength), alternate = buffer.AsSpan(codeLength, codeLength);
            DoubleMetaphone.Encode(word, primary, alternate, out int primaryLength, out int alternateLength);
            return (Pack(primary[..primaryLength]), Pack(alternate[..alternateLength]));
        }

        // Packs up to 16 Double Metaphone characters into 4-bit nibbles, MSB-first.
        private static ulong Pack(ReadOnlySpan<char> code) {
            ulong packed = 0;
            for (int i = 0; i < code.Length; i++) {
                int symbol = Symbols.IndexOf(code[i]) + 1;
                packed |= (ulong)(symbol == 0 ? 15 : symbol) << (60 - 4 * i);
            }
            return packed;
        }

        /// <summary>Gets the packed Amphone code of the word at an index of <see cref="WordCounts.Words"/>.</summary>
        /// <param name="index">The index.</param>
        /// <returns>The packed code, 0 if the word has none.</returns>
        public UInt128 AmphoneCode(int index) => _amphone[index];

        /// <summary>Gets the packed Double Metaphone codes of the word at an index of <see cref="WordCounts.Words"/>.</summary>
        /// <param name="index">The index.</param>
        /// <returns>The packed codes.</returns>
        public (ulong Primary, ulong Alternate) this[int index] => (_primary[index], _alternate[index]);

        /// <summary>Compares two words' packed codes, as <see cref="DoubleMetaphone.Match(string, string, int)"/>
        /// does: empty codes match nothing.</summary>
        /// <param name="primary1">One word's primary code.</param>
        /// <param name="alternate1">Its alternate code.</param>
        /// <param name="primary2">The other word's primary code.</param>
        /// <param name="alternate2">Its alternate code.</param>
        /// <returns>The match level.</returns>
        public static DoubleMetaphoneMatch Match(ulong primary1, ulong alternate1, ulong primary2, ulong alternate2) {
            if (primary1 != 0 && primary1 == primary2) return DoubleMetaphoneMatch.Strong;
            if ((primary1 != 0 && primary1 == alternate2) || (alternate1 != 0 && alternate1 == primary2)) return DoubleMetaphoneMatch.Normal;
            if (alternate1 != 0 && alternate1 == alternate2) return DoubleMetaphoneMatch.Minimal;
            return DoubleMetaphoneMatch.None;
        }

        /// <summary>The raw similarity of a match level: 1.0 strong, 0.9 normal, 0.8 minimal, 0 none.</summary>
        /// <param name="level">The level.</param>
        /// <returns>The raw similarity.</returns>
        public static double RawSimilarity(DoubleMetaphoneMatch level) => level switch {
            DoubleMetaphoneMatch.Strong => 1.0,
            DoubleMetaphoneMatch.Normal => 0.9,
            DoubleMetaphoneMatch.Minimal => 0.8,
            _ => 0,
        };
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
