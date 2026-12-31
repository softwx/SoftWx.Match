// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SoftWx.Match {
    /// <summary>The main window. All behavior is in <see cref="VisualizerViewModel"/>; this class only
    /// sets focus and exits.</summary>
    public partial class MainWindow : Window {

        /// <summary>Creates the window.</summary>
        public MainWindow() {
            InitializeComponent();
            Opened += (_, _) => NameBox.Focus();
        }

        private void OnExitClick(object? sender, RoutedEventArgs e) => Close();
    }
}
