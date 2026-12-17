// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SoftWx.Match {
    /// <summary>The main window. All behavior is in <see cref="GrouperViewModel"/>; this only forwards
    /// the events that have no command binding.</summary>
    public partial class MainWindow : Window {
        private readonly Control[] _tabOrder;
        private bool _closeConfirmed;
        private bool _confirmingClose;

        /// <summary>Creates the window.</summary>
        public MainWindow() {
            InitializeComponent();
            Opened += (_, _) => PrimaryNameBox.Focus();
            Closing += OnClosing;
            // Tab goes across, then down, through the two panes (names, upper lists, lower lists), then
            // through the edit area on the right.
            _tabOrder = [BrowseButton, ReviewList, PrimaryNameBox, SecondaryNameBox, PrimaryList, SecondaryList,
                PrimaryMemberOfList, SecondaryMemberOfList, ReasonBox, SimilarityBox, NoteBox, AddButton, SaveButton, DeleteButton];
            AddHandler(KeyDownEvent, OnTabKey, RoutingStrategies.Tunnel);
            // Tunnel, so the box's Up/Down step the similarity before the text box uses them to move the caret.
            SimilarityBox.AddHandler(KeyDownEvent, OnSimilarityKeyDown, RoutingStrategies.Tunnel);
            // Tunnel, so a press is seen before the repeat button acts on it.
            foreach (var arrow in new[] { SimilarityUpButton, SimilarityDownButton }) {
                arrow.AddHandler(PointerPressedEvent, OnSimilarityArrowPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            }
        }

        // A press of a similarity arrow this soon after the last one is taken as a double click or a bouncing
        // mouse button, and its clicks are ignored. Holding an arrow still repeats.
        private const int ArrowRepeatPressMilliseconds = 300;
        private long _lastArrowPress = long.MinValue / 2;
        private bool _ignoreArrowPress;

        private void OnSimilarityArrowPressed(object? sender, PointerPressedEventArgs e) {
            long now = Environment.TickCount64;
            _ignoreArrowPress = now - _lastArrowPress < ArrowRepeatPressMilliseconds;
            _lastArrowPress = now;
        }

        // Moves focus to the next (or, with Shift, previous) visible, enabled control in _tabOrder.
        // Keys pressed outside those controls (such as in the menu or an open drop-down) are left alone.
        private void OnTabKey(object? sender, KeyEventArgs e) {
            if (e.Key != Key.Tab || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return;
            if (FocusManager?.GetFocusedElement() is not Visual focused) return;
            int current = Array.FindIndex(_tabOrder, c => c == focused || c.IsVisualAncestorOf(focused));
            if (current < 0) return;
            int step = e.KeyModifiers == KeyModifiers.Shift ? -1 : 1;
            int index = current;
            for (int i = 0; i < _tabOrder.Length; i++) {
                index = (index + step + _tabOrder.Length) % _tabOrder.Length;
                var next = _tabOrder[index];
                if (next.IsEffectivelyVisible && next.IsEffectivelyEnabled && TryFocus(next)) {
                    e.Handled = true;
                    return;
                }
            }
        }

        // A list box takes focus through one of its rows (the selected one, else the first); an empty
        // list is skipped.
        private static bool TryFocus(Control control) {
            if (control is ListBox list) {
                return list.ContainerFromIndex(Math.Max(list.SelectedIndex, 0)) is { } row && row.Focus(NavigationMethod.Tab);
            }
            return control.Focus(NavigationMethod.Tab);
        }

        private void OnExitClick(object? sender, RoutedEventArgs e) => Close();

        // The similarity box's arrows and Up/Down keys step the similarity to the next multiple of 0.05, and
        // the mouse wheel by 0.01.
        private void StepSimilarity(bool up, decimal step = GrouperViewModel.SimilarityStep) {
            if (DataContext is GrouperViewModel vm) vm.StepSimilarity(up, step);
            SimilarityBox.CaretIndex = SimilarityBox.Text?.Length ?? 0;
        }

        private void OnSimilarityUp(object? sender, RoutedEventArgs e) {
            if (!_ignoreArrowPress) StepSimilarity(up: true);
        }

        private void OnSimilarityDown(object? sender, RoutedEventArgs e) {
            if (!_ignoreArrowPress) StepSimilarity(up: false);
        }

        private void OnSimilarityKeyDown(object? sender, KeyEventArgs e) {
            if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Up or Key.Down)) return;
            StepSimilarity(e.Key == Key.Up);
            e.Handled = true;
        }

        private void OnSimilarityWheel(object? sender, PointerWheelEventArgs e) {
            if (e.Delta.Y == 0) return;
            StepSimilarity(e.Delta.Y > 0, GrouperViewModel.SimilarityFineStep);
            e.Handled = true;
        }

        // Checks for new mappings each time the File menu opens, so Ingest New Mappings is enabled only
        // when there is something to ingest.
        private void OnFileMenuOpened(object? sender, RoutedEventArgs e) {
            if (DataContext is GrouperViewModel vm) vm.RefreshNewMappingsAvailable();
        }

        // Edits the mapping the user picked in the review list (by click or arrow keys), and keeps the
        // selected mapping in view. The view model sets the selection itself when the edited row changes;
        // that selection is already current, so it is not picked again.
        private void OnReviewSelectionChanged(object? sender, SelectionChangedEventArgs e) {
            if (ReviewList.SelectedItem is not ReviewItem item || DataContext is not GrouperViewModel vm) return;
            ReviewList.ScrollIntoView(item);
            if (!ReferenceEquals(item, vm.CurrentReviewItem)) vm.SelectReviewItemCommand.Execute(item);
        }

        // Fills in the names from a clicked line (lines that fill in nothing are ignored).
        private void OnListTapped(object? sender, TappedEventArgs e) {
            if (sender is ListBox { SelectedItem: ListLine line } && DataContext is GrouperViewModel vm) {
                vm.SelectLineCommand.Execute(line);
            }
        }

        // Puts the more popular name from the population note in the Name to Group box.
        private void OnPopulationNoteTapped(object? sender, TappedEventArgs e) {
            if (DataContext is GrouperViewModel { PopulationNote: { } line } vm) vm.SelectLineCommand.Execute(line);
        }

        // Asks before closing over unsaved edits. Closing is canceled while the question is asked,
        // then done again if the user chooses to discard.
        private async void OnClosing(object? sender, WindowClosingEventArgs e) {
            if (_closeConfirmed) return;
            // Defensive reentrancy guard: prevent duplicate modals if Close/Alt+F4 fires while awaiting confirmation.
            if (_confirmingClose) {
                e.Cancel = true;
                return;
            }
            if (DataContext is not GrouperViewModel { HasUnsavedEdits: true } vm) return;
            e.Cancel = true;
            _confirmingClose = true;
            try {
                if (await vm.ConfirmDiscardEditsAsync()) {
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
