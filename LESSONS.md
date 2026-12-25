# Lessons from a Real Person-Matching System

About ten years ago I built a system that decided whether an incoming person record belonged to someone already in a
large database. The code in this repository grew out of the ideas I developed for it. The code shows how to compare
names. This page is about what I learned from using those comparisons to make decisions about real people.

We had very little to work with: name, birthdate, zip code, and gender. Your data, and the cost of your mistakes, may
be different, so treat these as one system's experience and not as rules.

## A wrong match is much worse than a missed one

When the system matched an incoming record to the wrong person, new data for one person started being attached to
another person's ID. Nobody noticed right away, and the longer it went on, the more the two were intermingled. By the
time it was discovered, separating them was difficult and slow.

A missed match just created a second ID for someone we already had. When that was discovered, the two records were
merged, which was simple.

Nearly every other decision followed from this. **When in doubt, create a new ID.**

## Use two thresholds, not one

A single "match or no match" cutoff forces a guess on the hardest cases. We used two:

| Result | What we did |
|---|---|
| One solid match | Used that person's ID |
| More than one solid match | Created a new ID and sent it for review |
| Only possible matches | Created a new ID and sent it for review |
| Nothing above the possible threshold | Created a new ID |

The incoming record always got an ID immediately, so nothing had to wait for a person to decide. If the review found
that it was someone we already had, the records were merged.

## If two people match well, choose neither

It's tempting to take the highest score. But if two people are both solid matches, a slightly better score for one of
them is not good evidence. Twins with nearly the same name are a real example: same birthdate, same family name, and
given names that may differ by a letter or two. Choosing the better score would sometimes be wrong, and that is the
expensive kind of mistake.

Twins can also arrive together. We matched every record in a batch before adding any of the new people from it, so one
twin's new record couldn't be mistaken for a match to the other.

## Review needs more information than the matcher had

Our reviewers could see more than the matching system could, and for difficult cases they could phone the office that
entered the data. That's what made review useful. If reviewers see only the same fields the matcher saw, they are
mostly guessing too.

## Protect the review queue

Even among 500,000 to 1,000,000 people, a surprising number have similar or identical names. If we had sent every pair
with similar names and completely different birthdates for review, it would have overwhelmed the queue, and the cases
worth looking at would have been buried.

We accepted that some duplicates would be missed this way.

## Birthdate finds the candidates; the name confirms them

We designed the system so it could find candidates by name. In practice, birthdate did nearly all of that work, because
a name with no birthdate match could never score high enough to be even a possible match.

Exact birthdates aren't enough, though. People make predictable mistakes when entering dates, such as transposing
digits or being off by one, so we also looked for those variants and scored them lower than an exact match.

This also gave us an easy way to speed up large batches: **sort the incoming records by birthdate before matching
them.** Records with the same or nearby birthdates look in the same parts of the birthdate index, so much of what one
search reads is already in memory for the next.

Another idea, which the example database doesn't use, is to **store the first letters of each name's words with the
name**, in the same index that finds a person's names. Most people who share a birthdate have completely different
names. If a name has no first letter in common with the search, it can be skipped without looking up its words. To avoid
missing real matches:

- Take the letters from the simplified words, so that Cathy and Kathy both start with K.
- Add the first letters of the search's nicknames and sound-alikes, so that Bob still finds Robert.

In a test with 1,000,000 made-up people, this cut the database reads needed to find candidates by about a quarter and
missed no solid or possible matches. The letters have to be updated whenever a name changes, so it's only worth doing
for a very large database or slow storage.

## Names are spelled more creatively than you expect

Our database had over 100 legal spellings of Jacqueline. Many of them don't look alike to an edit distance function, or
sound alike to a phonetic algorithm.

Two things did nearly all of the useful work on names:

- **Simplified words:** reducing each name word to a simpler form, so that many spellings become the same
  (`SimplifiedWord` in this library).
- **Name groups:** links between those simplified forms for nicknames, spelling variants, and names from other
  languages, so that Bill finds William and Guillermo.

We also used bigrams and a phonetic algorithm. They helped a little, but if I had turned them off, the results would
have been only slightly worse. If you're short of time, spend it on the first two.

## Don't favor common spellings

Popularity is tempting to use in a score, but it matters which way you use it. Don't favor the spelling that more
people have.

Suppose someone's name is really spelled Vyctorhea, and it was entered correctly. Later, someone who has only heard the
name searches for Victoria. If the score favors the popular spelling, it steers away from the rare one, which is the
right person.

If anything, do the opposite. Two records for John Smith and John Albert Smith may well be two different people, but two
for Shanikqua Pinklewaite and Shanikqua Marie Pinklewaite are probably the same one. Our system didn't take that into
account. The example search in this repository now does: a match on common names scores a little lower, and a match on
rare names a little higher. The adjustment is small on purpose, so that it only matters for scores close to a threshold.

We did give less weight to a small, hand-picked set of words that say little about who someone is, such as single
letters, suffixes like Jr, and particles like "de la".

Suffixes can even change. I saw several cases where a man was Jr. until he gave a son the same name. Then the son became
Jr. and the father became Sr.

In our system, the risk with very common names was handled by the rule above: if several people match, choose none of
them. That rule is still needed, because lowering the score a little doesn't tell two John Smiths apart.

## Extra fields can be simple

Zip code was a small bonus added after the birthdate and name were scored. An exact match got the full bonus, and a
different zip code got a smaller one, scaled by distance. It was easy to add and mattered mostly for scores close to a
threshold.

Gender was nearly useless for matching.

If you have other fields, start this way. Get the core matching right, then let the extra fields nudge the close cases.

## How this relates to the example database

The [database example](database/README.md) shows how to store names, find candidates, and score them. Its search app
displays the solid and possible matches, but it doesn't assign IDs or manage a review queue. Those parts depend on your
system, and I'd plan them before spending much time adjusting scores.
