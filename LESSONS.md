# Lessons from a Real Person-Matching System

About ten years ago I built a person database and lookup system. The system had well over a million person records in the database. Over a hundred thousand match requests were performed daily. This repository grew out of the ideas I developed during that experience. The code is not the code in that system. This code was developed afterward, and its scope is narrowed to the two most common demographic data items used for searching: name and birthdate. The code shows a way of working with those. This page is about some of the things I learned, and touches on some points missing from the example code.

We had very little to work with: name, birthdate, gender, and, optionally, zip code, address, and a couple of other low-value fields. Your dataset will likely be different, so treat these as one person's experience and not as hard rules.

## A wrong match is much worse than a missed one

When a matching system links an incoming request to the wrong person, new data for one person starts being attached to another person's ID. This can continue for weeks or months before anyone notices. The longer it goes on, the more the two people's data becomes intermingled, and by the time it is discovered, splitting them apart can be difficult.

A missed match just creates a second ID for someone already in the database. When that is discovered, merging the two records is much simpler.

Nearly every other design decision follows from this. **When in doubt, create a new ID.**

## Use two thresholds, not one

A single "match or no match" cutoff forces a guess on the hardest cases. A better approach is to use two:

| Result                               | Action                                |
| ------------------------------------ | ------------------------------------- |
| One solid match                      | Use that person's ID                  |
| More than one solid match            | Create a new ID and tag it for review |
| Only possible matches                | Create a new ID and tag it for review |
| Nothing above the possible threshold | Create a new ID                       |

The incoming record gets an ID immediately, so nothing has to wait for a person to decide. If a review finds that it belongs to someone already in the database, the records can be merged. Merged-away IDs should be retained as redirects to the surviving ID, so that IDs deprecated through a merge still resolve to the correct person.

## If two people match well, choose neither

It's tempting to take the highest score. But if two people are both solid matches, a slightly better score for one of them is not good evidence. Twins with nearly the same name are a real example. They have the same birthdate and same family name, and often have similar given names and the same address. I saw real cases where twins had the same middle name and surname, and their first names differed by one letter in such a way that all phonetic algorithms would give the same code, and all distance functions would give a high similarity score. Choosing the better score would sometimes be wrong, and that is the expensive kind of mistake.

Twins can arrive in the same batch. Match every record in a batch first, and add the new person records only after that initial matching is complete. Under that workflow, the second twin encountered will not match the first twin.

## Review needs more information than the match requestor has

Human review is most useful when reviewers can see more context than the match requestor has, and for difficult cases, other resources can be utilized and phone calls can be made. If the match requestor also reviews, without access to the additional information, then they are guessing. If reviewing is not their normal job, they may see the process as a hurdle to get out of the way as quickly as possible.

## Don't flood the review queue

Even among a million people, a surprising number have similar or identical names. For birthdates, it's even more of a sure thing that many people will share the same birthdate. If matching and scoring are too loose, such as considering the same or a similar name to be a possible match even when the birthdates are completely different, a review queue will be overwhelmed, and the cases worth looking at will be buried.

It's better to accept that some duplicates will be missed this way. When data entry hopelessly mangles a person's identifying data, a point is reached where a match just isn't going to be made.

## Birthdate finds the candidates and the name confirms them

A system should still be able to find candidates by name alone, because occasionally that is needed. For the vast majority of lookups, where both a name and a birthdate are given, birthdate can do nearly all of that work — because when the birthdate does not match, the total score will rarely be high enough to be even a possible match.

Exact birthdates aren't enough, though. People make common mistakes when entering dates, such as swapping month and day, transposing digits, or being off by one. So a matching system should also look for those variants and score them lower than an exact match.

For the blocking phase, where you identify a set of candidate records, searching on birthdates is much faster than searching on names, which is much more complex.

This also gives you an easy way to speed up large batches: **sort the batched requests by birthdate before matching them.** Records with the same or nearby birthdates look in the same parts of the birthdate index, so much of what one search reads is already in memory for the next.

## Names are spelled more creatively than you expect

It seems to have been popular in the past several decades to give children legal given names that are very creative variants of otherwise common names. Our database had over 100 legal spellings of Jacqueline, for instance, and there were others like that. Many of the variants don't look alike to an edit distance function, or sound alike to a phonetic algorithm, making it difficult to match names with confidence.

Two techniques do much of the useful work in dealing with this:

- **Simplified words:** reducing each name word to a simpler form, so that many spellings become the same (`SimplifiedWord` in this library). This is a light phonetic algorithm that doesn't try to get all variants into the same bucket. It tries to make buckets that contain multiple variants without dragging in names that aren't actually a good match (as Soundex does, for example). The aim is a phonetic algorithm that is less aggressive and creates more buckets, so that matches within a bucket earn higher confidence.
- **Name groups:** links between those simplified forms group together multiple buckets that all relate to the same canonical name. A huge side benefit is that the same group mechanism works for nicknames, name abbreviations, and equivalent names from different languages. With groups, Patrisha can match Patricia, and it can also match Pattee. Willaim can match Guillermo, and Chas can match Charles.

Bigrams and a phonetic algorithm help as well, because every algorithm has things it catches well and things it misses. Using a variety of algorithms helps ensure there are no gaps. See [database/DESIGN.md](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#how-the-example-search-works) for how the example search combines these, and [Bigram tables](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#bigram-tables) for ways to store bigrams in a database.

## Data entry routinely mangles names from other cultures

Don't expect nice first/middle/last western European names. There will invariably be names from cultures that have very different naming systems. In many of them, the concept of middle names doesn't exist, and in others, surnames are composed of more than one name word. During data entry or data collection, if the person collecting the data is unfamiliar with other naming systems, names will often be mangled. Sometimes people will mangle their own names when entering data, thinking they need to do it to conform to American and western European customs.

One common example is Hispanic names. In many Spanish-speaking countries, middle names are uncommon. "First" names can be composed of more than one word, and dual surnames are common. This leads to data entry issues like Domingo Sanchez Portillo being entered as if Sanchez is their middle name. Yes, it's "in the middle", but Domingo is the given name, Sanchez Portillo is the surname (aka family name), and there is no true middle name. Another mangling is the dropping of words out of long given names, turning "Maria de los Angeles" into "Maria de" or "Maria D.L.A." or "Maria Angeles". Overly simple handling of gender can get tripped up by a common naming convention in many Hispanic countries of having a second given name that's an opposite-gender devotional name. For example, José María for a male, or María Jesús for a female.

Arabic-rooted naming customs can be unfamiliar and get mangled in a variety of ways. They may be composed of many words, which people have difficulty mapping to the first/middle/last data entry form. Another issue is the many ways that theophoric names can be transliterated. This repository attempts to accommodate that in the `StandardizeName` function. A name like Abdul Aziz may end up in databases as Abdulaziz, Abdal Aziz, or Abd al Aziz, just to name a few. Entering Abdul Aziz as first name Abdul, middle name Aziz, causes another problem. Abdul is very common, not because it's a popular name in its own right, but because it is the prefix for the most common type of Arabic theophoric name. Most of the distinguishing value sits in the second part (Aziz in this example).

Arabic patronymic chains and family names can be long, such as "bin Suleiman bin Abdullah Al Baghdadi", which means "son of Suleiman, son of Abdullah, the Baghdadi" (from Baghdad). Words like bin (son of), bint (daughter of), abu (father of), and al/el (the) are very common because of the purpose they serve in the name, and that commonness makes them not very useful in distinguishing one person from another. If treated as full-weight words, they can artificially inflate the name match score of two very different names. Add to this that they can get mangled in a variety of ways in data entry.

## Don't favor common spellings

Popularity is tempting to use in a score, but it matters which way you use it. I felt it was better not to strongly favor the spelling that more people have.

Suppose someone's name is really spelled Vyctorhea, and it was stored correctly in the database. Later, someone who has only heard the name searches for Victoria. If the score favors the popular spelling, it steers away from the rare one, which is the right person. I was wary of introducing a permanent bias against matching someone with a uniquely spelled common name.

In this repository's example person matching, I've used name frequency in a different way. Consider that records for John Smith and John Albert Smith may well be two different people, but records for Shanikqua Pinklewaite and Shanikqua Marie Pinklewaite are likely the same person. Our system didn't take that into account. The example search in this repository now does: a match on common names scores a little lower, and a match on rare names a little higher. The adjustment is small on purpose, so that it only matters for scores close to a threshold.

## Weak words

Give less weight to a small, hand-picked set of words that say little about who someone is, such as single letters, suffixes like Jr, and particles like "de la". These are words that should not have the same impact in scoring the similarity of two person names as the regular name words in the names.

These weak words are frequently dropped, and suffixes can even change over time — for instance, a man may be Jr. until he gives a son the same name, at which point the son becomes Jr. and the father becomes Sr.

## How this relates to the example database

The [database example](https://github.com/softwx/SoftWx.Match/blob/master/database/README.md) shows a way to store names, find candidates, and score them. The search app displays the solid and possible matches. It's not a full system, though. It doesn't add people, split people, merge people, or manage a review queue. Those things are outside the scope of this project. Using these ideas in a real system will also involve incorporating other demographic person data that could be useful in person matching (some of which is discussed in the next section).

## Ideas for extending the example database

Extra demographic fields can be simple.

### Addresses

The simplest way to use addresses in person matching is to use the full address, such as "123 N. Main St.", and get a similarity score from a function like Damerau. For best success, standardize the address before evaluating the similarity. The US Postal Service has an API for standardizing addresses. If that's not available, a simple one can be written that removes punctuation, converts everything to the same case (Main -> main), replaces spelled-out cardinal direction words with abbreviations (north -> n), and replaces spelled-out street types with their standard abbreviations (street -> st, lane -> ln, etc.).

Addresses have a couple of weaknesses. People move a lot, and when they do, it's likely that their address completely changes in a way that even fuzzy matching won't help with. Apartment and unit numbers are also frequently dropped or formatted inconsistently. Finally, families share addresses — spouses, parents and children, and twins — so a matching address is strong evidence of the same household, not necessarily the same person.

### Zip Codes

Like addresses, zip codes can be useful. Although not as distinct as addresses, they have an advantage addresses lack: when people move, they often stay in the same general area. Fuzzy zip code matching can be done by using public sources containing tables of zip codes, along with their centroid locations (lat/long) and the primary town/city for each zip code. Zip codes aren't described by true polygons (they're not that neat), but the pseudo-polygon-derived centroid locations are close enough for the purposes of matching. Using other public data, you can get the centroid locations for those towns/cities. Putting this together, you can build a table of zip codes and two location points within each zip code. From this table, you can calculate a distance between any two zip codes as the minimum distance between the two points of one and the two points of the other. This can then be scaled to derive a zip code similarity whose value decreases the farther apart the two zip codes are.

At this point you may ask, "Why do you need two points?" The answer is that for densely populated areas, you don't. The zip code areas are small. But in rural areas, zip codes can be extremely large and irregularly shaped. Most of the people in that zip code typically live in or near its primary town. For example, 82414 in Wyoming is over 80 miles in length. The main town in that zip code is Cody, which is at the extreme east side of the zip code area and far from the centroid. If someone were to move from Cody to nearby Ralston, that's just 14 miles away. But the centroid locations for Cody's and Ralston's zip codes are over 40 miles apart. There are other, more extreme examples, but that one was handy.

Once you get the fuzzy similarity score between the zip code of the person in the database and the zip code of the person you're searching with, you can apply a bonus to the total match score, scaled by how close they are. The rationale is that if I'm searching for a John Smith with a Cody zip code, he is more likely to match the John Smith in nearby Ralston than he is to match the one in distant Laramie. Or, looked at another way, the zip code bonus could push a score near the top end of possible matches into being a solid match.

### Gender

Gender is nearly useless for matching. It doesn't differentiate people very well because the number of buckets it divides people into is extremely tiny. The other problem is that it has a very high data entry error rate, so it's not even a confident value. When it's wrong, it's completely wrong, unlike a misspelled name.

There is a way you can use gender, though. If gender is one of the demographic fields you store, you can add a field in the `NameWord` table to store the degree to which that name word correlates to a specific gender. For some names, the correlation will be weak, and for others, very strong. The value should capture that.

With that value available, it can be used to help boost a better match, checking the first given name so that opposite-gender middle or devotional names (such as José María or María Jesús) don't look like conflicts. For example, if I'm searching for Danny Smith, who's male, and there are two close matches, Daniel Smith (male) and Danielle Smith (female), the algorithm can first check if the genders are sensible. Danny has a slight correlation to male, so there is no conflict there. Daniel has a strong correlation to male, so there is no conflict there, and Danielle is strongly correlated to female, so none of the genders indicate bad data. With that test passed, Daniel Smith can get a slightly boosted score since the genders match, and Danielle can get a slightly lower score. Without this, Daniel and Danielle may have had nearly identical scores. We are nudged toward the better match. If the Daniel record had been female, we would have skipped the gender adjustment. That's because we aren't confident. We don't know if the Daniel record had an incorrect gender entered, or if the gender was correct, and her name was entered wrong and was actually Danielle.

## Enhancing finding candidates

For database-level blocking and indexing extensions — closing the typo gap in name-only searches, bigram tables, and indexing the first letters of name words — see [database/DESIGN.md](https://github.com/softwx/SoftWx.Match/blob/master/database/DESIGN.md#extending-name-only-blocking).
