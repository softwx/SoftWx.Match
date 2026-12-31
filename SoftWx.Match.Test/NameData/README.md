# Name regression sample

Input and expected-result files for `NameRegressionTest`, which runs the Transform name pipeline over real names and compares the results with the recorded results.

The pipeline is `NormalizeString` (with `DigitHandling.CommonTypos`), then `StandardizeName`, then `SimplifiedWord` on each unique word of the standardized names.

## Files

| File | Contents |
|---|---|
| `givennames.txt`, `familynames.txt` | Input: name, a tab, then the census frequency (empty for names not in the census) |
| `givennames.expected.txt`, `familynames.expected.txt` | Expected results: name, a tab, then the normalized and standardized result |
| `givenwords.expected.txt`, `familywords.expected.txt` | Expected results: word, a tab, then the `SimplifiedWord` result |
| `amphone_expected.txt` | Expected results for `AmphoneTest`: word, a tab, the `Amphone` code, a tab, then the code without a length limit |

The input is a frozen sample of about 5,600 names, taken from a much larger name list. About half were picked at random. The rest were picked for coverage:

- the most frequent census names, and names common in each census race and Hispanic-origin group
- names containing each non-ASCII letter
- multi-word names and surname particles
- apostrophes, hyphens and periods
- spelling markers of many name cultures
- spellings that particular `SimplifiedWord` rules target

## Sources

- **Census frequencies and group shares:** based on the U.S. Census Bureau's 2020 frequently occurring first and last names. This is a U.S. government work in the public domain.
- **Other names:** based on Wikidata given-name and family-name items, available under CC0.

## Updating the expected results

Results are matched by name and by word, never by line number. So names can be added to or removed from the input files.

- **Added or removed names** make the test inconclusive until the new results are accepted.
- **A changed result** fails the test. The failure lists each change, along with the census frequency it affects.

To accept the current results as the new expected results, set `SOFTWX_NAMEDATA_ACCEPT=1` and run the tests again. Any existing expected file whose contents change is backed up to `<file>.bak` before it is overwritten. Review the change with `git diff` before committing it. A full report of each run is written next to the test assembly, as `name-regression-sample.txt`.

The same test also runs against the full name files and their expected results when they are in `SoftWx.Match.Test/FullNameData`. That folder is git-ignored, so the full data never reaches the repo. You can set `SOFTWX_NAMEDATA` to use a different folder; otherwise the full test is skipped when the files aren't there.

`SOFTWX_NAMEDATA_ACCEPT` doesn't update `amphone_expected.txt`. That file needs one line for each word of the sample names, so change it yourself when you add or remove names or change `Amphone` on purpose.
