-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- A short starter list of words that say little about who someone is, with low weights. Run it after the
-- schema script and before adding names, on SQLite or SQL Server (with sqlcmd, pass -I because of the
-- filtered index on NameWord). Loading these words first is much easier than finding and adjusting them
-- one at a time as they turn up in names. A real system needs a longer list.
--
-- Particles have a weight of 0.3, those that are also names in their own right 0.5, suffixes 0.2,
-- and single-letter English initials (a–z) 0.5.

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
    ('von',   0.3, 'von',   'FNO'),     -- German
    ('jr',    0.2, 'jr',    'JR'),      -- suffix
    ('a',     0.5, 'a',     'AA'),      -- single-letter initial
    ('b',     0.5, 'b',     'B'),
    ('c',     0.5, 'k',     'K'),
    ('d',     0.5, 'd',     'T'),
    ('e',     0.5, 'e',     'AE'),
    ('f',     0.5, 'f',     'F'),
    ('g',     0.5, 'g',     'K'),
    ('h',     0.5, 'h',     NULL),
    ('i',     0.5, 'i',     'AE'),
    ('j',     0.5, 'j',     'J'),
    ('k',     0.5, 'k',     'K'),
    ('l',     0.5, 'l',     'L'),
    ('m',     0.5, 'm',     'M'),
    ('n',     0.5, 'n',     'N'),
    ('o',     0.5, 'o',     'AO'),
    ('p',     0.5, 'p',     'P'),
    ('q',     0.5, 'k',     'K'),
    ('r',     0.5, 'r',     'R'),
    ('s',     0.5, 's',     'S'),
    ('t',     0.5, 't',     'T'),
    ('u',     0.5, 'u',     'AO'),
    ('v',     0.5, 'v',     'F'),
    ('w',     0.5, 'w',     'W'),
    ('x',     0.5, 'x',     'S'),
    ('y',     0.5, 'i',     'AE'),
    ('z',     0.5, 'z',     'S');
