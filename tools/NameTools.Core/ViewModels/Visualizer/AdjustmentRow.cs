// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Globalization;

namespace SoftWx.Match {
    /// <summary>An editable confidence penalty.</summary>
    public sealed class AdjustmentRow : ObservableObject {
        private readonly Action _edited;
        private readonly Action? _includedChanged;
        private string _text = "";
        private double? _value;
        private bool _suppress;
        private bool _isIncluded;

        /// <summary>Creates the row.</summary>
        /// <param name="method">The method.</param>
        /// <param name="edited">Called after the user edits the value.</param>
        /// <param name="includedChanged">Called after the user checks or unchecks the method.</param>
        /// <param name="isIncluded">Whether the method starts checked.</param>
        public AdjustmentRow(MatchMethod method, Action edited, Action? includedChanged = null, bool isIncluded = true) {
            Method = method;
            _edited = edited;
            _includedChanged = includedChanged;
            _isIncluded = isIncluded;
        }

        /// <summary>Creates a short-key penalty's row (see <see cref="MatchAdjustments.ShortKey(int)"/>). It has no
        /// checkbox and is always included.</summary>
        /// <param name="shortKeyLength">The key length, from 1 to <see cref="MatchAdjustments.MaxShortKeyLength"/>.</param>
        /// <param name="edited">Called after the user edits the value.</param>
        public AdjustmentRow(int shortKeyLength, Action edited) {
            ArgumentOutOfRangeException.ThrowIfLessThan(shortKeyLength, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(shortKeyLength, MatchAdjustments.MaxShortKeyLength);
            ShortKeyLength = shortKeyLength;
            _edited = edited;
            _isIncluded = true;
        }

        /// <summary>For a short-key penalty's row, the key length; 0 for a method's row.</summary>
        public int ShortKeyLength { get; }

        /// <summary>Whether this is a method's row, with a checkbox (not a short-key penalty's).</summary>
        public bool HasCheckBox => ShortKeyLength == 0;

        /// <summary>The penalty box's tooltip.</summary>
        public string PenaltyTip => ShortKeyLength == 0 ? "A number from 0 up to 1, subtracted from the method's raw similarity."
            : $"A number from 0 up to 1, added to the Simplified name penalty when the simplified key has {Letters}, "
              + $"and to the Name group penalty for each key of {Letters} the link joins.";

        private string Letters => ShortKeyLength == 1 ? "1 letter" : $"{ShortKeyLength} letters";

        // The row's value in a set of penalties.
        internal double ValueIn(MatchAdjustments adjustments) =>
            ShortKeyLength > 0 ? adjustments.ShortKey(ShortKeyLength) : adjustments[Method];

        // Puts the row's value into a set of penalties.
        internal void SetIn(MatchAdjustments adjustments, double value) {
            if (ShortKeyLength > 0) adjustments.SetShortKey(ShortKeyLength, value);
            else adjustments[Method] = value;
        }

        /// <summary>Whether the method is included in the match list (its checkbox). Unchecking it keeps the
        /// penalty, unlike a penalty of 1.</summary>
        public bool IsIncluded {
            get => _isIncluded;
            set {
                if (SetProperty(ref _isIncluded, value)) _includedChanged?.Invoke();
            }
        }

        /// <summary>The checkbox's tooltip, such as <c>Include Bigram in the match list</c>.</summary>
        public string IncludeTip => $"Include {Name} in the match list";

        /// <summary>The method (for a short-key penalty's row, not used).</summary>
        public MatchMethod Method { get; }

        /// <summary>The method's name, or for a short-key penalty, such as <c>2 letters</c>.</summary>
        public string Name => ShortKeyLength > 0 ? Letters : Method.DisplayName();

        /// <summary>The penalty as typed.</summary>
        public string Text {
            get => _text;
            set {
                if (!SetProperty(ref _text, value ?? "")) return;
                _value = double.TryParse(_text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double v)
                    && MatchAdjustments.IsValid(v) ? v : null;
                OnPropertyChanged(nameof(IsValid));
                OnPropertyChanged(nameof(IsChanged));
                if (!_suppress) _edited();
            }
        }

        /// <summary>The penalty, or <see langword="null"/> if <see cref="Text"/> is not a number from 0 up to 1.</summary>
        public double? Value => _value;

        /// <summary>Whether <see cref="Text"/> is a number from 0 up to 1.</summary>
        public bool IsValid => _value != null;

        /// <summary>The value in the file.</summary>
        internal double SavedValue {
            get;
            set {
                field = value;
                OnPropertyChanged(nameof(IsChanged));
            }
        }

        /// <summary>Whether the value differs from the file.</summary>
        public bool IsChanged => _value != SavedValue;

        // Updates the displayed and saved values together without firing a per-row search.
        internal void SetValue(double value, double saved) {
            SavedValue = saved;
            _suppress = true;
            try {
                Text = MatchAdjustments.Format(value);
            } finally {
                _suppress = false;
            }
        }
    }
}
