// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SoftWx.Match {
    /// <summary>A base class for view models that raises <see cref="PropertyChanged"/>, which both
    /// Avalonia and WinForms data binding understand.</summary>
    public abstract class ObservableObject : INotifyPropertyChanged {
        /// <summary>Raised when a property value changes.</summary>
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Raises <see cref="PropertyChanged"/>.</summary>
        /// <param name="propertyName">The property that changed.</param>
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        /// <summary>Sets a backing field and raises <see cref="PropertyChanged"/> if the value changed.</summary>
        /// <typeparam name="T">The property type.</typeparam>
        /// <param name="field">The backing field.</param>
        /// <param name="value">The new value.</param>
        /// <param name="propertyName">The property name.</param>
        /// <returns><see langword="true"/> if the value changed.</returns>
        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null) {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }
    }
}
