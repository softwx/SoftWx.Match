// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using Avalonia.Controls;
using Avalonia.Interactivity;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    /// <summary>Modal tabbed dialog for viewing, editing, and resetting <see cref="SearchParameters"/>.</summary>
    public partial class ParametersWindow : Window {
        /// <summary>Parameterless constructor for the Avalonia designer.</summary>
        public ParametersWindow() : this(SearchParameters.CreateDefault()) { }

        /// <summary>Initializes the dialog populated with <paramref name="current"/>.</summary>
        public ParametersWindow(SearchParameters current) {
            InitializeComponent();
            DataContext = new ParametersViewModel(current);
        }

        private ParametersViewModel? ViewModel => DataContext as ParametersViewModel;

        private void OnResetClick(object? sender, RoutedEventArgs e) => ViewModel?.ResetToDefaults();

        private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

        private void OnOkClick(object? sender, RoutedEventArgs e) {
            if (ViewModel?.TryBuildParameters(out _) is SearchParameters valid) {
                Close(valid);
            }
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

