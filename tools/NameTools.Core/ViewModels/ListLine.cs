// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

namespace SoftWx.Match {
    /// <summary>How the emphasized part of a <see cref="ListLine"/> is drawn.</summary>
    public enum TextEmphasis {
        /// <summary>Plain text.</summary>
        None,
        /// <summary>Bold, such as a bucket's canonical (most popular) word.</summary>
        Bold,
        /// <summary>Italic, such as a simplified key.</summary>
        Italic,
        /// <summary>Bold and italic.</summary>
        BoldItalic,
    }

    /// <summary>The names that clicking a list line puts in the name boxes.</summary>
    /// <param name="Primary">The name for the Primary Name box, or <see langword="null"/> to leave it.</param>
    /// <param name="Secondary">The name for the Name to Group box.</param>
    public sealed record NamePick(string? Primary, string Secondary);

    /// <summary>One line in a list: plain <see cref="Prefix"/>, then <see cref="Emphasized"/> drawn with
    /// <see cref="Emphasis"/>, then plain <see cref="Suffix"/>.</summary>
    /// <param name="Prefix">Plain text before the emphasized part, such as indentation.</param>
    /// <param name="Emphasized">The emphasized part.</param>
    /// <param name="Suffix">Plain text after the emphasized part.</param>
    /// <param name="Emphasis">How to draw <see cref="Emphasized"/>.</param>
    /// <param name="Pick">The names clicking the line puts in the name boxes, or <see langword="null"/> if
    /// clicking it does nothing.</param>
    /// <param name="IsDerived">Whether the line shows a value worked out from other rows (such as the
    /// similarity between two members of a group), which the view draws distinctly.</param>
    public sealed record ListLine(string Prefix, string Emphasized, string Suffix,
            TextEmphasis Emphasis = TextEmphasis.None, NamePick? Pick = null, bool IsDerived = false) {

        /// <summary>Creates a plain line.</summary>
        /// <param name="text">The line's text.</param>
        /// <returns>The line.</returns>
        public static ListLine Plain(string text) => new(text, "", "");

        /// <summary>The whole line as plain text.</summary>
        public string Text => Prefix + Emphasized + Suffix;

        /// <inheritdoc/>
        public override string ToString() => Text;
    }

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
