// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoftWx.Match {
    /// <summary>An open groupings file: its rows, queries over them, and edits that are saved at once.</summary>
    /// <remarks>Every edit is written to the file immediately (see <see cref="GroupingsFile.Write"/>). If
    /// the write fails, the edit is undone in memory and the exception is rethrown, so the rows always
    /// match the file.</remarks>
    public sealed class Groupings {
        private readonly List<GroupingRow> _rows;

        private Groupings(string path, List<GroupingRow> rows) {
            FilePath = path;
            _rows = rows;
        }

        /// <summary>The file the rows were read from and are saved to.</summary>
        public string FilePath { get; }

        /// <summary>The rows, in file order.</summary>
        public IReadOnlyList<GroupingRow> Rows => _rows;

        /// <summary>Opens an existing groupings file.</summary>
        /// <param name="path">The file to open.</param>
        /// <returns>The open groupings.</returns>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="GroupingsFileException">A required column is missing or a row is invalid.</exception>
        public static Groupings Open(string path) => new(path, GroupingsFile.Read(path));

        /// <summary>Creates a groupings file with only a header row, replacing any existing file
        /// (which is first copied to <c>&lt;file&gt;.bak</c>).</summary>
        /// <param name="path">The file to create.</param>
        /// <returns>The open, empty groupings.</returns>
        public static Groupings Create(string path) {
            GroupingsFile.Write(path, []);
            return new Groupings(path, []);
        }

        /// <summary>Gets the rows whose main key is <paramref name="key"/>, in file order.</summary>
        /// <param name="key">The main key.</param>
        /// <returns>The matching rows.</returns>
        public IEnumerable<GroupingRow> WithMain(string key) =>
            _rows.Where(r => string.Equals(r.Main, key, StringComparison.Ordinal));

        /// <summary>Gets the rows whose member key is <paramref name="key"/>, in file order.</summary>
        /// <param name="key">The member key.</param>
        /// <returns>The matching rows.</returns>
        public IEnumerable<GroupingRow> WithMember(string key) =>
            _rows.Where(r => string.Equals(r.Simplified, key, StringComparison.Ordinal));

        /// <summary>Whether <paramref name="key"/> heads a group (is the main key of any row).</summary>
        /// <param name="key">The key.</param>
        /// <returns><see langword="true"/> if any row has this main key.</returns>
        public bool IsMain(string key) => WithMain(key).Any();

        /// <summary>Whether <paramref name="key"/> is a member of a group.</summary>
        /// <param name="key">The key.</param>
        /// <returns><see langword="true"/> if any row has this member key.</returns>
        public bool IsMember(string key) => WithMember(key).Any();

        /// <summary>Whether a row already groups <paramref name="simplified"/> to <paramref name="main"/>.</summary>
        /// <param name="main">The main key.</param>
        /// <param name="simplified">The member key.</param>
        /// <returns><see langword="true"/> if the row exists.</returns>
        public bool Exists(string main, string simplified) => _rows.Exists(r => r.HasKeys(main, simplified));

        /// <summary>Finds the row that groups <paramref name="simplified"/> to <paramref name="main"/>.</summary>
        /// <param name="main">The main key.</param>
        /// <param name="simplified">The member key.</param>
        /// <returns>The row, or <see langword="null"/> if there is none.</returns>
        public GroupingRow? Find(string main, string simplified) => _rows.Find(r => r.HasKeys(main, simplified));

        /// <summary>Adds a row after the last row with the same main key (or at the end) and saves.</summary>
        /// <param name="row">The row to add.</param>
        /// <exception cref="ArgumentException">The row is invalid or already exists.</exception>
        public void Add(GroupingRow row) {
            Validate(row);
            if (Exists(row.Main, row.Simplified)) {
                throw new ArgumentException($"{row.Simplified} is already grouped to {row.Main}.", nameof(row));
            }
            int index = InsertIndexFor(row.Main);
            _rows.Insert(index, row);
            SaveOrUndo(() => _rows.RemoveAt(index));
        }

        /// <summary>Replaces the row that has the same keys as <paramref name="row"/> and saves.</summary>
        /// <param name="row">The changed row. Its keys must not change.</param>
        /// <exception cref="ArgumentException">The row is invalid or is not in the file.</exception>
        public void Update(GroupingRow row) {
            Validate(row);
            int index = IndexOf(row);
            var previous = _rows[index];
            _rows[index] = row;
            SaveOrUndo(() => _rows[index] = previous);
        }

        /// <summary>Deletes the row that has the same keys as <paramref name="row"/> and saves.</summary>
        /// <param name="row">The row to delete.</param>
        /// <exception cref="ArgumentException">The row is not in the file.</exception>
        public void Delete(GroupingRow row) {
            int index = IndexOf(row);
            var previous = _rows[index];
            _rows.RemoveAt(index);
            SaveOrUndo(() => _rows.Insert(index, previous));
        }

        /// <summary>Gets the members that stop <see cref="SwitchMain"/>: members of <paramref name="oldMain"/>'s
        /// group that <paramref name="newMain"/> already heads, plus <paramref name="oldMain"/> itself if
        /// <paramref name="newMain"/> already heads it.</summary>
        /// <param name="oldMain">The key that heads the group now.</param>
        /// <param name="newMain">The member key that would head it.</param>
        /// <returns>The clashing member keys, in file order; empty if the switch can be made.</returns>
        public IReadOnlyList<string> SwitchClashes(string oldMain, string newMain) =>
            [.. WithMain(oldMain).Select(r => r.Simplified)
                .Where(member => member != newMain && Exists(newMain, member))
                .Concat(Exists(newMain, oldMain) ? [oldMain] : [])];

        /// <summary>Makes a member the head of its group, then saves once. The row linking the two is
        /// reversed (its examples swapped, keeping its similarity, reason and note) and stamped
        /// <paramref name="reviewed"/>. Every other row headed by <paramref name="oldMain"/> moves to
        /// <paramref name="newMain"/>, keeping its similarity, reason, note and review date. Rows that have
        /// either key as a member of another group are not changed.</summary>
        /// <param name="oldMain">The key that heads the group now.</param>
        /// <param name="newMain">The member key that will head it.</param>
        /// <param name="reviewed">The review date for the reversed row.</param>
        /// <returns>How many rows changed.</returns>
        /// <exception cref="ArgumentException">No row groups <paramref name="newMain"/> to
        /// <paramref name="oldMain"/>, or <see cref="SwitchClashes"/> finds a clash.</exception>
        public int SwitchMain(string oldMain, string newMain, DateOnly reviewed) {
            var link = Find(oldMain, newMain)
                ?? throw new ArgumentException($"No row groups {newMain} to {oldMain}.", nameof(newMain));
            var clashes = SwitchClashes(oldMain, newMain);
            if (clashes.Count > 0) {
                throw new ArgumentException($"{newMain} already heads a group with {string.Join(", ", clashes)}.", nameof(newMain));
            }
            string newExample = WithMain(newMain).Select(r => r.MainExample).FirstOrDefault(e => e.Length > 0) ?? link.Example;
            var snapshot = _rows.ToList();
            int changed = 0;
            for (int i = 0; i < _rows.Count; i++) {
                var row = _rows[i];
                if (!string.Equals(row.Main, oldMain, StringComparison.Ordinal)) continue;
                _rows[i] = ReferenceEquals(row, link)
                    ? row with { Main = newMain, Simplified = oldMain, MainExample = newExample, Example = link.MainExample, Reviewed = reviewed }
                    : row with { Main = newMain, MainExample = newExample };
                changed++;
            }
            SaveOrUndo(() => Restore(snapshot));
            return changed;
        }

        /// <summary>Sorts rows that may be added to this file (such as those in a new-mappings file) into
        /// new rows, rows that are already here unchanged, and rows that would change an existing row.
        /// The review dates of <paramref name="incoming"/> are ignored.</summary>
        /// <param name="incoming">The rows to add, with no two for the same keys.</param>
        /// <returns>The plan.</returns>
        public IngestPlan PlanIngest(IEnumerable<GroupingRow> incoming) {
            var added = new List<GroupingRow>();
            var unchanged = new List<GroupingRow>();
            var conflicts = new List<IngestConflict>();
            foreach (var row in incoming.Select(r => r with { Reviewed = null })) {
                var existing = Find(row.Main, row.Simplified);
                if (existing == null) added.Add(row);
                else if (existing.SameContent(row)) unchanged.Add(row);
                else conflicts.Add(new IngestConflict(existing, row));
            }
            return new IngestPlan(added, unchanged, conflicts);
        }

        /// <summary>Adds new rows (each after the last row with the same main key, or at the end) and
        /// replaces existing rows, then saves once. Nothing is saved if there is nothing to do.</summary>
        /// <param name="added">Rows whose keys are not in the file yet.</param>
        /// <param name="replacements">Rows that replace the rows with the same keys.</param>
        /// <exception cref="ArgumentException">A row is invalid, an added row already exists, or a
        /// replaced row does not.</exception>
        public void Merge(IReadOnlyCollection<GroupingRow> added, IReadOnlyCollection<GroupingRow> replacements) {
            if (added.Count == 0 && replacements.Count == 0) return;
            foreach (var row in added.Concat(replacements)) Validate(row);
            foreach (var row in added) {
                if (Exists(row.Main, row.Simplified)) {
                    throw new ArgumentException($"{row.Simplified} is already grouped to {row.Main}.", nameof(added));
                }
            }
            var seenAdded = new HashSet<(string, string)>(added.Count);
            foreach (var row in added) {
                if (!seenAdded.Add((row.Main, row.Simplified))) {
                    throw new ArgumentException($"{row.Simplified} → {row.Main} is listed twice.", nameof(added));
                }
            }
            var indexes = replacements.Select(IndexOf).ToList();
            var snapshot = _rows.ToList();
            int i = 0;
            foreach (var row in replacements) _rows[indexes[i++]] = row;
            foreach (var row in added) _rows.Insert(InsertIndexFor(row.Main), row);
            SaveOrUndo(() => Restore(snapshot));
        }

        // Returns the index after the last row for main, or the end of the list if none exist yet.
        private int InsertIndexFor(string main) {
            int index = _rows.FindLastIndex(r => string.Equals(r.Main, main, StringComparison.Ordinal)) + 1;
            return index == 0 ? _rows.Count : index;
        }

        // Restores _rows from a pre-edit snapshot when a multi-row save fails.
        private void Restore(List<GroupingRow> snapshot) {
            _rows.Clear();
            _rows.AddRange(snapshot);
        }

        // Finds the row with the same keys; throws if there is none.
        private int IndexOf(GroupingRow row) {
            int index = _rows.FindIndex(r => r.HasKeys(row.Main, row.Simplified));
            return index >= 0 ? index
                : throw new ArgumentException($"No row groups {row.Simplified} to {row.Main}.", nameof(row));
        }

        // Writes the file; if that fails, runs undo so the rows match the file again, then rethrows.
        private void SaveOrUndo(Action undo) {
            try {
                GroupingsFile.Write(FilePath, _rows);
            } catch {
                undo();
                throw;
            }
        }

        // Ensures required keys, valid similarity, and defined reason before writing.
        private static void Validate(GroupingRow row) {
            if (string.IsNullOrWhiteSpace(row.Main) || string.IsNullOrWhiteSpace(row.Simplified)) {
                throw new ArgumentException("The main and simplified keys are required.", nameof(row));
            }
            if (string.Equals(row.Main, row.Simplified, StringComparison.Ordinal)) {
                throw new ArgumentException("The main and simplified keys must differ.", nameof(row));
            }
            if (!GroupingRow.IsValidSimilarity(row.Similarity)) {
                throw new ArgumentException("The similarity must be above 0 and up to 1, with at most two decimals.", nameof(row));
            }
            if (!Enum.IsDefined(row.Reason)) {
                throw new ArgumentException("The reason is not valid.", nameof(row));
            }
        }
    }

    /// <summary>A row that would change an existing row.</summary>
    /// <param name="Existing">The row in the file.</param>
    /// <param name="Incoming">The row that would replace it.</param>
    public sealed record IngestConflict(GroupingRow Existing, GroupingRow Incoming);

    /// <summary>How rows to be added to a groupings file compare with the rows already in it.</summary>
    /// <param name="Added">Rows whose keys are not in the file.</param>
    /// <param name="Unchanged">Rows that are already in the file as they are.</param>
    /// <param name="Conflicts">Rows that would change an existing row.</param>
    public sealed record IngestPlan(IReadOnlyList<GroupingRow> Added, IReadOnlyList<GroupingRow> Unchanged,
        IReadOnlyList<IngestConflict> Conflicts);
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
