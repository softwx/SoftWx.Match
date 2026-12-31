// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using Avalonia.Controls;
using Avalonia.Interactivity;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    public partial class ParametersWindow : Window {
        /// <summary>Parameterless constructor for the Avalonia designer.</summary>
        public ParametersWindow() : this(SearchParameters.CreateDefault()) { }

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
