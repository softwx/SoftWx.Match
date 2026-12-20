-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Birthdate blocking using partial index IX_Person_Birthdate (WHERE Birthdate IS NOT NULL).
-- When @MatchWordIdsJson is non-NULL, requires the person to share at least one word matching
-- the query via Exact, Simplified, Reviewed Group, or Amphone. MatchIds is materialized once
-- at the top level so the JSON list is never re-parsed per candidate person.
-- Parameters:
--   @DatesJson        : JSON array of 'YYYY-MM-DD' date strings (exact + valid fuzzy variants)
--   @MatchWordIdsJson : JSON array of NameWordId integers, or NULL when no name was entered
WITH MatchIds AS MATERIALIZED (
    SELECT CAST(value AS INTEGER) AS NameWordId
    FROM json_each(COALESCE(@MatchWordIdsJson, '[]'))
)
SELECT p.PersonId,
       p.Birthdate,
       pn.PersonNameId,
       pn.GivenNames,
       pn.FamilyNames,
       pn.StandardizedGivenNames,
       pn.StandardizedFamilyNames,
       pn.TotalWeight
FROM Person p
JOIN PersonName pn ON pn.PersonId = p.PersonId
WHERE p.Birthdate IS NOT NULL
  AND p.Birthdate IN (SELECT value FROM json_each(@DatesJson))
  AND (
      @MatchWordIdsJson IS NULL
      OR EXISTS (
          SELECT 1
          FROM PersonName pn2
          JOIN PersonNameToNameWord pnnw ON pnnw.PersonNameId = pn2.PersonNameId
          WHERE pn2.PersonId = p.PersonId
            AND pnnw.NameWordId IN (SELECT NameWordId FROM MatchIds)
      )
  )
ORDER BY p.PersonId, pn.PersonNameId;
