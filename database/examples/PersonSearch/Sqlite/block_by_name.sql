-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Finds the people whose names match at least @MinSlots of the search's words, or one rare word, best first.
-- QualifyingNames comes first because most names match only one word, and dropping those early keeps the rest
-- fast. The names left are joined again through the primary key of PersonNameToNameWord. The unary + on
-- NameWordId keeps SQLite from starting with its index on that column instead.
-- CandidatePos is a stored word's place in the name, one number for both fields (Position is at most 255). It
-- keeps one stored word from matching two slots, such as "John | John" or "Bill | William" against "John Miller".
-- Parameters:
--   @MatchWordsJson : JSON array of {id, slot, weight, type, rare, fullFused}
--   @SplitPairsJson : JSON array of {left, right, slot, weight, type} (may be '[]')
--   @Tie            : same-NameType priority tiebreaker (e.g. 1e-6)
--   @MinSlots       : minimum distinct substantive slots & candidate positions required (2 for multi-word; single-slot queries use block_by_name_single.sql, though @MinSlots = 1 remains supported)
--   @LimitPlusOne   : MaxNameCandidates + 1 (detects truncation in a single pass)
WITH MatchWord AS MATERIALIZED (
    SELECT CAST(json_extract(value, '$.id') AS INTEGER) AS NameWordId,
           CAST(json_extract(value, '$.slot') AS INTEGER) AS SlotId,
           CAST(json_extract(value, '$.weight') AS REAL) AS ChannelWeight,
           CAST(json_extract(value, '$.type') AS INTEGER) AS QueryNameType,
           CAST(json_extract(value, '$.rare') AS INTEGER) AS IsRareSlot,
           CAST(json_extract(value, '$.fullFused') AS INTEGER) AS IsFullFused
    FROM json_each(@MatchWordsJson)
),
SplitPair AS MATERIALIZED (
    SELECT CAST(json_extract(value, '$.left') AS INTEGER) AS LeftWordId,
           CAST(json_extract(value, '$.right') AS INTEGER) AS RightWordId,
           CAST(json_extract(value, '$.slot') AS INTEGER) AS SlotId,
           CAST(json_extract(value, '$.weight') AS REAL) AS ChannelWeight,
           CAST(json_extract(value, '$.type') AS INTEGER) AS QueryNameType
    FROM json_each(@SplitPairsJson)
),
-- Narrow pre-filter: for @MinSlots = 2, a 1-to-1 match of size >= 2 exists iff distinct SlotIds >= 2
-- and distinct CandidatePos >= 2, which holds iff MIN(SlotId) < MAX(SlotId) and MIN(CandidatePos) < MAX(CandidatePos).
QualifyingNames AS MATERIALIZED (
    SELECT PersonNameId
    FROM (
        SELECT pnnw.PersonNameId,
               mw.SlotId,
               (pnnw.NameType * 256) + pnnw.Position AS CandidatePos,
               mw.IsRareSlot,
               mw.IsFullFused
        FROM MatchWord mw
        JOIN PersonNameToNameWord pnnw ON pnnw.NameWordId = mw.NameWordId
        UNION ALL
        SELECT p1.PersonNameId,
               sp.SlotId,
               (p1.NameType * 256) + p1.Position AS CandidatePos,
               0 AS IsRareSlot,
               0 AS IsFullFused
        FROM SplitPair sp
        JOIN PersonNameToNameWord p1 ON p1.NameWordId = sp.LeftWordId
        JOIN PersonNameToNameWord p2
          ON p2.PersonNameId = p1.PersonNameId
         AND p2.NameType = p1.NameType
         AND p2.Position = p1.Position + 1
         AND p2.NameWordId = sp.RightWordId
    )
    GROUP BY PersonNameId
    HAVING (@MinSlots <= 1)
        OR (MIN(SlotId) < MAX(SlotId) AND MIN(CandidatePos) < MAX(CandidatePos))
        OR MAX(IsFullFused) = 1
        OR MAX(IsRareSlot) = 1
),
RawHits AS MATERIALIZED (
    SELECT pnnw.PersonNameId,
           mw.SlotId,
           (pnnw.NameType * 256) + pnnw.Position AS CandidatePos,
           mw.ChannelWeight + CASE WHEN pnnw.NameType = mw.QueryNameType THEN @Tie ELSE 0.0 END AS SlotScore,
           mw.IsRareSlot,
           mw.IsFullFused
    FROM QualifyingNames qn
    CROSS JOIN PersonNameToNameWord pnnw ON pnnw.PersonNameId = qn.PersonNameId
    CROSS JOIN MatchWord mw ON mw.NameWordId = +pnnw.NameWordId
    UNION ALL
    SELECT p1.PersonNameId,
           sp.SlotId,
           (p1.NameType * 256) + p1.Position AS CandidatePos,
           sp.ChannelWeight + CASE WHEN p1.NameType = sp.QueryNameType THEN @Tie ELSE 0.0 END AS SlotScore,
           0 AS IsRareSlot,
           0 AS IsFullFused
    FROM QualifyingNames qn
    CROSS JOIN PersonNameToNameWord p1 ON p1.PersonNameId = qn.PersonNameId
    CROSS JOIN SplitPair sp ON sp.LeftWordId = +p1.NameWordId
    CROSS JOIN PersonNameToNameWord p2
      ON p2.PersonNameId = p1.PersonNameId
     AND p2.NameType = p1.NameType
     AND p2.Position = p1.Position + 1
     AND p2.NameWordId = sp.RightWordId
),
-- The best score for each slot of each name.
PerSlot AS (
    SELECT PersonNameId,
           SlotId,
           MAX(SlotScore) AS BestSlotScore,
           MAX(IsRareSlot) AS IsRareSlot,
           MAX(IsFullFused) AS IsFullFused
    FROM RawHits
    GROUP BY PersonNameId, SlotId
),
-- Count distinct matched candidate word positions per PersonNameId across all RawHits.
-- For @MinSlots <= 2, a valid 1-to-1 matching of size >= 2 exists iff both distinct SlotIds >= 2
-- and distinct CandidatePos >= 2 (rejecting "John | John" against "John Miller" while accepting
-- tied repeated words like "Gonzales Gonzalez" against "Gonzalez Gonzalez").
DistinctPos AS (
    SELECT PersonNameId,
           COUNT(DISTINCT CandidatePos) AS PosCount
    FROM RawHits
    GROUP BY PersonNameId
),
PerName AS (
    SELECT ps.PersonNameId,
           CASE
               WHEN MAX(ps.IsFullFused) = 1 AND MIN(COUNT(*), dp.PosCount) < @MinSlots THEN @MinSlots
               ELSE MIN(COUNT(*), dp.PosCount)
           END AS MatchedSlots,
           SUM(ps.BestSlotScore) AS PriorityScore,
           CASE
               WHEN MIN(COUNT(*), dp.PosCount) < @MinSlots AND MAX(ps.IsFullFused) = 0 AND MAX(ps.IsRareSlot) = 1 THEN 1
               ELSE 0
           END AS UsedRare
    FROM PerSlot ps
    JOIN DistinctPos dp ON dp.PersonNameId = ps.PersonNameId
    GROUP BY ps.PersonNameId, dp.PosCount
    HAVING MIN(COUNT(*), dp.PosCount) >= @MinSlots OR MAX(ps.IsFullFused) = 1 OR MAX(ps.IsRareSlot) = 1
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
