// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    // One word of a name being scored, with its field, 1-based position, and the weight it counts with
    // (InitialWeight for single letters, else the stored weight). JoinedFrom has the two words it was made from, if two
    // adjacent words were joined into one to match a fused word on the other side.
    internal readonly record struct ScoredToken(
        NameType NameType,
        int Position,
        double EffectiveWeight,
        NameWord Info,
        JoinedPair? JoinedFrom = null) {
        public string Word => Info.Word;
        public string Simplified => Info.Simplified;
        public double DbWeight => Info.Weight;
        public bool IsVirtualFused => JoinedFrom != null;
        // False for initials, low-weight particles, and generation suffixes. Suffixes are checked by name because a database
        // made without a low weight for one stores it as a full word.
        public bool IsFullName => Word.Length > 1
            && DbWeight >= SearchConstants.FullWordWeight
            && !WordMatchingRules.IsGenerationSuffix(Word);
        // Low-weight particles (e.g. de, van) and generation suffixes are never penalized; full words and initials are.
        public bool IsPenalizedWhenUnmatched => Word.Length == 1 || IsFullName;
    }

    // Two adjacent words of a name that were joined into one.
    internal sealed record JoinedPair(NameWord Left, NameWord Right);
}
