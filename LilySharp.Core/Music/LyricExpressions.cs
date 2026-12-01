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
using System.Linq;

namespace LilySharp.Core.Music;

/// <summary>
/// The EXPRESSIONS written on a lyric syllable — <c>ゆ@breathy</c>, <c>き@whisper@breathOut</c> —
/// and on a verse, <c>verse 2@whisper { … }</c>: how the voice sings the word, for the singing
/// engine only (Cantoria's request 4, 2026-12-01; docs/singing-design.md §3). LILYSHARP-OWN:
/// LilyPond prints lyrics and sings nothing.
/// </summary>
/// <remarks>
/// <para>
/// The second of the three layers (docs/lyrics-singer-design.md §11, the words of music): a
/// closed vocabulary every engine is asked for by name, where an <c>@sing(…)</c> on a note is the
/// third (an engine's own setting, an amount). The words are the voice's on the WORD, so they are
/// written on the syllable, as its phonemes are; a mark the page draws on the note (<c>@scoop</c>,
/// <c>@vibrato</c>) stays on the note, and each place refuses the other's.
/// </para>
/// <para>
/// Reach: a syllable's word covers that syllable (every note of its melisma — the engine spreads
/// it from the syllable's note); a verse's covers each syllable inside its braces, and a track
/// block's — glued to its keyword, <c>lyrics@whisper words { … }</c> (owner's decision 2026-12-01)
/// — each syllable inside that block's braces. On each axis the innermost word wins (track &lt;
/// verse &lt; syllable), a syllable's <c>@ord</c> takes both blocks' words off it (and is never
/// sent), and words of different axes stack. Nothing is carried past its syllable or its block:
/// no state the reader cannot see.
/// </para>
/// <para>
/// Matching is case-insensitive, as the engine's (Cantoria's contract: <c>breathOut</c> and
/// <c>breathout</c> are one), and the words are sent in their canonical spelling, in the
/// vocabulary's order — the same words written in another order are the same score.
/// </para>
/// </remarks>
public static class LyricExpressions
{
    /// <summary>The word that takes a verse's words off one syllable (a vocal score's "ord.").
    /// Lily#'s own: it is resolved here and never sent.</summary>
    public const string Ord = "ord";

    /// <summary>The words an engine is sent, canonical, in the order they are sent, with each one's
    /// axis — two of an axis cannot sound at once — or null for a word that happens once.</summary>
    private static readonly (string Word, string? Axis)[] Words =
    [
        ("breathy", "breath"), ("whisper", "breath"),
        ("tense", "tension"), ("relaxed", "tension"),
        ("dark", "colour"), ("bright", "colour"),
        ("breathOut", null), ("crisp", null), ("kobushi", null),
    ];

    /// <summary>Every word a syllable takes, canonical: the nine an engine is sent, then
    /// <see cref="Ord"/> — the editor's completion lists these.</summary>
    public static IReadOnlyList<string> Vocabulary { get; } = [.. Words.Select(w => w.Word), Ord];

    /// <summary>What each word of <see cref="Vocabulary"/> asks the voice for, as the editor's
    /// completion says it.</summary>
    public static string Meaning(string canonical) => canonical switch
    {
        "breathy" => "Breathy: air in the voice (breath; the syllable, or a verse)",
        "whisper" => "Whispered, unvoiced (breath)",
        "tense" => "A tense, pressed voice (tension)",
        "relaxed" => "A relaxed, soft voice (tension)",
        "dark" => "A dark colour, scuro (colour)",
        "bright" => "A bright colour, chiaro (colour)",
        "breathOut" => "The syllable's end fades into breath (once)",
        "crisp" => "A clear, longer consonant (once)",
        "kobushi" => "Kobushi: a short turn inside the held note (once)",
        Ord => "Sing this one syllable without its verse's expressions (ord.; never sent)",
        _ => "",
    };

    /// <summary>The vocabulary as a message names it.</summary>
    public const string VocabularyText =
        "@breathy @whisper (breath), @tense @relaxed (tension), @dark @bright (colour) - one of each at a time - "
        + "and @breathOut @crisp @kobushi; @ord takes a verse's words off one syllable";

    /// <summary>The canonical spelling of <paramref name="written"/> (any case), or null when it is
    /// no expression.</summary>
    public static string? Canonical(string written)
    {
        foreach (var w in Vocabulary)
            if (string.Equals(w, written, StringComparison.OrdinalIgnoreCase))
                return w;
        return null;
    }

    /// <summary>The axis of a canonical word, or null for a word that happens once (and for
    /// <see cref="Ord"/>).</summary>
    public static string? AxisOf(string canonical)
        => Array.Find(Words, w => w.Word == canonical).Axis;

    /// <summary>
    /// Reads the expressions written after a syllable's word: <paramref name="tail"/> is the text
    /// from its first <c>@</c> (<c>@whisper@breathOut</c>), <paramref name="raw"/> the syllable as
    /// written, for the message. The words, canonical and in written order — or why not.
    /// <paramref name="block"/>: the words are a block's — <c>"verse"</c>, <c>"track"</c> — where
    /// <c>@ord</c> means nothing; null for a syllable's.
    /// </summary>
    public static (List<string> Words, string? Problem) Read(string tail, string raw, string? block = null)
    {
        var words = new List<string>();
        string where = block != null ? $"'{raw}'" : $"the syllable '{raw}'";
        if (tail.IndexOfAny(['[', ']']) >= 0)
            return (words, $"in '{raw}' the expression comes before a bracket — an expression is glued LAST on the syllable, "
                + "after its [reading] and its [/phonemes/]: 漢[かん]@whisper, 병[/pp.y.eo.NG/]@crisp");
        foreach (var part in tail.Split('@').Skip(1))
        {
            if (part.Length == 0)
                return (words, $"an '@' with no word after it on {where} — {VocabularyText}. To print an '@', quote the syllable: \"a@b\"");
            int paren = part.IndexOf('(');
            string name = paren >= 0 ? part[..paren] : part;
            if (Canonical(name) is not { } word)
                return (words, IsNoteMark(name)
                    ? $"'@{name}' on {where} is a mark on the NOTE, which the page draws — write it on the note (c'4@{name}); "
                        + $"a syllable takes the voice's expressions: {VocabularyText}"
                    : $"'@{part}' on {where} is no expression — {VocabularyText}. To print an '@', quote the syllable: \"{raw}\"");
            if (paren >= 0)
                return (words, $"'@{part}' on {where}: an expression takes no amount — for an exact amount, write an engine's setting on the note, c'4@sing(breathiness 6)");
            if (block != null && word == Ord)
                return (words, $"'@ord' on {where} takes the words of the blocks around ONE syllable off it (き@ord) — on the {block} it means nothing");
            if (words.Contains(word))
                return (words, $"'@{word}' is written twice on {where}");
            if (AxisOf(word) is { } axis && words.FirstOrDefault(w => AxisOf(w) == axis) is { } other)
                return (words, $"'@{other}' and '@{word}' on {where} are both of the {axis} — a voice sings one at a time: keep one");
            words.Add(word);
        }
        return (words, null);
    }

    /// <summary>
    /// What a syllable is sung with: the words of each layer it stands in, outermost first — the
    /// track block (<c>lyrics@whisper words { }</c>), the verse (<c>verse 2@dark { }</c>) — and its own
    /// last, resolved: on each axis the innermost layer's word wins; the syllable's own
    /// <c>@ord</c> takes every block's words off it; the words that happen once, and the words of
    /// different axes, stack. In the vocabulary's order, space-separated; null when none is left.
    /// </summary>
    public static string? Resolve(params IReadOnlyList<string>[] layers)
    {
        if (layers.Length == 0 || layers.All(l => l.Count == 0))
            return null;
        var syllable = layers[^1];
        var inEffect = new HashSet<string>();
        var byAxis = new Dictionary<string, string>();
        IReadOnlyList<string>[] used = syllable.Contains(Ord) ? [syllable] : layers;
        foreach (var layer in used)
            foreach (var w in layer)
            {
                if (w == Ord)
                    continue;
                if (AxisOf(w) is { } axis)
                    byAxis[axis] = w;           // an inner layer comes later, and takes the axis
                else
                    inEffect.Add(w);
            }
        inEffect.UnionWith(byAxis.Values);
        var sent = Words.Select(w => w.Word).Where(inEffect.Contains).ToList();
        return sent.Count == 0 ? null : string.Join(' ', sent);
    }

    /// <summary>The word that ends a syllable in breath — sung on the syllable's LAST note when its
    /// vowel is sung again after a breath (<c>Midi.SungVoices</c>; Cantoria's answer, 2026-12-01).</summary>
    public const string BreathOut = "breathOut";

    /// <summary>True when <paramref name="word"/> is among <paramref name="sent"/> (as <see cref="Resolve"/> gives them).</summary>
    public static bool Has(string? sent, string word) => sent != null && sent.Split(' ').Contains(word);

    /// <summary><paramref name="sent"/> with <paramref name="word"/> added, in the vocabulary's order.</summary>
    public static string? With(string? sent, string word)
        => Resolve((sent?.Split(' ') ?? []).Append(word).ToList());

    /// <summary><paramref name="sent"/> without <paramref name="word"/>; null when nothing is left.</summary>
    public static string? Without(string? sent, string word)
        => Resolve((sent?.Split(' ') ?? []).Where(w => w != word).ToList());

    /// <summary>The words of an axis among <paramref name="sent"/> (as <see cref="Resolve"/> gives them)
    /// — what goes on over a whole syllable, where a word that happens once does not — or null.</summary>
    public static string? OfAnAxis(string? sent)
        => sent?.Split(' ').Where(w => AxisOf(w) != null).ToList() is { Count: > 0 } kept ? string.Join(' ', kept) : null;

    /// <summary>A name the language reads as a mark on a note (<c>scoop</c>, <c>vibrato</c>, a
    /// dynamic), any case — what a syllable refuses with "write it on the note".</summary>
    private static bool IsNoteMark(string name)
        => Semantics.AnnotationNames.All.Contains(name)
           || Semantics.AnnotationNames.CaseOnlyMatch(name) != null;
}
