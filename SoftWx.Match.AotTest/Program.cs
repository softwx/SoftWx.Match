// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match.AotTest {
    internal static class Program {
        public static int Main() {
            // Interface dispatch (IDistance / ISimilarity)
            VerifyDistance(new Levenshtein(), "flintstone", "hanson", 6.0, 2, -1.0, "IDistance Levenshtein");
            VerifySimilarity(new Levenshtein(128), "flintstone", "hanson", 0.4, 0.75, -1.0, "ISimilarity Levenshtein");
            VerifyDistance(new DamerauOSA(), "flintstone", "flintsotne", 1.0, 1, 1.0, "IDistance DamerauOSA");
            VerifySimilarity(new DamerauOSA(128), "flintstone", "flintsotne", 0.9, 0.75, 0.9, "ISimilarity DamerauOSA");
            VerifySimilarity(new JaroWinkler(), "martha", "marhta", 17.3 / 18.0, 0.99, -1.0, "ISimilarity JaroWinkler");
            VerifySimilarity(new JaroWinkler(0.25), "martha", "marhta", 71.0 / 72.0, 0.95, 71.0 / 72.0, "ISimilarity JaroWinkler(0.25)");
            VerifySimilarity(new BigramDice(), "martha", "marhta", 0.4, 0.75, -1.0, "ISimilarity BigramDice");
            VerifySimilarity(new BigramDice(sortPairs: true), "martha", "marhta", 2.0 / 3.0, 0.5, 2.0 / 3.0, "ISimilarity BigramDice(sortPairs)");
            VerifyDistance(new Editex(), "zantac", "xanax", 5.0, 4, -1.0, "IDistance Editex");
            VerifySimilarity(new Editex(), "zantac", "xanax", 7.0 / 12.0, 0.5, 7.0 / 12.0, "ISimilarity Editex");

            // Concrete + ReadOnlySpan<char> overloads
            var lev = new Levenshtein();
            var dam = new DamerauOSA();
            ReadOnlySpan<char> span1 = "fred flintstone".AsSpan(5);
            ReadOnlySpan<char> span2 = "hanson".AsSpan();
            ReadOnlySpan<char> span3 = "flintsotne".AsSpan();

            AssertEqual(6.0, lev.Distance(span1, span2), "Levenshtein span Distance");
            AssertEqual(-1.0, lev.Distance(span1, span2, 2), "Levenshtein span bounded Distance");
            AssertEqual(0.4, lev.Similarity(span1, span2), "Levenshtein span Similarity");
            AssertEqual(0.4, lev.Similarity(span1, span2, 0.4), "Levenshtein span bounded Similarity");

            AssertEqual(1.0, dam.Distance(span1, span3), "DamerauOSA span Distance");
            AssertEqual(1.0, dam.Distance(span1, span3, 1), "DamerauOSA span bounded Distance");
            AssertEqual(0.9, dam.Similarity(span1, span3), "DamerauOSA span Similarity");
            AssertEqual(0.9, dam.Similarity(span1, span3, 0.75), "DamerauOSA span bounded Similarity");

            // Thread-safe static & extension methods (per-thread buffer path)
            AssertEqual(6, Distance.Levenshtein("flintstone", "hanson"), "Static Levenshtein");
            AssertEqual(-1, "flintstone".Levenshtein("hanson", 2), "Extension Levenshtein bounded");
            AssertEqual(6, span1.Levenshtein(span2), "Span extension Levenshtein");
            AssertEqual(1, Distance.DamerauOSA("flintstone", "flintsotne"), "Static DamerauOSA");
            AssertEqual(1, span1.DamerauOSA(span3, 1), "Span extension DamerauOSA bounded");
            AssertEqual(0.4, Similarity.Levenshtein(span1, span2), "Static Similarity.Levenshtein span");
            AssertEqual(0.9, Similarity.DamerauOSA(span1, span3, 0.75), "Static Similarity.DamerauOSA span bounded");

            // Oversized (> 4096 chars, the per-thread buffer cap) path exercising ArrayPool<int>.Shared
            string long1 = "x" + new string('a', 4198) + "y";
            string long2 = "z" + new string('a', 4198) + "w";
            AssertEqual(2.0, lev.Distance(long1, long2), "Levenshtein oversized");
            AssertEqual(2, Distance.Levenshtein(long1, long2, 2), "Static Levenshtein oversized bounded");
            AssertEqual(2.0, dam.Distance(long1, long2), "DamerauOSA oversized");
            AssertEqual(2, Distance.DamerauOSA(long1, long2, 2), "Static DamerauOSA oversized bounded");

            // Null handling & validation
            AssertEqual(0, Distance.Levenshtein(null, null), "Null Levenshtein");
            AssertEqual(1.0, Similarity.DamerauOSA(null, null), "Null DamerauOSA similarity");
            try {
                _ = Similarity.Levenshtein("a", "b", 1.5);
                throw new InvalidOperationException("Expected ArgumentOutOfRangeException was not thrown.");
            } catch (ArgumentOutOfRangeException) {
                // expected
            }

            // JaroWinkler (static & instance, spans, custom prefixScale, minSimilarity, per-thread cache at 70 chars vs ArrayPool above 512 combined chars)
            var jw = new JaroWinkler();
            var jwZero = new JaroWinkler(0.0);
            AssertEqual(17.3 / 18.0, Similarity.JaroWinkler("martha", "marhta"), "Static JaroWinkler");
            AssertEqual(17.3 / 18.0, jw.Similarity("martha".AsSpan(), "marhta".AsSpan()), "Instance JaroWinkler span");
            AssertEqual(17.3 / 18.0, Similarity.JaroWinkler("martha".AsSpan(), "marhta".AsSpan(), 0.95), "Static JaroWinkler span bounded pass");
            AssertEqual(-1.0, Similarity.JaroWinkler("martha", "marhta", 0.99), "Static JaroWinkler bounded fail");
            AssertEqual(17.0 / 18.0, jwZero.Similarity("martha", "marhta"), "JaroWinkler prefixScale=0");
            AssertEqual(1.0, Similarity.JaroWinkler(null, null), "Null JaroWinkler");

            string jw70a = "x" + new string('a', 68) + "y";
            string jw70b = "z" + new string('a', 68) + "w";
            AssertEqual(103.0 / 105.0, Similarity.JaroWinkler(jw70a, jw70b), "Static JaroWinkler cached 70-char");
            AssertEqual(103.0 / 105.0, jw.Similarity(jw70a.AsSpan(), jw70b.AsSpan(), 0.95), "Instance JaroWinkler cached 70-char bounded");

            string jw600a = "abcd" + new string('e', 595) + "x";
            string jw600b = "abcd" + new string('e', 595) + "y";
            AssertEqual(899.4 / 900.0, Similarity.JaroWinkler(jw600a, jw600b), "Static JaroWinkler ArrayPool 600-char");
            AssertEqual(899.4 / 900.0, jw.Similarity(jw600a, jw600b, 0.99), "Instance JaroWinkler ArrayPool 600-char bounded");

            try {
                _ = new JaroWinkler(0.3);
                throw new InvalidOperationException("Expected ArgumentOutOfRangeException was not thrown.");
            } catch (ArgumentOutOfRangeException) {
                // expected
            }

            // BigramDice static methods (spans, minSimilarity, ArrayPool above 512 bigrams); instances are covered by VerifySimilarity above
            AssertEqual(0.4, Similarity.BigramDice("martha", "marhta"), "Static BigramDice");
            AssertEqual(0.4, Similarity.BigramDice("martha".AsSpan(), "marhta".AsSpan(), 0.4), "Static BigramDice span bounded pass");
            AssertEqual(-1.0, Similarity.BigramDice("martha", "marhta", 0.5), "Static BigramDice bounded fail");
            AssertEqual(1.0, Similarity.BigramDice(null, null), "Null BigramDice");
            string dice601a = "x" + new string('a', 599) + "y";
            string dice601b = "z" + new string('a', 599) + "w";
            AssertEqual(598.0 / 600.0, Similarity.BigramDice(dice601a, dice601b), "Static BigramDice ArrayPool 601-char");

            // Editex static methods (spans, maxDistance, minSimilarity, ArrayPool beyond the 4096-int per-thread buffers); instances are covered above
            AssertEqual(1, Distance.Editex("smith", "smyth"), "Static Editex");
            AssertEqual(0, "Allan".AsSpan().Editex("alan".AsSpan(), 0), "Static Editex span doubled letter");
            AssertEqual(-1, Distance.Editex("zantac", "xanax", 4), "Static Editex bounded fail");
            AssertEqual(0.9, Similarity.Editex("smith".AsSpan(), "smyth".AsSpan(), 0.9), "Static Editex similarity bounded pass");
            AssertEqual(1.0, Similarity.Editex(null, null), "Null Editex");
            string editex4101a = new string('a', 4100) + "b";
            string editex4101b = new string('a', 4100) + "c";
            AssertEqual(2, Distance.Editex(editex4101a, editex4101b), "Static Editex ArrayPool 4101-char");

            // DoubleMetaphone (string, span, maxLength, Match levels, ArrayPool beyond the 128-char shared stack buffer: 64 per code in Encode, 32 in Match)
            var (smithPrimary, smithAlternate) = DoubleMetaphone.Encode("smith");
            AssertEqualString("SM0", smithPrimary, "DoubleMetaphone primary");
            AssertEqualString("XMT", smithAlternate, "DoubleMetaphone alternate");
            AssertEqualString("ARKTKT", DoubleMetaphone.Encode("architect", 10).Primary, "DoubleMetaphone maxLength");
            AssertEqualString("", DoubleMetaphone.Encode(null).Alternate, "DoubleMetaphone null");
            Span<char> metaphonePrimary = stackalloc char[4], metaphoneAlternate = stackalloc char[4];
            DoubleMetaphone.Encode("SCHNEIDER".AsSpan(), metaphonePrimary, metaphoneAlternate, out int metaphonePrimaryLength, out int metaphoneAlternateLength);
            AssertEqualString("XNTR", metaphonePrimary.Slice(0, metaphonePrimaryLength).ToString(), "DoubleMetaphone span primary");
            AssertEqualString("SNTR", metaphoneAlternate.Slice(0, metaphoneAlternateLength).ToString(), "DoubleMetaphone span alternate");
            AssertEqual((int)DoubleMetaphoneMatch.Normal, (int)DoubleMetaphone.Match("smith", "schmidt"), "DoubleMetaphone Match");
            AssertEqual((int)DoubleMetaphoneMatch.Strong, (int)DoubleMetaphone.Match(DoubleMetaphone.Encode("kathryn"), DoubleMetaphone.Encode("catherine")), "DoubleMetaphone Match codes");
            AssertEqual(150, DoubleMetaphone.Encode(new string('b', 300).Replace("bb", "ba"), 1000).Primary.Length, "DoubleMetaphone ArrayPool 300-char");

            // Amphone (string, span, maxLength, Match, ArrayPool beyond the 128-char stack buffer)
            AssertEqualString("KTRNA", Amphone.Encode("catherine"), "Amphone string");
            AssertEqualString("KRSTFR", Amphone.Encode("CHRISTOPHER".AsSpan(), 6), "Amphone span maxLength");
            AssertEqualString("", Amphone.Encode(null), "Amphone null");
            Span<char> amphoneCode = stackalloc char[Amphone.DefaultMaxLength];
            AssertEqualString("JNO", amphoneCode.Slice(0, Amphone.Encode("john", amphoneCode)).ToString(), "Amphone span code");
            if (!Amphone.Match("stephen", "steven") || Amphone.Match("john", "jane")) throw new InvalidOperationException("Amphone.Match failed.");
            AssertEqual(151, Amphone.Encode(new string('b', 300).Replace("bb", "ba"), 1000).Length, "Amphone ArrayPool 300-char");

            // Transform.SimplifiedWord (string, span, TrySimplifiedWord, oversized ArrayPool path beyond the 512-char per-thread buffer)
            AssertEqualString("ashly", Transform.SimplifiedWord("ashleigh"), "Transform.SimplifiedWord string");
            AssertEqualString("shnider", "schneider".SimplifiedWord(), "Transform.SimplifiedWord extension");
            AssertEqualString("alen", "allen smith".AsSpan(0, 5).SimplifiedWord(), "Transform.SimplifiedWord span");
            AssertEqualString(null, Transform.SimplifiedWord((string?)null), "Transform.SimplifiedWord null");
            AssertEqualString(string.Empty, Transform.SimplifiedWord(string.Empty), "Transform.SimplifiedWord empty");
            Span<char> simplifiedBuf = stackalloc char[32];
            if (!Transform.TrySimplifiedWord("jacqueline".AsSpan(), simplifiedBuf, out int simplifiedLen)
                || !simplifiedBuf.Slice(0, simplifiedLen).SequenceEqual("jakeline".AsSpan())) {
                throw new InvalidOperationException("Transform.TrySimplifiedWord failed.");
            }
            string longSimplifiedWord = "sch" + new string('b', 300) + "eigh";
            AssertEqualString("shby", longSimplifiedWord.SimplifiedWord(), "Transform.SimplifiedWord oversized");

            // Transform.NormalizeString (ASCII, Unicode FormD, DigitHandling, span, TryNormalizeString, oversized)
            AssertEqualString("jose obrien munoz", Transform.NormalizeString("  José O'Brien-Muñoz  "), "Transform.NormalizeString Unicode");
            AssertEqualString("weiss lukasz soren", "Weiß; Łukasz^Søren".NormalizeString(), "Transform.NormalizeString non-decomposable");
            AssertEqualString("123 oak st apt 4b", "123 Oak St., Apt #4B".NormalizeString(), "Transform.NormalizeString Keep digits");
            AssertEqualString("john lopez", "J0hn 10pez 99".NormalizeString(digitHandling: DigitHandling.CommonTypos), "Transform.NormalizeString CommonTypos");
            AssertEqualString("jose munoz", "Jose\u0301 Mun\u0303oz".NormalizeString(), "Transform.NormalizeString decomposed accents");
            AssertEqualString("\u0438\u0432\u0430\u043d \u043f\u0435\u0442\u0440\u043e\u0432 \u03bd\u03b9\u03ba\u03bf\u03c3 \uae40\ubbfc\uc900 ab",
                "\u0418\u0432\u0430\u043d-\u041f\u0435\u0442\u0440\u043e\u0432 \u039d\u03af\u03ba\u03bf\u03c2 \uae40\ubbfc\uc900 a\uD800b".NormalizeString(), "Transform.NormalizeString other scripts");
            AssertEqualString(null, Transform.NormalizeString((string?)null), "Transform.NormalizeString null");
            AssertEqualString(string.Empty, Transform.NormalizeString(string.Empty), "Transform.NormalizeString empty");
            Span<char> normBuf = stackalloc char[64];
            if (!Transform.TryNormalizeString("  St. John O'Brien  ".AsSpan(), normBuf, out int normLen)
                || !normBuf.Slice(0, normLen).SequenceEqual("st john obrien".AsSpan())) {
                throw new InvalidOperationException("Transform.TryNormalizeString failed.");
            }
            string longNorm = "  " + new string('A', 300) + "  ";
            AssertEqualString(new string('a', 300), longNorm.NormalizeString(), "Transform.NormalizeString oversized");

            // Transform.StandardizeName (Arabic abd, particle pairs, mc/st, overlap, span, TryStandardizeName, oversized)
            AssertEqualString("abdul rahman", Transform.StandardizeName("abd al rahman"), "Transform.StandardizeName abd al");
            AssertEqualString("abdul rahman", "abdurrahman".StandardizeName(), "Transform.StandardizeName sun-letter");
            AssertEqualString("vander pool", "van der pool".StandardizeName(), "Transform.StandardizeName van der");
            AssertEqualString("dela cruz", "de la cruz".StandardizeName(), "Transform.StandardizeName de la");
            AssertEqualString("van dela cruz", "van de la cruz".StandardizeName(), "Transform.StandardizeName van de la");
            AssertEqualString("mcdonald", "mc donald".StandardizeName(), "Transform.StandardizeName mc");
            AssertEqualString("van william", "van william".StandardizeName(), "Transform.StandardizeName safe given");
            AssertEqualString("van dyke", "van dyke".StandardizeName(), "Transform.StandardizeName single particle");
            AssertEqualString(null, Transform.StandardizeName((string?)null), "Transform.StandardizeName null");
            AssertEqualString(string.Empty, Transform.StandardizeName(string.Empty), "Transform.StandardizeName empty");
            Span<char> stdBuf = stackalloc char[64];
            if (!Transform.TryStandardizeName("abdelaziz".AsSpan(), stdBuf, out int stdLen)
                || !stdBuf.Slice(0, stdLen).SequenceEqual("abdul aziz".AsSpan())) {
                throw new InvalidOperationException("Transform.TryStandardizeName failed.");
            }
            string longStd = "abdelrahman " + new string('a', 300);
            AssertEqualString("abdul rahman " + new string('a', 300), longStd.StandardizeName(), "Transform.StandardizeName oversized");

            Console.WriteLine("NativeAOT smoke test passed.");
            return 0;
        }

        private static void VerifyDistance(IDistance metric, string s1, string s2, double expected, double maxDist, double expectedBounded, string label) {
            AssertEqual(expected, metric.Distance(s1, s2), label);
            AssertEqual(expectedBounded, metric.Distance(s1, s2, maxDist), $"{label} bounded");
            AssertEqual(expected, metric.Distance(s1.AsSpan(), s2.AsSpan()), $"{label} span");
            AssertEqual(expectedBounded, metric.Distance(s1.AsSpan(), s2.AsSpan(), maxDist), $"{label} span bounded");
        }

        private static void VerifySimilarity(ISimilarity metric, string s1, string s2, double expected, double minSim, double expectedBounded, string label) {
            AssertEqual(expected, metric.Similarity(s1, s2), label);
            AssertEqual(expectedBounded, metric.Similarity(s1, s2, minSim), $"{label} bounded");
            AssertEqual(expected, metric.Similarity(s1.AsSpan(), s2.AsSpan()), $"{label} span");
            AssertEqual(expectedBounded, metric.Similarity(s1.AsSpan(), s2.AsSpan(), minSim), $"{label} span bounded");
        }

        private static void AssertEqual(int expected, int actual, string label) {
            if (expected != actual) {
                throw new InvalidOperationException($"{label}: expected {expected}, got {actual}.");
            }
        }

        private static void AssertEqual(double expected, double actual, string label) {
            if (Math.Abs(expected - actual) > 1e-12) {
                throw new InvalidOperationException($"{label}: expected {expected}, got {actual}.");
            }
        }

        private static void AssertEqualString(string? expected, string? actual, string label) {
            if (!string.Equals(expected, actual, StringComparison.Ordinal)) {
                throw new InvalidOperationException($"{label}: expected '{expected}', got '{actual}'.");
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
