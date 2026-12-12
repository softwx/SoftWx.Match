// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System.Collections.Generic;
using System.Threading.Tasks;

namespace SoftWx.Match {
    /// <summary>The dialogs a view model asks its view to show. Each UI framework (Avalonia, or
    /// WinForms for a port) implements this; the view models never touch UI types.</summary>
    /// <remarks>The methods are asynchronous because Avalonia's dialogs are. A WinForms version can show
    /// a modal dialog and return a completed task.</remarks>
    public interface IDialogService {
        /// <summary>Asks the user to choose an existing file to open.</summary>
        /// <param name="title">The dialog title.</param>
        /// <param name="currentPath">A file whose folder to start in, or empty.</param>
        /// <returns>The chosen file, or <see langword="null"/> if the user canceled.</returns>
        Task<string?> PickFileToOpenAsync(string title, string currentPath);

        /// <summary>Asks the user to choose a file to create.</summary>
        /// <param name="title">The dialog title.</param>
        /// <param name="currentPath">A file whose folder to start in, or empty.</param>
        /// <param name="suggestedName">The file name to suggest.</param>
        /// <returns>The chosen file, or <see langword="null"/> if the user canceled.</returns>
        Task<string?> PickFileToSaveAsync(string title, string currentPath, string suggestedName);

        /// <summary>Shows an error message.</summary>
        /// <param name="title">The dialog title.</param>
        /// <param name="message">The message.</param>
        /// <returns>A task that completes when the dialog closes.</returns>
        Task ShowErrorAsync(string title, string message);

        /// <summary>Shows a groupings file's invalid rows: for each, what is wrong, then its line
        /// number and raw text.</summary>
        /// <param name="title">The dialog title.</param>
        /// <param name="message">A summary, such as which file could not be opened.</param>
        /// <param name="rowErrors">The invalid rows.</param>
        /// <returns>A task that completes when the dialog closes.</returns>
        Task ShowRowErrorsAsync(string title, string message, IReadOnlyList<GroupingRowError> rowErrors);

        /// <summary>Asks the user to confirm an action.</summary>
        /// <param name="title">The dialog title.</param>
        /// <param name="message">The question.</param>
        /// <param name="confirmText">The confirming button's text, such as <c>Replace</c>.</param>
        /// <param name="cancelText">The other button's text, such as <c>Keep Existing</c>.</param>
        /// <returns><see langword="true"/> if the user confirmed.</returns>
        Task<bool> ConfirmAsync(string title, string message, string confirmText = "OK", string cancelText = "Cancel");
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
