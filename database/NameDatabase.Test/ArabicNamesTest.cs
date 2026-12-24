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
    /// <summary>Tests for <c>PersonBuilder</c>'s Arabic names, and for how it splits names into parts.</summary>
    [TestClass]
    public sealed class ArabicNamesTest {
        private const int Trials = 2_000;

        [TestMethod]
        public void FamilyNamesSuitMenAndWomen() {
            var random = new Random(1);
            string[] mens = Enumerable.Range(0, Trials).Select(_ => ArabicNames.CreateFamilyName(isWoman: false, random)).ToArray();
            string[] womens = Enumerable.Range(0, Trials).Select(_ => ArabicNames.CreateFamilyName(isWoman: true, random)).ToArray();
            Assert.IsFalse(mens.Any(name => StartsWith(name, "bint ")));
            Assert.IsFalse(womens.Any(name => StartsWith(name, "bin ") || StartsWith(name, "ibn ")));
            Assert.IsTrue(mens.Any(name => StartsWith(name, "bin ") && name.EndsWith("al Tikriti", StringComparison.Ordinal)));
            Assert.IsTrue(womens.Any(name => StartsWith(name, "bint ")));
        }

        [TestMethod]
        public void ChangedFamilyNamePartStaysTheSameKind() {
            var random = new Random(1);
            for (int i = 0; i < Trials; i++) {
                string father = ArabicNames.ChangeFamilyNamePart("bin Rashid", random);
                Assert.IsTrue(StartsWith(father, "bin ") && father != "bin Rashid", father);
                string nisba = ArabicNames.ChangeFamilyNamePart("al Tikriti", random);
                Assert.IsTrue(ArabicNames.IsArabicFamilyName(nisba) && !nisba.EndsWith("Tikriti", StringComparison.Ordinal), nisba);
            }
        }

        [TestMethod]
        [DataRow("Abdul Karim Omar", false, "Abdul Karim|Omar")]
        [DataRow("Abd-al Aziz Omar", false, "Abd-al Aziz|Omar")]
        [DataRow("ʻAbd al-Karīm", false, "ʻAbd al-Karīm")]
        [DataRow("Abd ar-Rahman Ali", true, "Abd ar-Rahman|Ali")]
        [DataRow("Abdullah Omar", false, "Abdullah|Omar")]
        [DataRow("bin Rashid al Tikriti", true, "bin Rashid|al Tikriti")]
        [DataRow("bin Abd al-Aziz al-Masri", true, "bin Abd al-Aziz|al-Masri")]
        [DataRow("van der Berg-Smith", true, "van der Berg|Smith")]
        [DataRow("María de la Cruz", false, "María|de la Cruz")]
        [DataRow("Mary-Ann Lee", false, "Mary-Ann|Lee")]
        [DataRow("St. John", false, "St. John")]
        [DataRow("Ash Lee", false, "Ash|Lee")]
        public void NamesSplitIntoWholeParts(string name, bool splitHyphens, string expected) {
            Assert.AreEqual(expected, string.Join('|', NameUnits.Split(name, splitHyphens)));
        }

        private static bool StartsWith(string name, string start) => name.StartsWith(start, StringComparison.OrdinalIgnoreCase);
    }
}
