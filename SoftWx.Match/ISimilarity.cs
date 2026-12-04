// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match {
    /// <summary>Provides methods for computing a normalized similarity between two strings or character
    /// spans.</summary>
    /// <remarks><para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para></remarks>
    public interface ISimilarity {
        /// <summary>Returns a measure of the similarity between two strings.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent strings.</returns>
        double Similarity(string? string1, string? string2);

        /// <summary>Returns a measure of the similarity between two strings, if it meets a minimum similarity
        /// threshold.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest, in the range <c>0</c> to
        /// <c>1.0</c>.</param>
        /// <returns><c>-1</c> if the similarity is lower than <paramref name="minSimilarity"/>; otherwise
        /// a number between <c>0</c> and <c>1.0</c>, where <c>0</c> represents a lack of any notable
        /// similarity and <c>1.0</c> represents equivalent strings.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="minSimilarity"/> is
        /// <see cref="double.NaN"/> or outside the range <c>0</c> to <c>1.0</c>.</exception>
        double Similarity(string? string1, string? string2, double minSimilarity);

        /// <summary>Returns a measure of the similarity between two character spans.</summary>
        /// <remarks>The default implementation converts the spans to strings and delegates to
        /// <see cref="Similarity(string?, string?)"/>. Implementers should override this method
        /// to avoid string allocations.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns>The degree of similarity from <c>0</c> to <c>1.0</c>, where <c>0</c> represents
        /// a lack of any notable similarity and <c>1.0</c> represents equivalent spans.</returns>
        double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Similarity(string1.ToString(), string2.ToString());

        /// <summary>Returns a measure of the similarity between two character spans, if it meets a minimum
        /// similarity threshold.</summary>
        /// <remarks>The default implementation converts the spans to strings and delegates to
        /// <see cref="Similarity(string?, string?, double)"/>. Implementers should override this method
        /// to avoid string allocations.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="minSimilarity">The minimum similarity that is of interest, in the range <c>0</c> to
        /// <c>1.0</c>.</param>
        /// <returns><c>-1</c> if the similarity is lower than <paramref name="minSimilarity"/>; otherwise
        /// a number between <c>0</c> and <c>1.0</c>, where <c>0</c> represents a lack of any notable
        /// similarity and <c>1.0</c> represents equivalent spans.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="minSimilarity"/> is
        /// <see cref="double.NaN"/> or outside the range <c>0</c> to <c>1.0</c>.</exception>
        double Similarity(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double minSimilarity) =>
            Similarity(string1.ToString(), string2.ToString(), minSimilarity);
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
