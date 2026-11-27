// Lily# - Music notation compiler
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Text;

namespace LilySharp.Core.Music;

/// <summary>
/// What a JAPANESE voice sings for a syllable as sung (its reading applied, <see cref="LyricReading"/>):
/// kana as it is, and the words a Japanese song sings in Latin letters — <c>Ah</c>, <c>Oh~yeah</c>,
/// <c>baby</c> — as the kana of a small table (<c>あぁ</c>, <c>おぅいぇー</c>, <c>べいびー</c>); null
/// when a voice that sings kana cannot sing it. Orecchiante's request 29 (2026-11-27, owner: "Ah
/// failed the singing voice — let the voice side sing it, rather than the .lys write a reading").
/// LILYSHARP-OWN: LilyPond sings nothing.
/// </summary>
/// <remarks>
/// <para>
/// WHY IN LILY#, ON THE WAY TO THE VOICE: the file prints what was written (<c>Ah</c>), the page
/// and the MusicXML keep it, and a reading the writer gives (<c>Ah[あー]</c>) still wins — this
/// table is asked only of what a reading did not already make kana. One table for every engine and
/// for every file, hand-written or generated, where a reading in each file would be the writer's
/// chore. The words are Orecchiante's <c>Kana.Sung</c> (the same table, so a converted song sings
/// as Orecchiante aligned it).
/// </para>
/// <para>
/// THE SHAPE: the syllable's elision halves (<c>Oh~yeah</c>, printed Oh‿yeah) are read one by one
/// and sung joined, as <c>ろ~う</c> is; the marks around a word (<c>Ah…</c>, <c>Oh,</c>, <c>"yeah"</c>)
/// are not sung (a kana word with a mark — <c>ゆめ、</c> — loses it too: a voice that sings kana
/// has no sound for it); a word is looked up in lower case, its full-width letters as the plain ones.
/// One word may be several morae (<c>yeah</c> → いぇー) on one note, as <c>大[おお]空[ぞら]</c> is.
/// </para>
/// </remarks>
public static class LatinKana
{
    /// <summary>The words, in lower case, and their kana (Orecchiante's <c>Kana.Sung</c>, 2026-11-27).</summary>
    private static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["ah"] = "あぁ", ["aah"] = "あぁ", ["ahh"] = "あぁ", ["uh"] = "あぁ", ["oh"] = "おぅ", ["ohh"] = "おぅ", ["o"] = "おぅ",
        ["ooh"] = "うぅ", ["oooh"] = "うぅ", ["ooo"] = "うぅ", ["woo"] = "うぅ", ["wow"] = "わお", ["whoa"] = "うぉー",
        ["yeah"] = "いぇー", ["yeh"] = "いぇー", ["yea"] = "いぇー", ["ya"] = "や", ["hey"] = "へい", ["ha"] = "は", ["hoo"] = "ふぅ",
        ["la"] = "ら", ["na"] = "な", ["da"] = "だ", ["doo"] = "どぅ", ["shoo"] = "しゅ", ["bop"] = "ばっぷ",
        ["baby"] = "べいびー", ["love"] = "らぶ", ["my"] = "まい", ["you"] = "ゆー", ["i"] = "あい", ["me"] = "みー",
        ["yes"] = "いぇす", ["no"] = "のー", ["go"] = "ごー", ["come"] = "かむ", ["on"] = "おん", ["say"] = "せい",
        ["good"] = "ぐっど", ["bye"] = "ばい", ["night"] = "ないと", ["dream"] = "どりーむ", ["dance"] = "だんす",
    };

    /// <summary>
    /// The kana a Japanese voice sings for <paramref name="sung"/>, or null when it cannot sing it
    /// (a word the table does not have, a kanji with no reading). <paramref name="fromTable"/> says
    /// a word of the table was used — the voice says once which (<c>Midi.SungVoices</c>).
    /// </summary>
    public static string? Sung(string sung, out bool fromTable)
    {
        fromTable = false;
        var kana = new StringBuilder(sung.Length);
        foreach (string half in sung.Split('‿', '~'))
        {
            string word = WithoutMarks(half);
            if (word.Length == 0)
                continue;
            if (LyricReading.IsKana(word))
            {
                kana.Append(word);
                continue;
            }
            if (!Words.TryGetValue(word.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), out var said))
                return null;
            kana.Append(said);
            fromTable = true;
        }
        return kana.Length == 0 ? null : kana.ToString();
    }

    /// <summary><paramref name="word"/> without the punctuation, symbols and spaces before and after it.</summary>
    private static string WithoutMarks(string word)
    {
        int from = 0, to = word.Length;
        while (from < to && IsMark(word[from]))
            from++;
        while (to > from && IsMark(word[to - 1]))
            to--;
        return word[from..to];
    }

    private static bool IsMark(char c) => char.IsPunctuation(c) || char.IsSymbol(c) || char.IsWhiteSpace(c);
}
