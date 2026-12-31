// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace SoftWx.Match.SearchVisualizer {
    public partial class App : Application {
        public override void Initialize() => AvaloniaXamlLoader.Load(this);

        public override void OnFrameworkInitializationCompleted() {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
                var window = new MainWindow();
                var viewModel = new MainViewModel(Program.StartupDatabaseArg);
                window.DataContext = viewModel;
                window.Opened += async (_, _) => await viewModel.LoadDatabaseAsync();
                desktop.MainWindow = window;
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
