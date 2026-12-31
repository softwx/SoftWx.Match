// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using SoftWx.Match.PersonSearch;

namespace SoftWx.Match.SearchVisualizer {
    public partial class MainWindow : Window {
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
            if (ViewModel == null) return;
            await ViewModel.ExecuteSearchAsync();
            ScrollResultsToTop();
        }

        private async void OnRandomSearchClick(object? sender, RoutedEventArgs e) {
            if (ViewModel == null) return;
            await ViewModel.RunRandomSearchAsync();
            ScrollResultsToTop();
        }

        // The list otherwise keeps its scroll position when its items are replaced.
        private void ScrollResultsToTop() {
            if (CandidateList.Scroll is { } scroll) scroll.Offset = default;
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
