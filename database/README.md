# Example Person-Matching Database

This folder is a reference database design for storing, indexing, and searching person names with SoftWx.Match. It
includes identical schemas for SQLite and SQL Server (including Azure SQL Database), a pre-built SQLite example
database, and a cross-database C# helper (`PersonNameDatabase`) that maintains the derived tables. None of this is
part of the NuGet package.

## How This Fits Into a Larger System

Person matching in a real application is a two-stage pipeline:

1. **Candidate retrieval:** Narrow millions of records down to a small shortlist by finding name words that match a
   search query via simplified keys, name groups, or phonetic codes and/or non-name attributes such as birthdate,
   address, or an identifier. Of those attributes, birthdate is one of the most useful, particularly with a fuzzy date
   search that accounts for common entry mistakes such as month/day swaps and digit transpositions.
2. **Candidate scoring:** Score each shortlisted candidate using one or more SoftWx.Match comparisons
   (`SimplifiedWord` with `SimplifiedNameGroup`, `Amphone`, `DamerauOSA`, `BigramDice`, `Editex`, `JaroWinkler`),
   weighted by `NameWord.Weight` and normalized against `PersonName.TotalWeight`. You do not need to use every method:
   in practice, `SimplifiedWord` combined with `SimplifiedNameGroup` tends to be the most useful, and adding other
   comparisons improves recall by catching cases the others miss.

This example covers **storage and stage 1** — keeping names in searchable forms and finding matching words. Final
person-level scoring is deliberately left to your system because scoring thresholds, field weights, and tie-breakers
depend heavily on your domain.

> If another attribute (such as birthdate or an account number) already narrows your candidates to a small set, skip
> stage 1 altogether and score those candidates directly.

### Where should the logic live?

**Person maintenance (add/edit/delete) and matching/scoring do not have to live in the same layer.** For instance, a
`.NET` service or background worker can maintain the derived tables via `PersonNameDatabase` while matching and scoring
live in SQL stored procedures.

Putting **matching and scoring in the database layer** provides the broadest flexibility of use: ad-hoc SQL scripts,
ETL/batch linkage jobs, reporting queries, and applications written in any language all share the exact same matcher
without being locked into `.NET`:

- **In-database without CLR (pure SQL):** Works on any database, including Azure SQL Database. Plain SQL can implement
  full matching and scoring whenever the search terms already arrive with normalized/standardized strings,
  `SimplifiedWord` keys, and (if used in scoring) `Amphone` codes — or when deduplicating records already in the
  database. Precomputed tables such as `BigramMatch` can also support pure-SQL scoring.
- **In-database with custom functions (most flexible):** Exposing SoftWx.Match functions inside SQL lets queries
  normalize raw search text and run edit-distance or bigram comparisons on the fly.
  - **SQL Server:** Requires on-prem/VM SQL Server (not Azure SQL Database) with `clr enabled` and a `SAFE`
    `.NET Framework 4.8` assembly. This repo doesn't maintain a parallel `.NET Framework` port, but converting
    SoftWx.Match's standalone classes into simple CLR-compatible functions is straightforward (and trivial for an AI
    coding agent).
  - **SQLite:** Can use SoftWx.Match **in its present form** with no porting. In a `.NET` app,
    `SqliteConnection.CreateFunction` registers library methods directly on the connection for SQL queries. For
    non-`.NET` clients or the `sqlite3` CLI, SoftWx.Match's NativeAOT compatibility lets you compile a thin C-ABI
    loadable extension (SQLite doesn't persist code inside the `.db` file, so each client loads it).
- **Application or shared service layer (`.NET`):** Runs SoftWx.Match directly in memory at sub-microsecond speed with
  zero database-engine restrictions. Wrapping it in an HTTP/gRPC service gives multi-language applications access too,
  though plain SQL scripts cannot call it directly.

Throughout the schema and docs, three terms stay distinct:
- **Weight** (`NameWord.Weight`, `PersonName.TotalWeight`): how much a word matters, from `> 0` to `1.0`.
- **Similarity** (`SimplifiedNameGroup.Similarity`): how alike two words are, from `0.0` to `1.0`.
- **Score** (your matcher): how well two person names match overall (and at a higher level, how well two persons match after combining component scores), combining similarities and weights.

---

## Schema Design & Rationale

Solid lines are foreign keys. The dotted line is an intentional match by value without a foreign key; `DatabaseInfo`
stands alone.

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

### Why the tables are structured this way

- **`Person` and `PersonName` are separate tables:** A single person often has multiple names over time (maiden,
  married, preferred, legal, or alternate spellings). Keeping `Person` minimal (`PersonId`, nullable `Birthdate`) makes
  it easy to replace with your system's existing person table while attaching `PersonName` to it.
- **Raw and standardized names are both stored on `PersonName`:** Matching and scoring operate on normalized and
  standardized names (`StandardizedGivenNames`, `StandardizedFamilyNames`) because normalization and standardization
  strip out much of the data-entry noise — casing, accents, punctuation, stray digits, and prefix/particle spacing
  variants — that often derails matching. Storing them avoids re-running the transforms on every candidate during
  scoring, while `GivenNames` and `FamilyNames` remain the immutable source of truth for display and for rebuilding
  derived columns if library rules ever change. Missing given or family names are stored as `''` rather than `NULL`
  (with `CHECK (GivenNames <> '' OR FamilyNames <> '')`) so queries and C# code don't have to branch on `NULL`s, while
  still rejecting blank names.
- **Names are tokenized and the resulting words deduplicated into `NameWord`:** Splitting standardized names into
  individual words lets matching handle extra or missing middle names, initials, and different word orders. In large
  registries, tens of millions of person names share only a few hundred thousand distinct words, so storing
  `Simplified`, `PhoneticCode`, `Weight`, and `Frequency` once per distinct word keeps indexes compact, makes
  candidate-word lookups fast, and lets you reweight a word or rebuild phonetic codes across hundreds of thousands of
  rows instead of tens of millions.
- **`NameWord.PhoneticCode` uses `NULL` (never `''`) when a word has no code:** Words without Latin letters (such as
  non-Latin scripts or symbol-only tokens) produce no `Amphone` code. Storing `NULL` ensures `WHERE PhoneticCode = @Code`
  never falsely matches two unrelated unencodable words against each other; a `CHECK` constraint enforces this.
- **`PersonNameToNameWord` preserves `NameType` and `Position`:** Recording given (`1`) vs. family (`2`) and word
  order (`Position`, restarting at `1` for each field) lets scoring distinguish exact-field matches from swapped
  given/family names and lets you reconstruct adjacent word pairs. Meanwhile, indexing `NameWordId` still lets stage 1
  find a word regardless of which field it appeared in.
- **`PersonName.TotalWeight` is precomputed:** Scoring a candidate match needs the sum of all its word weights as the
  denominator — including words that did *not* match the query. Precomputing `TotalWeight` avoids joining back to every
  unmatched word of every candidate during search. A word appearing twice in a name is counted twice so the denominator
  stays consistent with word-by-word scoring.
- **`SimplifiedNameGroup` has no foreign key to `NameWord`:** Name groups (`Data/namegroups.csv`) are curated
  reference data that cover names you may not have in `NameWord` yet, while most rare names in `NameWord` belong to no
  group. Decoupling them lets you load, update, or replace groups independently of person records. `Reason` is stored
  as readable text (`'Spelling'`, `'Nickname'`, `'Cultural'`, `'Abbreviation'`) with a `CHECK` constraint so CSV
  imports need no numeric mapping and table browsing is self-describing (parsing to a C# enum takes nanoseconds).
- **`SimplifiedNameGroupKey` view eliminates self-link rows:** A main key matches its members at each member's
  `Similarity`, and two members of the same group match at the product of their similarities. The view appends each
  main key as a member of its own group at `1.0`, turning both cases into a single symmetric self-join on
  `MainSimplified`. Its `Reviewed` column uses `MAX(Reviewed)` per group so filtering `Reviewed IS NOT NULL` excludes
  unreviewed members and unreviewed groups while still matching a main key to its reviewed members.
- **`DatabaseInfo` guards against silent rule drift:** The single-row table records `TransformOutputVersion`,
  `DigitHandling`, and `PhoneticAlgorithm`. Because stored keys and codes must match what your application computes at
  query time, `PersonNameDatabase` checks all three on startup and refuses to write if they differ.

### How a name spreads through the tables

Names are standardized with `NormalizeString(digitHandling: DigitHandling.CommonTypos)` then `StandardizeName()`,
split into words, and indexed with `SimplifiedWord()` and `Amphone.Encode(word)` (default `maxLength: 5`):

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

`delos` is already present in `NameWord` with weight `0.3` from `lowweightwords.sql`, so the name's `TotalWeight` is
`4.3`.

### Physical & SQL Server design choices

- **Binary collation (`Latin1_General_100_BIN2`) in SQL Server:** Standard SQL Server collations are case-insensitive
  and sometimes accent-insensitive, which disagrees with SoftWx.Match's ordinal comparisons. Using a binary collation
  on transformed columns ensures exact equality matches and fast byte-wise index seeks.
- **64-bit `float` in SQL Server (not 32-bit `real`):** SQLite's `REAL` is already 64-bit IEEE double. SQL Server's
  32-bit `real` stores values like `0.7` slightly low (`0.699999988...`), causing `WHERE Similarity >= 0.7` against a
  C# `double` or SQL literal to silently drop exact `0.7` matches. Using `float` matches SQLite and C# `double`
  bit-for-bit.
- **Filtered and covering indexes:** Sparse/nullable indexes (`PersonName (PersonNameId) WHERE NeedsUpdate = 1`,
  `Person (Birthdate) WHERE Birthdate IS NOT NULL`, `NameWord (PhoneticCode) WHERE PhoneticCode IS NOT NULL`) omit
  settled or `NULL` rows, keeping `IX_PersonName_NeedsUpdate` nearly empty at steady state. In SQL Server,
  `IX_NameWord_Simplified` and `IX_NameWord_PhoneticCode` `INCLUDE (Weight)`, and
  `IX_SimplifiedNameGroup_MemberSimplified` `INCLUDE (Similarity, Reviewed)` so search queries avoid key lookups.
- **Column widths and worst-case expansion (SQL Server):** `GivenNames` and `FamilyNames` are `nvarchar(256)`. Because
  `NormalizeString` can expand typographic ligatures up to 3× (`ﬃ` → `ffi`) and rare Unicode decompositions up to 4×,
  the unindexed `StandardizedGivenNames` and `StandardizedFamilyNames` columns are `nvarchar(1024)` (4×) so they never
  overflow. For the indexed `NameWord` columns, `PersonNameDatabase` caps individual tokens at `256` characters
  (`NameWord.Word nvarchar(256)`) and simplified keys at `128` characters (`NameWord.Simplified nvarchar(128)`, matching
  `SimplifiedNameGroup` so its composite PK stays well under SQL Server's 900-byte clustered key limit) while keeping
  the full standardized text intact on `PersonName`.

---

## Maintaining Derived Data

`PersonNameDatabase` works over any open ADO.NET `DbConnection` to SQLite or SQL Server (including Azure SQL Database)
with no driver packages baked into `NameDatabase.csproj`. Each write method runs in a single transaction.

```csharp
using Microsoft.Data.Sqlite;
using SoftWx.Match.NameDatabase;

// names.db was created with sqlite/schema.sql and lowweightwords.sql.
using var connection = new SqliteConnection("Data Source=names.db");
connection.Open();
var names = new PersonNameDatabase(connection, DatabaseKind.Sqlite);

(int personId, int personNameId) = names.AddPerson(new DateOnly(1985, 3, 12), "María de los Ángeles", "Portillo-Gómez");
names.AddName(personId, "Maria", "Portillo");   // alternate name for the same person
```

### Why this example maintains writes in application code

This example keeps write-side maintenance (`AddPerson`, `UpdateName`, `UpdatePendingNames`) in `PersonNameDatabase`
rather than shipping database triggers:
- It uses SoftWx.Match directly as a single source of truth across SQLite, SQL Server, and Azure SQL Database without
  maintaining a separate `.NET Framework` CLR build in this repo.
- It avoids trigger caveats with bulk copy tools (`SqlBulkCopy`, `bcp`) and ORMs (such as EF Core's `HasTrigger`
  requirement and `INSERT ... OUTPUT` restrictions).
- Even if your matching and scoring live in SQL, keeping write maintenance in an application service or background
  worker (`NeedsUpdate = 1`) works cleanly alongside SQL-based search and scoring. If you prefer SQL Server triggers
  driven by CLR functions on an on-prem server, you can add them in your own deployment.

### Bulk loads & external writers (`NeedsUpdate`)

External processes and bulk loaders do not need to call SoftWx.Match. Insert rows into `PersonName` with only
`PersonId`, `GivenNames`, and `FamilyNames` — `NeedsUpdate` defaults to `1` — and then run
`names.UpdatePendingNames(batchSize: 100)` (in a background worker or post-load step) to populate all derived columns
and links in batches. Any direct `UPDATE` to `GivenNames` or `FamilyNames` outside `PersonNameDatabase` should also
set `NeedsUpdate = 1`.

### Concurrency & SQL safety

- **Deadlock avoidance:** `BuildName` claims a pending row by clearing `NeedsUpdate` first, then inserts new `NameWord`
  rows in deterministic ordinal alphabetical order using `UPDLOCK, HOLDLOCK` on SQL Server and `INSERT OR IGNORE` on
  SQLite, so concurrent writers adding overlapping new words never deadlock.
- **SQL injection:** Every value is passed as a `DbParameter`, and `[ConstantExpected]` on internal SQL helpers makes
  non-constant SQL strings a compile-time error.

### Weights, frequencies, and rule upgrades

- **Pre-load low-weight words first:** Every word defaults to weight `1.0`. Words that carry little identifying power
  (particles like `de`/`delos`/`abdul`, suffixes like `jr`) should be loaded from `lowweightwords.sql` (expanded for
  your own data) *before* ingesting names — far cheaper than recalculating `TotalWeight` across millions of existing
  names later. To adjust a word's weight afterward, call `SetWordWeight(word, weight)` (or run the SQL below if editing
  directly in SQL):

  ```sql
  UPDATE PersonName SET TotalWeight = (
      SELECT COALESCE(SUM(w.Weight), 0)
      FROM PersonNameToNameWord nw
      JOIN NameWord w ON w.NameWordId = nw.NameWordId
      WHERE nw.PersonNameId = PersonName.PersonNameId)
  WHERE PersonNameId IN (SELECT PersonNameId FROM PersonNameToNameWord WHERE NameWordId = @NameWordId);
  ```

- **Frequencies:** `NameWord.Frequency` tracks distinct people per word for analytics or frequency-informed weighting.
  Nothing in the schema requires it to be real-time; running `UpdateFrequencies()` periodically is enough.
- **Upgrading transforms or phonetic settings:** If you upgrade to a major SoftWx.Match release with a new
  `Transform.OutputVersion`, change `DigitHandling`, or change `PhoneticAlgorithm`, update `DatabaseInfo`, mark
  `PersonName.NeedsUpdate = 1` (and clear/rebuild `NameWord` derived columns), and re-run `UpdatePendingNames()` from
  the preserved raw names.

---

## Loading Name Groups & Searching

### Importing `Data/namegroups.csv`

[`Data/namegroups.csv`](https://github.com/softwx/SoftWx.Match/blob/master/Data/namegroups.csv) provides a starter set
of spelling, nickname, cultural, and abbreviation links (see
[Name Groups](https://github.com/softwx/SoftWx.Match#name-groups) in the main README). The example database loads only
the `mary` group.

**SQLite** (from the `database/` folder):
```sql
CREATE TEMP TABLE GroupCsv (main TEXT, simplified TEXT, similarity TEXT, reason TEXT, main_example TEXT,
    example TEXT, note TEXT, reviewed TEXT);
.import --csv --skip 1 ../Data/namegroups.csv GroupCsv

INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
SELECT main, simplified, CAST(similarity AS REAL), reason, NULLIF(reviewed, '')
FROM GroupCsv;
```

**SQL Server** (from a folder readable by the SQL Server service):
```sql
CREATE TABLE #GroupCsv (main nvarchar(128), simplified nvarchar(128), similarity float, reason varchar(16),
    main_example nvarchar(128), example nvarchar(128), note nvarchar(4000), reviewed date);
BULK INSERT #GroupCsv FROM 'C:\SoftWx\namegroups.csv' WITH (FORMAT = 'CSV', FIRSTROW = 2, CODEPAGE = '65001');

INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed)
SELECT main, simplified, similarity, reason, reviewed
FROM #GroupCsv;
```

Both load columns by position, so they work regardless of header column names.

### Finding matching words (stage 1)

Normalize and standardize the search query in your application, split it into words, and look up candidate words in
`NameWord` for each search word:

```sql
-- @Simplified is word.SimplifiedWord() (capped at 128 chars).
-- @PhoneticCode is Amphone.Encode(word), or NULL if it returns "".
SELECT w.Word, 'same simplified word' AS Method, 1.0 AS Similarity
FROM NameWord w WHERE w.Simplified = @Simplified
UNION ALL
SELECT w.Word, 'name group', MAX(k1.Similarity * k2.Similarity)
FROM SimplifiedNameGroupKey k1
JOIN SimplifiedNameGroupKey k2 ON k2.MainSimplified = k1.MainSimplified AND k2.MemberSimplified <> k1.MemberSimplified
JOIN NameWord w ON w.Simplified = k2.MemberSimplified
WHERE k1.MemberSimplified = @Simplified
-- Uncomment to restrict matches to human-reviewed group links only:
--   AND k1.Reviewed IS NOT NULL AND k2.Reviewed IS NOT NULL
GROUP BY w.Word
UNION ALL
SELECT w.Word, 'phonetic code', NULL
FROM NameWord w
WHERE w.PhoneticCode = @PhoneticCode
ORDER BY 1, 2;
```

In `sqlite/example.db`, searching for `mary` (`SimplifiedWord` = `mary`, `Amphone` = `MRA`) finds `maria` via the name
group at `0.85` and via its phonetic code `MRA`. From the matched `NameWordId`s, join through `PersonNameToNameWord`
and `PersonName` to retrieve the candidate people for stage-2 scoring.

### Spaced vs. fused names (optional)

Because `StandardizeName` keeps particles separate from their root (`"van dyke"`, `"dela cruz"`), and compound given
names stay separate (`"mary ann"`), single-word lookups alone won't bridge spaced and fused spellings (`"vandyke"`,
`"delacruz"`, `"maryann"`). Handling this isn't required — single-word matching may already be enough for your needs —
but if you want better recall on those cases:

- **Stage 2 (scoring):** Both directions are straightforward once a candidate is shortlisted — compare single words
  against adjacent pairs (`words[i] + words[i + 1]`) in both names (see
  [StandardizeName](https://github.com/softwx/SoftWx.Match#standardizename) in the main README). Often another word
  (such as the given name) or birthdate already retrieves the candidate in stage 1.
- **Stage 1, spaced query vs. fused database (`"van dyke"` → `"vandyke"`):** Simply add concatenated adjacent query
  pairs (`words[i] + words[i + 1]`) to your `NameWord` lookup.
- **Stage 1, fused query vs. spaced database (`"vandyke"` / `"maryann"` → `"van dyke"` / `"mary ann"`):** Harder
  because the split point isn't known upfront. Two options require no schema changes:
  - *Particle prefix stripping:* if a query word starts with a known particle (`van`, `dela`, `vander`, `santa`, …)
    with at least 3 characters remaining, also search the root word (`"dyke"`, `"cruz"`, `"meer"`).
  - *Split probing against `NameWord`:* for a longer query word (length ≥ 6), probe `NameWord` (`Word` or `Simplified`)
    in one `IN (...)` query with candidate splits `(left, right)` and keep splits where both halves exist in `NameWord`
    (`"mary"` + `"ann"`, `"van"` + `"dyke"`). This also avoids the `NameWord` bloat of indexing every adjacent
    `first + middle` pair at write time (though selective write-time pair indexing — e.g. only particle pairs or family
    names — is another option).

---

## Optional Extension: Bigram Tables

Bigram similarity (`BigramDice`, especially with `sortPairs: true`) catches fuzzy matches that `SimplifiedWord`, name
groups, and phonetic codes miss — such as dropped letters, transpositions, or first-letter typos.

**Bigrams are intentionally omitted from the base schema**, because whether you need a bigram table depends on where
your search and scoring run:
- **Scoring (stage 2):** If your scorer can call `BigramDice` directly (in application/service code, a SQL Server CLR
  function, or a SQLite function/extension), you do not need a bigram table — `BigramDice` runs in sub-microsecond time
  in memory. If stage-2 scoring runs in **pure SQL** without custom functions, a `BigramMatch` table can supply bigram
  similarities during scoring as well as search (when both words exist in `NameWord`).
- **Database search (stage 1):** Add a bigram table if you want stage-1 searches to pull in bigram-similar words when
  simplified keys, name groups, and phonetic codes miss.

If you do add bigram search, choose between two designs (estimates below are based on the 785,000 distinct words in
`Data/NCnamewordcounts.csv` with `BigramDice(sortPairs: true)`):

| | Option 1: `NameWordBigram` (inverted index) | Option 2: `BigramMatch` (precomputed pairs) |
|---|---|---|
| **Stores** | One row per `(Bigram, NameWordId)` + bigram count on `NameWord` | Precomputed `(NameWordId1, NameWordId2, Similarity)` pairs `>= minSimilarity` |
| **Unseen / misspelled query words** | **Supported** — split any query word into bigrams on the fly | **Not supported** — query word must already exist in `NameWord` to have an ID |
| **Size (785K words)** | ~5.7M rows (~60 MB compressed) | ~63M pairs at `0.6`, ~11M at `0.7`, ~2M at `0.8` |
| **Insert upkeep** | O(1): ~7 rows per new word, `ON DELETE CASCADE`, no batch job | O(N²): compare every new word against all existing words (async batch job; hours for initial load) |
| **Query latency** | ~550 ms/word in SQL Server (common bigrams like `an`/`er` hit many words) | A few milliseconds (single PK seek if stored as directed pairs `(A, B)` and `(B, A)`) |
| **Threshold / formula** | Changeable per query | Fixed at build time (lowering threshold requires full rebuild) |
| **Best fit** | Interactive search with typos, batch matching, smaller vocabularies | In-database deduplication / record linkage (all words already in `NameWord`), or millisecond lookups on known words |

*Tip for `BigramMatch`:* Storing both directions `(A, B)` and `(B, A)` in a single clustered primary key
`(NameWordId1, NameWordId2)` uses roughly the same disk space as storing `Id1 < Id2` plus a reverse covering index,
while turning every lookup into a single primary-key seek.

*Hybrid option:* Maintain `NameWordBigram` for cheap upkeep and arbitrary unseen-word queries, and optionally keep a
compact `BigramMatch` at a high threshold (e.g., `0.8`, ~2M pairs) for instant lookups of the closest known words.

---

## Folder Contents, Quick Start & Tests

| Path | Description |
|---|---|
| `sqlite/schema.sql`, `sqlserver/schema.sql` | Identical schemas (tables, constraints, indexes, view, `DatabaseInfo` seed) for SQLite and SQL Server. |
| `lowweightwords.sql` | Shared starter list of low-weight particles and suffixes (valid on both engines). |
| `sqlite/example.sql`, `sqlserver/example.sql` | Two sample people with all derived values written out. |
| `sqlite/example.db` | Pre-built SQLite database generated from `sqlite/schema.sql`, `lowweightwords.sql`, and `sqlite/example.sql`. |
| `NameDatabase/` | `PersonNameDatabase` C# class (`.NET 10`, zero database-driver NuGet dependencies). |
| `NameDatabase.Test/` | MSTest suite covering `PersonNameDatabase`, the example search query, and `sqlite/example.db` parity. |
| `SoftWx.Match.Database.sln`, `Directory.Build.props` | Solution and build settings for `NameDatabase` and `NameDatabase.Test`. |

### Quick start

- **Inspect right away:** Open `sqlite/example.db` in any SQLite viewer.
- **Create a new database:** Run the scripts in order:
  1. `sqlite/schema.sql` or `sqlserver/schema.sql`
  2. `lowweightwords.sql` (before adding names)
  3. Optionally, `sqlite/example.sql` or `sqlserver/example.sql` (with `sqlcmd`, pass `-f 65001` for UTF-8)
- **Rebuild `sqlite/example.db`** after editing SQLite scripts (delete the old file, then run from `database/`):
  ```bash
  sqlite3 sqlite/example.db ".read sqlite/schema.sql" ".read lowweightwords.sql" ".read sqlite/example.sql" "VACUUM"
  ```

### Running the tests

SQLite tests (including checking that `sqlite/example.db` matches the scripts and that the example search query returns
the expected matches) always run. SQL Server tests run when `SOFTWX_TEST_SQLSERVER` is set to a connection string on a
server where the tests may create and drop temporary databases (e.g.,
`Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true`); otherwise they are skipped.

```bash
dotnet test NameDatabase.Test
```
