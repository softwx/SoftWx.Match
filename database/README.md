# SoftWx.Match database example

An example of how to store person names in a database and search them with the [SoftWx.Match](https://github.com/softwx/SoftWx.Match) library. It has two apps, one that makes a sample database of made-up people and one that searches it, and SQL and C# code that you can use in your own system. It isn't part of the NuGet package.

This page is about the apps and the code. For the design of the tables, and the reasons behind it, see [DESIGN.md](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md). For lessons from a production person-matching system — including issues beyond the scope of this example — see [LESSONS.md](https://github.com/softwx/SoftWx.Match/blob/master/LESSONS.md).

## The apps

Both apps run on Windows and Linux, and both are in the download.

| App | What it does |
|---|---|
| [Search Visualizer](#search-visualizer) | Desktop app that searches a database of people by name, birthdate, or both. It rates each match, shows how its score was worked out, and lets you change the settings. |
| [Person Builder](#person-builder) | Command-line tool that makes a sample database of up to 1,000,000 made-up people for the Search Visualizer to search |

## Running the downloaded apps

There is nothing to install. The download holds both apps, the files that Person Builder needs, and `people.db`, a sample database of 10,000 made-up people.

### Windows

1. Download [SoftWx.Match.DatabaseExample-win-x64.zip](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.DatabaseExample-win-x64.zip).
2. Extract the whole zip. The apps need the files beside them, so don't run them from inside the zip.
3. Open the extracted folder that holds the apps, and double-click `SearchVisualizer`. Or open a terminal in that folder and type `.\` and the app's name:

   ```powershell
   .\SearchVisualizer
   .\PersonBuilder
   ```

Because the downloaded apps aren't signed, Windows may show "Windows protected your PC". To run the app, choose **More info** and then **Run anyway**. If you're uncomfortable doing that, you can look over the source code in this repository and [build the apps](#building-and-running-from-source).

### Linux

1. Download [SoftWx.Match.DatabaseExample-linux-x64.tar.gz](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.DatabaseExample-linux-x64.tar.gz).
2. Unpack it and open its folder:

   ```bash
   tar -xzf SoftWx.Match.DatabaseExample-linux-x64.tar.gz
   cd SoftWx.Match.DatabaseExample-linux-x64
   ```
3. Type `./` and the app's name:

   ```bash
   ./SearchVisualizer
   ./PersonBuilder
   ```

On a minimal Linux system, Search Visualizer may first need these packages (the names are for Ubuntu 24.04):

```bash
sudo apt-get install --no-install-recommends libx11-6 libice6 libsm6 libfontconfig1 libicu74 fonts-dejavu-core
```

### Verifying a download

You can verify that GitHub Actions built the download from this repository's source by running `gh attestation verify <downloaded file> --repo softwx/SoftWx.Match` with the [GitHub CLI](https://cli.github.com/).

## Building and running from source

You need the .NET 10 SDK and a copy of this repository. Run these commands from the `database` folder.

```bash
dotnet publish examples/PersonBuilder -p:PublishProfile=win-x64
dotnet publish examples/SearchVisualizer -p:PublishProfile=win-x64
```

For Linux, use `linux-x64` instead of `win-x64`. This puts both apps in `examples/publish/win-x64` or `examples/publish/linux-x64` (ignored by Git). Run them from there in the same way as the downloaded apps. Run Person Builder first, because there is no `people.db` until it makes one.

You can also use `dotnet run`. Each app then looks for `people.db` in its own build folder, so tell both to use the same file:

```bash
dotnet run --project examples/PersonBuilder -c Release -- --db people.db
dotnet run --project examples/SearchVisualizer -c Release -- --db people.db
```

### Tests

```bash
dotnet test NameDatabase.Test
```

The SQL Server tests are skipped unless the environment variable `SOFTWX_TEST_SQLSERVER` holds a connection string, such as `Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true`. The tests create temporary databases on that server, and drop them afterwards.

### What is in the folder

| Path | Contents |
|---|---|
| `sqlite/`, `sqlserver/` | Scripts that create the tables, and add two sample people. `sqlite/example.db` is a small database made with the SQLite ones, which you can open in any SQLite viewer. |
| `lowweightwords.sql` | A starter list of words that say little about who someone is, such as `de` and `jr` |
| `NameDatabase/` | C# code that keeps the name tables up to date |
| `examples/PersonSearch/` | C# and SQL code that searches for people |
| `examples/SearchVisualizer/`, `examples/PersonBuilder/` | The two apps |
| `NameDatabase.Test/` | Tests for all of the above (MSTest) |

`SoftWx.Match.Database.sln` holds all of the projects. They are built against the library's source in this repository, and are not part of `SoftWx.Match.sln`.

## Search Visualizer

Opens the `people.db` beside it when it starts. It only reads the database.

### Searching

Enter given names, family names, a birthdate, or any combination, and choose **Search**. Birthdates can be written as `1985-03-12` or `3/12/1985`. The line under the boxes shows how the library standardized the name, and each word's [simplified key](https://github.com/softwx/SoftWx.Match#simplifiedword).

**Random Search** picks someone from the database, makes one or more realistic mistakes in their name or birthdate, and searches for the result. A banner says who it is and what was changed, that person is highlighted in the results, and the status bar shows where they ranked. Most of the mistakes are a different spelling, a nickname, a typo, or a missing or extra word. Some are in the birthdate. Now and then, words are in the wrong place. Random Search always includes a birthdate; to try a search by name alone, use **Search**.

### Reading the results

People are listed under three headings, best score first:

- **Solid:** a score of at least 0.95
- **Possible:** a score of at least 0.80
- **No Match:** a lower score. A real system wouldn't show these; they are here so that you can see how the search works.

Each row shows the score, the birthdate (DOB) score, the name score, and the person. **Match Details** sums up how the birthdate and each word matched:

| Shown | Meaning |
|---|---|
| `DOB Day/Month swap` | How the birthdate differs |
| `smith=smith` | The same word in both names |
| `bill≈william (Nickname 0.86)` | Two different words that match, with the method and the similarity |
| `-ann` | A word that you searched for, but that isn't in the person's name |
| `+lee` | A word in the person's name that you didn't search for |

Hover the mouse over a row to see the full calculation, word by word. The status bar shows how many people were found and how long the search took.

### How people are found

Comparing a search with everyone in the database would be slow, so the search first finds the people who are worth comparing. This step is often called blocking.

**With a birthdate**, it finds everyone born on that date, and everyone born on a date that could be a mistyped form of it:

| Mistake | Example | Birthdate score |
|---|---|---|
| None | | 1.00 |
| Wrong century, when the birthdate entered is in the future | 2030 for 1930 | 0.90 |
| Day and month swapped | 1990-04-12 for 1990-12-04 | 0.85 |
| Digits of the day swapped | 12 for 21 | 0.85 |
| Last two digits of the year swapped | 1978 for 1987 | 0.85 |
| Day, month, or year off by 1 | 1990 for 1991 | 0.80 |
| Year off by 10 | 1975 for 1985 | 0.80 |

If you also entered a name, the people born on one of the mistyped dates must share at least one name word with it.

**Without a birthdate**, people must share at least two name words with the search. One is enough if you entered only one, or if it is rare (at most 10 people have it or a word related to it). Words with a low weight, such as `de`, are used only when there aren't enough others. At most 1,000 people are kept.

Words count as shared if they are the same, or if they have the same simplified key, a link in a reviewed [name group](https://github.com/softwx/SoftWx.Match#name-groups), or the same [`Amphone`](https://github.com/softwx/SoftWx.Match#amphone) code and a similar spelling. [Short words and suffixes](#short-words-and-suffixes) can match in fewer ways. One word can also match two that were joined, such as `Maryann` for `Mary Ann`. A search without a birthdate may still miss some near spellings; [DESIGN.md](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#extending-name-only-blocking) explains why, and three ways to find them.

### How people are scored

**1. Words are paired up.** Each word of the search is paired with at most one word of the person's name, so that the names match as well as possible. The similarity of a pair is the best of these, after the penalty is subtracted:

| Method | Similarity | Penalty |
|---|---|---|
| Exact | 1.0 when the words are the same | none |
| Initial | 0.88 when one is an initial and the other starts with it | none |
| Simplified name | Nearly 1.0 when the simplified keys are the same: a little lower when the spellings differ, most of all for short words | 0.08 |
| Name group | The similarity of the link in a reviewed name group. For spelling links, it is a little lower when the spellings differ. | 0.09 |
| Amphone | Up to 1.0 when the `Amphone` codes are the same: the more the spellings differ, the lower it is | 0.22 |
| Damerau | `Similarity.DamerauOSA` | 0.15 |

A result below 0.50 doesn't count as a match. Short words and suffixes can't use all of the methods, as explained [below](#short-words-and-suffixes).

**2. The name gets a score.** It adds up the similarities of the pairs, and compares the total with the words in both names, so words without a pair lower it. Words with a low weight, such as `de` and `jr`, count for less, and single-letter initials have a weight of 0.5. These differences lower the score further:

| Difference | Effect |
|---|---|
| Two words were joined to match one with the same spelling, simplified key, or name group, such as `Mary Ann` and `Maryann` | The similarity of the pair is 0.05 lower |
| A given name is paired with a family name | The pair counts 25% less |
| The words are in a different order, such as `Garcia Lopez` and `Lopez Garcia` | Each pair that is out of order counts 10% less. A pair is not out of order just because a word before it is missing or in the other field. |
| The first given name is in a different position | The pair counts 50% less, instead of 10%. This happens only once for a name. |
| A given name conflicts with a different given name, or a family name with a different family name | The score is 0.15 lower. An initial conflicts too, such as `A` with `Robert`. |
| A word is only missing from the other name | The score is lower by 0.07 divided by the number of pairs |

Low-weight words such as `de` and `jr` never count as conflicting or missing, but initials do.

An initial can match a name in the other field only if a family name matches too. So the `G` in `Maria G Lopez` matches `Garcia` in `Maria Garcia Lopez`, but the `R` in `Michael R Spencer` doesn't match `Resto` in `Michael Resto`.

**3. The scores are combined.** The birthdate is 60% of the total and the name 40%. If you entered only one of them, its score is used alone.

**4. Two rules can change the result:**

- **Initials:** if only an initial matches a full given name, the match is Possible at best. So `J Smith` and `John Smith` are never Solid, but `Mary J Smith` and `Mary Jane Smith` can be.
- **Rare names:** the score goes up a little if the matched names are rare, and down a little if they are common, by 0.05 at most. This is used only when the database has at least 100,000 people, because almost every name looks rare in a small one.

[DESIGN.md](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#how-the-example-search-works) has the formulas.

### Short words and suffixes

Unrelated short names often look or sound alike, such as `Li` and `Ly`, or `Dan` and `Tan`. So short words can match in fewer ways. The shorter word of a pair decides which:

| Shorter word | Can match by |
|---|---|
| 1 letter | Exact, Initial |
| 2 letters | Exact, Name group, Damerau |
| 3 letters | Exact, Simplified name, Name group, Damerau |
| 4 letters or more | Exact, Simplified name, Name group, Amphone, Damerau |
| `jr`, `sr`, `ii`, `iii`, or `iv` | Exact |

The same rules apply to finding people, except that Initial and Damerau are used only for scoring.

One result may be a surprise: `An` matches `Anna` (0.81) better than `Ann` (0.52), because only `Anna` has a link to it in a name group.

[Word Match Visualizer](https://github.com/softwx/SoftWx.Match/blob/master/tools/README.md) uses the same name groups, but it scores some pairs differently. It has no rules for short words, and takes more off for short simplified keys instead, so `Bill` and `William` get 0.81 there and 0.86 here. Its Simplified name, Name group, and Amphone similarities don't depend on how differently the words are spelled, so `Paul` and `Paula` get 0.78 there and 0.74 here.

### Changing the settings

**Options > Parameters...** (`Ctrl+P`) lets you change nearly all of the numbers above. If you choose OK, the search is repeated with the new values. They aren't saved, so the app always starts with the defaults.

- **General & Birthdate:** the scores needed for Solid and Possible, how much the birthdate counts, when rare names count, and the score for each birthdate mistake. A score of 0 turns that mistake off.
- **Finding & Scoring Names:** which kinds of name group to use, how people are found by name, and the penalties for words that are misplaced, conflicting, missing, or joined
- **Word Similarity Penalties:** the penalty for each method, and the similarity of an initial and a name

### Opening another database

Use **File > Open Database...** or **Browse...**, or pass `--db <path>` on the command line (such as `SearchVisualizer --db C:\Temp\people.db`). At startup, the app checks `--db`, then the environment variable `SOFTWX_EXAMPLE_DB`, and falls back to `people.db` beside it.

The database must have the same tables (made by `sqlite/schema.sql`); if the extra search views are missing, the search adds them as temporary views. You can rebuild `people.db` while Search Visualizer is open; press `F5` afterwards to reload it. With a large database, the first search or two after a restart can be slower.

## Person Builder

Makes a SQLite database of made-up people for Search Visualizer:

```text
PersonBuilder 100000
```

| Argument | Meaning |
|---|---|
| A number, or `--count <n>` | How many people to make: 1 to 1,000,000. The default is 10,000. |
| `--db <path>` | The file to create. The default is the file named by the environment variable `SOFTWX_EXAMPLE_DB`, or else `people.db` beside the app. |
| `--people-per-birthdate <n>` | The average number of people born on each date. The default is 100, or fewer when there are under 2,000 people. Many people share each date, so a search has to tell them apart, as it would in a large real database. |
| `--seed <n>` | A number that picks a different set of random people. The default is 42. The same settings and data files always give the same people. |
| `--force` | Replaces an existing file without asking |
| `-h`, `--help` | Shows the usage |

If the file already exists, Person Builder asks before replacing it, and refuses to replace a file it didn't make unless you use `--force`. In a copy of the repository, files under `database/examples` don't need `--force`, and Person Builder never writes to `database/sqlite` or `database/sqlserver`.

A database of 1,000,000 people is about 250 MB.

### The people it makes

- **Names:** about 95% of ordinary names use words from the North Carolina word counts, so common names are common here too. The rest are names from many cultures. Smaller numbers are full Hispanic and Arabic names, such as `María del Carmen García López` and `Sulaiman bin Rashid al Tikriti`. Names are written the way people enter them, with accents, apostrophes, hyphens, initials, and suffixes.
- **Second names:** about 4% of people have two names on record.
- **Near-duplicates:** about a quarter of the people are altered copies of someone else, so that searches have difficult cases to find. They have a spelling variant or nickname, an extra or missing word, a conflicting word, joined words, or swapped names. Three quarters of them have the same birthdate as the original, and the rest have a mistyped one. The table `PersonBuilderTruth` records these pairs, so that you can check how well a search does.

### The data it uses

Person Builder needs these files. In the download, they are beside it. When you build it from source, it finds the `Data` folder at the root of the repository.

| File | Used for |
|---|---|
| `Data/NCnamewordcounts.csv` | Given-name and family-name words and how common they are, based on [North Carolina voter registration data](https://www.ncsbe.gov/results-data/voter-registration-data) |
| `Data/WIKIDATAnames.csv` | Names from many cultures, based on Wikidata given-name and family-name items, available under CC0 |
| `Data/namegroups.csv` | The [name groups](https://github.com/softwx/SoftWx.Match#name-groups), which are all loaded into the database |
| `lowweightwords.sql` | The words with a low weight |
| `sqlite/schema.sql` | The tables to create. Person Builder creates the search views itself; the `sqlite/views.sql` included in the download is only a copy for reading. |

## Reusable code

These folders are in the [repository](https://github.com/softwx/SoftWx.Match/tree/master/database), not the download, and might be useful in developing your own system. The C# code needs the SoftWx.Match library and .NET 10.

Changes that would make you rebuild or alter an existing database, or that remove or rename the methods of `PersonNameDatabase`, are made only in a new major version of SoftWx.Match. Scores, settings, and the lists of name groups and low-weight words can change in any release. Updating either list in your database is optional. Adding new low-weight words is a breaking change only if you decide to load them. To add them to a database that already has names, see [Weights](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#weights).

| Folder | What it gives you | Also needs |
|---|---|---|
| `sqlite/`, `sqlserver/` | The tables for people, names, name words, and name groups. The SQL Server scripts also work with Azure SQL Database. See [Creating a database](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#creating-a-database). | |
| `NameDatabase/` | Adds, changes, and deletes names, and keeps everything worked out from them up to date: standardized names, words, weights, and how common each word is. Works with SQLite and SQL Server, using the database driver that you choose. | The tables, and `lowweightwords.sql` |
| `examples/PersonSearch/` | A complete search. It finds the likely people, scores them, and rates each one Solid, Possible, or No Match. You can also use its parts alone, for example to score one name against another, or to list the likely mistyped forms of a birthdate. Keep its project file, which puts the SQL scripts into the program. | `NameDatabase/`, and the `Microsoft.Data.Sqlite` package |

A search takes only a few lines:

```csharp
using SoftWx.Match.PersonSearch;
using SoftWx.Match.PersonSearch.Sqlite;

using var database = new SqliteSearchDatabase("people.db");
var query = new SearchQuery("Jon", "Smyth", new DateOnly(1980, 4, 12));
ScoredSearchResult result = PersonSearcher.Search(database, query, SearchParameters.CreateDefault());

foreach (ScoredCandidate match in result.Candidates) {
    Console.WriteLine($"{match.Tier} {match.CompositeScore:0.000} {match.DisplayName.GivenNames} {match.DisplayName.FamilyNames}");
}
```

[DESIGN.md](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#keeping-the-derived-data-up-to-date) shows how to add people and names with `NameDatabase`.

### Searching another kind of database

Only a SQLite search is provided. Everything that depends on SQLite is in the `Sqlite` folder of `PersonSearch`. To search another database, leave that folder out, and write a class that implements the seven methods of `ISearchDatabase`. The code that chooses and scores people stays the same, and `Microsoft.Data.Sqlite` is no longer needed.

The SQL scripts can't be used unchanged on another database. The two that find people by name, `block_by_name.sql` and `block_by_name_single.sql`, are written around how SQLite plans its queries, so allow time to rewrite and time them.
