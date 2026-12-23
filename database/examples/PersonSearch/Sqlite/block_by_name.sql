-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Pass-2 pure-SQL name blocking with zero temp tables (uses json_each + CTEs).
-- Uses a narrow QualifyingNames pre-filter (single GROUP BY PersonNameId) to discard ~98% of
-- single-slot hits before running PerSlot / DistinctPos / PerName, then re-joins only qualifying
-- PersonNameIds via pnnw's PRIMARY KEY (PersonNameId=?) with unary + on NameWordId so SQLite
-- probes the small MatchWord / SplitPair tables via automatic covering indexes.
-- Tracks each hit's candidate word position (NameType * 256 + Position) so a single stored word
-- can never satisfy two query slots (e.g., "John | John" or "Bill | William" against "John Miller").
-- Parameters:
--   @MatchWordsJson : JSON array of {id, slot, mask, weight, type, rare, fullFused}
--   @SplitPairsJson : JSON array of {left, right, slot, weight, type} (may be '[]')
--   @Tie            : same-NameType priority tiebreaker (e.g. 1e-6)
--   @MinSlots       : minimum distinct substantive slots & candidate positions required (2 for multi-word; single-slot queries use block_by_name_single.sql, though @MinSlots = 1 remains supported)
--   @LimitPlusOne   : MaxNameCandidates + 1 (detects truncation in a single pass)
WITH MatchWord AS MATERIALIZED (
    SELECT CAST(json_extract(value, '$.id') AS INTEGER) AS NameWordId,
           CAST(json_extract(value, '$.slot') AS INTEGER) AS SlotId,
           CAST(json_extract(value, '$.mask') AS INTEGER) AS ChannelMask,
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
           mw.ChannelMask,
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
           17 AS ChannelMask, -- Exact (1) | SpacedFused (16)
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
-- Aggregate the best score and channels per (PersonNameId, SlotId) directly without a window sort.
PerSlot AS (
    SELECT PersonNameId,
           SlotId,
           MAX(SlotScore) AS BestSlotScore,
           MAX(IsRareSlot) AS IsRareSlot,
           MAX(IsFullFused) AS IsFullFused,
           MAX(CASE WHEN (ChannelMask & 1) <> 0 THEN 1 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 2) <> 0 THEN 2 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 4) <> 0 THEN 4 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 8) <> 0 THEN 8 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 16) <> 0 THEN 16 ELSE 0 END) AS SlotMask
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
           END AS UsedRare,
           MAX(CASE WHEN (ps.SlotMask & 1) <> 0 THEN 1 ELSE 0 END)
         + MAX(CASE WHEN (ps.SlotMask & 2) <> 0 THEN 2 ELSE 0 END)
         + MAX(CASE WHEN (ps.SlotMask & 4) <> 0 THEN 4 ELSE 0 END)
         + MAX(CASE WHEN (ps.SlotMask & 8) <> 0 THEN 8 ELSE 0 END)
         + MAX(CASE WHEN (ps.SlotMask & 16) <> 0 THEN 16 ELSE 0 END) AS ChannelMask
    FROM PerSlot ps
    JOIN DistinctPos dp ON dp.PersonNameId = ps.PersonNameId
    GROUP BY ps.PersonNameId, dp.PosCount
    HAVING MIN(COUNT(*), dp.PosCount) >= @MinSlots OR MAX(ps.IsFullFused) = 1 OR MAX(ps.IsRareSlot) = 1
),
RankedPeople AS (
    SELECT pn.PersonId,
           pn.PersonNameId AS BestPersonNameId,
           agg.MatchedSlots,
           agg.ChannelMask,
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
    SELECT PersonId, BestPersonNameId, MatchedSlots, ChannelMask, UsedRare, PriorityScore
    FROM RankedPeople
    WHERE rn = 1
    ORDER BY PriorityScore DESC, PersonId ASC
    LIMIT @LimitPlusOne
)
SELECT w.PersonId,
       p.Birthdate,
       w.BestPersonNameId,
       w.MatchedSlots,
       w.ChannelMask,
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
