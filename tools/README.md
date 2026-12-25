# SoftWx.Match tools

Companion apps for the [SoftWx.Match](https://github.com/softwx/SoftWx.Match) library: two desktop apps
(Avalonia UI) and the `transform` command-line tool. They run on Windows and Linux (.NET 10). All code is in the `SoftWx.Match` namespace.

| Folder | What it is |
|---|---|
| `../Data/` | The repository's `Data` folder, beside `tools/`: the one copy of the data both apps use, found from any build folder below it. The library's tests also read `namegroups.csv`, so keep its header row and column layout: `NCnamewordcounts.csv` (read only; word counts based on North Carolina voter names, the default for both apps), `namegroups.csv` (the groupings copy the apps work on) and `matchadjustments.csv` (the Visualizer's confidence penalties). Also `USCENSUSnamewordcounts.csv`, word counts based on US Census names, which the apps open with **File > Open Word Counts**, and `WIKIDATAnames.csv`, which only the [database example](../database/README.md) uses |
| `NameTools.defaults.json` | The default data files both apps open; edit it to change them without rebuilding |
| `NameTools.Core/` | Shared code with no UI: word counts, groupings files, matching, settings, and the apps' view models |
| `NameTools.Core.Test/` | MSTest unit tests for the core |
| `NameTools.Avalonia/` | Avalonia pieces both apps use: message box, file dialogs, converters, styles and theme colors |
| `SimplifiedNameGrouper/` | The Name Grouper app (Avalonia views only) |
| `WordMatchVisualizer/` | The Word Match Visualizer app (Avalonia views only) |
| `NameTransform/` | The `transform` command-line tool: shows what the Transform functions make of a name |
| `WordCountsBuilder/` | Command-line tool that builds a word counts file from a CSV of person names |

The library is referenced by project (`../SoftWx.Match/SoftWx.Match.csproj`), so the tools always build
against the library's current source. Its path is set once, as `SoftWxMatchProject` in `Directory.Build.props`.

## Build, test and run

From the `tools` folder:

```
dotnet build SoftWx.Match.Tools.sln
dotnet test NameTools.Core.Test/NameTools.Core.Test.csproj
dotnet run --project SimplifiedNameGrouper
dotnet run --project WordMatchVisualizer
dotnet run --project NameTransform -- "María Portillo-Gómez"
```

For the Grouper, an optional argument names a groupings file to open instead of the remembered one.

### Building a word counts file

```
dotnet run --project WordCountsBuilder -c Release -- <names.csv> <wordcounts.csv> [--min-total N]
```

The names file needs a header row with `givenNames` and `familyNames` columns (found by name; other
columns are ignored), one row per person. Each name is normalized with `Transform.NormalizeString`,
standardized with `Transform.StandardizeName`, then split on spaces. A word counts once per person per field. The
"no middle name" placeholders NMN and NMI are skipped; suffixes such as JR and III are kept.
`--min-total N` leaves out words whose given plus family count is below N. The output matches
`USCENSUSnamewordcounts.csv`: `word,given,family`, UTF-8 without a BOM, LF line endings, most popular first
and then by word.

`../Data/NCnamewordcounts.csv` is based on the output of this command, with no minimum, for
`NCgivenFamily.csv` (8,946,803 North Carolina voters, about 13 s):

```
dotnet run --project WordCountsBuilder -c Release -- <path to>/NCgivenFamily.csv ../Data/NCnamewordcounts.csv
```

### Data sources

Both word counts files hold only totals for each separate word, not anyone's full name or record.

- `NCnamewordcounts.csv`: based on the names in the North Carolina State Board of Elections'
  [voter registration data](https://www.ncsbe.gov/results-data/voter-registration-data), which it
  makes publicly available.
- `USCENSUSnamewordcounts.csv`: based on the US Census Bureau's
  [first and last names from the 2020 Census](https://www.census.gov/topics/population/genealogy/data/2020_names.html).
  Note that the Census surname source strips spaces before publication, so this file retains
  source-joined surnames such as `delacruz` and `vandyke`.
- `WIKIDATAnames.csv` (`name,field`): based on Wikidata given-name and family-name items, available under CC0.

### Publishing (Windows and Linux)

Each publish profile makes one self-contained file that needs no .NET install:

```
dotnet publish SimplifiedNameGrouper -p:PublishProfile=win-x64     # publish/win-x64/SimplifiedNameGrouper.exe
dotnet publish SimplifiedNameGrouper -p:PublishProfile=linux-x64   # publish/linux-x64/SimplifiedNameGrouper
dotnet publish WordMatchVisualizer -p:PublishProfile=win-x64       # publish/win-x64/WordMatchVisualizer.exe
dotnet publish WordMatchVisualizer -p:PublishProfile=linux-x64     # publish/linux-x64/WordMatchVisualizer
dotnet publish NameTransform -p:PublishProfile=win-x64             # publish/win-x64/transform.exe
dotnet publish NameTransform -p:PublishProfile=linux-x64           # publish/linux-x64/transform
```

The apps publish to the same folder. No data is copied into it: like a debug build, a published app
finds the `Data` folder above it (see **Files** below). `transform` reads no data; it is trimmed to
keep its file small.

Each GitHub Release already does this for you: `SoftWx.Match.Tools-win-x64.zip` and `SoftWx.Match.Tools-linux-x64.tar.gz` hold the three apps, the `Data` folder and a `NameTools.defaults.json` (built by the `tools` job in `.github/workflows/release.yml`). There `Data` is beside the apps, so
where this page says `../Data/`, look for `Data/` in the folder you extracted.

To give the apps to someone yourself, put the published app files and a `Data` folder side by side in one
folder they can write to (the Grouper saves `namegroups.csv` there). The `Data` folder holds
`NCnamewordcounts.csv` and `namegroups.csv`, and optionally `USCENSUSnamewordcounts.csv` and
`matchadjustments.csv` (created on the first Save; defaults until then). No `NameTools.defaults.json`
is needed: each app finds `Data` in its own folder. On Linux the folder must be named exactly `Data`,
and a zip made on Windows loses the executable permission, so use a `.tar.gz` or run `chmod +x`.

The graphics libraries are inside the file and are unpacked on first run (to `%TEMP%\.net` on
Windows, `~/.net` on Linux), so the first start is a little slower. A copy run somewhere with no `Data` folder above it still
starts: the status bar says what it could not find, and **File > Open Word Counts** and **Browse...**
(or **File > Open Groupings**) open the files.

On Windows 11 the Linux build runs in WSL, where WSLg shows its window on the Windows desktop:

```
wsl -d Ubuntu-24.04 -e "/mnt/<drive>/<path to repository>/tools/publish/linux-x64/SimplifiedNameGrouper"
```

A minimal Linux needs only `libx11-6 libice6 libsm6 libfontconfig1 libicu74 fonts-dejavu-core`
(`apt-get install --no-install-recommends ...`). The app bundles its own UI font (Inter).

## Simplified Name Grouper

Edits a groupings file, which links `SimplifiedWord` keys: nicknames, spelling variants, names from
other languages, and abbreviations. Its panes are resizable, and the **View > Theme** menu picks
System, Light or Dark (System follows the operating system's setting, and is light under WSL, which
has none). In both apps, the light theme has a light grey window with white lists and menus, and the dark
theme's menus are lighter than its lists, with a visible border. **Browse...** next to the
groupings path opens another groupings file, like **File > Open Groupings**.

- Type a **Primary Name** and a **Name to Group**. Each shows its simplified key and its bucket's
  words by popularity (total, given and family counts), and the groups the key is in. The primary
  list also shows each group the key heads, with that group's words, ordered by reason (Spelling,
  Nickname, Cultural, Abbreviation), then similarity, then the group's population.
- If the Name to Group key is a member of one of those groups, each other member shows, in blue
  italics, the similarity the two have through the main key: for example
  `bil ↔ wilaim = 0.931  (0.95 × 0.98)`.
- The edit area on the right follows the two names. If their keys are already grouped, it edits
  that row (**Save** and **Delete**). Otherwise it adds a new row (**Add**). Choosing a reason when
  adding fills in its default similarity: Spelling 0.95, Nickname 0.90, Cultural 0.85, Abbreviation
  0.85. Editing keeps the saved similarity. Type a similarity, or use the up/down arrows just to its
  right or the Up/Down keys to go to the next multiple of 0.05 (from 0.92, up to 0.95 or down to
  0.90), from 0.05 to 1.00. The arrows hold to repeat; a second press within 0.3 s, as in a double
  click, is ignored. The mouse wheel over it changes it by 0.01, from 0.01 to 1.00.
- **Reviewing**: each mapping records the day a person last reviewed it. Saving or adding a mapping
  in the Grouper counts as reviewing it, and stamps today's date. The edit area shows *Reviewed
  2026-12-10* or *Not reviewed*. When the row is unchanged, its Save button reads **Reviewed** and
  just stamps the date (greyed out if the row is already reviewed). Ctrl+Enter does the same from
  anywhere in the window, even while typing a similarity. A second Save or Reviewed within 0.4 s of the last is ignored, so a double click doesn't also review the next mapping.
- **View > Review List** (Ctrl+R; hidden until you first turn it on) shows a list of the mappings on the left, sorted by their example
  words (such as *andrew → andy*), with the keys, reason, similarity and any review date under each.
  **Unreviewed** (the default) lists only mappings not yet reviewed, so the list is what is left to
  do; **All** lists every mapping, with ✓ on reviewed ones. Click a mapping (or move with the arrow
  keys) to edit it. With the list shown, Save, Reviewed or Delete moves straight on to the next
  unreviewed mapping (Delete clears the names if none is left). Right-click > **Mark Unreviewed** clears the date of the mapping being edited. Whether the
  list is shown, and which filter, are remembered.
- Click a group's key in the primary list to edit that grouping: its example word goes in Name to
  Group. Click one of the group's words to do the same with that word. Click a row in a
  **Groups containing simple name** list to fill in both names from it.
- **Population note**: when a Spelling member of the primary's group has a more popular canonical
  word (the bold, most popular word of its bucket) than the primary's, a yellow note under the
  primary's simple name names the most popular one, such as *steven has the highest population in
  the group: 975,409, vs 674,926 for stephen.* Click it to put that name in Name to Group.
  When adding a Spelling grouping, the status bar warns before you add if the name to group is more
  popular than the primary (*Consider making steven the primary*). If the name to group also heads a
  group, the two warnings become one (*Consider grouping stephen to steven instead*). If the pair is
  already grouped the other way round, the warning says that instead of suggesting it. Other warnings,
  such as the primary already being a member of another group, still show on their own lines.
- **⇄ Switch** (beside Primary Name, shown only when the two names are grouped by a Spelling row)
  makes the name to group the primary. Their row is reversed (similarity, reason and note kept, the
  examples swapped, stamped reviewed today), and every other row of the group, of any reason, moves
  to the new primary with its similarity, reason, note and review date. Rows where either name is a
  member of some other group are not changed. It asks first, and when the new primary's canonical
  word is not the group's most popular, the question says so and gives both populations. It is
  refused if the new primary already heads a row for a member of the group: delete or regroup that
  mapping first. The whole switch is saved at once, with a `.bak`.
- Changing the names, opening or reloading a file, or closing the window while a row has unsaved
  changes first asks whether to discard them. Cancel keeps the names and the changes.
- Rules: `main` + `simplified` is unique and the two must differ. Group only to the canonical key.
  A key that heads one group may be a member of another: the app warns but allows it.
- **New mappings** prepared outside the app go in a separate file beside the groupings file:
  `namegroups.new.csv` for `namegroups.csv` (see *Proposing new mappings* below). The Grouper
  ingests it whenever it opens the groupings file (at startup, on **File > Reload** and on
  **File > Open Groupings**), and on **File > Ingest New Mappings** (enabled when the file has rows).
  Ingesting adds the new mappings unreviewed, skips any already present unchanged, and for a row that
  would change an existing mapping shows both versions and asks: **Replace** (the mapping then needs
  review) or **Keep Existing**. The file is then renamed to `namegroups.new.csv.bak`. A new-mappings
  file with an invalid row is not ingested at all: a dialog lists the problems, as when opening a
  groupings file, and the file stays for fixing.
- Every change is saved at once. The previous file is first copied to `<file>.bak`. Row order is
  kept, and a new row goes after the last row with the same `main`. If a save fails, the change is
  undone in the app.

### Files

- **Default files**: `NameTools.defaults.json` in this folder names the word counts, groupings and
  adjustments files both apps open unless you have chosen others. It is plain text (JSON with `//`
  comments), read at startup and on **File > Reload**, so it can be edited without rebuilding. Paths
  are relative to that file's folder, or absolute. The apps find it in their own folder or the
  nearest folder above it. A path left out or empty, or a missing or unreadable file (reported in
  the status bar), falls back to the file of the standard name in the nearest `Data` folder.
- **Your choices**: a file you open with **File > Open...** is remembered (in the settings below)
  and used instead of the default. Opening the default file itself, or **File > Use Default Word
  Counts**, goes back to following the defaults file.
- **Groupings**: by default `../Data/namegroups.csv`. **File > Open Groupings** opens
  any other file, and **File > New Groupings** creates an empty one. Format: UTF-8 without a BOM (one is read too), CRLF (LF is read too, as git may check the file out with LF), header row, RFC 4180 quoting; columns
  `main,simplified,similarity,reason,main_example,example,note,reviewed`, found by name. `reviewed` is
  the review date as `yyyy-MM-dd` (such as `2026-12-10`), or empty if not reviewed; files without
  the column are read as unreviewed, and the column is added on the next save. Files whose `similarity` column has its old name, `strength`,
  are read too, and the next save renames it. Other columns (such
  as the old `bucket_people` and `bucket_words`) are ignored and left out when saving. In Excel, open
  the file with **Data > From Text/CSV** and choose UTF-8, or accented letters may be garbled.
- A file with invalid rows is not opened. A dialog lists each problem with the row's line number and
  raw text, and the previously open file stays open.
- **Word counts**: by default `../Data/NCnamewordcounts.csv`. **File > Open Word Counts** chooses
  another. If it cannot be loaded, a dialog says why and the word counts already in use stay. If none is found at startup, the status bar says so and the app works without counts. Keys are computed with `Transform.SimplifiedWord` at
  startup, so they always match the library's current rules.
- **Settings**: `%LOCALAPPDATA%\SoftWx\SimplifiedNameGrouper\settings.json` on Windows,
  `~/.local/share/SoftWx/SimplifiedNameGrouper/settings.json` on Linux.

### Proposing new mappings

Do not edit `Data/namegroups.csv` (in the repository's root `Data` folder, beside `tools/`). Write proposed mappings to
`Data/namegroups.new.csv` (create it
if it does not exist, otherwise append to it); the Grouper adds them to `namegroups.csv` and a
person reviews them there.

- Same format as the groupings file: UTF-8, a header row, RFC 4180 quoting, columns
  `main,simplified,similarity,reason,main_example,example,note` (a `reviewed` column is ignored).
- `main` and `simplified` are `Transform.SimplifiedWord` keys and must differ; `similarity` is above 0
  and up to 1 with at most two decimals; `reason` is Spelling, Nickname, Cultural or Abbreviation;
  `main_example` and `example` are common words with those keys. No two rows for the same keys.
- Start from the default similarity for the reason: Spelling 0.95, Nickname 0.90, Cultural 0.85,
  Abbreviation 0.85 (the Grouper's defaults). Go lower for a weaker link. Use 1.00 only when the two
  keys should count as one name; never go above 1.00.
- Don't raise a similarity because a key is short (1 to 3 letters): the Visualizer's short-key penalties
  lower those links on purpose. Set the similarity for how alike the names are.
- To change an existing mapping, write its whole row, changed, to the new-mappings file. The person
  ingesting is asked whether to replace the existing mapping.
- Mappings cannot be deleted this way; a person deletes them in the Grouper.
- If one row is invalid, nothing in the file is ingested until it is fixed.

## Word Match Visualizer

Shows which name words best match a typed word, and why. Type a **Name Word**: it is normalized the
way the word counts file was, and its simplified key and counts are shown. The list fills with the
best-matching words, each with its similarity, the method that gave
it (for a name group, its reason too, such as *Group-Nickname*, when one reason describes the link), its simplified key and its popularity. If the typed word is in the word counts, it comes first, with a
similarity of 1 and the method *Exact*; penalties and checkboxes don't affect it. **Show up to** under the list sets how many, including that one: pick a
number or type any from 1 to 10,000 (default 100, remembered between sessions; an invalid entry is
outlined in red and the last valid number stays in use). The search runs on every keystroke over
every word in the counts file (about 0.3 s for the ~195,000 words of the Census file in a debug build); a new keystroke
cancels the search in progress.

Every word is compared by each method, and that method's **confidence penalty** is subtracted from its
**raw similarity** (0 to 1), which gives the **similarity** shown; a result below 0 counts as 0. Only the raw
similarity is what the library returns or the groupings file holds. A penalty takes the same amount off every one, so
a method can give at most 1 − its penalty, and its similarities keep the same spacing. The highest similarity
wins; a tie between methods goes to the one listed first below, and a tie between words goes to the
more popular word. The list, the detail panel and the penalties editor all use this order.

The penalties below are the built-in defaults, which the **Defaults** button restores. The
`matchadjustments.csv` that comes with the apps has the same values until you save your own.

| Method | Raw similarity | Default penalty |
|---|---|---|
| Simplified name | 1.0 when both words have the same simplified key | 0.04 |
| Name group | From the groupings file (not chained further): one key heads a group and the other is a member: the member's similarity. Both keys are members of the same group: the product of their similarities. | 0.05 |
| Bigram | `Similarity.BigramDice`: 2 × shared adjacent pairs / total pairs | 0.12 |
| Sorted bigram | `new BigramDice(sortPairs: true)`: as Bigram, but each pair's letters are sorted (so `th` matches `ht`) and the first letter counts as a pair of its own | 0.12 |
| Editex | `Similarity.Editex` (Zobel & Dart): 1 − cost / (2 × longer length), counting a run of the same letter once in each length (`llamma` counts as 4). Swapping letters in the same sound group (such as `c k q`, `m n`, `d t`) costs 1, other swaps cost 2. Inserting or deleting a letter costs 0 if it repeats the letter before it (so `allan` and `alan` get 1.0), 1 if it is in the same sound group as that letter or follows h or w, and 2 otherwise | 0.15 |
| Damerau | `Similarity.DamerauOSA`: 1 − edits / longer length | 0.15 |
| Jaro-Winkler | `Similarity.JaroWinkler`: matching letters within a window, transpositions, and a boost for a common prefix of up to 4 letters | 0.22 |
| Amphone | `Amphone.Match` on codes of up to 5 characters (see **Amphone length** below): 1.0 if the codes are equal | 0.22 |
| Double Metaphone | `DoubleMetaphone.Match` on codes of up to 6 characters: 1.0 if the primary codes are equal (strong), 0.9 if one word's primary equals the other's alternate (normal), 0.8 if only the alternates are equal (minimal) | 0.25 |

**Short-key penalties.** Buckets with short simplified keys hold together less well: nearly every
1-letter key is an initial, a suffix (I, II, III) or junk, and 2-letter buckets often hold names that
don't belong together (`an`: Ann, Anh, Ahn). So a key of 1, 2 or 3 letters adds a penalty (defaults
0.20, 0.10 and 0.05; none from 4 letters up):

- Simplified name: added once, for the shared key. Ann → An (key `an`) gets 1.0 − (0.04 + 0.10) = 0.86.
- Name group: added for each short key the link joins, since a poor fit in a short key's bucket is
  just as likely a poor fit for whatever that key is linked to. Al → Ed through a 0.80 link (keys `al`
  and `ed`) gets 0.80 − (0.05 + 0.10 + 0.10) = 0.55.

- Click a word to see every method's raw similarity, penalty and similarity (such as `0.9000 − 0.15 = 0.7500`) and how it was reached: both simplified keys,
  the group link (such as `wilaim ↔ bil = 0.931 (0.98 × 0.95), both in wiliam`), the edit count, the
  shared bigrams (for sorted bigrams, `^` marks the first letter), the Jaro-Winkler matches, transpositions and prefix boost, the Editex cost, and both words' Amphone and Double Metaphone codes. The bold method is the one
  that gave the similarity. An unchecked method is still shown here, dimmed and marked *(not in list)*,
  so you can see what it would have given. The detail stays while the typed word is unchanged, even if new penalties
  drop the word from the list.
- **Confidence Penalties** (0 to 1) take effect as you type them; the list and detail update at once.
  The checkbox before each method's name includes it in the match list (all are checked at first).
  Unchecking a method leaves it out of the list but keeps its penalty, and dims its name and penalty
  (still editable); checking it again brings it back with the same penalty. Which methods are checked is
  remembered between sessions, like the code lengths, and is not part of the penalties file, so it
  doesn't affect Save or Revert. A penalty of 1 also stops a method matching. Jaro-Winkler has a row to itself,
  just above Amphone. The short-key penalties (**1 letter**, **2 letters** and
  **3 letters**) share one row below the methods, under *Simple Name short word penalties*, with no checkbox; the detail panel shows how they add up,
  such as `Penalty 0.04 + 0.10 for the 2-letter key an = 0.14.` A changed value is marked *changed*, and an invalid one is outlined in
  red. **Save** copies the previous penalties file to `<file>.bak` first and writes the current values,
  **Revert** puts back the saved values, and **Defaults** puts in the defaults (not saved until Save).
  If a penalties file failed to load, its path stays shown and **Save** asks before replacing it.
  Reloading, opening another penalties file or closing with unsaved changes asks first.
- **DM Code length** (beside the Double Metaphone penalty) sets the Double Metaphone code length: pick or type 1 to 16 (default 6).
  It takes effect at once and is remembered between sessions, not saved in the penalties file.
  Philips' original length is 4; longer codes tell long words apart (at 4, christopher shares KRST
  with ~500 words; at 6, with ~40) but change nothing for short words, whose codes are shorter anyway.
  Every word's codes are worked out when the word counts load and when the length changes (well under
  a second, even for the NC file), so a search only compares codes.
- **Amphone length** (beside the Amphone penalty) does the same for Amphone codes: pick or type 1 to 16 (default 5).
  4 matches a few more variants (delores and dolores), but also many more unrelated names (christopher
  and christine); above 6 almost nothing changes.
- The groupings file is read only here; edit it with the Grouper, then **File > Reload** (F5).
- **Files**: the groupings, word counts and theme work as in the Grouper. The penalties file is
  by default `../Data/matchadjustments.csv` (set in `NameTools.defaults.json`), with columns `method,penalty`
  (the short-key penalties are the rows `ShortKey1`, `ShortKey2` and `ShortKey3`; a missing row gets its default);
  **File > Open Penalties** chooses another. An older file with an `adjustment` column holds multipliers:
  it is read as penalties of 1 − the multiplier, the status bar says so, and **Save** writes it as penalties. Settings are in `SoftWx/WordMatchVisualizer/settings.json`
  in the same folder as the Grouper's.

## Name Transform (`transform`)

Shows each name as given, normalized (`NormalizeString`), standardized (`StandardizeName`) and as the
`SimplifiedWord` key of each word, the same way the word counts files were built.

```
transform "María Portillo-Gómez"          transform -g"María" -f"De La Cruz"
full name=María Portillo-Gómez            given=María
normalized=maria portillo gomez           normalized=maria
standardized=maria portillo gomez         standardized=maria
simplifiedWords=maria, portilo, gomes     simplifiedWords=maria
                                          family=De La Cruz
                                          normalized=de la cruz
                                          standardized=dela cruz
                                          simplifiedWords=dela, krus
```

- Each argument is one name, shown separately in order; any number of full names and `-g` (given) or
  `-f` (family) names can be mixed. Quote names with spaces.
- `-g` and `-f` only label the output; all names are standardized the same way.
- With no arguments it reads one name per line from the keyboard or a pipe (`exit` stops); a line
  with options or quotes is read like a command line.

The logic is in `NameTools.Core` (`NameTransform`, `TransformCommand`).

## Separation of logic and UI

Each window's behavior is in a view model in `NameTools.Core` (`GrouperViewModel`,
`VisualizerViewModel`) that uses no UI types. What both windows share (the title, status message, theme,
settings and word counts) is in their base class, `ToolViewModel`. The matching itself (`WordMatcher`,
`MatchExplainer`, `NameGroupIndex`, `MatchAdjustments`) is plain code with no view model either, as are the
Grouper's list lines (`GroupingLines`), warnings (`GroupingAdvisor`) and ingesting (`NewMappingsIngester`).
Each view model exposes properties (`INotifyPropertyChanged`),
`ICommand`s, and UI-neutral list lines (`ListLine`, with a `TextEmphasis` for the bold or italic part).
Dialogs go through `IDialogService`.

A WinForms version would need only forms that bind to the same properties and commands (WinForms
buttons and menu items have a `Command` property on .NET 7+), owner-drawn lists for `ListLine`, and a
WinForms `IDialogService`. The unit tests drive the view models with a fake `IDialogService`.
