# SoftWx.Match

[![NuGet](https://img.shields.io/nuget/v/SoftWx.Match.svg)](https://www.nuget.org/packages/SoftWx.Match/)
[![CI](https://github.com/softwx/SoftWx.Match/actions/workflows/ci.yml/badge.svg)](https://github.com/softwx/SoftWx.Match/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

C# library to support text and person name fuzzy matching, targeting `.NET 8` and `.NET 10` (with nullable annotations, Source Link, and NativeAOT/trimming compatibility).

[LESSONS.md](https://github.com/softwx/SoftWx.Match/blob/master/LESSONS.md) describes many of the issues — some beyond the scope of this repository — that I encountered while developing and running a production person-matching system.

> **Breaking changes in v5.0.0**
> - **`StandardizeName` no longer has an `isFamilyName` parameter.** The same rules now apply to given, family, and full names.
> - **Surname particles no longer join the root word:** `"de la cruz"` gives `"dela cruz"` and `"van dyke"` stays `"van dyke"`. To match joined spellings such as `"vandyke"`, compare adjacent words too; see [StandardizeName](#standardizename) for an example.
> - **Rebuild stored `StandardizeName` values** (`Transform.OutputVersion` is now `5`).
>
> See the [Release Notes](#release-notes) for details, including the v4.0.0 and v3.3.0 changes if you are upgrading from an earlier version.

## Installation

```bash
dotnet add package SoftWx.Match
```

To try the name matching functions without writing code, download the [companion tools](#companion-tools) for [Windows](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.Tools-win-x64.zip) or [Linux](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.Tools-linux-x64.tar.gz). The tools can be run after unzipping. No install required.

### Copying Source Files Directly

SoftWx.Match has no external dependencies, and minimal internal dependencies. Each source file carries its MIT license so you can copy only the files you need directly into your project:

- **Single algorithm (instance + static `Distance`/`Similarity` methods):** copy `Levenshtein.cs`, `DamerauOSA.cs`, `Editex.cs`, `JaroWinkler.cs`, or `BigramDice.cs` along with `Helpers.cs`. If you don't need the interfaces, remove `: IDistance, ISimilarity` (or `: ISimilarity`) from the class declaration; otherwise also copy `IDistance.cs` and/or `ISimilarity.cs`.
- **`Transform` (`NormalizeString`, `StandardizeName`, `SimplifiedWord`):** copy `Transform.cs` alone (zero internal dependencies).
- **`DoubleMetaphone` or `Amphone`:** copy `DoubleMetaphone.cs` or `Amphone.cs` alone (zero internal dependencies).

## Overview

This project started as a place to publish code from a series of blog posts on optimizing the Levenshtein and Damerau-Levenshtein algorithms:

- [Optimizing Levenshtein Algorithm in C#](https://blog.softwx.net/2014/12/optimizing-levenshtein-algorithm-in-c.html)
- [Optimizing Damerau-Levenshtein in C#](https://blog.softwx.net/2015/01/optimizing-damerau-levenshtein_15.html)

A primary goal of the library is to provide string distance and similarity methods optimized for speed and memory efficiency. Functionality is exposed both as instantiable classes (implementing `IDistance` / `ISimilarity`) and as static methods; both are thread-safe, and instances hold no mutable state, so a single instance can be shared across threads.

SoftWx.Match is a 100% safe managed C# implementation of Wagner-Fischer Levenshtein, Damerau-Levenshtein OSA, Editex phonetic edit distance, Jaro-Winkler similarity, bigram (Sørensen-Dice) similarity, and Double Metaphone and Amphone phonetic codes — ideal for short strings (person names, words, identifiers), with zero steady-state allocations. The edit distances also exit early for bounded `maxDistance` / `minSimilarity` filtering, and bigram similarity with `minSimilarity` skips pairs whose lengths alone rule out a match. For unbounded edit distance on long strings (or bulk 1-to-many ASCII searches against a fixed query), bit-parallel algorithms such as Myers/Hyyrö are asymptotically faster.

## Distance

Classes implementing `IDistance` compute the edit distance between two strings (`0` for equivalent strings, positive values as difference increases, or `-1` when exceeding `maxDistance`).

Comparisons operate ordinally on UTF-16 code units (case-sensitive, without Unicode normalization — e.g. `"Fred"` vs. `"fred"` has distance `1`), except that `Editex` ignores the case of `A`–`Z`. If your use case calls for case-insensitive matching, folding diacritics, or canonical Unicode equivalence (such as NFC), normalize your strings as a preprocessing step before comparing them.

### Levenshtein

Computes the Levenshtein edit distance (insertions, deletions, and substitutions) between two strings or character spans.

```csharp
using SoftWx.Match;

// Instantiated class version (thread-safe; instances hold no state)
var ed = new Levenshtein();
double dist = ed.Distance("flintstone", "hanson");        // 6
// Specify a maxDistance for significant speed improvements
dist = ed.Distance("flintstone", "hanson", 2);            // -1 (exceeds maxDistance)
// ReadOnlySpan<char> overloads avoid substring allocations
dist = ed.Distance("fred flintstone".AsSpan(5), "hanson".AsSpan()); // 6

// Thread-safe static (and string / ReadOnlySpan<char> extension) methods
int staticDist = Distance.Levenshtein("flintstone", "hanson");      // 6
staticDist = Distance.Levenshtein("flintstone", "hanson", 2);       // -1
staticDist = "flintstone".Levenshtein("hanson");                    // 6
staticDist = "fred flintstone".AsSpan(5).Levenshtein("hanson".AsSpan(), 2); // -1
```

### Damerau-Levenshtein OSA

Computes the Damerau-Levenshtein optimal string alignment (OSA) edit distance, which also counts an adjacent character transposition (such as `"to"` → `"ot"`) as a single edit.

```csharp
using SoftWx.Match;

// Instantiated class version (thread-safe; instances hold no state)
var ed = new DamerauOSA();
double dist = ed.Distance("flintstone", "hanson");        // 6
dist = ed.Distance("flintstone", "flintsotne");           // 1 (adjacent transposition)
// Specify a maxDistance for significant speed improvements
dist = ed.Distance("flintstone", "hanson", 2);            // -1
// ReadOnlySpan<char> overloads avoid substring allocations
dist = ed.Distance("fred flintstone".AsSpan(5), "flintsotne".AsSpan(), 2); // 1

// Thread-safe static (and string / ReadOnlySpan<char> extension) methods
int staticDist = Distance.DamerauOSA("flintstone", "hanson");       // 6
staticDist = Distance.DamerauOSA("flintstone", "flintsotne", 2);    // 1
staticDist = "flintstone".DamerauOSA("flintsotne");                 // 1
staticDist = "fred flintstone".AsSpan(5).DamerauOSA("flintsotne".AsSpan()); // 1
```

### Editex

Computes Justin Zobel and Philip Dart's Editex distance (["Phonetic String Matching: Lessons from Information Retrieval"](https://doi.org/10.1145/243199.243258), SIGIR 1996), an edit distance that knows which letters can sound alike. Unlike a phonetic code such as Double Metaphone, which puts words in buckets that either match or don't, it gives a graded score, so a close sound-alike scores better than a distant one.

Letters are placed in these groups, which may overlap: `aeiouy`, `bp`, `ckq`, `dt`, `lr`, `mn`, `gj`, `fpv`, `sxz`, and `csz`. Replacing a letter costs `0` if the letters are the same, `1` if they share a group, and `2` otherwise. Inserting or deleting a letter costs the same as replacing the letter before it (in its own string) with it, except that it costs `1` after a different `h` or `w`, which are often silent. So a doubled letter is free to insert or delete. The paper leaves the cost of the first letter undefined; as in other implementations, it costs `2`. The distance is at most twice the length of the longer string.

- Letters are compared without regard to case. Other characters are equal only to themselves and are in no group, so run `NormalizeString` first.
- Because doubled letters are free, strings that differ only in doubled letters, such as `"allan"` and `"alan"`, have distance `0`.
- The distances agree with other implementations, such as the `textdistance` Python package, and with the published examples (zantac/xanax `5`, zantac/contac `2`, xanax/contac `7`).

```csharp
using SoftWx.Match;

// Instantiated class version (thread-safe; instances hold no state)
var editex = new Editex();
double dist = editex.Distance("smith", "smyth");         // 1 (i and y share a group)
dist = editex.Distance("zantac", "xanax");                // 5
dist = editex.Distance("Allan", "alan");                  // 0 (case and doubled letters are free)
// Specify a maxDistance to stop early
dist = editex.Distance("zantac", "xanax", 4);             // -1

// Thread-safe static (and string / ReadOnlySpan<char> extension) methods
int staticDist = Distance.Editex("catherine", "kathryn"); // 5
staticDist = "stephen".Editex("steven", 2);               // -1 (distance 3)
```

## Similarity

Classes implementing `ISimilarity` compute a normalized measure of similarity between two strings from `0.0` (no similarity) to `1.0` (equivalent strings), or `-1` when below `minSimilarity`. For `Levenshtein` and `DamerauOSA`, similarity is `1 - (edit distance / length of longer string)`; for `Editex`, whose costs go up to `2` per letter, it is `1 - (distance / (2 × length of longer string))`, where the lengths count each run of the same letter once.

### Levenshtein

```csharp
using SoftWx.Match;

// Instantiated class version (thread-safe; instances hold no state)
var ed = new Levenshtein();
double sim = ed.Similarity("flintstone", "hanson");       // 0.4
// Specify a minSimilarity for significant speed improvements
sim = ed.Similarity("flintstone", "hanson", 0.75);        // -1 (below minSimilarity)
sim = ed.Similarity("fred flintstone".AsSpan(5), "hanson".AsSpan()); // 0.4

// Thread-safe static methods
sim = Similarity.Levenshtein("flintstone", "hanson");     // 0.4
sim = Similarity.Levenshtein("flintstone", "hanson", 0.75); // -1
sim = Similarity.Levenshtein("fred flintstone".AsSpan(5), "hanson".AsSpan(), 0.4); // 0.4
```

### Damerau-Levenshtein OSA

```csharp
using SoftWx.Match;

// Instantiated class version (thread-safe; instances hold no state)
var ed = new DamerauOSA();
double sim = ed.Similarity("flintstone", "flintsotne");   // 0.9
// Specify a minSimilarity for significant speed improvements
sim = ed.Similarity("flintstone", "flintsotne", 0.75);    // 0.9
sim = ed.Similarity("fred flintstone".AsSpan(5), "flintsotne".AsSpan()); // 0.9

// Thread-safe static methods
sim = Similarity.DamerauOSA("flintstone", "flintsotne");  // 0.9
sim = Similarity.DamerauOSA("flintstone", "hanson", 0.75); // -1
sim = Similarity.DamerauOSA("fred flintstone".AsSpan(5), "flintsotne".AsSpan(), 0.75); // 0.9
```

### Editex

```csharp
using SoftWx.Match;

var editex = new Editex();
double sim = editex.Similarity("smith", "smyth");         // 0.9 (1 - 1/10)
sim = editex.Similarity("zantac", "xanax", 0.5);          // 0.5833 (1 - 5/12)
sim = Similarity.Editex("smith", "samatha");              // 0.7143 (1 - 4/14)
sim = Similarity.Editex("smith", "schmidt", 0.75);        // -1 (0.5714)
sim = Similarity.Editex("bama", "llamma");                // 0.75 (1 - 2/8: llamma counts as 4 letters)
```

Because repeated letters are free to insert or delete, the lengths used for `Editex` similarity count each run of the same letter once (`"llamma"` counts as 4, `"hannah"` as 5). Otherwise repeats would raise the similarity of words that have nothing in common, such as `"dddddddddddd"` and `"sim"` (0.75 rather than 0). Other implementations, such as `textdistance`, count every letter, so they give higher similarities for words with repeated letters; the distances are the same.

### Jaro-Winkler

Computes William Winkler's Jaro-Winkler similarity (`strcmp95`), designed for short strings such as person names, with zero steady-state heap allocations. The prefix boost (up to 4 leading characters, ending at the first digit, default scale `0.1`) applies when the Jaro similarity is above `0.7`. Comparison is ordinal and case-sensitive, and `strcmp95`'s optional adjustments for similar characters and long strings are not applied.

```csharp
using SoftWx.Match;

// Instantiated class version (thread-safe; instances hold no mutable state)
var jw = new JaroWinkler();
double sim = jw.Similarity("MARTHA", "MARHTA");           // ~0.961
sim = jw.Similarity("MARTHA", "MARHTA", 0.9);             // ~0.961 (-1 if below minSimilarity)
sim = jw.Similarity("MARTHA".AsSpan(), "MARHTA".AsSpan()); // ~0.961

// Custom prefix scale in [0, 0.25] (0 gives plain Jaro similarity)
var jaro = new JaroWinkler(prefixScale: 0);
sim = jaro.Similarity("MARTHA", "MARHTA");                // ~0.944

// Thread-safe static methods (standard 0.1 prefix scale)
sim = Similarity.JaroWinkler("MARTHA", "MARHTA");         // ~0.961
sim = Similarity.JaroWinkler("MARTHA", "HANSON", 0.75);   // -1
```

### Bigram (Sørensen-Dice)

Computes the Sørensen-Dice coefficient over bigrams (pairs of adjacent characters), with zero steady-state heap allocations: twice the number of bigrams two strings share, divided by the total number in both. Repeated bigrams count each time. Because only the bigrams matter and not where they appear, it handles words or parts of words that have moved better than edit distance does, but different strings made of the same bigrams score `1.0`. Comparison is ordinal and case-sensitive.

A swap of two letters breaks up to three bigrams. The `sortPairs` option is more forgiving: it ignores the order of the two characters in each bigram, so `th` matches `ht`. It also counts each string's first character as a bigram of its own, so that reversed names such as `nora` and `aron` don't score `1.0`.

| Pair | Standard | `sortPairs: true` |
|---|---|---|
| katherine / catherine | 0.88 | 0.78 |
| smith / smyth | 0.50 | 0.60 |
| martha / marhta | 0.40 | 0.67 |
| brian / brain | 0.25 | 0.60 |
| nora / aron | 0.00 | 0.75 |

```csharp
using SoftWx.Match;

// Instantiated class version (thread-safe; instances hold no mutable state)
var dice = new BigramDice();
double sim = dice.Similarity("martha", "marhta");            // 0.4
sim = dice.Similarity("martha", "marhta", 0.5);              // -1 (below minSimilarity)
sim = dice.Similarity("martha".AsSpan(), "marhta".AsSpan()); // 0.4

// Ignore the order of the characters in each bigram
var sorted = new BigramDice(sortPairs: true);
sim = sorted.Similarity("martha", "marhta");                 // ~0.667

// Thread-safe static methods (standard Sørensen-Dice)
sim = Similarity.BigramDice("katherine", "catherine");       // 0.875
```

If you need the Jaccard index, it is `dice / (2 - dice)` for the standard coefficient (with repeated bigrams counted each time), and ranks pairs in the same order.

## Double Metaphone

`DoubleMetaphone` encodes words with Lawrence Philips' Double Metaphone phonetic algorithm, so that words that may sound alike get a code in common. Each word gets a primary code for its most likely pronunciation and an alternate code for another one, such as a non-English pronunciation of a name. When a word has only one pronunciation, its alternate code is the same as its primary code. Codes use the letters `A F H J K L M N P R S T X`, with `0` (zero) for the th sound and `X` for the sh and ch sounds. Vowels are left out, except at the start of the word, where they all become `A`.

The codes are the same as those of Philips' original C++ code and of most other implementations, so they can be compared with codes from other tools. They are 4 characters long at most by default; pass a larger `maxLength` for longer codes, which tell more words apart. Letters are compared without regard to case, and letters other than `A`–`Z`, `Ç`, and `Ñ` are skipped, so run `NormalizeString` first. Encoding allocates nothing except the strings returned, and the span overload allocates nothing.

`Match` compares two words by their codes, at the levels Philips described: `Strong` when the primary codes are equal, `Normal` when one word's primary code equals the other's alternate code, `Minimal` when only the alternate codes are equal, and `None` otherwise. Words without codes (with no letters to encode) match nothing.

| Word | Primary | Alternate |
|---|---|---|
| smith | SM0 | XMT |
| schmidt | XMT | SMT |
| catherine | K0RN | KTRN |
| kathryn | K0RN | KTRN |
| michael | MKL | MXL |
| mitchell | MXL | MXL |

```csharp
using SoftWx.Match;

var (primary, alternate) = DoubleMetaphone.Encode("smith");          // ("SM0", "XMT")
var codes = DoubleMetaphone.Encode("christopher", maxLength: 6);      // ("KRSTFR", "KRSTFR")

DoubleMetaphoneMatch level = DoubleMetaphone.Match("smith", "schmidt"); // Normal
level = DoubleMetaphone.Match("catherine", "kathryn");                  // Strong

// Compare codes computed earlier, such as codes stored with each name
level = DoubleMetaphone.Match(DoubleMetaphone.Encode("michael"), DoubleMetaphone.Encode("mitchell")); // Normal

// Write the codes to spans, without allocating
Span<char> p = stackalloc char[4], a = stackalloc char[4];
DoubleMetaphone.Encode("schneider".AsSpan(), p, a, out int pLength, out int aLength); // XNTR, SNTR
```

## Amphone

`Amphone` (American phonetic) encodes name words so that spellings that sound alike in American English get the same code. It was designed for this library, for names collected in an English-language setting in the United States, including the Spanish, German, Arabic, and other names common there. It may also work well in other English-speaking countries, but is likely to be less useful the further a setting is from that.

Unlike [Double Metaphone](#double-metaphone), each word has just one code, so codes are simple to store, index, and compare. The code is the word's consonant sounds, then one letter for its first vowel if there is room. The vowel keeps short names that sound different apart: John and Jon share a code, but Jane and Jean each have their own.

| Word | Code | Same code |
|---|---|---|
| john | JNO | jon, joan, juan |
| jane | JNA | jan, jayne |
| stephen | STFNE | steven, stefan, stephanie |
| catherine | KTRNA | kathryn, katrina |
| michael | MKLE | micheal, miguel |
| michelle | MXLE | mitchell |
| perry | PRA | parry |

- **Consonants:** `B F H J K L M N P R S T W X`. `F` includes v, `J` includes soft g and a y that starts the word, `S` includes z, `T` includes d and th, and `X` is the sh and ch sounds. `H` and `W` are used only at the start of the word.
- **Vowels:** `A` at the start means the word starts with a vowel. The vowel at the end is `A` for a (and er or err before a vowel), `E` for e, i, or y, and `O` for o, u, au, aw, eu, or ew.
- **Length:** codes are 5 characters long at most by default. A length of 4 matches a few more variants, such as Dolores and Delores, but also many more unrelated names, such as Christopher and Christine. Above 6, almost nothing changes.

Words that share a code are candidates, not certain matches, so compare them further, for example with `DamerauOSA` or `SimplifiedWord`. On the roughly 15,400 words that at least 100 people have in the North Carolina word counts, two words with the same Amphone code were about 2.5 times as likely to be variants of one name as two words with the same primary Double Metaphone code, and Amphone found slightly more of the variants (judged by `SimplifiedWord` and the [name groups](#name-groups)). Some variants still get different codes, such as Sean and Shawn or Mayer and Meyer; modifying rules to better match those typically breaks other matches. Simplified name groups are better able to handle those cases.

Letters are compared without regard to case. Characters other than `A`–`Z`, `Ç`, and `Ñ` have no sound, but separate repeated sounds as a vowel does, so run `NormalizeString` first and encode one word at a time. Words without codes (with no letters to encode) match nothing. Encoding allocates nothing except the string returned, and the span overload allocates nothing. `Amphone` is about 1.3 to 2.5 times as fast as this library's `DoubleMetaphone`, depending on the names.

```csharp
using SoftWx.Match;

string code = Amphone.Encode("catherine");                // "KTRNA"
code = Amphone.Encode("christopher", maxLength: 6);       // "KRSTFR"

bool match = Amphone.Match("stephen", "steven");          // true
match = Amphone.Match("john", "jane");                    // false

// Write the code to a span, without allocating
Span<char> buffer = stackalloc char[Amphone.DefaultMaxLength];
int length = Amphone.Encode("schneider".AsSpan(), buffer); // XNTRE
```

## Transform

Static and extension methods on `Transform` prepare and simplify strings and words for fuzzy matching without requiring instance state.

For person names, a typical pipeline runs `NormalizeString` on the raw text (with digit handling suited to names, such as `DigitHandling.CommonTypos`), then `StandardizeName` on each normalized name field, then `SimplifiedWord` on each resulting word. The simplified words can serve as blocking (bucket) keys, or as inputs to `DamerauOSA` and `Similarity` comparisons. See [Background](#background) for how these transforms were used in practice.

`Transform` output can change between major versions as the rules improve. `Transform.OutputVersion` is the major version in which any `Transform` output last changed (currently `5`), so if you store values built from `Transform` output, store the `OutputVersion` used to produce them: when you move to a new major version with a different `OutputVersion`, you must rebuild those stored values. Operating system or .NET updates can also change output for very recently encoded characters; see [NormalizeString](#normalizestring).

### NormalizeString

Normalizes text such as person names and addresses into lowercase words, as preprocessing before `StandardizeName`, `SimplifiedWord`, `Levenshtein`, or `DamerauOSA`.

- **Latin letters:** lowercases, strips diacritics (Unicode Form D), and folds non-decomposable Latin letters (`ß→ss`, `æ→ae`, `œ→oe`, `ø→o`, `ł→l`, `đ/ð→d`, `þ→th`, `ı→i`, `ə→a`, `ŋ→ng`, `ɛ→e`, `ɔ→o`, Hausa `ɓ ɗ ƙ ƴ→b d k y`, and others) and typographic ligatures to ASCII `a`–`z`, the way names using them are usually written in English (`"Əliyev"` → `"aliyev"`). Rarer Latin letters are kept. Catalan `l·l` stays one word (`"Col·lell"` → `"collell"`).
- **Other scripts:** letters and digits of every other script (such as Cyrillic, Greek, Arabic, Devanagari, or Chinese) are kept and lowercased. Combining marks (such as accents and optional vowel marks) are stripped from Greek, Cyrillic, Armenian, Hebrew, and Arabic letters (`"Νίκος"` → `"νικοσ"`, with final sigma as `σ`); marks that are part of letters in other scripts are kept, in composed form (Unicode Form C).
- **`digitHandling`** (default `DigitHandling.Keep`): controls ASCII digits `0`–`9` (`Keep`, `Remove`, `CommonTypos` [`0→o`, `1→l`, remove others], or `AllToLetters` [`0→o, 1→l, 2→z, 3→e, 4→a, 5→s, 6→g, 7→t, 8→b, 9→g`]). Full-width digits (`０`–`９`) are handled like ASCII digits; digits of other scripts are always kept unchanged.
- **Punctuation & whitespace:** whitespace, control characters, ASCII punctuation and symbols (`.`, `-`, `/`, `\`, `;`, `|`, `^`, `,`, `#`, `&`, brackets, etc.), non-ASCII dashes, ellipses, bullets, middle dots, guillemets, `¡`, and `¿` (`–`, `—`, `…`, `•`, `·`, `«`, `»`), and common separators of other scripts (such as `،`, `।`, `。`, and `・`) collapse to a single ASCII space. Full-width ASCII characters are handled like their ASCII equivalents. Apostrophes, quotation marks, and `!` are deleted without inserting a space (`"O'Brien"` → `"obrien"`), as are other non-ASCII punctuation and symbols (such as `§`, `©`, and emoji), invisible format characters (such as soft hyphens and zero-width characters), unpaired surrogates, and Unicode noncharacters. Leading and trailing spaces are trimmed.
- **Characters newer than the platform's Unicode data:** lowercasing, Unicode normalization, and character classification use the Unicode data of the operating system (ICU) and of the .NET runtime. Output for characters that data doesn't know yet (very recently encoded ones) can differ between machines and can change when the operating system or .NET is updated, without a change in `OutputVersion`. If you store `NormalizeString` output, values that may be affected contain a letter that is still uppercase, or a code point that is unassigned (`UnicodeCategory.OtherNotAssigned`) in the Unicode data of the .NET version that produced them, so check before upgrading .NET. For the same output on every machine, pin the ICU version with .NET's [app-local ICU](https://learn.microsoft.com/dotnet/core/extensions/globalization-icu#app-local-icu) and use the same .NET major version.

```csharp
using SoftWx.Match;

// General / address normalization (keeps digits by default)
string? norm = "123 Oak St., Apt #4B".NormalizeString();                   // "123 oak st apt 4b"
norm = "  José O'Brien-Muñoz  ".NormalizeString();                         // "jose obrien munoz"
norm = "Иван-Петров".NormalizeString();                                    // "иван петров"

// Person-name typo folding for digits (0->o, 1->l, drop others)
norm = "J0hn 10pez 99".NormalizeString(digitHandling: DigitHandling.CommonTypos); // "john lopez"

// Zero-allocation span writer (zero heap allocations for ASCII inputs)
Span<char> normBuf = stackalloc char[64];
if (Transform.TryNormalizeString("  St. John O'Brien  ".AsSpan(), normBuf, out int nLen)) {
    ReadOnlySpan<char> normalized = normBuf.Slice(0, nLen);                // "st john obrien"
}
```

The `foldToEnglishChars` parameter was removed in v4.0.0. Letters of other scripts are now always kept, as `false` did; to keep Latin accents too, see [Comparing text that keeps accents](#comparing-text-that-keeps-accents) at the end of the Transform section.

### StandardizeName

Standardizes multi-word and compound person-name prefix variants on pre-normalized lowercase space-separated text (typically output of `NormalizeString`); its rules match only ASCII words, so words in other scripts pass through unchanged. Rules are **context-free** (the same rules apply to given, family, and full names) and **strictly idempotent** (calling `StandardizeName` a second time on its own output never changes it). Like `SimplifiedWord`, it is primarily intended for person names (tuned for English-language data entry, while also working well for non-English names such as Hispanic and transliterated Arabic names entered by English speakers).

- **Arabic theophoric `abd` prefixes:** consolidates separated and concatenated variants (`"abd al rahman"`, `"abdelrahman"`, `"abdurrahman"`, `"abdirahman"`) into canonical `"abdul <name>"` so the distinctive second name stands on its own, while keeping the `abdullah` family as a single word and leaving non-theophoric names (`"abdiel"`, `"abdieliz"`, `"abdias"`) and Slavic patronymic surnames (`"abdurahmanov"`) untouched. `"abdulali"` also stays one word, because `ali` is too common on its own to be distinctive.
- **Recognized two-word particle pairs:** joins `de la` → `dela`, `de los` → `delos`, `de las` → `delas`, `van der` → `vander`, `van den` → `vanden`, `van de` → `vande`, and `von der` → `vonder` into a single compound particle without joining the following word (`"maria de los angeles"` → `"maria delos angeles"`, `"de la cruz"` → `"dela cruz"`, `"van der meer"` → `"vander meer"`). For `"van de la/los/las"`, the Romance pair takes priority (`"van de la cruz"` → `"van dela cruz"`).
- **Unambiguous prefixes `mc` and `st`:** joins `mc` and `st` to the following word of 2 or more letters (`"mc donald"` → `"mcdonald"`, `"st john"` → `"stjohn"`), except before an `abd` form, `al`/`el`, `van`/`von`/`de`, or a joined particle pair (`"mc de la cruz"` → `"mc dela cruz"`, `"st al saud"` stays `"st al saud"`).
- **All other single-word particles stay separate:** `al`, `el`, `van`, `von`, `de`, `del`, `da`, `di`, `du`, `la`, `le`, `san`, `santa`, `mac`, `dos`, `della`, `dela`, `delos`, `delas`, `vander`, `vanden`, `vande`, and `vonder` never join to the following word, so roots remain visible and standalone names (`"van william"`, `"vander lee"`, `"van dyke"`, `"de leon"`) are never altered.

```csharp
using SoftWx.Match;

// Arabic theophoric normalization
string? std = "abd al rahman".StandardizeName();                    // "abdul rahman"
std = "abdurrahman".StandardizeName();                              // "abdul rahman"
std = "abd el lah".StandardizeName();                               // "abdullah"

// Recognized particle pairs (joined to each other, root stays separate)
std = "de la cruz".StandardizeName();                               // "dela cruz"
std = "maria de los angeles".StandardizeName();                     // "maria delos angeles"
std = "van der meer".StandardizeName();                             // "vander meer"
std = "van de la cruz".StandardizeName();                           // "van dela cruz"

// Unambiguous mc / st prefixes join; single-word particles stay separate
std = "mc donald".StandardizeName();                                // "mcdonald"
std = "st john".StandardizeName();                                  // "stjohn"
std = "vander lee".StandardizeName();                               // "vander lee"
std = "van dyke".StandardizeName();                                 // "van dyke"

// Zero-allocation span writer
Span<char> stdBuf = stackalloc char[64];
if (Transform.TryStandardizeName("abdelaziz".AsSpan(), stdBuf, out int sLen)) {
    ReadOnlySpan<char> standardized = stdBuf.Slice(0, sLen);        // "abdul aziz"
}
```

Because single-word particles and joined pairs stay separate from the root word, callers comparing only individual words will not automatically match spaced and fused forms such as `"dela cruz"` vs. `"delacruz"` or `"van dyke"` vs. `"vandyke"`. Joining the pairs reduces three-word compounds (`"de la cruz"`, `"van der meer"`) to two words so a general **adjacent-pair** check at match time bridges all of those — along with non-particle compounds like `"mary ann"` vs. `"maryann"`:

```csharp
// Example: match a single word in one standardized name against either a single word
// or two adjacent words in the other ("delacruz" <-> "dela" + "cruz", "vandyke" <-> "van" + "dyke",
// "maryann" <-> "mary" + "ann").
static double BestWordOrPairSimilarity(string[] words, string target) {
    double best = 0;
    for (int i = 0; i < words.Length; i++) {
        best = Math.Max(best, Similarity.DamerauOSA(words[i], target));
        if (i + 1 < words.Length) {
            best = Math.Max(best, Similarity.DamerauOSA(words[i] + words[i + 1], target));
        }
    }
    return best;
}
```

### SimplifiedWord

Produces a high-precision, pseudo-phonetic simplified form of a single pre-normalized lowercase word to collapse spelling variants into cohesive buckets while keeping distinct words separate (e.g., `"ashley"` and `"ashleigh"` both become `"ashly"`, `"schneider"` and `"schnider"` both become `"shnider"`, while `"carl"` and `"carol"` stay distinct as `"karl"` and `"karel"`). It is primarily intended for person names, though it may be applicable to other domains. The rules are tuned for English-language data entry, while also working well for non-English names (such as Hispanic and transliterated Arabic names) in the context of English-speaker data entry. Its rules are for ASCII letters (`a`–`z`); words in other scripts pass through unchanged, except that repeated characters are collapsed to one.

```csharp
using SoftWx.Match;

// Thread-safe static and extension methods
string? key = Transform.SimplifiedWord("ashleigh");         // "ashly"
key = "schneider".SimplifiedWord();                         // "shnider"

// ReadOnlySpan<char> overload (avoids substring allocation)
key = "allen smith".AsSpan(0, 5).SimplifiedWord();          // "alen"

// Zero-allocation span writer for high-throughput indexing
Span<char> buffer = stackalloc char[64];
if (Transform.TrySimplifiedWord("jacqueline".AsSpan(), buffer, out int written)) {
    ReadOnlySpan<char> simplified = buffer.Slice(0, written); // "jakeline"
}
```

### Comparing text that keeps accents

Before v4.0.0, `NormalizeString` took a `foldToEnglishChars` parameter. Passing `false` kept every letter as it was, lowercased and in Unicode Form C. `NormalizeString` now always keeps the letters of non-Latin scripts, so for most text the default does what `false` did. The difference is accents: Latin letters are always folded to ASCII (`"é"` → `"e"`), and combining marks (such as accents and optional vowel marks) are stripped from Greek, Cyrillic, Armenian, Hebrew, and Arabic letters.

How to prepare strings before calling the `Distance` and `Similarity` methods is the caller's decision and responsibility: those methods compare exactly the characters they're given. `NormalizeString`, although primarily intended for use in combination with the other `Transform` methods, may also be useful for removing differences considered to be noise before calling the `Distance` and `Similarity` methods. If you need accents kept, the function below is an example of preparation that does nearly what `foldToEnglishChars: false` did. It differs only for characters that are rare in names: non-ASCII symbols, format characters (such as soft hyphens and zero-width characters), private-use and unassigned characters, and digits other than `0`–`9` become a space here, where the old option deleted them. Its output works with `Distance` and `Similarity`, but not with `StandardizeName` or `SimplifiedWord`, whose rules expect Latin letters folded to ASCII.

```csharp
using System.Text;
using System.Text.RegularExpressions;
using SoftWx.Match;

static string NormalizeForComparison(string text) {
    // Combine each letter and its accent marks into one character where possible (Unicode Form C),
    // so a decomposed "e" + accent and a precomposed "é" compare as equal
    text = text.Normalize(NormalizationForm.FormC);
    // Normalize case differences to all lowercase
    text = text.ToLowerInvariant();
    // Delete apostrophes and quotation marks, including typographic ones, and "!", without leaving a space,
    // so "O'Brien" and "O’Brien" both become "obrien"
    text = Regex.Replace(text, "['\"`´‘’“”!]", "");
    // Replace each run of characters other than letters, accent marks, and digits 0-9 with a single space
    text = Regex.Replace(text, @"[^\p{L}\p{M}0-9]+", " ");
    // Remove leading and trailing spaces
    return text.Trim();
}

string a = NormalizeForComparison("  José O’Brien-Muñoz  ");   // "josé obrien muñoz"
string b = NormalizeForComparison("JOSÉ O'BRIEN MUÑOZ");        // "josé obrien muñoz"
double similarity = Similarity.DamerauOSA(a, b);                 // 1
```

## Benchmarks

Benchmarks use [BenchmarkDotNet](https://benchmarkdotnet.org/) and can be run with:

```bash
dotnet run --project SoftWx.Match.Benchmark -c Release
```

## Companion Tools

The [`tools/`](https://github.com/softwx/SoftWx.Match/tree/master/tools) folder holds two desktop apps and a command-line tool for working with name words (.NET 10,
Windows and Linux; the desktop apps use Avalonia UI). They have their own solution and are not part of the NuGet package.

- **Simplified Name Grouper** edits name groups: links between `SimplifiedWord` keys that are spellings,
  nicknames, cultural forms or abbreviations of the same name, each with a similarity.
- **Word Match Visualizer** shows the words that best match a typed name word, and how similar each method finds them.
- **Name Transform** (`transform`) shows what the Transform functions make of a name: its normalized and
  standardized forms, and each word with its `SimplifiedWord` key.

Their data is in the shared [`Data/`](https://github.com/softwx/SoftWx.Match/tree/master/Data) folder, also used by the library tests: name word counts based on
US Census and North Carolina voter names (word, given-name and family-name counts), and the name groups.
See [tools/README.md](https://github.com/softwx/SoftWx.Match/blob/master/tools/README.md) for details.

To run the apps without building them, download the apps and their data for your system from the
[latest release](https://github.com/softwx/SoftWx.Match/releases/latest), then unpack it and run any of them.
No install required.

- Windows: [SoftWx.Match.Tools-win-x64.zip](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.Tools-win-x64.zip)
- Linux: [SoftWx.Match.Tools-linux-x64.tar.gz](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.Tools-linux-x64.tar.gz)
  (unpack with `tar -xzf SoftWx.Match.Tools-linux-x64.tar.gz`)

From v5.1.0 on, you can check that GitHub Actions built a download from the source code in this repository. With the
[GitHub CLI](https://cli.github.com/), run `gh attestation verify <downloaded file> --repo softwx/SoftWx.Match`. This
also works for the [database example](#database-example) downloads.

## Name Groups

`SimplifiedWord` puts many spellings of a name in one bucket, but not all of them, and it can't know that Bill is William. Name groups link those buckets. [`Data/namegroups.csv`](https://github.com/softwx/SoftWx.Match/blob/master/Data/namegroups.csv) is a starter set, also included in the [companion tools](#companion-tools) download. It is meant as source data rather than a production file: a serious application would normally load it into its own database and maintain it there. The source of the Simplified Name Grouper is a good starting point for an editor that works with your database instead of a CSV file.

Each row links a group's main key to one member:

| Column | Meaning |
|---|---|
| `main`, `simplified` | The `SimplifiedWord` keys of the group's main name and of the member |
| `similarity` | How alike the two are, above 0 and up to 1 |
| `reason` | Spelling, Nickname, Cultural (a form from another language) or Abbreviation |
| `main_example`, `example` | A common name word for each key |
| `note` | Optional comment |
| `reviewed` | The date a person last reviewed the row, or empty if no one has |

### Using the groups in your code

A main key and its member have the member's similarity. Two members of the same group have the product of their similarities. Don't follow links from one group into another, because unrelated names soon end up connected. If two keys are linked in more than one way, use the highest similarity.

```csharp
using System.Globalization;
using SoftWx.Match;

// Every group each key belongs to, with its similarity there. A main key is in its own group at 1.
var groups = new Dictionary<string, Dictionary<string, double>>();
foreach (string line in File.ReadLines("namegroups.csv").Skip(1)) {
    string[] f = line.Split(',');   // the first three columns never contain commas or quotes
    Add(f[0], f[0], 1);
    Add(f[1], f[0], double.Parse(f[2], CultureInfo.InvariantCulture));
}

double similarity = GroupSimilarity("william", "bill");    // 0.95
similarity = GroupSimilarity("bill", "guillermo");         // 0.8075 (0.95 × 0.85)
similarity = GroupSimilarity("william", "robert");         // 0

void Add(string key, string main, double similarity) {
    if (!groups.TryGetValue(key, out var mains)) groups[key] = mains = [];
    mains[main] = similarity;
}

// The similarity of two words already prepared with NormalizeString and StandardizeName.
double GroupSimilarity(string word1, string word2) {
    string key1 = word1.SimplifiedWord()!, key2 = word2.SimplifiedWord()!;
    if (key1 == key2) return key1.Length > 0 ? 1 : 0;   // two missing names are not a match
    if (!groups.TryGetValue(key1, out var mains1) || !groups.TryGetValue(key2, out var mains2)) return 0;
    return mains1.Keys.Intersect(mains2.Keys).Select(m => mains1[m] * mains2[m]).DefaultIfEmpty(0).Max();
}
```

These are raw similarities. The Visualizer shows lower ones because it subtracts a confidence penalty for each method, and more for short keys: william and bill have 0.81 there (0.95 − 0.09 for a name group − 0.05 for the 3-letter key `bil`). If you combine group similarities with other methods, you will probably want similar penalties.

The same key, main and similarity rows work as a database table, joined to itself on the main key. The keys depend on the `SimplifiedWord` rules, so use the `namegroups.csv` from the same release as your version of the library.

### Adding and reviewing groups

You can add links one at a time in the Simplified Name Grouper, or have an AI agent or your own algorithm propose them in bulk for a person to check:

1. The agent or algorithm writes its candidates to `namegroups.new.csv`, beside `namegroups.csv`. See [Proposing new mappings](https://github.com/softwx/SoftWx.Match/blob/master/tools/README.md#proposing-new-mappings) for the format.
2. The Grouper adds them to `namegroups.csv` with `reviewed` empty. If a candidate would change an existing link, it asks first.
3. **View > Review List** lists the links not yet reviewed. For each one, accept it with **Reviewed** (Ctrl+Enter), adjust it and save, or delete it. The Grouper records the date and moves to the next, so a long list goes quickly.

The Visualizer uses all the links, reviewed or not, so you can see the effect of a candidate before approving it. When you load the file into your own system, you can use `reviewed` to take only the links a person has approved.

### Finding gaps in your own data

The groups most worth adding are those for the names your data contains most often:

1. Build a word counts file from your names with [`WordCountsBuilder`](https://github.com/softwx/SoftWx.Match/blob/master/tools/README.md#building-a-word-counts-file) (run from the source code). It lists the most common words first. Open it in both apps with **File > Open Word Counts**.
2. Working down from the top, type each word in the Word Match Visualizer. Look for variants and nicknames you know that are missing from the list or have a low similarity, and for ones found only by a method such as Damerau-Levenshtein rather than by simplified name or name group.
3. Add the missing links in the Grouper, then choose **File > Reload** in the Visualizer to see the effect.

Pairs of records you already know are the same person are another good source: look for name words that differ between the two and aren't linked yet.

## Database Example

The [`database/`](https://github.com/softwx/SoftWx.Match/tree/master/database) folder shows how to store person names
so that they can be searched and compared with this library: tables for SQLite and SQL Server, a small SQLite example
database, and a C# class that keeps the tables up to date. It is not part of the NuGet package. See
[database/README.md](https://github.com/softwx/SoftWx.Match/blob/master/database/README.md) for the apps and the code,
[database/DESIGN.md](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md) for the design of the tables, and
[LESSONS.md](https://github.com/softwx/SoftWx.Match/blob/master/LESSONS.md) for lessons from a production person-matching system.

To try searching a sample database of 10,000 made-up people, download it with its two apps (Search Visualizer, and
Person Builder, which makes larger databases). There is nothing to install: unpack it and run `SearchVisualizer`.

- Windows: [SoftWx.Match.DatabaseExample-win-x64.zip](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.DatabaseExample-win-x64.zip)
- Linux: [SoftWx.Match.DatabaseExample-linux-x64.tar.gz](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.DatabaseExample-linux-x64.tar.gz)
  (unpack with `tar -xzf SoftWx.Match.DatabaseExample-linux-x64.tar.gz`)

## Background

Years ago, I developed a complete person-matching algorithm for lookup and record linkage in a large system. It stored each person's name in two fields, givenNames and familyNames, each of which could hold multiple name words. I found that normalizing and standardizing names made name matching much more successful. The matching itself used a combination of simplified names (an improved version of that function is included here as `SimplifiedWord`), Damerau-Levenshtein distance, sorted bigrams, and a more traditional phonetic algorithm (not Soundex). Simplified names were also paired with a weighted grouping mechanism that connected buckets: spelling variants of the same canonical name that were spread across more than one bucket, nicknames, non-English names translated to English (Guillermo → William), and name abbreviations. This grouping made it easy to link variant spellings of a nickname to the variant spellings of the canonical name. This worked much better than a simple nickname lookup table, which typically only considers the most common spelling. This focus on name variants was needed because it seems common for people to be given extremely creative spellings of common given names. For example, our database held over 100 legal name spellings of Jacqueline, and many of them did not match well at all using distance functions like Damerau-Levenshtein or phonetic algorithms like Double Metaphone.

This library includes the normalization, standardization, and word simplification transforms, Damerau-Levenshtein distance, bigram similarity (the `sortPairs` option of `BigramDice` ignores letter order within each bigram, as that system did), and the Double Metaphone and Amphone phonetic algorithms.

Name grouping is supported by a data file and the [companion tools](#companion-tools) rather than by the NuGet package. `Data/namegroups.csv` is a starter set of groups covering spelling variants, nicknames, names translated from other languages, and abbreviations. Use it as is, or extend it with the Simplified Name Grouper to suit your own names. See [Name Groups](#name-groups) for how to use it in your own code.

## Release Notes

**v5.1.0**
- The NuGet package has no changes in this release and stays at 5.0.0
- Added two apps to the database example, with [their own download](#database-example) for Windows and Linux:
  - **Search Visualizer** searches a database of people by name, birthdate, or both, allowing for mistakes in either one. It rates each match Solid, Possible, or No Match, shows how each word was scored, and lets you change the settings
  - **Person Builder** makes sample databases of up to 1,000,000 made-up people. The download includes one with 10,000
- Added the [code behind Search Visualizer](https://github.com/softwx/SoftWx.Match/tree/master/database/examples/PersonSearch) as an example of a complete person search: SQL that finds likely people, and C# that scores them with this library
- Added [LESSONS.md](https://github.com/softwx/SoftWx.Match/blob/master/LESSONS.md), about what I learned from using name matching to make decisions about real people
- `PersonNameDatabase` loads names in about 40% less time on SQLite. Its methods for preparing names the way the database does (`Standardize`, `SplitWords`, `SimplifiedKey`, and `PhoneticCode`) are now public, and `ValidateDatabaseInfo` was added
- `lowweightwords.sql` has 87 more words: initials, suffixes, and particles from more languages. They are in a separate v5.1.0 block that you can load or leave out. That block also raises the weight of `von` from `0.3` to `0.5`. The script is for new databases; if yours already has names, use `SetWordWeight` for the words you want
- Updated the name groups in `Data/namegroups.csv`, mostly with links between spellings of short names, such as Fay and Faye
- Word Match Visualizer: raises the default penalty for Simplified name from 0.04 to 0.08, and for Name group from 0.05 to 0.09
- Simplified Name Grouper and Word Match Visualizer: if a word counts file can't be opened, the one already in use stays

**v5.0.1**
- Word Match Visualizer: lists the typed word first as an *Exact* match when in the word counts, shows the group reason (such as *Group-Nickname*) in the match list, keeps more popular words on ties at the bottom of the list, and raises the default Amphone penalty from 0.20 to 0.22

**v5.0.0**
- **Breaking:** Removed the `isFamilyName` parameter from `StandardizeName` and `TryStandardizeName`. The same rules now apply to given, family, and full names
- **Breaking:** `StandardizeName` joins two-word particles to each other but not to the root word (`"de la cruz"` gives `"dela cruz"`, `"van der meer"` gives `"vander meer"`), and single particles stay separate (`"van dyke"`, `"vander lee"`). Only `mc` and `st` still join the next word (`"mc donald"` gives `"mcdonald"`)
- **Breaking:** Comparing single words no longer matches spaced and joined spellings such as `"van dyke"` and `"vandyke"`; compare adjacent words too (see [StandardizeName](#standardizename) for an example)
- **Breaking:** Small fixes to Arabic `abd` names (`"abdur allah"` gives `"abdullah"`, `"abd esh shakur"` gives `"abdul shakur"`, `"abdieliz"` stays whole), and standardizing a name twice now always gives the same result as once
- **Breaking:** `Transform.OutputVersion` is now `5`: rebuild stored `StandardizeName` values
- Added [`Amphone`](#amphone), a new phonetic algorithm for names in the United States, with one code per word, `Match`, configurable code length, `ReadOnlySpan<char>` overloads, and no allocations beyond the returned strings. Names that share a code are about 2.5 times as likely to be variants of one name as with Double Metaphone's primary codes
- The Word Match Visualizer also matches by `Amphone` codes, with its own confidence penalty and code length
- The [companion tools](#companion-tools) and the North Carolina word counts use the new `StandardizeName` rules
- Added a [database example](https://github.com/softwx/SoftWx.Match/blob/master/database/README.md) for SQLite and SQL Server, with C# code that keeps its tables up to date
- The companion tools say "similarity" where they said "strength" or "score", and the `strength` column of `namegroups.csv` is now `similarity`. The tools still read files with the old column name
- Added 206 reviewed links to the starter set of [name groups](#name-groups), which now has 771

**v4.1.0**
- Added `JaroWinkler` (`ISimilarity`) and `Similarity.JaroWinkler` (Winkler's comparator, `strcmp95`) with configurable prefix scale, `ReadOnlySpan<char>` and `minSimilarity` overloads, and zero steady-state heap allocations (on `.NET 10`, about 2.2–2.8× as fast as a direct C# port of Winkler's `strcmp95` C code on person names, and 1.8–10× as fast on longer strings)
- Added `BigramDice` (`ISimilarity`) and `Similarity.BigramDice`, bigram similarity (Sørensen-Dice coefficient), with an option that is more forgiving of swapped letters, `ReadOnlySpan<char>` and `minSimilarity` overloads, and zero steady-state heap allocations (on `.NET 10`, about 8–10× as fast on person names, and 6–18× as fast on longer strings, as a straightforward C# implementation that collects the bigrams as strings in a list or dictionary, whichever is faster)
- Added `Editex` (`IDistance`, `ISimilarity`), `Distance.Editex`, and `Similarity.Editex`, Zobel and Dart's phonetic edit distance, which scores letters that can sound alike as closer, with `ReadOnlySpan<char>`, `maxDistance`, and `minSimilarity` overloads, similarity that repeated letters can't inflate, and zero steady-state heap allocations (on `.NET 10`, about 40–45× as fast on person names, and about 45× as fast on longer strings, as a direct C# port of the `textdistance` Python implementation)
- Added `DoubleMetaphone`, Lawrence Philips' Double Metaphone phonetic codes (the same codes as his original C++ code and most other implementations), with configurable code length, `Match` at Philips' strong, normal, and minimal levels, `ReadOnlySpan<char>` overloads, and no allocations beyond the returned strings (on `.NET 10`, about 2.2–2.7× as fast as a direct C# port of Philips' C++ code on person names, and 2.3–4.4× as fast on longer names)
- Added the [companion tools](#companion-tools) (not part of the NuGet package): the Simplified Name Grouper and Word Match Visualizer desktop apps and the Name Transform command-line tool for Windows and Linux, with name word counts and name groups, downloadable from each GitHub Release

**v4.0.0**
- **Breaking:** Dropped the `netstandard2.0` target (including .NET Framework support); the library now targets `.NET 8` and `.NET 10`. Use v3.3.0 for older targets
- **Breaking:** `null` is now treated exactly like `""` in every `Levenshtein` and `DamerauOSA` `Distance` and `Similarity` overload (instance, static, and extension methods), matching the `ReadOnlySpan<char>` overloads. The only results that change are comparisons of `null` with `""`:
  - `Similarity(null, "")` returns 1 (previously 0)
  - `Similarity(null, "", minSimilarity)` returns 1 (previously 0 when `minSimilarity` is 0, otherwise -1)
  - `Distance(null, "", maxDistance)` with a negative `maxDistance` returns 0 (previously -1)
- **Breaking:** `SimplifiedWord` writes the hard c sound as `k` instead of `c`: `"carl"` gives `"karl"` and `"jacqueline"` gives `"jakeline"`. Buckets keep the same members, except that a k sound spelled before `ch` with a letter other than c is kept (`"akchurin"` gives `"akchuren"`, previously `"achuren"`). Regenerate any stored `SimplifiedWord` values
- **Breaking:** `NormalizeString` keeps the letters and digits of non-Latin scripts (such as Cyrillic, Greek, Arabic, Devanagari, and Chinese) instead of deleting them, so names written in those scripts no longer normalize to `""` and match each other. Latin letters are still folded to ASCII, and more of them are folded the way names using them are usually written in English, where they were previously deleted: `ə→a` (`"Əliyev"` gives `"aliyev"`), `ŋ→ng`, `ɛ→e`, `ɔ→o`, `ƶ→z`, Hausa `ɓ ɗ ƙ ƴ→b d k y`, and others. Rarer Latin letters are now kept instead of deleted, and Catalan `l·l` stays one word (`"Col·lell"` gives `"collell"`). Combining marks (such as accents and optional vowel marks) are stripped from Greek, Cyrillic, Armenian, Hebrew, and Arabic letters, and common separators of other major scripts (such as `،`, `।`, `。`, and `・`) and the ellipsis `…` become spaces. Regenerate stored values built from text containing such characters
- **Breaking:** Removed the `foldToEnglishChars` parameter from `NormalizeString` and `TryNormalizeString`. Code that calls these methods must be recompiled, and calls that pass the argument must drop it. The default now keeps other scripts as `false` did; to keep Latin accents too, see [Comparing text that keeps accents](#comparing-text-that-keeps-accents)
- **Breaking:** `StandardizeName` joins multi-word particles (`van der`, `van den`, `van de`, `von der`, `de la`, `de los`, `de las`) only with `isFamilyName: true`, because in a given or full name they can be part of a given name (`"maria de los angeles"`): `"de la cruz".StandardizeName()` gives `"de la cruz"` (previously `"delacruz"`). Single-word `van`, `von`, and `de` also join only with `isFamilyName: true`, including split forms (`"de lacruz"`, `"van derpool"`); pre-joined particles (`vander`, `mc`, `st`, ...) are still joined by default
- **Breaking:** `StandardizeName` never joins Arabic `al` or `el`, so the root stands on its own: with `isFamilyName: true`, `"al saud"` gives `"al saud"` (previously `"alsaud"`)
- **Breaking:** `StandardizeName` no longer joins a particle onto a following `abd` name or onto another particle that has a word of its own to join: with `isFamilyName: true`, `"de abd al rahman"` gives `"de abdul rahman"` (previously `"deabd alrahman"`) and `"von la roche"` gives `"von laroche"` (previously `"vonla roche"`). With `isFamilyName: true`, it also joins the Portuguese particle `dos` (`"dos santos"` gives `"dossantos"`)
- Fixed `NormalizeString` and `TryNormalizeString` throwing `ArgumentException` for input containing an unpaired surrogate (malformed UTF-16) or U+FFFE (a byte-swapped byte order mark); these are now deleted
- Added `Transform.OutputVersion`, the major version in which `Transform` output last changed, to store with values built from `Transform` output so you know when to rebuild them
- Faster (measured against v3.3.0 on `.NET 10`): `NormalizeString` on ASCII input is ~30–60% faster (about the same on non-ASCII input), `StandardizeName` is ~15–20% faster, and `SimplifiedWord` is ~10% faster. Also code simplifications across `DamerauOSA`, `Levenshtein`, and `Transform`

**v3.3.0**
- **Breaking:** Fixed `StandardizeName` wrongly splitting some names that follow or start with `abd`. Results change for the affected names:
  - A separate `abd` no longer splits an article off the following word: `"abd albert"` stays `"abd albert"` (previously `"abdul bert"`), and rare spellings like `"abd elaziz"` are left whole (previously `"abdul aziz"`)
  - Joined names ending in a Slavic patronymic spelled `-ow`, `-ew`, `-owa`, `-ewa`, or `-ic` are no longer split: `"abdurachmanow"` stays `"abdurachmanow"` (previously `"abdul rachmanow"`)
- **Breaking:** `StandardizeName` recognizes more Arabic `abd` name spellings, so results change for names that use them:
  - Persian/Turkish `ol`, South Asian `ool`, and Dutch/Indonesian `oel` articles: `"abdolreza"` gives `"abdul reza"`, `"abdool"` gives `"abdul"`, and `"abdoelrahman"` gives `"abdul rahman"`
  - West African `abdou` + root: `"abdourahman"` gives `"abdul rahman"`
  - Two-letter sun letters: `"abd adh dhahir"` gives `"abdul dhahir"`
  - `"abdur"` and `"abdus"` as separate words give `"abdul"`: `"abdur karim"` gives `"abdul karim"`
  - The three-letter divine names haq, hak, hay, hai, and rab: `"abdelhaq"` gives `"abdul haq"`
- `NormalizeString` with `foldToEnglishChars: false` no longer allocates when checking letters outside the Basic Multilingual Plane (surrogate pairs) on `.NET 8+`
- Faster (measured against v3.2.0 on `.NET 10`, with unchanged results): `TryNormalizeString` on ASCII input is ~50% faster, `NormalizeString` on ASCII input is ~8–10% faster, and unbounded `DamerauOSA` distance is ~15–25% faster on strings of 25 characters or more. Also code simplifications in `Transform`, `Levenshtein`, and `DamerauOSA`

**v3.2.0**
- Added the `Transform` class: `NormalizeString` (folds case, diacritics/Unicode letters, digits, punctuation, and whitespace), `StandardizeName` (standardizes Arabic `abd` names and multi-word surname particles), and `SimplifiedWord` (pseudo-phonetic word simplification), with `ReadOnlySpan<char>` overloads and `Try*` span writers on `.NET 8+` (`TryNormalizeString` allocates only for non-ASCII input)
- `Levenshtein` and `DamerauOSA` instances are now stateless and thread-safe, sharing the static methods' scratch buffers; the `expectedMaxStringLength` constructor argument is still validated but no longer has any effect
- Merged the bounded and unbounded edit distance paths into one DP loop per algorithm, and simplified null handling and buffer acquisition, cutting the edit distance code by over a quarter with unchanged results
- Edit distance scratch buffers are now one per-thread buffer allocated on first use at 512 elements (2 KB for `Levenshtein`, 4 KB for `DamerauOSA`) and doubled as needed up to 4096 elements (16 KB / 32 KB), with `ArrayPool` for longer inputs on `.NET 8+` and a transient array on `netstandard2.0`; static methods no longer allocate or rent for strings between 512 and 4096 chars

**v3.1.0**
- Added `ReadOnlySpan<char>` default interface methods to `IDistance` and `ISimilarity` on `.NET 8+` without breaking existing implementers
- Improved single-algorithm source copyability: moved `CharSpan`/`IntSpan` aliases to per-file `#if NET8_0_OR_GREATER` directives (making `SpanShim.cs` `netstandard2.0`-only) and split `Distance`/`Similarity` into `partial` classes alongside `Levenshtein.cs` and `DamerauOSA.cs`
- Switched instance and `netstandard2.0` thread-local scratch buffers to geometric growth from a 32-element minimum to avoid repeated reallocations on varying word lengths
- Hardened `netstandard2.0` `IntSpan.Slice` to reject nonzero start offsets in Release builds as well as Debug
- Added Debug test runs and standalone single-algorithm copyability checks to CI, and documented direct file-copying and ordinal/normalization behavior in README

**v3.0.2**
- Added an internal `netstandard2.0` span shim (`CharSpan`/`IntSpan`, zero-overhead aliases for `ReadOnlySpan<char>`/`Span<int>` on `.NET 8+`) to unify core DP algorithms and helper paths across target frameworks
- Consolidated duplicated fast-path, `Similarity`, and static facade logic, cutting library code size by ~28% and eliminating mid-method `#if` directives while preserving `.NET 8+` performance
- Minor internal code cleanup and benchmark setup deduplication

**v3.0.1**
- Updated copyright attribution to Steve Hatchett, removed inactive company metadata, and added `SPDX-License-Identifier: MIT` headers
- Updated blog links to HTTPS
- Added consumer-level NativeAOT publish and execution smoke test in CI/Release

**v3.0.0**
- Multi-targeted `netstandard2.0`, `net8.0`, and `net10.0` (dropped obsolete `netstandard1.0`)
- Enabled nullable reference types, trimming/NativeAOT compatibility, .NET analyzers, and built-in Source Link with `.snupkg` symbols
- Added `ReadOnlySpan<char>` overloads (`.NET 8+`), zero-allocation static methods (`stackalloc`/`ArrayPool` on `.NET 8+`, capped thread-local cache on `netstandard2.0`), capped instance buffer retention, lazy `maxDistance` initialization, SIMD `CommonPrefixLength`, and `O(1)` fast paths
- Fixed `Similarity` returning `1.0` when one string was a prefix or suffix of the other (e.g. `""` vs `"abc"`, `"a"` vs `"ab"`)
- Fixed inverted `null` handling in `Similarity.DamerauOSA` and `Helpers.NullSimilarityResults`
- Fixed fractional and `NaN` `maxDistance` handling in `Levenshtein.Distance` and `DamerauOSA.Distance`
- Added missing `ISimilarity` interface declaration to `DamerauOSA`
- Migrated unit tests to SDK-style MSTest and benchmarks to BenchmarkDotNet; added GitHub Actions CI/Release workflows

**v2.0.3** Added DamerauOSA similarity functions, minor speed improvements to Levenshtein distance functions

**v2.0.2** Corrected some comments, added Levenshtein similarity functions, added XML docs

**v2.0.1** Fixed error in README, fixed bug in DEBUG conditional code, added detail to nuspec file

**v2.0.0** Restructured classes to better accommodate future additions

**v1.1.0** Added maxDistance version of Levenshtein, added instantiable class versions, added unit tests, added benchmark project, moved to .NET Standard 1.0 library project, added NuGet package creation

**v1.0.0** Initial version containing basic Levenshtein and Damerau-Levenshtein functions from blog posts
