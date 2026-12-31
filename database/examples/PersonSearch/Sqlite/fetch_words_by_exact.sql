-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Fetches NameWord rows matching exact standardized words via UX_NameWord_Word.
-- Includes PhoneticCode so that both Stage 1 (blocking) and Stage 2 (scoring) can use this query.
-- Parameters:
--   @WordsJson : JSON array of standardized words
SELECT NameWordId, Word, Simplified, Weight, Frequency, PhoneticCode
FROM NameWord
WHERE Word IN (SELECT value FROM json_each(@WordsJson));
