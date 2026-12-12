// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace SoftWx.Match {
    /// <summary>Shows the view models' dialogs with Avalonia windows and file pickers.</summary>
    /// <param name="owner">The window that owns the dialogs.</param>
    public sealed class AvaloniaDialogService(Window owner) : IDialogService {
        private static readonly FilePickerFileType[] CsvFileTypes = [
            new("CSV files") { Patterns = ["*.csv"], MimeTypes = ["text/csv"] },
            new("All files") { Patterns = ["*"] },
        ];

        /// <inheritdoc/>
        public async Task<string?> PickFileToOpenAsync(string title, string currentPath) {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = CsvFileTypes,
                SuggestedStartLocation = await StartFolderAsync(currentPath),
            });
            return files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }

        /// <inheritdoc/>
        public async Task<string?> PickFileToSaveAsync(string title, string currentPath, string suggestedName) {
            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions {
                Title = title,
                SuggestedFileName = suggestedName,
                DefaultExtension = "csv",
                FileTypeChoices = CsvFileTypes,
                ShowOverwritePrompt = false, // the view model asks before replacing a file
                SuggestedStartLocation = await StartFolderAsync(currentPath),
            });
            return file?.TryGetLocalPath();
        }

        /// <inheritdoc/>
        public Task ShowErrorAsync(string title, string message) =>
            new MessageWindow(title, message).ShowDialog(owner);

        /// <inheritdoc/>
        public Task ShowRowErrorsAsync(string title, string message, IReadOnlyList<GroupingRowError> rowErrors) =>
            new MessageWindow(title, message, rowErrors: rowErrors).ShowDialog(owner);

        /// <inheritdoc/>
        public async Task<bool> ConfirmAsync(string title, string message, string confirmText = "OK", string cancelText = "Cancel") =>
            await new MessageWindow(title, message, withCancel: true, okText: confirmText, cancelText: cancelText)
                .ShowDialog<bool?>(owner) == true;

        // Resolves the initial folder for a file picker from an existing file path, if its directory exists.
        private async Task<IStorageFolder?> StartFolderAsync(string currentPath) {
            string? dir = string.IsNullOrWhiteSpace(currentPath) ? null : Path.GetDirectoryName(currentPath);
            return dir != null && Directory.Exists(dir) ? await owner.StorageProvider.TryGetFolderFromPathAsync(dir) : null;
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
