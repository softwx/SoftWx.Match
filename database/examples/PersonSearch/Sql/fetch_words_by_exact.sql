-- Copyright © 2026 Steve Hatchett
-- SPDX-License-Identifier: MIT
--
-- Fetches NameWord rows matching exact standardized words via UX_NameWord_Word.
-- Parameters:
--   @WordsJson : JSON array of standardized words
SELECT NameWordId, Word, Simplified, Weight, Frequency
FROM NameWord
WHERE Word IN (SELECT value FROM json_each(@WordsJson));

