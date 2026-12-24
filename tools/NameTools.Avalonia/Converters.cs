// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using Avalonia.Data.Converters;
using Avalonia.Media;

namespace SoftWx.Match {
    /// <summary>Converts the view models' UI-neutral values to Avalonia values.</summary>
    public static class Converters {
        /// <summary>Converts a <see cref="TextEmphasis"/> to a font weight.</summary>
        public static readonly IValueConverter EmphasisWeight = new FuncValueConverter<TextEmphasis, FontWeight>(
            e => e is TextEmphasis.Bold or TextEmphasis.BoldItalic ? FontWeight.Bold : FontWeight.Normal);

        /// <summary>Converts a <see cref="TextEmphasis"/> to a font style.</summary>
        public static readonly IValueConverter EmphasisStyle = new FuncValueConverter<TextEmphasis, FontStyle>(
            e => e is TextEmphasis.Italic or TextEmphasis.BoldItalic ? FontStyle.Italic : FontStyle.Normal);

        /// <summary>Bold when true, for a simplified key that is present.</summary>
        public static readonly IValueConverter BoolWeight = new FuncValueConverter<bool, FontWeight>(
            b => b ? FontWeight.Bold : FontWeight.Normal);

        /// <summary>Italic when true, for a simplified key that is present.</summary>
        public static readonly IValueConverter BoolStyle = new FuncValueConverter<bool, FontStyle>(
            b => b ? FontStyle.Italic : FontStyle.Normal);

        /// <summary>True for <see cref="AppTheme.System"/>.</summary>
        public static readonly IValueConverter IsSystemTheme = new FuncValueConverter<AppTheme, bool>(t => t == AppTheme.System);

        /// <summary>True for <see cref="AppTheme.Light"/>.</summary>
        public static readonly IValueConverter IsLightTheme = new FuncValueConverter<AppTheme, bool>(t => t == AppTheme.Light);

        /// <summary>True for <see cref="AppTheme.Dark"/>.</summary>
        public static readonly IValueConverter IsDarkTheme = new FuncValueConverter<AppTheme, bool>(t => t == AppTheme.Dark);

        /// <summary>Converts an <see cref="AppTheme"/> to an Avalonia theme variant.</summary>
        /// <param name="theme">The theme.</param>
        /// <returns>The theme variant; <see cref="Avalonia.Styling.ThemeVariant.Default"/> follows the system.</returns>
        public static Avalonia.Styling.ThemeVariant ToThemeVariant(AppTheme theme) => theme switch {
            AppTheme.Light => Avalonia.Styling.ThemeVariant.Light,
            AppTheme.Dark => Avalonia.Styling.ThemeVariant.Dark,
            _ => Avalonia.Styling.ThemeVariant.Default,
        };

        /// <summary>True for <see cref="StatusKind.Success"/>.</summary>
        public static readonly IValueConverter IsSuccess = new FuncValueConverter<StatusKind, bool>(k => k == StatusKind.Success);

        /// <summary>True for <see cref="StatusKind.Warning"/>.</summary>
        public static readonly IValueConverter IsWarning = new FuncValueConverter<StatusKind, bool>(k => k == StatusKind.Warning);

        /// <summary>True for <see cref="StatusKind.Error"/>.</summary>
        public static readonly IValueConverter IsError = new FuncValueConverter<StatusKind, bool>(k => k == StatusKind.Error);
    }
}
