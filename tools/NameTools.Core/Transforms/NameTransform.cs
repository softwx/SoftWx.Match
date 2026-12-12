// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT

using System;
using System.Collections.Generic;

namespace SoftWx.Match {
    /// <summary>Which kind of name a <see cref="NameTransform"/> treats its text as.</summary>
    public enum NamePart {
        /// <summary>A whole name, given and family words together, standardized with the given-name rules.</summary>
        Full,
        /// <summary>Given names (first and middle names).</summary>
        Given,
        /// <summary>Family names; standardizing also joins particles such as <c>de la cruz</c>.</summary>
        Family,
    }

    /// <summary>The stages of a name's transform: what the Transform functions make of it, step by step.</summary>
    /// <param name="Part">The kind of name the text was treated as.</param>
    /// <param name="Text">The text as given.</param>
    /// <param name="Normalized">The text after <see cref="Transform.NormalizeString(string?, DigitHandling)"/>.</param>
    /// <param name="Standardized">The normalized text after <see cref="Transform.StandardizeName(string?, bool)"/>.</param>
    /// <param name="Words">The standardized text split on spaces.</param>
    /// <param name="SimplifiedWords">Each word's <see cref="Transform.SimplifiedWord(string?)"/> key, in the same order.</param>
    public sealed record NameTransformResult(NamePart Part, string Text, string Normalized, string Standardized,
        IReadOnlyList<string> Words, IReadOnlyList<string> SimplifiedWords);

    /// <summary>Runs a name through the SoftWx.Match Transform functions the way the word counts files are
    /// built: normalize, standardize (family names as family names), split on spaces, then simplify each word.</summary>
    public static class NameTransform {
        /// <summary>Transforms <paramref name="text"/> as the given kind of name.</summary>
        /// <param name="text">The name to transform; <see langword="null"/> is treated as empty.</param>
        /// <param name="part">The kind of name the text is.</param>
        /// <returns>Every stage of the transform.</returns>
        public static NameTransformResult Apply(string? text, NamePart part) {
            text ??= "";
            string normalized = Transform.NormalizeString(text);
            string standardized = normalized.StandardizeName(isFamilyName: part == NamePart.Family);
            string[] words = standardized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string[] simplified = Array.ConvertAll(words, w => Transform.SimplifiedWord(w));
            return new NameTransformResult(part, text, normalized, standardized, words, simplified);
        }
    }
}
