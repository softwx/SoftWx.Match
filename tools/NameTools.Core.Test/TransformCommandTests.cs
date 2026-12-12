// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match {
    [TestClass]
    public sealed class TransformCommandTests {
        [TestMethod]
        public void ApplyRunsEachStage() {
            var r = NameTransform.Apply("María Portillo-Gómez", NamePart.Full);
            Assert.AreEqual("maria portillo gomez", r.Normalized);
            Assert.AreEqual("maria portillo gomez", r.Standardized);
            CollectionAssert.AreEqual(new[] { "maria", "portillo", "gomez" }, (string[])r.Words);
            CollectionAssert.AreEqual(new[] { "maria", "portilo", "gomes" }, (string[])r.SimplifiedWords);
        }

        [TestMethod]
        public void FamilyPartJoinsParticlesButFullNameDoesNot() {
            CollectionAssert.AreEqual(new[] { "delacruz" }, (string[])NameTransform.Apply("De La Cruz", NamePart.Family).Words);
            CollectionAssert.AreEqual(new[] { "de", "la", "cruz" }, (string[])NameTransform.Apply("De La Cruz", NamePart.Full).Words);
        }

        [TestMethod]
        public void ApplyTreatsNullAsEmpty() {
            var r = NameTransform.Apply(null, NamePart.Given);
            Assert.AreEqual("", r.Text);
            Assert.AreEqual(0, r.Words.Count);
        }

        [TestMethod]
        public void FullNameShowsFourLines() {
            CollectionAssert.AreEqual(new[] {
                    "full name=María Portillo-Gómez",
                    "normalized=maria portillo gomez",
                    "standardized=maria portillo gomez",
                    "simplifiedWords=maria, portilo, gomes" },
                Output("María Portillo-Gómez"));
        }

        [TestMethod]
        public void EachFullNameIsTransformedSeparately() {
            CollectionAssert.AreEqual(new[] {
                    "full name=María Gómez",
                    "normalized=maria gomez",
                    "standardized=maria gomez",
                    "simplifiedWords=maria, gomes",
                    "full name=De La Cruz",
                    "normalized=de la cruz",
                    "standardized=de la cruz",
                    "simplifiedWords=de, la, krus" },
                Output("María Gómez", "De La Cruz"));
        }

        [TestMethod]
        public void GivenAndFamilyNamesAreShownSeparatelyInOrder() {
            CollectionAssert.AreEqual(new[] {
                    "given=Robert John",
                    "normalized=robert john",
                    "standardized=robert john",
                    "simplifiedWords=robert, jon",
                    "given=Mary Anne",
                    "normalized=mary anne",
                    "standardized=mary anne",
                    "simplifiedWords=mary, ane",
                    "family=Dela Cruz",
                    "normalized=dela cruz",
                    "standardized=delacruz",
                    "simplifiedWords=delakrus",
                    "given=John Henry",
                    "normalized=john henry",
                    "standardized=john henry",
                    "simplifiedWords=jon, henry" },
                Output("-gRobert John", "-gMary Anne", "-fDela Cruz", "-gJohn Henry"));
        }

        [TestMethod]
        public void GivenNameAlone() {
            CollectionAssert.AreEqual(new[] {
                    "given=Łucja",
                    "normalized=lucja",
                    "standardized=lucja",
                    "simplifiedWords=lukja" },
                Output("-gŁucja"));
        }

        [TestMethod]
        public void FullAndPartNamesCanBeMixed() {
            Assert.IsTrue(TransformCommand.TryParse(["Ana Lin", "-fSmith", "Bo"], out var request, out _));
            CollectionAssert.AreEqual(new[] {
                    new TransformName(NamePart.Full, "Ana Lin"),
                    new TransformName(NamePart.Family, "Smith"),
                    new TransformName(NamePart.Full, "Bo") },
                (List<TransformName>)request.Names);
        }

        [TestMethod]
        public void OptionValuesCanBeAttachedSeparateOrLong() {
            foreach (string[] args in new[] {
                    new[] { "-gMary Ann", "-fSmith" },
                    new[] { "-g", "Mary Ann", "-f", "Smith" },
                    new[] { "--given", "Mary Ann", "--family=Smith" } }) {
                Assert.IsTrue(TransformCommand.TryParse(args, out var request, out string? error), error);
                CollectionAssert.AreEqual(new[] {
                        new TransformName(NamePart.Given, "Mary Ann"),
                        new TransformName(NamePart.Family, "Smith") },
                    (List<TransformName>)request.Names);
            }
        }

        [TestMethod]
        public void InvalidArgumentsFail() {
            Assert.IsFalse(TransformCommand.TryParse(["-g"], out _, out string? error));
            StringAssert.Contains(error, "needs a name");
            Assert.IsFalse(TransformCommand.TryParse(["-g", "-fSmith"], out _, out error), "An empty -g\"\" reaches the program as a bare -g.");
            StringAssert.Contains(error, "needs a name");
            Assert.IsFalse(TransformCommand.TryParse(["-v"], out _, out error));
            StringAssert.Contains(error, "Unknown option");
        }

        [TestMethod]
        public void NoArgumentsAsksForLines() {
            Assert.IsTrue(TransformCommand.TryParse([], out var request, out _));
            Assert.AreEqual(0, request.Names.Count);
            Assert.IsTrue(TransformCommand.TryParse(["--help"], out request, out _));
            Assert.IsTrue(request.Help);
        }

        [TestMethod]
        public void EmptyNameShowsEmptyStages() {
            CollectionAssert.AreEqual(new[] { "full name=...", "normalized=", "standardized=", "simplifiedWords=" }, Output("..."));
        }

        [TestMethod]
        public void PlainLineIsOneFullName() {
            Assert.IsTrue(TransformCommand.TryParseLine("  María Portillo-Gómez ", out var request, out _));
            CollectionAssert.AreEqual(new[] { new TransformName(NamePart.Full, "María Portillo-Gómez") },
                (List<TransformName>)request.Names);
        }

        [TestMethod]
        public void LineWithOptionsOrQuotesIsParsedLikeACommandLine() {
            Assert.IsTrue(TransformCommand.TryParseLine("-g\"Mary Ann\" -f Smith", out var request, out _));
            CollectionAssert.AreEqual(new[] {
                    new TransformName(NamePart.Given, "Mary Ann"),
                    new TransformName(NamePart.Family, "Smith") },
                (List<TransformName>)request.Names);
            Assert.IsTrue(TransformCommand.TryParseLine("\"Ana Lin\" \"Bo Smith\"", out request, out _));
            Assert.AreEqual(2, request.Names.Count);
            Assert.IsTrue(TransformCommand.TryParseLine("   ", out request, out _));
            Assert.AreEqual(0, request.Names.Count);
        }

        [TestMethod]
        public void SplitLineHandlesQuotes() {
            CollectionAssert.AreEqual(new[] { "-gMary Ann", "-f", "De La Cruz" },
                (List<string>)TransformCommand.SplitLine("  -g\"Mary Ann\"  -f \"De La Cruz\" "));
            Assert.AreEqual(0, TransformCommand.SplitLine("   ").Count);
        }

        private static List<string> Output(params string[] args) {
            Assert.IsTrue(TransformCommand.TryParse(args, out var request, out string? error), error);
            return (List<string>)TransformCommand.Format(TransformCommand.Run(request));
        }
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
