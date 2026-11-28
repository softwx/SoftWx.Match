// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
#if NET8_0_OR_GREATER
using System.Buffers;
using CharSpan = System.ReadOnlySpan<char>;
using CharBuffer = System.Span<char>;
#endif

namespace SoftWx.Match {
    /// <summary>Specifies how ASCII digits (<c>'0'</c>–<c>'9'</c>) are handled by
    /// <see cref="Transform.NormalizeString(string?, bool, DigitHandling)"/>.</summary>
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
    /// All methods in this class are stateless and thread-safe. On .NET 8 and later, methods
    /// use stack allocation (with <c>ArrayPool&lt;char&gt;</c> fallback for long inputs) to avoid
    /// intermediate heap allocations; on .NET Standard 2.0, methods use a capped per-thread
    /// scratch buffer.</remarks>
    public static class Transform {
        /// <summary>Normalizes a string by folding case, Unicode characters/diacritics, digits,
        /// punctuation, and whitespace into a clean, consistent form for fuzzy matching.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Suitable for general text, addresses, and multi-word strings, as well as preprocessing
        /// input for <see cref="SimplifiedWord(string?)"/>, <c>Levenshtein</c>, and
        /// <c>DamerauOSA</c>.
        /// When <paramref name="foldToEnglishChars"/> is <see langword="true"/>, diacritics are
        /// stripped (via Unicode Form D), non-decomposable Latin letters (such as <c>ß</c>, <c>æ</c>,
        /// <c>œ</c>, <c>ø</c>, <c>ł</c>, <c>đ</c>, <c>ð</c>, <c>þ</c>, <c>ı</c>) and common
        /// typographic ligatures are folded to ASCII <c>'a'</c>–<c>'z'</c>, and non-Latin letters
        /// are removed. When <see langword="false"/>, text is normalized to Unicode Form C (NFC),
        /// lowercased invariantly, and all Unicode letters are preserved.
        /// Whitespace, control characters, and word-separating punctuation (including periods,
        /// dashes, slashes, and brackets) are converted to a single ASCII space; apostrophes,
        /// quotation marks, and other remaining non-letter characters are deleted without inserting
        /// a space; and leading, trailing, and repeated spaces are removed.
        /// This method is thread-safe.</remarks>
        /// <param name="text">The string to normalize, or <see langword="null"/>.</param>
        /// <param name="foldToEnglishChars">If <see langword="true"/> (default), fold diacritics and
        /// Latin letters to ASCII <c>'a'</c>–<c>'z'</c>; if <see langword="false"/>, preserve all
        /// NFC-normalized lowercased Unicode letters.</param>
        /// <param name="digitHandling">How ASCII digits (<c>'0'</c>–<c>'9'</c>) are handled.
        /// Defaults to <see cref="DigitHandling.Keep"/>.</param>
        /// <returns>The normalized string, <see cref="string.Empty"/> if empty or no characters remain,
        /// or <see langword="null"/> if <paramref name="text"/> is <see langword="null"/>.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="digitHandling"/> is not a
        /// defined <see cref="DigitHandling"/> value.</exception>
        [return: NotNullIfNotNull(nameof(text))]
        public static string? NormalizeString(
            this string? text,
            bool foldToEnglishChars = true,
            DigitHandling digitHandling = DigitHandling.Keep) {
            ValidateDigitHandling(digitHandling);
            if (string.IsNullOrEmpty(text)) return text;

            CharSpan src = text!.AsSpan();
            bool hasNonAscii = ContainsNonAscii(src);
            CharSpan work = hasNonAscii ? PrepareUnicodeString(text!, foldToEnglishChars).AsSpan() : src;
            int outCap = GetMaxNormalizedLength(work.Length, hasNonAscii && foldToEnglishChars);
            return NormalizeWithBuffer(work, src, text, outCap, foldToEnglishChars, digitHandling);
        }

        /// <summary>Standardizes multi-word and compound person-name prefix variants (such as
        /// Arabic theophoric <c>abd</c> names, Dutch/German <c>van der</c>/<c>vander</c>, Romance
        /// <c>de la</c>/<c>dela</c>, and <c>mc</c>/<c>st</c> prefixes) into a consistent form.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Expects pre-normalized lowercase space-separated ASCII input (such as the output of
        /// <see cref="NormalizeString(string?, bool, DigitHandling)"/>).
        /// Primarily intended for person names, though it may be applicable to other domains.
        /// Rules are tuned for English-language data entry, while also being useful for non-English
        /// names (such as Hispanic and transliterated Arabic names) in the context of English-speaker
        /// data entry.
        /// Arabic theophoric <c>abd</c> forms (e.g., <c>"abd al rahman"</c>, <c>"abdelrahman"</c>,
        /// <c>"abdurrahman"</c>, <c>"abdirahman"</c>) are canonicalized and split into
        /// <c>"abdul &lt;name&gt;"</c> so the high-value second component stands alone, while
        /// <c>abdullah</c> forms remain a single word. Unambiguous multi-word particles
        /// (<c>van der</c>, <c>van den</c>, <c>van de</c>, <c>von der</c>, <c>de la</c>,
        /// <c>de los</c>, <c>de las</c>, <c>mc</c>, <c>st</c>) are joined to the following word.
        /// When <paramref name="isFamilyName"/> is <see langword="true"/>, additional surname-only
        /// particles (<c>van</c>, <c>von</c>, <c>de</c>, <c>del</c>, <c>da</c>, <c>di</c>,
        /// <c>du</c>, <c>la</c>, <c>le</c>, <c>al</c>, <c>el</c>, <c>san</c>, <c>santa</c>,
        /// <c>mac</c>, <c>dela</c>, <c>delos</c>, <c>delas</c>, <c>della</c>) are also joined to
        /// the immediately following word (e.g., <c>"van dyke"</c> to <c>"vandyke"</c>).
        /// Leave <paramref name="isFamilyName"/> as <see langword="false"/> for given names,
        /// full names, or unknown fields so names such as <c>"van william"</c> or
        /// <c>"van morrison"</c> are not joined.
        /// This method is thread-safe.</remarks>
        /// <param name="name">The pre-normalized lowercase name string to standardize, or <see langword="null"/>.</param>
        /// <param name="isFamilyName">If <see langword="true"/>, also join single-word and ambiguous
        /// surname particles (such as <c>"van dyke"</c>, <c>"de leon"</c>, <c>"dela cruz"</c>) to
        /// the following word. Defaults to <see langword="false"/>.</param>
        /// <returns>The standardized name string, <see cref="string.Empty"/> if empty, or
        /// <see langword="null"/> if <paramref name="name"/> is <see langword="null"/>.</returns>
        [return: NotNullIfNotNull(nameof(name))]
        public static string? StandardizeName(this string? name, bool isFamilyName = false) {
            if (string.IsNullOrEmpty(name)) return name;
            return StandardizeWithBuffer(name!.AsSpan(), name, isFamilyName);
        }

        /// <summary>Returns a simplified pseudo-phonetic form of a single word designed to collapse
        /// spelling variants into cohesive buckets while keeping distinct words separate.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method expects a single pre-normalized lowercase ASCII word (<c>'a'</c>–<c>'z'</c>);
        /// any other characters pass through unchanged. Multi-word strings (such as full names)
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
            return SimplifyWithBuffer(word!.AsSpan(), word);
        }

#if NET8_0_OR_GREATER
        /// <summary>Normalizes a character span by folding case, Unicode characters/diacritics,
        /// digits, punctuation, and whitespace into a clean, consistent form for fuzzy matching.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Suitable for general text, addresses, and multi-word strings, as well as preprocessing
        /// input for <see cref="SimplifiedWord(ReadOnlySpan{char})"/>, <c>Levenshtein</c>, and
        /// <c>DamerauOSA</c>. This method is thread-safe.</remarks>
        /// <param name="text">The character span to normalize.</param>
        /// <param name="foldToEnglishChars">If <see langword="true"/> (default), fold diacritics and
        /// Latin letters to ASCII <c>'a'</c>–<c>'z'</c>; if <see langword="false"/>, preserve all
        /// NFC-normalized lowercased Unicode letters.</param>
        /// <param name="digitHandling">How ASCII digits (<c>'0'</c>–<c>'9'</c>) are handled.
        /// Defaults to <see cref="DigitHandling.Keep"/>.</param>
        /// <returns>The normalized string, or <see cref="string.Empty"/> if empty or no characters remain.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="digitHandling"/> is not a
        /// defined <see cref="DigitHandling"/> value.</exception>
        public static string NormalizeString(
            this ReadOnlySpan<char> text,
            bool foldToEnglishChars = true,
            DigitHandling digitHandling = DigitHandling.Keep) {
            ValidateDigitHandling(digitHandling);
            if (text.IsEmpty) return string.Empty;

            bool hasNonAscii = ContainsNonAscii(text);
            ReadOnlySpan<char> work = hasNonAscii ? PrepareUnicodeString(new string(text), foldToEnglishChars).AsSpan() : text;
            int outCap = GetMaxNormalizedLength(work.Length, hasNonAscii && foldToEnglishChars);
            return NormalizeWithBuffer(work, text, original: null, outCap, foldToEnglishChars, digitHandling);
        }

        /// <summary>Attempts to write the normalized form of <paramref name="text"/> into
        /// <paramref name="destination"/> with zero heap allocations for ASCII inputs.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Suitable for general text, addresses, and multi-word strings, as well as preprocessing
        /// input for <see cref="TrySimplifiedWord(ReadOnlySpan{char}, Span{char}, out int)"/>,
        /// <c>Levenshtein</c>, and <c>DamerauOSA</c>. This method is thread-safe.</remarks>
        /// <param name="text">The character span to normalize.</param>
        /// <param name="destination">The span to receive the normalized characters.</param>
        /// <param name="charsWritten">When this method returns <see langword="true"/>, the number of
        /// characters written to <paramref name="destination"/>; otherwise <c>0</c>.</param>
        /// <param name="foldToEnglishChars">If <see langword="true"/> (default), fold diacritics and
        /// Latin letters to ASCII <c>'a'</c>–<c>'z'</c>; if <see langword="false"/>, preserve all
        /// NFC-normalized lowercased Unicode letters.</param>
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
            bool foldToEnglishChars = true,
            DigitHandling digitHandling = DigitHandling.Keep) {
            ValidateDigitHandling(digitHandling);
            if (text.IsEmpty) {
                charsWritten = 0;
                return true;
            }

            bool hasNonAscii = ContainsNonAscii(text);
            ReadOnlySpan<char> work = hasNonAscii ? PrepareUnicodeString(new string(text), foldToEnglishChars).AsSpan() : text;
            int outLen = NormalizeCore(work, destination, foldToEnglishChars, digitHandling);
            if (outLen < 0) {
                charsWritten = 0;
                return false;
            }
            charsWritten = outLen;
            return true;
        }

        /// <summary>Standardizes multi-word and compound person-name prefix variants in a character
        /// span into a consistent form.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Expects pre-normalized lowercase space-separated ASCII input. Primarily intended for person
        /// names (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be applicable
        /// to other domains. This method is thread-safe.</remarks>
        /// <param name="name">The pre-normalized lowercase name span to standardize.</param>
        /// <param name="isFamilyName">If <see langword="true"/>, also join single-word and ambiguous
        /// surname particles to the following word. Defaults to <see langword="false"/>.</param>
        /// <returns>The standardized name string, or <see cref="string.Empty"/> if empty.</returns>
        public static string StandardizeName(this ReadOnlySpan<char> name, bool isFamilyName = false) {
            if (name.IsEmpty) return string.Empty;
            return StandardizeWithBuffer(name, original: null, isFamilyName);
        }

        /// <summary>Attempts to write the standardized form of <paramref name="name"/> into
        /// <paramref name="destination"/> with zero heap allocations.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// Expects pre-normalized lowercase space-separated ASCII input. Primarily intended for person
        /// names (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be applicable
        /// to other domains. This method is thread-safe.</remarks>
        /// <param name="name">The pre-normalized lowercase name span to standardize.</param>
        /// <param name="destination">The span to receive the standardized characters.</param>
        /// <param name="charsWritten">When this method returns <see langword="true"/>, the number of
        /// characters written to <paramref name="destination"/>; otherwise <c>0</c>.</param>
        /// <param name="isFamilyName">If <see langword="true"/>, also join single-word and ambiguous
        /// surname particles to the following word. Defaults to <see langword="false"/>.</param>
        /// <returns><see langword="true"/> if <paramref name="destination"/> was large enough to receive
        /// the standardized name; otherwise <see langword="false"/>.</returns>
        public static bool TryStandardizeName(
            ReadOnlySpan<char> name,
            Span<char> destination,
            out int charsWritten,
            bool isFamilyName = false) {
            if (name.IsEmpty) {
                charsWritten = 0;
                return true;
            }
            int outLen = StandardizeCore(name, destination, isFamilyName);
            if (outLen < 0) {
                charsWritten = 0;
                return false;
            }
            charsWritten = outLen;
            return true;
        }

        /// <summary>Returns a simplified pseudo-phonetic form of a single word span designed to
        /// collapse spelling variants into cohesive buckets while keeping distinct words separate.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method expects a single pre-normalized lowercase ASCII word (<c>'a'</c>–<c>'z'</c>);
        /// any other characters pass through unchanged. Primarily intended for person names
        /// (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be
        /// applicable to other domains. This method is thread-safe.</remarks>
        /// <param name="word">The pre-normalized lowercase word span to simplify.</param>
        /// <returns>The simplified form of <paramref name="word"/>, or <see cref="string.Empty"/> if empty.</returns>
        public static string SimplifiedWord(this ReadOnlySpan<char> word) {
            if (word.IsEmpty) return string.Empty;
            return SimplifyWithBuffer(word, original: null);
        }

        /// <summary>Attempts to write the simplified pseudo-phonetic form of a single word span into
        /// <paramref name="destination"/> with zero heap allocations for typical word lengths.</summary>
        /// <remarks>https://github.com/softwx/SoftWx.Match
        /// This method expects a single pre-normalized lowercase ASCII word (<c>'a'</c>–<c>'z'</c>);
        /// any other characters pass through unchanged. Primarily intended for person names
        /// (tuned for English-language data entry, including non-English names such as Hispanic
        /// and transliterated Arabic names entered by English speakers), though it may be
        /// applicable to other domains. This method is thread-safe.</remarks>
        /// <param name="word">The pre-normalized lowercase word span to simplify.</param>
        /// <param name="destination">The span to receive the simplified characters.</param>
        /// <param name="charsWritten">When this method returns <see langword="true"/>, the number of characters
        /// written to <paramref name="destination"/>; otherwise <c>0</c>.</param>
        /// <returns><see langword="true"/> if <paramref name="destination"/> was large enough to receive
        /// the simplified word; otherwise <see langword="false"/>.</returns>
        public static bool TrySimplifiedWord(ReadOnlySpan<char> word, Span<char> destination, out int charsWritten) {
            int srcLen = word.Length;
            if (srcLen == 0) {
                charsWritten = 0;
                return true;
            }
            int outCap = GetMaxOutputLength(srcLen);
            if (destination.Length >= outCap) {
                charsWritten = SimplifyEntry(word, destination);
                return true;
            }
            return TrySimplifiedWordSmallDest(word, destination, outCap, out charsWritten);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TrySimplifiedWordSmallDest(ReadOnlySpan<char> word, Span<char> destination, int outCap, out int charsWritten) {
            char[]? rentedOut = null;
            try {
                Span<char> outBuf = outCap <= StackAllocThreshold
                    ? stackalloc char[outCap]
                    : (rentedOut = ArrayPool<char>.Shared.Rent(outCap));

                int outLen = SimplifyEntry(word, outBuf);
                if (outLen > destination.Length) {
                    charsWritten = 0;
                    return false;
                }
                outBuf.Slice(0, outLen).CopyTo(destination);
                charsWritten = outLen;
                return true;
            } finally {
                if (rentedOut != null) ArrayPool<char>.Shared.Return(rentedOut);
            }
        }
#endif

        // CharSpan / CharBuffer resolve to System.ReadOnlySpan<char> / System.Span<char> on .NET 8+
        // and to lightweight internal shims on netstandard2.0 (see SpanShim.cs).

#if NET8_0_OR_GREATER
        private const int StackAllocThreshold = 256;

        // Threadsafe buffer acquisition: tight stackalloc up to 256 chars, otherwise rent from ArrayPool in a cold helper.
        private static string NormalizeWithBuffer(
            CharSpan work,
            CharSpan src,
            string? original,
            int outCap,
            bool foldToEnglishChars,
            DigitHandling digitHandling) {
            if (outCap <= StackAllocThreshold) {
                CharBuffer outBuf = stackalloc char[outCap];
                return FinishNormalize(work, src, original, outBuf, foldToEnglishChars, digitHandling);
            }
            return NormalizeWithRentedBuffer(work, src, original, outCap, foldToEnglishChars, digitHandling);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string NormalizeWithRentedBuffer(
            CharSpan work,
            CharSpan src,
            string? original,
            int outCap,
            bool foldToEnglishChars,
            DigitHandling digitHandling) {
            char[] rented = ArrayPool<char>.Shared.Rent(outCap);
            try {
                return FinishNormalize(work, src, original, rented, foldToEnglishChars, digitHandling);
            } finally {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        private static string StandardizeWithBuffer(CharSpan src, string? original, bool isFamilyName) {
            int outCap = GetMaxStandardizedLength(src.Length);
            if (outCap <= StackAllocThreshold) {
                CharBuffer outBuf = stackalloc char[outCap];
                return FinishStandardize(src, original, outBuf, isFamilyName);
            }
            return StandardizeWithRentedBuffer(src, original, outCap, isFamilyName);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string StandardizeWithRentedBuffer(CharSpan src, string? original, int outCap, bool isFamilyName) {
            char[] rented = ArrayPool<char>.Shared.Rent(outCap);
            try {
                return FinishStandardize(src, original, rented, isFamilyName);
            } finally {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        private static string SimplifyWithBuffer(CharSpan src, string? original) {
            int outCap = GetMaxOutputLength(src.Length);
            if (outCap <= StackAllocThreshold) {
                CharBuffer outBuf = stackalloc char[outCap];
                return FinishSimplify(src, original, outBuf);
            }
            return SimplifyWithRentedBuffer(src, original, outCap);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string SimplifyWithRentedBuffer(CharSpan src, string? original, int outCap) {
            char[] rented = ArrayPool<char>.Shared.Rent(outCap);
            try {
                return FinishSimplify(src, original, rented);
            } finally {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        // Cold Stage-1 ending rewrite for the rare ~0.8% of words ending in een/eet/icci/iccy.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int SimplifyWithEndingPrep(CharSpan source, CharBuffer outBuf) {
            int srcLen = source.Length;
            char[]? rented = null;
            try {
                Span<char> prep = srcLen <= StackAllocThreshold
                    ? stackalloc char[srcLen]
                    : (rented = ArrayPool<char>.Shared.Rent(srcLen));
                source.CopyTo(prep);
                int pLen = ApplyEndingPrep(prep, srcLen);
                return SimplifyCore(prep.Slice(0, pLen), eeEnd: false, outBuf);
            } finally {
                if (rented != null) ArrayPool<char>.Shared.Return(rented);
            }
        }
#else
        private const int ThreadCacheMaxLength = 256;
        private const int MinBufferLength = 32;
        [ThreadStatic]
        private static char[]? tlsPrepBuf;
        [ThreadStatic]
        private static char[]? tlsOutBuf;

        // Threadsafe buffer acquisition using capped per-thread scratch buffers on netstandard2.0.
        private static string NormalizeWithBuffer(
            CharSpan work,
            CharSpan src,
            string? original,
            int outCap,
            bool foldToEnglishChars,
            DigitHandling digitHandling) {
            CharBuffer outBuf = GetThreadBuffer(ref tlsOutBuf, outCap);
            return FinishNormalize(work, src, original, outBuf, foldToEnglishChars, digitHandling);
        }

        private static string StandardizeWithBuffer(CharSpan src, string? original, bool isFamilyName) {
            CharBuffer outBuf = GetThreadBuffer(ref tlsOutBuf, GetMaxStandardizedLength(src.Length));
            return FinishStandardize(src, original, outBuf, isFamilyName);
        }

        private static string SimplifyWithBuffer(CharSpan src, string? original) {
            CharBuffer outBuf = GetThreadBuffer(ref tlsOutBuf, GetMaxOutputLength(src.Length));
            return FinishSimplify(src, original, outBuf);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int SimplifyWithEndingPrep(CharSpan source, CharBuffer outBuf) {
            int srcLen = source.Length;
            CharBuffer prep = GetThreadBuffer(ref tlsPrepBuf, srcLen);
            for (int k = 0; k < srcLen; k++) {
                prep[k] = source[k];
            }
            int pLen = ApplyEndingPrep(prep, srcLen);
            return SimplifyCore(prep.Slice(0, pLen).ToString().AsSpan(), eeEnd: false, outBuf);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static char[] GetThreadBuffer(ref char[]? tlsBuf, int required) {
            char[]? buf = tlsBuf;
            if (buf != null && required <= buf.Length) return buf;
            if (required <= ThreadCacheMaxLength) {
                int current = (buf != null) ? buf.Length : 0;
                int doubled = (current <= ThreadCacheMaxLength / 2) ? current * 2 : ThreadCacheMaxLength;
                int size = Math.Min(ThreadCacheMaxLength, Math.Max(required, Math.Max(MinBufferLength, doubled)));
                char[] fresh = new char[size];
                tlsBuf = fresh;
                return fresh;
            }
            return new char[required];
        }
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string FinishNormalize(
            CharSpan work,
            CharSpan src,
            string? original,
            CharBuffer outBuf,
            bool foldToEnglishChars,
            DigitHandling digitHandling) {
            int outLen = NormalizeCore(work, outBuf, foldToEnglishChars, digitHandling);
            if (outLen == 0) return string.Empty;
            CharBuffer result = outBuf.Slice(0, outLen);
            if (original != null && result.SequenceEqual(src)) return original;
            return result.ToString();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string FinishStandardize(CharSpan src, string? original, CharBuffer outBuf, bool isFamilyName) {
            int outLen = StandardizeCore(src, outBuf, isFamilyName);
            if (outLen == 0) return string.Empty;
            CharBuffer result = outBuf.Slice(0, outLen);
            if (original != null && result.SequenceEqual(src)) return original;
            return result.ToString();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string FinishSimplify(CharSpan src, string? original, CharBuffer outBuf) {
            int outLen = SimplifyEntry(src, outBuf);
            CharBuffer result = outBuf.Slice(0, outLen);
            if (original != null && result.SequenceEqual(src)) return original;
            return result.ToString();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void ValidateDigitHandling(DigitHandling digitHandling) {
            if ((uint)digitHandling > (uint)DigitHandling.AllToLetters) {
                throw new ArgumentOutOfRangeException(nameof(digitHandling), "DigitHandling value is not defined.");
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMaxNormalizedLength(int workLen, bool mayExpandLigatures) {
            // Worst-case expansion is U+FB03/U+FB04 ('ffi'/'ffl') -> 3 chars when folding non-ASCII to English.
            return mayExpandLigatures ? workLen * 3 : workLen;
        }

        private static bool ContainsNonAscii(CharSpan text) {
            for (int i = 0; i < text.Length; i++) {
                if (text[i] > 127) return true;
            }
            return false;
        }

        private static string PrepareUnicodeString(string text, bool foldToEnglishChars) {
            if (foldToEnglishChars) {
                return text.Normalize(NormalizationForm.FormD);
            }
            return text.ToLowerInvariant().Normalize(NormalizationForm.FormC);
        }

        /// <summary>Writes the normalized characters of <paramref name="source"/> into
        /// <paramref name="outBuf"/>. Returns the written length, or <c>-1</c> if
        /// <paramref name="outBuf"/> is too small.</summary>
        private static int NormalizeCore(
            CharSpan source,
            CharBuffer outBuf,
            bool foldToEnglishChars,
            DigitHandling digitHandling) {
            int srcLen = source.Length;
            int cap = outBuf.Length;
            int outLen = 0;
            bool pendingSpace = false;

            for (int i = 0; i < srcLen; i++) {
                char c = source[i];

                // Fold full-width ASCII (U+FF01..U+FF5E) when reducing to English characters
                if (foldToEnglishChars && c >= '\uFF01' && c <= '\uFF5E') {
                    c = (char)(c - 0xFEE0);
                }

                // Fast path: ASCII range
                if (c <= 127) {
                    if (c >= 'a' && c <= 'z') {
                        if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, c)) return -1;
                    } else if (c >= 'A' && c <= 'Z') {
                        if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, (char)(c + ('a' - 'A')))) return -1;
                    } else if (c >= '0' && c <= '9') {
                        char mapped = MapDigit(c, digitHandling);
                        if (mapped != '\0') {
                            if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, mapped)) return -1;
                        }
                    } else if (IsAsciiSpaceDelimiter(c)) {
                        if (outLen > 0) pendingSpace = true;
                    }
                    // Remaining ASCII chars (', ", `, !, DEL) are deleted with no space
                    continue;
                }

                // Non-ASCII range
                if (IsUnicodeSpaceDelimiter(c)) {
                    if (outLen > 0) pendingSpace = true;
                    continue;
                }

                if (foldToEnglishChars) {
                    // Drop combining diacritical marks produced by Form D decomposition
                    if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) {
                        continue;
                    }

                    // Fold non-decomposable Latin letters and common typographic ligatures
                    switch (c) {
                        case '\u00DF': // ß
                        case '\u1E9E': // ẞ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 's', 's')) return -1;
                            break;
                        case '\u00C6': // Æ
                        case '\u00E6': // æ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 'a', 'e')) return -1;
                            break;
                        case '\u0152': // Œ
                        case '\u0153': // œ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 'o', 'e')) return -1;
                            break;
                        case '\u00D8': // Ø
                        case '\u00F8': // ø
                            if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, 'o')) return -1;
                            break;
                        case '\u0141': // Ł
                        case '\u0142': // ł
                            if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, 'l')) return -1;
                            break;
                        case '\u0110': // Đ
                        case '\u0111': // đ
                        case '\u00D0': // Ð
                        case '\u00F0': // ð
                            if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, 'd')) return -1;
                            break;
                        case '\u00DE': // Þ
                        case '\u00FE': // þ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 't', 'h')) return -1;
                            break;
                        case '\u0131': // ı (Turkish dotless i)
                            if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, 'i')) return -1;
                            break;
                        case '\u0126': // Ħ
                        case '\u0127': // ħ
                            if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, 'h')) return -1;
                            break;
                        case '\u0166': // Ŧ
                        case '\u0167': // ŧ
                            if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, 't')) return -1;
                            break;
                        case '\uFB00': // ﬀ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 'f', 'f')) return -1;
                            break;
                        case '\uFB01': // ﬁ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 'f', 'i')) return -1;
                            break;
                        case '\uFB02': // ﬂ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 'f', 'l')) return -1;
                            break;
                        case '\uFB03': // ﬃ
                            if (!TryEmitThree(outBuf, cap, ref outLen, ref pendingSpace, 'f', 'f', 'i')) return -1;
                            break;
                        case '\uFB04': // ﬄ
                            if (!TryEmitThree(outBuf, cap, ref outLen, ref pendingSpace, 'f', 'f', 'l')) return -1;
                            break;
                        case '\uFB05': // ﬅ
                        case '\uFB06': // ﬆ
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, 's', 't')) return -1;
                            break;
                    }
                    // Any other non-ASCII char (non-Latin letters, smart quotes, format chars, emoji) is deleted
                } else {
                    // Preserve all Unicode letters (already lowercased and NFC-normalized in PrepareUnicodeString)
                    if (char.IsLetter(c)) {
                        if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, c)) return -1;
                    } else if (char.IsHighSurrogate(c) && i + 1 < srcLen && char.IsLowSurrogate(source[i + 1])) {
                        char low = source[i + 1];
                        if (IsSurrogatePairLetter(c, low)) {
                            if (!TryEmitTwo(outBuf, cap, ref outLen, ref pendingSpace, c, low)) return -1;
                        }
                        i++;
                    } else if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark && outLen > 0 && !pendingSpace) {
                        // Preserve combining marks that remain attached to a base letter after Form C (e.g. non-precomposable sequences)
                        if (!TryEmitChar(outBuf, cap, ref outLen, ref pendingSpace, c)) return -1;
                    }
                }
            }

            return outLen;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitChar(CharBuffer outBuf, int cap, ref int outLen, ref bool pendingSpace, char c) {
            int needed = pendingSpace ? 2 : 1;
            if (outLen + needed > cap) return false;
            if (pendingSpace) {
                outBuf[outLen++] = ' ';
                pendingSpace = false;
            }
            outBuf[outLen++] = c;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitTwo(CharBuffer outBuf, int cap, ref int outLen, ref bool pendingSpace, char c0, char c1) {
            int needed = pendingSpace ? 3 : 2;
            if (outLen + needed > cap) return false;
            if (pendingSpace) {
                outBuf[outLen++] = ' ';
                pendingSpace = false;
            }
            outBuf[outLen++] = c0;
            outBuf[outLen++] = c1;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitThree(CharBuffer outBuf, int cap, ref int outLen, ref bool pendingSpace, char c0, char c1, char c2) {
            int needed = pendingSpace ? 4 : 3;
            if (outLen + needed > cap) return false;
            if (pendingSpace) {
                outBuf[outLen++] = ' ';
                pendingSpace = false;
            }
            outBuf[outLen++] = c0;
            outBuf[outLen++] = c1;
            outBuf[outLen++] = c2;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static char MapDigit(char digit, DigitHandling digitHandling) {
            switch (digitHandling) {
                case DigitHandling.Keep:
                    return digit;
                case DigitHandling.Remove:
                    return '\0';
                case DigitHandling.CommonTypos:
                    return digit == '0' ? 'o' : (digit == '1' ? 'l' : '\0');
                case DigitHandling.AllToLetters:
                    switch (digit) {
                        case '0': return 'o';
                        case '1': return 'l';
                        case '2': return 'z';
                        case '3': return 'e';
                        case '4': return 'a';
                        case '5': return 's';
                        case '6': return 'g';
                        case '7': return 't';
                        case '8': return 'b';
                        case '9': return 'g';
                        default: return '\0';
                    }
                default:
                    return '\0';
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsAsciiSpaceDelimiter(char c) {
            // Space and ASCII control characters (0x00..0x1F)
            if (c <= ' ') return true;
            // All printable ASCII punctuation/symbols EXCEPT ', ", `, !, and DEL (0x7F)
            return c != '\'' && c != '"' && c != '`' && c != '!' && c != '\u007F';
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsUnicodeSpaceDelimiter(char c) {
            if (char.IsWhiteSpace(c)) return true;
            // Unicode hyphens/dashes (U+2010..U+2015, U+2212) and common separators
            if (c >= '\u2010' && c <= '\u2015') return true;
            return c == '\u2212' // − minus sign
                || c == '\u00B7' // · middle dot
                || c == '\u2022' // • bullet
                || c == '\u00AB' // « left guillemet
                || c == '\u00BB' // » right guillemet
                || c == '\u00A1' // ¡ inverted exclamation
                || c == '\u00BF'; // ¿ inverted question
        }

        private static bool IsSurrogatePairLetter(char high, char low) {
            int codePoint = char.ConvertToUtf32(high, low);
            UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(char.ConvertFromUtf32(codePoint), 0);
            return cat == UnicodeCategory.UppercaseLetter
                || cat == UnicodeCategory.LowercaseLetter
                || cat == UnicodeCategory.TitlecaseLetter
                || cat == UnicodeCategory.ModifierLetter
                || cat == UnicodeCategory.OtherLetter;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMaxStandardizedLength(int srcLen) {
            // Maximum expansion is +2 chars per >=8-char token (e.g. "abdirahman" -> "abdul rahman"), well within 1.5x + 4.
            return srcLen + (srcLen >> 1) + 4;
        }

        /// <summary>Standardizes pre-normalized lowercase space-separated name tokens from
        /// <paramref name="source"/> into <paramref name="outBuf"/>. Returns the written length,
        /// or <c>-1</c> if <paramref name="outBuf"/> is too small.</summary>
        private static int StandardizeCore(CharSpan source, CharBuffer outBuf, bool isFamilyName) {
            int srcLen = source.Length;
            int cap = outBuf.Length;
            int outLen = 0;
            int pos = 0;

            while (pos < srcLen) {
                CharSpan t0 = NextToken(source, pos, out int after0);
                if (t0.Length == 0) break;

                CharSpan t1 = NextToken(source, after0, out int after1);
                int after2 = after1;
                CharSpan t2 = (t1.Length > 0) ? NextToken(source, after1, out after2) : CharSpan.Empty;

                // 1. Arabic theophoric "abd" / transposed "adb" forms (always evaluated first)
                if (t0.Length >= 3 && t0[0] == 'a'
                    && ((t0[1] == 'b' && t0[2] == 'd') || (t0[1] == 'd' && t0[2] == 'b'))) {
                    int abdStatus = TryEmitArabicAbd(t0, t1, t2, outBuf, cap, ref outLen, out int tokensConsumed);
                    if (abdStatus < 0) return -1;
                    if (abdStatus > 0) {
                        pos = (tokensConsumed == 3) ? after2 : ((tokensConsumed == 2) ? after1 : after0);
                        continue;
                    }
                }

                // 2. Multi-word Dutch/German & Romance particles (3-token forms, always safe)
                if (t2.Length >= 2) {
                    bool join3 =
                        (SpanEquals(t0, "van") && (SpanEquals(t1, "der") || SpanEquals(t1, "den") || SpanEquals(t1, "de")))
                        || (SpanEquals(t0, "von") && SpanEquals(t1, "der"))
                        || (SpanEquals(t0, "de") && (SpanEquals(t1, "la") || SpanEquals(t1, "los") || SpanEquals(t1, "las")));
                    if (join3) {
                        if (!TryEmitJoinedThree(outBuf, cap, ref outLen, t0, t1, t2)) return -1;
                        pos = after2;
                        continue;
                    }
                }

                // 3. Two-token particle joins (always-safe forms + surname-only forms)
                if (t1.Length >= 2) {
                    bool join2 =
                        // Split form where article was already joined to root: "van derpool", "de lacruz", "de losreyes"
                        (SpanEquals(t0, "van") && ((SpanStartsWith(t1, "der") && t1.Length >= 5)
                                                   || (SpanStartsWith(t1, "den") && t1.Length >= 5)
                                                   || (SpanStartsWith(t1, "de") && t1.Length >= 4)))
                        || (SpanEquals(t0, "von") && SpanStartsWith(t1, "der") && t1.Length >= 5)
                        || (SpanEquals(t0, "de") && ((SpanStartsWith(t1, "la") && t1.Length >= 4)
                                                     || (SpanStartsWith(t1, "los") && t1.Length >= 5)
                                                     || (SpanStartsWith(t1, "las") && t1.Length >= 5)))
                        // Unambiguous pre-joined Dutch/German particles & mc/st
                        || SpanEquals(t0, "vander") || SpanEquals(t0, "vanden") || SpanEquals(t0, "vande") || SpanEquals(t0, "vonder")
                        || SpanEquals(t0, "mc") || SpanEquals(t0, "st")
                        // Surname-only particles (enabled only when isFamilyName == true)
                        || (isFamilyName && IsSurnameOnlyParticle(t0));

                    if (join2) {
                        if (!TryEmitJoinedTwo(outBuf, cap, ref outLen, t0, t1)) return -1;
                        pos = after1;
                        continue;
                    }
                }

                // Default: emit token as-is
                if (!TryEmitToken(outBuf, cap, ref outLen, t0)) return -1;
                pos = after0;
            }

            return outLen;
        }

        /// <summary>Attempts to handle Arabic theophoric <c>abd</c> / transposed <c>adb</c> tokens.
        /// Returns <c>1</c> if handled, <c>0</c> if not matched, or <c>-1</c> on buffer overflow.</summary>
        private static int TryEmitArabicAbd(
            CharSpan t0,
            CharSpan t1,
            CharSpan t2,
            CharBuffer outBuf,
            int cap,
            ref int outLen,
            out int tokensConsumed) {
            tokensConsumed = 0;
            bool isTransposed = (t0[1] == 'd');
            int len0 = t0.Length;

            // Case A: Exact "abd" (or transposed "adb" followed by an Arabic article)
            if (len0 == 3) {
                if (t1.Length == 0) return 0;

                // "abd allah" -> "abdullah"
                if (SpanEquals(t1, "allah")) {
                    tokensConsumed = 2;
                    return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdullah") ? 1 : -1;
                }

                // "abd" + moon article ("al", "el", "ul", "il", "oul")
                if (IsMoonArticle(t1)) {
                    if (SpanEquals(t2, "lah") || SpanEquals(t2, "allah")) {
                        tokensConsumed = 3;
                        return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdullah") ? 1 : -1;
                    }
                    if (SpanEquals(t2, "la")) {
                        tokensConsumed = 3;
                        return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdulla") ? 1 : -1;
                    }
                    tokensConsumed = 2;
                    return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdul") ? 1 : -1;
                }

                // "abd" + assimilated sun-letter article matching t2's initial consonant ("abd ar rahman" -> "abdul rahman")
                if (t2.Length > 0 && IsSunArticleMatching(t1, t2)) {
                    tokensConsumed = 2;
                    return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdul") ? 1 : -1;
                }

                // "abd" + article glued onto root ("abd alrahman", "abd elaziz", "abd ellah")
                int artLen = GetMoonArticlePrefixLength(t1);
                if (artLen > 0 && t1.Length > artLen) {
                    CharSpan rem = t1.Slice(artLen);
                    int lahStatus = TryEmitAbdullahIfMatches(rem, outBuf, cap, ref outLen);
                    if (lahStatus != 0) {
                        tokensConsumed = 2;
                        return lahStatus;
                    }
                    if (rem.Length >= 4) {
                        tokensConsumed = 2;
                        return TryEmitLiteralPlusToken(outBuf, cap, ref outLen, "abdul", rem) ? 1 : -1;
                    }
                }
                return 0;
            }

            // Case B: "abd" + moon article ("abdul", "abdel", "abdal", "abdil", "abdoul", incl. transposed "adb*")
            int prefixArtLen = GetMoonArticlePrefixLength(t0.Slice(3));
            if (prefixArtLen > 0) {
                int fullPrefixLen = 3 + prefixArtLen;
                if (len0 == fullPrefixLen) {
                    // Standalone "abdul"/"abdel"/"abdal"/"abdil"/"abdoul"
                    if (SpanEquals(t1, "lah") || SpanEquals(t1, "allah")) {
                        tokensConsumed = 2;
                        return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdullah") ? 1 : -1;
                    }
                    if (SpanEquals(t1, "la")) {
                        tokensConsumed = 2;
                        return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdulla") ? 1 : -1;
                    }
                    tokensConsumed = 1;
                    return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdul") ? 1 : -1;
                }

                // Concatenated "abd(a|e|u|i|ou)l<rem>"
                CharSpan rem = t0.Slice(fullPrefixLen);
                int lahStatus = TryEmitAbdullahIfMatches(rem, outBuf, cap, ref outLen);
                if (lahStatus != 0) {
                    tokensConsumed = 1;
                    return lahStatus;
                }
                if (rem.Length >= 4 && !EndsWithSlavicPatronymic(rem)) {
                    tokensConsumed = 1;
                    return TryEmitLiteralPlusToken(outBuf, cap, ref outLen, "abdul", rem) ? 1 : -1;
                }
                // Short non-Abdullah tail (len <= 3) or patronymic surname: preserve word as-is (fixing adb->abd if transposed)
                if (isTransposed) {
                    tokensConsumed = 1;
                    return TryEmitTransposedAbd(outBuf, cap, ref outLen, t0) ? 1 : -1;
                }
                return 0;
            }

            // Remaining rules apply only to non-transposed "abd*"
            if (isTransposed) return 0;

            // Case C: Sun-letter prefix before space ("abdur rahman", "abdus salam", "abdush shakur", "abdun nasir")
            if (t1.Length > 0 && IsSunArticleMatching(t0.Slice(3), t1)) {
                tokensConsumed = 1;
                return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdul") ? 1 : -1;
            }

            // Case D: Concatenated sun-letter assimilation: "abd[aeu]CC<tail>" (e.g. "abdurrahman", "abdussalam")
            if (len0 >= 8 && (t0[3] == 'a' || t0[3] == 'e' || t0[3] == 'u')) {
                char c4 = t0[4];
                if (c4 == t0[5] && (c4 == 'r' || c4 == 's' || c4 == 'n' || c4 == 't' || c4 == 'd' || c4 == 'z')) {
                    CharSpan rem = t0.Slice(5);
                    if (rem.Length >= 4 && !EndsWithSlavicPatronymic(rem)) {
                        tokensConsumed = 1;
                        return TryEmitLiteralPlusToken(outBuf, cap, ref outLen, "abdul", rem) ? 1 : -1;
                    }
                }
                // "abdushshakur" -> "abdul shakur"
                if (len0 >= 10 && c4 == 's' && t0[5] == 'h' && t0[6] == 's' && t0[7] == 'h') {
                    CharSpan rem = t0.Slice(6);
                    if (!EndsWithSlavicPatronymic(rem)) {
                        tokensConsumed = 1;
                        return TryEmitLiteralPlusToken(outBuf, cap, ref outLen, "abdul", rem) ? 1 : -1;
                    }
                }
            }

            // Case E: Joined "abdu<rem>" (article/consonant dropped, e.g. "abdurahman", "abdurhman", "abduwahab")
            // and East African "abdi<rem>" (e.g. "abdirahman", "abdikadir").
            // Guard English "abduct*" and Slavic patronymics; short tails (len <= 3, e.g. "abdiel", "abdias") stay untouched.
            if (len0 >= 8 && (t0[3] == 'u' || t0[3] == 'i')) {
                CharSpan rem = t0.Slice(4);
                bool isEnglishAbduct = (t0[3] == 'u' && SpanStartsWith(rem, "ct"));
                if (!isEnglishAbduct && !EndsWithSlavicPatronymic(rem)) {
                    tokensConsumed = 1;
                    return TryEmitLiteralPlusToken(outBuf, cap, ref outLen, "abdul", rem) ? 1 : -1;
                }
            }

            return 0;
        }

        private static int TryEmitAbdullahIfMatches(CharSpan rem, CharBuffer outBuf, int cap, ref int outLen) {
            if (SpanEquals(rem, "lah") || SpanEquals(rem, "ah") || SpanEquals(rem, "allah")) {
                return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdullah") ? 1 : -1;
            }
            if (SpanEquals(rem, "la")) {
                return TryEmitLiteralToken(outBuf, cap, ref outLen, "abdulla") ? 1 : -1;
            }
            // Keep Abdullah derivatives such as "abdullahi" as a single word
            if (SpanStartsWith(rem, "lah")) {
                return TryEmitLiteralJoined(outBuf, cap, ref outLen, "abdul", rem) ? 1 : -1;
            }
            return 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsMoonArticle(CharSpan s) {
            return SpanEquals(s, "al") || SpanEquals(s, "el") || SpanEquals(s, "ul")
                || SpanEquals(s, "il") || SpanEquals(s, "oul");
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMoonArticlePrefixLength(CharSpan s) {
            if (s.Length >= 2 && s[1] == 'l' && (s[0] == 'a' || s[0] == 'e' || s[0] == 'u' || s[0] == 'i')) {
                return 2;
            }
            if (s.Length >= 3 && s[0] == 'o' && s[1] == 'u' && s[2] == 'l') {
                return 3;
            }
            return 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsSunArticleMatching(CharSpan article, CharSpan nextWord) {
            if (nextWord.Length == 0) return false;
            if (article.Length == 2 && (article[0] == 'a' || article[0] == 'e' || article[0] == 'u')) {
                char c = article[1];
                return c == nextWord[0] && (c == 'r' || c == 's' || c == 'n' || c == 't' || c == 'd' || c == 'z');
            }
            if (article.Length == 3 && (article[0] == 'a' || article[0] == 'u') && article[1] == 's' && article[2] == 'h') {
                return nextWord.Length >= 2 && nextWord[0] == 's' && nextWord[1] == 'h';
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool EndsWithSlavicPatronymic(CharSpan s) {
            int len = s.Length;
            return (len >= 3 && (s[len - 2] == 'o' || s[len - 2] == 'e') && s[len - 1] == 'v')
                || (len >= 4 && (s[len - 3] == 'o' || s[len - 3] == 'e') && s[len - 2] == 'v' && s[len - 1] == 'a');
        }

        private static bool IsSurnameOnlyParticle(CharSpan t) {
            switch (t.Length) {
                case 2:
                    return SpanEquals(t, "de") || SpanEquals(t, "da") || SpanEquals(t, "di") || SpanEquals(t, "du")
                        || SpanEquals(t, "la") || SpanEquals(t, "le") || SpanEquals(t, "al") || SpanEquals(t, "el");
                case 3:
                    return SpanEquals(t, "van") || SpanEquals(t, "von") || SpanEquals(t, "del")
                        || SpanEquals(t, "san") || SpanEquals(t, "mac");
                case 4:
                    return SpanEquals(t, "dela");
                case 5:
                    return SpanEquals(t, "delos") || SpanEquals(t, "delas") || SpanEquals(t, "della") || SpanEquals(t, "santa");
                default:
                    return false;
            }
        }

        private static CharSpan NextToken(CharSpan source, int start, out int nextPos) {
            int len = source.Length;
            int i = start;
            while (i < len && source[i] == ' ') i++;
            if (i >= len) {
                nextPos = len;
                return CharSpan.Empty;
            }
            int tokStart = i;
            while (i < len && source[i] != ' ') i++;
            nextPos = i;
            return source.Slice(tokStart, i - tokStart);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool SpanEquals(CharSpan span, string literal) {
            if (span.Length != literal.Length) return false;
            for (int i = 0; i < literal.Length; i++) {
                if (span[i] != literal[i]) return false;
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool SpanStartsWith(CharSpan span, string prefix) {
            if (span.Length < prefix.Length) return false;
            for (int i = 0; i < prefix.Length; i++) {
                if (span[i] != prefix[i]) return false;
            }
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitToken(CharBuffer outBuf, int cap, ref int outLen, CharSpan tok) {
            int space = (outLen > 0) ? 1 : 0;
            if (outLen + space + tok.Length > cap) return false;
            if (space != 0) outBuf[outLen++] = ' ';
            for (int i = 0; i < tok.Length; i++) outBuf[outLen++] = tok[i];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitLiteralToken(CharBuffer outBuf, int cap, ref int outLen, string literal) {
            int space = (outLen > 0) ? 1 : 0;
            if (outLen + space + literal.Length > cap) return false;
            if (space != 0) outBuf[outLen++] = ' ';
            for (int i = 0; i < literal.Length; i++) outBuf[outLen++] = literal[i];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitLiteralPlusToken(CharBuffer outBuf, int cap, ref int outLen, string literal, CharSpan tok) {
            int space = (outLen > 0) ? 1 : 0;
            if (outLen + space + literal.Length + 1 + tok.Length > cap) return false;
            if (space != 0) outBuf[outLen++] = ' ';
            for (int i = 0; i < literal.Length; i++) outBuf[outLen++] = literal[i];
            outBuf[outLen++] = ' ';
            for (int i = 0; i < tok.Length; i++) outBuf[outLen++] = tok[i];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitLiteralJoined(CharBuffer outBuf, int cap, ref int outLen, string literal, CharSpan tok) {
            int space = (outLen > 0) ? 1 : 0;
            if (outLen + space + literal.Length + tok.Length > cap) return false;
            if (space != 0) outBuf[outLen++] = ' ';
            for (int i = 0; i < literal.Length; i++) outBuf[outLen++] = literal[i];
            for (int i = 0; i < tok.Length; i++) outBuf[outLen++] = tok[i];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitTransposedAbd(CharBuffer outBuf, int cap, ref int outLen, CharSpan tok) {
            int space = (outLen > 0) ? 1 : 0;
            if (outLen + space + tok.Length > cap) return false;
            if (space != 0) outBuf[outLen++] = ' ';
            outBuf[outLen++] = 'a';
            outBuf[outLen++] = 'b';
            outBuf[outLen++] = 'd';
            for (int i = 3; i < tok.Length; i++) outBuf[outLen++] = tok[i];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitJoinedTwo(CharBuffer outBuf, int cap, ref int outLen, CharSpan t0, CharSpan t1) {
            int space = (outLen > 0) ? 1 : 0;
            if (outLen + space + t0.Length + t1.Length > cap) return false;
            if (space != 0) outBuf[outLen++] = ' ';
            for (int i = 0; i < t0.Length; i++) outBuf[outLen++] = t0[i];
            for (int i = 0; i < t1.Length; i++) outBuf[outLen++] = t1[i];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryEmitJoinedThree(CharBuffer outBuf, int cap, ref int outLen, CharSpan t0, CharSpan t1, CharSpan t2) {
            int space = (outLen > 0) ? 1 : 0;
            if (outLen + space + t0.Length + t1.Length + t2.Length > cap) return false;
            if (space != 0) outBuf[outLen++] = ' ';
            for (int i = 0; i < t0.Length; i++) outBuf[outLen++] = t0[i];
            for (int i = 0; i < t1.Length; i++) outBuf[outLen++] = t1[i];
            for (int i = 0; i < t2.Length; i++) outBuf[outLen++] = t2[i];
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetMaxOutputLength(int srcLen) {
            // Worst-case expansion is non-initial 'x' -> "cs" (cannot repeat consecutively due to dedup),
            // plus leading "mc" -> "mac" (+1) and eeEnd (+1). Using srcLen * 2 + 2 is always safe.
            return (srcLen * 2) + 2;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int SimplifyEntry(CharSpan source, CharBuffer outBuf) {
            int len = source.Length;
            bool eeEnd = false;
            if (len >= 2) {
                char last = source[len - 1];
                char prev = source[len - 2];
                if (prev == 'e') {
                    if (last == 'e') {
                        eeEnd = true;
                    } else if (len >= 3 && source[len - 3] == 'e' && (last == 'n' || last == 't')) {
                        return SimplifyWithEndingPrep(source, outBuf);
                    }
                } else if (len >= 4 && (last == 'i' || last == 'y') && prev == 'c'
                           && source[len - 3] == 'c' && source[len - 4] == 'i') {
                    return SimplifyWithEndingPrep(source, outBuf);
                }
            }
            return SimplifyCore(source, eeEnd, outBuf);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int ApplyEndingPrep(CharBuffer prep, int pLen) {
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

        private static int SimplifyCore(CharSpan src, bool eeEnd, CharBuffer outBuf) {
            int pLen = src.Length;
            bool mcName = (pLen > 4 && src[0] == 'm' && src[1] == 'a' && src[2] == 'c' && src[3] == 'c');
            bool isExactLeigh = (pLen == 5 && src[0] == 'l' && src[1] == 'e' && src[2] == 'i' && src[3] == 'g' && src[4] == 'h');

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
                    if (outLen == 0 || prev != 'u') {
                        outBuf[outLen++] = 'u';
                        prev = 'u';
                    }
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
                                if (outLen == 0 || prev != 'a') {
                                    outBuf[outLen++] = 'a';
                                    prev = 'a';
                                }
                                i++; // consume 'e' (reinterpreted as 'i')
                                if (i < pLen && src[i] == 'i') continue;
                                if (outLen == 0 || prev != 'i') {
                                    outBuf[outLen++] = 'i';
                                    prev = 'i';
                                    hasI = true;
                                }
                                if (!(i + 1 < pLen && src[i] == 'h' && src[i + 1] == 'i')) {
                                    while (i < pLen && src[i] == 'h') i++;
                                }
                                continue;
                            }
                        }
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'a');
                        break;
                    case 'e':
                        if (next == 'i' && !isExactLeigh && i + 2 < pLen && src[i + 1] == 'g' && src[i + 2] == 'h') {
                            // Inline Stage 1: eigh -> ei (except exact "leigh")
                            if (outLen == 0 || prev != 'e') {
                                outBuf[outLen++] = 'e';
                                prev = 'e';
                            }
                            i += 3; // skip i, g, h
                            if (i < pLen && src[i] == 'i') continue;
                            if (outLen == 0 || prev != 'i') {
                                outBuf[outLen++] = 'i';
                                prev = 'i';
                                hasI = true;
                            }
                            if (!(i + 1 < pLen && src[i] == 'h' && src[i + 1] == 'i')) {
                                while (i < pLen && src[i] == 'h') i++;
                            }
                            continue;
                        }
                        skipH = !(next == 'h' && i + 1 < pLen && src[i + 1] == 'e');
                        break;
                    case 'i':
                        if (next == 'e' && !isExactLeigh && i + 2 < pLen && src[i + 1] == 'g' && src[i + 2] == 'h') {
                            // Inline Stage 1: iegh -> ie
                            if (outLen == 0 || prev != 'i') {
                                outBuf[outLen++] = 'i';
                                prev = 'i';
                                hasI = true;
                            }
                            i += 3; // skip e, g, h
                            if (i < pLen && src[i] == 'e') continue;
                            if (outLen == 0 || prev != 'e' || (i >= pLen && outLen > 1 && prev == 'e')) {
                                outBuf[outLen++] = 'e';
                                prev = 'e';
                            }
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
                        if (next == 'h' && i < pLen - 1) {
                            // Skip h after c in chr, chl, or chol at start or after a/e/i/u
                            char n2 = src[i + 1];
                            skipH = (n2 == 'r' || n2 == 'l')
                                    || ((outLen == 0 || prev == 'i' || prev == 'e' || prev == 'a' || prev == 'u')
                                        && n2 == 'o' && i < pLen - 2 && src[i + 2] == 'l');
                        } else if (next == 'g') {
                            if (outLen == 2 && outBuf[0] == 'm' && outBuf[1] == 'a') {
                                current = 'g';
                            }
                            i++;
                        } else if ((next == 'e' || next == 'i' || next == 'y')
                                   && (outLen != 2 || !mcName)) {
                            current = 's';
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
                        current = 'c';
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
                        current = 'c';
                        skipH = true;
                        if (next == 'h') {
                            i++;
                        } else if (outLen != 0 && next == 'u') {
                            i++;
                            if (i == pLen - 1 && src[i] == 'e') {
                                i++;
                            }
                        }
                        break;
                    case 's':
                        if (next == 'c' && i + 1 < pLen && src[i + 1] == 'h') {
                            // sch -> sh (deduplicating against a preceding 's')
                            if (outLen == 0 || prev != 's') {
                                outBuf[outLen++] = 's';
                                prev = 's';
                            }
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
                            && (next == '\0' || (prev != 'i' && prev != 'y'))
                            && next != 'o') {
                            current = 'u';
                        }
                        skipH = true;
                        break;
                    case 'x':
                        if (outLen != 0) {
                            if (outLen > 1 && prev == 's' && outBuf[outLen - 2] == 'c') {
                                continue;
                            }
                            if (prev != 'c') {
                                outBuf[outLen++] = 'c';
                                prev = 'c';
                            }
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
                    && (outLen == 0 || prev != current
                        || (current == 'e' && i >= pLen && outLen > 1 && prev == 'e'))) {
                    outBuf[outLen++] = current;
                    prev = current;
                    if (current == 'i') hasI = true;
                    else if (current == 'd') hasD = true;
                }

                if (i < pLen) {
                    char orig = src[i - 1];
                    bool skipCurrent = (orig != current);
                    if (skipCurrent || skipH) {
                        char p = src[i];
                        if ((skipCurrent && p == orig) || (skipH && p == 'h')) {
                            i++;
                            while (i < pLen && ((skipCurrent && src[i] == orig) || (skipH && src[i] == 'h'))) {
                                i++;
                            }
                        }
                    }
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
                                if (!applyCle && (last2 == 'b' || last2 == 'c' || last2 == 'd'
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
                        } else if (outLen > 4 && (last == 's' || last == 'z')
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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsVowel(char c) {
            uint idx = (uint)(c - 'a');
            return idx < 26u && ((1u << (int)idx) & 0x00104111u) != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsUnstressedFinalConsonant(char c) {
            uint idx = (uint)(c - 'a');
            // Excludes a,e,i,o,u (vowels) and y,s,z,h,w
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
