// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    /// <summary>Main desktop window for <c>SearchVisualizer</c>.</summary>
    public partial class MainWindow : Window {
        /// <summary>Initializes the window components.</summary>
        public MainWindow() {
            InitializeComponent();
        }

        private MainViewModel? ViewModel => DataContext as MainViewModel;

        private async void OnOpenDatabaseClick(object? sender, RoutedEventArgs e) {
            if (ViewModel == null) return;
            IStorageFolder? startFolder = null;
            string? currentDir = Path.GetDirectoryName(ViewModel.DatabasePath);
            if (!string.IsNullOrEmpty(currentDir) && Directory.Exists(currentDir)) {
                startFolder = await StorageProvider.TryGetFolderFromPathAsync(currentDir);
            }

            IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                Title = "Open SQLite Person Database",
                AllowMultiple = false,
                SuggestedStartLocation = startFolder,
                FileTypeFilter = [
                    new FilePickerFileType("SQLite Database") { Patterns = ["*.db", "*.sqlite", "*.sqlite3"] },
                    FilePickerFileTypes.All
                ]
            });

            if (files.Count > 0 && files[0].TryGetLocalPath() is string localPath) {
                await ViewModel.LoadDatabaseAsync(localPath);
            }
        }

        private async void OnReloadClick(object? sender, RoutedEventArgs e) {
            if (ViewModel != null) await ViewModel.LoadDatabaseAsync();
        }

        private void OnExitClick(object? sender, RoutedEventArgs e) => Close();

        private async void OnParametersClick(object? sender, RoutedEventArgs e) {
            if (ViewModel == null) return;
            var dialog = new ParametersWindow(ViewModel.Parameters);
            SearchParameters? updated = await dialog.ShowDialog<SearchParameters?>(this);
            if (updated != null) {
                await ViewModel.ApplyParametersAsync(updated);
            }
        }

        private async void OnSearchClick(object? sender, RoutedEventArgs e) {
            if (ViewModel != null) await ViewModel.ExecuteSearchAsync();
        }

        private async void OnRandomSearchClick(object? sender, RoutedEventArgs e) {
            if (ViewModel != null) await ViewModel.RunRandomSearchAsync();
        }

        private void OnClearClick(object? sender, RoutedEventArgs e) {
            ViewModel?.ClearInputs();
            GivenBox.Focus();
        }

        // Keeps TierDividerRow containers non-selectable and non-focusable without dimming their text.
        private void OnCandidateContainerPrepared(object? sender, ContainerPreparedEventArgs e) {
            if (e.Container is ListBoxItem item) {
                bool isDivider = item.DataContext is TierDividerRow;
                item.Focusable = !isDivider;
                item.IsHitTestVisible = !isDivider;
            }
        }

        // Restores recycled ListBoxItem containers to normal interactive state before reuse.
        private void OnCandidateContainerClearing(object? sender, ContainerClearingEventArgs e) {
            if (e.Container is ListBoxItem item) {
                item.Focusable = true;
                item.IsHitTestVisible = true;
            }
        }

        private void OnThemeSystemClick(object? sender, RoutedEventArgs e) => SetTheme(ThemeVariant.Default);
        private void OnThemeLightClick(object? sender, RoutedEventArgs e) => SetTheme(ThemeVariant.Light);
        private void OnThemeDarkClick(object? sender, RoutedEventArgs e) => SetTheme(ThemeVariant.Dark);

        private static void SetTheme(ThemeVariant variant) {
            if (Application.Current != null) {
                Application.Current.RequestedThemeVariant = variant;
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

