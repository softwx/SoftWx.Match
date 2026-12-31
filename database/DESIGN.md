# Database design

How to store person names so that they can be searched and compared with the [SoftWx.Match](https://github.com/softwx/SoftWx.Match) library, and why the example in this folder is built the way it is. The schemas are the same for SQLite and SQL Server (including Azure SQL Database).

For the apps that search a sample database, and the code you can reuse, see [README.md](https://github.com/softwx/SoftWx.Match/blob/master/database/README.md). For lessons from a production person-matching system, see [LESSONS.md](https://github.com/softwx/SoftWx.Match/blob/master/LESSONS.md).

- [How this fits into a larger system](#how-this-fits-into-a-larger-system)
- [Creating a database](#creating-a-database)
- [The tables](#the-tables)
- [Keeping the derived data up to date](#keeping-the-derived-data-up-to-date)
- [Loading name groups](#loading-name-groups)
- [Finding candidate people](#finding-candidate-people)
- [How the example search works](#how-the-example-search-works)
- [Extending name-only blocking](#extending-name-only-blocking)
- [Bigram tables](#bigram-tables)
- [Indexing the first letters of name words](#indexing-the-first-letters-of-name-words)

## How this fits into a larger system

Matching people in a real application has two stages:

1. **Finding candidates (blocking):** narrow millions of records down to a short list. Look for name words that match the search through simplified keys, name groups, or phonetic codes, and for other attributes such as a birthdate, address, or identifier. Birthdate is one of the most useful, especially if the search allows for common mistakes such as a swapped month and day.
2. **Scoring candidates:** compare each person on the short list with the search, using one or more of the library's comparisons (`SimplifiedWord` with name groups, `Amphone`, `DamerauOSA`, `BigramDice`, `Editex`, `JaroWinkler`), and give each word its weight. You don't need all of them. In practice, `SimplifiedWord` with name groups does most of the work, and the others catch cases that it misses.

The tables support both stages. `examples/PersonSearch` shows one complete way to do them, but expect to change its scoring for your own system. The right thresholds, weights, and rules depend on your data, and on what a wrong match costs you.

> If another attribute, such as a birthdate or an account number, already narrows the candidates to a small set, skip the name search of stage 1 and score those people directly.

### Three terms

- **Weight** (`NameWord.Weight`, `PersonName.TotalWeight`): how much a word matters, from above 0 to 1.
- **Similarity** (`SimplifiedNameGroup.Similarity`): how alike two words are, from 0 to 1.
- **Score**: how well two people or two full names match, combining similarities and weights.

### Where should the logic live?

Maintaining names (adding, editing, and deleting) and matching them don't have to happen in the same place. For example, a .NET service can keep the tables up to date with `PersonNameDatabase`, while stored procedures do the matching.

**Matching in the database** is the most flexible. SQL scripts, batch jobs, reports, and applications in any language can all share the same matcher.

- **With plain SQL:** works on any database, including Azure SQL Database. Plain SQL can do all of the matching if the search words arrive already standardized, with their simplified keys and `Amphone` codes, or if you are looking for duplicates among people already in the database. Precomputed tables such as [`BigramMatch`](#bigram-tables) can support scoring too.
- **With the library's functions added to SQL:** queries can also standardize raw search text, and compute edit distances and bigram similarities as they run.
  - **SQL Server:** possible on your own server and on Azure SQL Managed Instance, but not on Azure SQL Database. It needs `clr enabled`, a .NET Framework 4.8 assembly marked `SAFE`, and, from SQL Server 2017 on, a signed or trusted assembly (`sys.sp_add_trusted_assembly`). This repository has no .NET Framework version of the library. Converting its standalone classes is straightforward, though code that uses `Span` must be rewritten.
  - **SQLite:** works with the library as it is. In a .NET app, register the functions on the connection with `SqliteConnection.CreateFunction`. For other clients, the library's NativeAOT support lets you compile a small loadable extension. SQLite doesn't store code in the database file, so each client has to load it.

**Matching in an application or a shared .NET service** runs the library directly in memory, with no database restrictions. Applications in other languages can use it through a web service, but plain SQL scripts can't.

## Creating a database

Run these scripts in order:

1. `sqlite/schema.sql` or `sqlserver/schema.sql`
2. `lowweightwords.sql`, before you add any names
3. Optionally, `sqlite/example.sql` or `sqlserver/example.sql`, which adds two sample people

With `sqlcmd`, pass `-I -f 65001`. The filtered indexes need `-I` (`QUOTED_IDENTIFIER`), and `-f 65001` reads the accented letters correctly.

`sqlite/example.db` is a SQLite database made from those three scripts. If you change one of them, delete the file and rebuild it from the `database` folder:

```bash
sqlite3 sqlite/example.db ".read sqlite/schema.sql" ".read lowweightwords.sql" ".read sqlite/example.sql" "VACUUM"
```

## The tables

Solid lines are foreign keys. The dotted line is a match by value, on purpose without a foreign key. `DatabaseInfo` stands alone.

```mermaid
erDiagram
    Person ||--|{ PersonName : "has"
    PersonName ||--o{ PersonNameToNameWord : "is made of"
    NameWord ||--o{ PersonNameToNameWord : "is in"
    NameWord }o..o{ SimplifiedNameGroup : "Simplified is a key of"

    Person {
        int PersonId PK
        date Birthdate "null if unknown"
    }
    PersonName {
        int PersonNameId PK
        int PersonId FK
        text GivenNames "as entered"
        text FamilyNames "as entered"
        text StandardizedGivenNames
        text StandardizedFamilyNames
        float TotalWeight "sum of word weights"
        bit NeedsUpdate "1 until built"
    }
    PersonNameToNameWord {
        int PersonNameId PK, FK
        tinyint NameType PK "1 given, 2 family"
        tinyint Position PK "from 1"
        int NameWordId FK
    }
    NameWord {
        int NameWordId PK
        text Word UK
        float Weight "default 1"
        text Simplified "SimplifiedWord"
        text PhoneticCode "null if none"
        int Frequency "distinct people"
    }
    SimplifiedNameGroup {
        text MainSimplified PK
        text MemberSimplified PK
        float Similarity
        text Reason "Spelling, Nickname, Cultural, Abbreviation"
        date Reviewed "null if not yet"
    }
    DatabaseInfo {
        tinyint DatabaseInfoId PK "always 1"
        int TransformOutputVersion
        text DigitHandling
        text PhoneticAlgorithm
    }
```

### How a name spreads through the tables

A name is standardized with `NormalizeString(digitHandling: DigitHandling.CommonTypos)` and then `StandardizeName()`, and split into words. Each word gets a `SimplifiedWord()` key and an `Amphone.Encode(word)` code (up to 5 characters, the default):

```mermaid
flowchart TD
    A["PersonName<br>GivenNames: María de los Ángeles<br>FamilyNames: Portillo-Gómez"]
    A -->|"NormalizeString"| B["maria de los angeles<br>portillo gomez"]
    B -->|"StandardizeName"| C["StandardizedGivenNames: maria delos angeles<br>StandardizedFamilyNames: portillo gomez"]
    C -->|"split into words"| D["PersonNameToNameWord<br>given 1 maria, given 2 delos, given 3 angeles<br>family 1 portillo, family 2 gomez"]
    D --> E["NameWord, one row per word<br>Word, Weight, SimplifiedWord, Amphone code"]
    E --> F["maria: 1, maria, MRA<br>delos: 0.3, delus, TLSE<br>angeles: 1, angeles, ANJLS<br>portillo: 1, portilo, PRTLO<br>gomez: 1, gomes, KMSO"]
    F -->|"sum of the weights"| G["PersonName.TotalWeight = 4.3"]
```

`delos` is already in `NameWord` with a weight of `0.3`, from `lowweightwords.sql`, so the name's `TotalWeight` is `4.3`.

### Why the tables are structured this way

**`Person` and `PersonName` are separate.** One person often has several names over time: maiden, married, preferred, or legal names, or other spellings. `Person` holds almost nothing, so that you can replace it with the person table your system already has.

**`PersonName` stores the names both as entered and standardized.** Standardizing removes much of the noise that spoils matching, such as case, accents, punctuation, stray digits, and different spacing. Storing the result saves doing it again for every candidate. The names as entered are still the originals, for display and for rebuilding everything else if the library's rules change. A missing given or family name is stored as `''`, not `NULL`, so that queries and code don't have to handle both. A `CHECK` requires at least one of the two.

**Each distinct word is stored once, in `NameWord`.** Working with single words lets matching handle extra or missing middle names, initials, and different word orders. In a large database, tens of millions of names share only a few hundred thousand words. Storing the key, code, weight, and frequency once per word keeps the indexes small and lookups fast. It also means that a new weight or a new phonetic rule changes hundreds of thousands of rows instead of tens of millions.

**`NameWord.PhoneticCode` is `NULL`, never `''`, when a word has no code.** Words without Latin letters have no `Amphone` code. With `NULL`, `WHERE PhoneticCode = @Code` can't match two unrelated words that both have none. A `CHECK` enforces this.

**`PersonNameToNameWord` keeps the field and the position.** With `NameType` (1 for given, 2 for family) and `Position` (from 1 in each field), scoring can tell when words are swapped or in another order, and can find neighboring words. The index on `NameWordId` still finds a word in either field.

**`PersonName.TotalWeight` is stored.** Scoring a candidate usually needs the total weight of all its words, including those that didn't match. Storing the total saves reading them. A word that is in a name twice is counted twice, as in word-by-word scoring. (`examples/PersonSearch` doesn't use this column. It reads all of each candidate's words anyway, gives initials their own weight, and sometimes joins two words into one.)

**`SimplifiedNameGroup` has no foreign key to `NameWord`.** Name groups are reference data. They cover names that you may not have yet, and most rare names are in no group. Without the foreign key, you can load or replace the groups at any time. `Reason` is stored as text, so that imports need no codes and the table is easy to read.

**The `SimplifiedNameGroupKey` view adds each main key to its own group.** A main key matches its members at each member's similarity, and two members match at the product of theirs. By listing the main key as a member of its own group with a similarity of 1, the view turns both cases into one self-join on `MainSimplified`. For the added row, `Reviewed` is the latest review date in the group, so filtering on `Reviewed IS NOT NULL` leaves out unreviewed members and unreviewed groups, but still matches a main key to its reviewed members.

**`DatabaseInfo` guards against mixed rules.** Its one row records `TransformOutputVersion`, `DigitHandling`, and `PhoneticAlgorithm` (with a version, such as `'Amphone v1, maxLength 5'`). The stored keys and codes must match the ones your application computes when it searches, so `PersonNameDatabase` checks all three when it starts, and refuses to write if they differ.

### Choices for SQL Server, indexes, and column sizes

**Binary collation (`Latin1_General_100_BIN2`).** The usual SQL Server collations ignore case, and some ignore accents. Older ones, such as `SQL_Latin1_General_CP1_CI_AS`, treat scripts that they don't know (Amharic, Cherokee, Khmer, Tibetan, Mongolian) as equal to `''`. A binary collation on the transformed columns, and in the `CHECK` for blank names, compares exactly and accepts every script.

**`float`, not `real`.** SQL Server's 32-bit `real` stores `0.7` as slightly less (`0.699999988...`), so `WHERE Similarity >= 0.7` would silently leave out exact matches. The 64-bit `float` is the same as SQLite's `REAL` and C#'s `double`.

**Filtered and covering indexes.** The indexes on `PersonName.NeedsUpdate`, `Person.Birthdate`, and `NameWord.PhoneticCode` leave out rows that are finished or `NULL`, so the one for `NeedsUpdate` is nearly empty most of the time. In SQL Server, the indexes that searches use also include the other columns that they need (`Weight`, or `Similarity` and `Reviewed`), which saves a second lookup.

**Column sizes.** `GivenNames` and `FamilyNames` hold up to 256 characters, which also keeps a name within the 255 words that `Position` allows. `NormalizeString` can make text longer: a ligature can become 3 letters (`ﬃ` → `ffi`), and a few rare characters become 4. So the standardized columns are `nvarchar(1024)` in SQL Server, and can't overflow. For the indexed columns, `PersonNameDatabase` cuts words at 256 characters and simplified keys at 128, which keeps the primary key of `SimplifiedNameGroup` well under SQL Server's limit of 900 bytes. The full standardized text stays in `PersonName`.

## Keeping the derived data up to date

`PersonNameDatabase` works with any open ADO.NET `DbConnection` to SQLite or SQL Server, and includes no database driver of its own. Most of its write methods run in one transaction; `UpdatePendingNames` and `RebuildAll` commit in batches.

```csharp
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;

// names.db was created with sqlite/schema.sql and lowweightwords.sql.
using var connection = new SqliteConnection("Data Source=names.db");
connection.Open();
var names = new PersonNameDatabase(connection, DatabaseKind.Sqlite);

(int personId, int personNameId) = names.AddPerson(new DateOnly(1985, 3, 12), "María de los Ángeles", "Portillo-Gómez");
names.AddName(personId, "Maria", "Portillo");   // another name for the same person
```

### Why application code, not triggers

- The same code works for SQLite, SQL Server, and Azure SQL Database, with no separate .NET Framework build for SQL Server.
- Triggers cause trouble with bulk copy tools (`SqlBulkCopy`, `bcp`) and with ORMs. For example, EF Core needs `HasTrigger`, and `INSERT ... OUTPUT` is restricted.
- It works just as well if your matching is in SQL. If you would rather have SQL Server triggers that call CLR functions, you can add them on your own server.

### Bulk loads and other writers

Other programs and bulk loaders don't need to call the library. They insert rows into `PersonName` with only `PersonId`, `GivenNames`, and `FamilyNames`, and `NeedsUpdate` defaults to `1`. Then call `names.UpdatePendingNames(batchSize: 100)`, after the load or from a background worker, to fill in everything else in batches. Person Builder loads its people this way.

Anything other than `PersonNameDatabase` that changes `GivenNames` or `FamilyNames` must also set `NeedsUpdate = 1`.

### Concurrency and SQL safety

- **Thread safety:** `PersonNameDatabase` (and `SqliteSearchDatabase`) isn't thread-safe, because each instance uses one connection. Give each thread its own instance and connection.
- **Deadlocks:** `UpdatePendingNames` claims rows in `PersonNameId` order, and then adds all the new words of the batch in a fixed order (with `UPDLOCK, HOLDLOCK` on SQL Server, and `ON CONFLICT (Word) DO NOTHING` on SQLite). This avoids deadlocks between writers that add the same words. As with any database, callers should still be ready to retry after one.
- **SQL injection:** every value is passed as a parameter, and `[ConstantExpected]` makes the compiler reject SQL text that isn't a constant.

### Weights

Every word starts with a weight of 1. Load the words that say little about who someone is before you add names: particles such as `de`, `delos`, and `abdul`, suffixes such as `jr` and `iii`, and single-letter initials. `lowweightwords.sql` is a starter list; extend it for your own data. Loading them first is much cheaper than recalculating `TotalWeight` for millions of names later.

To change a word's weight afterwards, call `SetWordWeight(word, weight)`. If you change it directly in SQL, update the totals too:

```sql
UPDATE PersonName SET TotalWeight = (
    SELECT COALESCE(SUM(w.Weight), 0)
    FROM PersonNameToNameWord nw
    JOIN NameWord w ON w.NameWordId = nw.NameWordId
    WHERE nw.PersonNameId = PersonName.PersonNameId)
WHERE PersonNameId IN (SELECT PersonNameId FROM PersonNameToNameWord WHERE NameWordId = @NameWordId);
```

If your database was made with a `lowweightwords.sql` from before v5.1.0, set the suffixes that it left out (`sr`, `ii`, `iii`, and `iv`) to 0.2, for example with `SetWordWeight("iv", 0.2)`. The example search treats them as suffixes whatever their weight is, but with a weight of 1, `John Smith` and `John Smith IV` score too low.

### Frequencies

`NameWord.Frequency` is the number of people who have the word in a name. The example search uses it to adjust the scores of rare and common names. Nothing needs it to be exact at every moment, so running `UpdateFrequencies()` now and then is enough: once a day, once a week, or even less often if your data rarely changes.

### When the library's rules change

When `Transform.OutputVersion`, the digit handling, or the phonetic algorithm changes, `new PersonNameDatabase(...)` refuses to write until the stored values are rebuilt. Call `PersonNameDatabase.RebuildAll(connection, kind)` while nothing else is writing. It recomputes the keys and codes of the existing words, keeping their weights, and then rebuilds the names, links, totals, and frequencies in batches. It updates `DatabaseInfo` last, so that the guard still works if the rebuild is interrupted.

This should be rare. `Transform.OutputVersion` changes only in a new major version of the library, and the release notes list it as a breaking change.

Check two things yourself afterwards:

- **Name groups:** their keys come from `SimplifiedWord`, and `RebuildAll` doesn't change them. Reload them from the matching release, or some links may silently stop working.
- **Low-weight words:** if the new rules split or join words differently, the new words start with a weight of 1.

## Loading name groups

[`Data/namegroups.csv`](https://github.com/softwx/SoftWx.Match/blob/master/Data/namegroups.csv) is a starter set of links between spellings, nicknames, cultural equivalents, and abbreviations. See [Name Groups](https://github.com/softwx/SoftWx.Match#name-groups) in the main README. The example database has only the `mary` group.

**SQLite**, in the `sqlite3` command-line program, from the `database` folder:

```sql
CREATE TEMP TABLE GroupCsv (main TEXT, simplified TEXT, similarity TEXT, reason TEXT, main_example TEXT,
    example TEXT, note TEXT, reviewed TEXT);
.import --csv --skip 1 ../Data/namegroups.csv GroupCsv

INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
SELECT main, simplified, CAST(similarity AS REAL), reason, NULLIF(reviewed, '')
FROM GroupCsv;
```

**SQL Server**, with the file in a folder that the SQL Server service can read:

```sql
CREATE TABLE #GroupCsv (main nvarchar(128), simplified nvarchar(128), similarity float, reason varchar(16),
    main_example nvarchar(128), example nvarchar(128), note nvarchar(4000), reviewed date);
BULK INSERT #GroupCsv FROM 'C:\SoftWx\namegroups.csv' WITH (FORMAT = 'CSV', FIRSTROW = 2, CODEPAGE = '65001');

INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
SELECT main, simplified, similarity, reason, reviewed
FROM #GroupCsv;
```

Both load the columns by position, whatever their names are. For `BULK INSERT`, add `ROWTERMINATOR = '0x0a'` if the file has LF line endings, as it does when downloaded directly from GitHub or taken from a Linux download.

To load a newer file, first delete the rows that came from the old one (`DELETE FROM SimplifiedNameGroup;` if you haven't added any of your own). The example search works best with the file from v5.1.0 or later. It has links for short names that the search doesn't match by sound, such as `Fay` and `Faye`.

## Finding candidate people

Standardize the name to search for and split it into words. Then find the people who have a word that matches one of them by simplified key, name group, or `Amphone` code:

```sql
-- @Simplified is word.SimplifiedWord() (capped at 128 chars).
-- @PhoneticCode is Amphone.Encode(word), or NULL if it returns "".
WITH MatchedWord AS (
    SELECT w.NameWordId FROM NameWord w WHERE w.Simplified = @Simplified
    UNION
    SELECT w.NameWordId
    FROM SimplifiedNameGroupKey k1
    JOIN SimplifiedNameGroupKey k2 ON k2.MainSimplified = k1.MainSimplified AND k2.MemberSimplified <> k1.MemberSimplified
    JOIN NameWord w ON w.Simplified = k2.MemberSimplified
    WHERE k1.MemberSimplified = @Simplified
    -- Uncomment to restrict matches to human-reviewed group links only:
    --   AND k1.Reviewed IS NOT NULL AND k2.Reviewed IS NOT NULL
    UNION
    SELECT w.NameWordId FROM NameWord w WHERE w.PhoneticCode = @PhoneticCode
)
SELECT DISTINCT p.PersonId, p.Birthdate, n.PersonNameId,
    n.StandardizedGivenNames, n.StandardizedFamilyNames, n.TotalWeight
FROM MatchedWord mw
JOIN PersonNameToNameWord nw ON nw.NameWordId = mw.NameWordId
JOIN PersonName n ON n.PersonNameId = nw.PersonNameId
JOIN Person p ON p.PersonId = n.PersonId;
```

In `sqlite/example.db`, a search for `mary` (simplified key `mary`, `Amphone` code `MRA`) finds `maria` through both the name group and the code. It returns person 1, `maria delos angeles` / `portillo gomez`, ready to be scored.

> **Leave low-weight words out of this query.** Particles and suffixes such as `de`, `al`, `van`, and `jr` match a huge share of the database and say very little. Find people by the other words, and let the scoring look at the whole name. The exception is a search with too few other words. For `Al Bin`, `examples/PersonSearch` requires both low-weight words, and if a search for one ordinary word finds too many people, it also requires the low-weight word that was entered with it.

> **Limit what short words can match.** Unrelated short names often share a simplified key or a code, such as `li` and `ly`, or `dan` and `tan`. `examples/PersonSearch` uses name groups only for words of at least 2 letters, simplified keys for at least 3, and `Amphone` codes for at least 4. Both words must be long enough, so it also checks the words that the query finds. Suffixes such as `jr` and `iii` match only exactly. And it drops words that share a code but are spelled too differently, such as `dean` and `tina`.

### Spaced and joined names

`StandardizeName` keeps particles (`van dyke`, `dela cruz`) and compound names (`mary ann`) as separate words, so looking up single words doesn't find the joined spellings (`vandyke`, `delacruz`, `maryann`). If you want to find those too:

- **When scoring:** also compare single words with neighboring pairs (`words[i] + words[i + 1]`) in both names. See [StandardizeName](https://github.com/softwx/SoftWx.Match#standardizename). Often another word, or the birthdate, has already found the person.
- **When the search is spaced and the database is joined** (`van dyke` → `vandyke`): also look up the neighboring words of the search, joined.
- **When the search is joined and the database is spaced** (`maryann` → `mary ann`): try the ways to split a longer word (6 letters or more), look up all of the halves in one query, and keep the splits where both halves exist. Or, for a known particle such as `van` or `dela`, look up the rest of the word.

You could store every neighboring pair instead, but limit it, for example to particles or family names. Otherwise, all the combinations of first and middle names would fill `NameWord`.

## How the example search works

`examples/PersonSearch` does both stages against SQLite. The [README](https://github.com/softwx/SoftWx.Match/blob/master/database/README.md#how-people-are-found) describes what it looks for and how it scores. This section has the details behind that. The settings named here are properties of `SearchParameters`.

### The SQL

The queries are `.sql` files in the `Sqlite` folder. They use `json_each` to pass in lists, so no SQL is put together as text, and they need no temporary tables or custom functions. `views.sql` defines two views. The group queries share `ReviewedSimplifiedNameGroupLink`. The search doesn't use `PersonNameWordDetail`, a flat view for inspecting the stored words. Person Builder adds the views to the databases it makes. Up to 512 MB of the database file is memory-mapped, which makes most searches faster.

### Finding people by birthdate

`BirthdateVariants` lists the dates to look for: the one entered, and the ones it could be if it was mistyped. Swapped day digits require two non-zero digits (not `01` and `10`); day and month off by 1 don't cross month or year boundaries (year off by 1 can cross a century, such as `1999` and `2000`); and swapped year digits and year off by 10 stay in the same century.

**On the exact date, everyone is scored,** even if no name word is shared. With the default settings, a person with the same birthdate needs a name score of only 0.50 to be a possible match, and a name that is misspelled in every word can still reach that.

**On a mistyped date, people must share a name word** with the search, if a name was entered. This drops most of them cheaply before they are scored. The word can be the same or a related one, found as in step 2 below. If a word of the search may be two words joined, such as `Kathleenjoseph`, sharing the rarer of the two is enough.

### Finding people by name

A search without a birthdate runs up to three queries:

1. **Look up the words of the search,** with their weights and frequencies, and the halves of any word that may be two joined.
2. **Find the related words:** the same simplified key, a link in a reviewed name group (of the kinds that are turned on), or the same `Amphone` code. `WordMatchingRules` limits this for short words and suffixes. A word that shares only a code is left out if it is spelled too differently to [match when it is scored](#scoring-a-name).
3. **Find the people who have those words.** They need words that match at least two different words of the search, or one that is rare enough (`RareWordMaxFrequency`, 10 by default). The best `MaxNameCandidates` (1,000 by default) people are kept. `block_by_name.sql` does this, or the simpler `block_by_name_single.sql` when only one word is required.

Low-weight words fill in when there are too few others. A search with only low-weight words requires its two heaviest. If a search with one ordinary word finds more than `MaxNameCandidates` people, it is repeated with its heaviest low-weight word required too.

### Scoring a name

**Comparing words.** `WordSimilarityScorer` handles exact matches, initials, and suffixes itself. For two other words, it keeps the best result from a list of comparers, after each one's penalty. Each comparer is a small class in `WordComparers`. To try another method, add it to the list in `WordSimilarityScorer.CreateDefault`, for example a `SimilarityComparer` that calls `JaroWinkler`, `Editex`, or `BigramDice`. `DoubleMetaphone` isn't used because it matches too many unrelated names, such as Ann and John.

The comparers for simplified names, name groups, and `Amphone` ask `WordMatchingRules` whether both words are long enough. Finding people uses the same rules. It also uses the name group links that are too weak to match when scored, because the two words may still match another way. For example, the link between Ian and Ivan is too weak, but they are spelled alike enough to match by `DamerauOSA`. The [README](https://github.com/softwx/SoftWx.Match/blob/master/database/README.md#short-words-and-suffixes) lists them.

**Words with the same simplified key** don't all get the same similarity. `SimplifiedNameComparer` uses this, before its penalty:

```text
1 − (edits / length)² / length
```

Here `edits` is the `DamerauOSA` distance, and `length` is the length of the longer word. The formula takes a little off the pairs most likely to be different names, such as `Kay` and `Kai`. Squaring keeps the cost of a few edits small, and dividing by the length makes short words lose more, because the key is more reliable for longer words. In 13 buckets (words with the same key) with popular names, the spellings of 3-letter names belonged to 2 or 3 different name clusters per bucket, those of 5-letter names had 1 to 3 clusters, and those of 8-letter names nearly always had just 1, even though those had the most spellings on average.

The reduction is small on purpose. Even the different names in a bucket are usually close, and the key's value is that it finds variants whose spellings are far apart:

| Pair | Edits / length | Similarity after the penalty |
|---|---|---|
| `Allen`, `Allan` | 1 / 5 | 0.91 |
| `Christina`, `Krystyna` | 4 / 9 | 0.90 |
| `Allen`, `Alan` | 2 / 5 | 0.89 |
| `Kay`, `Kai` | 1 / 3 | 0.88 |
| `McGee`, `Maggie` | 3 / 6 | 0.88 |
| `Cruz`, `Kraus` | 3 / 5 | 0.85 |
| `Casey`, `Kacie` | 4 / 5 | 0.79 |

**Words joined by a spelling link** in a name group use the same formula, multiplied by the similarity of the link:

```text
link × (1 − (edits / length)² / length)
```

The link says how sure it is that the two keys hold the same name, and the formula allows for how far apart the two spellings are. Without it, a word could match one with a linked key better than a closer spelling with its own key. For example, `Lin` would match `Lynne` (0.88) better than `Lynn` (0.86). With it, `Lynne` gets 0.81. Two members of a group are treated this way if both are spelling links to the main name. Nickname, cultural, and abbreviation links don't depend on spelling, because they join names that often aren't spelled alike, such as `Bill` and `William`.

These two formulas apply only to scoring. Finding people treats all words with the same key, or the same link, alike.

**Words with the same `Amphone` code** also lose some similarity when their spellings differ. `AmphoneComparer` uses this, before its penalty:

```text
1 − (1 − damerau)²
```

Here `damerau` is the `DamerauOSA` similarity of the two words. Many words that share a code are different names, so a shared code counts for more when the spellings are close. Squaring makes the same spelling difference cost less than it does in a `DamerauOSA` match. So for words that also sound alike, `Amphone` nearly always gives the higher score, even though its penalty is larger:

| Pair | `DamerauOSA` similarity | `Amphone` after its penalty | `DamerauOSA` after its penalty |
|---|---|---|---|
| `Robert`, `Roberta` | 0.86 | 0.76 | 0.71 |
| `Andrew`, `Andrea` | 0.83 | 0.75 | 0.68 |
| `Paul`, `Paula` | 0.80 | 0.74 | 0.65 |
| `Michelle`, `Mitchell` | 0.75 | 0.72 | 0.60 |
| `Brian`, `Brianna` | 0.71 | 0.70 | 0.56 |
| `Allen`, `Aileen` | 0.67 | 0.67 | 0.52 |
| `John`, `Joann` | 0.60 | 0.62 | 0.45 |

Words that sound a little alike but are spelled very differently, such as `Dean` and `Tina`, end up below `MinWordMatchSimilarity` (0.50 by default), so they don't count as a match. Finding people uses the same similarity and the same minimum, so it doesn't leave out any word that `Amphone` would match when the person is scored.

**Joining words.** Before the words are paired, `JoinedWords` joins two neighbors in the same field if the other name has them as one word: the same spelling, the same simplified key, or a link in a reviewed name group. So `Jo Ann` matches `Joanne` through the link between `Joann` and `Joanne`. Joined words don't match by `Amphone` or `DamerauOSA` alone. In a long word, one half that is the same can hide that the other half is a different name, as in `Mondock Lopez` and `Montaguelopez`. If a common name is missed because of that, add a link for it. Two neighbors also stay apart if one of them matches better on its own, as `Ann` does in `Mary Ann` and `Maryann Ann`. A word that both names repeat doesn't keep them apart, so `Dela Rosa` is still joined in `Dela Rosa Dela Torre` and `Delarosa Dela Torre`. One word joins only one pair: in `Dela Cruz Dela Cruz` and `Delacruz Dela Cruz`, only the first `Dela Cruz` is joined. If it fits more than one, a pair in the same field is chosen first, then the pair that matches in the better way (the same spelling, then the same key, then a link), then the nearest. Finding people uses the same rules when the search has the two words. When the search has the joined word, it looks only for its exact halves (`Annemarie` as `Anne` and `Marie`). So a search by name alone for `Jo Ann Smith` finds `Joanne Smith`, but a search for `Joanne Smith` doesn't find `Jo Ann Smith`.

**Pairing words.** `WordPairing` finds the best possible pairing of the words in the two names. For names of more than 12 words, it uses a faster way that can miss the best one.

**Initials in the other field.** An initial can stand for a name in the other field, as the `G` does in `Maria G / Lopez` and `Maria / Garcia Lopez`. But it matches only if a full family name on either side matches too, and not just by an initial. Otherwise, the `R` in `Michael R / Spencer` would match `Resto` in `Michael / Resto`, which would hide that the family names are different. If an initial loses its match this way, the words are paired again without it.

**Word order.** `MismatchedPositionPenalty` (0.10 by default) applies to a pair of words in the same field if another pair comes in the opposite order, reading the given names and then the family names:

| Names | Out of order |
|---|---|
| `Maria Garcia / Lopez` and `Maria / Garcia Lopez` | none |
| `Maria / Garcia Lopez` and `Maria / Lopez` | none |
| `Maria / Garcia Lopez` and `Maria / Lopez Garcia` | both family names |
| `Maria Garcia / Lopez` and `Maria / Lopez Garcia` | `Lopez` (`Garcia` already has the penalty for the wrong field) |

A low-weight word never puts another word out of order, because a suffix is often entered after either the given names or the family names.

**The name score.** `NameScorer` multiplies the similarity of each pair by the lower weight of its two words, adds these up, and divides by:

```text
min + (max(1, max) − max(1, min)) / (max(1, min) × max(1, max))
```

Here `min` and `max` are the total weights of the two names. The result stays close to the smaller total, because the extra words of a longer name are usually just missing from the other one, not wrong. Then it subtracts:

- **For conflicting words:** `MismatchedWordPenalty` (0.15 by default) for each conflict. Unmatched words conflict when both names have one in the same field.
- **For missing words:** `UnmatchedWordPenalty` (0.07 by default) divided by the number of pairs, for each word that only one name has.

Unmatched initials are penalized as much as full words, even though they have a lower weight (`InitialWeight`, 0.5 by default): `A` can't stand for `Robert`. Unmatched low-weight words such as `de` and `jr` aren't penalized, because they are often left out or entered differently for the same person.

A matching initial should score higher than a missing one. For example, `Quynh A van Heule` should match `Quynh Adalmar van Heule` better than `Quynh van Heule`. A matching initial takes `InitialWeight × (1 − InitialToNameSimilarity)` off the sum of the similarities, before it is divided: 0.5 × 0.12 = 0.06 by default. As a rule of thumb, keep that below `UnmatchedWordPenalty` if you change these settings. The order can still be slightly wrong for a name with many low-weight words, such as `Maria A de la Cruz de los Santos`.

**Swapped names.** If all the given names match family names and the other way around, the penalties for a different order and for the first given name also apply, even though the words are in different fields. The order is then compared inside each field.

### Rare and common names

Two people are more likely to share the name John Smith than Shanikqua Pinklewaite. So when a search for John Smith finds John Albert Smith, it is less certain to be the same person than when a search for Shanikqua Pinklewaite finds Shanikqua Marie Pinklewaite. `NameRarity` therefore adjusts the combined score a little. Each pair of full words adds:

```text
NameWeight × 0.0175 × log10(people / (500 × count)) × similarity
```

`NameWeight` is `1 − BirthdateWeight` (0.4 by default), `count` is the `Frequency` of the more common word of the pair, and `people` is the number of people in the database. A word that 1 person in 500 has changes nothing.

- `similarity` leaves out the penalties for a different field or position, because a name is just as rare in the wrong place.
- If two words were joined to match one (`Mary Ann` and `Maryann`), the `log10` parts of the two are added. Otherwise, a rare way to write two common names would look like a rare name.
- Unmatched words don't count, because they already have penalties.
- The total is limited to ±0.05. A perfect match always stays 1, and otherwise a boost closes at most half of the gap to 1, so an imperfect match can never reach 1.
- It is used only when the database has at least `MinPeopleForRarity` people (100,000 by default), and it needs current frequencies.

For example, with 500,000 people, the default settings, and the same birthdate, `John Smith` and `John Albert Smith` drop from Solid to Possible, while `Shanikwa Pinklewaite` and `Shanikqua Pinklewaite` rise from Possible to Solid, even though the first name is spelled differently.

## Extending name-only blocking

Without a birthdate, `examples/PersonSearch` finds people only through a word's exact spelling, simplified key, reviewed name group, or `Amphone` code, and through joined words. That keeps the search fast, but it misses words that differ by a prefix, or by a letter or two that change both the key and the code. A search for `Ballance` doesn't find `St. Ballance` (stored as `stballance`), and `Vanders` doesn't find `Vander`. Searches with a birthdate are less affected, because a person needs to share only one name word, or none on the exact date.

In a test of 4,600 name-only searches with common data entry errors (other spellings, nicknames, missing or added words, and swapped, dropped, or doubled letters), the right person was missing from the candidates 5% of the time. Almost all of those names had a typo. In a harder test, one letter of the name was replaced with a random letter, such as `Btrber` for `Barber`. The right person was then missing 26% of the time.

This gap is left open on purpose. This is an example, not a production system, and the right fix depends on how many words you have and how your database is deployed. The gap exists because the simplified key and the `Amphone` code are both based on how a word sounds. To close it, a search must also find words by their spelling, for example with bigrams or `DamerauOSA`. Here are three ways to do that.

The numbers were measured on a database of 500,000 people made by Person Builder (about 125,500 distinct words).

| | Trigram keys in `NameWord` | `NameWordBigram` table | All of `NameWord` in memory |
|---|---|---|---|
| **How it works** | Five more columns in `NameWord` hold five of the word's trigrams (`^ba`, `bal`, …, `ce$`), chosen by a hash. Each column has a filtered index. The search looks up every trigram of its word in all five. | One row for each bigram of each word. The search counts the bigrams that each stored word shares with its word, and keeps those above a Dice threshold. | The application loads every word with its key, code, and weight, and compares the search words with them in memory. |
| **Space** | +8.4 MB (+7.5%) | +7.9 MB (+7.1%), about 767,000 rows | None in the database. About 20–40 MB for each process, which took about 0.3 s to load. |
| **Database work for each search word** | About 3,100 index entries read (median; 95th percentile 6,900), and about 2,900 words returned for the application to filter | About 25,900 index entries read (median; 95th percentile 51,600) and grouped, and about 160 words returned at Dice ≥ 0.5, or 40 at ≥ 0.6 | None |
| **Right person still missing** with common data entry errors, when only words with a `DamerauOSA` similarity of at least 0.75 are kept | 0.2% of the time | 1% at Dice ≥ 0.5, 3% at ≥ 0.6 | Less than 0.1%, because every word is compared |
| **Advantages** | Few index reads, and no new table | A familiar design. SQL can sort by Dice, so a limit drops the weakest words first. | No schema change, and every word is compared. Easy to add or remove. |
| **Disadvantages** | A schema change, and five more values to work out for each new word. SQL can't sort the results by similarity. Can still miss a mistake in a word of 3 or 4 letters, such as the middle two letters swapped. | About 8 times the index reads of trigram keys, because bigrams such as `an` and `er` are each in more than 15,000 words | Each process needs its own copy, and must reload new words and weights. With millions of words, it needs an index in memory too. |

**Filter the added words before you look up the people.** Most of the words that trigram keys return are too different to be the same name, and `DamerauOSA` is a good way to drop them. This is what adding the words above different similarities does:

| Words added | Right person missing, common data entry errors | Right person missing, one letter replaced with a random letter | Increase in candidates returned |
|---|---|---|---|
| None (the current search) | 5% | 26% | |
| `DamerauOSA` ≥ 0.85 | 3% | 16% | 5% |
| `DamerauOSA` ≥ 0.80 | 0.5% | 3% | 19% |
| `DamerauOSA` ≥ 0.75 | Less than 0.1% | Less than 0.1% | 32% |
| `DamerauOSA` ≥ 0.70 | Less than 0.1% | Less than 0.1% | 49% |

The increases are averages for the common data entry errors, where the current search returns about 22 candidates. The table is for all of the words in memory. Trigram keys give nearly the same results, and a bigram table misses a few more people.

0.75 is a good place to start, because one wrong letter in a four-letter name has a similarity of exactly 0.75. It also finds `stballance` for `ballance`, which is 0.80. Finding `ballancer` for `stballance` needs 0.70. Choose a filter that agrees with your scorer, so that you don't look up people whom it will reject. `WordSimilarityScorer` subtracts 0.15 from these similarities, so 0.75 becomes 0.60, which is still enough to count as a match.

**Watch the limit on candidates.** More matching words mean more people, so a limit such as `MaxNameCandidates` is reached more often for common names. Very few of these test searches reached it, but it is easier to reach in a larger database. Whichever way you choose, check how often that happens.

## Bigram tables

Bigrams (`BigramDice`, especially with `sortPairs: true`) catch typos, missing letters, and swapped letters that simplified keys, name groups, and phonetic codes miss. The tables leave them out, because scoring can call `BigramDice` directly in an application, in SQL CLR, or in a SQLite function. A bigram table helps when you want to **find people** by bigrams, or to **score in plain SQL**.

These estimates are for the 785,000 distinct words of `Data/NCnamewordcounts.csv`, with `sortPairs: true`:

| | `NameWordBigram` (an index of bigrams) | `BigramMatch` (precomputed pairs) |
|---|---|---|
| **Stores** | One row for each bigram of each word, and the number of bigrams in `NameWord` | Pairs of words with a similarity of at least a chosen minimum |
| **Misspelled search words** | Supported. Any word can be split into bigrams when you search. | Not supported. The word must already be in `NameWord`. |
| **Size** | About 5.7 million rows (about 60 MB compressed) | With one row for each pair, about 63 million at 0.6, 11 million at 0.7, or 2 million at 0.8. Storing each pair both ways doubles that, but needs no second index. |
| **Adding a word** | About 7 rows. `ON DELETE CASCADE` removes them. | The word must be compared with every other word, in a background job. The first load takes hours. |
| **Time to look up a word** | About half a second in one SQL Server test, because common bigrams are in many words | A few milliseconds, if pairs are stored both ways |
| **Changing the threshold** | Any time, in the query | Lowering it means rebuilding the table |
| **Best for** | Searches with typos, batch matching, and smaller word lists | Finding duplicates or scoring in plain SQL, for words already in the database |

## Indexing the first letters of name words

For birthdate searches on a very large database, you can **store the first letters of each name's words with the name**, in the same index that finds a person's names. Most people who share a birthdate have completely different names. If a name has no first letter in common with the search, it can be skipped without looking up its words. To avoid missing real matches:

- Take the letters from the simplified words, so that Cathy and Kathy both start with K.
- Add the first letters of the search's nicknames and sound-alikes, so that Bob still finds Robert.

In a test with 1,000,000 made-up people, this cut the database reads needed to find candidates by about a quarter and missed no solid or possible matches. The letters have to be updated whenever a name changes, so it's only worth doing for a very large database or slow storage.
