// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using Avalonia.Controls;

namespace SoftWx.Match {
    /// <summary>Asks before a window closes over unsaved changes. Closing is canceled while the question is asked,
    /// then done again if the user chooses to discard them.</summary>
    /// <param name="window">The window.</param>
    /// <param name="viewModel">The window's view model.</param>
    internal sealed class UnsavedChangesGuard(Window window, ToolViewModel viewModel) {
        private bool _closeConfirmed;
        private bool _confirmingClose;

        /// <summary>Handles the window's <see cref="Window.Closing"/> event.</summary>
        /// <param name="sender">The window.</param>
        /// <param name="e">The event, canceled while the question is asked.</param>
        public async void OnClosing(object? sender, WindowClosingEventArgs e) {
            if (_closeConfirmed) return;
            // Defensive reentrancy guard: prevent duplicate modals if Close/Alt+F4 fires while awaiting confirmation.
            if (_confirmingClose) {
                e.Cancel = true;
                return;
            }
            if (!viewModel.HasUnsavedChanges) return;
            e.Cancel = true;
            _confirmingClose = true;
            try {
                if (await viewModel.ConfirmDiscardAsync()) {
                    _closeConfirmed = true;
                    window.Close();
                }
            } finally {
                _confirmingClose = false;
            }
        }
    }
}
