// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

namespace SoftWx.Match {
    /// <summary>Provides thread-safe static and extension methods for computing the distance between two
    /// strings or character spans.</summary>
    /// <remarks>
    /// <para>The methods in this class are static versions of methods from classes that implement
    /// <see cref="IDistance"/>. In general (although not necessarily), these static methods
    /// are about the same speed as the methods of <see cref="IDistance"/> instances. They use
    /// a per-thread scratch buffer and <see cref="System.Buffers.ArrayPool{T}"/> for zero
    /// steady-state heap allocations.</para>
    /// <para>Because the methods in this class do not implement <see cref="IDistance"/>, some
    /// parameter and return types differ from the interface to match the nature of each
    /// algorithm. For example, the Levenshtein methods take an <see langword="int"/>
    /// <c>maxDistance</c> and return an <see langword="int"/> instead of <see langword="double"/>
    /// because Levenshtein distance is always integral.</para>
    /// <para>These methods can also be used as <see langword="string"/> and
    /// <c>ReadOnlySpan&lt;char&gt;</c> extension methods, as in this example:</para>
    /// <code>var distance = "hello".Levenshtein("goodbye");</code>
    /// <para>Source: <see href="https://github.com/softwx/SoftWx.Match"/>.</para>
    /// </remarks>
    public static partial class Distance {
        // Algorithm-specific static methods live alongside their implementations
        // (e.g., Levenshtein.cs, DamerauOSA.cs) so individual algorithms can be copied standalone.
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
