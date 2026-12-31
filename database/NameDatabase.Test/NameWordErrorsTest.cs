// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License. See the LICENSE file in the repository root.
// <authors> Steve Hatchett

using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SoftWx.Match.SearchVisualizer;

namespace SoftWx.Match.NameDatabase.Test {
    /// <summary>Tests for the random-search errors that drop, add or move whole words of a name.</summary>
    [TestClass]
    public sealed class NameWordErrorsTest {
        private const int Trials = 50;

        private delegate bool NameError(ref string given, ref string family, Random random);

        [TestMethod]
        [DataRow("John Michael", "Smith", "John|Smith")]
        [DataRow("John", "Smith-Jones", "John|Smith")]
        [DataRow("Mary Ann", "Garcia Lopez", "Mary|Garcia Lopez;Mary Ann|Garcia")]
        [DataRow("John", "van den Smith", "")]
        [DataRow("John", "Mc Neill", "")]
        [DataRow("Abd al-Karim", "al-Hariri", "")]
        [DataRow("José", "Ruiz de la Cruz", "José|Ruiz")]
        public void DropsWholeNames(string given, string family, string expected) =>
            AssertResults(NameWordErrors.TryDropWord, given, family, expected);

        [TestMethod]
        [DataRow("John Jr.", "Smith", "John|Smith Jr.")]
        [DataRow("John Michael III", "Smith Jones", "John Michael|Smith Jones III")]
        [DataRow("John Michael", "Smith", "")]
        [DataRow("Jr.", "Smith", "")]
        public void MovesSuffixToFamilyNames(string given, string family, string expected) =>
            AssertResults((ref string g, ref string f, Random _) => NameWordErrors.TryMoveSuffix(ref g, ref f), given, family, expected);

        [TestMethod]
        [DataRow("Ana", "Garcia Lopez", "Ana Garcia|Lopez")]
        [DataRow("Ana", "Garcia-Lopez", "Ana Garcia|Lopez")]
        [DataRow("José", "de la Cruz Ruiz", "José de la Cruz|Ruiz")]
        [DataRow("Ana", "van der Berg", "")]
        [DataRow("Ana", "Lopez", "")]
        public void MovesFirstSurnameToGivenNames(string given, string family, string expected) =>
            AssertResults((ref string g, ref string f, Random _) => NameWordErrors.TryMoveFirstSurname(ref g, ref f), given, family, expected);

        [TestMethod]
        [DataRow("Mary Ann", "Smith", "Ann Mary|Smith")]
        [DataRow("Mary", "Garcia Lopez", "Mary|Lopez Garcia")]
        [DataRow("Mary Ann", "Garcia Lopez", "Ann Mary|Garcia Lopez;Mary Ann|Lopez Garcia")]
        [DataRow("John Michael Jr.", "Smith", "Michael John Jr.|Smith")]
        [DataRow("John Jr.", "Smith", "")]
        [DataRow("James james", "van der Berg", "")]
        public void SwapsTwoNamesInAField(string given, string family, string expected) =>
            AssertResults(NameWordErrors.TrySwapWords, given, family, expected);

        [TestMethod]
        [DataRow("Mary Ann", "Smith", "Smith|Mary Ann")]
        [DataRow("James", "james", "")]
        [DataRow("", "Smith", "")]
        public void SwapsGivenAndFamilyNames(string given, string family, string expected) =>
            AssertResults((ref string g, ref string f, Random _) => NameWordErrors.TrySwapFields(ref g, ref f), given, family, expected);

        [TestMethod]
        public void AddsAMiddleNameToASingleGivenName() {
            var random = new Random(1);
            string given = "Abd al-Karim";
            Assert.IsTrue(NameWordErrors.TryAddMiddleName(ref given, random));
            StringAssert.StartsWith(given, "Abd al-Karim ");
            string added = given;
            Assert.IsFalse(NameWordErrors.TryAddMiddleName(ref given, random));
            Assert.AreEqual(added, given);
        }

        // Runs an error many times and compares the different results, written "given|family;given|family". No expected
        // result means the error can't be made and must change nothing.
        private static void AssertResults(NameError error, string given, string family, string expected) {
            var random = new Random(1);
            string[] results = Enumerable.Range(0, Trials).Select(_ => {
                (string g, string f) = (given, family);
                bool made = error(ref g, ref f, random);
                Assert.AreEqual(expected.Length > 0, made);
                return $"{g}|{f}";
            }).Distinct().ToArray();
            CollectionAssert.AreEquivalent(expected.Length > 0 ? expected.Split(';') : [$"{given}|{family}"], results);
        }
    }
}
