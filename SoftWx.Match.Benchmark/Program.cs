// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    /// <summary>Category of string pairs used by distance and similarity benchmarks.</summary>
    public enum PairKind {
        /// <summary>Closely related or mutated string pairs.</summary>
        Similar,
        /// <summary>Unrelated string pairs.</summary>
        Dissimilar,
        /// <summary>Equal-content string pairs with distinct string instances.</summary>
        Identical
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
                sum += this.sampleNames[i].StandardizeName()!.Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 16)]
        public int SpanOverload() {
            int sum = 0;
            for (int i = 0; i < this.sampleNames.Length; i++) {
                sum += this.sampleNames[i].AsSpan().StandardizeName().Length;
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = 16)]
        public int TrySpanZeroAlloc() {
            Span<char> buffer = stackalloc char[64];
            int sum = 0;
            for (int i = 0; i < this.sampleNames.Length; i++) {
                if (Transform.TryStandardizeName(this.sampleNames[i].AsSpan(), buffer, out int written)) {
                    sum += written;
                }
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="Similarity.JaroWinkler(string?, string?)"/> across lengths and pair kinds.</summary>
    [MemoryDiagnoser]
    public class JaroWinklerBenchmarks {
        private const int PairCount = 16;
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Length of generated benchmark strings (256/257 straddles the per-thread cache / ArrayPool boundary at 512 combined chars).</summary>
        [Params(6, 25, 256, 257, 1024)]
        public int StringLength { get; set; }

        /// <summary>Whether generated string pairs are similar or dissimilar.</summary>
        [Params(PairKind.Similar, PairKind.Dissimilar)]
        public PairKind Kind { get; set; }

        /// <summary>Initializes the benchmark string pairs for the current parameters.</summary>
        [GlobalSetup]
        public void Setup() {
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

        /// <summary>Benchmarks unbounded static Jaro-Winkler similarity.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double StaticUnbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Similarity.JaroWinkler(this.left[i], this.right[i]);
            }
            return sum;
        }

        /// <summary>Benchmarks static Jaro-Winkler similarity with a 0.85 minimum threshold.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double StaticMin085() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Similarity.JaroWinkler(this.left[i], this.right[i], 0.85);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="Similarity.JaroWinkler(string?, string?)"/> on realistic person-name pairs.</summary>
    [MemoryDiagnoser]
    public class JaroWinklerNameBenchmarks {
        private const int PairCount = 16;

        internal static readonly (string Left, string Right)[] SimilarPairs = [
            ("Martha", "Marhta"), ("Dixon", "Dicksonx"), ("William", "Wiliam"), ("Jonathan", "Jonathon"),
            ("Katherine", "Catherine"), ("Alexander", "Alexandar"), ("Christopher", "Christoper"), ("Elizabeth", "Elizabth"),
            ("Michael", "Micheal"), ("Stephanie", "Stefanie"), ("Benjamin", "Benjamen"), ("Matthew", "Mathew"),
            ("Rebecca", "Rebekah"), ("Nicholas", "Nikolas"), ("Victoria", "Viktoria"), ("Samantha", "Samanatha")
        ];

        internal static readonly (string Left, string Right)[] DissimilarPairs = [
            ("Martha", "George"), ("Dixon", "Patricia"), ("William", "Zoe"), ("Jonathan", "Amy"),
            ("Katherine", "Bruce"), ("Alexander", "Megan"), ("Christopher", "Ian"), ("Elizabeth", "Omar"),
            ("Michael", "Nora"), ("Stephanie", "Paul"), ("Benjamin", "Chloe"), ("Matthew", "Diane"),
            ("Rebecca", "Frank"), ("Nicholas", "Grace"), ("Victoria", "Henry"), ("Samantha", "Derek")
        ];

        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Kind of person-name pairs to benchmark.</summary>
        [Params(PairKind.Similar, PairKind.Dissimilar, PairKind.Identical)]
        public PairKind Kind { get; set; }

        /// <summary>Initializes the person-name pairs for the selected <see cref="Kind"/>.</summary>
        [GlobalSetup]
        public void Setup() {
            this.left = new string[PairCount];
            this.right = new string[PairCount];
            for (int i = 0; i < PairCount; i++) {
                switch (this.Kind) {
                    case PairKind.Similar:
                        this.left[i] = SimilarPairs[i].Left;
                        this.right[i] = SimilarPairs[i].Right;
                        break;
                    case PairKind.Dissimilar:
                        this.left[i] = DissimilarPairs[i].Left;
                        this.right[i] = DissimilarPairs[i].Right;
                        break;
                    case PairKind.Identical:
                        this.left[i] = SimilarPairs[i].Left;
                        // Allocate a distinct string instance so character comparison runs rather than reference equality.
                        this.right[i] = new string(SimilarPairs[i].Left.ToCharArray());
                        break;
                }
            }
        }

        /// <summary>Benchmarks unbounded static Jaro-Winkler similarity on person names.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double StaticUnbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Similarity.JaroWinkler(this.left[i], this.right[i]);
            }
            return sum;
        }

        /// <summary>Benchmarks static Jaro-Winkler similarity on person names with a 0.85 minimum threshold.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double StaticMin085() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Similarity.JaroWinkler(this.left[i], this.right[i], 0.85);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="Similarity.JaroWinkler(string?, string?)"/> across 256 shuffled person-name pairs mixing in-order, transposed, and dissimilar inputs.</summary>
    [MemoryDiagnoser]
    public class JaroWinklerShuffledNameBenchmarks {
        internal const int PairCount = 256;
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Builds and shuffles 256 mixed person-name pairs.</summary>
        internal static (string[] Left, string[] Right) BuildShuffledNamePairs() {
            var pool = new string[32];
            for (int i = 0; i < 16; i++) {
                pool[i] = JaroWinklerNameBenchmarks.SimilarPairs[i].Left;
                pool[16 + i] = JaroWinklerNameBenchmarks.DissimilarPairs[i].Right;
            }

            var left = new string[PairCount];
            var right = new string[PairCount];
            var rng = new Random(42);
            for (int i = 0; i < PairCount; i++) {
                int kind = i % 3;
                string src = pool[rng.Next(pool.Length)];
                left[i] = src;
                if (kind == 0) {
                    // Similar in-order: substitute one interior/tail character so matches stay ordered.
                    char[] chars = src.ToCharArray();
                    int idx = chars.Length / 2;
                    chars[idx] = chars[idx] == 'z' ? 'a' : (char)(chars[idx] + 1);
                    right[i] = new string(chars);
                } else if (kind == 1) {
                    // Similar transposed: swap the first two characters (when distinct) and mutate the last character.
                    right[i] = Program.MutateWithTwoEdits(src, variant: 1);
                } else {
                    // Dissimilar: pick a different name from the pool.
                    right[i] = pool[(Array.IndexOf(pool, src) + 1 + rng.Next(pool.Length - 1)) % pool.Length];
                }
            }

            // Deterministic Fisher-Yates shuffle to defeat short-cycle branch prediction.
            for (int i = PairCount - 1; i > 0; i--) {
                int j = rng.Next(i + 1);
                (left[i], left[j]) = (left[j], left[i]);
                (right[i], right[j]) = (right[j], right[i]);
            }

            return (left, right);
        }

        /// <summary>Initializes the shuffled person-name pairs.</summary>
        [GlobalSetup]
        public void Setup() {
            (this.left, this.right) = BuildShuffledNamePairs();
        }

        /// <summary>Benchmarks unbounded static Jaro-Winkler similarity on 256 shuffled person-name pairs.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double StaticUnbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Similarity.JaroWinkler(this.left[i], this.right[i]);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="BigramDice"/> across lengths and pair kinds.</summary>
    [MemoryDiagnoser]
    public class BigramDiceBenchmarks {
        private const int PairCount = 16;
        private string[] left = null!;
        private string[] right = null!;
        private BigramDice dice = null!;

        /// <summary>Length of generated benchmark strings (more than 512 bigrams uses ArrayPool).</summary>
        [Params(6, 25, 256, 1024)]
        public int StringLength { get; set; }

        /// <summary>Whether the string pairs are similar or dissimilar.</summary>
        [Params(PairKind.Similar, PairKind.Dissimilar)]
        public PairKind Kind { get; set; }

        /// <summary>Whether to ignore the order of the characters in each bigram.</summary>
        [Params(false, true)]
        public bool SortPairs { get; set; }

        /// <summary>Initializes the benchmark string pairs for the current parameters.</summary>
        [GlobalSetup]
        public void Setup() {
            this.dice = new BigramDice(this.SortPairs);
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

        /// <summary>Benchmarks unbounded bigram similarity.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double Unbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += this.dice.Similarity(this.left[i], this.right[i]);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="BigramDice"/> on realistic person-name pairs.</summary>
    [MemoryDiagnoser]
    public class BigramDiceNameBenchmarks {
        private const int PairCount = 16;
        private string[] left = null!;
        private string[] right = null!;
        private BigramDice dice = null!;

        /// <summary>Kind of person-name pairs to benchmark.</summary>
        [Params(PairKind.Similar, PairKind.Dissimilar, PairKind.Identical)]
        public PairKind Kind { get; set; }

        /// <summary>Whether to ignore the order of the characters in each bigram.</summary>
        [Params(false, true)]
        public bool SortPairs { get; set; }

        /// <summary>Initializes the person-name pairs for the selected <see cref="Kind"/>.</summary>
        [GlobalSetup]
        public void Setup() {
            this.dice = new BigramDice(this.SortPairs);
            this.left = new string[PairCount];
            this.right = new string[PairCount];
            for (int i = 0; i < PairCount; i++) {
                switch (this.Kind) {
                    case PairKind.Similar:
                        this.left[i] = JaroWinklerNameBenchmarks.SimilarPairs[i].Left;
                        this.right[i] = JaroWinklerNameBenchmarks.SimilarPairs[i].Right;
                        break;
                    case PairKind.Dissimilar:
                        this.left[i] = JaroWinklerNameBenchmarks.DissimilarPairs[i].Left;
                        this.right[i] = JaroWinklerNameBenchmarks.DissimilarPairs[i].Right;
                        break;
                    case PairKind.Identical:
                        this.left[i] = JaroWinklerNameBenchmarks.SimilarPairs[i].Left;
                        // Allocate a distinct string instance so character comparison runs rather than reference equality.
                        this.right[i] = new string(JaroWinklerNameBenchmarks.SimilarPairs[i].Left.ToCharArray());
                        break;
                }
            }
        }

        /// <summary>Benchmarks unbounded bigram similarity.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double Unbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += this.dice.Similarity(this.left[i], this.right[i]);
            }
            return sum;
        }

        /// <summary>Benchmarks bigram similarity on person names with a 0.85 minimum threshold.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double Min085() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += this.dice.Similarity(this.left[i], this.right[i], 0.85);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="BigramDice"/> across 256 shuffled person-name pairs mixing in-order, transposed, and dissimilar inputs.</summary>
    [MemoryDiagnoser]
    public class BigramDiceShuffledNameBenchmarks {
        private string[] left = null!;
        private string[] right = null!;
        private BigramDice dice = null!;

        /// <summary>Whether to ignore the order of the characters in each bigram.</summary>
        [Params(false, true)]
        public bool SortPairs { get; set; }

        /// <summary>Initializes the BigramDice instance and 256 shuffled mixed person-name pairs.</summary>
        [GlobalSetup]
        public void Setup() {
            this.dice = new BigramDice(this.SortPairs);
            (this.left, this.right) = JaroWinklerShuffledNameBenchmarks.BuildShuffledNamePairs();
        }

        /// <summary>Benchmarks unbounded bigram similarity on 256 shuffled person-name pairs.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public double Unbounded() {
            double sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += this.dice.Similarity(this.left[i], this.right[i]);
            }
            return sum;
        }

        /// <summary>Benchmarks bigram similarity on 256 shuffled person-name pairs with a 0.85 minimum threshold.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public double Min085() {
            double sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += this.dice.Similarity(this.left[i], this.right[i], 0.85);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="Editex"/> on realistic person-name pairs.</summary>
    [MemoryDiagnoser]
    public class EditexNameBenchmarks {
        private const int PairCount = 16;
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Kind of person-name pairs to benchmark.</summary>
        [Params(PairKind.Similar, PairKind.Dissimilar, PairKind.Identical)]
        public PairKind Kind { get; set; }

        /// <summary>Initializes the person-name pairs for the selected <see cref="Kind"/>.</summary>
        [GlobalSetup]
        public void Setup() {
            this.left = new string[PairCount];
            this.right = new string[PairCount];
            for (int i = 0; i < PairCount; i++) {
                switch (this.Kind) {
                    case PairKind.Similar:
                        (this.left[i], this.right[i]) = JaroWinklerNameBenchmarks.SimilarPairs[i];
                        break;
                    case PairKind.Dissimilar:
                        (this.left[i], this.right[i]) = JaroWinklerNameBenchmarks.DissimilarPairs[i];
                        break;
                    case PairKind.Identical:
                        this.left[i] = JaroWinklerNameBenchmarks.SimilarPairs[i].Left;
                        // Allocate a distinct string instance so character comparison runs rather than reference equality.
                        this.right[i] = new string(JaroWinklerNameBenchmarks.SimilarPairs[i].Left.ToCharArray());
                        break;
                }
            }
        }

        /// <summary>Benchmarks unbounded Editex distance.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public int Distance() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Match.Distance.Editex(this.left[i], this.right[i]);
            }
            return sum;
        }

        /// <summary>Benchmarks unbounded Editex similarity.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double Unbounded() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Similarity.Editex(this.left[i], this.right[i]);
            }
            return sum;
        }

        /// <summary>Benchmarks Editex similarity with a 0.85 minimum threshold.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public double Min085() {
            double sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Similarity.Editex(this.left[i], this.right[i], 0.85);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="Editex"/> across 256 shuffled person-name pairs mixing in-order, transposed, and dissimilar inputs.</summary>
    [MemoryDiagnoser]
    public class EditexShuffledNameBenchmarks {
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Initializes 256 shuffled mixed person-name pairs.</summary>
        [GlobalSetup]
        public void Setup() {
            (this.left, this.right) = JaroWinklerShuffledNameBenchmarks.BuildShuffledNamePairs();
        }

        /// <summary>Benchmarks unbounded Editex similarity on 256 shuffled person-name pairs.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public double Unbounded() {
            double sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += Similarity.Editex(this.left[i], this.right[i]);
            }
            return sum;
        }

        /// <summary>Benchmarks Editex similarity on 256 shuffled person-name pairs with a 0.85 minimum threshold.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public double Min085() {
            double sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += Similarity.Editex(this.left[i], this.right[i], 0.85);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="DoubleMetaphone"/> on person names.</summary>
    [MemoryDiagnoser]
    public class DoubleMetaphoneBenchmarks {
        private const int PairCount = 16;
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Initializes 16 similar person-name pairs.</summary>
        [GlobalSetup]
        public void Setup() {
            this.left = new string[PairCount];
            this.right = new string[PairCount];
            for (int i = 0; i < PairCount; i++) {
                (this.left[i], this.right[i]) = JaroWinklerNameBenchmarks.SimilarPairs[i];
            }
        }

        /// <summary>Benchmarks encoding a name to code strings.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public int Encode() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += DoubleMetaphone.Encode(this.left[i]).Alternate.Length;
            }
            return sum;
        }

        /// <summary>Benchmarks encoding a name to character spans, without allocating.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public int EncodeSpan() {
            Span<char> primary = stackalloc char[DoubleMetaphone.DefaultMaxLength];
            Span<char> alternate = stackalloc char[DoubleMetaphone.DefaultMaxLength];
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                DoubleMetaphone.Encode(this.left[i], primary, alternate, out _, out int alternateLength);
                sum += alternateLength;
            }
            return sum;
        }

        /// <summary>Benchmarks comparing two names, which encodes both.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public int Match() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += (int)DoubleMetaphone.Match(this.left[i], this.right[i]);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="DoubleMetaphone"/> across 256 shuffled person-name pairs mixing in-order, transposed, and dissimilar inputs.</summary>
    [MemoryDiagnoser]
    public class DoubleMetaphoneShuffledNameBenchmarks {
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Initializes 256 shuffled mixed person-name pairs.</summary>
        [GlobalSetup]
        public void Setup() {
            (this.left, this.right) = JaroWinklerShuffledNameBenchmarks.BuildShuffledNamePairs();
        }

        /// <summary>Benchmarks encoding shuffled names to code strings.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public int Encode() {
            int sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += DoubleMetaphone.Encode(this.left[i]).Alternate.Length;
            }
            return sum;
        }

        /// <summary>Benchmarks encoding shuffled names to character spans, without allocating.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public int EncodeSpan() {
            Span<char> primary = stackalloc char[DoubleMetaphone.DefaultMaxLength];
            Span<char> alternate = stackalloc char[DoubleMetaphone.DefaultMaxLength];
            int sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                DoubleMetaphone.Encode(this.left[i], primary, alternate, out _, out int alternateLength);
                sum += alternateLength;
            }
            return sum;
        }

        /// <summary>Benchmarks comparing shuffled name pairs, which encodes both.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public int Match() {
            int sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += (int)DoubleMetaphone.Match(this.left[i], this.right[i]);
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="Amphone"/> on person names.</summary>
    [MemoryDiagnoser]
    public class AmphoneBenchmarks {
        private const int PairCount = 16;
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Initializes 16 similar person-name pairs.</summary>
        [GlobalSetup]
        public void Setup() {
            this.left = new string[PairCount];
            this.right = new string[PairCount];
            for (int i = 0; i < PairCount; i++) {
                (this.left[i], this.right[i]) = JaroWinklerNameBenchmarks.SimilarPairs[i];
            }
        }

        /// <summary>Benchmarks encoding a name to a code string.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public int Encode() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Amphone.Encode(this.left[i]).Length;
            }
            return sum;
        }

        /// <summary>Benchmarks encoding a name to a character span, without allocating.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public int EncodeSpan() {
            Span<char> code = stackalloc char[Amphone.DefaultMaxLength];
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Amphone.Encode(this.left[i], code);
            }
            return sum;
        }

        /// <summary>Benchmarks comparing two names, which encodes both.</summary>
        [Benchmark(OperationsPerInvoke = PairCount)]
        public int Match() {
            int sum = 0;
            for (int i = 0; i < PairCount; i++) {
                sum += Amphone.Match(this.left[i], this.right[i]) ? 1 : 0;
            }
            return sum;
        }
    }

    /// <summary>Benchmarks <see cref="Amphone"/> across 256 shuffled person-name pairs mixing in-order, transposed, and dissimilar inputs.</summary>
    [MemoryDiagnoser]
    public class AmphoneShuffledNameBenchmarks {
        private string[] left = null!;
        private string[] right = null!;

        /// <summary>Initializes 256 shuffled mixed person-name pairs.</summary>
        [GlobalSetup]
        public void Setup() {
            (this.left, this.right) = JaroWinklerShuffledNameBenchmarks.BuildShuffledNamePairs();
        }

        /// <summary>Benchmarks encoding shuffled names to code strings.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public int Encode() {
            int sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += Amphone.Encode(this.left[i]).Length;
            }
            return sum;
        }

        /// <summary>Benchmarks encoding shuffled names to a character span, without allocating.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public int EncodeSpan() {
            Span<char> code = stackalloc char[Amphone.DefaultMaxLength];
            int sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += Amphone.Encode(this.left[i], code);
            }
            return sum;
        }

        /// <summary>Benchmarks comparing shuffled name pairs, which encodes both.</summary>
        [Benchmark(OperationsPerInvoke = JaroWinklerShuffledNameBenchmarks.PairCount)]
        public int Match() {
            int sum = 0;
            for (int i = 0; i < JaroWinklerShuffledNameBenchmarks.PairCount; i++) {
                sum += Amphone.Match(this.left[i], this.right[i]) ? 1 : 0;
            }
            return sum;
        }
    }

    /// <summary>Compares <see cref="Amphone"/> with <see cref="DoubleMetaphone"/> on thousands of different names
    /// from the unit tests' sample. The other phonetic benchmarks repeat a few names, which the processor's branch
    /// predictor learns, so they show shorter times than varied names take.</summary>
    [MemoryDiagnoser]
    public class PhoneticNameListBenchmarks {
        private const int NameCount = 4096;
        private string[] names = null!;

        /// <summary>Picks the names, in a random order that is the same each run.</summary>
        [GlobalSetup]
        public void Setup() {
            string folder = FindNameDataFolder();
            string[] files = ["givennames.txt", "familynames.txt"];
            string[] all = files
                .SelectMany(file => File.ReadLines(Path.Combine(folder, file)))
                .SelectMany(line => Transform.NormalizeString(line.Split('\t')[0]).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Distinct()
                .ToArray();
            new Random(42).Shuffle(all);
            this.names = all[..NameCount];
        }

        /// <summary>Benchmarks encoding names with Double Metaphone (primary and alternate codes).</summary>
        [Benchmark(Baseline = true, OperationsPerInvoke = NameCount)]
        public int DoubleMetaphoneEncodeSpan() {
            Span<char> primary = stackalloc char[DoubleMetaphone.DefaultMaxLength];
            Span<char> alternate = stackalloc char[DoubleMetaphone.DefaultMaxLength];
            int sum = 0;
            foreach (string name in this.names) {
                DoubleMetaphone.Encode(name, primary, alternate, out _, out int alternateLength);
                sum += alternateLength;
            }
            return sum;
        }

        /// <summary>Benchmarks encoding names with Amphone.</summary>
        [Benchmark(OperationsPerInvoke = NameCount)]
        public int AmphoneEncodeSpan() {
            Span<char> code = stackalloc char[Amphone.DefaultMaxLength];
            int sum = 0;
            foreach (string name in this.names) {
                sum += Amphone.Encode(name, code);
            }
            return sum;
        }

        // The unit tests' sample names. BenchmarkDotNet runs from a folder of its own below this project's.
        private static string FindNameDataFolder() {
            for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder != null; folder = folder.Parent) {
                string path = Path.Combine(folder.FullName, "SoftWx.Match.Test", "NameData");
                if (Directory.Exists(path)) return path;
            }
            throw new DirectoryNotFoundException("SoftWx.Match.Test/NameData was not found above " + AppContext.BaseDirectory);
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
