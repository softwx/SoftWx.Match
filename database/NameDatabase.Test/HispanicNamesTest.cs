// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SoftWx.Match.Examples;
using SoftWx.Match.PersonBuilder;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for <c>PersonBuilder</c>'s Hispanic names.</summary>
    [TestClass]
    public sealed class HispanicNamesTest {
        private const int Trials = 10_000;

        private static readonly (string Given, string Family)[] Names = CreateNames();

        [TestMethod]
        public void EveryNameHasTwoFamilyNames() {
            foreach ((_, string family) in Names) {
                Assert.AreEqual(2, NameUnits.Split(family, splitHyphens: true).Length, $"'{family}'");
            }
        }

        [TestMethod]
        public void SingleGivenNamesAreMostCommonAndMixedGenderOnesAreRare() {
            double single = Names.Count(name => !name.Given.Contains(' ')) / (double)Trials;
            double longMaria = Names.Count(name => name.Given.StartsWith("María de", StringComparison.Ordinal)
                || name.Given.StartsWith("Maria de", StringComparison.Ordinal)) / (double)Trials;
            double mansMaria = Names.Count(name => name.Given is "José María" or "Jose Maria" or "Juan María" or "Juan Maria") / (double)Trials;
            Assert.IsTrue(single is > 0.65 and < 0.85, $"{single:P1} single");
            Assert.IsTrue(longMaria is > 0.05 and < 0.10, $"{longMaria:P1} long names");
            Assert.IsTrue(mansMaria is > 0 and < 0.01, $"{mansMaria:P2} José María or Juan María");
        }

        [TestMethod]
        public void ANameUsesAccentsThroughoutOrNotAtAll() {
            foreach ((string given, string family) in Names) {
                string name = $"{given} {family}";
                if (name.All(char.IsAscii)) continue;
                string[] words = name.Split(' ', '-');
                Assert.IsFalse(words.Any(word => word is "Jose" or "Maria" or "Garcia" or "Lopez" or "Perez" or "Nunez"), $"'{name}'");
            }
        }

        private static (string, string)[] CreateNames() {
            var random = new Random(1);
            return Enumerable.Range(0, Trials).Select(_ => HispanicNames.Create(random)).ToArray();
        }
    }
}
