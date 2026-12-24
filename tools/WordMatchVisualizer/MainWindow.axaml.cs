// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SoftWx.Match {
    /// <summary>The main window. All behavior is in <see cref="VisualizerViewModel"/>; this class only
    /// sets focus and asks about unsaved adjustments before closing.</summary>
    public partial class MainWindow : Window {
        private bool _closeConfirmed;
        private bool _confirmingClose;

        /// <summary>Creates the window.</summary>
        public MainWindow() {
            InitializeComponent();
            Opened += (_, _) => NameBox.Focus();
            Closing += OnClosing;
        }

        private void OnExitClick(object? sender, RoutedEventArgs e) => Close();

        // Asks before closing over unsaved penalties. Closing is canceled while the question is asked,
        // then done again if the user chooses to discard.
        private async void OnClosing(object? sender, WindowClosingEventArgs e) {
            if (_closeConfirmed) return;
            // Defensive reentrancy guard: prevent duplicate modals if Close/Alt+F4 fires while awaiting confirmation.
            if (_confirmingClose) {
                e.Cancel = true;
                return;
            }
            if (DataContext is not VisualizerViewModel { HasUnsavedAdjustments: true } vm) return;
            e.Cancel = true;
            _confirmingClose = true;
            try {
                if (await vm.ConfirmDiscardAdjustmentsAsync()) {
                    _closeConfirmed = true;
                    Close();
                }
            } finally {
                _confirmingClose = false;
            }
        }
    }
}
