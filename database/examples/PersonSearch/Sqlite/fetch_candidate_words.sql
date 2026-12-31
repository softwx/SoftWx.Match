-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Fetches all the words of a batch of candidate names in a single query, in the order they appear in each name.
-- That is the order of PersonNameToNameWord's WITHOUT ROWID primary key, so SQLite doesn't need to sort them.
-- Parameters:
--   @PersonNameIdsJson : JSON array of PersonNameId integers
SELECT pnnw.PersonNameId,
       pnnw.NameType,
       pnnw.NameWordId,
       nw.Word,
       nw.Simplified,
       nw.PhoneticCode,
       nw.Weight,
       nw.Frequency
FROM PersonNameToNameWord pnnw
JOIN NameWord nw ON nw.NameWordId = pnnw.NameWordId
WHERE pnnw.PersonNameId IN (SELECT CAST(value AS INTEGER) FROM json_each(@PersonNameIdsJson))
ORDER BY pnnw.PersonNameId, pnnw.NameType, pnnw.Position;
