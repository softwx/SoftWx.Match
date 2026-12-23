// Copyright © 2026 Steve Hatchett
// SPDX-License-Identifier: MIT
// Released under the MIT License the text of which appears at the end of this file.
// <authors> Steve Hatchett

using System;
using System.Collections.Generic;
using SoftWx.Match.NameDatabase;

namespace SoftWx.Match.PersonSearch {
    /// <summary>The questions a search asks its database. Everything that depends on the kind of database is behind this
    /// interface, so searching another kind means writing one class like
    /// <see cref="Sqlite.SqliteSearchDatabase"/>.</summary>
    /// <remarks>
    /// <para>The methods only find and return stored rows. Deciding which words to look for, and scoring what is found,
    /// is up to <see cref="CandidateBlocker"/> and <see cref="CandidateScorer"/>.</para>
    /// <para>All comparisons of words and keys are exact (ordinal). An implementation must check that the database was
    /// built with the same settings as this program (<see cref="PersonNameDatabase.ValidateDatabaseInfo"/>).</para>
    /// </remarks>
    public interface ISearchDatabase {
        /// <summary>Finds stored words by their exact spelling.</summary>
        /// <param name="words">The standardized words to find.</param>
        /// <returns>The words that are stored, by <see cref="NameWordRow.Word"/>.</returns>
        Dictionary<string, NameWordRow> FindWords(IReadOnlyCollection<string> words);

        /// <summary>Finds stored words related to the search's words by simplified key, reviewed name group, or phonetic
        /// code.</summary>
        /// <param name="simplifiedKeys">The simplified keys to match.</param>
        /// <param name="groupKeys">The simplified keys to follow through reviewed name groups.</param>
        /// <param name="groupReasons">The name-group reasons to follow. A member-to-member link is followed only if both
        /// of its reasons are listed.</param>
        /// <param name="phoneticQueries">The phonetic code and simplified key of each word to match by sound. The matches
        /// leave out words with that same simplified key, so the key must also be in
        /// <paramref name="simplifiedKeys"/>.</param>
        /// <returns>The words found in each of the three ways.</returns>
        ExpandedWords ExpandWords(
            IReadOnlyCollection<string> simplifiedKeys,
            IReadOnlyCollection<string> groupKeys,
            IReadOnlyCollection<string> groupReasons,
            IReadOnlyCollection<(string Code, string Simplified)> phoneticQueries);

        /// <summary>Finds the people born on any of the given dates.</summary>
        /// <param name="birthdates">The birthdates to find.</param>
        /// <param name="nameWordIds">When not <see langword="null"/>, only people with at least one of these words in any
        /// of their names are returned, except those born on <paramref name="exactBirthdate"/>.</param>
        /// <param name="exactBirthdate">The one of <paramref name="birthdates"/> whose people are all returned, whatever
        /// their names.</param>
        /// <returns>The people in <c>PersonId</c> order, each with all their names in <c>PersonNameId</c> order.</returns>
        List<BirthdatePerson> FindPeopleByBirthdate(
            IReadOnlyCollection<DateOnly> birthdates,
            IReadOnlyCollection<int>? nameWordIds,
            DateOnly exactBirthdate);

        /// <summary>Finds the people whose names best match the words of a name-only search.</summary>
        /// <remarks>
        /// <para>Each substantive word of the search is a slot. A name qualifies by matching at least
        /// <paramref name="minSlots"/> slots with that many different words of its own, or by matching any word marked
        /// <see cref="NameWordMatch.IsRareSlot"/> or <see cref="NameWordMatch.IsFullFused"/>.</para>
        /// <para>A name's priority is the sum of its best weight in each slot. A person's priority is that of their best
        /// name.</para>
        /// </remarks>
        /// <param name="wordMatches">The stored words that match a slot.</param>
        /// <param name="splitMatches">The pairs of stored words that match a slot when they are next to each other in the
        /// same field.</param>
        /// <param name="minSlots">How many slots a name must match, 1 or 2.</param>
        /// <param name="sameFieldBonus">A small amount added to a match's weight when the word is in the same field
        /// (given or family) as in the search.</param>
        /// <param name="maxPeople">The most people to return.</param>
        /// <returns>The people with the highest priority, highest first and then in <c>PersonId</c> order, each with their
        /// best name first.</returns>
        List<NameMatchPerson> FindPeopleByNameWords(
            IReadOnlyCollection<NameWordMatch> wordMatches,
            IReadOnlyCollection<SplitWordMatch> splitMatches,
            int minSlots,
            double sameFieldBonus,
            int maxPeople);

        /// <summary>Gets the words of the given names.</summary>
        /// <param name="personNameIds">The <c>PersonNameId</c> values of the names.</param>
        /// <returns>The words of each name by <c>PersonNameId</c>, in the order they appear in each field. Names with no
        /// words are left out.</returns>
        Dictionary<int, (List<NameWord> Given, List<NameWord> Family)> GetNameWords(IReadOnlyCollection<int> personNameIds);

        /// <summary>Gets the reviewed name-group links from the given simplified keys, in the form
        /// <see cref="WordSimilarityScorer"/> takes.</summary>
        /// <param name="querySimplifiedKeys">The simplified keys of the search's words.</param>
        /// <param name="groupReasons">The name-group reasons to use.</param>
        /// <returns>The most similar link for each pair of query key and candidate key.</returns>
        Dictionary<(string QuerySimplified, string CandidateSimplified), GroupLink> GetGroupLinks(
            IReadOnlyCollection<string> querySimplifiedKeys,
            IReadOnlyCollection<string> groupReasons);
    }

    /// <summary>One stored word: a row of the <c>NameWord</c> table.</summary>
    /// <param name="Id">The <c>NameWordId</c>.</param>
    /// <param name="Word">The standardized word.</param>
    /// <param name="Simplified">The word's simplified key.</param>
    /// <param name="Weight">How much the word counts in a name.</param>
    /// <param name="Frequency">How many times the word is used in names.</param>
    /// <param name="PhoneticCode">The word's phonetic code, or <see langword="null"/> if it has none or it wasn't
    /// asked for (only <see cref="ISearchDatabase.FindWords"/> returns it).</param>
    public sealed record NameWordRow(
        int Id,
        string Word,
        string Simplified,
        double Weight,
        int Frequency,
        string? PhoneticCode = null);

    /// <summary>The related words found by <see cref="ISearchDatabase.ExpandWords"/>.</summary>
    /// <param name="BySimplified">The words with each simplified key.</param>
    /// <param name="ByGroupKey">The words each simplified key is linked to by a name group, with the link's
    /// similarity.</param>
    /// <param name="ByPhoneticQuery">The words with each phonetic code, except those with the same simplified
    /// key.</param>
    public sealed record ExpandedWords(
        Dictionary<string, List<NameWordRow>> BySimplified,
        Dictionary<string, List<(NameWordRow Row, double GroupSim)>> ByGroupKey,
        Dictionary<(string Code, string Simplified), List<NameWordRow>> ByPhoneticQuery);

    /// <summary>A stored word that matches one slot (substantive word) of a name-only search.</summary>
    /// <param name="NameWordId">The stored word.</param>
    /// <param name="SlotId">The slot it matches, counting from 0.</param>
    /// <param name="Channels">The ways it matches.</param>
    /// <param name="Weight">How well it matches, used to rank people.</param>
    /// <param name="QueryNameType">The field of the search the slot's word is in.</param>
    /// <param name="IsRareSlot">Whether the slot's word is rare enough that matching it alone is enough.</param>
    /// <param name="IsFullFused">Whether the word matches both words of a two-word search joined together, so that
    /// matching it alone is enough.</param>
    public readonly record struct NameWordMatch(
        int NameWordId,
        int SlotId,
        NameBlockingChannels Channels,
        double Weight,
        NameType QueryNameType,
        bool IsRareSlot,
        bool IsFullFused);

    /// <summary>A pair of stored words that, side by side in a name, match one slot of a name-only search, such as
    /// <c>mary ann</c> for <c>maryann</c>.</summary>
    /// <param name="LeftWordId">The first stored word.</param>
    /// <param name="RightWordId">The stored word right after it.</param>
    /// <param name="SlotId">The slot the pair matches, counting from 0.</param>
    /// <param name="Weight">How well the pair matches, used to rank people.</param>
    /// <param name="QueryNameType">The field of the search the slot's word is in.</param>
    public readonly record struct SplitWordMatch(
        int LeftWordId,
        int RightWordId,
        int SlotId,
        double Weight,
        NameType QueryNameType);

    /// <summary>A person found by <see cref="ISearchDatabase.FindPeopleByBirthdate"/>.</summary>
    /// <param name="PersonId">The person.</param>
    /// <param name="Birthdate">Their birthdate.</param>
    /// <param name="Names">All their names, at least one.</param>
    public sealed record BirthdatePerson(int PersonId, DateOnly Birthdate, List<CandidateName> Names);

    /// <summary>A person found by <see cref="ISearchDatabase.FindPeopleByNameWords"/>.</summary>
    /// <param name="PersonId">The person.</param>
    /// <param name="Birthdate">Their birthdate, or <see langword="null"/> if it isn't known.</param>
    /// <param name="Names">All their names, at least one, with the best match first.</param>
    /// <param name="MatchedSlots">How many slots the best name matches.</param>
    /// <param name="Channels">The ways the best name matches.</param>
    /// <param name="UsedRareWord">Whether the best name qualified only because of a rare word.</param>
    /// <param name="Priority">The best name's priority.</param>
    public sealed record NameMatchPerson(
        int PersonId,
        DateOnly? Birthdate,
        List<CandidateName> Names,
        int MatchedSlots,
        NameBlockingChannels Channels,
        bool UsedRareWord,
        double Priority);
}
/*
Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.
*/

