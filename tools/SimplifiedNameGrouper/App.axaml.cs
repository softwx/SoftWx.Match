// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace SoftWx.Match {
    /// <summary>The Avalonia application: creates the main window and its view model.</summary>
    public partial class App : Application {
        /// <inheritdoc/>
        public override void Initialize() => AvaloniaXamlLoader.Load(this);

        /// <inheritdoc/>
        public override void OnFrameworkInitializationCompleted() {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
                var window = new MainWindow();
                var viewModel = new GrouperViewModel(new AvaloniaDialogService(window),
                    groupingsPathOverride: desktop.Args?.FirstOrDefault());
                window.DataContext = viewModel;
                RequestedThemeVariant = Converters.ToThemeVariant(viewModel.Theme);
                viewModel.PropertyChanged += (_, e) => {
                    if (e.PropertyName == nameof(GrouperViewModel.Theme)) {
                        RequestedThemeVariant = Converters.ToThemeVariant(viewModel.Theme);
                    }
                };
                window.Opened += async (_, _) => await viewModel.InitializeAsync();
                desktop.MainWindow = window;
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
