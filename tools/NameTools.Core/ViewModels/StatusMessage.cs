// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

namespace SoftWx.Match {
    /// <summary>The kind of status message, which the view shows in a matching color.</summary>
    public enum StatusKind {
        /// <summary>No status, or neutral information.</summary>
        None,
        /// <summary>Something succeeded.</summary>
        Success,
        /// <summary>A warning: allowed, but worth checking.</summary>
        Warning,
        /// <summary>An error: the action was not done.</summary>
        Error,
    }

    /// <summary>A status message.</summary>
    /// <param name="Text">The text, empty for none.</param>
    /// <param name="Kind">The kind of message.</param>
    public sealed record StatusMessage(string Text, StatusKind Kind) {
        /// <summary>No message.</summary>
        public static StatusMessage None { get; } = new("", StatusKind.None);
    }
}
