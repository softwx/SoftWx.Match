// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match {
    /// <summary>A way two name words can match. The order is the order the apps list them in, and the
    /// order that breaks a tie between two methods with the same similarity after penalties.</summary>
    public enum MatchMethod {
        /// <summary>The words have the same <see cref="Transform.SimplifiedWord(string)"/> key.</summary>
        SimplifiedName,
        /// <summary>The words' keys are linked by a name group.</summary>
        NameGroup,
        /// <summary>Bigram (Sørensen-Dice) similarity.</summary>
        Bigram,
        /// <summary>Bigram similarity with each pair's letters sorted (so <c>th</c> matches <c>ht</c>) and the
        /// first letter counted as a bigram of its own.</summary>
        SortedBigram,
        /// <summary>Editex (Zobel and Dart) phonetic edit distance: an edit distance in which letters that can
        /// sound alike cost less to swap, and doubled letters are free.</summary>
        Editex,
        /// <summary>Damerau-Levenshtein (optimal string alignment) similarity.</summary>
        Damerau,
        /// <summary>Jaro-Winkler similarity (matching letters, transpositions and a common-prefix boost).</summary>
        JaroWinkler,
        /// <summary>The words' Amphone phonetic codes match: 1.0 if the codes are equal.</summary>
        Amphone,
        /// <summary>The words' Double Metaphone phonetic codes match: 1.0 if the primary codes are equal, 0.9 if
        /// one word's primary equals the other's alternate, 0.8 if only the alternates are equal.</summary>
        DoubleMetaphone,
    }

    /// <summary>Display names for <see cref="MatchMethod"/>.</summary>
    public static class MatchMethodNames {
        /// <summary>Gets a method's name as the apps show it, such as <c>Name group</c>.</summary>
        /// <param name="method">The method.</param>
        /// <returns>The name.</returns>
        public static string DisplayName(this MatchMethod method) => method switch {
            MatchMethod.SimplifiedName => "Simplified name",
            MatchMethod.NameGroup => "Name group",
            MatchMethod.Amphone => "Amphone",
            MatchMethod.DoubleMetaphone => "Double Metaphone",
            MatchMethod.Damerau => "Damerau",
            MatchMethod.Editex => "Editex",
            MatchMethod.Bigram => "Bigram",
            MatchMethod.SortedBigram => "Sorted bigram",
            MatchMethod.JaroWinkler => "Jaro-Winkler",
            _ => method.ToString(),
        };

        /// <summary>Gets a method's name as the apps show it, including the group reason (such as
        /// <c>Group-Nickname</c>) when <paramref name="method"/> is <see cref="MatchMethod.NameGroup"/> and
        /// <paramref name="groupReason"/> is present.</summary>
        /// <param name="method">The method.</param>
        /// <param name="groupReason">The group link's reason, if a single reason describes it.</param>
        /// <returns>The name.</returns>
        public static string DisplayName(this MatchMethod method, GroupingReason? groupReason) =>
            method == MatchMethod.NameGroup && groupReason is { } reason ? $"Group-{reason}" : method.DisplayName();
    }
}
