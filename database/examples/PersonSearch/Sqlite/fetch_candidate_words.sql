-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Fetches all tokenized NameWord rows for a batch of candidate PersonNameIds in a single query.
-- Uses PersonNameToNameWord's WITHOUT ROWID primary key (PersonNameId, NameType, Position) directly
-- without re-splitting candidate strings or triggering a TEMP B-TREE sort (each PersonNameId's rows
-- are already yielded in (NameType, Position) PK order).
-- Parameters:
--   @PersonNameIdsJson : JSON array of PersonNameId integers
SELECT pnnw.PersonNameId,
       pnnw.NameType,
       pnnw.Position,
       pnnw.NameWordId,
       nw.Word,
       nw.Simplified,
       nw.PhoneticCode,
       nw.Weight,
       nw.Frequency
FROM PersonNameToNameWord pnnw
JOIN NameWord nw ON nw.NameWordId = pnnw.NameWordId
WHERE pnnw.PersonNameId IN (SELECT CAST(value AS INTEGER) FROM json_each(@PersonNameIdsJson));

