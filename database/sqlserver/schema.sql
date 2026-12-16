-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Example person-matching database for SoftWx.Match: tables for SQL Server (including Express and Azure SQL Database).
-- Same tables, columns and keys as sqlite/schema.sql. Run it in an empty database.
-- With sqlcmd, add -I (required by filtered indexes) and -f 65001 (UTF-8).
--
-- Weight     = how much one word counts (NameWord)
-- Similarity = how alike two words are, 0 to 1 (SimplifiedNameGroup)
-- Score      = how well two person names match, built from similarities and weights
--
-- Transformed text uses a binary collation, so it is compared exactly, as the library does. The usual
-- collations ignore case, and some ignore accents.

SET QUOTED_IDENTIFIER ON;   -- required by the filtered indexes below

-- The settings the stored values were built with. Always exactly one row.
CREATE TABLE DatabaseInfo (
    DatabaseInfoId tinyint NOT NULL CONSTRAINT PK_DatabaseInfo PRIMARY KEY CHECK (DatabaseInfoId = 1),
    TransformOutputVersion int NOT NULL CHECK (TransformOutputVersion > 0),     -- Transform.OutputVersion; if it changes, rebuild all transformed text
    DigitHandling varchar(32) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (DigitHandling IN ('Keep', 'Remove', 'CommonTypos', 'AllToLetters')), -- DigitHandling used with NormalizeString
    PhoneticAlgorithm nvarchar(64) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (PhoneticAlgorithm <> N'') -- makes NameWord.PhoneticCode
);

CREATE TABLE Person (
    PersonId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Person PRIMARY KEY,
    Birthdate date NULL
);
CREATE INDEX IX_Person_Birthdate ON Person (Birthdate) WHERE Birthdate IS NOT NULL;

-- A person can have several names. A missing given or family name is an empty string.
-- A program only has to fill in PersonId, GivenNames and FamilyNames. The rest of the row, the words, and their
-- links are built from those by PersonNameDatabase (see NameDatabase). NeedsUpdate marks the names still to be
-- built: new ones by default, and any whose given or family names you change yourself, if you set it to 1.
-- Standardized columns are 4x the raw name width to accommodate worst-case Unicode/ligature expansion.
CREATE TABLE PersonName (
    PersonNameId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PersonName PRIMARY KEY,
    PersonId int NOT NULL REFERENCES Person (PersonId),
    GivenNames nvarchar(256) NOT NULL,          -- as entered; keep these, as everything else is rebuilt from them
    FamilyNames nvarchar(256) NOT NULL,
    StandardizedGivenNames nvarchar(1024) COLLATE Latin1_General_100_BIN2 NOT NULL DEFAULT N'',   -- NormalizeString, then StandardizeName
    StandardizedFamilyNames nvarchar(1024) COLLATE Latin1_General_100_BIN2 NOT NULL DEFAULT N'',
    TotalWeight float NOT NULL DEFAULT 0 CHECK (TotalWeight >= 0),  -- the sum of the weights of the name's words
    NeedsUpdate bit NOT NULL DEFAULT 1,
    -- Binary collation so scripts without sort weights in older collations (e.g. Amharic, Cherokee, Khmer) aren't treated as blank.
    CHECK (GivenNames COLLATE Latin1_General_100_BIN2 <> N'' OR FamilyNames COLLATE Latin1_General_100_BIN2 <> N'')
);
CREATE INDEX IX_PersonName_PersonId ON PersonName (PersonId);
CREATE INDEX IX_PersonName_NeedsUpdate ON PersonName (PersonNameId) WHERE NeedsUpdate = 1;

-- Each distinct word of the standardized names, once.
CREATE TABLE NameWord (
    NameWordId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_NameWord PRIMARY KEY,
    Word nvarchar(256) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (Word <> N''),
    Weight float NOT NULL DEFAULT 1.0 CHECK (Weight > 0 AND Weight <= 1),
    Simplified nvarchar(128) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (Simplified <> N''),   -- SimplifiedWord (capped at 128 chars)
    PhoneticCode varchar(32) COLLATE Latin1_General_100_BIN2 NULL CHECK (PhoneticCode IS NULL OR PhoneticCode <> ''), -- null, not empty, if no code
    Frequency int NOT NULL DEFAULT 0 CHECK (Frequency >= 0)         -- number of people with the word; recalculated now and then
);
CREATE UNIQUE INDEX UX_NameWord_Word ON NameWord (Word);
CREATE INDEX IX_NameWord_Simplified ON NameWord (Simplified) INCLUDE (Weight);
CREATE INDEX IX_NameWord_PhoneticCode ON NameWord (PhoneticCode) INCLUDE (Weight) WHERE PhoneticCode IS NOT NULL;

-- The words of each name, in order.
CREATE TABLE PersonNameToNameWord (
    PersonNameId int NOT NULL REFERENCES PersonName (PersonNameId) ON DELETE CASCADE,
    NameType tinyint NOT NULL CHECK (NameType IN (1, 2)),                   -- 1 = given, 2 = family
    Position tinyint NOT NULL CHECK (Position BETWEEN 1 AND 255),           -- from 1 in each of the two names
    NameWordId int NOT NULL REFERENCES NameWord (NameWordId),
    CONSTRAINT PK_PersonNameToNameWord PRIMARY KEY (PersonNameId, NameType, Position)
);
CREATE INDEX IX_PersonNameToNameWord_NameWordId ON PersonNameToNameWord (NameWordId);

-- Links between simplified words that are forms of the same name. Data/namegroups.csv is a starter set.
CREATE TABLE SimplifiedNameGroup (
    MainSimplified nvarchar(128) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (MainSimplified <> N''),
    MemberSimplified nvarchar(128) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (MemberSimplified <> N''),
    Similarity float NOT NULL CHECK (Similarity > 0 AND Similarity <= 1),
    Reason varchar(16) COLLATE Latin1_General_100_BIN2 NOT NULL CHECK (Reason IN ('Spelling', 'Nickname', 'Cultural', 'Abbreviation')),
    Reviewed date NULL,                                         -- the date a person last reviewed it, or null
    CONSTRAINT PK_SimplifiedNameGroup PRIMARY KEY (MainSimplified, MemberSimplified),
    CHECK (MainSimplified <> MemberSimplified)
);
CREATE INDEX IX_SimplifiedNameGroup_MemberSimplified ON SimplifiedNameGroup (MemberSimplified) INCLUDE (Similarity, Reviewed);
GO

-- Every key of every group, including each main key as a member of its own group at 1 (with Reviewed set to the
-- latest review date of its group, or null if no row in the group has been reviewed). Join it to itself on
-- MainSimplified and multiply the two similarities to compare two different keys of a group. Equal keys match at 1
-- without it.
CREATE VIEW SimplifiedNameGroupKey AS
SELECT MainSimplified, MemberSimplified, Similarity, Reviewed FROM SimplifiedNameGroup
UNION ALL
SELECT MainSimplified, MainSimplified, CAST(1.0 AS float), MAX(Reviewed) FROM SimplifiedNameGroup GROUP BY MainSimplified;
GO

-- Change these if you build your data with other settings.
INSERT INTO DatabaseInfo (DatabaseInfoId, TransformOutputVersion, DigitHandling, PhoneticAlgorithm)
VALUES (1, 5, 'CommonTypos', N'Amphone v1, maxLength 5');
