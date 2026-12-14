// Copyright © 2015-2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SoftWx.Match.Test {
    [TestClass]
    public class TransformTest {
        [TestMethod]
        public void SimplifiedWordShouldHandleNullEmptyAndShortInputs() {
            Assert.IsNull(Transform.SimplifiedWord((string?)null));
            Assert.AreEqual(string.Empty, Transform.SimplifiedWord(string.Empty));
            Assert.AreEqual("a", "a".SimplifiedWord());
            Assert.AreEqual("al", "al".SimplifiedWord());
            Assert.AreEqual("lee", "lee".SimplifiedWord());
            Assert.AreEqual("ben", "ben".SimplifiedWord());
            Assert.AreEqual("sam", "sam".SimplifiedWord());
            Assert.AreEqual("sim", "cim".SimplifiedWord());
            Assert.AreEqual("kim", "kim".SimplifiedWord());
        }

        [TestMethod]
        public void SimplifiedWordShouldReturnSameStringInstanceWhenUnchanged() {
            string[] unchanged = ["sara", "erik", "paul", "rose", "james", "nikole", "lisa", "maria", "mary"];
            foreach (string word in unchanged) {
                string? result = word.SimplifiedWord();
                Assert.AreSame(word, result, $"Expected unchanged instance for '{word}'");
            }
        }

        [TestMethod]
        public void SimplifiedWordShouldPassThroughNonLowercaseAsciiCharactersSafely() {
            Assert.AreEqual("12345", "12345".SimplifiedWord());
            Assert.AreEqual("o'brien", "o'brien".SimplifiedWord());
            Assert.AreEqual("a-b", "a-b".SimplifiedWord());
            Assert.AreEqual("ABC", "ABC".SimplifiedWord());
        }

        [TestMethod]
        [DataRow("jacqueline", "jackeline")]
        [DataRow("jacquelyn", "jackelyn")]
        [DataRow("catherine", "katherine")]
        [DataRow("michelle", "michele")]
        [DataRow("nicholas", "nicolas")]
        [DataRow("nicholas", "nickolas")]
        [DataRow("christopher", "kristopher")]
        [DataRow("christina", "kristina")]
        [DataRow("mackenzie", "mckenzie")]
        [DataRow("mackenzie", "makenzie")]
        [DataRow("stephanie", "stefanie")]
        [DataRow("tiffany", "tiffani")]
        [DataRow("sydney", "sidney")]
        [DataRow("francis", "frances")]
        [DataRow("danny", "dani")]
        [DataRow("sarah", "sara")]
        [DataRow("jonathan", "johnathan")]
        [DataRow("joanna", "johanna")]
        [DataRow("philip", "phillip")]
        [DataRow("matthew", "mathew")]
        [DataRow("gonzalez", "gonzales")]
        [DataRow("larson", "larsen")]
        [DataRow("olson", "olsen")]
        [DataRow("hansen", "hanson")]
        [DataRow("connor", "conner")]
        [DataRow("dylan", "dillon")]
        [DataRow("tyler", "tylor")]
        [DataRow("schmidt", "schmit")]
        [DataRow("moore", "mure")]
        [DataRow("louis", "luis")]
        [DataRow("ricci", "ricky")]
        [DataRow("green", "greene")]
        [DataRow("sweet", "sweete")]
        public void SimplifiedWordShouldMergeBaselineCohesiveVariants(string word1, string word2) {
            Assert.AreEqual(word1.SimplifiedWord(), word2.SimplifiedWord(), $"Expected '{word1}' and '{word2}' to share a bucket");
        }

        [TestMethod]
        // ae -> ai
        [DataRow("shay", "shae")]
        [DataRow("mikayla", "mikaela")]
        [DataRow("brayden", "braeden")]
        [DataRow("kaylynn", "kaelyn")]
        [DataRow("jayden", "jaeden")]
        [DataRow("taylor", "taelor")]
        [DataRow("renae", "renay")]
        [DataRow("janae", "janay")]
        [DataRow("mcrae", "mccray")]
        // sch -> sh
        [DataRow("fisher", "fischer")]
        [DataRow("shaffer", "schafer")]
        [DataRow("shell", "schell")]
        [DataRow("schultz", "shults")]
        [DataRow("bush", "busch")]
        [DataRow("scherer", "sherer")]
        [DataRow("bischoff", "bishoff")]
        // eigh / iegh
        [DataRow("ashley", "ashleigh")]
        [DataRow("kaylee", "kayleigh")]
        [DataRow("riley", "ryleigh")]
        [DataRow("kylie", "kyleigh")]
        [DataRow("haley", "haleigh")]
        [DataRow("hailey", "hayleigh")]
        [DataRow("raleigh", "raley")]
        [DataRow("bailey", "bayleigh")]
        [DataRow("peyton", "peighton")]
        // ei -> ie (post-ending)
        [DataRow("nielsen", "neilson")]
        [DataRow("kiera", "keira")]
        [DataRow("reilly", "rieley")]
        [DataRow("dietz", "deitz")]
        [DataRow("kiefer", "keifer")]
        [DataRow("neil", "niel")]
        [DataRow("keith", "kieth")]
        [DataRow("sierra", "seirra")]
        [DataRow("ziegler", "zeigler")]
        [DataRow("kiersten", "keirsten")]
        // [ln]t[sz] -> [ln]s
        [DataRow("kunz", "kuntz")]
        [DataRow("clements", "clemens")]
        [DataRow("schultz", "schulz")]
        [DataRow("lenz", "lentz")]
        [DataRow("lorenz", "lorentz")]
        [DataRow("heinz", "heintz")]
        // initial ge -> je (except gei-)
        [DataRow("jerry", "gerry")]
        [DataRow("gerald", "jerald")]
        [DataRow("gene", "jene")]
        [DataRow("jenna", "gena")]
        [DataRow("gentry", "jentry")]
        [DataRow("gemma", "jemma")]
        [DataRow("geisler", "giesler")]
        // unified unstressed final-syllable vowel -> 'e' (incl. 4-letter V-C-V-[rnl])
        [DataRow("allen", "alan")]
        [DataRow("allen", "allan")]
        [DataRow("allen", "allyn")]
        [DataRow("ellen", "ellyn")]
        [DataRow("evan", "evin")]
        [DataRow("erin", "eryn")]
        [DataRow("emily", "emmalee")]
        [DataRow("rachel", "rachael")]
        [DataRow("derek", "derrick")]
        [DataRow("mccormick", "mccormack")]
        [DataRow("warnock", "warnick")]
        [DataRow("malik", "malek")]
        [DataRow("tariq", "tarek")]
        [DataRow("jared", "jarod")]
        [DataRow("mohammed", "mohammad")]
        [DataRow("kennedy", "kenadee")]
        [DataRow("cassidy", "casady")]
        [DataRow("khalid", "khaled")]
        [DataRow("jeremy", "jeramy")]
        [DataRow("hyrum", "hiram")]
        [DataRow("tatum", "tatom")]
        [DataRow("marcum", "markham")]
        [DataRow("latham", "lathim")]
        [DataRow("parrott", "parrett")]
        [DataRow("barrett", "barrott")]
        [DataRow("caleb", "kalob")]
        [DataRow("jacob", "jakeb")]
        [DataRow("jessup", "jessop")]
        [DataRow("dunlap", "dunlop")]
        [DataRow("yusuf", "yousef")]
        [DataRow("shurtliff", "shurtleff")]
        // syllabic -Cle -> -Cel
        [DataRow("crystal", "krystle")]
        [DataRow("castle", "casteel")]
        [DataRow("whittle", "wittell")]
        [DataRow("chappell", "chapple")]
        [DataRow("engle", "engel")]
        [DataRow("kimball", "kimble")]
        [DataRow("nagel", "nagle")]
        [DataRow("randall", "randle")]
        [DataRow("kendall", "kendle")]
        [DataRow("mabel", "mable")]
        // final -oe -> -o
        [DataRow("munro", "munroe")]
        [DataRow("roscoe", "rosco")]
        [DataRow("renfro", "renfroe")]
        [DataRow("buffaloe", "buffalo")]
        // ied -> id (len >= 5)
        [DataRow("schneider", "schnider")]
        [DataRow("hyde", "heide")]
        [DataRow("fidler", "fiedler")]
        [DataRow("bryden", "breyden")]
        [DataRow("heider", "hyder")]
        [DataRow("widner", "weidner")]
        // Short-word -ey/-ei preserved when outLen <= 3
        [DataRow("rey", "reigh")]
        [DataRow("hei", "hey")]
        // Short-word initial z/x preserved when outLen <= 3 (internal z-variants still merge)
        [DataRow("zhu", "zhou")]
        [DataRow("zack", "zakk")]
        [DataRow("zook", "zuck")]
        public void SimplifiedWordShouldMergeImprovedCohesiveVariants(string word1, string word2) {
            Assert.AreEqual(word1.SimplifiedWord(), word2.SimplifiedWord(), $"Expected '{word1}' and '{word2}' to share a bucket");
        }

        [TestMethod]
        // Fixed baseline over-merges
        [DataRow("carl", "carol")]
        [DataRow("brian", "bryn")]
        [DataRow("corn", "corrin")]
        [DataRow("fern", "ferrin")]
        [DataRow("born", "boren")]
        [DataRow("orion", "orrin")]
        [DataRow("callahan", "callen")]
        [DataRow("abraham", "abram")]
        [DataRow("mahan", "mann")]
        [DataRow("ingraham", "ingram")]
        [DataRow("shanahan", "shannon")]
        [DataRow("sahara", "sarah")]
        [DataRow("kelleher", "keller")]
        [DataRow("graham", "gram")]
        [DataRow("schell", "scholl")]
        // Distinct names that must remain separate
        [DataRow("katie", "kathy")]
        [DataRow("ruth", "root")]
        [DataRow("shaffer", "shaver")]
        [DataRow("witt", "wight")]
        [DataRow("bright", "britt")]
        [DataRow("christine", "kristen")]
        [DataRow("christine", "christian")]
        [DataRow("jones", "jonas")]
        [DataRow("gill", "jill")]
        [DataRow("leigh", "lehi")]
        [DataRow("barber", "barbre")]
        [DataRow("michael", "michelle")]
        [DataRow("michael", "mitchell")]
        [DataRow("kyle", "kiel")]
        [DataRow("allen", "ellen")]
        // Short 3-letter -ye vs -ey kept separate (ei -> ie guarded by outLen > 3)
        [DataRow("dye", "dey")]
        [DataRow("nye", "ney")]
        [DataRow("rye", "rey")]
        [DataRow("liegh", "ley")]
        // Short-output initial z/x kept separate from s (outLen <= 3)
        [DataRow("sam", "zahm")]
        [DataRow("san", "zahn")]
        [DataRow("su", "xu")]
        [DataRow("zhu", "shu")]
        [DataRow("see", "zee")]
        [DataRow("zoe", "soe")]
        public void SimplifiedWordShouldKeepDistinctWordsSeparate(string word1, string word2) {
            Assert.AreNotEqual(word1.SimplifiedWord(), word2.SimplifiedWord(), $"Expected '{word1}' and '{word2}' to stay separate");
        }

        [TestMethod]
        public void SimplifiedWordShouldProduceExpectedKeysForRepresentativeWords() {
            Assert.AreEqual("alen", "allen".SimplifiedWord());
            Assert.AreEqual("karel", "carol".SimplifiedWord());
            Assert.AreEqual("karl", "carl".SimplifiedWord());
            Assert.AreEqual("brien", "brian".SimplifiedWord());
            Assert.AreEqual("brin", "bryn".SimplifiedWord());
            Assert.AreEqual("michel", "michael".SimplifiedWord());
            Assert.AreEqual("mikel", "mikael".SimplifiedWord());
            Assert.AreEqual("mishel", "michelle".SimplifiedWord());
            Assert.AreEqual("kristel", "crystal".SimplifiedWord());
            Assert.AreEqual("ashly", "ashleigh".SimplifiedWord());
            Assert.AreEqual("shnider", "schneider".SimplifiedWord());
            Assert.AreEqual("kalahen", "callahan".SimplifiedWord());
            Assert.AreEqual("abrahem", "abraham".SimplifiedWord());
            Assert.AreEqual("fransus", "francis".SimplifiedWord());
            Assert.AreEqual("fransus", "frances".SimplifiedWord());
            Assert.AreEqual("aleksander", "alexander".SimplifiedWord());
            Assert.AreEqual("jakeline", "jacqueline".SimplifiedWord());
            Assert.AreEqual("saver", "xavier".SimplifiedWord());
            Assert.AreEqual("giesler", "geisler".SimplifiedWord());
            Assert.AreEqual("giesler", "giesler".SimplifiedWord());
            Assert.AreEqual("strud", "stroud".SimplifiedWord());
        }

        [TestMethod]
        public void SimplifiedWordShouldReadCharRepeatedAfterHAsNewChar() {
            // Only the 'h's after a char are skipped, so a repeat of the char after them is kept
            Assert.AreEqual("fpt", "pphpt".SimplifiedWord());
            Assert.AreEqual("fp", "pphp".SimplifiedWord());
            Assert.AreEqual("sksa", "xhxa".SimplifiedWord());
            // An immediate repeat of the h-pair still collapses
            Assert.AreEqual("f", "phph".SimplifiedWord());
            Assert.AreEqual("fe", "phphe".SimplifiedWord());
        }

        [TestMethod]
        public void SimplifiedWordShouldHandleLongAndExpandingInputsViaArrayPool() {
            // Scratch need (output + ending-rewrite room) exceeds the 512-char per-thread buffer
            string longWord = "sch" + new string('b', 300) + "eigh";
            string? simplified = longWord.SimplifiedWord();
            Assert.AreEqual("shby", simplified);

            // Worst-case expansion: alternating "ax" expands each 'x' to "ks" (1.5x length)
            char[] alt = new char[300];
            for (int i = 0; i < alt.Length; i++) {
                alt[i] = (i % 2 == 0) ? 'a' : 'x';
            }
            string expanding = new string(alt);
            string? expandedResult = expanding.SimplifiedWord();
            Assert.IsNotNull(expandedResult);
            Assert.IsTrue(expandedResult!.Length > expanding.Length);
            Assert.IsTrue(expandedResult.StartsWith("aksaks", StringComparison.Ordinal));
        }

        [TestMethod]
        public void SimplifiedWordSpanAndTryOverloadsShouldMatchStringOverload() {
            string[] words = [
                "", "a", "al", "lee", "carl", "carol", "allen", "alan", "ashleigh", "michael",
                "mikael", "jacqueline", "schneider", "chapple", "munroe", "geisler", "callahan",
                "alexander", "xavier", "schultz", "nielsen", "mohammed", "kennedy"
            ];

            Span<char> buf = stackalloc char[64];
            Span<char> sliceBuf = stackalloc char[64];
            foreach (string w in words) {
                string expected = w.SimplifiedWord()!;
                string fromSpan = w.AsSpan().SimplifiedWord();
                Assert.AreEqual(expected, fromSpan, $"Span mismatch for '{w}'");

                bool ok = Transform.TrySimplifiedWord(w.AsSpan(), buf, out int written);
                Assert.IsTrue(ok, $"TrySimplifiedWord failed for '{w}'");
                Assert.AreEqual(expected, new string(buf.Slice(0, written)), $"TrySimplifiedWord mismatch for '{w}'");

                // Exact-fit buffer must succeed
                Span<char> exact = sliceBuf.Slice(0, expected.Length);
                Assert.IsTrue(Transform.TrySimplifiedWord(w.AsSpan(), exact, out int exactWritten));
                Assert.AreEqual(expected.Length, exactWritten);
                Assert.AreEqual(expected, new string(exact));

                // Buffer 1 char too small must return false with charsWritten == 0
                if (expected.Length > 0) {
                    Span<char> tooSmall = sliceBuf.Slice(0, expected.Length - 1);
                    Assert.IsFalse(Transform.TrySimplifiedWord(w.AsSpan(), tooSmall, out int failWritten));
                    Assert.AreEqual(0, failWritten);
                }
            }

            // Slicing a word out of a multi-word string avoids substring allocation
            ReadOnlySpan<char> fullName = "christopher schneider".AsSpan();
            Assert.AreEqual("kristofer", fullName.Slice(0, 11).SimplifiedWord());
            Assert.AreEqual("shnider", fullName.Slice(12).SimplifiedWord());

            // Oversized span (> 256 chars)
            string longWord = "mc" + new string('b', 280) + "eigh";
            Assert.AreEqual("makby", longWord.AsSpan().SimplifiedWord());
            Assert.IsTrue(Transform.TrySimplifiedWord(longWord.AsSpan(), buf, out int longWritten));
            Assert.AreEqual("makby", new string(buf.Slice(0, longWritten)));
        }

        [TestMethod]
        public void SimplifiedWordShouldBeThreadSafe() {
            string[] words = [
                "jacqueline", "ashleigh", "schneider", "chapple", "callahan",
                "mackenzie", "alexander", "christopher", "mohammed", "nielsen"
            ];
            string[] expected = new string[words.Length];
            for (int i = 0; i < words.Length; i++) {
                expected[i] = words[i].SimplifiedWord()!;
            }

            Parallel.For(0, 2000, iter => {
                int idx = iter % words.Length;
                Assert.AreEqual(expected[idx], words[idx].SimplifiedWord());
                Span<char> dst = stackalloc char[32];
                Assert.IsTrue(Transform.TrySimplifiedWord(words[idx].AsSpan(), dst, out int written));
                Assert.AreEqual(expected[idx], new string(dst.Slice(0, written)));
            });
        }

        [TestMethod]
        public void NormalizeStringShouldHandleNullEmptyAndWhitespaceInputs() {
            Assert.IsNull(Transform.NormalizeString((string?)null));
            Assert.AreEqual(string.Empty, Transform.NormalizeString(string.Empty));
            Assert.AreEqual(string.Empty, "   \t\r\n  ".NormalizeString());
            Assert.AreEqual(string.Empty, "---...///".NormalizeString());
            Assert.AreEqual(string.Empty, "'''\"\"\"!!!".NormalizeString());
        }

        [TestMethod]
        public void NormalizeStringShouldReturnSameStringInstanceWhenUnchanged() {
            string[] unchanged = ["john smith", "123 main st", "obrien", "a", "иван петров", "佐々木 太郎"];
            foreach (string text in unchanged) {
                Assert.AreSame(text, text.NormalizeString(), $"Expected unchanged instance for '{text}'");
            }
        }

        [TestMethod]
        public void NormalizeStringShouldRejectInvalidDigitHandling() {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => "abc".NormalizeString(digitHandling: (DigitHandling)99));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Transform.NormalizeString((string?)null, digitHandling: (DigitHandling)(-1)));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => "abc".AsSpan().NormalizeString(digitHandling: (DigitHandling)99));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => {
                Span<char> dst = stackalloc char[16];
                Transform.TryNormalizeString("abc".AsSpan(), dst, out _, digitHandling: (DigitHandling)99);
            });
        }

        [TestMethod]
        [DataRow("  John   Smith  ", "john smith")]
        [DataRow("O'Brien", "obrien")]
        [DataRow("O\u2019Brien", "obrien")]
        [DataRow("D\u2018Angelo", "dangelo")]
        [DataRow("John \"Jack\" Smith", "john jack smith")]
        [DataRow("O\"Brien", "obrien")]
        [DataRow("Jean-Luc Picard", "jean luc picard")]
        [DataRow("Jean\u2013Luc\u2014Picard", "jean luc picard")]
        [DataRow("John\u00A0Smith", "john smith")]
        [DataRow("St. John", "st john")]
        [DataRow("St.John", "st john")]
        [DataRow("J.R. Smith, Jr.", "j r smith jr")]
        [DataRow("N. Main St.", "n main st")]
        [DataRow("123 Oak St., Apt #4B", "123 oak st apt 4b")]
        [DataRow("Smith;Jones\\Brown|White^Black", "smith jones brown white black")]
        [DataRow("Smith & Jones (LLC) [US] {2026}", "smith jones llc us 2026")]
        [DataRow("John\0Smith\t\n\v\f\r\u001BJr", "john smith jr")]
        [DataRow("Hello!World", "helloworld")]
        [DataRow("Jo\u200Bhn\uFEFFSm\u00ADith", "johnsmith")]
        [DataRow("Smith\u00B7Jones\u2022Brown", "smith jones brown")]
        [DataRow("\u00ABJohn\u00BB \u00A1Hola!\u00BF", "john hola")]
        [DataRow("\uFF2A\uFF4F\uFF48\uFF4E\uFF0C\uFF33\uFF4D\uFF49\uFF54\uFF48", "john smith")]
        public void NormalizeStringShouldNormalizePunctuationAndWhitespace(string input, string expected) {
            Assert.AreEqual(expected, input.NormalizeString());
        }

        [TestMethod]
        [DataRow("José Muñoz", "jose munoz")]
        [DataRow("René François", "rene francois")]
        [DataRow("Müller Schröder", "muller schroder")]
        [DataRow("Weiß Strauß", "weiss strauss")]
        [DataRow("WEI\u1E9E", "weiss")]
        [DataRow("Æther Cœur", "aether coeur")]
        [DataRow("Søren Kierkegaard", "soren kierkegaard")]
        [DataRow("Łukasz Paweł", "lukasz pawel")]
        [DataRow("Đorđe Đặng", "dorde dang")]
        [DataRow("Þór Guðmundsson", "thor gudmundsson")]
        [DataRow("İstanbul Dıyarbakır", "istanbul diyarbakir")]
        [DataRow("e\u0301", "e")]
        [DataRow("\uFB01le \uFB02ow \uFB03ce \uFB04e \uFB00", "file flow ffice ffle ff")]
        [DataRow("Иван John", "иван john")]
        // Latin letters spelled as names using them are usually written in English
        [DataRow("Əliyev Həsən Məmmədov", "aliyev hasan mammadov")]
        [DataRow("Ŋaanga Beŋmali", "ngaanga bengmali")]
        [DataRow("Ɛmer Kɔfi Ɔsei", "emer kofi osei")]
        [DataRow("Maniƶa Ƶak", "maniza zak")]
        [DataRow("Ɓello Ɗanjuma Ƙabir Ƴusuf", "bello danjuma kabir yusuf")]
        [DataRow("Ĳsbrand Bĳl", "ijsbrand bijl")]
        [DataRow("Ŀluís Coŀlell", "lluis collell")]
        [DataRow("Kaſper ſchmidt", "kasper schmidt")]
        [DataRow("Kĸuk ŉ", "kquk n")]
        [DataRow("Ǆakula ǅakula ǆakula Ǳ ǲ ǳ", "dzakula dzakula dzakula dz dz dz")]
        [DataRow("Ǉubica ǈubica ǉubica Ǌegoš ǋegoš ǌegoš", "ljubica ljubica ljubica njegos njegos njegos")]
        // The saltillo, a letter that looks like an apostrophe, is deleted like one
        [DataRow("D\uA78Bambregio D\uA78Cambregio", "dambregio dambregio")]
        // Catalan "l·l" stays one word; a middle dot elsewhere separates words
        [DataRow("Col·lell PARAL·LEL Joan·Pere l·a", "collell parallel joan pere l a")]
        public void NormalizeStringShouldFoldUnicodeToEnglishChars(string input, string expected) {
            Assert.AreEqual(expected, input.NormalizeString());
        }

        [TestMethod]
        public void NormalizeStringShouldFoldAccentsAndKeepOtherScripts() {
            // Precomposed and decomposed accents fold to the same ASCII letters
            string? precomposed = "José Muñoz".NormalizeString();
            string? decomposed = "Jose\u0301 Mun\u0303oz".NormalizeString();
            Assert.AreEqual("jose munoz", precomposed);
            Assert.AreEqual(precomposed, decomposed);

            // Letters of other scripts are kept and lowercased; punctuation, whitespace, and digits are still normalized
            Assert.AreEqual("иван петров", "  Иван-Петров  ".NormalizeString());
            Assert.AreEqual("νικοσ", "Νίκος!".NormalizeString());
            Assert.AreEqual("muller weiss", "Müller; Weiß".NormalizeString());
            Assert.AreEqual("obrien", "O'Brien".NormalizeString());
            Assert.AreEqual("jose 42", "José #42".NormalizeString(DigitHandling.Keep));
            Assert.AreEqual("jose", "José #42".NormalizeString(DigitHandling.Remove));
        }

        [TestMethod]
        // Greek, Cyrillic, Hebrew, and Arabic marks are dropped; Greek final sigma folds to sigma
        [DataRow("ΝΙΚΟΣ Νίκος", "νικοσ νικοσ")]
        [DataRow("Ёлкин Йошкар", "елкин иошкар")]
        [DataRow("מֹשֶׁה כֹּהֵן", "משה כהן")]
        [DataRow("أحمد إبراهيم آدم", "احمد ابراهيم ادم")]
        // Marks of other scripts are kept
        [DataRow("देवनागरी", "देवनागरी")]
        [DataRow("がぎ", "がぎ")]
        [DataRow("สมชาย", "สมชาย")]
        // Kept marks and Hangul jamo are recomposed after Form D, so the output is in composed form
        [DataRow("김민준 か\u3099", "김민준 が")]
        // A mark not following a kept letter is dropped
        [DataRow("и\u0301a\u0301 \u0301", "иa")]
        [DataRow("\u0301a \u0301\u0301", "a")]
        [DataRow("देव a\u093F -\u093F", "देव a")]
        // Marks on full-width ASCII letters are dropped; several marks on a kept letter are all kept
        [DataRow("\uFF21\u0301", "a")]
        [DataRow("\u0915\u093C\u093F", "\u0915\u093C\u093F")]
        // Unicode noncharacters are deleted, with any marks on them
        [DataRow("a\uFFFE\u0301b \uFDD0 \uFFFF", "ab")]
        [DataRow("a\U0001FFFE\U0001FFFF\u0301b \U0010FFFF", "ab")]
        // Leaders and ellipses separate words like ASCII "..."
        [DataRow("a\u2026b\u2025c\u2024d", "a b c d")]
        // Letters outside the Basic Multilingual Plane are kept; emoji and other symbols are deleted
        [DataRow("𠀀𠀁 x😀y", "𠀀𠀁 xy")]
        // Modifier letters used as apostrophes or for ayn/hamza are deleted, as is the Arabic tatweel;
        // other modifier letters are kept (Japanese iteration mark and long vowel mark)
        [DataRow("ʿAbd al-Raḥmān", "abd al rahman")]
        [DataRow("Hawaiʻi Ukraïnaʼ", "hawaii ukraina")]
        [DataRow("محـمد", "محمد")]
        [DataRow("佐々木 ルーシー", "佐々木 ルーシー")]
        // Word separators of other major scripts become a space
        [DataRow("محمد،علي؛حسن؟عمر۔زيد", "محمد علي حسن عمر زيد")]
        [DataRow("राम।श्याम॥गीता", "राम श्याम गीता")]
        [DataRow("ジョン・スミス 山田、太郎。【花子】ﾀﾛｳ･ﾔﾏﾀﾞ", "ジョン スミス 山田 太郎 花子 ﾀﾛｳ ﾔﾏﾀﾞ")]
        [DataRow("ተስፋዬ፡ገብረ።ሀ", "ተስፋዬ ገብረ ሀ")]
        [DataRow("בן־גוריון", "בן גוריון")]
        // Latin letters with no ASCII fold are kept
        [DataRow("Ʒaʒa", "ʒaʒa")]
        public void NormalizeStringShouldKeepLettersOfAllScripts(string input, string expected) {
            Assert.AreEqual(expected, input.NormalizeString());
        }

        [TestMethod]
        public void NormalizeStringShouldDeleteCharsThatUnicodeNormalizationRejects() {
            // U+FFFE (a byte-swapped byte order mark), which string.Normalize rejects like unpaired surrogates
            Assert.AreEqual("ab x", "a\uFFFEb x\uFFFE".NormalizeString());
            Assert.AreEqual("ab", "a\uFFFE\uD800b".NormalizeString());
            Assert.AreEqual("ab x", "a\uD800b x\uDC00".NormalizeString());
            Assert.AreEqual(string.Empty, "\uDC00\uD800".NormalizeString());
            Assert.AreEqual("ab x", "a\uD800b x\uDC00".AsSpan().NormalizeString());
            Span<char> destination = stackalloc char[16];
            Assert.IsTrue(Transform.TryNormalizeString("a\uD800b x\uDC00", destination, out int written));
            Assert.AreEqual("ab x", destination.Slice(0, written).ToString());
        }

        [TestMethod]
        public void NormalizeStringShouldKeepNonAsciiDigitsInEveryDigitHandlingMode() {
            foreach (DigitHandling mode in Enum.GetValues<DigitHandling>()) {
                Assert.AreEqual("٣٤ ३४", "٣٤ ३४".NormalizeString(mode), mode.ToString());
            }
            Assert.AreEqual("jose ٣", "José #42 ٣".NormalizeString(DigitHandling.Remove));
            Assert.AreEqual("jose olzeasgtbg ٣", "José 0123456789 ٣".NormalizeString(DigitHandling.AllToLetters));
        }

        [TestMethod]
        public void StandardizeNameAndSimplifiedWordShouldPassOtherScriptsThrough() {
            Assert.AreEqual("иван дела круз", "иван дела круз".StandardizeName());
            Assert.AreEqual("abdul rahman петров", "abd al rahman петров".StandardizeName());
            Assert.AreEqual("佐々木", "佐々木".SimplifiedWord());
            Assert.AreEqual("иван", "иван".SimplifiedWord());
        }

        [TestMethod]
        public void NormalizeStringShouldApplyAllDigitHandlingModes() {
            Assert.AreEqual("123 main st", "123 Main St.".NormalizeString(digitHandling: DigitHandling.Keep));
            Assert.AreEqual("main st", "123 Main St.".NormalizeString(digitHandling: DigitHandling.Remove));
            Assert.AreEqual("john", "John 2".NormalizeString(digitHandling: DigitHandling.Remove));
            Assert.AreEqual("john", "2 John".NormalizeString(digitHandling: DigitHandling.Remove));
            Assert.AreEqual("john smith", "John 2 Smith".NormalizeString(digitHandling: DigitHandling.Remove));

            // CommonTypos: 0->o, 1->l, other digits deleted
            Assert.AreEqual("john lopez", "J0hn 10pez".NormalizeString(digitHandling: DigitHandling.CommonTypos));
            Assert.AreEqual("john smith", "J0hn 23456789 Smith".NormalizeString(digitHandling: DigitHandling.CommonTypos));
            Assert.AreEqual("william", "Wi11iam".NormalizeString(digitHandling: DigitHandling.CommonTypos));

            // AllToLetters: 0->o, 1->l, 2->z, 3->e, 4->a, 5->s, 6->g, 7->t, 8->b, 9->g
            Assert.AreEqual("olzeasgtbg", "0123456789".NormalizeString(digitHandling: DigitHandling.AllToLetters));
            Assert.AreEqual("elizabeth", "31i24837h".NormalizeString(digitHandling: DigitHandling.AllToLetters));
        }

        [TestMethod]
        public void NormalizeStringShouldHandleLongAndExpandingInputsViaArrayPool() {
            // Oversized ASCII (> 512 chars, the per-thread buffer length)
            string longAscii = "  " + new string('A', 600) + "---" + new string('B', 100) + "  ";
            Assert.AreEqual(new string('a', 600) + " " + new string('b', 100), longAscii.NormalizeString());

            // Oversized expanding ligatures (each U+FB03 -> "ffi", 3x expansion, > 512 chars)
            string ligatures = new string('\uFB03', 200);
            string? result = ligatures.NormalizeString();
            Assert.IsNotNull(result);
            Assert.AreEqual(600, result!.Length);
            Assert.IsTrue(result.StartsWith("ffiffiffi", StringComparison.Ordinal));
        }

        [TestMethod]
        public void NormalizeStringSpanAndTryOverloadsShouldMatchStringOverload() {
            string[] samples = [
                "", "   ", "O'Brien", "  José-Muñoz, Jr.  ", "Weiß Strauß",
                "123 Oak St., Apt #4B", "J0hn 10pez 99", "Иван-Петров", "e\u0301", "\uFB03ce"
            ];
            DigitHandling[] modes = [
                DigitHandling.Keep, DigitHandling.Remove, DigitHandling.CommonTypos, DigitHandling.AllToLetters
            ];

            Span<char> buf = stackalloc char[128];
            Span<char> sliceBuf = stackalloc char[128];
            foreach (string s in samples) {
                foreach (DigitHandling mode in modes) {
                    string expected = s.NormalizeString(mode)!;
                    string fromSpan = s.AsSpan().NormalizeString(mode);
                    Assert.AreEqual(expected, fromSpan, $"Span mismatch for '{s}' ({mode})");

                    bool ok = Transform.TryNormalizeString(s.AsSpan(), buf, out int written, mode);
                    Assert.IsTrue(ok);
                    Assert.AreEqual(expected, new string(buf.Slice(0, written)));

                    // Exact-fit buffer must succeed
                    Span<char> exact = sliceBuf.Slice(0, expected.Length);
                    Assert.IsTrue(Transform.TryNormalizeString(s.AsSpan(), exact, out int exactWritten, mode));
                    Assert.AreEqual(expected.Length, exactWritten);
                    Assert.AreEqual(expected, new string(exact));

                    // Buffer 1 char too small must fail with charsWritten == 0
                    if (expected.Length > 0) {
                        Span<char> tooSmall = sliceBuf.Slice(0, expected.Length - 1);
                        Assert.IsFalse(Transform.TryNormalizeString(s.AsSpan(), tooSmall, out int failWritten, mode));
                        Assert.AreEqual(0, failWritten);
                    }
                }
            }
        }

        [TestMethod]
        public void NormalizeStringShouldBeThreadSafe() {
            string[] samples = [
                "José O'Brien-Muñoz", "123 Oak St., Apt #4B", "Müller Weiß",
                "J0hn 10pez", "Łukasz Søren", "St.John;Smith|Jones^Jr."
            ];
            string[] expected = new string[samples.Length];
            for (int i = 0; i < samples.Length; i++) {
                expected[i] = samples[i].NormalizeString(digitHandling: DigitHandling.CommonTypos)!;
            }

            Parallel.For(0, 2000, iter => {
                int idx = iter % samples.Length;
                Assert.AreEqual(expected[idx], samples[idx].NormalizeString(digitHandling: DigitHandling.CommonTypos));
                Span<char> dst = stackalloc char[64];
                Assert.IsTrue(Transform.TryNormalizeString(samples[idx].AsSpan(), dst, out int written, digitHandling: DigitHandling.CommonTypos));
                Assert.AreEqual(expected[idx], new string(dst.Slice(0, written)));
            });
        }

        [TestMethod]
        public void StandardizeNameShouldHandleNullEmptyAndUnchangedInputs() {
            Assert.IsNull(Transform.StandardizeName((string?)null));
            Assert.AreEqual(string.Empty, Transform.StandardizeName(string.Empty));
            Assert.AreEqual(string.Empty, "   ".StandardizeName());

            string[] unchanged = ["john smith", "maria garcia", "delaney", "abdiel", "abdi mohamed", "van william"];
            foreach (string name in unchanged) {
                Assert.AreSame(name, name.StandardizeName(), $"Expected unchanged instance for '{name}'");
            }
        }

        [TestMethod]
        // Separated "abd" + moon article
        [DataRow("abd al rahman", "abdul rahman")]
        [DataRow("abd el rahman", "abdul rahman")]
        [DataRow("abd ul rahman", "abdul rahman")]
        [DataRow("abd al aziz", "abdul aziz")]
        [DataRow("abd el aziz", "abdul aziz")]
        // A word after a separate "abd" is left whole, even when it starts like an article, because splitting
        // it could break a non-Arabic name; only a glued "lah" still gives "abdullah"
        [DataRow("abd alrahman", "abd alrahman")]
        [DataRow("abd elaziz", "abd elaziz")]
        [DataRow("abd ellah", "abdullah")]
        [DataRow("abd ulla", "abdulla")]
        [DataRow("abd elrahman", "abd elrahman")]
        [DataRow("abd elhamid", "abd elhamid")]
        [DataRow("abd elkarim", "abd elkarim")]
        [DataRow("abd elhafidh", "abd elhafidh")]
        [DataRow("abd elhossein", "abd elhossein")]
        [DataRow("abd elmohsen", "abd elmohsen")]
        [DataRow("abd elgawad", "abd elgawad")]
        [DataRow("abd elqader", "abd elqader")]
        [DataRow("abd elnasser", "abd elnasser")]
        [DataRow("abd elilah", "abd elilah")]
        [DataRow("abd elghani", "abd elghani")]
        [DataRow("abd olrahman", "abd olrahman")]
        [DataRow("abd elaziz bin salman", "abd elaziz bin salman")]
        [DataRow("abd oliver", "abd oliver")]
        [DataRow("abd olivia", "abd olivia")]
        [DataRow("abd albert", "abd albert")]
        [DataRow("abd alberta", "abd alberta")]
        [DataRow("abd alfred", "abd alfred")]
        [DataRow("abd alfonso", "abd alfonso")]
        [DataRow("abd alexander", "abd alexander")]
        [DataRow("abd elizabeth", "abd elizabeth")]
        [DataRow("abd eleanor", "abd eleanor")]
        [DataRow("abd elijah", "abd elijah")]
        [DataRow("abd ulrich", "abd ulrich")]
        // Standalone & concatenated abdul/abdel/abdal/abdil/abdoul
        [DataRow("abdul rahman", "abdul rahman")]
        [DataRow("abdel rahman", "abdul rahman")]
        [DataRow("abdal rahman", "abdul rahman")]
        [DataRow("abdoul rahman", "abdul rahman")]
        [DataRow("abdulrahman", "abdul rahman")]
        [DataRow("abdelrahman", "abdul rahman")]
        [DataRow("abdalrahman", "abdul rahman")]
        [DataRow("abdulaziz", "abdul aziz")]
        [DataRow("abdelaziz", "abdul aziz")]
        [DataRow("abdelkarim", "abdul karim")]
        [DataRow("abdulkadir", "abdul kadir")]
        [DataRow("abdulwahab", "abdul wahab")]
        [DataRow("abdulhameed", "abdul hameed")]
        [DataRow("abdulkareem", "abdul kareem")]
        [DataRow("abdullatif", "abdul latif")]
        // Transposition adb -> abd
        [DataRow("adbulrahman", "abdul rahman")]
        [DataRow("adbel aziz", "abdul aziz")]
        [DataRow("adb al rahman", "abdul rahman")]
        [DataRow("adbullah", "abdullah")]
        // Sun-letter assimilation & vowel-dropped variants
        [DataRow("abd ar rahman", "abdul rahman")]
        [DataRow("abd us samad", "abdul samad")]
        [DataRow("abd ash shakur", "abdul shakur")]
        [DataRow("abdur rahman", "abdul rahman")]
        [DataRow("abdus salam", "abdul salam")]
        [DataRow("abdush shakur", "abdul shakur")]
        [DataRow("abdurrahman", "abdul rahman")]
        [DataRow("abderrahim", "abdul rahim")]
        [DataRow("abdussalam", "abdul salam")]
        [DataRow("abdussamad", "abdul samad")]
        [DataRow("abdunnasir", "abdul nasir")]
        [DataRow("abduzzahir", "abdul zahir")]
        [DataRow("abdurahim", "abdul rahim")]
        [DataRow("abdurhman", "abdul rhman")]
        [DataRow("abdurehman", "abdul rehman")]
        [DataRow("abdusalam", "abdul salam")]
        [DataRow("abdesslam", "abdul slam")]
        [DataRow("abduction", "abduction")]
        // East African abdi- compounds (while standalone abdi stays intact)
        [DataRow("abdirahman", "abdul rahman")]
        [DataRow("abdikadir", "abdul kadir")]
        [DataRow("abdisalam", "abdul salam")]
        [DataRow("abdi mohamed", "abdi mohamed")]
        // Abdullah family stays one word
        [DataRow("abdullah", "abdullah")]
        [DataRow("abdallah", "abdullah")]
        [DataRow("abdellah", "abdullah")]
        [DataRow("abd allah", "abdullah")]
        [DataRow("abd al lah", "abdullah")]
        [DataRow("abd el lah", "abdullah")]
        [DataRow("abdul lah", "abdullah")]
        [DataRow("abdel lah", "abdullah")]
        [DataRow("abdal lah", "abdullah")]
        [DataRow("abdulla", "abdulla")]
        [DataRow("abdalla", "abdulla")]
        [DataRow("abdullahi", "abdullahi")]
        [DataRow("abdullaev", "abdullaev")]
        // Persian/Turkish "ol", South Asian "ool", and Dutch/Indonesian "oel" articles
        [DataRow("abdolreza", "abdul reza")]
        [DataRow("abdol hossein", "abdul hossein")]
        [DataRow("abd ol hossein", "abdul hossein")]
        [DataRow("abdollah", "abdullah")]
        [DataRow("abdollahi", "abdullahi")]
        [DataRow("abdool", "abdul")]
        [DataRow("abdoelrahman", "abdul rahman")]
        // West African abdou- compounds (while standalone abdou and abdoulaye stay intact)
        [DataRow("abdourahman", "abdul rahman")]
        [DataRow("abdourafiou", "abdul rafiou")]
        [DataRow("abdou", "abdou")]
        [DataRow("abdoulaye", "abdoulaye")]
        // Two-letter sun letters and standalone sun-letter prefixes
        [DataRow("abd adh dhahir", "abdul dhahir")]
        [DataRow("abd ath thani", "abdul thani")]
        [DataRow("abd esh shakur", "abdul shakur")]
        [DataRow("abdesh shakur", "abdul shakur")]
        [DataRow("abdur", "abdul")]
        [DataRow("abdus", "abdul")]
        [DataRow("abdur lah", "abdullah")]
        [DataRow("abdus allah", "abdullah")]
        [DataRow("abdur la cruz", "abdulla cruz")]
        [DataRow("abdun", "abdun")]
        [DataRow("abdun nasir", "abdul nasir")]
        // Three-letter divine names
        [DataRow("abdelhaq", "abdul haq")]
        [DataRow("abdulhak", "abdul hak")]
        [DataRow("abdelhay", "abdul hay")]
        [DataRow("abdulrab", "abdul rab")]
        [DataRow("abd alhaq", "abd alhaq")]
        [DataRow("abdurrab", "abdul rab")]
        [DataRow("abdurab", "abdul rab")]
        [DataRow("abdihaq", "abdul haq")]
        [DataRow("abdouhay", "abdul hay")]
        [DataRow("abdulali", "abdulali")]
        // Case E allah idempotency (while abdiah/abduah stay intact) and nested abd forms
        [DataRow("abduallah", "abdullah")]
        [DataRow("abdiallah", "abdullah")]
        [DataRow("abdouallah", "abdullah")]
        [DataRow("abdiah", "abdiah")]
        [DataRow("abduah", "abduah")]
        [DataRow("abdulabdurrahman", "abdulabdurrahman")]
        [DataRow("abduabdurrahman", "abduabdurrahman")]
        // A separate "abd" before a word with no article is left as is
        [DataRow("abd manaf", "abd manaf")]
        [DataRow("abd rabbo", "abd rabbo")]
        [DataRow("abd smith", "abd smith")]
        [DataRow("abd abd abd abd abd abd abd abd", "abd abd abd abd abd abd abd abd")]
        // Fastest output growth (see GetMaxStandardizedLength)
        [DataRow("abdihaq abdihaq abdihaq abdihaq", "abdul haq abdul haq abdul haq abdul haq")]
        // Initials & non-theophoric names preserved (including Hispanic/Biblical abdiel* derivatives)
        [DataRow("abdul a", "abdul a")]
        [DataRow("abdel k", "abdul k")]
        [DataRow("abd a", "abd a")]
        [DataRow("abdul anthony", "abdul anthony")]
        [DataRow("abdiel", "abdiel")]
        [DataRow("abdieliz", "abdieliz")]
        [DataRow("abdiellis", "abdiellis")]
        [DataRow("abdias", "abdias")]
        [DataRow("abderman", "abderman")]
        [DataRow("abdoli", "abdoli")]
        // Slavic patronymic surnames, including Polish/German -ow/-ew/-owa/-ewa and South Slavic -ic spellings
        [DataRow("abdurahmanov", "abdurahmanov")]
        [DataRow("abdurachmanow", "abdurachmanow")]
        [DataRow("abdurachmanowa", "abdurachmanowa")]
        [DataRow("abdulajew", "abdulajew")]
        [DataRow("abdulahovic", "abdulahovic")]
        [DataRow("abdurahmanovic", "abdurahmanovic")]
        public void StandardizeNameShouldHandleArabicAbdVariants(string input, string expected) {
            string? actual = input.StandardizeName();
            Assert.AreEqual(expected, actual);
            Assert.AreEqual(expected, actual.StandardizeName(), $"Not idempotent for '{input}'");
        }

        [TestMethod]
        // Recognized two-word particle pairs join to each other, never to the following word
        [DataRow("van der pool", "vander pool")]
        [DataRow("van der meer", "vander meer")]
        [DataRow("van den berg", "vanden berg")]
        [DataRow("van de berg", "vande berg")]
        [DataRow("von der heide", "vonder heide")]
        [DataRow("john van der pool", "john vander pool")]
        [DataRow("de la cruz", "dela cruz")]
        [DataRow("juan de la cruz", "juan dela cruz")]
        [DataRow("de los reyes", "delos reyes")]
        [DataRow("de las casas", "delas casas")]
        [DataRow("maria de los angeles", "maria delos angeles")]
        [DataRow("de la", "dela")]
        [DataRow("van der", "vander")]
        [DataRow("van de", "vande")]
        // van de la/los/las overlap: Romance pair takes priority over van de
        [DataRow("van de la cruz", "van dela cruz")]
        [DataRow("van de los santos", "van delos santos")]
        [DataRow("van de las casas", "van delas casas")]
        [DataRow("van de la", "van dela")]
        // Pre-joined Dutch/German particles stay separate from the following word (protects "vander lee", "vander jr")
        [DataRow("vander pool", "vander pool")]
        [DataRow("vander meer", "vander meer")]
        [DataRow("vanderpool", "vanderpool")]
        [DataRow("vanden berg", "vanden berg")]
        [DataRow("vande berg", "vande berg")]
        [DataRow("vonder heide", "vonder heide")]
        [DataRow("vander lee", "vander lee")]
        [DataRow("vander jr", "vander jr")]
        [DataRow("vander a", "vander a")]
        [DataRow("delacruz", "delacruz")]
        // Split forms stay separate (second word may be a given name: "van dennis", "de laura")
        [DataRow("van derpool", "van derpool")]
        [DataRow("van denberg", "van denberg")]
        [DataRow("von derheide", "von derheide")]
        [DataRow("de lacruz", "de lacruz")]
        [DataRow("de losreyes", "de losreyes")]
        [DataRow("de lascasas", "de lascasas")]
        [DataRow("van dennis", "van dennis")]
        [DataRow("van derek", "van derek")]
        [DataRow("de laura", "de laura")]
        [DataRow("delaney", "delaney")]
        [DataRow("delano", "delano")]
        [DataRow("delaware", "delaware")]
        // Unambiguous mc / st prefixes join to the following 2+ char word
        [DataRow("mc donald", "mcdonald")]
        [DataRow("john mc donald", "john mcdonald")]
        [DataRow("st john", "stjohn")]
        [DataRow("st stephen", "ststephen")]
        [DataRow("mc a", "mc a")]
        // Single-word particles stay separate in all contexts
        [DataRow("van william", "van william")]
        [DataRow("van morrison", "van morrison")]
        [DataRow("van dyke", "van dyke")]
        [DataRow("van dyke smith", "van dyke smith")]
        [DataRow("van horn", "van horn")]
        [DataRow("von trapp", "von trapp")]
        [DataRow("de leon", "de leon")]
        [DataRow("de leon garcia", "de leon garcia")]
        [DataRow("del rio", "del rio")]
        [DataRow("dela cruz", "dela cruz")]
        [DataRow("delos reyes", "delos reyes")]
        [DataRow("delas casas", "delas casas")]
        [DataRow("delos william", "delos william")]
        [DataRow("dela marie", "dela marie")]
        [DataRow("della marie", "della marie")]
        [DataRow("della silva", "della silva")]
        [DataRow("da silva", "da silva")]
        [DataRow("di caprio", "di caprio")]
        [DataRow("du pont", "du pont")]
        [DataRow("la rosa", "la rosa")]
        [DataRow("le blanc", "le blanc")]
        [DataRow("san martin", "san martin")]
        [DataRow("santa cruz", "santa cruz")]
        [DataRow("al anthony", "al anthony")]
        [DataRow("mac edward", "mac edward")]
        [DataRow("mac donald", "mac donald")]
        [DataRow("van a", "van a")]
        public void StandardizeNameShouldHandleParticlesAndPrefixesSafely(string input, string expected) {
            string? actual = input.StandardizeName();
            Assert.AreEqual(expected, actual);
            Assert.AreEqual(expected, actual.StandardizeName(), $"Not idempotent for '{input}'");
        }

        [TestMethod]
        // Arabic al and el always stay separate words, like bin, so the root stands alone
        [DataRow("al mansoor", "al mansoor")]
        [DataRow("el amin", "el amin")]
        [DataRow("bin salmen al benghazi", "bin salmen al benghazi")]
        [DataRow("bin salmen el benghazi", "bin salmen el benghazi")]
        [DataRow("al saud", "al saud")]
        [DataRow("alsaud", "alsaud")]
        [DataRow("st al saud", "st al saud")]
        [DataRow("mc el amin", "mc el amin")]
        [DataRow("de al saud", "de al saud")]
        [DataRow("da el amin", "da el amin")]
        public void StandardizeNameShouldKeepArabicArticlesSeparate(string input, string expected) {
            string? actual = input.StandardizeName();
            Assert.AreEqual(expected, actual);
            Assert.AreEqual(expected, actual.StandardizeName(), $"Not idempotent for '{input}'");
        }

        [TestMethod]
        // Compound particle pairs in the middle, at the end, and repeated
        [DataRow("maria de la cruz garcia", "maria dela cruz garcia")]
        [DataRow("juan carlos de la cruz", "juan carlos dela cruz")]
        [DataRow("ana maria de los reyes lopez", "ana maria delos reyes lopez")]
        [DataRow("jose de las casas", "jose delas casas")]
        [DataRow("maria de lacruz", "maria de lacruz")]
        [DataRow("pieter van der berg jansen", "pieter vander berg jansen")]
        [DataRow("jan van derpool smit", "jan van derpool smit")]
        [DataRow("anna von der heide schmidt", "anna vonder heide schmidt")]
        [DataRow("jan van den berg van der pool", "jan vanden berg vander pool")]
        [DataRow("de la cruz van der berg", "dela cruz vander berg")]
        [DataRow("maria de los angeles de la cruz", "maria delos angeles dela cruz")]
        [DataRow("juan garcia de la", "juan garcia dela")]
        [DataRow("garcia de", "garcia de")]
        [DataRow("maria van", "maria van")]
        [DataRow("de la x", "dela x")]
        [DataRow("van der a b", "vander a b")]
        [DataRow("  maria  de   la cruz  ", "maria dela cruz")]
        // mc and st prefixes in the middle, at the end, and repeated
        [DataRow("ana mc donald st james", "ana mcdonald stjames")]
        [DataRow("vander pool vanden berg", "vander pool vanden berg")]
        [DataRow("john vonder heide", "john vonder heide")]
        [DataRow("juan pablo van der berg st james", "juan pablo vander berg stjames")]
        [DataRow("john st", "john st")]
        [DataRow("mary mc", "mary mc")]
        [DataRow("st j", "st j")]
        // Single-word particles remain separate in any position
        [DataRow("carlos del rio", "carlos del rio")]
        [DataRow("maria da silva santos", "maria da silva santos")]
        [DataRow("luis de leon garcia", "luis de leon garcia")]
        [DataRow("pedro santa cruz del rio", "pedro santa cruz del rio")]
        [DataRow("ana la rosa le blanc", "ana la rosa le blanc")]
        [DataRow("omar al mansoor el amin", "omar al mansoor el amin")]
        [DataRow("jose san martin", "jose san martin")]
        [DataRow("giovanni di caprio della silva", "giovanni di caprio della silva")]
        [DataRow("marie du pont", "marie du pont")]
        [DataRow("del rio del mar", "del rio del mar")]
        [DataRow("maria del", "maria del")]
        [DataRow("al a", "al a")]
        // abd forms after other words, repeated, at the end, and next to particles
        [DataRow("mohammed abd al rahman al saud", "mohammed abdul rahman al saud")]
        [DataRow("ahmed abdul rahman", "ahmed abdul rahman")]
        [DataRow("ali abd allah", "ali abdullah")]
        [DataRow("ahmed abd ar rahman", "ahmed abdul rahman")]
        [DataRow("omar abdelaziz al saud", "omar abdul aziz al saud")]
        [DataRow("mohammed abdurrahman bin abdulaziz al saud", "mohammed abdul rahman bin abdul aziz al saud")]
        [DataRow("abdul rahman abdul aziz", "abdul rahman abdul aziz")]
        [DataRow("abd al abd al rahman", "abdul abdul rahman")]
        [DataRow("abd al rahman de la cruz", "abdul rahman dela cruz")]
        [DataRow("abd ar rahman al", "abdul rahman al")]
        [DataRow("abd al", "abdul")]
        [DataRow("khalid abd", "khalid abd")]
        [DataRow("abd van der berg", "abd vander berg")]
        [DataRow("abd de la cruz", "abd dela cruz")]
        // Guards on mc/st and particle pairs before abd or other particles
        [DataRow("de abd al rahman", "de abdul rahman")]
        [DataRow("de la abd al rahman", "dela abdul rahman")]
        [DataRow("mc abd al rahman", "mc abdul rahman")]
        [DataRow("st abd al rahman", "st abdul rahman")]
        [DataRow("von la roche", "von la roche")]
        [DataRow("de st quentin", "de stquentin")]
        [DataRow("mc st john", "mcst john")]
        [DataRow("mc mc donald", "mcmc donald")]
        [DataRow("st san juan", "stsan juan")]
        [DataRow("st san", "stsan")]
        [DataRow("st van dyke", "st van dyke")]
        [DataRow("mc de leon", "mc de leon")]
        [DataRow("mc de la cruz", "mc dela cruz")]
        [DataRow("mc dela cruz", "mc dela cruz")]
        [DataRow("st van der pool", "st vander pool")]
        [DataRow("st vander pool", "st vander pool")]
        [DataRow("st van de berg", "st vande berg")]
        [DataRow("st van de la cruz", "st van dela cruz")]
        [DataRow("de de la cruz", "de dela cruz")]
        [DataRow("van van der pool", "van vander pool")]
        [DataRow("de la santa cruz", "dela santa cruz")]
        [DataRow("della santa", "della santa")]
        [DataRow("della santa j", "della santa j")]
        // Portuguese dos/do/das stay separate
        [DataRow("maria dos santos", "maria dos santos")]
        [DataRow("joao do nascimento das neves", "joao do nascimento das neves")]
        public void StandardizeNameShouldHandleParticlesAndAbdAnywhereInMultiWordNames(string input, string expected) {
            string? actual = input.StandardizeName();
            Assert.AreEqual(expected, actual);
            Assert.AreEqual(expected, actual.StandardizeName(), $"Not idempotent for '{input}'");
        }

        [TestMethod]
        public void StandardizeNameShouldKeepMcAndStSeparateFromEveryParticlePairAndStayIdempotent() {
            // Keeps IsNonPrefixableWord's joined-pair list in sync with IsParticlePair.
            (string First, string Second)[] pairs = [
                ("van", "der"), ("van", "den"), ("van", "de"), ("von", "der"),
                ("de", "la"), ("de", "los"), ("de", "las"),
            ];
            foreach (string prefix in new[] { "mc", "st" }) {
                foreach (var (a, b) in pairs) {
                    string input = $"{prefix} {a} {b} x";
                    string expected = $"{prefix} {a}{b} x";
                    string? pass1 = input.StandardizeName();
                    Assert.AreEqual(expected, pass1, $"Pass 1 failed for '{input}'");
                    Assert.AreEqual(expected, pass1.StandardizeName(), $"Pass 2 not idempotent for '{input}'");
                }
            }
        }

        [TestMethod]
        public void FullPipelineShouldUnifyRealWorldNameVariants() {
            // NormalizeString -> StandardizeName -> SimplifiedWord per token
            string? n1 = "Abd Al-Rahman".NormalizeString(digitHandling: DigitHandling.CommonTypos).StandardizeName();
            string? n2 = "Abdurrahman".NormalizeString(digitHandling: DigitHandling.CommonTypos).StandardizeName();
            string? n3 = "Abdel-Rahman".NormalizeString(digitHandling: DigitHandling.CommonTypos).StandardizeName();
            Assert.AreEqual("abdul rahman", n1);
            Assert.AreEqual(n1, n2);
            Assert.AreEqual(n1, n3);

            string? s1 = "Mc Donald".NormalizeString().StandardizeName().SimplifiedWord();
            string? s2 = "MacDonald".NormalizeString().StandardizeName().SimplifiedWord();
            Assert.AreEqual("makdonald", s1);
            Assert.AreEqual(s1, s2);

            string? d1 = "De La Cruz".NormalizeString().StandardizeName();
            string? d2 = "Dela Cruz".NormalizeString().StandardizeName();
            Assert.AreEqual("dela cruz", d1);
            Assert.AreEqual(d1, d2);

            string? v1 = "Van Der Meer".NormalizeString().StandardizeName();
            string? v2 = "Vander Meer".NormalizeString().StandardizeName();
            Assert.AreEqual("vander meer", v1);
            Assert.AreEqual(v1, v2);
        }

        [TestMethod]
        public void StandardizeNameShouldHandleLongInputsViaArrayPool() {
            string longName = "abdelrahman " + new string('a', 600) + " van der pool";
            string? result = longName.StandardizeName();
            Assert.AreEqual("abdul rahman " + new string('a', 600) + " vander pool", result);
        }

        [TestMethod]
        public void StandardizeNameSpanAndTryOverloadsShouldMatchStringOverload() {
            string[] samples = [
                "", "   ", "john smith", "abd al rahman", "abdelaziz", "abdurrahman", "abdesslam",
                "abdullahi", "van der pool", "vander pool", "de la cruz", "dela cruz", "van dyke",
                "van de la cruz", "mc donald", "st john", "st stephen", "van william", "abduallah"
            ];

            Span<char> buf = stackalloc char[128];
            Span<char> sliceBuf = stackalloc char[128];
            foreach (string s in samples) {
                string expected = s.StandardizeName()!;
                Assert.AreEqual(expected, expected.StandardizeName(), $"Not idempotent for '{s}'");
                string fromSpan = s.AsSpan().StandardizeName();
                Assert.AreEqual(expected, fromSpan, $"Span mismatch for '{s}'");

                bool ok = Transform.TryStandardizeName(s.AsSpan(), buf, out int written);
                Assert.IsTrue(ok);
                Assert.AreEqual(expected, new string(buf.Slice(0, written)));

                // Exact-fit buffer must succeed
                Span<char> exact = sliceBuf.Slice(0, expected.Length);
                Assert.IsTrue(Transform.TryStandardizeName(s.AsSpan(), exact, out int exactWritten));
                Assert.AreEqual(expected.Length, exactWritten);
                Assert.AreEqual(expected, new string(exact));

                // Buffer 1 char too small must fail with charsWritten == 0
                if (expected.Length > 0) {
                    Span<char> tooSmall = sliceBuf.Slice(0, expected.Length - 1);
                    Assert.IsFalse(Transform.TryStandardizeName(s.AsSpan(), tooSmall, out int failWritten));
                    Assert.AreEqual(0, failWritten);
                }
            }
        }

        [TestMethod]
        public void StandardizeNameShouldBeThreadSafe() {
            string[] samples = [
                "abd al rahman", "abdelaziz", "abdurrahman", "van der pool",
                "de la cruz", "van dyke", "dela cruz", "mc donald", "van de la cruz"
            ];
            string[] expected = new string[samples.Length];
            for (int i = 0; i < samples.Length; i++) {
                expected[i] = samples[i].StandardizeName()!;
            }

            Parallel.For(0, 2000, iter => {
                int idx = iter % samples.Length;
                Assert.AreEqual(expected[idx], samples[idx].StandardizeName());
                Span<char> dst = stackalloc char[64];
                Assert.IsTrue(Transform.TryStandardizeName(samples[idx].AsSpan(), dst, out int written));
                Assert.AreEqual(expected[idx], new string(dst.Slice(0, written)));
            });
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
