-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- A starter list of words that say little about who someone is, with low weights. Run it after the
-- schema script and before adding names, on SQLite or SQL Server (with sqlcmd, pass -I because of the
-- filtered index on NameWord). Loading these words first is much easier than finding and adjusting them
-- one at a time as they turn up in names. A real system may need to adjust or extend this list for its
-- own data.
--
-- Particles have a weight of 0.3, those that are also names in their own right 0.5, suffixes 0.2,
-- and single-letter English initials (a–z) 0.5.

-- v5.0.0
INSERT INTO NameWord (Word, Weight, Simplified, PhoneticCode) VALUES
    ('abdul', 0.3, 'abdel', 'ABTLA'),   -- Arabic
    ('al',    0.5, 'al',    'ALA'),     -- Arabic, and a name
    ('bin',   0.3, 'bin',   'BNE'),     -- Arabic, Malay
    ('ibn',   0.3, 'ibn',   'ABNE'),    -- Arabic
    ('de',    0.3, 'de',    'TE'),      -- Spanish, French, Portuguese
    ('delos', 0.3, 'delus', 'TLSE'),    -- Spanish
    ('da',    0.3, 'da',    'TA'),      -- Portuguese, Italian
    ('le',    0.5, 'le',    'LE'),      -- French, and a Vietnamese name
    ('van',   0.5, 'van',   'FNA'),     -- Dutch, and a Vietnamese name
    ('von',   0.3, 'von',   'FNO'),     -- German (raised to 0.5 in v5.1.0, below)
    ('jr',    0.2, 'jr',    'JR');      -- suffix

-- v5.1.0
INSERT INTO NameWord (Word, Weight, Simplified, PhoneticCode) VALUES
    -- Single-letter initials
    ('a',      0.5, 'a',      'AA'),    -- single-letter initial
    ('b',      0.5, 'b',      'B'),
    ('c',      0.5, 'k',      'K'),
    ('d',      0.5, 'd',      'T'),
    ('e',      0.5, 'e',      'AE'),
    ('f',      0.5, 'f',      'F'),
    ('g',      0.5, 'g',      'K'),
    ('h',      0.5, 'h',      NULL),
    ('i',      0.5, 'i',      'AE'),
    ('j',      0.5, 'j',      'J'),
    ('k',      0.5, 'k',      'K'),
    ('l',      0.5, 'l',      'L'),
    ('m',      0.5, 'm',      'M'),
    ('n',      0.5, 'n',      'N'),
    ('o',      0.5, 'o',      'AO'),
    ('p',      0.5, 'p',      'P'),
    ('q',      0.5, 'k',      'K'),
    ('r',      0.5, 'r',      'R'),
    ('s',      0.5, 's',      'S'),
    ('t',      0.5, 't',      'T'),
    ('u',      0.5, 'u',      'AO'),
    ('v',      0.5, 'v',      'F'),
    ('w',      0.5, 'w',      'W'),
    ('x',      0.5, 'x',      'S'),
    ('y',      0.5, 'i',      'AE'),
    ('z',      0.5, 'z',      'S'),
    -- Suffixes
    ('sr',     0.2, 'sr',     'SR'),    -- suffix
    ('ii',     0.2, 'i',      'AE'),    -- suffix
    ('iii',    0.2, 'i',      'AE'),    -- suffix
    ('iv',     0.2, 'iv',     'AFE'),   -- suffix
    -- Particles from StandardizeName
    ('abd',    0.3, 'abd',    'ABTA'),  -- Arabic
    ('el',     0.3, 'el',     'ALE'),   -- Arabic, Spanish
    ('del',    0.5, 'del',    'TLE'),   -- Spanish, Italian, and a name
    ('la',     0.5, 'la',     'LA'),    -- Spanish, French, Italian, and a Vietnamese/Chinese name
    ('dela',   0.5, 'dela',   'TLE'),   -- Spanish (de la), and a name
    ('delas',  0.3, 'delus',  'TLSE'),  -- Spanish (de las)
    ('vander', 0.5, 'vander', 'FNTRA'), -- Dutch (van der), and a name
    ('vanden', 0.3, 'vanden', 'FNTNA'), -- Dutch (van den)
    ('vande',  0.3, 'vande',  'FNTA'),  -- Dutch (van de)
    ('vonder', 0.3, 'vonder', 'FNTRO'), -- German (von der)
    ('der',    0.3, 'der',    'TRE'),   -- Dutch, German, Armenian
    ('den',    0.3, 'den',    'TNE'),   -- Dutch
    ('los',    0.3, 'los',    'LSO'),   -- Spanish
    ('las',    0.3, 'las',    'LSA'),   -- Spanish
    -- Other particles: Arabic, Malay, Indonesian, South Asian, Hebrew
    ('bint',   0.3, 'bint',   'BNTE'),  -- Arabic
    ('binti',  0.3, 'binty',  'BNTE'),  -- Malay, Indonesian
    ('binte',  0.3, 'binte',  'BNTE'),  -- Malay
    ('bt',     0.3, 'bt',     'BT'),    -- Malay (abbr. of binti)
    ('bte',    0.3, 'bte',    'BTE'),   -- Malay (abbr. of binte)
    ('abu',    0.5, 'abu',    'ABA'),   -- Arabic, and a name
    ('abou',   0.3, 'abu',    'ABA'),   -- Arabic (French spelling of abu)
    ('abo',    0.3, 'abo',    'ABA'),   -- Arabic (variant of abu)
    ('umm',    0.3, 'um',     'AMO'),   -- Arabic
    ('ul',     0.3, 'ul',     'ALO'),   -- Arabic, Urdu
    ('ur',     0.3, 'ur',     'ARO'),   -- Arabic, Urdu
    ('ud',     0.3, 'ud',     'ATO'),   -- Arabic, Urdu
    ('bar',    0.5, 'bar',    'BRA'),   -- Aramaic, Hebrew, and a name
    ('bat',    0.3, 'bat',    'BTA'),   -- Hebrew
    -- Other particles: Romance
    ('di',     0.5, 'di',     'TE'),    -- Italian, and a Chinese/Vietnamese name
    ('dos',    0.3, 'dos',    'TSO'),   -- Portuguese
    ('des',    0.3, 'des',    'TSE'),   -- French
    ('delle',  0.3, 'del',    'TLE'),   -- Italian
    ('dello',  0.3, 'delo',   'TLE'),   -- Italian
    ('delli',  0.3, 'dely',   'TLE'),   -- Italian
    ('degli',  0.3, 'degly',  'TLE'),   -- Italian
    ('dal',    0.5, 'dal',    'TLA'),   -- Italian, and a name
    ('dalla',  0.3, 'dala',   'TLA'),   -- Italian
    ('dallo',  0.3, 'dalo',   'TLA'),   -- Italian
    ('ste',    0.3, 'ste',    'STE'),   -- French (Sainte)
    ('sainte', 0.3, 'sainte', 'SNTA'),  -- French
    ('san',    0.5, 'san',    'SNA'),   -- Spanish, Italian, and an Asian name
    ('santa',  0.5, 'santa',  'SNTA'),  -- Spanish, Italian, Portuguese, and a name
    ('santo',  0.5, 'santo',  'SNTA'),  -- Spanish, Italian, Portuguese, and a name
    ('sao',    0.5, 'sao',    'SA'),    -- Portuguese (São), and an Asian name
    ('saint',  0.5, 'saint',  'SNTA'),  -- English, French, and a name
    -- Other particles: Germanic, Dutch, Scandinavian
    ('ter',    0.3, 'ter',    'TRE'),   -- Dutch
    ('ten',    0.3, 'ten',    'TNE'),   -- Dutch
    ('te',     0.5, 'te',     'TE'),    -- Dutch, and a Polynesian/Asian name
    ('op',     0.3, 'op',     'APO'),   -- Dutch
    ('het',    0.3, 'het',    'HTE'),   -- Dutch
    ('aan',    0.3, 'an',     'ANA'),   -- Dutch
    ('zu',     0.3, 'zu',     'SO'),    -- German
    ('zum',    0.3, 'zum',    'SMO'),   -- German
    ('zur',    0.3, 'zur',    'SRO'),   -- German
    ('vom',    0.3, 'vom',    'FMO'),   -- German
    ('af',     0.3, 'af',     'AFA'),   -- Swedish
    ('av',     0.3, 'av',     'AFA');   -- Norwegian

UPDATE NameWord SET Weight = 0.5 WHERE Word = 'von';    -- German, and a name
