// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    // One word of a name being scored, with its field, 1-based position, and the weight it counts with
    // (InitialWeight for single letters, else the stored weight). IsVirtualFused marks two adjacent words joined
    // into one to match a fused word on the other side.
    internal readonly record struct ScoredToken(
        NameType NameType,
        int Position,
        double EffectiveWeight,
        NameWord Info,
        bool IsVirtualFused = false) {
        public string Word => Info.Word;
        public string Simplified => Info.Simplified;
        public double DbWeight => Info.Weight;
        // False for initials and low-weight particles.
        public bool IsFullName => Word.Length > 1 && DbWeight >= SearchConstants.FullWordWeight;
        // Low-weight particles (e.g. de, van, jr) are never penalized; full words and initials are.
        public bool IsPenalizedWhenUnmatched => Word.Length == 1 || DbWeight >= SearchConstants.FullWordWeight;
    }
}
