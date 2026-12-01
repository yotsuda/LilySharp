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

using LilySharp.Core.Syntax;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Shared reading of lyric-block tokens, used by BOTH lyric paths so they classify
/// markers identically: <see cref="LyricCollector"/> (note-bound, one syllable per
/// note) and <c>MeasureCollector.CollectLyricsRow</c> (an independent lyrics row,
/// syllables spread evenly across the bar). Each path still ASSEMBLES its result
/// differently — a row has no notes to hold, so it draws no melisma slots, and the
/// two paths intentionally differ on a trailing-hyphen word ("Mu-": note-bound
/// keeps it literal, the row strips it to a centered hyphen) — but the decision of
/// "what role does this token play" lives here in one place.
/// </summary>
internal static class LyricSyllableReader
{
    /// <summary>The role a raw lyric token plays.</summary>
    internal enum Marker
    {
        /// <summary>A sung syllable (its text is the word to render).</summary>
        Syllable,
        /// <summary>A sung syllable whose word ends in a hyphen (<c>Mu-</c>): it is
        /// rendered without the trailing dash and carries a hyphen connector to the
        /// next syllable.</summary>
        HyphenWord,
        /// <summary>A standalone hyphen marker (<c>--</c> / <c>-</c>): the previous
        /// syllable continues into the next as one word.</summary>
        Hyphen,
        /// <summary>An extender marker (<c>__</c> / <c>_</c>): a held note with a
        /// drawn extender line over it.</summary>
        Extender,
        /// <summary>A plain melisma (<c>~</c>): a held note with NO line.</summary>
        Melisma,
        /// <summary>A barline (<c>|</c>, <c>||</c>, <c>|.</c>, …): a measure boundary.</summary>
        Barline,
        /// <summary>A quoted blank (<c>""</c>, <c>" "</c>): a syllable with nothing to print,
        /// which takes its note as any word does.</summary>
        Blank,
    }

    /// <summary>One lyric token as read by <see cref="Read"/>. <see cref="Sung"/> is the word a
    /// voice sings where it differs from the word printed — a syllable with a reading,
    /// <c>漢[かん]</c> (<see cref="Music.LyricReading"/>) — else null.</summary>
    internal readonly record struct LyricToken(Marker Role, string Text, int Position)
    {
        public string? Sung { get; init; }

        /// <summary>The voice's symbols the syllable is sung by, space-separated —
        /// <c>병[/pp.y.eo.NG/]</c> (<see cref="Music.LyricReading.Phonemes"/>) — else null.</summary>
        public string? Phonemes { get; init; }

        /// <summary>The expressions the syllable is sung with, space-separated in the vocabulary's
        /// order — its own (<c>ゆ@breathy</c>) and its verse's (<c>verse 2@whisper { }</c>) resolved
        /// by <see cref="Music.LyricExpressions.Resolve"/> — else null.</summary>
        public string? Expressions { get; init; }
    }

    /// <summary>
    /// Reads a lyric measure's child node (a syllable or the trailing barline token): the role
    /// it plays, its text — for a syllable the words to print; for a marker the mark as
    /// written — and the source byte offset of the word itself (Span.Start excludes leading
    /// trivia), so an emitted data-pos lands on the word and a preview click jumps to it, not
    /// the space before. A node with no token reads as an empty syllable.
    /// </summary>
    /// <remarks>
    /// A QUOTED syllable is its words and nothing else: <c>"-"</c>, <c>"~"</c>, <c>"_"</c>,
    /// <c>"|"</c> and <c>"la-"</c> print those characters. A hyphen glued AFTER the closing quote
    /// (<c>"a"-</c>) is the same connector it is after a bare word. Until 2026-11-04 the quotes
    /// came off before the role was decided, so a quoted mark acted as the mark and a syllable
    /// ending in a hyphen lost it; and <c>"a"-</c> was not recognized as a literal at all, so
    /// its quotes were printed.
    /// </remarks>
    public static LyricToken Read(SyntaxNode node)
    {
        SyntaxTokenNode? tok = node.Kind == SyntaxKind.LyricSyllable
            ? node.GetChild(0) as SyntaxTokenNode
            : node as SyntaxTokenNode;
        if (tok == null)
            for (int i = 0; i < node.SlotCount && tok == null; i++)
                tok = node.GetChild(i) as SyntaxTokenNode;
        if (tok == null)
            return new LyricToken(Marker.Syllable, "", node.Span.Start);

        int position = tok.Span.Start;
        var text = tok.Text;
        if (StringLiteral.IsClosed(text))
        {
            var words = StringLiteral.Value(text);
            return new LyricToken(string.IsNullOrWhiteSpace(words) ? Marker.Blank : Marker.Syllable, words, position);
        }
        if (text.EndsWith('-'))
        {
            var word = text.TrimEnd('-');
            if (StringLiteral.IsClosed(word))
                return new LyricToken(Marker.HyphenWord, StringLiteral.Value(word), position);
        }

        var role = Classify(text);
        if (role is Marker.Syllable or Marker.HyphenWord)
        {
            // A reading glued to the word (漢[かん]): the page prints the word, the voice sings
            // the reading. A malformed one (the parser's LYS4036) prints as written.
            // The expressions glued last (ゆ@breathy) are the voice's: the page prints none of them.
            var word = role == Marker.HyphenWord ? text.TrimEnd('-') : text;
            var w = Music.LyricReading.Parse(word);
            return new LyricToken(role, DisplaySyllable(w.Printed), position)
            {
                Sung = w.ReadingProblem == null && w.Sung != w.Printed ? w.Sung : null,
                Phonemes = w.Phonemes,
                Expressions = Music.LyricExpressions.Resolve(TrackExpressions(node), VerseExpressions(node), w.Expressions),
            };
        }
        return new LyricToken(role, text, position);
    }

    /// <summary>The expressions written on the track block <paramref name="node"/> stands in
    /// (<c>lyrics@whisper words { }</c>, <see cref="LyricsBlockSyntax.Expressions"/>) — that block's
    /// alone: another block of the same track has its own.</summary>
    internal static IReadOnlyList<string> TrackExpressions(SyntaxNode node)
    {
        for (var up = node.Parent; up != null; up = up.Parent)
            if (up is LyricsBlockSyntax block)
                return block.Expressions;
        return [];
    }

    /// <summary>The expressions written on the verse <paramref name="node"/> stands in
    /// (<c>verse 2@whisper { }</c>), canonical — empty outside a verse, or when they are wrong
    /// (the parser's LYS4088).</summary>
    internal static IReadOnlyList<string> VerseExpressions(SyntaxNode node)
    {
        var verse = node.Parent;
        while (verse != null && verse.Kind != SyntaxKind.LyricVerse && verse is not LyricsBlockSyntax)
            verse = verse.Parent;
        if (verse == null || verse.Kind != SyntaxKind.LyricVerse)
            return [];
        var tail = new System.Text.StringBuilder();
        for (int i = 1; i < verse.SlotCount; i++)
        {
            if (verse.GetChild(i) is not SyntaxTokenNode t)
                continue;
            if (t.Kind == SyntaxKind.OpenBrace)
                break;
            if (t.Kind == SyntaxKind.At && verse.GetChild(i + 1) is SyntaxTokenNode name)
                tail.Append('@').Append(name.Text);
        }
        if (tail.Length == 0)
            return [];
        var (words, problem) = Music.LyricExpressions.Read(tail.ToString(), "verse", block: "verse");
        return problem == null ? words : [];
    }

    /// <summary>Classifies an unquoted lyric token into its <see cref="Marker"/> role.</summary>
    private static Marker Classify(string text) =>
        IsBarline(text) ? Marker.Barline
        : text is "--" or "-" ? Marker.Hyphen
        : text is "__" or "_" ? Marker.Extender
        : text is "~" ? Marker.Melisma
        : text.EndsWith('-') ? Marker.HyphenWord
        : Marker.Syllable;

    /// <summary>Display form of a sung syllable: a '~' INSIDE the word is a
    /// lyric ELISION (two vowels sung on one note) and prints as the undertie
    /// ‿ (U+203F). A standalone '~' is a melisma and never reaches here.
    /// LILYPOND-REF: lyric tie — "va~ga" joins with the elision tie.</summary>
    public static string DisplaySyllable(string text) => text.Replace('~', '‿');

    /// <summary>True for a barline glyph (<c>|</c>, <c>||</c>, <c>|.</c>, <c>|:</c>,
    /// <c>:|</c>, <c>.|</c>) — a run of only bar/dot/colon characters that contains
    /// at least one bar. Both paths treat it as a measure boundary, never a word.</summary>
    public static bool IsBarline(string text)
    {
        bool sawBar = false;
        foreach (char c in text)
        {
            if (c == '|') sawBar = true;
            else if (c != '.' && c != ':') return false;
        }
        return sawBar;
    }

    /// <summary>Bar count of a lyric container's run (a flat block, or a lyric-track
    /// inner section): one per parsed <c>LyricMeasure</c> child, minus the lone
    /// leading <c>|</c> anchor (which creates no bar). The counting twin of the
    /// anchor skip in <c>LyricCollector.ParseSyllablesFrom</c> /
    /// <c>LyricsCollector.PlaceRun</c> — any grid sized from lyric bars must use
    /// THIS, or a fenced verse pads a phantom bar.</summary>
    /// <remarks>
    /// <c>verse N { … }</c> verses are ALTERNATIVE stanzas for the same bars, so they widen the
    /// container rather than lengthening it: the answer is the widest single run, not the
    /// sum. Counting only the direct <c>LyricMeasure</c> children answered 0 for a section
    /// written entirely as verses — every bar sits one level down, inside the
    /// blocks — and a rows-only score then gave that section NO bars, laying the section
    /// after it on top of the section before it (<c>MeasureCollector.RowGridSectionBars</c>
    /// is the caller that sizes the grid from this).
    /// </remarks>
    public static int CountBars(SyntaxNode container)
        => CountBars(container, out _);

    /// <summary>As <see cref="CountBars(SyntaxNode)"/>, and whether the container's last
    /// plain bar is still OPEN — syllables after the last written bar line (the parser closes
    /// such a bar with a zero-width synthetic token), so a reader appending bar lines to pad
    /// the cell closes it with its first one. Mirrors
    /// <see cref="SectionBarCounts.SemanticVoice.TrailingOpen"/> for the chord row and the
    /// music scope; the cross-part validator (LYS2007) reads it for a short lyrics cell.</summary>
    public static int CountBars(SyntaxNode container, out bool trailingOpen)
    {
        int plain = 0, widestVerse = 0;
        SyntaxNode? lastPlain = null;
        for (int i = 0; i < container.SlotCount; i++)
        {
            if (container.GetChild(i) is not SyntaxNode m)
                continue;
            if (m.Kind == SyntaxKind.LyricVerse)
            {
                widestVerse = Math.Max(widestVerse, CountRun(VerseMeasures(m)));
                continue;
            }
            if (m.Kind != SyntaxKind.LyricMeasure)
                continue;
            plain++;
            lastPlain = m;
        }
        trailingOpen = lastPlain != null && ClosingBarToken(lastPlain) == null;
        return Math.Max(plain, widestVerse);
    }

    /// <summary>Bars in one already-extracted run of lyric measures — every parsed
    /// <c>LyricMeasure</c> is one bar, the lone <c>|</c> that opens a run included
    /// (<see cref="CountBars(SyntaxNode)"/> counts a container's own run the same way).</summary>
    private static int CountRun(IEnumerable<SyntaxNode> measures)
    {
        int bars = 0;
        foreach (var m in measures)
        {
            if (m.Kind != SyntaxKind.LyricMeasure)
                continue;
            bars++;
        }
        return bars;
    }

    /// <summary>The lyric measures inside a <c>verse N { measures }</c> block: the non-token
    /// children AFTER the header's '{', skipping the closing token and null slots. ONE HOME — <c>LyricsCollector</c> places the verses this reads,
    /// and a grid sized from them must see the same measures the placer does.</summary>
    internal static IEnumerable<SyntaxNode> VerseMeasures(SyntaxNode verse)
    {
        bool inBody = false;
        for (int i = 0; i < verse.SlotCount; i++)
        {
            var child = verse.GetChild(i);
            if (!inBody)
            {
                if (child is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace }) inBody = true;
                continue;
            }
            if (child is SyntaxNode node and not SyntaxTokenNode)
                yield return node;
        }
    }

    /// <summary>
    /// The barline token a lyric measure CLOSES with — the LAST barline-classified
    /// token in the node — or null when the bar has none (a run's final bar written
    /// without its closing <c>|</c>). The caller maps it with the music path's own
    /// <c>MeasureCollector.ParseBarlineType</c> (one spelling table, never two) and
    /// applies the music path's <c>|:</c> semantic: a repeat-start token closes THIS
    /// bar plain and opens the NEXT one (<c>MeasureCollector.HandleBarline</c>).
    /// Until 2026-08-20 the row path dropped the token's TYPE entirely, so a
    /// lyrics-only lead sheet drew <c>|:</c>/<c>:|</c>/<c>||</c>/<c>|.</c> as plain
    /// bars while a chords-only grid (whose measures come from the music path)
    /// kept them.
    /// </summary>
    public static string? ClosingBarToken(SyntaxNode measure)
    {
        string? last = null;
        for (int i = 0; i < measure.SlotCount; i++)
        {
            var child = measure.GetChild(i);
            if (child == null)
                continue;
            var token = Read(child);
            if (token.Role == Marker.Barline)
                last = token.Text;
        }
        return last;
    }

}
