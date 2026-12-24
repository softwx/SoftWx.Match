// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using Avalonia;
using Avalonia.Controls;

namespace SoftWx.Match {
    /// <summary>Connects an app's main window to its view model, the same way in both apps.</summary>
    public static class ToolWindow {
        /// <summary>Binds the window to the view model, follows the view model's theme, loads the files once the
        /// window opens, and asks about unsaved changes before it closes.</summary>
        /// <param name="app">The application, whose theme is set.</param>
        /// <param name="window">The main window.</param>
        /// <param name="viewModel">The window's view model.</param>
        public static void Connect(Application app, Window window, ToolViewModel viewModel) {
            window.DataContext = viewModel;
            app.RequestedThemeVariant = Converters.ToThemeVariant(viewModel.Theme);
            viewModel.PropertyChanged += (_, e) => {
                if (e.PropertyName == nameof(ToolViewModel.Theme)) app.RequestedThemeVariant = Converters.ToThemeVariant(viewModel.Theme);
            };
            window.Opened += async (_, _) => await viewModel.InitializeAsync();
            window.Closing += new UnsavedChangesGuard(window, viewModel).OnClosing;
        }
    }
}
