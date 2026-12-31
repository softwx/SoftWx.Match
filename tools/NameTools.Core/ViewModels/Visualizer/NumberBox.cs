// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Globalization;

namespace SoftWx.Match {
    /// <summary>A whole number the user types or picks. A valid number takes effect at once and is remembered
    /// between sessions; anything else is marked invalid, and the last valid number stays in use.</summary>
    public sealed class NumberBox : ObservableObject {
        private readonly int _defaultValue;
        private readonly int _max;
        private readonly NumberStyles _styles;
        private readonly Action<int?> _changed;
        private string _text;

        /// <summary>Creates the box.</summary>
        /// <param name="saved">The remembered number; if there is none, or it is out of range, the default is used.</param>
        /// <param name="defaultValue">The default number.</param>
        /// <param name="max">The largest number allowed. The smallest is 1.</param>
        /// <param name="changed">Called after the number changes, with the number to remember: <see langword="null"/>
        /// for the default.</param>
        /// <param name="styles">What the text may have besides digits and surrounding spaces.</param>
        public NumberBox(int? saved, int defaultValue, int max, Action<int?> changed, NumberStyles styles = NumberStyles.None) {
            _defaultValue = defaultValue;
            _max = max;
            _changed = changed;
            _styles = styles;
            Value = saved is { } number && IsInRange(number) ? number : defaultValue;
            _text = Value.ToString(CultureInfo.CurrentCulture);
        }

        /// <summary>The number in use.</summary>
        public int Value { get; private set; }

        /// <summary>Whether <see cref="Text"/> is a usable number.</summary>
        public bool IsValid { get; private set; } = true;

        /// <summary>The number as typed or picked.</summary>
        public string Text {
            get => _text;
            set {
                if (!SetProperty(ref _text, value ?? "")) return;
                bool valid = int.TryParse(_text.Trim(), _styles, CultureInfo.CurrentCulture, out int number) && IsInRange(number);
                if (valid != IsValid) {
                    IsValid = valid;
                    OnPropertyChanged(nameof(IsValid));
                }
                if (!valid || number == Value) return;
                Value = number;
                OnPropertyChanged(nameof(Value));
                _changed(number == _defaultValue ? null : number);
            }
        }

        private bool IsInRange(int number) => number >= 1 && number <= _max;
    }
}
