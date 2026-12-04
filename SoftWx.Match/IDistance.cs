// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;

namespace SoftWx.Match {
    /// <summary>Provides methods for computing a relative distance between two strings or character
    /// spans.</summary>
    /// <remarks><para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para></remarks>
    public interface IDistance {
        /// <summary>Returns a measure of the distance between two strings.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <returns><c>0</c> if the strings are equivalent; otherwise a positive number whose
        /// magnitude increases as the difference between the strings increases.</returns>
        double Distance(string? string1, string? string2);

        /// <summary>Returns a measure of the distance between two strings within a maximum distance
        /// threshold.</summary>
        /// <remarks>A <see langword="null"/> string is treated the same as <c>""</c>.</remarks>
        /// <param name="string1">One of the strings to compare.</param>
        /// <param name="string2">The other string to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>1</c>
        /// are treated as <c>0</c> (returns <c>0</c> if the strings are equal; otherwise <c>-1</c>),
        /// and <see cref="double.NaN"/> returns <c>-1</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/> or
        /// <paramref name="maxDistance"/> is <see cref="double.NaN"/>, <c>0</c> if the strings are
        /// equivalent, or a positive number whose magnitude increases as the difference between the
        /// strings increases.</returns>
        double Distance(string? string1, string? string2, double maxDistance);

        /// <summary>Returns a measure of the distance between two character spans.</summary>
        /// <remarks>The default implementation converts the spans to strings and delegates to
        /// <see cref="Distance(string?, string?)"/>. Implementers should override this method
        /// to avoid string allocations.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <returns><c>0</c> if the spans are equivalent; otherwise a positive number whose
        /// magnitude increases as the difference between the spans increases.</returns>
        double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2) =>
            Distance(string1.ToString(), string2.ToString());

        /// <summary>Returns a measure of the distance between two character spans within a maximum distance
        /// threshold.</summary>
        /// <remarks>The default implementation converts the spans to strings and delegates to
        /// <see cref="Distance(string?, string?, double)"/>. Implementers should override this method
        /// to avoid string allocations.</remarks>
        /// <param name="string1">One of the character spans to compare.</param>
        /// <param name="string2">The other character span to compare.</param>
        /// <param name="maxDistance">The maximum distance that is of interest. Values less than <c>1</c>
        /// are treated as <c>0</c> (returns <c>0</c> if the spans are equal; otherwise <c>-1</c>),
        /// and <see cref="double.NaN"/> returns <c>-1</c>.</param>
        /// <returns><c>-1</c> if the distance is greater than <paramref name="maxDistance"/> or
        /// <paramref name="maxDistance"/> is <see cref="double.NaN"/>, <c>0</c> if the spans are
        /// equivalent, or a positive number whose magnitude increases as the difference between the
        /// spans increases.</returns>
        double Distance(ReadOnlySpan<char> string1, ReadOnlySpan<char> string2, double maxDistance) =>
            Distance(string1.ToString(), string2.ToString(), maxDistance);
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
