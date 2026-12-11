// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SoftWx.Match {
    /// <summary>The main window. All behavior is in <see cref="VisualizerViewModel"/>; this class only
    /// sets focus and asks about unsaved adjustments before closing.</summary>
    public partial class MainWindow : Window {
        private bool _closeConfirmed;

        /// <summary>Creates the window.</summary>
        public MainWindow() {
            InitializeComponent();
            Opened += (_, _) => NameBox.Focus();
            Closing += OnClosing;
        }

        private void OnExitClick(object? sender, RoutedEventArgs e) => Close();

        private async void OnClosing(object? sender, WindowClosingEventArgs e) {
            if (_closeConfirmed || DataContext is not VisualizerViewModel { HasUnsavedAdjustments: true } vm) return;
            e.Cancel = true;
            if (await vm.ConfirmDiscardAdjustmentsAsync()) {
                _closeConfirmed = true;
                Close();
            }
        }
    }
}
