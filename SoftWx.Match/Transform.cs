// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace SoftWx.Match {
    /// <summary>Specifies how ASCII digits (<c>'0'</c>–<c>'9'</c>) are handled by
    /// <see cref="Transform.NormalizeString(string?, DigitHandling)"/>. Digits of other scripts are always kept
    /// unchanged.</summary>
    public enum DigitHandling {
        /// <summary>Preserve ASCII digits (<c>'0'</c>–<c>'9'</c>) unchanged.</summary>
        Keep = 0,
        /// <summary>Remove all ASCII digits.</summary>
        Remove = 1,
        /// <summary>Convert common typo/OCR digits (<c>'0'</c> to <c>'o'</c> and <c>'1'</c> to <c>'l'</c>)
        /// and remove all other digits.</summary>
        CommonTypos = 2,
        /// <summary>Convert all ASCII digits to letter look-alikes
        /// (<c>0→o, 1→l, 2→z, 3→e, 4→a, 5→s, 6→g, 7→t, 8→b, 9→g</c>).</summary>
        AllToLetters = 3
    }

    /// <summary>The Transform class provides thread-safe static and extension methods that
    /// normalize, standardize, or simplify strings and words to support fuzzy matching.</summary>
    /// <remarks>https://github.com/softwx/SoftWx.Match
    /// All methods in this class are stateless and thread-safe. Methods use a per-thread scratch
    /// buffer to avoid intermediate heap allocations, with an <c>ArrayPool&lt;char&gt;</c> fallback
    /// for long inputs.</remarks>
    public static class Transform {
        /// <summary>The major package version in which the output of any <see cref="Transform"/> method
        /// last changed.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Output changes only in major versions, and not every major version changes it. Store this
        /// number with any values built from <see cref="Transform"/> output (such as stored
        /// <see cref="SimplifiedWord(string?)"/> results) and rebuild those values when it changes.</remarks>
        public const int OutputVersion = 4;

        /// <summary>Normalizes a string by folding case, Latin diacritics and letters, digits,
        /// punctuation, and whitespace into lowercase words for fuzzy matching.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Intended for text such as names and addresses, and for preparing input for
        /// <see cref="StandardizeName(string?, bool)"/>, <see cref="SimplifiedWord(string?)"/>,
        /// <c>Levenshtein</c>, and <c>DamerauOSA</c>.
        /// Letters are lowercased. Latin letters are folded to ASCII <c>'a'</c>–<c>'z'</c>: diacritics
        /// are stripped (via Unicode Form D), and non-decomposable Latin letters (such as <c>ß</c>,
        /// <c>æ</c>, <c>œ</c>, <c>ø</c>, <c>ł</c>, <c>đ</c>, <c>þ</c>, <c>ı</c>, <c>ə</c>, <c>ŋ</c>,
        /// <c>ɛ</c>, <c>ɓ</c>) and common typographic ligatures are folded the way names using them are
        /// usually written in English (<c>"Əliyev"</c> to <c>"aliyev"</c>); rarer Latin letters are kept.
        /// Catalan <c>"l·l"</c> stays one word (<c>"Col·lell"</c> to <c>"collell"</c>).
        /// Letters and digits of other scripts (such as Cyrillic, Greek, Arabic, Devanagari, or Chinese)
        /// are kept. Combining marks (such as accents and optional vowel marks) are stripped from Greek,
        /// Cyrillic, Armenian, Hebrew, and Arabic letters, and Greek final sigma becomes <c>σ</c>; marks
        /// that are part of letters in other scripts are kept, in composed form (Unicode Form C).
        /// Whitespace, control characters, ASCII punctuation and symbols (including periods, dashes,
        /// slashes, brackets, <c>#</c>, and <c>&amp;</c>), non-ASCII dashes and ellipses, and common word
        /// separators of other scripts (such as the Arabic comma, Devanagari danda, and ideographic full
        /// stop) are converted to a single ASCII space. Apostrophes, quotation marks, and <c>!</c> are
        /// deleted without inserting a space, as are non-ASCII symbols (such as <c>©</c> and emoji) and
        /// other remaining non-letter characters (including unpaired surrogates and Unicode
        /// noncharacters). Leading, trailing, and repeated spaces are removed.
        /// This method is thread-safe.</remarks>
        /// <param name="text">The string to normalize, or <see langword="null"/>.</param>
        /// <param name="digitHandling">How ASCII digits (<c>'0'</c>–<c>'9'</c>) are handled.
        /// Defaults to <see cref="DigitHandling.Keep"/>.</param>
        /// <returns>The normalized string, <see cref="string.Empty"/> if empty or no characters remain,
        /// or <see langword="null"/> if <paramref name="text"/> is <see langword="null"/>.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="digitHandling"/> is not a
        /// defined <see cref="DigitHandling"/> value.</exception>
        [return: NotNullIfNotNull(nameof(text))]
        public static string? NormalizeString(
            this string? text,
            DigitHandling digitHandling = DigitHandling.Keep) {
            ValidateDigitHandling(digitHandling);
            if (string.IsNullOrEmpty(text)) return text;
            char[] buf = NormalizeToBuffer(text.AsSpan(), text, digitHandling, out int length);
            return ToResult(buf, length, text.AsSpan(), text);
        }

        /// <summary>Standardizes multi-word and compound person-name prefix variants (such as
        /// Arabic theophoric <c>abd</c> names, Dutch/German <c>van der</c>/<c>vander</c>, Romance
        /// <c>de la</c>/<c>dela</c>, and <c>mc</c>/<c>st</c> prefixes) into a consistent form.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Expects pre-normalized lowercase space-separated input (such as the output of
        /// <see cref="NormalizeString(string?, DigitHandling)"/>). The rules match only ASCII words, so
        /// words in other scripts pass through unchanged.
        /// Primarily intended for person names, though it may be applicable to other domains.
        /// Rules are tuned for English-language data entry, while also being useful for non-English
        /// names (such as Hispanic and transliterated Arabic names) in the context of English-speaker
        /// data entry.
        /// Arabic theophoric <c>abd</c> forms (e.g., <c>"abd al rahman"</c>, <c>"abdelrahman"</c>,
        /// <c>"abdurrahman"</c>, <c>"abdirahman"</c>) are canonicalized and split into
        /// <c>"abdul &lt;name&gt;"</c> so the high-value second component stands alone, while
        /// <c>abdullah</c> forms remain a single word. Arabic <c>al</c> and <c>el</c> are never
        /// joined, so the root stands on its own. The unambiguous pre-joined particles (<c>vander</c>,
        /// <c>vanden</c>, <c>vande</c>, <c>vonder</c>, <c>mc</c>, <c>st</c>) are joined to the
        /// following word.
        /// When <paramref name="isFamilyName"/> is <see langword="true"/>, multi-word particles
        /// (<c>van der</c>, <c>van den</c>, <c>van de</c>, <c>von der</c>, <c>de la</c>,
        /// <c>de los</c>, <c>de las</c>) and single-word surname particles (<c>van</c>, <c>von</c>,
        /// <c>de</c>, <c>del</c>, <c>da</c>, <c>di</c>, <c>du</c>, <c>la</c>, <c>le</c>, <c>san</c>,
        /// <c>santa</c>, <c>mac</c>, <c>do</c>, <c>dos</c>, <c>das</c>, <c>dela</c>, <c>delos</c>,
        /// <c>delas</c>, <c>della</c>) are also joined to the following word (e.g., <c>"van der meer"</c>
        /// to <c>"vandermeer"</c>, <c>"van dyke"</c> to <c>"vandyke"</c>). A particle never joins an
        /// <c>abd</c> form, or another particle that has a word of its own to join; that word is handled
        /// on its own (<c>"de abd al rahman"</c> to <c>"de abdul rahman"</c>, and <c>"von la roche"</c>
        /// to <c>"von laroche"</c> in a family name).
        /// Leave <paramref name="isFamilyName"/> as <see langword="false"/> for given names,
        /// full names, or unknown fields so names such as <c>"van william"</c> or
        /// <c>"maria de los angeles"</c> are not joined.
        /// This method is thread-safe.</remarks>
        /// <param name="name">The pre-normalized lowercase name string to standardize, or <see langword="null"/>.</param>
        /// <param name="isFamilyName">If <see langword="true"/>, also join multi-word and single-word
        /// surname particles (such as <c>"de la cruz"</c>, <c>"van dyke"</c>, <c>"dela cruz"</c>) to
        /// the following word. Defaults to <see langword="false"/>.</param>
        /// <returns>The standardized name string, <see cref="string.Empty"/> if empty, or
        /// <see langword="null"/> if <paramref name="name"/> is <see langword="null"/>.</returns>
        [return: NotNullIfNotNull(nameof(name))]
        public static string? StandardizeName(this string? name, bool isFamilyName = false) {
            if (string.IsNullOrEmpty(name)) return name;
            char[] buf = StandardizeToBuffer(name.AsSpan(), isFamilyName, out int length);
            return ToResult(buf, length, name.AsSpan(), name);
        }

        /// <summary>Returns a simplified pseudo-phonetic form of a single word designed to collapse
        /// spelling variants into cohesive buckets while keeping distinct words separate.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method expects a single pre-normalized lowercase word. Its rules are for ASCII letters
        /// (<c>'a'</c>–<c>'z'</c>); other characters pass through unchanged, except that repeated characters
        /// are collapsed to one. Multi-word strings (such as full names)
        /// should be normalized and split into individual words before calling this method.
        /// Primarily intended for person names, though it may be applicable to other domains.
        /// Rules are tuned for English-language data entry, while also being useful for non-English
        /// names (such as Hispanic and transliterated Arabic names) in the context of English-speaker
        /// data entry. This method is thread-safe.</remarks>
        /// <param name="word">The pre-normalized lowercase word to simplify, or <see langword="null"/>.</param>
        /// <returns>The simplified form of <paramref name="word"/>, <see cref="string.Empty"/> if empty,
        /// or <see langword="null"/> if <paramref name="word"/> is <see langword="null"/>.</returns>
        [return: NotNullIfNotNull(nameof(word))]
        public static string? SimplifiedWord(this string? word) {
            if (string.IsNullOrEmpty(word)) return word;
            char[] buf = SimplifyToBuffer(word.AsSpan(), out int length);
            return ToResult(buf, length, word.AsSpan(), word);
        }

        /// <summary>Normalizes a character span by folding case, Latin diacritics and letters, digits,
        /// punctuation, and whitespace into lowercase words for fuzzy matching.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// See <see cref="NormalizeString(string?, DigitHandling)"/> for the rules. This method is
        /// thread-safe.</remarks>
        /// <param name="text">The character span to normalize.</param>
        /// <param name="digitHandling">How ASCII digits (<c>'0'</c>–<c>'9'</c>) are handled.
        /// Defaults to <see cref="DigitHandling.Keep"/>.</param>
        /// <returns>The normalized string, or <see cref="string.Empty"/> if empty or no characters remain.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="digitHandling"/> is not a
        /// defined <see cref="DigitHandling"/> value.</exception>
        public static string NormalizeString(
            this ReadOnlySpan<char> text,
            DigitHandling digitHandling = DigitHandling.Keep) {
            ValidateDigitHandling(digitHandling);
            if (text.IsEmpty) return string.Empty;
            char[] buf = NormalizeToBuffer(text, original: null, digitHandling, out int length);
            return ToResult(buf, length, text, original: null);
        }

        /// <summary>Attempts to write the normalized form of <paramref name="text"/> into
        /// <paramref name="destination"/> with zero heap allocations for ASCII inputs.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// See <see cref="NormalizeString(string?, DigitHandling)"/> for the rules. This method is
        /// thread-safe.</remarks>
        /// <param name="text">The character span to normalize.</param>
        /// <param name="destination">The span to receive the normalized characters.</param>
        /// <param name="charsWritten">When this method returns <see langword="true"/>, the number of
        /// characters written to <paramref name="destination"/>; otherwise <c>0</c>.</param>
        /// <param name="digitHandling">How ASCII digits (<c>'0'</c>–<c>'9'</c>) are handled.
        /// Defaults to <see cref="DigitHandling.Keep"/>.</param>
        /// <returns><see langword="true"/> if <paramref name="destination"/> was large enough to receive
        /// the normalized text; otherwise <see langword="false"/>.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="digitHandling"/> is not a
        /// defined <see cref="DigitHandling"/> value.</exception>
        public static bool TryNormalizeString(
            ReadOnlySpan<char> text,
            Span<char> destination,
            out int charsWritten,
            DigitHandling digitHandling = DigitHandling.Keep) {
            ValidateDigitHandling(digitHandling);
            // Fast path: ASCII input never expands, so write directly when destination can hold the input.
            if (destination.Length >= text.Length && Ascii.IsValid(text)) {
                charsWritten = NormalizeCore(text, destination, digitHandling);
                return true;
            }
            char[] buf = NormalizeToBuffer(text, original: null, digitHandling, out int length);
            return TryCopy(buf, length, destination, out charsWritten);
        }

        /// <summary>Standardizes multi-word and compound person-name prefix variants in a character
        /// span into a consistent form.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Expects pre-normalized lowercase space-separated input. Primarily intended for person
        /// names (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be applicable
        /// to other domains. This method is thread-safe.</remarks>
        /// <param name="name">The pre-normalized lowercase name span to standardize.</param>
        /// <param name="isFamilyName">If <see langword="true"/>, also join multi-word and single-word
        /// surname particles to the following word. Defaults to <see langword="false"/>.</param>
        /// <returns>The standardized name string, or <see cref="string.Empty"/> if empty.</returns>
        public static string StandardizeName(this ReadOnlySpan<char> name, bool isFamilyName = false) {
            if (name.IsEmpty) return string.Empty;
            char[] buf = StandardizeToBuffer(name, isFamilyName, out int length);
            return ToResult(buf, length, name, original: null);
        }

        /// <summary>Attempts to write the standardized form of <paramref name="name"/> into
        /// <paramref name="destination"/> with zero heap allocations.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Expects pre-normalized lowercase space-separated input. Primarily intended for person
        /// names (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be applicable
        /// to other domains. This method is thread-safe.</remarks>
        /// <param name="name">The pre-normalized lowercase name span to standardize.</param>
        /// <param name="destination">The span to receive the standardized characters.</param>
        /// <param name="charsWritten">When this method returns <see langword="true"/>, the number of
        /// characters written to <paramref name="destination"/>; otherwise <c>0</c>.</param>
        /// <param name="isFamilyName">If <see langword="true"/>, also join multi-word and single-word
        /// surname particles to the following word. Defaults to <see langword="false"/>.</param>
        /// <returns><see langword="true"/> if <paramref name="destination"/> was large enough to receive
        /// the standardized name; otherwise <see langword="false"/>.</returns>
        public static bool TryStandardizeName(
            ReadOnlySpan<char> name,
            Span<char> destination,
            out int charsWritten,
            bool isFamilyName = false) {
            // Fast path: write directly when destination can hold the worst-case result.
            if (destination.Length >= GetMaxStandardizedLength(name.Length)) {
                charsWritten = StandardizeCore(name, destination, isFamilyName);
                return true;
            }
            char[] buf = StandardizeToBuffer(name, isFamilyName, out int length);
            return TryCopy(buf, length, destination, out charsWritten);
        }

        /// <summary>Returns a simplified pseudo-phonetic form of a single word span designed to
        /// collapse spelling variants into cohesive buckets while keeping distinct words separate.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method expects a single pre-normalized lowercase word. Its rules are for ASCII letters
        /// (<c>'a'</c>–<c>'z'</c>); other characters pass through unchanged, except that repeated characters
        /// are collapsed to one. Primarily intended for person names
        /// (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be
        /// applicable to other domains. This method is thread-safe.</remarks>
        /// <param name="word">The pre-normalized lowercase word span to simplify.</param>
        /// <returns>The simplified form of <paramref name="word"/>, or <see cref="string.Empty"/> if empty.</returns>
        public static string SimplifiedWord(this ReadOnlySpan<char> word) {
            if (word.IsEmpty) return string.Empty;
            char[] buf = SimplifyToBuffer(word, out int length);
            return ToResult(buf, length, word, original: null);
        }

        /// <summary>Attempts to write the simplified pseudo-phonetic form of a single word span into
        /// <paramref name="destination"/> with zero heap allocations for typical word lengths.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method expects a single pre-normalized lowercase word. Its rules are for ASCII letters
        /// (<c>'a'</c>–<c>'z'</c>); other characters pass through unchanged, except that repeated characters
        /// are collapsed to one. Primarily intended for person names
        /// (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be
        /// applicable to other domains. This method is thread-safe.</remarks>
        /// <param name="word">The pre-normalized lowercase word span to simplify.</param>
        /// <param name="destination">The span to receive the simplified characters. Contents beyond
        /// <paramref name="charsWritten"/> are unspecified (they may be used as working space).</param>
        /// <param name="charsWritten">When this method returns <see langword="true"/>, the number of characters
        /// written to <paramref name="destination"/>; otherwise <c>0</c>.</param>
        /// <returns><see langword="true"/> if <paramref name="destination"/> was large enough to receive
        /// the simplified word; otherwise <see langword="false"/>.</returns>
        public static bool TrySimplifiedWord(ReadOnlySpan<char> word, Span<char> destination, out int charsWritten) {
            // Fast path: write directly when destination can hold the worst-case result plus the
            // ending-rewrite working space (which may overwrite destination beyond charsWritten).
            if (destination.Length >= GetMaxOutputLength(word.Length) + word.Length) {
                charsWritten = SimplifyEntry(word, destination);
                return true;
            }
            char[] buf = SimplifyToBuffer(word, out int length);
            return TryCopy(buf, length, destination, out charsWritten);
        }

        // Copies the result from the scratch buffer into destination if it fits, then releases the buffer.
        private static bool TryCopy(char[] buf, int length, Span<char> destination, out int charsWritten) {
            bool fits = length <= destination.Length;
            if (fits) buf.AsSpan(0, length).CopyTo(destination);
            charsWritten = fits ? length : 0;
            ReleaseBuffer(buf);
            return fits;
        }

        // Per-thread scratch buffer (see GetBuffer) and its fixed size in chars.
        private const int ThreadCacheLength = 512;
        [ThreadStatic]
        private static char[]? tlsBuffer;

        // Threadsafe scratch buffer acquisition: a per-thread 512-char (1 KB) buffer, allocated on first use.
        // Longer requests rent from ArrayPool. Callers release the buffer with ReleaseBuffer (via ToResult or TryCopy).
        private static char[] GetBuffer(int length) {
            if (length <= ThreadCacheLength) return tlsBuffer ??= new char[ThreadCacheLength];
            return ArrayPool<char>.Shared.Rent(length);
        }

        // Returns a rented buffer to ArrayPool (only rented buffers are longer than the thread cache).
        // No try/finally: if a core method ever threw, the rented buffer would just not be returned to
        // the pool, which ArrayPool permits (it is then garbage collected).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ReleaseBuffer(char[] buf) {
            if (buf.Length > ThreadCacheLength) ArrayPool<char>.Shared.Return(buf);
        }

        // Converts the result in the scratch buffer to a string and releases the buffer. Returns original
        // instead of a new string when the result equals the source (original is null for span inputs).
        private static string ToResult(char[] buf, int length, ReadOnlySpan<char> src, string? original) {
            ReadOnlySpan<char> result = buf.AsSpan(0, length);
            string str = (length == 0) ? string.Empty
                : (original != null && result.SequenceEqual(src)) ? original
                : result.ToString();
            ReleaseBuffer(buf);
            return str;
        }

        // The *ToBuffer methods write the transformed text into a scratch buffer sized for the worst case,
        // so the core methods never check capacity. Callers pass the buffer to ToResult or TryCopy.
        private static char[] NormalizeToBuffer(
            ReadOnlySpan<char> src,
            string? original,
            DigitHandling digitHandling,
            out int length) {
            bool hasNonAscii = !Ascii.IsValid(src);
            ReadOnlySpan<char> work = hasNonAscii ? Decompose(src, original) : src;
            char[] buf = GetBuffer(GetMaxNormalizedLength(work.Length, mayExpandLigatures: hasNonAscii));
            length = NormalizeCore(work, buf, digitHandling);
            return buf;
        }

        // Non-ASCII input (the allocating path): Form D splits accented letters into a base letter plus combining
        // marks, which NormalizeCore then drops ("é" -> "e") or keeps. string.Normalize throws ArgumentException
        // for unpaired surrogates (malformed UTF-16) and for the noncharacter U+FFFE (a byte-swapped byte order
        // mark), so only then are they replaced with U+FFFD, which NormalizeCore deletes; valid input pays
        // nothing for the check.
        private static string Decompose(ReadOnlySpan<char> src, string? original) {
            string text = original ?? src.ToString();
            try {
                return text.Normalize(NormalizationForm.FormD);
            } catch (ArgumentException) {
                return ReplaceRejectedChars(text).Normalize(NormalizationForm.FormD);
            }
        }

        // Replaces each char that string.Normalize rejects (an unpaired surrogate or U+FFFE) with U+FFFD.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ReplaceRejectedChars(string text) {
            char[] chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++) {
                if (char.IsHighSurrogate(chars[i]) && i + 1 < chars.Length && char.IsLowSurrogate(chars[i + 1])) {
                    i++;
                } else if (char.IsSurrogate(chars[i]) || chars[i] == '\uFFFE') {
                    chars[i] = '\uFFFD';
                }
            }
            return new string(chars);
        }

        // True if the normalized output keeps combining marks or Hangul jamo, which Recompose joins.
        private static bool NeedsRecompose(ReadOnlySpan<char> output) {
            foreach (Rune rune in output.EnumerateRunes()) {
                if ((rune.Value >= 0x1100 && rune.Value <= 0x11FF) || IsMark(Rune.GetUnicodeCategory(rune))) return true;
            }
            return false;
        }

        // Recomposes the kept combining marks and Hangul jamo in the normalized output (Unicode Form C), so
        // "か" + U+3099 is written as "が" and Korean letters as syllables. The output is already decomposed, so
        // composition only merges chars and the result fits in outBuf.
        private static int Recompose(Span<char> outBuf, int length) {
            string composed = outBuf.Slice(0, length).ToString().Normalize(NormalizationForm.FormC);
            composed.CopyTo(outBuf);
            return composed.Length;
        }

        private static char[] StandardizeToBuffer(ReadOnlySpan<char> src, bool isFamilyName, out int length) {
            char[] buf = GetBuffer(GetMaxStandardizedLength(src.Length));
            length = StandardizeCore(src, buf, isFamilyName);
            return buf;
        }

        private static char[] SimplifyToBuffer(ReadOnlySpan<char> src, out int length) {
            // Room for the output plus the rare ending rewrite's copy of the source (see SimplifyWithEndingPrep).
            char[] buf = GetBuffer(GetMaxOutputLength(src.Length) + src.Length);
            length = SimplifyEntry(src, buf);
            return buf;
        }

        // Rejects undefined DigitHandling values. Public entry points must call this before NormalizeCore,
        // which indexes AsciiMaps by the enum value.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ValidateDigitHandling(DigitHandling digitHandling) {
            if ((uint)digitHandling > (uint)DigitHandling.AllToLetters) {
                ThrowInvalidDigitHandling(digitHandling);
            }
        }

        // Kept out of line so the throw doesn't stop ValidateDigitHandling from being inlined.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowInvalidDigitHandling(DigitHandling digitHandling) {
            throw new ArgumentOutOfRangeException(nameof(digitHandling), digitHandling, "DigitHandling value is not defined.");
        }

        // Scratch size for NormalizeCore output. Worst-case expansion is U+FB03/U+FB04 ('ffi'/'ffl') -> 3 chars
        // for non-ASCII input; ASCII output is never longer than the input.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMaxNormalizedLength(int workLen, bool mayExpandLigatures) {
            return mayExpandLigatures ? workLen * 3 : workLen;
        }

        /// <summary>Writes the normalized characters of <paramref name="source"/> into
        /// <paramref name="outBuf"/> (which must hold at least GetMaxNormalizedLength chars)
        /// and returns the written length.</summary>
        private static int NormalizeCore(
            ReadOnlySpan<char> source,
            Span<char> outBuf,
            DigitHandling digitHandling) {
            ReadOnlySpan<byte> asciiMap = AsciiMaps[(int)digitHandling].AsSpan(0, 128);
            int outLen = 0;
            bool pendingSpace = false;

            // ASCII loop, with no calls so outLen and pendingSpace stay in registers. The first non-ASCII char hands
            // the rest of the source to NormalizeMixed.
            for (int i = 0; i < source.Length; i++) {
                char c = source[i];
                if (c > 127) return NormalizeMixed(source, i, outBuf, asciiMap, outLen, pendingSpace);
                NormalizeAsciiChar(c, asciiMap, outBuf, ref outLen, ref pendingSpace);
            }
            return outLen;
        }

        // Continues NormalizeCore from source[start], the first non-ASCII char, with outLen chars already written
        // and pendingSpace as NormalizeCore left it, and returns the total written length. Kept combining marks
        // and Hangul jamo are recomposed at the end (see Recompose).
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int NormalizeMixed(
            ReadOnlySpan<char> source,
            int start,
            Span<char> outBuf,
            ReadOnlySpan<byte> asciiMap,
            int outLen,
            bool pendingSpace) {
            // Only NormalizeNonAsciiChar writes non-ASCII chars, so Latin text never needs the recompose check
            bool wroteNonAscii = false;
            for (int i = start; i < source.Length; i++) {
                char c = source[i];
                if (c <= 127) {
                    NormalizeAsciiChar(c, asciiMap, outBuf, ref outLen, ref pendingSpace);
                    continue;
                }

                // Accents on Latin letters (a combining diacritical mark right after a char below U+0300), the most
                // common non-ASCII chars after Form D, are dropped first, without a call (see IsKeptMark)
                if (c >= '\u0300' && c <= '\u036F' && i > 0 && source[i - 1] < '\u0300') continue;

                // Fold non-decomposable Latin letters and common typographic ligatures to ASCII
                string? folded = FoldLatin(c);
                if (folded != null) {
                    foreach (char f in folded) Emit(outBuf, ref outLen, ref pendingSpace, f);
                    continue;
                }

                // Fold full-width ASCII (U+FF01..U+FF5E)
                if (c >= '\uFF01' && c <= '\uFF5E') {
                    NormalizeAsciiChar((char)(c - 0xFEE0), asciiMap, outBuf, ref outLen, ref pendingSpace);
                    continue;
                }

                // Catalan "l·l" (a geminated l, as in "Col·lell") stays one word: the middle dot between two l's
                // is deleted, though a middle dot elsewhere separates words
                if (c == '\u00B7' && i > 0 && i + 1 < source.Length
                    && (source[i - 1] | 0x20) == 'l' && (source[i + 1] | 0x20) == 'l') continue;

                if (IsUnicodeSpaceDelimiter(c)) {
                    if (outLen > 0) pendingSpace = true;
                    continue;
                }

                // Any other char is written after room for a pending space. NormalizeNonAsciiChar takes no locals by
                // ref, which would keep outLen and pendingSpace out of registers for the whole loop.
                int at = pendingSpace ? outLen + 1 : outLen;
                int written = NormalizeNonAsciiChar(source, i, outBuf.Slice(at));
                if (written > 0) {
                    if (pendingSpace) {
                        outBuf[outLen] = ' ';
                        pendingSpace = false;
                    }
                    outLen = at + written;
                    wroteNonAscii = true;
                }
            }
            if (wroteNonAscii && NeedsRecompose(outBuf.Slice(0, outLen))) outLen = Recompose(outBuf, outLen);
            return outLen;
        }

        // Writes the normalized form of the non-ASCII char at source[i] (one not handled in NormalizeMixed) to dest
        // and returns the number of chars written (0 if it is deleted). Combining marks are kept only as IsKeptMark
        // says. Any other code point (or surrogate pair) is handled by its Unicode category: kept letters and
        // digits are lowercased, and punctuation, symbols (including emoji), format and private-use chars, and
        // other numbers (such as superscripts and fractions) are deleted.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int NormalizeNonAsciiChar(ReadOnlySpan<char> source, int i, Span<char> dest) {
            char c = source[i];
            // Combining diacritical marks, the accents Form D splits off Latin, Greek, and Cyrillic letters
            if (c >= '\u0300' && c <= '\u036F') {
                if (!IsKeptMark(source, i)) return 0;
                dest[0] = c;
                return 1;
            }

            // The second half of a surrogate pair was written with the first half (Decompose replaced any
            // unpaired surrogate)
            if (char.IsLowSurrogate(c)) return 0;
            Rune.DecodeFromUtf16(source.Slice(i), out Rune rune, out _);
            UnicodeCategory category = Rune.GetUnicodeCategory(rune);
            if (IsKeptLetter(category, rune)) {
                rune = Rune.ToLowerInvariant(rune);
                // Greek final sigma folds to sigma, so "ΝΙΚΟΣ" and "Νίκος" give the same word
                if (rune.Value == '\u03C2') rune = new Rune('\u03C3');
                return rune.EncodeToUtf16(dest);
            }
            return IsMark(category) && IsKeptMark(source, i) ? rune.EncodeToUtf16(dest) : 0;
        }

        // True for the code points NormalizeString keeps: letters (except IsDeletedModifierLetter), non-ASCII
        // digits (kept as is, whatever digitHandling is), and unassigned code points (kept so a letter assigned by
        // a later Unicode version gives the same output) other than the permanent noncharacters (U+FDD0..U+FDEF
        // and the last two code points of each plane, such as U+FFFE), which can never become letters.
        private static bool IsKeptLetter(UnicodeCategory category, Rune rune) => category switch {
            UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber => true,
            UnicodeCategory.OtherNotAssigned =>
                (rune.Value & 0xFFFE) != 0xFFFE && !(rune.Value >= 0xFDD0 && rune.Value <= 0xFDEF),
            UnicodeCategory.ModifierLetter => !IsDeletedModifierLetter(rune.Value),
            _ => false,
        };

        private static bool IsMark(UnicodeCategory category) {
            return category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark;
        }

        // True if the combining mark at source[i] is kept: its base (the nearest earlier code point that isn't a
        // mark) is a kept letter of a script whose marks are part of the letter (such as Devanagari vowel signs or
        // Japanese voicing marks). Marks on Latin, Greek, Cyrillic, Armenian, Hebrew, and Arabic letters (see DropsMarks),
        // and marks without a kept base, are dropped.
        private static bool IsKeptMark(ReadOnlySpan<char> source, int i) {
            ReadOnlySpan<char> before = source.Slice(0, i);
            while (Rune.DecodeLastFromUtf16(before, out Rune rune, out int consumed) == OperationStatus.Done) {
                char c = before[before.Length - consumed];
                // Fast exit for accented ASCII and other Latin letters, whose marks are dropped
                if (c < '\u0300') return false;
                UnicodeCategory category = Rune.GetUnicodeCategory(rune);
                if (!IsMark(category)) {
                    return IsKeptLetter(category, rune) && !DropsMarks(c) && !(c >= '\uFF01' && c <= '\uFF5E');
                }
                before = before.Slice(0, before.Length - consumed);
            }
            return false;
        }

        // Normalizes one ASCII char via the DigitHandling mode's AsciiMaps table: emits the mapped char,
        // marks a pending word break, or deletes it.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void NormalizeAsciiChar(
            char c,
            ReadOnlySpan<byte> asciiMap,
            Span<char> outBuf,
            ref int outLen,
            ref bool pendingSpace) {
            byte mapped = asciiMap[c];
            if (mapped > ' ') {
                Emit(outBuf, ref outLen, ref pendingSpace, (char)mapped);
            } else if (mapped == ' ') {
                if (outLen > 0) pendingSpace = true;
            }
            // else mapped == 0 (', ", `, !, DEL, and digits removed by digitHandling): deleted with no space
        }

        // NormalizeCore output: writes any pending word-separating space, then the character.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Emit(Span<char> outBuf, ref int outLen, ref bool pendingSpace, char c) {
            if (pendingSpace) {
                outBuf[outLen++] = ' ';
                pendingSpace = false;
            }
            outBuf[outLen++] = c;
        }

        // ASCII spelling of a Latin letter that Form D doesn't decompose, or of a typographic ligature;
        // null for any other char. Letters are spelled as names using them are usually written in English
        // (Azerbaijani "Əliyev" as "aliyev").
        private static string? FoldLatin(char c) => c switch {
            '\u00DF' or '\u1E9E' => "ss", // ß ẞ
            '\u00C6' or '\u00E6' => "ae", // Æ æ
            '\u0152' or '\u0153' => "oe", // Œ œ
            '\u00D8' or '\u00F8' => "o", // Ø ø
            '\u0141' or '\u0142' => "l", // Ł ł
            '\u0110' or '\u0111' or '\u00D0' or '\u00F0' => "d", // Đ đ Ð ð
            '\u00DE' or '\u00FE' => "th", // Þ þ
            '\u0131' => "i", // ı (Turkish dotless i)
            '\u0126' or '\u0127' => "h", // Ħ ħ
            '\u0166' or '\u0167' => "t", // Ŧ ŧ
            '\u018F' or '\u0259' => "a", // Ə ə (Azerbaijani)
            '\u0190' or '\u025B' => "e", // Ɛ ɛ (West African open e)
            '\u0186' or '\u0254' => "o", // Ɔ ɔ (West African open o)
            '\u014A' or '\u014B' => "ng", // Ŋ ŋ (Sami, West African)
            '\u01B5' or '\u01B6' => "z", // Ƶ ƶ (Polish ż variant)
            '\u0181' or '\u0253' => "b", // Ɓ ɓ (Hausa)
            '\u018A' or '\u0257' => "d", // Ɗ ɗ (Hausa)
            '\u0198' or '\u0199' => "k", // Ƙ ƙ (Hausa)
            '\u01B3' or '\u01B4' => "y", // Ƴ ƴ (Hausa)
            '\u0132' or '\u0133' => "ij", // Ĳ ĳ (Dutch)
            '\u013F' or '\u0140' => "l", // Ŀ ŀ (Catalan)
            '\u017F' => "s", // ſ (long s)
            '\u0138' => "q", // ĸ (kra, written q since Greenlandic's 1973 spelling reform)
            '\u0149' => "n", // ŉ (Afrikaans 'n)
            '\u01C4' or '\u01C5' or '\u01C6' or '\u01F1' or '\u01F2' or '\u01F3' => "dz", // Ǆ ǅ ǆ Ǳ ǲ ǳ
            '\u01C7' or '\u01C8' or '\u01C9' => "lj", // Ǉ ǈ ǉ
            '\u01CA' or '\u01CB' or '\u01CC' => "nj", // Ǌ ǋ ǌ
            '\uA78B' or '\uA78C' => "", // Ꞌ ꞌ (saltillo, a letter that looks like an apostrophe, deleted like one)
            '\uFB00' => "ff", // ﬀ
            '\uFB01' => "fi", // ﬁ
            '\uFB02' => "fl", // ﬂ
            '\uFB03' => "ffi", // ﬃ
            '\uFB04' => "ffl", // ﬄ
            '\uFB05' or '\uFB06' => "st", // ﬅ ﬆ
            _ => null,
        };

        // Modifier letters deleted like apostrophes: the Spacing Modifier Letters block (such as ʼ, ʻ, ʿ and ʾ,
        // used for apostrophes, the Hawaiian ʻokina, and Arabic ayn and hamza in transliterations) and the
        // Arabic tatweel, which only stretches a word.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsDeletedModifierLetter(int value) {
            return (value >= 0x02B0 && value <= 0x02FF) || value == 0x0640;
        }

        // True for letters of the Latin, Greek, Cyrillic, Armenian, Hebrew and Arabic scripts, whose combining
        // marks (accents, and optional vowel and hamza marks) are dropped. Marks on letters of other scripts are
        // kept. Fixed code point ranges keep this independent of the runtime's Unicode version.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool DropsMarks(char c) {
            return c < '\u0700' // Latin, IPA, Greek, Cyrillic, Armenian, Hebrew, Arabic
                || (c >= '\u0750' && c < '\u0780') // Arabic Supplement
                || (c >= '\u0870' && c < '\u0900') // Arabic Extended-B and -A
                || (c >= '\u1C80' && c < '\u1C90') // Cyrillic Extended-C
                || (c >= '\u1D00' && c < '\u2000') // Phonetic Extensions, Latin Extended Additional, Greek Extended
                || (c >= '\u2C60' && c < '\u2C80') // Latin Extended-C
                || (c >= '\uA640' && c < '\uA6A0') // Cyrillic Extended-B
                || (c >= '\uA720' && c < '\uA800') // Latin Extended-D
                || (c >= '\uAB30' && c < '\uAB70') // Latin Extended-E
                || (c >= '\uFB00' && c < '\uFF00'); // Latin ligatures, Hebrew and Arabic presentation forms
        }

        // Per-DigitHandling 128-byte ASCII lookup tables:
        //   > ' ' : emit this char (lowercased letter or kept/mapped digit)
        //   == ' ': word-separating delimiter
        //   == 0  : delete with no space
        private static readonly byte[][] AsciiMaps = BuildAsciiMaps();

        // Builds AsciiMaps once at startup from the ASCII rules: letters lowercase, digits per DigitHandling,
        // control chars and punctuation become word breaks except ', ", `, ! and DEL, which are deleted.
        // Builds one table per DigitHandling value (Keep, Remove, CommonTypos, AllToLetters); update the
        // mode count if a value is added.
        private static byte[][] BuildAsciiMaps() {
            // Letter each digit '0'..'9' becomes ('\0' removes it): CommonTypos fixes only 0 -> o and 1 -> l,
            // AllToLetters maps every digit to the letter it most resembles
            const string commonTyposDigits = "ol\0\0\0\0\0\0\0\0";
            const string allToLettersDigits = "olzeasgtbg";
            byte[][] maps = new byte[4][];
            for (int mode = 0; mode < 4; mode++) {
                byte[] map = new byte[128];
                for (int c = 0; c < 128; c++) {
                    if (c >= 'a' && c <= 'z') {
                        map[c] = (byte)c;
                    } else if (c >= 'A' && c <= 'Z') {
                        map[c] = (byte)(c + ('a' - 'A'));
                    } else if (c >= '0' && c <= '9') {
                        map[c] = (DigitHandling)mode switch {
                            DigitHandling.Keep => (byte)c,
                            DigitHandling.CommonTypos => (byte)commonTyposDigits[c - '0'],
                            DigitHandling.AllToLetters => (byte)allToLettersDigits[c - '0'],
                            _ => 0, // DigitHandling.Remove
                        };
                    } else if (c <= ' ' || (c != '\'' && c != '"' && c != '`' && c != '!' && c != '\u007F')) {
                        map[c] = (byte)' ';
                    }
                }
                maps[mode] = map;
            }
            return maps;
        }

        // Non-ASCII chars that separate words (Unicode whitespace, dashes, bullets, guillemets, inverted
        // punctuation, and common separators of other major scripts); NormalizeCore turns them into a single
        // space like ASCII delimiters.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsUnicodeSpaceDelimiter(char c) {
            if (char.IsWhiteSpace(c)) return true;
            // Unicode hyphens/dashes (U+2010..U+2015, U+2212) and common separators
            if (c >= '\u2010' && c <= '\u2015') return true;
            // One-dot leader, two-dot leader, and ellipsis (U+2024..U+2026), like ASCII "..."
            if (c >= '\u2024' && c <= '\u2026') return true;
            return c == '\u2212' // − minus sign
                || c == '\u00B7' // · middle dot
                || c == '\u2022' // • bullet
                || c == '\u00AB' // « left guillemet
                || c == '\u00BB' // » right guillemet
                || c == '\u00A1' // ¡ inverted exclamation
                || c == '\u00BF' // ¿ inverted question
                || c == '\u05BE' // ־ Hebrew maqaf (hyphen)
                || c == '\u060C' // ، Arabic comma
                || c == '\u061B' // ؛ Arabic semicolon
                || c == '\u061F' // ؟ Arabic question mark
                || c == '\u06D4' // ۔ Arabic full stop (Urdu)
                || c == '\u0964' || c == '\u0965' // । ॥ danda and double danda (Hindi, Bengali, Punjabi, ...)
                || (c >= '\u1361' && c <= '\u1366') // ፡ ። ፣ ፤ ፥ ፦ Ethiopic wordspace and punctuation (Amharic)
                || c == '\u3001' || c == '\u3002' // 、 。 ideographic comma and full stop
                || (c >= '\u3008' && c <= '\u3011') // 〈 〉 《 》 「 」 『 』 【 】 CJK brackets
                || c == '\u30FB' // ・ katakana middle dot (separates the parts of foreign names in Japanese)
                || (c >= '\uFF61' && c <= '\uFF65'); // ｡ ｢ ｣ ､ ･ halfwidth CJK punctuation
        }

        // Scratch size for StandardizeCore output. Fastest growth is +2 chars per >=7-char token
        // ("abdihaq" -> "abdul haq"), so output never exceeds 1.5x + 4; don't tighten this without
        // rechecking the abd rules.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMaxStandardizedLength(int srcLen) {
            return srcLen + (srcLen >> 1) + 4;
        }

        /// <summary>Standardizes pre-normalized lowercase space-separated name tokens from
        /// <paramref name="source"/> into <paramref name="outBuf"/> (which must hold at least
        /// GetMaxStandardizedLength chars) and returns the written length.</summary>
        private static int StandardizeCore(ReadOnlySpan<char> source, Span<char> outBuf, bool isFamilyName) {
            int srcLen = source.Length;
            int outLen = 0;
            int pos = 0;

            while (pos < srcLen) {
                ReadOnlySpan<char> t0 = NextToken(source, pos, out int after0);
                if (t0.Length == 0) break;

                // 1. Arabic theophoric "abd" / transposed "adb" forms (always evaluated first)
                if (IsAbdForm(t0)) {
                    // Only "abd", a standalone article prefix ("abdul", "abdoul"), or a sun-letter prefix ("abdur",
                    // "abdush") can combine with the next word, so longer tokens never need it
                    int after1 = after0;
                    ReadOnlySpan<char> t1 = (t0.Length <= 6) ? NextToken(source, after0, out after1) : ReadOnlySpan<char>.Empty;
                    int after2 = after1;
                    ReadOnlySpan<char> t2 = (t0.Length == 3 && t1.Length > 0) ? NextToken(source, after1, out after2) : ReadOnlySpan<char>.Empty;
                    if (TryAppendArabicAbd(t0, t1, t2, outBuf, ref outLen, out int tokensConsumed)) {
                        pos = (tokensConsumed == 3) ? after2 : ((tokensConsumed == 2) ? after1 : after0);
                        continue;
                    }
                }

                // 2. Particle joins (only possible when more text follows and t0 is 2..6 chars)
                if (after0 < srcLen && t0.Length is >= 2 and <= 6 && IsParticle(t0, isFamilyName)) {
                    ReadOnlySpan<char> t1 = NextToken(source, after0, out int after1);
                    // Dutch/German & Romance 3-token compounds ("van der", "de la"); van/von/de are particles only
                    // in a surname, because in a given or full name they can be part of a given name
                    // ("maria de los angeles")
                    bool isPair = t0 switch {
                        "van" => t1 is "der" or "den" or "de",
                        "von" => t1 is "der",
                        "de" => t1 is "la" or "los" or "las",
                        _ => false,
                    };
                    // A particle never joins an abd form, or another particle it doesn't form a pair with and that
                    // has a word of its own to join; that word is then handled on its own ("de abd al rahman" ->
                    // "de abdul rahman", "von la roche" -> "von laroche", but "della santa" -> "dellasanta")
                    if (t1.Length >= 2 && IsJoinableWord(t1, isPair, source, after1)) {
                        // 3-token compound particles
                        if (isPair) {
                            ReadOnlySpan<char> t2 = NextToken(source, after1, out int after2);
                            if (t2.Length >= 2 && IsJoinableWord(t2, isPair: false, source, after2)) {
                                AppendWord(outBuf, ref outLen, t0);
                                Append(outBuf, ref outLen, t1);
                                Append(outBuf, ref outLen, t2);
                                pos = after2;
                                continue;
                            }
                        }
                        // 2-token join
                        AppendWord(outBuf, ref outLen, t0);
                        Append(outBuf, ref outLen, t1);
                        pos = after1;
                        continue;
                    }
                }

                // Default: emit token as-is
                AppendWord(outBuf, ref outLen, t0);
                pos = after0;
            }

            return outLen;
        }

        // True for an Arabic theophoric "abd" or transposed "adb" form ("abd", "abdul", "abdelrahman", ...).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsAbdForm(ReadOnlySpan<char> t) {
            return t.Length >= 3 && t[0] == 'a' && ((t[1] == 'b' && t[2] == 'd') || (t[1] == 'd' && t[2] == 'b'));
        }

        // True if t is a surname particle that joins the following word: the unambiguous pre-joined particles
        // (vander, mc, st, ...) always, surname-only particles (van, von, de, da, del, la, ...) only in family names.
        private static bool IsParticle(ReadOnlySpan<char> t, bool isFamilyName) => t switch {
            // Unambiguous pre-joined Dutch/German particles & mc/st (always safe)
            "vander" or "vanden" or "vande" or "vonder" or "mc" or "st" => true,
            // Surname-only particles. Arabic al/el are never joined, so the root stands alone
            "van" or "von" or "de" or "da" or "di" or "du" or "la" or "le" or "del" or "san" or "mac" or "do"
              or "dos" or "das" or "dela" or "delos" or "delas" or "della" or "santa" => isFamilyName,
            _ => false,
        };

        // True if a particle may join word t, which ends at source[end]: t isn't an abd form (left for the abd rules),
        // an Arabic al/el (always a separate word), or another particle, unless it completes a compound pair with the
        // particle before it ("la" after "de") or has no word of 2+ chars after it to join ("santa" in "della santa").
        private static bool IsJoinableWord(ReadOnlySpan<char> t, bool isPair, ReadOnlySpan<char> source, int end) {
            if (IsAbdForm(t) || t is "al" or "el") return false;
            return isPair || NextToken(source, end, out _).Length < 2 || !IsParticle(t, isFamilyName: true);
        }

        /// <summary>Attempts to handle Arabic theophoric <c>abd</c> / transposed <c>adb</c> tokens.
        /// Returns <c>true</c> (after appending the standardized form) if handled.</summary>
        private static bool TryAppendArabicAbd(
            ReadOnlySpan<char> t0,
            ReadOnlySpan<char> t1,
            ReadOnlySpan<char> t2,
            Span<char> outBuf,
            ref int outLen,
            out int tokensConsumed) {
            tokensConsumed = 0;
            bool isTransposed = (t0[1] == 'd');
            int len0 = t0.Length;

            // Case A: Exact "abd" (or transposed "adb" followed by an Arabic article)
            if (len0 == 3) {
                if (t1.Length == 0) return false;

                // "abd allah" -> "abdullah"
                if (t1 is "allah") {
                    tokensConsumed = 2;
                    AppendWord(outBuf, ref outLen, "abdullah");
                    return true;
                }

                // "abd" + moon article ("al", "el", "ul", "ol", "oul", etc.; see IsMoonArticle)
                if (IsMoonArticle(t1)) {
                    if (t2 is "lah" or "allah") {
                        tokensConsumed = 3;
                        AppendWord(outBuf, ref outLen, "abdullah");
                        return true;
                    }
                    if (t2 is "la") {
                        tokensConsumed = 3;
                        AppendWord(outBuf, ref outLen, "abdulla");
                        return true;
                    }
                    tokensConsumed = 2;
                    AppendWord(outBuf, ref outLen, "abdul");
                    return true;
                }

                // "abd" + assimilated sun-letter article matching t2's initial consonant ("abd ar rahman" -> "abdul rahman")
                if (t2.Length > 0 && IsSunArticleMatching(t1, t2)) {
                    tokensConsumed = 2;
                    AppendWord(outBuf, ref outLen, "abdul");
                    return true;
                }

                // "abd" + article glued onto "lah" ("abd ellah" -> "abdullah"). Other words are left whole,
                // because splitting off what looks like an article could break a non-Arabic name ("abd albert").
                int artLen = GetMoonArticlePrefixLength(t1);
                if (artLen > 0 && TryAppendAbdullah(t1.Slice(artLen), outBuf, ref outLen)) {
                    tokensConsumed = 2;
                    return true;
                }
                return false;
            }

            // Case B: "abd" + joined moon article ("abdul", "abdel", "abdal", "abdil", "abdol", "abdoul", "abdool",
            // "abdoel", incl. transposed "adb*")
            int prefixArtLen = GetMoonArticlePrefixLength(t0.Slice(3));
            if (prefixArtLen > 0) {
                int fullPrefixLen = 3 + prefixArtLen;
                if (len0 == fullPrefixLen) {
                    // Standalone prefix ("abdul", "abdel", "abdol", "abdool", etc.)
                    if (t1 is "lah" or "allah") {
                        tokensConsumed = 2;
                        AppendWord(outBuf, ref outLen, "abdullah");
                        return true;
                    }
                    if (t1 is "la") {
                        tokensConsumed = 2;
                        AppendWord(outBuf, ref outLen, "abdulla");
                        return true;
                    }
                    tokensConsumed = 1;
                    AppendWord(outBuf, ref outLen, "abdul");
                    return true;
                }

                // Concatenated "abd<article><rem>"
                ReadOnlySpan<char> rem = t0.Slice(fullPrefixLen);
                if (TryAppendAbdullah(rem, outBuf, ref outLen)) {
                    tokensConsumed = 1;
                    return true;
                }
                if ((rem.Length >= 4 && !EndsWithSlavicPatronymic(rem)) || IsShortDivineName(rem)) {
                    tokensConsumed = 1;
                    AppendWord(outBuf, ref outLen, "abdul");
                    AppendWord(outBuf, ref outLen, rem);
                    return true;
                }
                // Short non-Abdullah tail (len <= 3) or patronymic surname: preserve word as-is (fixing adb->abd if transposed)
                if (isTransposed) {
                    tokensConsumed = 1;
                    AppendWord(outBuf, ref outLen, "abd");
                    Append(outBuf, ref outLen, t0.Slice(3));
                    return true;
                }
                return false;
            }

            // Remaining rules apply only to non-transposed "abd*"
            if (isTransposed) return false;

            // Case C: Sun-letter prefix before space ("abdur rahman", "abdus salam", "abdush shakur", "abdun nasir"),
            // or "abdur"/"abdus" as a separate word before any word or none ("abdur karim"; a separate "abdun" is
            // left alone because it's its own name, Abdun)
            if (t0 is "abdur" or "abdus" || (t1.Length > 0 && IsSunArticleMatching(t0.Slice(3), t1))) {
                tokensConsumed = 1;
                AppendWord(outBuf, ref outLen, "abdul");
                return true;
            }

            // Case D: Concatenated sun-letter assimilation: "abd[aeu]CC<tail>" (e.g. "abdurrahman", "abdussalam")
            if (len0 >= 8 && (t0[3] == 'a' || t0[3] == 'e' || t0[3] == 'u')) {
                char c4 = t0[4];
                if (c4 == t0[5] && (c4 == 'r' || c4 == 's' || c4 == 'n' || c4 == 't' || c4 == 'd' || c4 == 'z')) {
                    ReadOnlySpan<char> rem = t0.Slice(5);
                    if ((rem.Length >= 4 && !EndsWithSlavicPatronymic(rem)) || IsShortDivineName(rem)) {
                        tokensConsumed = 1;
                        AppendWord(outBuf, ref outLen, "abdul");
                        AppendWord(outBuf, ref outLen, rem);
                        return true;
                    }
                }
                // "abdushshakur" -> "abdul shakur"
                if (len0 >= 10 && t0.Slice(4).StartsWith("shsh")) {
                    ReadOnlySpan<char> rem = t0.Slice(6);
                    if (!EndsWithSlavicPatronymic(rem)) {
                        tokensConsumed = 1;
                        AppendWord(outBuf, ref outLen, "abdul");
                        AppendWord(outBuf, ref outLen, rem);
                        return true;
                    }
                }
            }

            // Case E: Joined "abdu<rem>" (article/consonant dropped, e.g. "abdurahman", "abdurhman", "abduwahab"),
            // West African "abdou<rem>" (e.g. "abdourahman"), and East African "abdi<rem>" (e.g. "abdirahman", "abdikadir").
            // Guard English "abduct*" and Slavic patronymics; short tails (len <= 3, e.g. "abdiel", "abdias") stay
            // untouched unless they are short divine names ("abdihaq", "abdurab").
            int rootStart = (t0[3] == 'u' || t0[3] == 'i') ? 4 : (t0[3] == 'o' && len0 > 4 && t0[4] == 'u') ? 5 : 0;
            if (rootStart > 0) {
                ReadOnlySpan<char> rem = t0.Slice(rootStart);
                bool isEnglishAbduct = (t0[3] == 'u' && rem.StartsWith("ct"));
                if ((rem.Length >= 4 && !isEnglishAbduct && !EndsWithSlavicPatronymic(rem)) || IsShortDivineName(rem)) {
                    tokensConsumed = 1;
                    AppendWord(outBuf, ref outLen, "abdul");
                    AppendWord(outBuf, ref outLen, rem);
                    return true;
                }
            }

            return false;
        }

        // Handles the "lah" root left after an abd + article prefix: "lah"/"ah"/"allah" give "abdullah", "la" gives
        // "abdulla", and longer "lah..." words stay whole after "abdul" ("abdullahi"). Returns false otherwise.
        private static bool TryAppendAbdullah(ReadOnlySpan<char> rem, Span<char> outBuf, ref int outLen) {
            if (rem is "lah" or "ah" or "allah") {
                AppendWord(outBuf, ref outLen, "abdullah");
                return true;
            }
            if (rem is "la") {
                AppendWord(outBuf, ref outLen, "abdulla");
                return true;
            }
            // Keep Abdullah derivatives such as "abdullahi" as a single word
            if (rem.StartsWith("lah")) {
                AppendWord(outBuf, ref outLen, "abdul");
                Append(outBuf, ref outLen, rem);
                return true;
            }
            return false;
        }

        // Moon article spellings after "abd", including the Persian/Turkish "ol", French "oul",
        // South Asian "ool", and Dutch/Indonesian "oel" forms.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsMoonArticle(ReadOnlySpan<char> s) =>
            s is "al" or "el" or "ul" or "il" or "ol" or "oul" or "ool" or "oel";

        // Length of a moon article joined to the start of s (see IsMoonArticle), or 0 if none.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMoonArticlePrefixLength(ReadOnlySpan<char> s) {
            if (s.Length >= 2 && s[1] == 'l' && (s[0] == 'a' || s[0] == 'e' || s[0] == 'u' || s[0] == 'i' || s[0] == 'o')) {
                return 2;
            }
            if (s.StartsWith("oul") || s.StartsWith("ool") || s.StartsWith("oel")) {
                return 3;
            }
            return 0;
        }

        // Three-letter divine names, which are otherwise too short to split from a joined "abdul" prefix.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsShortDivineName(ReadOnlySpan<char> s) =>
            s is "haq" or "hak" or "hay" or "hai" or "rab";

        // True if article is an assimilated sun-letter article matching the next word's first consonant:
        // "ar" + "rahman", "as" + "salam", or the two-letter "ash" + "shakur" forms.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsSunArticleMatching(ReadOnlySpan<char> article, ReadOnlySpan<char> nextWord) {
            if (nextWord.Length == 0) return false;
            if (article.Length == 2 && (article[0] == 'a' || article[0] == 'e' || article[0] == 'u')) {
                char c = article[1];
                return c == nextWord[0] && (c == 'r' || c == 's' || c == 'n' || c == 't' || c == 'd' || c == 'z');
            }
            // Two-letter sun letters: "ash shakur", "ath thani", "adh dhahir"
            if (article.Length == 3 && (article[0] == 'a' || article[0] == 'u') && article[2] == 'h') {
                char c = article[1];
                return (c == 's' || c == 't' || c == 'd') && nextWord.Length >= 2 && nextWord[0] == c && nextWord[1] == 'h';
            }
            return false;
        }

        // Slavic patronymic surname endings: -ov/-ev and -ova/-eva, their Polish/German spellings
        // -ow/-ew and -owa/-ewa, and South Slavic -ic (normalized from -ić).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool EndsWithSlavicPatronymic(ReadOnlySpan<char> s) {
            int len = s.Length;
            return (len >= 3 && (s[len - 2] == 'o' || s[len - 2] == 'e') && (s[len - 1] == 'v' || s[len - 1] == 'w'))
                || (len >= 4 && (s[len - 3] == 'o' || s[len - 3] == 'e') && (s[len - 2] == 'v' || s[len - 2] == 'w') && s[len - 1] == 'a')
                || (len >= 3 && s[len - 2] == 'i' && s[len - 1] == 'c');
        }

        // Returns the next space-separated word at or after start (empty if none) and sets nextPos just past it.
        private static ReadOnlySpan<char> NextToken(ReadOnlySpan<char> source, int start, out int nextPos) {
            int len = source.Length;
            int i = start;
            while (i < len && source[i] == ' ') i++;
            if (i >= len) {
                nextPos = len;
                return ReadOnlySpan<char>.Empty;
            }
            int tokStart = i;
            while (i < len && source[i] != ' ') i++;
            nextPos = i;
            return source.Slice(tokStart, i - tokStart);
        }

        // StandardizeCore output: starts a new word (with a separating space unless it is the first).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AppendWord(Span<char> outBuf, ref int outLen, ReadOnlySpan<char> word) {
            if (outLen > 0) outBuf[outLen++] = ' ';
            Append(outBuf, ref outLen, word);
        }

        // Appends characters with no separator (e.g. joining a particle onto the following word).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void Append(Span<char> outBuf, ref int outLen, ReadOnlySpan<char> chars) {
            chars.CopyTo(outBuf.Slice(outLen));
            outLen += chars.Length;
        }

        // Scratch size for SimplifyCore output. Worst-case expansion is non-initial 'x' -> "ks" (cannot repeat
        // consecutively due to dedup), plus leading "mc" -> "mac" (+1) and eeEnd (+1). Using srcLen * 2 + 2
        // is always safe.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMaxOutputLength(int srcLen) {
            return (srcLen * 2) + 2;
        }

        // Writes the simplified word to the start of buf, which must hold GetMaxOutputLength(len) + len
        // chars (the extra room holds the rare ending rewrite's copy of the source).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int SimplifyEntry(ReadOnlySpan<char> source, Span<char> buf) {
            int len = source.Length;
            bool eeEnd = false;
            if (len >= 2) {
                char last = source[len - 1];
                char prev = source[len - 2];
                if (prev == 'e') {
                    if (last == 'e') {
                        eeEnd = true;
                    } else if (len >= 3 && source[len - 3] == 'e' && (last == 'n' || last == 't')) {
                        return SimplifyWithEndingPrep(source, buf);
                    }
                } else if (len >= 4 && (last == 'i' || last == 'y') && prev == 'c'
                           && source[len - 3] == 'c' && source[len - 4] == 'i') {
                    return SimplifyWithEndingPrep(source, buf);
                }
            }
            return SimplifyCore(source, eeEnd, buf);
        }

        // Cold Stage-1 ending rewrite for the rare ~0.8% of words ending in een/eet/icci/iccy. The rewritten
        // copy of the source goes in buf after the output region, so one scratch buffer serves both.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int SimplifyWithEndingPrep(ReadOnlySpan<char> source, Span<char> buf) {
            int srcLen = source.Length;
            Span<char> prep = buf.Slice(GetMaxOutputLength(srcLen), srcLen);
            source.CopyTo(prep);
            int pLen = ApplyEndingPrep(prep, srcLen);
            ReadOnlySpan<char> prepped = prep.Slice(0, pLen);
            return SimplifyCore(prepped, eeEnd: false, buf);
        }

        // Rewrites the ending of the copied word in place (een -> ene, eet -> ete, icci/iccy -> iki) and returns
        // its new length. SimplifyEntry has already checked that the word has one of these endings.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ApplyEndingPrep(Span<char> prep, int pLen) {
            if (prep[pLen - 2] == 'e') {
                // een -> ene, eet -> ete
                prep[pLen - 2] = prep[pLen - 1];
                prep[pLen - 1] = 'e';
                return pLen;
            }
            // icci / iccy -> iki
            prep[pLen - 3] = 'k';
            prep[pLen - 2] = 'i';
            return pLen - 1;
        }

        // Writes the simplified form of src to outBuf and returns its length, in three stages: a single pass
        // that normalizes spellings and collapses repeated letters (Stage 2, with the simple Stage 1 rewrites
        // fused in), ending rewrites (Stage 3), then ei/ie and similar letter-pair fixes (Stage 4).
        // eeEnd: src ends in "ee", so an extra 'e' is written after Stage 2 collapses the pair.
        private static int SimplifyCore(ReadOnlySpan<char> src, bool eeEnd, Span<char> outBuf) {
            int pLen = src.Length;
            bool mcName = pLen > 4 && src.StartsWith("macc");

            // Stage 2: Single-pass spelling normalization (with fused Stage 1 oo->ou, ae->ai, eigh->ei, iegh->ie)
            int outLen = 0;
            int i = 0;
            char prev = '\0';
            bool hasI = false;
            bool hasD = false;

            while (i < pLen) {
                char current = src[i++];
                char next = (i < pLen) ? src[i] : '\0';

                // Inline Stage 1: oo -> ou (must run before duplicate-char skipping)
                if (current == 'o' && next == 'o') {
                    i++;
                    AppendUnlessRepeat(outBuf, ref outLen, ref prev, 'u');
                    while (i < pLen && src[i] == 'h') i++;
                    continue;
                }

                if (current == next && !(mcName && current == 'c' && outLen < 3)) continue;
                bool skipH = false;

                switch (current) {
                    case 'a':
                        if (next == 'e') {
                            // Inline Stage 1: ae -> ai except before 'e' (saeed) or final "-ael" (michael, rafael)
                            bool beforeE = (i + 1 < pLen && src[i + 1] == 'e');
                            bool finalAel = (i + 2 == pLen && src[i + 1] == 'l');
                            if (!beforeE && !finalAel) {
                                AppendUnlessRepeat(outBuf, ref outLen, ref prev, 'a');
                                i++; // consume 'e' (reinterpreted as 'i')
                                if (i < pLen && src[i] == 'i') continue;
                                AppendUnlessRepeat(outBuf, ref outLen, ref prev, 'i');
                                hasI = true;
                                if (!(i + 1 < pLen && src[i] == 'h' && src[i + 1] == 'i')) {
                                    while (i < pLen && src[i] == 'h') i++;
                                }
                                continue;
                            }
                        }
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'a');
                        break;
                    case 'e':
                        if (next == 'i' && i + 2 < pLen && src[i + 1] == 'g' && src[i + 2] == 'h' && !src.SequenceEqual("leigh")) {
                            // Inline Stage 1: eigh -> ei (except exact "leigh")
                            AppendUnlessRepeat(outBuf, ref outLen, ref prev, 'e');
                            i += 3; // skip i, g, h
                            if (i < pLen && src[i] == 'i') continue;
                            AppendUnlessRepeat(outBuf, ref outLen, ref prev, 'i');
                            hasI = true;
                            if (!(i + 1 < pLen && src[i] == 'h' && src[i + 1] == 'i')) {
                                while (i < pLen && src[i] == 'h') i++;
                            }
                            continue;
                        }
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'e');
                        break;
                    case 'i':
                        if (next == 'e' && i + 2 < pLen && src[i + 1] == 'g' && src[i + 2] == 'h') {
                            // Inline Stage 1: iegh -> ie
                            AppendUnlessRepeat(outBuf, ref outLen, ref prev, 'i');
                            hasI = true;
                            i += 3; // skip e, g, h
                            if (i < pLen && src[i] == 'e') continue;
                            outBuf[outLen++] = 'e';
                            prev = 'e';
                            if (!(i + 1 < pLen && src[i] == 'h' && src[i + 1] == 'e')) {
                                while (i < pLen && src[i] == 'h') i++;
                            }
                            continue;
                        }
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'i');
                        break;
                    case 'u':
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'u');
                        break;
                    case 'b':
                    case 'f':
                    case 'h':
                    case 'j':
                    case 'n':
                    case 'r':
                    case 'v':
                        skipH = true;
                        break;
                    case 'c':
                        // Hard c -> k, soft c -> s; a kept "ch" digraph stays as is
                        if (next == 'h') {
                            if (i < pLen - 1) {
                                // Skip h after c in chr, chl, or chol at start or after a/e/i/u
                                char n2 = src[i + 1];
                                skipH = (n2 == 'r' || n2 == 'l')
                                        || ((outLen == 0 || prev == 'i' || prev == 'e' || prev == 'a' || prev == 'u')
                                            && n2 == 'o' && i < pLen - 2 && src[i + 2] == 'l');
                            }
                            if (skipH) {
                                current = 'k';
                            } else if (prev == 'k' && src[i - 2] == 'c') {
                                // A doubled "cch" is one sound, written "ch" ("macchia" -> "machia"), unlike "kch" ("akchurin")
                                outBuf[outLen - 1] = prev = 'c';
                            }
                        } else if (next == 'g') {
                            current = (outLen == 2 && outBuf[0] == 'm' && outBuf[1] == 'a') ? 'g' : 'k';
                            i++;
                            if (current == 'k') {
                                while (i < pLen && src[i] == 'g') i++;
                            }
                        } else if ((next == 'e' || next == 'i' || next == 'y')
                                   && (outLen != 2 || !mcName)) {
                            current = 's';
                        } else {
                            current = 'k';
                        }
                        break;
                    case 'd':
                        if (next == 't') {
                            current = 't';
                            i++;
                        } else {
                            skipH = true;
                        }
                        break;
                    case 'g':
                        // Initial ge- -> je-, except German hard-G gei- (e.g. geisler, geibel)
                        if (outLen == 0 && next == 'e' && (i + 1 >= pLen || src[i + 1] != 'i')) {
                            current = 'j';
                        }
                        break;
                    case 'k':
                        skipH = true;
                        break;
                    case 'm':
                        if (outLen == 0 && next == 'c') {
                            mcName = true;
                            outBuf[outLen++] = 'm';
                            prev = 'm';
                            current = 'a';
                        }
                        break;
                    case 'o':
                        if (next == 'u') {
                            current = 'u';
                            i++;
                        }
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'o');
                        break;
                    case 'p':
                        if (next == 'h') current = 'f';
                        skipH = true;
                        break;
                    case 'q':
                        current = 'k';
                        skipH = true;
                        if (next == 'h') {
                            i++;
                        } else if (outLen != 0 && next == 'u') {
                            i++;
                            if (i == pLen - 1 && src[i] == 'e') {
                                i++;
                            } else {
                                while (i < pLen && (src[i] == 'u' || src[i] == 'h')) i++;
                            }
                        }
                        break;
                    case 's':
                        if (next == 'c' && i + 1 < pLen && src[i + 1] == 'h') {
                            // sch -> sh (deduplicating against a preceding 's')
                            AppendUnlessRepeat(outBuf, ref outLen, ref prev, 's');
                            current = 'h';
                            i += 2;
                        }
                        break;
                    case 't':
                        // Drop epenthetic t in lts/ltz/nts/ntz (e.g. schultz/schulz, kuntz/kunz)
                        if (outLen > 0 && (prev == 'l' || prev == 'n') && (next == 's' || next == 'z')) {
                            continue;
                        }
                        break;
                    case 'w':
                        if (outLen != 0 && pLen > 2
                            && (next == '\0' || prev != 'i')
                            && next != 'o') {
                            current = 'u';
                        }
                        skipH = true;
                        break;
                    case 'x':
                        if (outLen != 0) {
                            if (outLen > 1 && prev == 's' && outBuf[outLen - 2] == 'k') {
                                continue;
                            }
                            AppendUnlessRepeat(outBuf, ref outLen, ref prev, 'k');
                        }
                        current = 's';
                        skipH = true;
                        break;
                    case 'y':
                        current = 'i';
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'i');
                        break;
                    case 'z':
                        current = 's';
                        break;
                }

                if (current != '\0'
                    && (prev != current || (current == 'e' && i >= pLen && outLen > 1))) {
                    outBuf[outLen++] = current;
                    prev = current;
                    if (current == 'i') hasI = true;
                    else if (current == 'd') hasD = true;
                }

                // Skip the 'h's after current. A run of the same char was already collapsed by the duplicate
                // check at the top of the loop, but a repeat after the 'h's ("pphpt") is read as a new char.
                // Any switch case above that advances i and remaps to a different char (e.g. cg -> k, qu -> k)
                // must skip trailing repeats of its consumed char itself.
                if (skipH) {
                    while (i < pLen && src[i] == 'h') i++;
                }
            }

            if (eeEnd) outBuf[outLen++] = 'e';

            // Stage 3: Endings
            if (outLen > 3) {
                char endChar = outBuf[outLen - 1];
                // Convert words ending in "chele" to "shele"
                if (endChar == 'e' && outLen >= 5
                    && outBuf[outLen - 2] == 'l' && outBuf[outLen - 3] == 'e'
                    && outBuf[outLen - 4] == 'h' && outBuf[outLen - 5] == 'c') {
                    outBuf[outLen - 5] = 's';
                }

                // Convert words ending in EE sound to 'y' (appended after remaining ending rules)
                bool appendY = false;
                if (endChar == 'i' || endChar == 'e') {
                    int idx = outLen - 1;
                    while (idx >= 0 && (outBuf[idx] == 'i' || outBuf[idx] == 'e')) idx--;
                    if (idx >= 0 && outBuf[idx] != 'a') {
                        int yLen = outLen - (idx + 1);
                        if (yLen > 1 || (yLen == 1 && endChar == 'i')) {
                            outLen = idx + 1;
                            appendY = true;
                        }
                    }
                }

                if (outLen > 3) {
                    char last = outBuf[outLen - 1];
                    char last1 = outBuf[outLen - 2];
                    char last2 = outBuf[outLen - 3];

                    if (last == 'e' && last2 == 'e' && (last1 == 'l' || (last1 == 't' && outLen > 4))) {
                        // Treat "-elle"/"-ele" as "-el", and "-ette"/"-ete" (len > 4) as "-et"
                        outLen--;
                        last = last1;
                        last1 = last2;
                        last2 = outBuf[outLen - 3];
                    }

                    if (outLen > 3) {
                        if (last == 'e' && outLen > 4) {
                            if (last1 == 'l') {
                                bool applyCle = (last2 == 't');
                                if (!applyCle && (last2 == 'b' || last2 == 'k' || last2 == 'd'
                                                  || last2 == 'f' || last2 == 'g' || last2 == 'p')) {
                                    for (int k = 0; k < outLen - 2; k++) {
                                        if (IsVowel(outBuf[k])) { applyCle = true; break; }
                                    }
                                }
                                if (applyCle) {
                                    // Syllabic -Cle -> -Cel (e.g. krystle/crystal, chapple/chappell, engle/engel)
                                    outBuf[outLen - 2] = 'e';
                                    outBuf[outLen - 1] = 'l';
                                }
                            } else if (last1 == 'o') {
                                // Final -oe -> -o (e.g. munroe/munro, roscoe/rosco, monroe/monro)
                                outLen--;
                            }
                        } else if (IsVowel(last1) && IsUnstressedFinalConsonant(last)) {
                            // Unified unstressed final-syllable vowel -> 'e'
                            if (last == 'r' || last == 'n' || last == 'l') {
                                if (outLen > 4 || (outLen == 4 && !IsVowel(last2) && IsVowel(outBuf[0]))) {
                                    if (last2 == 'a' || last2 == 'e' || last2 == 'o' || (last2 == 'i' && last == 'r')) {
                                        if (outLen > 5 && !(last2 == 'e' && last1 == 'a' && last == 'n')) {
                                            outBuf[outLen - 3] = 'e';
                                            outBuf[outLen - 2] = last;
                                            outLen--;
                                        }
                                    } else {
                                        outBuf[outLen - 2] = 'e';
                                    }
                                }
                            } else if (outLen > 4) {
                                bool hasEarlierVowel = false;
                                if (!IsVowel(last2)) {
                                    for (int k = 0; k < outLen - 2; k++) {
                                        if (IsVowel(outBuf[k])) { hasEarlierVowel = true; break; }
                                    }
                                }
                                if (hasEarlierVowel || (last == 't' && (last1 == 'a' || last1 == 'e' || last1 == 'i' || last1 == 'u'))) {
                                    outBuf[outLen - 2] = 'e';
                                }
                            }
                        } else if (outLen > 4 && last == 's'
                                   && (last1 == 'a' || last1 == 'o' || last1 == 'i' || last1 == 'u'
                                       || (last1 == 'e' && last2 == 's'))) {
                            // Convert -as/-os/-is/-us/-ses to -us
                            if (last2 == 'a' || last2 == 'o') {
                                outBuf[outLen - 3] = 'u';
                                outBuf[outLen - 2] = 's';
                                outLen--;
                            } else {
                                outBuf[outLen - 2] = 'u';
                                outBuf[outLen - 1] = 's';
                            }
                        }
                    }
                }

                if (appendY) outBuf[outLen++] = 'y';
            }

            // Stage 4: Post-ending orthographic pairs (guarded by hasI / hasD tracked in Stage 2)
            // Normalize "ei" -> "ie" on words of length > 3 (e.g. nielsen/neilson, kiera/keira, dietz/deitz)
            // Guarding outLen > 3 prevents 3-letter -ey words (dey, ney, rey, key) from colliding with -ye/-ie words (dye, nye, rye, kie).
            if (hasI && outLen > 3) {
                bool hasIE = false;
                for (int k = 0; k + 1 < outLen; k++) {
                    char c0 = outBuf[k];
                    if (c0 == 'e' && outBuf[k + 1] == 'i') {
                        outBuf[k] = 'i';
                        outBuf[k + 1] = 'e';
                        hasIE = true;
                        k++;
                    } else if (c0 == 'i' && outBuf[k + 1] == 'e') {
                        hasIE = true;
                    }
                }

                // Collapse "ied" -> "id" on words of length >= 5 (e.g. schneider/schnider, heide/hyde, fiedler/fidler)
                if (hasIE && hasD && outLen >= 5) {
                    int r = 0;
                    int w = 0;
                    while (r < outLen) {
                        if (r + 2 < outLen && outBuf[r] == 'i' && outBuf[r + 1] == 'e' && outBuf[r + 2] == 'd') {
                            outBuf[w++] = 'i';
                            outBuf[w++] = 'd';
                            r += 3;
                        } else {
                            outBuf[w++] = outBuf[r++];
                        }
                    }
                    outLen = w;
                }
            }

            // Preserve initial 'z'/'x' on short outputs (outLen <= 3) so short surnames (e.g. zahm/sam,
            // zahn/san, xu/su/zou, zhu/shu, zack/sack, zoe/soe) do not collide into s- buckets while
            // keeping z/x -> s active for longer names (e.g. zamora/samora, xavier/zavier, xander/sander).
            if (outLen > 0 && outLen <= 3 && outBuf[0] == 's' && (src[0] == 'z' || src[0] == 'x')) {
                outBuf[0] = src[0];
            }

            return outLen;
        }

        // SimplifyCore output: appends c unless it would repeat the previous output char
        // (prev starts at '\0' and c is always a letter, so prev != c also holds when outLen == 0).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AppendUnlessRepeat(Span<char> outBuf, ref int outLen, ref char prev, char c) {
            if (prev != c) {
                outBuf[outLen++] = c;
                prev = c;
            }
        }

        // True for a, e, i, o and u (a bit test on a 26-bit mask, one bit per letter).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsVowel(char c) {
            uint idx = (uint)(c - 'a');
            return idx < 26u && ((1u << (int)idx) & 0x00104111u) != 0;
        }

        // True if c, as a word's last letter after a vowel, lets Stage 3 reduce that vowel to the unstressed 'e'
        // ("carol" -> "karel"): any consonant except h, s, w, y and z (bit mask as in IsVowel).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsUnstressedFinalConsonant(char c) {
            uint idx = (uint)(c - 'a');
            return idx >= 26u || ((1u << (int)idx) & 0x03544191u) == 0;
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
