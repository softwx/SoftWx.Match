-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Combined Pass-1 word expansion in a single database round-trip: Simplified matches (SourceKind = 2),
-- reviewed SimplifiedNameGroup target words (SourceKind = 3), and Amphone phonetic matches (SourceKind = 4).
-- QueryKey is the query word's simplified key for every SourceKind; QueryCode is its Amphone code (SourceKind = 4 only).
-- The phonetic part leaves out words with the query word's own simplified key: the Simplified part returns those, so
-- it relies on that part (taking out the phonetic part needs no change elsewhere in this query).
-- Parameters:
--   @SimplifiedKeysJson  : JSON array of query SimplifiedWord keys
--   @GroupQueryKeysJson  : JSON array of query SimplifiedWord keys to expand through groups ('[]' to skip)
--   @ReasonsJson         : JSON array of enabled SimplifiedNameGroup.Reason strings ('[]' to skip)
--   @PhoneticPairsJson   : JSON array of {"code", "key"} objects, one per query word: its Amphone code and its
--                          SimplifiedWord key ('[]' to skip); each key must also be in @SimplifiedKeysJson
WITH GroupTargets AS MATERIALIZED (
    SELECT QuerySimplified,
           TargetSimplified,
           MAX(Similarity) AS GroupSim
    FROM ReviewedSimplifiedNameGroupLink
    WHERE QuerySimplified IN (SELECT value FROM json_each(@GroupQueryKeysJson))
      AND Reason1 IN (SELECT value FROM json_each(@ReasonsJson))
      AND (Reason2 IS NULL OR Reason2 IN (SELECT value FROM json_each(@ReasonsJson)))
    GROUP BY QuerySimplified, TargetSimplified
),
PhoneticQueries AS (
    SELECT json_extract(value, '$.code') AS Code,
           json_extract(value, '$.key') AS QuerySimplified
    FROM json_each(@PhoneticPairsJson)
)
SELECT 2 AS SourceKind,
       nw.Simplified AS QueryKey,
       NULL AS QueryCode,
       1.0 AS GroupSim,
       nw.NameWordId,
       nw.Word,
       nw.Simplified,
       nw.Weight,
       nw.Frequency
FROM NameWord nw
WHERE nw.Simplified IN (SELECT value FROM json_each(@SimplifiedKeysJson))
UNION ALL
SELECT 3 AS SourceKind,
       gt.QuerySimplified AS QueryKey,
       NULL AS QueryCode,
       gt.GroupSim,
       nw.NameWordId,
       nw.Word,
       nw.Simplified,
       nw.Weight,
       nw.Frequency
FROM GroupTargets gt
JOIN NameWord nw ON nw.Simplified = gt.TargetSimplified
UNION ALL
SELECT 4 AS SourceKind,
       pq.QuerySimplified AS QueryKey,
       pq.Code AS QueryCode,
       1.0 AS GroupSim,
       nw.NameWordId,
       nw.Word,
       nw.Simplified,
       nw.Weight,
       nw.Frequency
FROM PhoneticQueries pq
JOIN NameWord nw ON nw.PhoneticCode = pq.Code
WHERE nw.PhoneticCode IS NOT NULL
  AND nw.Simplified <> pq.QuerySimplified;
