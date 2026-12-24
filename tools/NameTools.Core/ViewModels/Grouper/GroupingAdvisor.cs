// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>The Grouper's advice about which name should head a group: warnings about a new pair, and
    /// comparisons of the names' populations (how many people have them).</summary>
    /// <param name="counts">The word counts (possibly <see cref="WordCounts.Empty"/>).</param>
    /// <param name="groupings">The open groupings, or <see langword="null"/> if none is open.</param>
    public sealed class GroupingAdvisor(WordCounts counts, Groupings? groupings) {
        /// <summary>Checks a pair of keys that are not grouped yet: why they cannot be grouped, or warnings
        /// about grouping them.</summary>
        /// <param name="mainKey">The primary name's key, or empty.</param>
        /// <param name="memberKey">The name to group's key, or empty.</param>
        /// <param name="reason">The reason chosen.</param>
        /// <returns>The status to show, <see cref="StatusMessage.None"/> if there is nothing to say.</returns>
        public StatusMessage CheckNewPair(string mainKey, string memberKey, GroupingReason reason) {
            if (mainKey.Length > 0 && mainKey == memberKey) {
                return new StatusMessage("The main and simplified keys are the same (cannot add).", StatusKind.Error);
            }
            var warnings = new List<string>();
            bool memberHeads = memberKey.Length > 0 && groupings?.IsMain(memberKey) == true;
            // A Spelling grouping whose member's canonical word is more popular than the main key's.
            var (mainWord, memberWord) = (counts.GetCanonicalWord(mainKey), counts.GetCanonicalWord(memberKey));
            bool morePopular = reason == GroupingReason.Spelling && mainKey.Length > 0 && memberWord != null
                && memberWord.Popularity > (mainWord?.Popularity ?? 0);
            string mainName = mainWord?.Word ?? mainKey;
            if (mainKey.Length > 0 && groupings?.Find(memberKey, mainKey) is { } reverse) {
                // The pair is already grouped the other way: say that rather than suggest it.
                warnings.Add($"Warning: {memberKey} → {mainKey} ({reverse.Reason}, {GroupingRow.FormatSimilarity(reverse.Similarity)}) "
                    + "already exists: this pair the other way round (allowed).");
            } else if (memberHeads && morePopular) {
                warnings.Add($"Warning: '{memberKey}' already heads a group and {memberWord!.Word} is more popular "
                    + $"({Population(memberWord)} vs {Population(mainWord)} for {mainName}). "
                    + $"Consider grouping {mainName} to {memberWord.Word} instead (allowed).");
            } else if (memberHeads) {
                warnings.Add($"Warning: '{memberKey}' already heads a group (allowed).");
            } else if (morePopular) {
                warnings.Add($"Warning: {memberWord!.Word} ({Population(memberWord)}) is more popular than {mainName} "
                    + $"({Population(mainWord)}). Consider making {memberWord.Word} the primary (allowed).");
            }
            if (mainKey.Length > 0 && groupings?.IsMember(mainKey) == true) {
                warnings.Add($"Warning: '{mainKey}' is already a member of another group. Prefer grouping to the canonical key (allowed).");
            }
            return warnings.Count == 0 ? StatusMessage.None
                : new StatusMessage(string.Join(Environment.NewLine, warnings), StatusKind.Warning);
        }

        /// <summary>The question to ask before <see cref="Groupings.SwitchMain"/>, with the populations when the new
        /// head's canonical word is not the group's most popular.</summary>
        /// <param name="oldMain">The key that heads the group now.</param>
        /// <param name="newMain">The member key that would head it.</param>
        /// <returns>The question.</returns>
        public string SwitchQuestion(string oldMain, string newMain) {
            if (groupings == null) throw new InvalidOperationException("No groupings file is open.");
            int others = groupings.WithMain(oldMain).Count() - 1;
            string text = $"Make {newMain} the primary of the group instead of {oldMain}?\n\n{oldMain} will be grouped to {newMain} (Spelling)"
                + (others == 0 ? "." : $", and {others} other mapping{(others == 1 ? "" : "s")} will move from {oldMain} to {newMain}.");
            if (!counts.IsLoaded) return text;
            // The group's names after the switch: the old head and its Spelling members.
            var candidates = new[] { oldMain }.Concat(groupings.SpellingMembers(oldMain));
            var leader = candidates.Select(k => (Key: k, Word: counts.GetCanonicalWord(k)))
                .Where(c => c.Word != null).OrderByDescending(c => c.Word!.Popularity).FirstOrDefault();
            var target = counts.GetCanonicalWord(newMain);
            if (leader.Word == null || leader.Key == newMain || leader.Word.Popularity <= (target?.Popularity ?? 0)) return text;
            return text + "\n\nThis makes a lower-population name the primary:\n"
                + $"    {target?.Word ?? newMain} ({newMain}): {Population(target)}, the new primary\n"
                + $"    {leader.Word.Word} ({leader.Key}): {Population(leader.Word)}, the highest in the group";
        }

        /// <summary>The note shown when a Spelling member of a key's group has a more popular canonical word than
        /// the key does. Clicking it puts that word in the Name to Group box.</summary>
        /// <param name="key">The key that heads the group.</param>
        /// <returns>The note, or <see langword="null"/> if there is no such member or no word counts are loaded.</returns>
        public ListLine? PopulationNote(string key) {
            if (!counts.IsLoaded || groupings == null) return null;
            var primary = counts.GetCanonicalWord(key);
            var leader = groupings.SpellingMembers(key).Select(counts.GetCanonicalWord).Where(w => w != null).MaxBy(w => w!.Popularity);
            if (leader == null || leader.Popularity <= (primary?.Popularity ?? 0)) return null;
            return new ListLine("", leader.Word, $" has the highest population in the group: {Population(leader)}, vs "
                + $"{Population(primary)} for {primary?.Word ?? key}.", TextEmphasis.Bold, new NamePick(null, leader.Word));
        }

        private static string Population(NameWord? word) =>
            word == null ? "no count" : word.Popularity.ToString("N0", CultureInfo.CurrentCulture);
    }
}
