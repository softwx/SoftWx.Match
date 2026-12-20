-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Pass-2 pure-SQL name blocking with zero temp tables (uses json_each + CTEs).
-- Tracks each hit's candidate word position (NameType * 256 + Position) so a single stored word
-- can never satisfy two query slots (e.g., "John | John" or "Bill | William" against "John Miller").
-- Parameters:
--   @MatchWordsJson : JSON array of {id, slot, mask, weight, type, rare, fullFused}
--   @SplitPairsJson : JSON array of {left, right, slot, weight, type} (may be '[]')
--   @Tie            : same-NameType priority tiebreaker (e.g. 1e-6)
--   @MinSlots       : minimum distinct substantive slots & candidate positions required (2 for multi-word, 1 for single-word)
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
RawHits AS (
    SELECT pnnw.PersonNameId,
           mw.SlotId,
           (pnnw.NameType * 256) + pnnw.Position AS CandidatePos,
           mw.ChannelMask,
           mw.ChannelWeight + CASE WHEN pnnw.NameType = mw.QueryNameType THEN @Tie ELSE 0.0 END AS SlotScore,
           mw.IsRareSlot,
           mw.IsFullFused
    FROM MatchWord mw
    JOIN PersonNameToNameWord pnnw ON pnnw.NameWordId = mw.NameWordId
    UNION ALL
    SELECT p1.PersonNameId,
           sp.SlotId,
           (p1.NameType * 256) + p1.Position AS CandidatePos,
           17 AS ChannelMask, -- Exact (1) | SpacedFused (16)
           sp.ChannelWeight + CASE WHEN p1.NameType = sp.QueryNameType THEN @Tie ELSE 0.0 END AS SlotScore,
           0 AS IsRareSlot,
           0 AS IsFullFused
    FROM SplitPair sp
    JOIN PersonNameToNameWord p1 ON p1.NameWordId = sp.LeftWordId
    JOIN PersonNameToNameWord p2
      ON p2.PersonNameId = p1.PersonNameId
     AND p2.NameType = p1.NameType
     AND p2.Position = p1.Position + 1
     AND p2.NameWordId = sp.RightWordId
),
-- Pick the best-scoring hit per (PersonNameId, SlotId) deterministically, keeping its CandidatePos.
SlotRanked AS (
    SELECT PersonNameId,
           SlotId,
           CandidatePos,
           SlotScore,
           IsRareSlot,
           IsFullFused,
           ChannelMask,
           ROW_NUMBER() OVER (
               PARTITION BY PersonNameId, SlotId
               ORDER BY SlotScore DESC, CandidatePos ASC
           ) AS slotRn
    FROM RawHits
),
PerSlot AS (
    SELECT PersonNameId,
           SlotId,
           MAX(CASE WHEN slotRn = 1 THEN CandidatePos END) AS BestPos,
           MAX(SlotScore) AS BestSlotScore,
           MAX(IsRareSlot) AS IsRareSlot,
           MAX(IsFullFused) AS IsFullFused,
           MAX(CASE WHEN (ChannelMask & 1) <> 0 THEN 1 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 2) <> 0 THEN 2 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 4) <> 0 THEN 4 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 8) <> 0 THEN 8 ELSE 0 END)
         + MAX(CASE WHEN (ChannelMask & 16) <> 0 THEN 16 ELSE 0 END) AS SlotMask
    FROM SlotRanked
    GROUP BY PersonNameId, SlotId
),
PerName AS (
    SELECT PersonNameId,
           CASE WHEN MAX(IsFullFused) = 1 AND COUNT(DISTINCT BestPos) < @MinSlots THEN @MinSlots ELSE COUNT(DISTINCT BestPos) END AS MatchedSlots,
           SUM(BestSlotScore) AS PriorityScore,
           CASE WHEN COUNT(DISTINCT BestPos) < @MinSlots AND MAX(IsFullFused) = 0 AND MAX(IsRareSlot) = 1 THEN 1 ELSE 0 END AS UsedRare,
           MAX(CASE WHEN (SlotMask & 1) <> 0 THEN 1 ELSE 0 END)
         + MAX(CASE WHEN (SlotMask & 2) <> 0 THEN 2 ELSE 0 END)
         + MAX(CASE WHEN (SlotMask & 4) <> 0 THEN 4 ELSE 0 END)
         + MAX(CASE WHEN (SlotMask & 8) <> 0 THEN 8 ELSE 0 END)
         + MAX(CASE WHEN (SlotMask & 16) <> 0 THEN 16 ELSE 0 END) AS ChannelMask
    FROM PerSlot
    GROUP BY PersonNameId
    HAVING COUNT(DISTINCT BestPos) >= @MinSlots OR MAX(IsFullFused) = 1 OR MAX(IsRareSlot) = 1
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
