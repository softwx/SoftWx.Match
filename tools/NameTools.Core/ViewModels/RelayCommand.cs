// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Threading.Tasks;
using System.Windows.Input;

namespace SoftWx.Match {
    /// <summary>An <see cref="ICommand"/> that runs a delegate. Avalonia binds it to a control's
    /// <c>Command</c>; WinForms buttons and menu items have a <c>Command</c> property too.</summary>
    public sealed class RelayCommand : ICommand {
        private readonly Func<object?, Task> _execute;
        private readonly Func<bool>? _canExecute;
        private bool _running;

        /// <summary>Creates a command that runs a synchronous action.</summary>
        /// <param name="execute">The action.</param>
        /// <param name="canExecute">Whether the command can run, or <see langword="null"/> for always.</param>
        public RelayCommand(Action execute, Func<bool>? canExecute = null)
            : this(_ => { execute(); return Task.CompletedTask; }, canExecute) { }

        /// <summary>Creates a command that runs an asynchronous action. The command is disabled while
        /// the action runs, so it cannot run twice at once.</summary>
        /// <param name="execute">The action.</param>
        /// <param name="canExecute">Whether the command can run, or <see langword="null"/> for always.</param>
        public RelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
            : this(_ => execute(), canExecute) { }

        /// <summary>Creates a command that runs an asynchronous action with the command parameter.</summary>
        /// <param name="execute">The action, given the command parameter.</param>
        /// <param name="canExecute">Whether the command can run, or <see langword="null"/> for always.</param>
        public RelayCommand(Func<object?, Task> execute, Func<bool>? canExecute = null) {
            _execute = execute;
            _canExecute = canExecute;
        }

        /// <summary>Raised when <see cref="CanExecute"/> may have changed.</summary>
        public event EventHandler? CanExecuteChanged;

        /// <summary>Whether the command can run now.</summary>
        /// <param name="parameter">The command parameter (not used).</param>
        /// <returns><see langword="true"/> if the command can run.</returns>
        public bool CanExecute(object? parameter) => !_running && (_canExecute?.Invoke() ?? true);

        /// <summary>Runs the command. Use <see cref="ExecuteAsync"/> to await it.</summary>
        /// <param name="parameter">The command parameter.</param>
        public async void Execute(object? parameter) => await ExecuteAsync(parameter);

        /// <summary>Runs the command if it can run.</summary>
        /// <param name="parameter">The command parameter.</param>
        /// <returns>A task that completes when the command has run.</returns>
        public async Task ExecuteAsync(object? parameter = null) {
            if (!CanExecute(parameter)) return;
            _running = true;
            RaiseCanExecuteChanged();
            try {
                await _execute(parameter);
            } finally {
                _running = false;
                RaiseCanExecuteChanged();
            }
        }

        /// <summary>Raises <see cref="CanExecuteChanged"/>.</summary>
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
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
