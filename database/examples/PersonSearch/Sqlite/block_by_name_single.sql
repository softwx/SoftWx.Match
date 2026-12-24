-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Finds the people whose names match the only word of a search, best first. It gives the same results as
-- block_by_name.sql with one slot, but is simpler and faster because there are no slots to tell apart.
-- Parameters:
--   @MatchWordsJson : JSON array of {id, slot, weight, type, rare, fullFused} (slot, rare, and fullFused are unused in single-slot mode)
--   @SplitPairsJson : JSON array of {left, right, slot, weight, type} (may be '[]'; slot is unused in single-slot mode)
--   @Tie            : same-NameType priority tiebreaker (e.g. 1e-6)
--   @LimitPlusOne   : MaxNameCandidates + 1 (detects truncation in a single pass)
WITH MatchWord AS MATERIALIZED (
    SELECT CAST(json_extract(value, '$.id') AS INTEGER) AS NameWordId,
           CAST(json_extract(value, '$.weight') AS REAL) AS ChannelWeight,
           CAST(json_extract(value, '$.type') AS INTEGER) AS QueryNameType
    FROM json_each(@MatchWordsJson)
),
SplitPair AS MATERIALIZED (
    SELECT CAST(json_extract(value, '$.left') AS INTEGER) AS LeftWordId,
           CAST(json_extract(value, '$.right') AS INTEGER) AS RightWordId,
           CAST(json_extract(value, '$.weight') AS REAL) AS ChannelWeight,
           CAST(json_extract(value, '$.type') AS INTEGER) AS QueryNameType
    FROM json_each(@SplitPairsJson)
),
PerName AS (
    SELECT PersonNameId,
           1 AS MatchedSlots,
           MAX(SlotScore) AS PriorityScore,
           0 AS UsedRare
    FROM (
        SELECT pnnw.PersonNameId,
               mw.ChannelWeight + CASE WHEN pnnw.NameType = mw.QueryNameType THEN @Tie ELSE 0.0 END AS SlotScore
        FROM MatchWord mw
        JOIN PersonNameToNameWord pnnw ON pnnw.NameWordId = mw.NameWordId
        UNION ALL
        SELECT p1.PersonNameId,
               sp.ChannelWeight + CASE WHEN p1.NameType = sp.QueryNameType THEN @Tie ELSE 0.0 END AS SlotScore
        FROM SplitPair sp
        JOIN PersonNameToNameWord p1 ON p1.NameWordId = sp.LeftWordId
        JOIN PersonNameToNameWord p2
          ON p2.PersonNameId = p1.PersonNameId
         AND p2.NameType = p1.NameType
         AND p2.Position = p1.Position + 1
         AND p2.NameWordId = sp.RightWordId
    )
    GROUP BY PersonNameId
),
RankedPeople AS (
    SELECT pn.PersonId,
           pn.PersonNameId AS BestPersonNameId,
           agg.MatchedSlots,
           agg.UsedRare,
           agg.PriorityScore,
           ROW_NUMBER() OVER (
               PARTITION BY pn.PersonId
               ORDER BY agg.PriorityScore DESC, pn.PersonNameId ASC
           ) AS rn
    FROM PerName agg
    JOIN PersonName pn ON pn.PersonNameId = agg.PersonNameId
),
Winners AS MATERIALIZED (
    SELECT PersonId, BestPersonNameId, MatchedSlots, UsedRare, PriorityScore
    FROM RankedPeople
    WHERE rn = 1
    ORDER BY PriorityScore DESC, PersonId ASC
    LIMIT @LimitPlusOne
)
SELECT w.PersonId,
       p.Birthdate,
       w.BestPersonNameId,
       w.MatchedSlots,
       w.UsedRare,
       w.PriorityScore,
       pn.PersonNameId,
       pn.GivenNames,
       pn.FamilyNames,
       pn.StandardizedGivenNames,
       pn.StandardizedFamilyNames,
       pn.TotalWeight
FROM Winners w
JOIN Person p ON p.PersonId = w.PersonId
JOIN PersonName pn ON pn.PersonId = w.PersonId
ORDER BY w.PriorityScore DESC, w.PersonId ASC,
         CASE WHEN pn.PersonNameId = w.BestPersonNameId THEN 0 ELSE 1 END,
         pn.PersonNameId ASC;

