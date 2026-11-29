// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;

namespace SoftWx.Match.Benchmark {
    public static class Program {
        public static void Main(string[] args) {
            BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
        }

        internal static List<string> RandomStrings(int minLen, int maxLen, int count, byte alphabetSize, int seed = 1) {
            const string alphabet = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            if (alphabetSize > alphabet.Length) alphabetSize = (byte)alphabet.Length;
            var r = new Random(seed);
            var builder = new StringBuilder(maxLen);
            var list = new List<string>(count);
            while (list.Count < count) {
                builder.Clear();
                int len = r.Next(minLen, maxLen + 1);
                while (builder.Length < len) {
                    builder.Append(alphabet[r.Next(alphabetSize)]);
                }
                list.Add(builder.ToString());
            }
            return list;
        }

        /// <summary>Creates a string within edit distance 2 of the input (2 edits: one near start, one near end)
        /// so common prefix/suffix stripping does not trivially collapse the comparison.</summary>
        internal static string MutateWithTwoEdits(string source, int variant) {
            char[] chars = source.ToCharArray();
            int len = chars.Length;
            // First edit near the start (substitution or adjacent transposition)
            if ((variant & 1) == 0 || len < 4) {
                chars[0] = (chars[0] == 'z') ? 'a' : (char)(chars[0] + 1);
            } else {
                // Swap positions 0 and 1 (if identical, substitute position 0)
                if (chars[0] != chars[1]) {
                    (chars[0], chars[1]) = (chars[1], chars[0]);
                } else {
                    chars[0] = (chars[0] == 'z') ? 'a' : (char)(chars[0] + 1);
                }
            }
            // Second edit near the end (substitution)
            int endIdx = len - 1;
            chars[endIdx] = (chars[endIdx] == 'z') ? 'a' : (char)(chars[endIdx] + 1);
            return new string(chars);
        }
    }

    public enum PairKind {
        Similar,
        Dissimilar
    }

    [MemoryDiagnoser]
    public abstract class DistanceBenchmarksBase {
        protected const int PairCount = 16;
        private protected string[] left = null!;
        private protected string[] right = null!;

        [Params(6, 25, 1024)]
        public int StringLength { get; set; }

        [Params(PairKind.Similar, PairKind.Dissimilar)]
        public PairKind Kind { get; set; }

        [GlobalSetup]
        public virtual void Setup() {
            var baseStrings = Program.RandomStrings(this.StringLength, this.StringLength, PairCount * 2, 24, seed: 1);
            this.left = new string[PairCount];
            this.right = new string[PairCount];
            for (int i = 0; i < PairCount; i++) {
                this.left[i] = baseStrings[i];
                this.right[i] = this.Kind == PairKind.Similar
                    ? Program.MutateWithTwoEdits(baseStrings[i], i)
                    : baseStrings[PairCount + i];
            }
        }
    }

    public class LevenshteinDistanceBenchmarks : DistanceBenchmarksBase {
        private Levenshtein levenshtein = null!;

        public override void Setup() {
            base.Setup();
            this.levenshtein = new Levenshtein(this.StringLength);
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public double InstanceUnbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += this.levenshtein.Distance(this.left[i], this.right[i]);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public int StaticUnbounded() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Distance.Levenshtein(this.left[i], this.right[i]);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public double InstanceMax2() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += this.levenshtein.Distance(this.left[i], this.right[i], 2);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public int StaticMax2() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Distance.Levenshtein(this.left[i], this.right[i], 2);
            }
            return sum;
        }
    }

    public class DamerauOSADistanceBenchmarks : DistanceBenchmarksBase {
        private DamerauOSA damerau = null!;

        public override void Setup() {
            base.Setup();
            this.damerau = new DamerauOSA(this.StringLength);
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public double InstanceUnbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += this.damerau.Distance(this.left[i], this.right[i]);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public int StaticUnbounded() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Distance.DamerauOSA(this.left[i], this.right[i]);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public double InstanceMax2() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += this.damerau.Distance(this.left[i], this.right[i], 2);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = PairCount)]
        public int StaticMax2() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Distance.DamerauOSA(this.left[i], this.right[i], 2);
            }
            return sum;
        }
    }

    [MemoryDiagnoser]
    public class SimplifiedWordBenchmarks {
        private readonly string[] sampleWords = [
            "jacqueline", "ashleigh", "christopher", "schneider",
            "mackenzie", "alexander", "mohammed", "nielsen",
            "chappell", "callahan", "stephanie", "brittany",
            "catherine", "jonathan", "schultz", "sara"
        ];

        [Benchmark(OperationsPerInvoke = 16)]
        public int StringOverload() {
            int sum = 0;
            for (int i = 0; i < this.sampleWords.Length; i++) {
                sum += this.sampleWords[i].SimplifiedWord()!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 16)]
        public int SpanOverload() {
            int sum = 0;
            for (int i = 0; i < this.sampleWords.Length; i++) {
                sum += this.sampleWords[i].AsSpan().SimplifiedWord().Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 16)]
        public int TrySpanZeroAlloc() {
            Span<char> buffer = stackalloc char[64];
            int sum = 0;
            for (int i = 0; i < this.sampleWords.Length; i++) {
                if (Transform.TrySimplifiedWord(this.sampleWords[i].AsSpan(), buffer, out int written)) {
                    sum += written;
                }
            }
            return sum;
        }
    }

    [MemoryDiagnoser]
    public class NormalizeStringBenchmarks {
        private readonly string[] asciiInputs = [
            "  John O'Brien  ", "123 Oak St., Apt #4B", "Jean-Luc Picard", "St. John, Jr.",
            "Smith;Jones|Brown", "Robert \"Bob\" Miller", "N. Main St.", "Mary-Anne Watson"
        ];

        private readonly string[] digitInputs = [
            "123 Oak St., Apt #4B", "J0hn 5mith", "R0bert M1ller", "P.O. Box 4567",
            "Suite 89B, Bldg 2", "42nd Street", "3rd Floor, Rm 201", "Order #7890-A6"
        ];

        private readonly string[] unicodeInputs = [
            "  José O’Brien-Muñoz  ", "Müller Schröder", "Weiß Strauß", "Łukasz Paweł",
            "Søren Kierkegaard", "René François", "Đorđe Đặng", "Þór Guðmundsson"
        ];

        [Benchmark(OperationsPerInvoke = 8)]
        public int AsciiString() {
            int sum = 0;
            for (int i = 0; i < this.asciiInputs.Length; i++) {
                sum += this.asciiInputs[i].NormalizeString()!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int AsciiSpan() {
            int sum = 0;
            for (int i = 0; i < this.asciiInputs.Length; i++) {
                sum += this.asciiInputs[i].AsSpan().NormalizeString().Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int AsciiTrySpanZeroAlloc() {
            Span<char> buffer = stackalloc char[64];
            int sum = 0;
            for (int i = 0; i < this.asciiInputs.Length; i++) {
                if (Transform.TryNormalizeString(this.asciiInputs[i].AsSpan(), buffer, out int written)) {
                    sum += written;
                }
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int DigitsKeep() {
            int sum = 0;
            for (int i = 0; i < this.digitInputs.Length; i++) {
                sum += this.digitInputs[i].NormalizeString(digitHandling: DigitHandling.Keep)!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int DigitsRemove() {
            int sum = 0;
            for (int i = 0; i < this.digitInputs.Length; i++) {
                sum += this.digitInputs[i].NormalizeString(digitHandling: DigitHandling.Remove)!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int DigitsCommonTypos() {
            int sum = 0;
            for (int i = 0; i < this.digitInputs.Length; i++) {
                sum += this.digitInputs[i].NormalizeString(digitHandling: DigitHandling.CommonTypos)!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int DigitsAllToLetters() {
            int sum = 0;
            for (int i = 0; i < this.digitInputs.Length; i++) {
                sum += this.digitInputs[i].NormalizeString(digitHandling: DigitHandling.AllToLetters)!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int UnicodeString() {
            int sum = 0;
            for (int i = 0; i < this.unicodeInputs.Length; i++) {
                sum += this.unicodeInputs[i].NormalizeString()!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int UnicodeSpan() {
            int sum = 0;
            for (int i = 0; i < this.unicodeInputs.Length; i++) {
                sum += this.unicodeInputs[i].AsSpan().NormalizeString().Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 8)]
        public int UnicodeTrySpan() {
            Span<char> buffer = stackalloc char[128];
            int sum = 0;
            for (int i = 0; i < this.unicodeInputs.Length; i++) {
                if (Transform.TryNormalizeString(this.unicodeInputs[i].AsSpan(), buffer, out int written)) {
                    sum += written;
                }
            }
            return sum;
        }
    }

    [MemoryDiagnoser]
    public class StandardizeNameBenchmarks {
        private readonly string[] sampleNames = [
            "abd al rahman", "abdelaziz", "abdurrahman", "abdullah",
            "van der pool", "de la cruz", "van dyke", "mc donald",
            "john smith", "maria garcia", "delaney", "abdikadir",
            "de los reyes", "van den berg", "st john", "abdesslam"
        ];

        [Benchmark(OperationsPerInvoke = 16)]
        public int StringOverload() {
            int sum = 0;
            for (int i = 0; i < this.sampleNames.Length; i++) {
                sum += this.sampleNames[i].StandardizeName(isFamilyName: true)!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 16)]
        public int SpanOverload() {
            int sum = 0;
            for (int i = 0; i < this.sampleNames.Length; i++) {
                sum += this.sampleNames[i].AsSpan().StandardizeName(isFamilyName: true).Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 16)]
        public int TrySpanZeroAlloc() {
            Span<char> buffer = stackalloc char[64];
            int sum = 0;
            for (int i = 0; i < this.sampleNames.Length; i++) {
                if (Transform.TryStandardizeName(this.sampleNames[i].AsSpan(), buffer, out int written, isFamilyName: true)) {
                    sum += written;
                }
            }
            return sum;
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
