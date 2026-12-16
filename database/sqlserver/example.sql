-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Two made-up people, to show how a name spreads through the tables. Run it on a new database, after
-- sqlserver/schema.sql and lowweightwords.sql. Same data as sqlite/example.sql.
-- With sqlcmd, add -I (required by filtered indexes) and -f 65001 (UTF-8).
--
-- An application would add names with PersonNameDatabase (see NameDatabase), which does steps 1 to 4 and 6.
-- Here the transformed values are written out, so that the script needs only a database.

SET QUOTED_IDENTIFIER ON;   -- required by the filtered indexes on Person, PersonName, and NameWord
SET XACT_ABORT ON;          -- an error undoes the whole script

BEGIN TRANSACTION;

-- 1. The people. On a new database they get the IDs 1 and 2, and so do their names.
INSERT INTO Person (Birthdate) VALUES ('1985-03-12'), ('1992-07-25');

-- 2. Their names, as entered and standardized:
--    name.NormalizeString(digitHandling: DigitHandling.CommonTypos).StandardizeName()
INSERT INTO PersonName (PersonId, GivenNames, FamilyNames, StandardizedGivenNames, StandardizedFamilyNames) VALUES
    (1, N'María de los Ángeles', N'Portillo-Gómez', N'maria delos angeles', N'portillo gomez'),
    (2, N'Abdelrahman', N'Al-Omari', N'abdul rahman', N'al omari');

-- 3. The words that aren't in NameWord yet, with the default weight of 1:
--    word.SimplifiedWord() and Amphone.Encode(word)
--    delos, abdul and al are there already, with low weights.
INSERT INTO NameWord (Word, Simplified, PhoneticCode) VALUES
    (N'maria',    N'maria',   'MRA'),
    (N'angeles',  N'angeles', 'ANJLS'),
    (N'portillo', N'portilo', 'PRTLO'),
    (N'gomez',    N'gomes',   'KMSO'),
    (N'rahman',   N'ramen',   'RMNA'),
    (N'omari',    N'omery',   'AMRO');

-- 4. The words of each name, in order. NameType 1 is given, 2 is family.
INSERT INTO PersonNameToNameWord (PersonNameId, NameType, Position, NameWordId)
SELECT n.PersonNameId, n.NameType, n.Position, w.NameWordId
FROM (
    SELECT 1 AS PersonNameId, 1 AS NameType, 1 AS Position, N'maria' AS Word
    UNION ALL SELECT 1, 1, 2, N'delos'
    UNION ALL SELECT 1, 1, 3, N'angeles'
    UNION ALL SELECT 1, 2, 1, N'portillo'
    UNION ALL SELECT 1, 2, 2, N'gomez'
    UNION ALL SELECT 2, 1, 1, N'abdul'
    UNION ALL SELECT 2, 1, 2, N'rahman'
    UNION ALL SELECT 2, 2, 1, N'al'
    UNION ALL SELECT 2, 2, 2, N'omari'
) n
JOIN NameWord w ON w.Word = n.Word;

-- 5. The only name group with a word from the example (maria), from Data/namegroups.csv.
INSERT INTO SimplifiedNameGroup (MainSimplified, MemberSimplified, Similarity, Reason, Reviewed) VALUES
    (N'mary', N'maria',  0.85, 'Cultural', '2026-12-10'),
    (N'mary', N'moly',   0.70, 'Nickname', '2026-12-10'),
    (N'mary', N'poly',   0.60, 'Nickname', '2026-12-10'),
    (N'mary', N'miriam', 0.60, 'Cultural', '2026-12-10'),
    (N'mary', N'mariam', 0.60, 'Cultural', '2026-12-10');

-- 6. Each name's total weight: the sum of the weights of its words. Run this for a new name, and for
--    affected names after changing a word's weight. The names now have all their rows.
UPDATE PersonName SET NeedsUpdate = 0, TotalWeight = (
    SELECT COALESCE(SUM(w.Weight), 0)
    FROM PersonNameToNameWord nw
    JOIN NameWord w ON w.NameWordId = nw.NameWordId
    WHERE nw.PersonNameId = PersonName.PersonNameId);

-- 7. The number of people with each word. Nothing depends on it being exact, so running this a few times
--    a year is enough.
UPDATE NameWord SET Frequency = (
    SELECT COUNT(DISTINCT n.PersonId)
    FROM PersonNameToNameWord nw
    JOIN PersonName n ON n.PersonNameId = nw.PersonNameId
    WHERE nw.NameWordId = NameWord.NameWordId);

COMMIT;

