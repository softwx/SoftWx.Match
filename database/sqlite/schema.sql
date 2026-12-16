-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Example person-matching database for SoftWx.Match: tables for SQLite.
-- Same tables, columns and keys as sqlserver/schema.sql. Run it on an empty database.
--
-- Weight     = how much one word counts (NameWord)
-- Similarity = how alike two words are, 0 to 1 (SimplifiedNameGroup)
-- Score      = how well two person names match, built from similarities and weights

-- SQLite enforces foreign keys only on connections that run this, so your application must run it too.
PRAGMA foreign_keys = ON;

-- The settings the stored values were built with. Always exactly one row.
CREATE TABLE DatabaseInfo (
    DatabaseInfoId INTEGER NOT NULL PRIMARY KEY CHECK (DatabaseInfoId = 1),
    TransformOutputVersion INTEGER NOT NULL CHECK (TransformOutputVersion > 0), -- Transform.OutputVersion; if it changes, rebuild all transformed text
    DigitHandling TEXT NOT NULL CHECK (DigitHandling IN ('Keep', 'Remove', 'CommonTypos', 'AllToLetters')), -- DigitHandling used with NormalizeString
    PhoneticAlgorithm TEXT NOT NULL CHECK (PhoneticAlgorithm <> '')             -- makes NameWord.PhoneticCode
);

CREATE TABLE Person (
    PersonId INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,    -- AUTOINCREMENT: the ID of a deleted person is never reused
    Birthdate TEXT CHECK (Birthdate IS NULL OR Birthdate IS date(Birthdate))    -- YYYY-MM-DD, or null if unknown
);
CREATE INDEX IX_Person_Birthdate ON Person (Birthdate) WHERE Birthdate IS NOT NULL;

-- A person can have several names. A missing given or family name is an empty string.
-- A program only has to fill in PersonId, GivenNames and FamilyNames. The rest of the row, the words, and their
-- links are built from those by PersonNameDatabase (see NameDatabase). NeedsUpdate marks the names still to be
-- built: new ones by default, and any whose given or family names you change yourself, if you set it to 1.
CREATE TABLE PersonName (
    PersonNameId INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    PersonId INTEGER NOT NULL REFERENCES Person (PersonId),
    GivenNames TEXT NOT NULL CHECK (length(GivenNames) <= 256),   -- as entered; keep these, as everything else is rebuilt from them
    FamilyNames TEXT NOT NULL CHECK (length(FamilyNames) <= 256),
    StandardizedGivenNames TEXT NOT NULL DEFAULT '',    -- NormalizeString, then StandardizeName
    StandardizedFamilyNames TEXT NOT NULL DEFAULT '',
    TotalWeight REAL NOT NULL DEFAULT 0 CHECK (TotalWeight >= 0),   -- the sum of the weights of the name's words
    NeedsUpdate INTEGER NOT NULL DEFAULT 1 CHECK (NeedsUpdate IN (0, 1)),
    CHECK (GivenNames <> '' OR FamilyNames <> '')
);
CREATE INDEX IX_PersonName_PersonId ON PersonName (PersonId);
CREATE INDEX IX_PersonName_NeedsUpdate ON PersonName (PersonNameId) WHERE NeedsUpdate = 1;

-- Each distinct word of the standardized names, once.
CREATE TABLE NameWord (
    NameWordId INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    Word TEXT NOT NULL CHECK (Word <> ''),
    Weight REAL NOT NULL DEFAULT 1.0 CHECK (Weight > 0 AND Weight <= 1),
    Simplified TEXT NOT NULL CHECK (Simplified <> ''),  -- SimplifiedWord
    PhoneticCode TEXT CHECK (PhoneticCode IS NULL OR PhoneticCode <> ''),   -- null, not empty, if the word has no code
    Frequency INTEGER NOT NULL DEFAULT 0 CHECK (Frequency >= 0)             -- number of people with the word; recalculated now and then
);
CREATE UNIQUE INDEX UX_NameWord_Word ON NameWord (Word);
CREATE INDEX IX_NameWord_Simplified ON NameWord (Simplified);
CREATE INDEX IX_NameWord_PhoneticCode ON NameWord (PhoneticCode) WHERE PhoneticCode IS NOT NULL;

-- The words of each name, in order.
CREATE TABLE PersonNameToNameWord (
    PersonNameId INTEGER NOT NULL REFERENCES PersonName (PersonNameId) ON DELETE CASCADE,
    NameType INTEGER NOT NULL CHECK (NameType IN (1, 2)),                   -- 1 = given, 2 = family
    Position INTEGER NOT NULL CHECK (Position BETWEEN 1 AND 255),           -- from 1 in each of the two names
    NameWordId INTEGER NOT NULL REFERENCES NameWord (NameWordId),
    PRIMARY KEY (PersonNameId, NameType, Position)
) WITHOUT ROWID;
CREATE INDEX IX_PersonNameToNameWord_NameWordId ON PersonNameToNameWord (NameWordId);

-- Links between simplified words that are forms of the same name. Data/namegroups.csv is a starter set.
CREATE TABLE SimplifiedNameGroup (
    MainSimplified TEXT NOT NULL CHECK (MainSimplified <> ''),
    MemberSimplified TEXT NOT NULL CHECK (MemberSimplified <> ''),
    Similarity REAL NOT NULL CHECK (Similarity > 0 AND Similarity <= 1),
    Reason TEXT NOT NULL CHECK (Reason IN ('Spelling', 'Nickname', 'Cultural', 'Abbreviation')),
    Reviewed TEXT CHECK (Reviewed IS NULL OR Reviewed IS date(Reviewed)),   -- YYYY-MM-DD a person last reviewed it, or null
    PRIMARY KEY (MainSimplified, MemberSimplified),
    CHECK (MainSimplified <> MemberSimplified)
) WITHOUT ROWID;
CREATE INDEX IX_SimplifiedNameGroup_MemberSimplified ON SimplifiedNameGroup (MemberSimplified);

-- Every key of every group, including each main key as a member of its own group at 1 (with Reviewed set to the
-- latest review date of its group, or null if no row in the group has been reviewed). Join it to itself on
-- MainSimplified and multiply the two similarities to compare two different keys of a group. Equal keys match at 1
-- without it.
CREATE VIEW SimplifiedNameGroupKey AS
SELECT MainSimplified, MemberSimplified, Similarity, Reviewed FROM SimplifiedNameGroup
UNION ALL
SELECT MainSimplified, MainSimplified, 1.0, MAX(Reviewed) FROM SimplifiedNameGroup GROUP BY MainSimplified;

-- Change these if you build your data with other settings.
INSERT INTO DatabaseInfo (DatabaseInfoId, TransformOutputVersion, DigitHandling, PhoneticAlgorithm)
VALUES (1, 5, 'CommonTypos', 'Amphone v1, maxLength 5');
