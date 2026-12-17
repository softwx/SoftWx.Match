// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>The Double Metaphone and Amphone codes of every word in a <see cref="WordCounts"/>, worked out
    /// once so a search only compares codes.</summary>
    public sealed class PhoneticCodes {
        /// <summary>The Double Metaphone code length used until the user picks another.</summary>
        public const int DefaultCodeLength = 6;

        /// <summary>The longest code length the apps accept, for either algorithm. Few names have longer codes.</summary>
        public const int MaxCodeLength = 16;

        private readonly (string Primary, string Alternate)[] _doubleMetaphone;
        private readonly string[] _amphone;

        private PhoneticCodes(WordCounts counts, int codeLength, int amphoneLength,
                (string Primary, string Alternate)[] doubleMetaphone, string[] amphone) {
            Counts = counts;
            CodeLength = codeLength;
            AmphoneLength = amphoneLength;
            _doubleMetaphone = doubleMetaphone;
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
            if (words.Count == 0) return new PhoneticCodes(counts, codeLength, amphoneLength, [], []);
            (string Primary, string Alternate)[] doubleMetaphone = null!;
            string[] amphone = null!;
            Parallel.Invoke(
                () => doubleMetaphone = EncodeDoubleMetaphone(words, codeLength),
                () => amphone = EncodeAmphone(words, amphoneLength));
            return new PhoneticCodes(counts, codeLength, amphoneLength, doubleMetaphone, amphone);
        }

        /// <summary>Returns codes for the same words with a new Double Metaphone code length, reusing the Amphone codes.</summary>
        /// <param name="codeLength">The maximum Double Metaphone code length, from 1 to <see cref="MaxCodeLength"/>.</param>
        /// <returns>The codes (this instance if <paramref name="codeLength"/> is unchanged).</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="codeLength"/> is out of range.</exception>
        public PhoneticCodes WithCodeLength(int codeLength) {
            ValidateCodeLength(codeLength);
            if (codeLength == CodeLength) return this;
            return new PhoneticCodes(Counts, codeLength, AmphoneLength, EncodeDoubleMetaphone(Counts.Words, codeLength), _amphone);
        }

        /// <summary>Returns codes for the same words with a new Amphone code length, reusing the Double Metaphone codes.</summary>
        /// <param name="amphoneLength">The maximum Amphone code length, from 1 to <see cref="MaxCodeLength"/>.</param>
        /// <returns>The codes (this instance if <paramref name="amphoneLength"/> is unchanged).</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="amphoneLength"/> is out of range.</exception>
        public PhoneticCodes WithAmphoneLength(int amphoneLength) {
            ValidateCodeLength(amphoneLength);
            if (amphoneLength == AmphoneLength) return this;
            return new PhoneticCodes(Counts, CodeLength, amphoneLength, _doubleMetaphone, EncodeAmphone(Counts.Words, amphoneLength));
        }

        // Encodes every word's Double Metaphone codes into stack buffers and deduplicates equal code strings.
        private static (string Primary, string Alternate)[] EncodeDoubleMetaphone(IReadOnlyList<NameWord> words, int codeLength) {
            var codes = new (string, string)[words.Count];
            var lookup = new HashSet<string>(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
            Span<char> primary = stackalloc char[codeLength];
            Span<char> alternate = stackalloc char[codeLength];
            for (int i = 0; i < words.Count; i++) {
                DoubleMetaphone.Encode(words[i].Word, primary, alternate, out int primaryLength, out int alternateLength);
                ReadOnlySpan<char> p = primary[..primaryLength], a = alternate[..alternateLength];
                string primaryCode = Intern(lookup, p);
                string alternateCode = a.SequenceEqual(p) ? primaryCode : Intern(lookup, a);
                codes[i] = (primaryCode, alternateCode);
            }
            return codes;
        }

        // Encodes every word's Amphone code into a stack buffer and deduplicates equal code strings.
        private static string[] EncodeAmphone(IReadOnlyList<NameWord> words, int amphoneLength) {
            var codes = new string[words.Count];
            var lookup = new HashSet<string>(StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
            Span<char> buffer = stackalloc char[amphoneLength];
            for (int i = 0; i < words.Count; i++) {
                int length = Amphone.Encode(words[i].Word, buffer);
                codes[i] = Intern(lookup, buffer[..length]);
            }
            return codes;
        }

        // Returns the shared string instance for code, allocating only when a distinct code is first seen.
        private static string Intern(HashSet<string>.AlternateLookup<ReadOnlySpan<char>> lookup, ReadOnlySpan<char> code) {
            if (code.IsEmpty) return "";
            if (!lookup.TryGetValue(code, out string? existing)) {
                existing = new string(code);
                lookup.Set.Add(existing);
            }
            return existing;
        }

        /// <summary>Gets the Amphone code of the word at an index of <see cref="WordCounts.Words"/>.</summary>
        /// <param name="index">The index.</param>
        /// <returns>The code, empty if the word has none.</returns>
        public string AmphoneCode(int index) => _amphone[index];

        /// <summary>Gets the Double Metaphone codes of the word at an index of <see cref="WordCounts.Words"/>.</summary>
        /// <param name="index">The index.</param>
        /// <returns>The codes, empty if the word has none.</returns>
        public (string Primary, string Alternate) DoubleMetaphoneCodes(int index) => _doubleMetaphone[index];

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
