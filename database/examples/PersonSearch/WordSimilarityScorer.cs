// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;

namespace SoftWx.Match.PersonSearch {
    /// <summary>Word metadata needed for Stage-2 word-to-word similarity scoring.</summary>
    /// <param name="Word">Standardized word.</param>
    /// <param name="Simplified">Precomputed <c>Transform.SimplifiedWord</c> key.</param>
    /// <param name="PhoneticCode">Precomputed <c>Amphone</c> code (default length 5), or <see langword="null"/> if none.</param>
    internal readonly record struct WordInfo(string Word, string Simplified, string? PhoneticCode);

    /// <summary>Reviewed <c>SimplifiedNameGroup</c> link between two simplified keys.</summary>
    /// <param name="Similarity">Effective group similarity (1-hop similarity or product of 2-hop similarities).</param>
    /// <param name="Reason">Single reason label (<c>Nickname</c>, <c>Spelling</c>, <c>Abbreviation</c>, <c>Cultural</c>, or <c>Group</c>).</param>
    internal readonly record struct GroupLinkInfo(double Similarity, string Reason);

    /// <summary>Winning adjusted similarity and method for a single query-word to candidate-word comparison.</summary>
    /// <param name="Similarity">Best adjusted similarity in [0, 1], or 0 when below <see cref="SearchParameters.MinWordMatchSimilarity"/>.</param>
    /// <param name="Method">Winning comparison method.</param>
    /// <param name="GroupReason">Reason label when <paramref name="Method"/> is <see cref="WordMatchMethod.NameGroup"/>.</param>
    internal readonly record struct WordPairScore(double Similarity, WordMatchMethod Method, string? GroupReason = null) {
        /// <summary>Sentinel score representing no qualifying match.</summary>
        public static WordPairScore None => new(0.0, WordMatchMethod.None);
    }

    /// <summary>Computes the best adjusted similarity between pairs of standardized name words across Exact, Initial,
    /// and all nine <c>SoftWx.Match</c> methods, matching <c>WordMatchVisualizer</c> method order and penalty rules
    /// with per-search memoization and lazy <c>DoubleMetaphone</c> encoding.</summary>
    internal sealed class WordSimilarityScorer {
        // Matches tools/NameTools.Core/Matching/PhoneticCodes.cs DefaultCodeLength = 6.
        private const int DoubleMetaphoneCodeLength = 6;

        private static readonly BigramDice SortedBigrams = new(sortPairs: true);

        private readonly SearchParameters parameters;
        private readonly IReadOnlyDictionary<(string QueryKey, string TargetKey), GroupLinkInfo>? groupLinks;
        private readonly Dictionary<(string QueryWord, string CandidateWord), WordPairScore> pairCache = new();
        private readonly Dictionary<string, (string Primary, string Alternate)> dmCache = new(StringComparer.Ordinal);

        /// <summary>Creates a per-search word similarity scorer using <paramref name="parameters"/> and optional
        /// pre-fetched reviewed <paramref name="groupLinks"/>.</summary>
        public WordSimilarityScorer(
            SearchParameters parameters,
            IReadOnlyDictionary<(string QueryKey, string TargetKey), GroupLinkInfo>? groupLinks) {
            this.parameters = parameters ?? throw new ArgumentNullException(nameof(parameters));
            this.groupLinks = groupLinks;
        }

        /// <summary>Returns the best adjusted similarity for (<paramref name="query"/>, <paramref name="candidate"/>),
        /// applying <see cref="SearchParameters.MinWordMatchSimilarity"/> after selecting the winning method.</summary>
        public WordPairScore Score(WordInfo query, WordInfo candidate) {
            if (query.Word.Length == 0 || candidate.Word.Length == 0) return WordPairScore.None;
            if (string.Equals(query.Word, candidate.Word, StringComparison.Ordinal)) {
                return new WordPairScore(1.0, WordMatchMethod.Exact);
            }

            var cacheKey = (query.Word, candidate.Word);
            if (pairCache.TryGetValue(cacheKey, out WordPairScore cached)) return cached;

            WordPairScore computed = ComputeNonExact(query, candidate);
            pairCache[cacheKey] = computed;
            return computed;
        }

        // Evaluates non-exact word pairs, handling single-letter initials separately to prevent false Jaro-Winkler hits.
        private WordPairScore ComputeNonExact(WordInfo query, WordInfo candidate) {
            // Single-character initials only match words sharing the same leading letter (never interior letters).
            if (query.Word.Length == 1 || candidate.Word.Length == 1) {
                if (char.IsLetter(query.Word[0]) && query.Word[0] == candidate.Word[0]) {
                    double initSim = SearchParameters.ApplyPenalty(1.0, parameters.ShortKey1Penalty);
                    if (initSim > 0.0 && initSim >= parameters.MinWordMatchSimilarity) {
                        return new WordPairScore(initSim, WordMatchMethod.Initial);
                    }
                }
                return WordPairScore.None;
            }

            double best = 0.0;
            WordMatchMethod bestMethod = WordMatchMethod.None;
            string? bestReason = null;

            void Offer(WordMatchMethod method, double sim, string? reason = null) {
                if (sim > best) {
                    best = sim;
                    bestMethod = method;
                    bestReason = reason;
                }
            }

            // 1. SimplifiedName (with short-key penalty once for the shared key).
            if (query.Simplified.Length > 0
                && string.Equals(query.Simplified, candidate.Simplified, StringComparison.Ordinal)) {
                double pen = parameters.SimplifiedNamePenalty + parameters.ShortKeyPenalty(query.Simplified.Length);
                Offer(WordMatchMethod.SimplifiedName, SearchParameters.ApplyPenalty(1.0, pen));
            }

            // 2. Reviewed SimplifiedNameGroup (short-key penalty added once for each short key the link joins).
            if (groupLinks != null
                && query.Simplified.Length > 0
                && candidate.Simplified.Length > 0
                && groupLinks.TryGetValue((query.Simplified, candidate.Simplified), out GroupLinkInfo link)) {
                double pen = parameters.NameGroupPenalty
                    + parameters.ShortKeyPenalty(query.Simplified.Length)
                    + parameters.ShortKeyPenalty(candidate.Simplified.Length);
                Offer(WordMatchMethod.NameGroup, SearchParameters.ApplyPenalty(link.Similarity, pen), link.Reason);
            }

            // Pre-check cheap Amphone match to tighten the early-exit floor, while offering it in MatchMethod order
            // so ties still go to earlier methods (matching WordMatcher.cs).
            double penAmphone = parameters.AmphonePenalty;
            double amphoneSim = (1.0 - penAmphone > 0.0
                && !string.IsNullOrEmpty(query.PhoneticCode)
                && string.Equals(query.PhoneticCode, candidate.PhoneticCode, StringComparison.Ordinal))
                ? SearchParameters.ApplyPenalty(1.0, penAmphone)
                : 0.0;

            // Start floor at 0.0 (not MinWordMatchSimilarity) so IEEE-754 floor + penalty never drops exact boundary scores.
            double floor = Math.Max(best, amphoneSim);

            // 3. Bigram (standard Sørensen-Dice).
            double penBigram = parameters.BigramPenalty;
            if (1.0 - penBigram > floor) {
                double raw = Similarity.BigramDice(query.Word, candidate.Word, Math.Min(1.0, floor + penBigram));
                if (raw > 0.0) Offer(WordMatchMethod.Bigram, SearchParameters.ApplyPenalty(raw, penBigram));
                floor = Math.Max(best, amphoneSim);
            }

            // 4. SortedBigram (letter-order-insensitive bigrams + ^first).
            double penSorted = parameters.SortedBigramPenalty;
            if (1.0 - penSorted > floor) {
                double raw = SortedBigrams.Similarity(query.Word, candidate.Word, Math.Min(1.0, floor + penSorted));
                if (raw > 0.0) Offer(WordMatchMethod.SortedBigram, SearchParameters.ApplyPenalty(raw, penSorted));
                floor = Math.Max(best, amphoneSim);
            }

            // 5. Editex.
            double penEditex = parameters.EditexPenalty;
            if (1.0 - penEditex > floor) {
                double raw = Similarity.Editex(query.Word, candidate.Word, Math.Min(1.0, floor + penEditex));
                if (raw > 0.0) Offer(WordMatchMethod.Editex, SearchParameters.ApplyPenalty(raw, penEditex));
                floor = Math.Max(best, amphoneSim);
            }

            // 6. DamerauOSA.
            double penDamerau = parameters.DamerauPenalty;
            if (1.0 - penDamerau > floor) {
                double raw = Similarity.DamerauOSA(query.Word, candidate.Word, Math.Min(1.0, floor + penDamerau));
                if (raw > 0.0) Offer(WordMatchMethod.Damerau, SearchParameters.ApplyPenalty(raw, penDamerau));
                floor = Math.Max(best, amphoneSim);
            }

            // 7. Jaro-Winkler.
            double penJaro = parameters.JaroWinklerPenalty;
            if (1.0 - penJaro > floor) {
                double raw = Similarity.JaroWinkler(query.Word, candidate.Word, Math.Min(1.0, floor + penJaro));
                if (raw > 0.0) Offer(WordMatchMethod.JaroWinkler, SearchParameters.ApplyPenalty(raw, penJaro));
            }

            // 8. Amphone (offered after Jaro-Winkler so ties break in MatchMethod order).
            Offer(WordMatchMethod.Amphone, amphoneSim);

            // 9. Double Metaphone (encoded lazily only when it can still beat best).
            double penDm = parameters.DoubleMetaphonePenalty;
            if (1.0 - penDm > best) {
                var qDm = GetDoubleMetaphone(query.Word);
                if (qDm.Primary.Length > 0 || qDm.Alternate.Length > 0) {
                    var cDm = GetDoubleMetaphone(candidate.Word);
                    if (cDm.Primary.Length > 0 || cDm.Alternate.Length > 0) {
                        double dmRaw = DoubleMetaphoneRawSimilarity(DoubleMetaphone.Match(qDm, cDm));
                        if (dmRaw > 0.0) Offer(WordMatchMethod.DoubleMetaphone, SearchParameters.ApplyPenalty(dmRaw, penDm));
                    }
                }
            }

            if (best <= 0.0 || best < parameters.MinWordMatchSimilarity) {
                return WordPairScore.None;
            }
            return new WordPairScore(best, bestMethod, bestReason);
        }

        // Lazily encodes and caches Double Metaphone primary/alternate codes for a standardized word.
        private (string Primary, string Alternate) GetDoubleMetaphone(string word) {
            if (!dmCache.TryGetValue(word, out var codes)) {
                codes = DoubleMetaphone.Encode(word, DoubleMetaphoneCodeLength);
                dmCache[word] = codes;
            }
            return codes;
        }

        // Mirrors tools/NameTools.Core/Matching/PhoneticCodes.RawSimilarity (1.0 / 0.9 / 0.8 / 0.0).
        private static double DoubleMetaphoneRawSimilarity(DoubleMetaphoneMatch level) => level switch {
            DoubleMetaphoneMatch.Strong => 1.0,
            DoubleMetaphoneMatch.Normal => 0.9,
            DoubleMetaphoneMatch.Minimal => 0.8,
            _ => 0.0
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

