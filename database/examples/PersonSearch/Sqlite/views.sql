-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Search helper views for the SQLite person-matching examples. PersonBuilder adds them to the databases it creates;
-- SqliteSearchDatabase adds them as temporary views to databases that lack them.

-- Expands reviewed SimplifiedNameGroup rows into directed 1-hop (Main <-> Member) and 2-hop
-- (Member <-> Member through a shared Main) links so queries can filter by both edges' Reason
-- without repeating CTE boilerplate. Queries SimplifiedNameGroup directly (not SimplifiedNameGroupKey)
-- because SimplifiedNameGroupKey aggregates MAX(Reviewed) per group and omits per-edge Reason.
CREATE VIEW IF NOT EXISTS ReviewedSimplifiedNameGroupLink AS
SELECT MainSimplified AS QuerySimplified,
       MemberSimplified AS TargetSimplified,
       Similarity,
       Reason AS Reason1,
       NULL AS Reason2
FROM SimplifiedNameGroup
WHERE Reviewed IS NOT NULL
UNION ALL
SELECT MemberSimplified AS QuerySimplified,
       MainSimplified AS TargetSimplified,
       Similarity,
       Reason AS Reason1,
       NULL AS Reason2
FROM SimplifiedNameGroup
WHERE Reviewed IS NOT NULL
UNION ALL
SELECT g1.MemberSimplified AS QuerySimplified,
       g2.MemberSimplified AS TargetSimplified,
       g1.Similarity * g2.Similarity AS Similarity,
       g1.Reason AS Reason1,
       g2.Reason AS Reason2
FROM SimplifiedNameGroup g1
JOIN SimplifiedNameGroup g2
  ON g2.MainSimplified = g1.MainSimplified
 AND g2.MemberSimplified <> g1.MemberSimplified
WHERE g1.Reviewed IS NOT NULL
  AND g2.Reviewed IS NOT NULL;

-- Flattened read-only inspection view joining each Person and PersonName to its tokenized NameWord rows.
CREATE VIEW IF NOT EXISTS PersonNameWordDetail AS
SELECT p.PersonId,
       p.Birthdate,
       pn.PersonNameId,
       pn.GivenNames,
       pn.FamilyNames,
       pn.StandardizedGivenNames,
       pn.StandardizedFamilyNames,
       pn.TotalWeight,
       pnnw.NameType,
       pnnw.Position,
       nw.NameWordId,
       nw.Word,
       nw.Simplified,
       nw.PhoneticCode,
       nw.Weight AS WordWeight,
       nw.Frequency AS WordFrequency
FROM Person p
JOIN PersonName pn ON pn.PersonId = p.PersonId
JOIN PersonNameToNameWord pnnw ON pnnw.PersonNameId = pn.PersonNameId
JOIN NameWord nw ON nw.NameWordId = pnnw.NameWordId;

