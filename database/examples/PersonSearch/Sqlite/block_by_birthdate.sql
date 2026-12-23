-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Birthdate blocking using partial index IX_Person_Birthdate (WHERE Birthdate IS NOT NULL).
-- When @MatchWordIdsJson is non-NULL, people born on a fuzzy variant date must share at least one word
-- matching the query via Exact, Simplified, Reviewed Group, or Amphone. People born on @ExactDate are all
-- returned, because with an exact birthdate even a badly misspelled name can score high enough to be a
-- possible match. MatchIds is materialized once
-- at the top level so the JSON list is never re-parsed per candidate person, and unary + on
-- pnnw.NameWordId suppresses IX_PersonNameToNameWord_NameWordId so SQLite seeks pnnw by its
-- PRIMARY KEY (PersonNameId=?) (~3 words/person) instead of probing every MatchIds entry per person.
-- Parameters:
--   @DatesJson        : JSON array of 'YYYY-MM-DD' date strings (exact + valid fuzzy variants)
--   @ExactDate        : the 'YYYY-MM-DD' date in @DatesJson that was searched for
--   @MatchWordIdsJson : JSON array of NameWordId integers, or NULL when no name was entered
WITH MatchIds AS MATERIALIZED (
    SELECT DISTINCT CAST(value AS INTEGER) AS NameWordId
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
      OR p.Birthdate = @ExactDate
      OR EXISTS (
          SELECT 1
          FROM PersonName pn2
          JOIN PersonNameToNameWord pnnw ON pnnw.PersonNameId = pn2.PersonNameId
          JOIN MatchIds m ON m.NameWordId = +pnnw.NameWordId
          WHERE pn2.PersonId = p.PersonId
      )
  )
ORDER BY p.PersonId, pn.PersonNameId;
