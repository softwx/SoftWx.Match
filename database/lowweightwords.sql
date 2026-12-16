-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- A short starter list of words that say little about who someone is, with low weights. Run it after the
-- schema script and before adding names, on SQLite or SQL Server (with sqlcmd, pass -I because of the
-- filtered index on NameWord). Loading these words first is much easier than finding and adjusting them
-- one at a time as they turn up in names. A real system needs a longer list.
--
-- Particles have a weight of 0.3, those that are also names in their own right 0.5, and suffixes 0.2.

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
    ('jr',    0.2, 'jr',    'JR');      -- suffix
