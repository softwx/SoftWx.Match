# Example Person-Matching Database

This folder is a reference database design for storing, indexing, and searching person names with SoftWx.Match. It
includes identical schemas for SQLite and SQL Server (including Azure SQL Database), a pre-built SQLite example
database, and a cross-database C# helper (`PersonNameDatabase`) that maintains the derived tables. None of this is
part of the NuGet package.

## Quick Start & Contents

- **Download and run (nothing to install):** Unpack
  [SoftWx.Match.DatabaseExample-win-x64.zip](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.DatabaseExample-win-x64.zip)
  or [SoftWx.Match.DatabaseExample-linux-x64.tar.gz](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.DatabaseExample-linux-x64.tar.gz)
  and run `SearchVisualizer`, which searches the 10,000 made-up people in the `people.db` beside it. For more people,
  run `PersonBuilder` with a number, such as `PersonBuilder 100000`; it asks before it replaces `people.db`.
- **Inspect right away:** Open `sqlite/example.db` in any SQLite viewer.
- **Create a new database:** Run the scripts in order:
  1. `sqlite/schema.sql` or `sqlserver/schema.sql`
  2. `lowweightwords.sql` (before adding names)
  3. Optionally, `sqlite/example.sql` or `sqlserver/example.sql`

  With `sqlcmd`, pass `-I -f 65001` (`-I` enables `QUOTED_IDENTIFIER`, required by the filtered indexes; `-f 65001`
  reads UTF-8 accents).
- **Rebuild `sqlite/example.db`** after editing SQLite scripts (delete the old file, then run from `database/`):
  ```bash
  sqlite3 sqlite/example.db ".read sqlite/schema.sql" ".read lowweightwords.sql" ".read sqlite/example.sql" "VACUUM"
  ```
- **Generate a larger sample SQLite database** (default `10,000` people, up to `1,000,000`, written to `people.db` next to
  the executable without touching `sqlite/example.db`) and **explore blocking interactively** with `SearchVisualizer`
  (when using `dotnet run`, pass `--db` or set `SOFTWX_EXAMPLE_DB` so both apps point at the same file; published builds
  share `database/examples/publish/<rid>/people.db` automatically):
  ```bash
  dotnet run --project examples/PersonBuilder -c Release -- 10000
  dotnet run --project examples/SearchVisualizer -c Release
  ```
- **Run tests:** `dotnet test NameDatabase.Test` (see [Tests](#tests)).

| Path | Description |
|---|---|
| `sqlite/schema.sql`, `sqlserver/schema.sql` | Identical schemas (tables, constraints, indexes, view, `DatabaseInfo` seed) for SQLite and SQL Server. |
| `lowweightwords.sql` | Shared starter list of low-weight particles, suffixes, and single-letter initials (valid on both engines). |
| `sqlite/example.sql`, `sqlserver/example.sql` | Two sample people with all derived values written out. |
| `sqlite/example.db` | Pre-built SQLite database generated from `sqlite/schema.sql`, `lowweightwords.sql`, and `sqlite/example.sql`. |
| `NameDatabase/` | `PersonNameDatabase` C# class (`.NET 10`, zero database-driver NuGet dependencies). |
| `examples/PersonBuilder/` | Console app that generates a realistic, reproducible SQLite sample database (`people.db`, git-ignored) for blocking and scoring experiments. |
| `examples/PersonSearch/` | Shared `.NET 10` SQLite blocking library (pure UDF-free SQL, birthdate variants, and tunable parameters). |
| `examples/SearchVisualizer/` | Cross-platform Avalonia desktop app (Windows & Linux) for interactive person search, random mangled tests, and live parameter tuning. |
| `NameDatabase.Test/` | MSTest suite covering `PersonNameDatabase`, `PersonBuilder`, `PersonSearch`, the example search queries, and `sqlite/example.db` parity. |
| `SoftWx.Match.Database.sln`, `Directory.Build.props` | Solution and build settings for `NameDatabase`, `examples/*`, and `NameDatabase.Test`. |

---

## How This Fits Into a Larger System

Person matching in a real application is a two-stage pipeline:

1. **Candidate retrieval:** Narrow millions of records down to a small shortlist by finding name words that match a
   search query via simplified keys, name groups, or phonetic codes and/or non-name attributes such as birthdate,
   address, or an identifier. Of those attributes, birthdate is one of the most useful, particularly with a fuzzy date
   search that accounts for common entry mistakes such as month/day swaps and digit transpositions.
2. **Candidate scoring:** Score each shortlisted candidate using one or more SoftWx.Match comparisons
   (`SimplifiedWord` with `SimplifiedNameGroup`, `Amphone`, `DamerauOSA`, `BigramDice`, `Editex`, `JaroWinkler`),
   weighted by `NameWord.Weight` and normalized against `PersonName.TotalWeight`. You do not need to use every method:
   in practice, `SimplifiedWord` combined with `SimplifiedNameGroup` tends to carry the most weight, and adding other
   comparisons improves recall by catching cases the others miss.

This example covers **storage and stage 1** — keeping names in searchable forms and finding matching candidates. Final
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
  - **SQL Server:** Supported on on-prem/VM SQL Server and Azure SQL Managed Instance (not Azure SQL Database).
    Requires `clr enabled`, a `.NET Framework 4.8` `SAFE` assembly, and — on SQL Server 2017+ — signing or trusting the
    assembly (`sys.sp_add_trusted_assembly`). This repo doesn't maintain a parallel `.NET Framework` port, though
    converting SoftWx.Match's standalone classes is straightforward (and easy to automate with an AI coding agent,
    noting that `Span`-based code must be rewritten for `.NET Framework`).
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
- **Score** (your matcher): how well two person names match overall, combining similarities and weights.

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
  scoring, while `GivenNames` and `FamilyNames` remain the source of truth for display and for rebuilding derived
  columns if library rules ever change. Missing given or family names are stored as `''` rather than `NULL` (with a
  `CHECK` requiring at least one non-empty field) so queries and C# code don't have to branch on `NULL`s.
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
  stays consistent with word-by-word scoring. The example's scorer (`examples/PersonSearch`) doesn't use it. It reads all
  of each candidate's words anyway, and adds up their weights itself, because it gives initials a weight of their own and
  sometimes joins two words into one (`Mary Ann` / `Maryann`).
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
  `DigitHandling`, and `PhoneticAlgorithm` (including a version tag, e.g. `'Amphone v1, maxLength 5'`). Because stored
  keys and codes must match what your application computes at query time, `PersonNameDatabase` checks all three on
  startup and refuses to write if they differ.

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
  and sometimes accent-insensitive, and older collations (such as `SQL_Latin1_General_CP1_CI_AS`) treat scripts without
  sort weights (Amharic, Cherokee, Khmer, Tibetan, Mongolian) as equal to `''`. Using `Latin1_General_100_BIN2` on
  transformed columns and on the non-blank `PersonName` `CHECK` constraint ensures exact ordinal comparisons and
  accepts every Unicode script.
- **64-bit `float` in SQL Server (not 32-bit `real`):** SQLite's `REAL` is already 64-bit IEEE double. SQL Server's
  32-bit `real` stores values like `0.7` slightly low (`0.699999988...`), causing `WHERE Similarity >= 0.7` against a
  C# `double` or SQL literal to silently drop exact `0.7` matches. Using `float` matches SQLite and C# `double`
  bit-for-bit.
- **Filtered and covering indexes:** Sparse/nullable indexes (`PersonName (PersonNameId) WHERE NeedsUpdate = 1`,
  `Person (Birthdate) WHERE Birthdate IS NOT NULL`, `NameWord (PhoneticCode) WHERE PhoneticCode IS NOT NULL`) omit
  settled or `NULL` rows, keeping `IX_PersonName_NeedsUpdate` nearly empty at steady state. In SQL Server,
  `IX_NameWord_Simplified` and `IX_NameWord_PhoneticCode` `INCLUDE (Weight)`, and
  `IX_SimplifiedNameGroup_MemberSimplified` `INCLUDE (Similarity, Reviewed)` so search queries avoid key lookups.
- **Column widths and worst-case expansion:** Both schemas bound `GivenNames` and `FamilyNames` to 256 characters
  (`nvarchar(256)` in SQL Server, `CHECK (length(...) <= 256)` in SQLite, which also guarantees a name never exceeds
  `PersonNameToNameWord.Position`'s `255`-word limit). Because `NormalizeString` can expand typographic ligatures up to
  3× (`ﬃ` → `ffi`) and rare Unicode decompositions up to 4×, the unindexed `StandardizedGivenNames` and
  `StandardizedFamilyNames` columns in SQL Server are `nvarchar(1024)` (4×) so they never overflow. For the indexed
  `NameWord` columns, `PersonNameDatabase` caps individual tokens at `256` characters (`NameWord.Word nvarchar(256)`)
  and simplified keys at `128` characters (`NameWord.Simplified nvarchar(128)`, matching `SimplifiedNameGroup` so its
  composite PK stays well under SQL Server's 900-byte clustered key limit) while keeping the full standardized text
  intact on `PersonName`.

---

## Maintaining Derived Data

`PersonNameDatabase` works over any open ADO.NET `DbConnection` to SQLite or SQL Server (including Azure SQL Database)
with no driver packages baked into `NameDatabase.csproj`. Most write methods run in a single transaction
(`UpdatePendingNames` and `RebuildAll` commit in batches).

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

- **Deadlock avoidance:** `UpdatePendingNames` claims pending rows in `PersonNameId` order, then resolves every
  distinct new word across the entire batch in deterministic ordinal order using `UPDLOCK, HOLDLOCK` on SQL Server
  and `ON CONFLICT (Word) DO NOTHING` on SQLite. This avoids word-insert lock-order deadlocks; as with any concurrent
  database workload, callers should still be prepared to retry transient deadlocks.
- **SQL injection:** Every value is passed as a `DbParameter`, and `[ConstantExpected]` on internal SQL helpers makes
  non-constant SQL strings a compile-time error.

### Weights, frequencies, and rule upgrades

- **Pre-load low-weight words first:** Every word defaults to weight `1.0`. Words that carry little identifying power
  (particles like `de`/`delos`/`vander`/`abdul`, suffixes like `jr`/`sr`/`ii`/`iii`, and single-letter initials) should be loaded from `lowweightwords.sql` (expanded for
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

- **Frequencies:** `NameWord.Frequency` tracks distinct people per word for analytics or frequency-informed weighting
  (the example search uses it to adjust scores for rare and common names).
  Nothing in the schema requires it to be real-time; running `UpdateFrequencies()` periodically is enough.
- **Upgrading transforms, digit handling, or phonetic rules:** When `Transform.OutputVersion`, `DigitHandling`, or the
  phonetic algorithm/version changes, `new PersonNameDatabase(...)` refuses to write until stored values are rebuilt.
  Call the static `PersonNameDatabase.RebuildAll(connection, kind)` method while no other writers are active: it marks
  all names pending, recomputes `Simplified` and `PhoneticCode` on existing `NameWord` rows in place (preserving custom
  weights), rebuilds all standardized names, links, total weights, and frequencies in batches, and updates
  `DatabaseInfo` **last** so the version guard remains active if a rebuild is interrupted. Two manual checks still
  apply when `Transform` rules change:
  - `SimplifiedNameGroup` keys come from `SimplifiedWord` and are not modified by `RebuildAll` — reload or update your
    name groups from the matching release, or group matches can silently stop matching.
  - If changed standardization rules split or form different words, any newly created words start with weight `1.0` —
    re-check your low-weight word list afterward.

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

Both load columns by position, so they work regardless of header column names. With SQL Server `BULK INSERT`, add
`ROWTERMINATOR = '0x0a'` if the CSV file uses LF line endings (such as a direct GitHub download or the Linux archive).

### Finding candidate people (stage 1)

Normalize and standardize the search query, split it into words, and find candidate people whose names contain a word
matching a search word via `SimplifiedWord`, `SimplifiedNameGroupKey`, or `Amphone`:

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

In `sqlite/example.db`, searching for `mary` (`SimplifiedWord` = `mary`, `Amphone` = `MRA`) matches `maria` via the
name group and phonetic code, returning person `1` (`maria delos angeles` / `portillo gomez`, `TotalWeight = 4.3`) for
stage-2 scoring.

> **Skip low-weight search words in stage 1:** Don't run this lookup for particles or suffixes such as `de`, `al`,
> `van`, or `jr` — they match a huge share of the database for very little signal. Retrieve candidates using the
> higher-weight words of the query, and let stage-2 scoring evaluate the full standardized name. The exception is a
> query with too few other words: `examples/PersonSearch` searches `Al Bin` by requiring both low-weight words, and
> narrows a one-word search that returns too many people by also requiring its low-weight word.

### Spaced vs. fused names (optional)

`StandardizeName` keeps particles (`"van dyke"`, `"dela cruz"`) and compound names (`"mary ann"`) separate, so
single-word lookups alone won't bridge spaced and fused spellings (`"vandyke"`, `"delacruz"`, `"maryann"`). This isn't
required, but if you want higher recall on those cases:

- **Stage 2 (scoring):** Compare single words against adjacent pairs (`words[i] + words[i + 1]`) in both names (see
  [StandardizeName](https://github.com/softwx/SoftWx.Match#standardizename)); often another word or birthdate already
  retrieves the candidate in stage 1.
- **Stage 1, spaced query vs. fused database (`"van dyke"` → `"vandyke"`):** Include concatenated adjacent query pairs
  (`words[i] + words[i + 1]`) in the `NameWord` lookup.
- **Stage 1, fused query vs. spaced database (`"vandyke"` / `"maryann"` → `"van dyke"` / `"mary ann"`):** Either strip
  known particle prefixes (`van`, `dela`, `vander`, …) to look up the root, or probe `NameWord` (`Word`/`Simplified`)
  in one `IN (...)` query with candidate splits of longer query words (length ≥ 6) and keep splits where both halves
  exist. (Indexing every adjacent pair at write time avoids query-time splitting, but should be limited — e.g. to
  particle pairs or family names — so `first + middle` combinations don't bloat `NameWord`.)

---

## Optional Extension: Bigram Tables

Bigrams (`BigramDice`, especially with `sortPairs: true`) catch typos, dropped letters, and transpositions that
`SimplifiedWord`, name groups, and phonetic codes miss. They are omitted from the base schema because stage-2 scoring
doesn't need a bigram table whenever it can call `BigramDice` directly (in app/service code, SQL CLR, or a SQLite
function). A bigram table is useful for **stage-1 database search**, or for **pure-SQL scoring** without custom
functions. (Estimates below are from the 785,000 distinct words in `Data/NCnamewordcounts.csv` with `sortPairs: true`.)

| | Option 1: `NameWordBigram` (inverted index) | Option 2: `BigramMatch` (precomputed pairs) |
|---|---|---|
| **Stores** | One row per `(Bigram, NameWordId)` + bigram count on `NameWord` | Precomputed `(NameWordId1, NameWordId2, Similarity)` pairs `>= minSimilarity` |
| **Unseen / misspelled query words** | **Supported** — split any query word into bigrams on the fly | **Not supported** — query word must already exist in `NameWord` |
| **Size (785K words)** | ~5.7M rows (~60 MB compressed) | Undirected (1 row/pair): ~63M at `0.6`, ~11M at `0.7`, ~2M at `0.8`; storing both directions `(A, B)` and `(B, A)` doubles rows but eliminates the reverse index |
| **Insert upkeep** | O(1): ~7 rows per word, `ON DELETE CASCADE`, no batch job | O(N²): compare each new word against all existing words (async batch job; hours for initial load) |
| **Query latency** | ~550 ms/word in SQL Server (common bigrams hit many words) | A few milliseconds (single PK seek with directed pairs) |
| **Threshold / formula** | Changeable per query | Fixed at build time (lowering threshold requires full rebuild) |
| **Best fit** | Interactive search with typos, batch matching, smaller vocabularies | In-database deduplication / pure-SQL scoring (words already in `NameWord`), or millisecond lookups on known words |

---

## Sample Data Generator (`examples/PersonBuilder`)

`examples/PersonBuilder` is a lightweight SQLite console app that builds a larger, realistic sample database on your
machine (leaving `sqlite/example.db` and the schema scripts untouched):

```bash
dotnet run --project examples/PersonBuilder -c Release -- 10000
dotnet run --project examples/PersonBuilder -c Release -- 50000 --db C:\Temp\people.db --seed 42
```

To publish a self-contained single-file executable (`PersonBuilder.exe` on Windows or `PersonBuilder` on Linux, no
`.NET` install needed, with `lowweightwords.sql` and `sqlite/schema.sql` next to it in git-ignored
`database/examples/publish/<rid>/`):

```bash
dotnet publish examples/PersonBuilder -p:PublishProfile=win-x64
dotnet publish examples/PersonBuilder -p:PublishProfile=linux-x64
```

- **Target path:** Uses `--db <path>`, then the `SOFTWX_EXAMPLE_DB` environment variable, then `people.db` in the
  executable's folder (e.g., `database/examples/publish/<rid>/people.db`, git-ignored). Paths under `database/sqlite/`
  and `database/sqlserver/` are always refused. If the target file already exists, `PersonBuilder` asks for `[y/N]`
  confirmation before overwriting it unless `--force` is passed (existing files outside `database/examples/` without
  `PersonBuilder`'s SQLite `application_id` marker also require `--force`).
- **Data sources (no US Census data):** Checks for `Data/` beside the executable first, then walks up
  to the repository root. Combines `Data/NCnamewordcounts.csv` (frequency-weighted words based on North Carolina voter names, with
  light de-normalization for accents/`ñ`/`ç`, `O'` apostrophes, hyphens, and `Mc`/`St.`/`de la`/`van der`
  forms), `Data/WIKIDATAnames.csv` (raw names from many cultures, based on Wikidata), small curated sets of Arabic and Hispanic names
  (`Sulaiman bin Rashid al Tikriti`, `María del Carmen García López`), and `Data/namegroups.csv` (always loaded in full into `SimplifiedNameGroup`).
  A person's names keep to one source, so uncommon diacritics don't mix with English names: about 95% of ordinary names
  are from North Carolina and 5% from Wikidata. Output is deterministic for a given `--seed` and set of `Data/` files.
- **Cohorts & birthdates:** Generates up to `1,000,000` people, all with non-null birthdates spaced to average `min(5% of count, 100)`
  people per birthdate, or the average given by `--people-per-birthdate <n>`. About 75% form a diverse base population (with ~5% having a second `PersonName`), and ~25% are
  intentional pairs anchored to base people — real variant spellings/name-group partners, extra/missing non-conflicting
  words, conflicting middle names/surnames/suffixes, spaced vs. fused forms, and a small slice of full/partial field
  transpositions — with 75% exact and 25% fuzzy birthdates. Derived pairs are recorded in a compact
  `PersonBuilderTruth` table (only in generated databases) to evaluate blocking and scoring.
- **Bulk loading:** Loads names the way any other program can. It inserts each 10,000 people and their raw names in one
  transaction, then calls `PersonNameDatabase.UpdatePendingNames` to build the standardized names, words, and links,
  1,000 names per transaction. `UpdateFrequencies()` runs once at the end.

## Interactive Search, Blocking & Scoring (`examples/PersonSearch` & `examples/SearchVisualizer`)

`examples/PersonSearch` implements the full two-stage search pipeline over SQLite: Stage 1, candidate blocking using
**pure, UDF-free SQL** (no custom SQLite functions and no temp tables), and Stage 2, in-memory C# scoring
(`WordSimilarityScorer` and `CandidateScorer`). `examples/SearchVisualizer` is a cross-platform Avalonia desktop app
(Windows & Linux) that displays scored, ranked candidates separated by **Solid**, **Possible**, and **No Match** dividers,
and lets you tune every blocking and scoring lever:

```bash
dotnet publish examples/PersonBuilder -p:PublishProfile=win-x64
dotnet publish examples/SearchVisualizer -p:PublishProfile=win-x64
# (or linux-x64 — both apps publish side by side into database/examples/publish/<rid>/)
```

- **Database lookup & zero file locks:** Opens `--db <path>`, then `SOFTWX_EXAMPLE_DB`, then `people.db` next to the
  executable (plus **File > Open Database...** / **Browse...**). Uses non-pooled read-only connections per search so
  you can rebuild `people.db` with `PersonBuilder` while `SearchVisualizer` stays open.
  Up to 512 MB of the file is memory-mapped, which makes most searches faster, though the first one or two after a restart
  can be slower on a large database.
- **Using another kind of database:** The matching code doesn't depend on SQLite. Everything that does is in a `Sqlite`
  folder in each project, behind one interface: `ISearchDatabase` (`PersonSearch`), `IVisualizerDatabase`
  (`SearchVisualizer`), and `IBuilderDatabase` (`PersonBuilder`). To search another database, write a class like
  `SqliteSearchDatabase` that implements the seven methods of `ISearchDatabase`; the blocking and scoring code stays as it
  is. Only SQLite is provided. The scripts can't be used unchanged elsewhere, and the two name-blocking scripts
  (`block_by_name.sql` and `block_by_name_single.sql`) are written around how SQLite plans queries, so allow time to
  rewrite and time them for another database.
- **Database views & static SQL scripts (no temp tables, no SQL UDFs):** Reusable relational logic lives in SQLite
  views (`examples/PersonSearch/Sqlite/views.sql`: `ReviewedSimplifiedNameGroupLink` and `PersonNameWordDetail`, applied
  by `PersonBuilder` into `people.db`), and blocking/scoring batch queries live in static `.sql` scripts under
  `examples/PersonSearch/Sqlite/` (using SQLite's `json_each` + CTEs so there is no dynamic SQL string building and no
  `CREATE TEMP TABLE`).
- **Stage 1 — Blocking modes (`CandidateBlocker`, with a class for each mode in `Blocking/`):**
  - **Birthdate provided:** blocks by birthdate across exact + valid fuzzy variants (transposed day/month,
    non-zero-padded day digits, transposed year last-2 digits, and non-boundary-crossing day/month/year ±1).
    When a name is also entered, people born on a fuzzy variant date must share ≥ 1 name word with it via
    `Exact | Simplified | Reviewed Group | Amphone` (seeking `PersonNameToNameWord` by primary key per DOB-matching
    person rather than scanning all expanded word IDs). This drops most people cheaply before they are scored. If a search
    word splits into two stored words, as `Kathleenjoseph` does, sharing the rarer of the two is enough.
    Everyone born on the exact date is scored: with an exact birthdate, the name needs a score of only 0.50 to be a
    possible match at the default settings, which a name misspelled in every word can still reach without sharing one.
  - **Name-only search (no birthdate):** first finds the words to look for: Exact, Simplified,
    reviewed `SimplifiedNameGroup` links (filterable by `Spelling`, `Nickname`, `Abbreviation`, `Cultural`), optional
    `Amphone` codes (filtered in C# with `DamerauOSA` before joining `PersonNameToNameWord`), and optional spaced/fused
    variants. Then it finds the people with those words: it pre-filters qualifying `PersonNameId`s before multi-slot
    aggregation (`block_by_name.sql`, `>= 2` substantive slots or single-rare-word rescue) and uses a streamlined
    single-slot query (`block_by_name_single.sql`) when only one substantive word is searched. Low-weight words
    (particles, suffixes) fill missing slots: a search of only low-weight words uses two of them as the slots, and
    a one-word search that hits `MaxNameCandidates` reruns with its heaviest low-weight word as a required second slot.
    Name-only blocking still misses some near spellings; see [Extending Name-Only Blocking](#extending-name-only-blocking).
- **Stage 2 — Candidate scoring & ranking (`CandidateScorer`, `NameScorer`, `WordPairing`, `WordSimilarityScorer`):**
  - Batch-fetches candidate words (`fetch_candidate_words.sql`, deduplicating decoded `NameWord` strings by `NameWordId`)
    and reviewed group links (`fetch_group_links.sql`) in zero-N+1 queries, then scores every word pair. `WordSimilarityScorer`
    handles exact matches and initials (first-letter match only) itself. For two full words it keeps the best result of a
    short list of comparisons, after each one's penalty: simplified names, reviewed name groups, `Amphone`, and
    `DamerauOSA` for typos. Results below `MinWordMatchSimilarity` count as no match.
  - Each comparison is a comparer class in `WordComparers/` that implements `IWordComparer` and is given only its own settings.
    The list is in `WordSimilarityScorer.CreateDefault`, so trying another one means adding a line there, such as a
    `SimilarityComparer` that calls `JaroWinkler`, `Editex`, or `BigramDice`. `WordMatchMethod` already has values for
    these. `DoubleMetaphone` isn't used because it matches too many unrelated names, such as Ann and John.
  - Performs optimal 1-to-1 word alignment across each candidate's `PersonName` rows using reusable per-search scratch
    buffers and a 1-row fast path (with optional spaced/fused collapsing penalized by `SpacedFusedPenalty`,
    `MismatchedNameTypePenalty`, flat `MismatchedPositionPenalty` — also applied on full Given↔Family transposes —
    once-only `MismatchedFirstNamePenalty` when Given Name position 1 moves, `InitialWeight` for single-character
    initials matching `lowweightwords.sql`'s `0.5` default for `'a'`–`'z'`, a parameter-free denominator
    `min + (max(1, max) - max(1, min)) / (max(1, min) * max(1, max))` of the two names' total word weights, per-field
    `MismatchedWordPenalty` for conflicting words, and `UnmatchedWordPenalty` divided by the number of matched words
    for each word that is only missing from the other name).
  - Never rates a match Solid when an initial stands in for a full given name (`J` for `John`) unless another full given
    name matches: `J Smith` / `John Smith` is Possible at best, but `Mary J Smith` / `Mary Jane Smith` can be Solid.
  - Raises the combined score a little when the matched words are rare names and lowers it a little when they are common
    ones (`NameRarity`). With 500,000 people, the default settings, and matching birthdates, `John Smith` /
    `John Albert Smith` drops from Solid to Possible, and `Shanikwa Pinklewaite` / `Shanikqua Marie Pinklewaite` rises
    from Possible to Solid.
    - Each pair of full words adds `NameWeight × 0.0175 × log10(people / (500 × count)) × similarity`, where `count` is
      `NameWord.Frequency` of the pair's more common word, and `similarity` leaves out the penalties for words in a
      different field or position. A word that 1 person in 500 has changes nothing.
    - When two words were joined to match one (`Mary Ann` / `Maryann`), the `log10` parts of the two are added, so that a
      rare way to write two common names doesn't look like a rare name.
    - Unmatched words don't count, because they already have penalties. The total is limited to ±0.05.
    - A perfect match of everything searched for always stays 1. Otherwise the boost closes at most half of the gap to 1,
      so only a perfect match scores 1.
    - It is used only when the database has at least `MinPeopleForRarity` people (100,000 by default), because almost
      every name looks rare in a small one. It needs current frequencies (`UpdateFrequencies()`).
  - Combines birthdate and name scores via `BirthdateWeight` / `NameWeight` (`1 - BirthdateWeight`), sorts by rating and
    then score, and groups rows under **Solid**, **Possible**, and **No Match** dividers (hover any candidate row for the full word-by-word score breakdown).
- **Random Search & Parameters dialog:** **Random Search** picks a random person with a birthdate from the database,
  applies realistic manglings (most often a DB-backed spelling/nickname variant or typo, or a missing/added word, then a
  birthdate variant; now and then a suffix on the family name or the first of two surnames in the given names; rarely
  swapped words, swapped given and family names, or a `0` for an `o` — always keeping a birthdate and never an exact match), highlights the
  source person, and reports its rank, tier, and score. **Options > Parameters...** opens a 3-tab dialog to edit or reset every threshold, weight,
  birthdate variant score, blocking control, alignment/structure lever, and word-similarity penalty.

## Tests

SQLite tests (including `sqlite/example.db` parity, `RebuildAll`, concurrency, and the search queries) always run. SQL
Server tests run when `SOFTWX_TEST_SQLSERVER` holds a connection string to a server where the tests may create and drop
temporary databases (e.g., `Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true`);
otherwise they are skipped.

```bash
dotnet test NameDatabase.Test
```

## Extending Name-Only Blocking

`examples/PersonSearch` finds name-only candidates only through a stored word's exact spelling, `SimplifiedWord` key,
reviewed name-group link, or `Amphone` code (plus spaced/fused pairs). That keeps stage 1 cheap, but it misses words
that differ by a prefix or a letter or two that change both the simplified key and the phonetic code. Searching for
`Ballance` doesn't retrieve `St. Ballance` (stored as `stballance`), and `Vanders` doesn't retrieve `Vander`. Birthdate
searches are less exposed: a candidate there needs only one name word to match.

The example leaves this gap open on purpose, because the right fix depends on the size of the vocabulary and on how the
database is deployed. Three ways to close it are described below. The numbers were measured on a 500,000-person
database built by `PersonBuilder` (112,953 distinct name words), using 2,928 search words: 300 sampled words plus
typo, prefix, and suffix variants of each. Of the stored words that `WordSimilarityScorer` rates `0.80` or higher
against a search word (single-letter initials left out), the current lookups find 86.5%. (For a bigram table on a
larger vocabulary and on SQL Server, see [Optional Extension: Bigram Tables](#optional-extension-bigram-tables).)

| | Trigram keys in `NameWord` | `NameWordBigram` table | Whole `NameWord` list in memory |
|---|---|---|---|
| **How it works** | Five extra columns on `NameWord` hold hashes of five of the word's padded trigrams (`^ba`, `bal`, …, `ce$`), each with a filtered index. The search looks up every trigram of the search word against all five columns. | One row per `(Bigram, NameWordId)`. The search counts the bigrams each stored word shares with the search word and keeps words above a Dice threshold. | The application loads `Word`, `Simplified`, `PhoneticCode`, and `Weight` for every word and compares search words against them in memory. |
| **Space** | +7.6 MB (+6.8%) | +7.0 MB (+6.3%), 683,391 rows | None in the database. About 20–40 MB per process; loading took 0.27 s. |
| **Database work per search word** | About 2,400 index entries read (95th percentile 6,200), and about 2,200 words returned for the application to filter | About 22,700 index entries read (95th percentile 49,000) and grouped; few rows returned | None |
| **Strong matches found that the current lookups miss** | 97.5% | 95.4% at Dice ≥ 0.5; 94.8% at ≥ 0.6 | Up to 100% when every word is compared |
| **Advantages** | Few index reads. No new table. | A familiar design. SQL can rank by Dice, so a cap drops the weakest words first. | No schema change, and the best recall. Easy to add or remove. |
| **Disadvantages** | A schema change, plus a stored hash algorithm that must stay identical everywhere. Can't rank in SQL. Still misses 3–4-letter words and letter swaps in short words. | About 10× the index reads of trigram keys, because common bigrams such as `an` and `er` occur in tens of thousands of words. | Each process needs its own copy and must reload new words and weight changes. A vocabulary of millions of words needs an in-memory index rather than a scan. |

**Filter the added words with the stage-2 scorer.** All three return many words that stage 2 would reject, so filter
them in the application before the person join. The measured junk depended on the filter, not on the method. With a
loose filter (the better of `Editex` and `DamerauOSA` at ≥ 0.60), each search word gained about 90 words, about 95% of
them rated below `0.70` by `WordSimilarityScorer`. The person-name links to join also grew about 11× (from an average of
259 per search word). Filtering with `WordSimilarityScorer` itself added about 10 words and 2.5× the links at ≥ 0.70,
and about 8 words and 2× the links at ≥ 0.75. A filter at ≥ 0.80 adds almost nothing but defeats the purpose:
`ballance` → `stballance` scores 0.755, and `stballance` → `ballancer` 0.704.

**Mind the candidate cap.** More matching words mean more people per search, so a cap such as `MaxNameCandidates`
truncates more often for common names. Whichever method you use, check how often searches hit the cap at the filter
level you choose.
