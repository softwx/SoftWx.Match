// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SoftWx.Match.PersonBuilder;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for <c>PersonBuilder</c>'s "abdul" names.</summary>
    [TestClass]
    public sealed class AbdulNamesTest {
        private const int Trials = 2_000;

        [TestMethod]
        public void AbdulNamesAreWrittenManyWays() {
            var random = new Random(1);
            HashSet<string> spellings = Enumerable.Range(0, Trials).Select(_ => AbdulNames.Format("Aziz", random)).ToHashSet();
            Assert.IsTrue(spellings.Count >= 25, $"Only {spellings.Count} spellings.");
            foreach (string expected in new[] { "Abdul Aziz", "Abdul-Aziz", "Abd-al Aziz", "Abd al-Aziz", "Abdelaziz", "AbdulAziz" }) {
                Assert.IsTrue(spellings.Contains(expected), $"'{expected}' was never written.");
            }
        }

        [TestMethod]
        public void SunLetterRootsCanChangeTheArticle() {
            var random = new Random(1);
            HashSet<string> spellings = Enumerable.Range(0, Trials)
                .SelectMany(_ => new[] { "Rahman", "Shakur" }, (_, root) => AbdulNames.Format(root, random))
                .ToHashSet();
            foreach (string expected in new[] { "Abdur Rahman", "Abdurrahman", "Abd ar-Rahman", "Abderrahman", "Abdush Shakur" }) {
                Assert.IsTrue(spellings.Contains(expected), $"'{expected}' was never written.");
            }
        }

        [TestMethod]
        public void RootsAreRespelledOrReplacedWithinTheList() {
            var random = new Random(1);
            for (int i = 0; i < Trials; i++) {
                string respelled = AbdulNames.RespellRoot("karim", random)!;
                Assert.IsTrue(respelled is "Kareem" or "Karem" or "Kerim", respelled);
                string other = AbdulNames.GetRoot(AbdulNames.Create(random, exceptRoot: "karim"))!;
                Assert.IsFalse(other is "karim" or "kareem" or "karem" or "kerim", other);
            }
            Assert.IsNull(AbdulNames.RespellRoot("frederick", random));
        }

        [TestMethod]
        [DataRow("Abd al-Karim", "karim")]
        [DataRow("Abdelaziz Omar", "aziz")]
        [DataRow("Abdullah", null)]
        [DataRow("Abdul", null)]
        [DataRow("Frederick", null)]
        public void AbdulRootIsFoundInAnySpelling(string name, string? root) {
            Assert.AreEqual(root, AbdulNames.GetRoot(name));
        }

        [TestMethod]
        public void OnlyTheophoricNamesGetOtherSpellings() {
            var random = new Random(1);
            for (int i = 0; i < Trials; i++) {
                Assert.AreEqual("Abdul Michael", AbdulNames.Format("Michael", random));
            }
        }

        [TestMethod]
        [DataRow("Abdul", "Smith", true)]
        [DataRow("Abdul Michael", "Smith", true)]
        [DataRow("Michael Abdul", "Smith", true)]
        [DataRow("Abdul Karim Christian", "Smith", true)]
        [DataRow("Abd al-Karim", "al-Masri", true)]
        [DataRow("Smith", "Abdelaziz", true)]
        [DataRow("Maria", "Santos", true)]
        [DataRow("Abdul Jesus", "Smith", false)]
        [DataRow("Abdul", "Christian", false)]
        [DataRow("Abdul Mohamad", "Smith", false)]
        [DataRow("Abd al-Michael", "Smith", false)]
        [DataRow("Abdel Michael", "Smith", false)]
        [DataRow("Abdulmichael", "Smith", false)]
        [DataRow("Abdul-Michael", "Smith", false)]
        [DataRow("Abdel", "Smith", false)]
        [DataRow("Michael", "Abd Rabbo", true)]
        [DataRow("Michael", "Abd Johnson", false)]
        public void AbdulIsOnlyAloneAsAPlainGivenName(string given, string family, bool expected) {
            Assert.AreEqual(expected, AbdulNames.IsAcceptable(given, family));
        }
    }
}
