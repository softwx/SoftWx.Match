# Name data sample

Input and expected-value files for `NameCheckTest`, an opt-in check that runs the Transform name pipeline over real names and compares the results with the recorded values.

The pipeline is `NormalizeString` (folding to English characters, `DigitHandling.CommonTypos`), then `StandardizeName` (with `isFamilyName: true` for family names), then `SimplifiedWord` on each unique word of the standardized names.

## Running the check

The check is skipped unless the `SOFTWX_NAMECHECK` environment variable is set:

- `SOFTWX_NAMECHECK=1` compares the current results with the expected files. Any changed, added, or removed value fails the check, which lists the differences. A full list is written next to the test assembly, as `name-check.txt`.
- `SOFTWX_NAMECHECK=accept` records the current results as the new expected files. Review the change with `git diff` before committing it.

For example: `SOFTWX_NAMECHECK=1 dotnet test SoftWx.Match.Test/SoftWx.Match.Test.csproj --filter NameCheckTest`

## Files

| File | Contents |
|---|---|
| `givennames.txt`, `familynames.txt` | Input: name, a tab, then the census frequency (empty for names not in the census) |
| `givennames.expected.txt`, `familynames.expected.txt` | Expected values: name, a tab, then the normalized and standardized result |
| `givenwords.expected.txt`, `familywords.expected.txt` | Expected values: word, a tab, then the `SimplifiedWord` result |

The input is a frozen sample of about 5,600 names, taken from a much larger name list. About half were picked at random. The rest were picked for coverage:

- the most frequent census names, and names common in each census race and Hispanic-origin group
- names containing each non-ASCII letter
- multi-word names and surname particles
- apostrophes, hyphens and periods
- spelling markers of many name cultures
- spellings that particular `SimplifiedWord` rules target

## Sources

- **Census frequencies and group shares:** the U.S. Census Bureau's 2020 frequently occurring first and last names. This is a U.S. government work in the public domain.
- **Other names:** Wikidata given-name and family-name items, available under CC0.
