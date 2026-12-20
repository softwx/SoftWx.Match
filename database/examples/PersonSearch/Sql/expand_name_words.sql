-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Combined Pass-1 word expansion: fetches Simplified matches (SourceKind = 2), reviewed
-- SimplifiedNameGroup target words (SourceKind = 3), and per-code-capped Amphone phonetic matches
-- (SourceKind = 4, ordered by Frequency DESC per code) in a single database round-trip.
-- Parameters:
--   @SimplifiedKeysJson      : JSON array of query SimplifiedWord keys
--   @GroupQueryKeysJson      : JSON array of query SimplifiedWord keys to expand through groups ('[]' to skip)
--   @ReasonsJson             : JSON array of enabled SimplifiedNameGroup.Reason strings ('[]' to skip)
--   @PhoneticCodesJson       : JSON array of non-empty Amphone codes ('[]' to skip)
--   @MaxPhoneticRowsPerCode  : per-code safety cap on returned phonetic rows
WITH GroupTargets AS MATERIALIZED (
    SELECT QuerySimplified,
           TargetSimplified,
           MAX(Similarity) AS GroupSim
    FROM ReviewedSimplifiedNameGroupLink
    WHERE QuerySimplified IN (SELECT value FROM json_each(@GroupQueryKeysJson))
      AND Reason1 IN (SELECT value FROM json_each(@ReasonsJson))
      AND (Reason2 IS NULL OR Reason2 IN (SELECT value FROM json_each(@ReasonsJson)))
    GROUP BY QuerySimplified, TargetSimplified
)
SELECT 2 AS SourceKind,
       nw.Simplified AS QueryKey,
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
       p.PhoneticCode AS QueryKey,
       1.0 AS GroupSim,
       p.NameWordId,
       p.Word,
       p.Simplified,
       p.Weight,
       p.Frequency
FROM (
    SELECT NameWordId,
           Word,
           Simplified,
           PhoneticCode,
           Weight,
           Frequency,
           ROW_NUMBER() OVER (
               PARTITION BY PhoneticCode
               ORDER BY Frequency DESC, NameWordId ASC
           ) AS rn
    FROM NameWord
    WHERE PhoneticCode IS NOT NULL
      AND PhoneticCode IN (SELECT value FROM json_each(@PhoneticCodesJson))
) p
WHERE p.rn <= @MaxPhoneticRowsPerCode;
