// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace SoftWx.Match {
    /// <summary>A simple message box (Avalonia has none built in): a message, optional invalid-row
    /// details, and OK or OK/Cancel buttons. Closes with <see langword="true"/> for OK.</summary>
    public sealed class MessageWindow : Window {
        private static readonly FontFamily MonospaceFont =
            new("Cascadia Mono, Consolas, DejaVu Sans Mono, Liberation Mono, monospace");

        /// <summary>Creates the message box.</summary>
        public MessageWindow() : this("", "") { }

        /// <summary>Creates the message box.</summary>
        /// <param name="title">The window title.</param>
        /// <param name="message">The message.</param>
        /// <param name="withCancel">Whether to show a Cancel button as well as OK.</param>
        /// <param name="rowErrors">Invalid rows to list under the message, if any.</param>
        /// <param name="okText">The OK button's text.</param>
        /// <param name="cancelText">The Cancel button's text.</param>
        public MessageWindow(string title, string message, bool withCancel = false,
                IReadOnlyList<GroupingRowError>? rowErrors = null, string okText = "OK", string cancelText = "Cancel") {
            Title = title;
            MinWidth = 360;
            MaxWidth = 900;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            CanResize = rowErrors is { Count: > 0 };

            var buttons = new StackPanel {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8,
                Margin = new Thickness(0, 14, 0, 0),
            };
            var ok = new Button { Content = okText, MinWidth = 80, IsDefault = true, HorizontalContentAlignment = HorizontalAlignment.Center };
            ok.Click += (_, _) => Close(true);
            buttons.Children.Add(ok);
            if (withCancel) {
                var cancel = new Button { Content = cancelText, MinWidth = 80, IsCancel = true, HorizontalContentAlignment = HorizontalAlignment.Center };
                cancel.Click += (_, _) => Close(false);
                buttons.Children.Add(cancel);
            }

            var body = new DockPanel { Margin = new Thickness(16) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            body.Children.Add(buttons);
            var messageText = new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 840 };
            DockPanel.SetDock(messageText, Dock.Top);
            body.Children.Add(messageText);
            if (rowErrors is { Count: > 0 }) {
                body.Children.Add(new ScrollViewer {
                    Margin = new Thickness(0, 12, 0, 0),
                    MaxHeight = 480,
                    HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    Content = CreateRowErrorList(rowErrors),
                });
            }
            Content = body;
        }

        // For each invalid row: what is wrong, then its line number and raw text in a monospaced box.
        private static StackPanel CreateRowErrorList(IReadOnlyList<GroupingRowError> rowErrors) {
            var list = new StackPanel { Spacing = 14 };
            foreach (var error in rowErrors) {
                var item = new StackPanel { Spacing = 4 };
                item.Children.Add(new SelectableTextBlock { Text = error.Error, TextWrapping = TextWrapping.Wrap, MaxWidth = 820, FontWeight = FontWeight.SemiBold });
                item.Children.Add(new TextBlock { Text = $"Row at line {error.LineNumber}:" });
                item.Children.Add(new Border {
                    BorderThickness = new Thickness(1),
                    BorderBrush = Brushes.Gray,
                    Padding = new Thickness(6, 4),
                    Child = new SelectableTextBlock {
                        Text = error.RawText,
                        FontFamily = MonospaceFont,
                    },
                });
                list.Children.Add(item);
            }
            return list;
        }
    }
}
