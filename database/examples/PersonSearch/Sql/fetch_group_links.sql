-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Fetches reviewed 1-hop and 2-hop SimplifiedNameGroup links for the query's distinct Simplified keys,
-- filtered by enabled Reason categories, with deterministic tie-breaking (highest Similarity, then
-- 1-hop over 2-hop, then alphabetical Reason).
-- Parameters:
--   @QueryKeysJson : JSON array of query SimplifiedWord keys
--   @ReasonsJson   : JSON array of enabled SimplifiedNameGroup.Reason strings
WITH Ranked AS (
    SELECT QuerySimplified,
           TargetSimplified,
           Similarity,
           CASE
               WHEN Reason2 IS NULL OR Reason1 = Reason2 THEN Reason1
               ELSE 'Group'
           END AS ReasonLabel,
           ROW_NUMBER() OVER (
               PARTITION BY QuerySimplified, TargetSimplified
               ORDER BY Similarity DESC,
                        CASE WHEN Reason2 IS NULL THEN 0 ELSE 1 END ASC,
                        Reason1 ASC,
                        Reason2 ASC
           ) AS rn
    FROM ReviewedSimplifiedNameGroupLink
    WHERE QuerySimplified IN (SELECT value FROM json_each(@QueryKeysJson))
      AND Reason1 IN (SELECT value FROM json_each(@ReasonsJson))
      AND (Reason2 IS NULL OR Reason2 IN (SELECT value FROM json_each(@ReasonsJson)))
)
SELECT QuerySimplified,
       TargetSimplified,
       Similarity,
       ReasonLabel
FROM Ranked
WHERE rn = 1;

