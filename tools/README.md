# SoftWx.Match tools

Companion apps for the [SoftWx.Match](https://github.com/softwx/SoftWx.Match) library, for Windows and Linux. Download them ready to run, or build them from source.

## The apps

| App | What it does | In the download |
|---|---|---|
| [Simplified Name Grouper](#simplified-name-grouper) | Desktop app for editing and reviewing name groups, which link names that are spelling variants, nicknames, cultural equivalents, or abbreviations of each other | Yes |
| [Word Match Visualizer](#word-match-visualizer) | Desktop app that finds the name words that best match a word you type, shows the similarity that each of nine matching methods gives them, and lets you tune how far each method is trusted | Yes |
| [Name Transform](#name-transform-transform) (`transform`) | Command-line tool that shows a name normalized, standardized, and simplified by the library | Yes |
| [WordCountsBuilder](#wordcountsbuilder) | Command-line tool that counts the name words in a CSV file of person names | No, source only |

## Running the downloaded apps

There is nothing to install. The download holds the apps and the data they use. Each desktop app is a little slower the first time it starts, because it unpacks its graphics libraries.

### Windows

1. Download [SoftWx.Match.Tools-win-x64.zip](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.Tools-win-x64.zip).
2. Extract the whole zip. The apps need the files beside them, so don't run them from inside the zip.
3. Open the extracted folder that holds the apps and double-click one. Or open a terminal in that folder and type `.\` and the app's name:

   ```powershell
   .\SimplifiedNameGrouper
   .\WordMatchVisualizer
   .\transform
   ```

Because the downloaded apps aren't signed, Windows may show "Windows protected your PC". To run the app, choose **More info** and then **Run anyway**. If you're uncomfortable doing that, you can look over the source code in this repository and [build the apps](#building-and-running-from-source).

### Linux

1. Download [SoftWx.Match.Tools-linux-x64.tar.gz](https://github.com/softwx/SoftWx.Match/releases/latest/download/SoftWx.Match.Tools-linux-x64.tar.gz).
2. Unpack it and open its folder:

   ```bash
   tar -xzf SoftWx.Match.Tools-linux-x64.tar.gz
   cd SoftWx.Match.Tools-linux-x64
   ```
3. Type `./` and the app's name:

   ```bash
   ./SimplifiedNameGrouper
   ./WordMatchVisualizer
   ./transform
   ```

On a minimal Linux system, the desktop apps may first need these packages (the names are for Ubuntu 24.04):

```bash
sudo apt-get install --no-install-recommends libx11-6 libice6 libsm6 libfontconfig1 libicu74 fonts-dejavu-core
```

### Verifying a download

From v5.1.0 on, you can verify that GitHub Actions built the download from this repository's source by running `gh attestation verify <downloaded file> --repo softwx/SoftWx.Match` with the [GitHub CLI](https://cli.github.com/).

## Building and running from source

You need the .NET 10 SDK and a copy of this repository. Run these commands from the `tools` folder.

```bash
dotnet build SoftWx.Match.Tools.sln

dotnet run --project SimplifiedNameGrouper
dotnet run --project WordMatchVisualizer
dotnet run --project NameTransform
dotnet run --project WordCountsBuilder
```

If an app takes arguments, put them after `--`, such as `dotnet run --project NameTransform -- "John Smith"`.

To run the unit tests:

```bash
dotnet test NameTools.Core.Test/NameTools.Core.Test.csproj
```

### Publishing

Publishing makes each app a single file that runs without .NET installed. The files go in `publish/win-x64` or `publish/linux-x64` (ignored by Git), and run the same way as the downloaded apps.

```bash
dotnet publish SimplifiedNameGrouper -p:PublishProfile=win-x64
dotnet publish WordMatchVisualizer -p:PublishProfile=win-x64
dotnet publish NameTransform -p:PublishProfile=win-x64
```

For Linux, use `linux-x64` instead of `win-x64`. On Windows 11, you can try the Linux apps in WSL, which shows their windows on the Windows desktop:

```bash
wsl -d Ubuntu-24.04 -e "/mnt/<drive>/<path to repository>/tools/publish/linux-x64/SimplifiedNameGrouper"
```

No data is copied into the publish folder, because the apps find the repository's `Data` folder above it. To give the apps to someone else, put a `Data` folder beside them, in a place where they can save files. It needs `NCnamewordcounts.csv` and `namegroups.csv`; `USCENSUSnamewordcounts.csv` and `matchadjustments.csv` are optional. For Linux, keep the folder name exactly `Data`, and pack everything as a `.tar.gz` so that the apps stay executable.

### Projects

The tools have their own solution, and are not part of `SoftWx.Match.sln` or the NuGet package. They are built against the library's source in this repository; its path is set once, in `Directory.Build.props`.

| Folder | Contents |
|---|---|
| `SimplifiedNameGrouper/` | The Simplified Name Grouper's window |
| `WordMatchVisualizer/` | The Word Match Visualizer's window |
| `NameTransform/` | The `transform` command-line tool |
| `WordCountsBuilder/` | The WordCountsBuilder command-line tool |
| `NameTools.Core/` | Everything that isn't UI: word counts, groupings files, matching, settings, and the logic behind the windows |
| `NameTools.Core.Test/` | Unit tests for `NameTools.Core` (MSTest) |
| `NameTools.Avalonia/` | UI parts that both desktop apps use (Avalonia): message box, file dialogs, styles, and theme colors |

## Simplified Name Grouper

Edits a groupings file, `Data/namegroups.csv` by default. Each row of the file, called a mapping, links two `SimplifiedWord` keys that are spelling variants, nicknames, cultural equivalents, or abbreviations of each other.

To open a different groupings file, use **File > Open Groupings** or **Browse...**, or give its path as a command-line argument. **File > New Groupings** starts an empty one.

The panes can be resized. **View > Theme** switches between System, Light, and Dark (System follows the operating system's setting, and is light under WSL).

### Looking up names

Type a **Primary Name** and a **Name to Group**. For each one, the app shows:

- its simplified key
- its *bucket*: all the words with that key, most popular first, with their total, given-name, and family-name counts. The most popular word is in bold and is called the bucket's **canonical word**.
- the groups that the key is a member of

The primary list also shows each group that the key heads, with the words of that group. They are ordered by reason (Spelling, Nickname, Cultural, Abbreviation), then similarity, then population.

- Click a group's key or one of its words in the primary list to put it in Name to Group.
- Click a row in **Groups containing simple name** to fill in both names from it.
- If the Name to Group key is a member of one of the primary's groups, each other member shows, in blue italics, the similarity that the two have through the main key, such as `bil ↔ wilaim = 0.931  (0.95 × 0.98)`.

### Adding and editing mappings

The edit area on the right follows the two names. If they are already grouped, it edits that mapping (**Save** and **Delete**). Otherwise it adds a new one (**Add**).

- **Reason:** when you add a mapping, choosing a reason fills in its default similarity: Spelling 0.95, Nickname 0.90, Cultural 0.85, Abbreviation 0.85. When you edit one, the saved similarity is kept.
- **Similarity:** type it, or use the arrow buttons (hold to repeat) or the Up and Down keys to go to the next multiple of 0.05, from 0.05 to 1.00. From 0.92, that is up to 0.95 or down to 0.90. The mouse wheel changes it by 0.01, from 0.01 to 1.00.
- **Rules:** the two keys must differ, and the same mapping can't be added twice. Group each name straight to the key that heads its group. A key that heads one group can also be a member of another; the status bar warns about it but allows it.
- **Saving:** Add, Save, and Delete write to the groupings file right away, after copying the previous file to `<file>.bak`. Rows keep their order, and a new row goes after the last one with the same main key. If a save fails, the change is undone in the app.
- **Unsaved edits:** if you change the names, open or reload a file, or close the window before saving, the app asks whether to discard them.

A quick second click on the arrow buttons (within 0.3 s) or on Save or Reviewed (within 0.4 s) is ignored, so that a double-click doesn't change or review something twice.

### Reviewing mappings

Each mapping records the day a person last reviewed it. The edit area shows it as *Reviewed 2026-12-10* or *Not reviewed*.

- Adding or saving a mapping stamps it with today's date.
- If you haven't changed the mapping, the Save button reads **Reviewed** and only stamps the date. It is disabled if the mapping is already reviewed.
- `Ctrl+Enter` does the same as Save or Reviewed from anywhere in the window, even while you are typing a similarity.

**View > Review List** (`Ctrl+R`) shows the mappings on the left, sorted by their example words (`andrew → andy`). It is hidden until you first turn it on.

- **Unreviewed** (the default) lists what is left to review. **All** lists every mapping, with `✓` on the reviewed ones.
- Click a mapping, or move to it with the arrow keys, to edit it.
- After Save, Reviewed, or Delete, the app moves on to the next unreviewed mapping. If none is left, Delete clears the names.
- Right-click and choose **Mark Unreviewed** to clear the review date of the mapping being edited.
- The app remembers whether the list is shown, and which filter it uses.

### Choosing the primary name

The app suggests making the most popular spelling the primary, and can switch the primary for you:

- **Population note:** if a Spelling member of the group has a more popular canonical word than the primary, a yellow note under the primary's simple name says so, such as *steven has the highest population in the group: 975,409, vs 674,926 for stephen*. Click the note to put that name in Name to Group.
- **Warnings when adding:** the status bar warns if the name to group is more popular than the primary (*Consider making steven the primary*). If that name also heads a group, it says *Consider grouping stephen to steven instead*. It also tells you if the pair is already grouped the other way around.
- **⇄ Switch:** makes the name to group the primary. The button is beside Primary Name, and appears only when the two names are linked by a Spelling mapping.

Switch asks before it changes anything. If the new primary's canonical word isn't the most popular in the group, the question says so and shows both populations. Then:

- The mapping between the two is reversed. It keeps its similarity, reason, and note, its examples are swapped, and it is stamped as reviewed today.
- Every other mapping headed by the old primary, whatever its reason, moves to the new primary. It keeps its similarity, reason, note, and review date.
- Mappings where either name is a member of some other group don't change.
- Everything is saved at once, with a `.bak` copy of the previous file.

Switch is refused if the new primary already heads a mapping for a member of the group. Delete or regroup that mapping first.

### Ingesting new mappings

Mappings prepared outside the app, for example by a program or an AI agent, go in a file named `namegroups.new.csv` beside `namegroups.csv` (or `<name>.new.csv` for another groupings file). The Grouper ingests that file whenever it opens or reloads the groupings file, including at startup. You can also choose **File > Ingest New Mappings**, which is enabled when the file has rows.

- New mappings are added as unreviewed. Mappings that are already there, unchanged, are skipped.
- If a row would change an existing mapping, the app shows both versions and asks: **Replace**, which marks the mapping as unreviewed, or **Keep Existing**.
- Afterwards, the file is renamed to `namegroups.new.csv.bak`.
- If any row is invalid, nothing is ingested. A dialog lists every problem, so that you can fix the file.

### Proposing new mappings

Do not edit `Data/namegroups.csv`. Write proposed mappings to `Data/namegroups.new.csv` (create it if it does not exist, otherwise append to it). The Grouper ingests them into `namegroups.csv`, and a person reviews them there.

- Use the same CSV format as the groupings file: UTF-8, a header row, RFC 4180 quoting, and the columns `main,simplified,similarity,reason,main_example,example,note`. A `reviewed` column is ignored.
- `main` and `simplified` must be two different `Transform.SimplifiedWord` keys, and no two rows may have the same pair.
- `similarity` must be above 0 and at most 1, with at most two decimals. Start from the default for the reason (Spelling 0.95, Nickname 0.90, Cultural 0.85, Abbreviation 0.85) and go lower for weaker links. Use 1.00 only when the two keys should count as one name.
- Do not raise a similarity because a key is short (1 to 3 letters). The Word Match Visualizer lowers those links on purpose. Set the similarity for how alike the names are.
- `reason` must be Spelling, Nickname, Cultural, or Abbreviation.
- `main_example` and `example` should be common words that have those keys.
- To change an existing mapping, write its whole row with the changes. The person ingesting it is asked whether to replace the existing one.
- Mappings cannot be deleted this way. Delete them in the Grouper.
- One invalid row stops the whole file from being ingested until it is fixed.

## Word Match Visualizer

Shows which name words best match a word you type, and how each method reached its similarity.

Type a **Name Word**. It is normalized and standardized the same way as the words in the word counts file, and its simplified key and counts are shown. Each keystroke starts a new search of every word in that file.

If the word is in the word counts, it comes first, with a similarity of 1 and the method *Exact*. Penalties and checkboxes don't affect it. **Show up to** sets how many results are listed, including that one: 1 to 10,000, with a default of 100. The app remembers it. An invalid number is outlined in red, and the last valid one stays in use.

The Visualizer only reads the groupings file, and uses all of its links, reviewed or not, so you can see the effect of a candidate before approving it. To change the groupings, edit them in the Grouper, then press `F5` (**File > Reload**) in the Visualizer. The theme works as in the Grouper.

### How similarity is worked out

Each method gives a pair of words a **raw similarity** from 0 to 1. A **confidence penalty** is then subtracted from it, because some methods can be trusted more than others. The result is the **similarity** shown, never below 0. So a method can give at most 1 minus its penalty.

The highest similarity wins. If two methods tie, the one listed first in this table wins. If two words tie, the more popular word comes first.

| Method | Raw similarity | Default penalty |
|---|---|---|
| Simplified name | 1.0 when both words have the same `SimplifiedWord` key | 0.08 |
| Name group | The mapping's similarity when one key heads a group and the other is a member of it. When both are members of the same group, the product of their two similarities. Links are not followed any further. The list also shows the reason when a single one describes the link, such as *Group-Nickname*. | 0.09 |
| Bigram | `Similarity.BigramDice`: 2 × shared adjacent pairs / total pairs | 0.12 |
| Sorted bigram | `new BigramDice(sortPairs: true)`: like Bigram, but each pair's letters are sorted (so `th` matches `ht`), and the first letter counts as a pair of its own | 0.12 |
| Editex | `Similarity.Editex`: 1 − cost / (2 × longer length), counting a run of the same letter once in each length (`llamma` counts as 4). Swapping letters in the same sound group (such as `c k q`, `m n`, or `d t`) costs 1; other swaps cost 2. Inserting or deleting a letter costs 0 if it repeats the letter before it (so `allan` and `alan` get 1.0), 1 if it is in the same sound group as that letter or follows `h` or `w`, and 2 otherwise. | 0.15 |
| Damerau | `Similarity.DamerauOSA`: 1 − edits / longer length | 0.15 |
| Jaro-Winkler | `Similarity.JaroWinkler`: matching letters that are near each other, transpositions, and a boost for a shared prefix of up to 4 letters | 0.22 |
| Amphone | `Amphone.Match`: 1.0 when the codes are equal | 0.22 |
| Double Metaphone | `DoubleMetaphone.Match`: 1.0 when the primary codes are equal (strong), 0.9 when one word's primary code equals the other's alternate (normal), 0.8 when only the alternates are equal (minimal) | 0.25 |

### Short-key penalties

Short simplified keys often bring together names that don't belong together. Most 1-letter keys are initials or suffixes, and a 2-letter key such as `an` covers Ann, Anh, and Ahn. So the Simplified name and Name group methods get an extra penalty for short keys: 0.20 for 1 letter, 0.10 for 2 letters, and 0.05 for 3 letters by default.

- **Simplified name:** added once, for the shared key. Ann → An (key `an`) gets `1.0 − (0.08 + 0.10) = 0.82`.
- **Name group:** added for each short key that the link joins. Al → Ed through a 0.80 link (keys `al` and `ed`) gets `0.80 − (0.09 + 0.10 + 0.10) = 0.51`.

### Seeing how a word matched

Click a word in the list to see the raw similarity, penalty, and similarity of every method, such as `0.9000 − 0.15 = 0.7500`. The method that gave the word its similarity is in bold.

The panel also shows how each method got there: both simplified keys, the group link, the number of edits, the shared bigrams (`^` marks the first letter in sorted bigrams), the Jaro-Winkler parts, the Editex cost, and both words' Amphone and Double Metaphone codes.

Methods that you have unchecked are still shown, dimmed and marked *(not in list)*. The panel stays while the typed word is the same, even if a new penalty drops the word from the list.

### Changing the penalties

Type a new value (0 to 1) under **Confidence Penalties**, and the list and the panel update at once. The short-key penalties (**1 letter**, **2 letters**, and **3 letters**) are below the methods. A changed value is marked *changed*, and an invalid one is outlined in red.

- **Save** writes the penalties file, after copying the previous one to `<file>.bak`. If that file couldn't be loaded, it asks before replacing it.
- **Revert** goes back to the saved values.
- **Defaults** fills in the built-in defaults, which aren't saved until you choose Save.
- To leave a method out of the list, uncheck it. It keeps its penalty. The app remembers which methods are checked, but not in the penalties file. A penalty of 1 also stops a method from matching.
- If you have unsaved penalties, the app asks before you reload, open another penalties file, or close the window.

### Phonetic code lengths

Longer codes tell more words apart, and shorter codes match more variants. Both lengths can be 1 to 16. They take effect at once, and the app remembers them, but not in the penalties file.

- **DM Code length** (default 6) is for Double Metaphone. Its original length is 4, at which `christopher` shares the code `KRST` with about 500 words. At 6 it shares its code with about 40. Short words aren't affected.
- **Amphone length** (default 5) is for Amphone. A length of 4 matches a few more variants, such as `delores` and `dolores`, but also unrelated names, such as `christopher` and `christine`. Above 6, almost nothing changes.

## Name Transform (`transform`)

Shows each name as given, normalized (`NormalizeString`), and standardized (`StandardizeName`), and then the `SimplifiedWord` key of each word. The word counts files are built the same way.

These examples leave out the `.\` or `./` in front of the name:

```text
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

| Argument | Meaning |
|---|---|
| `"full name"` | A full name |
| `-g`, `--given` | Given names |
| `-f`, `--family` | Family names |
| `-h`, `--help` | Shows the usage |

- Put quotes around a name that has spaces. You can give any number of names, and mix all three kinds.
- `-g` and `-f` only label the output. All names are standardized the same way.
- With no arguments, `transform` reads one name per line, from the keyboard or a pipe. Type `exit` or `quit` to stop. A line that has options or quotes is read like a command line.

## WordCountsBuilder

Makes a word counts file, like the ones both desktop apps use, from a CSV file of person names. It isn't in the download, so you run it [from source](#building-and-running-from-source).

### Building a word counts file

From the `tools` folder:

```bash
dotnet run --project WordCountsBuilder -c Release -- <names.csv> <wordcounts.csv> [--min-total N]
```

| Argument | Meaning |
|---|---|
| `<names.csv>` | The names to count, one person per row. The header row must have `givenNames` and `familyNames` columns; other columns are ignored. |
| `<wordcounts.csv>` | The file to create or overwrite |
| `--min-total N` | Leaves out words whose given-name and family-name counts add up to less than `N` |

Each name is normalized with `Transform.NormalizeString`, standardized with `Transform.StandardizeName`, and split into words at the spaces. A word counts once per person in each column. The "no middle name" placeholders `NMN` and `NMI` are skipped, but suffixes such as `JR` and `III` are kept.

The output has the columns `word,given,family`, with the most popular words first, and words with equal counts in order of the word. It is UTF-8 without a BOM, with LF line endings.

`Data/NCnamewordcounts.csv` is based on this command's output, with no minimum, for 8,946,803 North Carolina voters.

### Finding gaps in your own data

The name groups most worth adding are those for the names your data contains most often. Once you have built a word counts file from your names (which lists the most common words first):

1. Open it in both desktop apps with **File > Open Word Counts**.
2. Working down from the top, type each word in the Word Match Visualizer. Look for variants and nicknames you know that are missing or have a low similarity, or that match only by a method such as Damerau rather than by simplified name or name group.
3. Add the missing links in the Simplified Name Grouper, then press `F5` (**File > Reload**) in the Visualizer to see the effect.

Pairs of records you already know are the same person are another good source: look for name words that differ between the two and aren't linked yet.

## Data files and settings

Both desktop apps use the same `Data` folder. In the download, it is beside the apps. In the repository, it is at the root, beside `tools`. The apps use the files where they are, so the Grouper saves its changes to the `namegroups.csv` in that folder.

| File | Contents |
|---|---|
| `NCnamewordcounts.csv` | The default word counts: `word,given,family`. The apps only read it. They work out each word's simplified key when they load it, so the keys always match the library's current rules. |
| `USCENSUSnamewordcounts.csv` | Another set of word counts in the same format. Open it with **File > Open Word Counts**. |
| `namegroups.csv` | The name groups. See [Groupings file format](#groupings-file-format). |
| `matchadjustments.csv` | The Visualizer's confidence penalties: `method,penalty`. It comes with the default penalties. If it is missing, the built-in defaults are used, and the first Save creates it. See [Penalties file format](#penalties-file-format). |
| `WIKIDATAnames.csv` | Used only by the [database example](https://github.com/softwx/SoftWx.Match/blob/master/database/README.md), and not in the tools download |

### Choosing other files

- **In the apps:** open another file from the File menu, and the app remembers it. To go back to following the default, open the default file again, or choose **File > Use Default Word Counts**.
- **For both apps at once:** edit `NameTools.defaults.json`, which names the default word counts, groupings, and penalties files. It is beside the apps in the download, and in `tools` in the repository. The apps read it at startup and on **File > Reload** (`F5`). Paths can be absolute, or relative to the folder it is in. The file can have `//` comments and trailing commas.

If `NameTools.defaults.json` is missing, can't be read, or leaves out a path, the apps use the file with the standard name in the nearest `Data` folder, looking in their own folder and then upward. If they can't find a file, they still start, and the status bar says what is missing. If a word counts file can't be loaded, a dialog says why, and the counts already in use stay.

Your choices are saved per user, in a separate file for each app (`SimplifiedNameGrouper` or `WordMatchVisualizer`):

- Windows: `%LOCALAPPDATA%\SoftWx\<App>\settings.json`
- Linux: `~/.local/share/SoftWx/<App>/settings.json`

### Groupings file format

The columns are `main,simplified,similarity,reason,main_example,example,note,reviewed`, found by name. `reviewed` is a date such as `2026-12-10`, or empty if the mapping hasn't been reviewed.

- The file is saved as UTF-8 without a BOM, with CRLF line endings and RFC 4180 quoting. A BOM or LF line endings are also accepted.
- A file with an invalid row isn't opened. A dialog lists each problem with its line number and text, and the file that was open stays open.
- Older files are read too. A missing `reviewed` column means that nothing has been reviewed, and a column named `strength` is read as `similarity`. The next save updates both.
- Any other column is ignored, and is dropped by the next save.
- The library's unit tests also read `Data/namegroups.csv`, so keep its header row and columns.
- To open the file in Excel, use **Data > From Text/CSV** and choose UTF-8. Otherwise accented letters may be garbled.

### Penalties file format

The columns are `method,penalty`. The rows `ShortKey1`, `ShortKey2`, and `ShortKey3` hold the short-key penalties. A missing row gets its default.

An older file with an `adjustment` column holds multipliers. Each is read as a penalty of 1 minus the multiplier, the status bar says so, and the next Save writes penalties.

### Data sources

The two word counts files hold only totals for each word, not anyone's full name or record.

- `NCnamewordcounts.csv`: based on the North Carolina State Board of Elections' publicly available [voter registration data](https://www.ncsbe.gov/results-data/voter-registration-data).
- `USCENSUSnamewordcounts.csv`: based on the US Census Bureau's [first and last names from the 2020 Census](https://www.census.gov/topics/population/genealogy/data/2020_names.html). The Census Bureau removes the spaces from surnames before publishing them, so this file has joined surnames such as `delacruz` and `vandyke`.
- `WIKIDATAnames.csv`: based on Wikidata given-name and family-name items, available under CC0.

## Reusable code

Two folders in `NameTools.Core` could be useful in your own app. They have no UI. Copy the whole folder, and add a reference to the SoftWx.Match library.

| Folder | What it gives you | Also needs |
|---|---|---|
| `Data/` | Reads, edits, and writes groupings files such as `namegroups.csv`. Loads word counts files, and finds the words that share a simplified key, most popular first. Builds word counts from your own names. Reads and writes other CSV files. | |
| `Matching/` | Finds the words that best match a word, using all nine methods and their penalties, and explains each similarity. Finds how two simplified keys are linked by name groups. | `Data/` |

If your system stores name groups in a database rather than a CSV file, the Simplified Name Grouper source is also a good starting point for building an editor backed by your database.

The code has the same MIT license as the library, so keep the header in each file and include a copy of the [license](https://github.com/softwx/SoftWx.Match/blob/master/LICENSE).

### Using a different UI

The logic behind each window is in the `ViewModels/` folder of `NameTools.Core`, separate from the UI. The main classes are `GrouperViewModel` and `VisualizerViewModel`. They offer their data through `INotifyPropertyChanged`, `ICommand`, and simple list lines (`ListLine`), and show dialogs through the `IDialogService` interface.

So a WinForms version, for example, would need only forms bound to those properties and commands, lists that draw a `ListLine`, and its own `IDialogService`. The unit tests run the same view models with a fake `IDialogService`.
