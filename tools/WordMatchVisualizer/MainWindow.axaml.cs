// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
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
