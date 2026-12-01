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
using System.Collections.Immutable;
using System.Linq;
using LilySharp.Core.Music;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Collects lyrics into <see cref="LyricItem"/>s: note-bound lines (<c>lyrics melody
/// { … }</c>, one syllable per note, optionally auto-wrapping into verses) and
/// independent lyrics ROWS (<c>lyrics name { … }</c> placed as a score row, syllables
/// spread evenly across each bar). Pulled out of <see cref="MeasureCollector"/> so all
/// lyric logic lives together. The collection-time context it reads — the section→
/// measure map, the bound voices, the lyrics-row names, the time signature — is passed
/// in, as it is built by the main pass.
/// </summary>
internal sealed class LyricsCollector
{
    private readonly List<LyricItem> _lyrics = new();
    private readonly List<LyricSyllableWarning> _warnings = new();
    private readonly List<ShadowedPlainLyricWarning> _shadowedPlain = new();

    /// <summary>The bars the score's line breaks split (MidBarBreakTable's remarks): a
    /// words-only row's grid is written in BARS, and a bar the table splits fills two
    /// measures (<see cref="CollectRow"/>). Null when no bar is split. The note-bound paths
    /// need nothing — they align to measures already split.</summary>
    internal MidBarBreakTable? MidBarBreaks { get; set; }

    /// <summary>All collected lyric syllables (note-bound and row).</summary>
    public IReadOnlyList<LyricItem> Lyrics => _lyrics;

    private readonly List<LyricItem> _silences = new();

    /// <summary>Where the note-bound words make the voice rest: one item on the first note of each
    /// bar they leave EMPTY, and one on each quoted blank's note (<c>LyricCollector.Collect</c>'s
    /// <c>silences</c>): not drawn; the voice rests there (SungSyllables.Read).</summary>
    public IReadOnlyList<LyricItem> Silences => _silences;

    /// <summary>
    /// Scales the timings of one independent lyrics ROW's syllables in one bar by
    /// <paramref name="to"/>/<paramref name="from"/> — the share each keeps when
    /// <c>MeasureCollector.FitRowsToMusicBars</c> refits that bar's spacers to the music's
    /// length (a pickup, a header meter longer or shorter than the book's), as
    /// <c>ChordNameCollector.RescaleRowBar</c> does for a chord row. A row's syllables are
    /// gridded on the book's meter (<see cref="CollectRow"/>) and drawn at their timing on the
    /// row's columns (the IsLyricsRow path of <c>LyricEngraver</c>), so they have to move with
    /// the spacers. A melisma's end moment in that bar moves the same way. A row that SINGS a
    /// part is never refitted (its skeleton IS the melody's bars) and is untouched.
    /// </summary>
    internal void RescaleRowBar(int staffIndex, int measureIndex, Fraction from, Fraction to)
    {
        for (int k = 0; k < _lyrics.Count; k++)
        {
            var it = _lyrics[k];
            if (!it.IsLyricsRow || it.StaffIndex != staffIndex)
                continue;
            if (it.MeasureIndex == measureIndex)
                it = it with { Timing = it.Timing * to / from };
            if (it.MelismaEndMeasureIndex == measureIndex)
                it = it with { MelismaEndTiming = it.MelismaEndTiming * to / from };
            _lyrics[k] = it;
        }
    }

    /// <summary>Lyric lines with more syllables than notes (trailing words dropped).</summary>
    public IReadOnlyList<LyricSyllableWarning> Warnings => _warnings;

    /// <summary>Plain lyric lines fully shadowed by a section's <c>verse N { … }</c> verses
    /// (they never render). Populated as a side effect of collection.</summary>
    public IReadOnlyList<ShadowedPlainLyricWarning> ShadowedPlainWarnings => _shadowedPlain;

    /// <summary>Reused-instance hygiene (<c>MeasureCollector.Reset</c>): drops every
    /// collected item and warning, so a second collect on the same owner does not
    /// carry the first one's lyrics.</summary>
    public void Clear()
    {
        _lyrics.Clear();
        _silences.Clear();
        _repeatsRoot = null;
        _sectionsThatRepeat = null;
        _warnings.Clear();
        _shadowedPlain.Clear();
    }

    /// <summary>
    /// Collects the note-bound lyrics attached to ONE staff via
    /// <c>staff X with lyrics L [with lyrics L2 …]</c>: the named block(s) align to
    /// <paramref name="measures"/> (the staff's primary voice) and render below the staff
    /// at <paramref name="staffIndex"/>. Multiple names stack as verses (document order).
    /// </summary>
    public void CollectAttached(
        SyntaxNode root, IReadOnlyList<string> blockNames, List<Measure> measures, int staffIndex,
        IReadOnlyDictionary<string, (int Index, List<Measure> Measures)> voiceMeasuresByName,
        IReadOnlyDictionary<string, int> sectionStartMeasure,
        IReadOnlyDictionary<string, List<int>>? sectionAllStarts = null,
        IReadOnlyDictionary<string, string>? voiceOfTrack = null,
        int openingSharps = 0)
        => CollectNoteBound(root, measures, voiceMeasuresByName,
            sectionStartMeasure, sectionAllStarts, onlyBlocks: blockNames, staffIndex: staffIndex,
            voiceOfTrack: voiceOfTrack, openingSharps: openingSharps);

    /// <summary>
    /// Collects note-bound lyrics from the <c>lyrics { … }</c> blocks <paramref name="onlyBlocks"/>
    /// names (the independent ROW blocks are <see cref="CollectRow"/>'s). A block aligns
    /// to the notes of the SECTION it is written in (offset to that section's first
    /// measure); blocks sharing a section start stack as successive verses.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/lyric-engraver.cc:60-88 process_music
    /// LILYPOND-REF: lily/lyric-combine-music-iterator.cc:100-150 note association
    /// </remarks>
    /// <param name="onlyBlocks">The lyrics blocks to process, by name (the explicit
    /// <c>staff X with lyrics NAME …</c> attachments for one staff), stacked as verses in
    /// document order.</param>
    /// <param name="staffIndex">Staff the syllables sit under; tagged onto each
    /// <c>LyricItem</c> so a later staff's lyrics render beneath THAT staff.</param>
    public void CollectNoteBound(
        SyntaxNode root, List<Measure> measures,
        IReadOnlyDictionary<string, (int Index, List<Measure> Measures)> voiceMeasuresByName,
        IReadOnlyDictionary<string, int> sectionStartMeasure,
        IReadOnlyDictionary<string, List<int>>? sectionAllStarts,
        IReadOnlyList<string> onlyBlocks,
        int staffIndex = 0,
        bool asRow = false,
        IReadOnlyDictionary<string, string>? voiceOfTrack = null,
        int openingSharps = 0)
    {
        var lyricsBlocks = root.KindSites(SyntaxKind.LyricsBlock).OfType<LyricsBlockSyntax>().ToList();
        bool generates = onlyBlocks.Any(GeneratedLyrics.IsGenerated);
        if (lyricsBlocks.Count == 0 && !generates)
            return;

        var defaultIndices = BuildNoteIndices(measures);

        var lyricCollector = new LyricCollector();
        var nextVerseByStart = new Dictionary<int, int>();
        foreach (var lyricsBlock in lyricsBlocks)
        {
            // Explicit-attach filter: only the blocks this `with lyrics` clause names.
            // An unnamed block can never be referenced, so it is skipped (and flagged
            // elsewhere as an unattached-lyrics error).
            if (lyricsBlock.VoiceName is not { } bn || !onlyBlocks.Contains(bn))
                continue;

            // `lyrics sop { … }` aligns to the same-named voice's notes, else to the
            // default (first) voice. The note count AND columns then come
            // from the right voice (the voice index drives timing-based X), so a voice
            // with its own rhythm matches. A verse that SINGS a voice (`lyrics en sings alt`,
            // StaffSpec.VerseVoices) is that voice's whatever the track is called — the name
            // is the binding only where no `sings` names a voice.
            var indices = defaultIndices;
            int voiceId = 0;
            if (voiceMeasuresByName.TryGetValue(
                    voiceOfTrack != null && voiceOfTrack.TryGetValue(bn, out var sung) ? sung : bn,
                    out var bound))
            {
                indices = BuildNoteIndices(bound.Measures);
                voiceId = bound.Index;
            }

            // Collect one run of lyric measures aligned from an absolute start bar,
            // stacking lines per start and reporting any overflow. A run takes the next
            // free ROW at its start; a `verse N { … }` verse carries its written number as
            // the row's stanza LABEL (label) and may hide it (hideLabel) — the row and the
            // number are two things since 2026-11-01 (LyricItem.StanzaLabel).
            void ProcessRun(IEnumerable<SyntaxNode> syllableMeasures, int startMeasure,
                int label = 0, bool hideLabel = false)
            {
                int verseNumber = nextVerseByStart.TryGetValue(startMeasure, out var v) ? v : 1;

                IReadOnlyList<(int MeasureIndex, int ItemIndex, Fraction Timing, bool Busy, bool TieHeld)> aligned = startMeasure <= 0
                    ? indices
                    : indices.Where(n => n.MeasureIndex >= startMeasure).ToList();

                // Index the run from its own first bar, so a rest-only bar (an r1 pickup)
                // still counts and a leading "| " lyric bar lines up with it.
                var silent = new List<LyricItem>();
                var lyrics = lyricCollector.Collect(syllableMeasures, aligned, out var overflow,
                    voiceId: voiceId, verseNumber, hideStanza: hideLabel,
                    baseMeasureIndex: Math.Max(0, startMeasure), stanzaLabel: label, silences: silent);
                LyricItem OnItsRow(LyricItem l) => asRow
                    // A melody-BOUND ROW: the syllables carry the melody's note
                    // timings but render on the row band (IsLyricsRow X-from-
                    // timing path), grouped under the row's own staff index.
                    ? l with { StaffIndex = staffIndex, VoiceId = staffIndex, IsLyricsRow = true }
                    : staffIndex == 0 ? l : l with { StaffIndex = staffIndex };
                _lyrics.AddRange(lyrics.Select(OnItsRow));
                _silences.AddRange(silent.Select(OnItsRow));

                // A single block may auto-wrap into several stacked verses; the next
                // block at this start begins after the highest verse this one produced.
                int maxVerse = verseNumber;
                foreach (var ly in lyrics)
                    if (ly.VerseNumber > maxVerse) maxVerse = ly.VerseNumber;
                nextVerseByStart[startMeasure] = maxVerse + 1;

                // More syllables than notes: the loop above ran out of notes and the
                // trailing syllables vanished. Flag the FIRST dropped syllable itself
                // (not just the lyrics keyword) so the author lands on the exact word
                // where the miscount starts instead of recounting the whole line.
                if (overflow is { } of)
                    _warnings.Add(new LyricSyllableWarning(
                        new LilySharp.Core.Syntax.TextSpan(of.FirstPosition, Math.Max(1, of.FirstText.Length)),
                        of.Count, of.FirstText, of.FirstBar,
                        of.SlurHeldInFirstBar, of.TieHeldInFirstBar));
            }

            // By-part lyric track: each inner section's verse aligns under its own
            // named section's bars — at EVERY occurrence (a reprise gets it too). Flat
            // form: the enclosing section's occurrences (or 0 at top level).
            List<int> StartsFor(string sectionName)
            {
                if (sectionAllStarts != null && sectionAllStarts.TryGetValue(sectionName, out var all) && all.Count > 0)
                    return all;
                // A section the form does not play has no bars: its words stand nowhere. They were
                // set from bar 1, over the words that are sung there (found writing a band
                // chart to try the grammar, 2026-11-12: a form shortened to find a fault drew the
                // dropped section's words and warned of them).
                return sectionStartMeasure.TryGetValue(sectionName, out int only) ? [only] : [];
            }

            // Place a section's verse(s). No `verse N { … }` → the same words repeat
            // at every written-out play (the old default). With verses: play i takes the
            // verse whose header covers it (else the plain fallback line), on the first
            // free row of that printing with its number as the label; verses numbered PAST
            // the written-out plays — a `|: :|` repeat that prints once but is sung again,
            // or extra stanzas — stack as further rows at the last printing.
            void PlaceSection(IReadOnlyList<SyntaxNode> body, IReadOnlyList<int> starts, string sectionName)
                => PlaceSectionOccurrences(body, starts, sectionName,
                    (run, start, label, hideLabel) => ProcessRun(run, start, label, hideLabel));

            if (lyricsBlock.HasSections)
                foreach (var section in lyricsBlock.Sections)
                    PlaceSection(SectionLyricMeasures(section).ToList(), StartsFor(section.SectionName), section.SectionName);
            else
            {
                string? enclosing = EnclosingSectionName(lyricsBlock);
                if (enclosing != null)
                    PlaceSection(lyricsBlock.Syllables.ToList(), StartsFor(enclosing), enclosing);
                else
                    // Top level, no section to repeat under: take the first verse only
                    // (also flattens away any stray brackets so they never render as words).
                    ProcessRun(FirstVerse(lyricsBlock.Syllables.ToList()),
                        ResolveStartMeasure(lyricsBlock, sectionStartMeasure));
            }
        }

        // The words no block holds stack under the ones that are written.
        if (generates)
            foreach (var track in onlyBlocks.Where(GeneratedLyrics.IsGenerated))
            {
                var source = measures;
                int voiceId = 0;
                if (voiceMeasuresByName.TryGetValue(
                        voiceOfTrack != null && voiceOfTrack.TryGetValue(track, out var sung) ? sung : track, out var bound))
                {
                    source = bound.Measures;
                    voiceId = bound.Index;
                }
                int verse = nextVerseByStart.Values.DefaultIfEmpty(1).Max();
                PlaceGenerated(root, track, source, voiceId, verse, staffIndex, asRow, openingSharps);
                nextVerseByStart[0] = verse + 1;
            }
    }

    /// <summary>One line of a generated track (<see cref="GeneratedLyrics"/>): a word on each note
    /// the line sings, none on a tied-into note, a grace note or a rest (<see cref="BuildNoteIndices"/>),
    /// each read in the key its bar stands in (a <c>key</c> change moves do).</summary>
    private void PlaceGenerated(SyntaxNode root, string track, List<Measure> source, int voiceId, int verse,
        int staffIndex, bool asRow, int openingSharps)
    {
        string language = track == GeneratedLyrics.Hum ? GeneratedLyrics.HumLanguage : LyricLanguage.ReaderOf(root)(track);
        int sharps = openingSharps, walkedMeasure = 0, walkedItem = 0;
        foreach (var note in BuildNoteIndices(source))
        {
            while (walkedMeasure < note.MeasureIndex || (walkedMeasure == note.MeasureIndex && walkedItem <= note.ItemIndex))
            {
                var items = source[walkedMeasure].Items;
                if (walkedItem >= items.Length)
                {
                    walkedMeasure++;
                    walkedItem = 0;
                    continue;
                }
                if (items[walkedItem] is KeySignatureChangeItem change)
                    sharps = change.NewKey.Sharps;
                walkedItem++;
            }
            if (note.TieHeld)
                continue;
            var item = source[note.MeasureIndex].Items[note.ItemIndex];
            if (GeneratedLyrics.TextOf(track, item, sharps, language) is not { } text)
                continue;
            var lyric = new LyricItem(text, note.MeasureIndex, note.ItemIndex, VoiceId: voiceId, VerseNumber: verse,
                Timing: note.Timing, SourcePosition: item.SourcePosition, GeneratedTrack: track);
            _lyrics.Add(asRow
                ? lyric with { StaffIndex = staffIndex, VoiceId = staffIndex, IsLyricsRow = true }
                : staffIndex == 0 ? lyric : lyric with { StaffIndex = staffIndex });
        }
    }

    /// <summary>A verse's play selector and number label: the play(s) it covers, the
    /// primary (label) number, and whether a leading <c>~</c> hides that number.</summary>
    private readonly record struct VerseSpec(int PrimaryNumber, bool HideLabel, HashSet<int> Occurrences);

    /// <summary>Places one section's verse body at its written-out play(s) — the ONE
    /// reading of <c>verse N { … }</c>, shared by the note-bound and row paths so the two
    /// spellings cannot drift. No verses → the same words repeat at every play. With
    /// verses: play i takes the verse whose header covers it (else the plain fallback
    /// line) — on the first free ROW of that printing, labelled with the verse's number
    /// (owner's design 2026-11-01: the number is a label, never the row, so the second
    /// printing of a section written out twice carries verse 2 on its first line and not
    /// under an empty one); verses whose plays ALL lie past the written-out printings — a
    /// <c>|: :|</c> repeat printed once but sung again, or extra numbered stanzas — stack as
    /// further rows at the last printing. Test every play, not just the primary (label)
    /// number: a descending list like <c>verse 3,1</c> has primary 3 but play 1, which the
    /// per-play loop already placed — stacking it here too would print it twice.
    /// <paramref name="place"/> is (run, startMeasure, stanzaLabel, hideLabel).</summary>
    private void PlaceSectionOccurrences(IReadOnlyList<SyntaxNode> body, IReadOnlyList<int> starts,
        string sectionName, Action<IReadOnlyList<SyntaxNode>, int, int, bool> place)
    {
        if (starts.Count == 0) return;
        var (verses, plain) = SplitVerses(body);
        if (verses == null)
        {
            foreach (int start in starts)
                place(body, start, 0, false);
            return;
        }

        // A section whose own music repeats counts ONE thing by its verses: the passes of
        // that repeat (owner's rules 2026-11-14, docs/inline-repeat-design.md §6 — rule 1 and
        // rule 4). So every printing of it carries all its verses, stacked, as the one
        // printing of a section a form repeats does; the form playing it again sings the
        // same words again.
        if (body.Count > 0 && SectionRepeatsItself(body[0], sectionName))
        {
            foreach (int start in starts)
                foreach (var v in verses)
                    place(v.Measures, start, v.Spec.PrimaryNumber, v.Spec.HideLabel);
            return;
        }

        bool plainUsed = false;
        for (int i = 1; i <= starts.Count; i++)
        {
            var hit = verses.FirstOrDefault(v => v.Spec.Occurrences.Contains(i));
            if (hit.Measures != null)
                place(hit.Measures, starts[i - 1], hit.Spec.PrimaryNumber, hit.Spec.HideLabel);
            else if (plain is { Count: > 0 })
            {
                place(plain, starts[i - 1], 0, false);
                plainUsed = true;
            }
        }

        foreach (var v in verses)
            if (v.Spec.Occurrences.All(o => o > starts.Count))
                place(v.Measures, starts[^1], v.Spec.PrimaryNumber, v.Spec.HideLabel);

        // A plain verse only fills an occurrence NO bracket covers. If every
        // occurrence already has a numbered verse, the plain line is dead — it
        // never renders. Silent for the user, so flag it rather than dropping it.
        if (!plainUsed && plain is { Count: > 0 })
            _shadowedPlain.Add(new ShadowedPlainLyricWarning(plain[0].Span, sectionName));
    }

    // The sections whose music writes a repeat sign or an ending of its own, of the tree last
    // asked about (one walk a tree; a collector is asked about one).
    private SyntaxNode? _repeatsRoot;
    private HashSet<string>? _sectionsThatRepeat;

    /// <summary>Whether section <paramref name="sectionName"/> of the tree <paramref name="node"/>
    /// stands in writes a repeat sign (<c>|:</c> <c>:|</c> <c>:|:</c>) or a volta ending in its
    /// own music — a part's, or a chords row's.</summary>
    private bool SectionRepeatsItself(SyntaxNode node, string sectionName)
    {
        var root = node;
        while (root.Parent != null)
            root = root.Parent;
        if (!ReferenceEquals(root, _repeatsRoot))
        {
            _repeatsRoot = root;
            _sectionsThatRepeat = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sign in root.DescendantNodesOfKinds(SyntaxKind.Barline, SyntaxKind.InlineVolta))
            {
                if (sign is BarlineSyntax line && !SyntaxFacts.IsRepeatBarlineKind(line.BarToken.Kind))
                    continue;
                for (var up = sign.Parent; up != null; up = up.Parent)
                    if (up is SectionDeclarationSyntax section)
                    {
                        _sectionsThatRepeat.Add(section.SectionName);
                        break;
                    }
            }
        }
        return _sectionsThatRepeat!.Contains(sectionName);
    }

    /// <summary>Splits a lyric-section body into its <c>verse N { … }</c> verses (in source
    /// order) and the plain (unnumbered) measures, if any.</summary>
    private static (List<(VerseSpec Spec, List<SyntaxNode> Measures)>? Verses, List<SyntaxNode>? Plain)
        SplitVerses(IReadOnlyList<SyntaxNode> body)
    {
        List<(VerseSpec, List<SyntaxNode>)>? verses = null;
        List<SyntaxNode>? plain = null;
        foreach (var node in body)
        {
            if (node.Kind == SyntaxKind.LyricVerse)
                (verses ??= new()).Add((ParseVerseSpec(node), VerseMeasures(node).ToList()));
            else
                (plain ??= new()).Add(node);
        }
        return (verses, plain);
    }

    /// <summary>Parses a <c>verse ~? N ((,|-) N)* {</c> header into its play set and
    /// label: <c>,</c> lists, <c>-</c> ranges, a leading <c>~</c> hides the number label.
    /// The primary (label) number is the first written. The header ends at the body's
    /// opener <c>{</c>.</summary>
    private static VerseSpec ParseVerseSpec(SyntaxNode verse)
    {
        bool hide = false, range = false;
        int primary = 0;
        int? prev = null;
        var nums = new HashSet<int>();
        for (int i = 1; i < verse.SlotCount; i++)
        {
            if (verse.GetChild(i) is not SyntaxTokenNode t) continue;
            if (t.Kind is SyntaxKind.OpenBrace) break;
            switch (t.Kind)
            {
                case SyntaxKind.Tilde: hide = true; break;
                case SyntaxKind.Minus: range = true; break;
                case SyntaxKind.Comma: range = false; break;
                case SyntaxKind.IntegerLiteral when int.TryParse(t.Text, out int n):
                    if (primary == 0) primary = n;
                    if (range && prev is { } p)
                        for (int k = Math.Min(p, n); k <= Math.Max(p, n); k++) nums.Add(k);
                    else
                        nums.Add(n);
                    prev = n;
                    range = false;
                    break;
            }
        }
        return new VerseSpec(primary == 0 ? 1 : primary, hide, nums);
    }

    /// <summary>The plays the <c>verse N { }</c> holding this source position covers (1-based,
    /// ascending), or empty when it stands in none: what a file that sounds every play sings
    /// it on.</summary>
    internal static List<int> PlaysOfVerseAt(SyntaxNode root, int position)
    {
        foreach (var verse in root.KindSites(SyntaxKind.LyricVerse))
            if (position >= verse.Span.Start && position < verse.Span.End)
                return ParseVerseSpec(verse).Occurrences.Order().ToList();
        return new List<int>();
    }

    /// <summary>The lyric measures inside a <c>verse N { measures }</c> block. ONE HOME in
    /// <see cref="LyricSyllableReader.VerseMeasures"/> — the grid that sizes a rows-only
    /// score counts the same measures this places, so the two cannot drift.</summary>
    private static IEnumerable<SyntaxNode> VerseMeasures(SyntaxNode verse)
        => LyricSyllableReader.VerseMeasures(verse);

    /// <summary>The first verse's measures of a lyric body — plain measures if any, else
    /// the first <c>verse N { … }</c>, else the body as written. Used where a run can't be
    /// spread across plays (an independent row, or a top-level block).</summary>
    private static IReadOnlyList<SyntaxNode> FirstVerse(IReadOnlyList<SyntaxNode> body)
    {
        var (verses, plain) = SplitVerses(body);
        if (verses == null) return body;
        if (plain is { Count: > 0 }) return plain;
        return verses[0].Measures;
    }

    /// <summary>
    /// Collects a melody-BOUND lyrics row: a track that <c>sings</c> a part the
    /// score does not engrave. The syllables align to the melody's notes with the
    /// SAME machinery a <c>with lyrics</c> attachment uses (melisma <c>~</c>,
    /// skip <c>_</c>, verses, <c>verse N { }</c> per play), and land on
    /// the row band at the melody's own timings — the caller supplies the row's
    /// measure skeleton (one spacer per melody item) so those timings are real
    /// columns the spacing solves.
    /// </summary>
    public void CollectBoundRow(
        SyntaxNode root, string trackName, int staffIndex,
        List<Measure> melody,
        IReadOnlyDictionary<string, int> sectionStartMeasure,
        IReadOnlyDictionary<string, List<int>>? sectionAllStarts,
        int openingSharps = 0)
        => CollectNoteBound(root, melody,
            voiceMeasuresByName: new Dictionary<string, (int Index, List<Measure> Measures)>
            {
                [trackName] = (staffIndex, melody),
            },
            sectionStartMeasure, sectionAllStarts,
            onlyBlocks: new[] { trackName }, staffIndex: staffIndex, asRow: true, openingSharps: openingSharps);

    /// <summary>
    /// Collects an independent lyrics row (<c>lyrics name { … }</c> placed via
    /// <c>lyrics name</c> in a score) with NO bound melody: each bar's syllables are
    /// spread evenly across it, and an empty bar (bare <c>|</c>) is skipped. Multiple
    /// blocks of the same name stack as verses (1番, 2番, …). A SINGLE block whose bars
    /// exceed the section's bar count also auto-wraps: every wrap-bars measures start
    /// the next stacked verse, mapped back onto the same bars. Returns the row's measure
    /// skeleton (spacer rests for width); the syllables go to <see cref="Lyrics"/>
    /// tagged with this row's staff index.
    /// </summary>
    public ImmutableArray<Measure> CollectRow(
        SyntaxNode root, string partName, int staffIndex, int totalBars,
        IReadOnlyDictionary<string, int> sectionStartMeasure, int timeBeats, int timeBeatType,
        IReadOnlyDictionary<string, List<int>>? sectionAllStarts = null)
    {
        var blocks = root.KindSites(SyntaxKind.LyricsBlock).OfType<LyricsBlockSyntax>()
            .Where(b => b.VoiceName == partName).ToList();
        if (blocks.Count == 0)
            return ImmutableArray<Measure>.Empty;

        var measureItems = new Dictionary<int, ImmutableArray<MusicItem>>();
        int maxIndex = -1;
        var measureLen = new Fraction(timeBeats, timeBeatType);

        // The row's grid is written in BARS; the measures it fills are the model's, and a bar
        // the score's line breaks split is two of them (MidBarBreakTable's remarks). The
        // section starts arrive as model indices — `totalBars` already as bars — so every
        // bar arithmetic below goes through these two.
        var splits = MidBarBreaks is { IsEmpty: false } t ? t : null;
        int Bar(int measure) => splits?.ToLogical(measure) ?? measure;
        int MeasureOf(int bar) => splits?.ToPhysical(bar) ?? bar;

        // The row bars' WRITTEN barline types: the end type per target measure, and the
        // measures a `|:` opens as a repeat. Spellings map through the music path's own
        // table (MeasureCollector.ParseBarlineType — one table, never two), and stacked
        // verses / reprises landing on one bar merge via Stronger, the same one-answer
        // rule the cross-voice sync applies. See LyricSyllableReader.ClosingBarToken for
        // the pre-2026-08-20 behaviour this replaces (every row bar drew plain).
        var barEnds = new Dictionary<int, BarlineType>();
        var repeatOpens = new HashSet<int>();

        // Spreads one run of lyric-measure nodes across the bars from absolute bar
        // `startMeasure`, wrapping every `wrapBars` bars into stacked rows counted
        // from `verseBase`; `stanzaLabel` is a `verse N { }`'s written number, printed before
        // the first of those rows (LyricItem.StanzaLabel). Returns the bar count (for the
        // caller's row bookkeeping).
        int PlaceRun(IEnumerable<SyntaxNode> barNodes, int startMeasure, int wrapBars, int verseBase,
            bool hideStanza = false, int stanzaLabel = 0)
        {
            int j = 0; // run-local bar index
            int startBar = Bar(startMeasure);
            foreach (var measureNode in barNodes)
            {
                // ⚠️ A lone '|' OPENING the run is a BAR like any other (owner's decision,
                // 2026-08-28) — it used to be skipped here as an "anchor". The music
                // path's rule lives on MeasureBuilder._confirmableBoundary.
                // Wrap a long run: bar j belongs to verse (j / wrapBars) and maps back
                // onto bar (j % wrapBars). wrapBars <= 0 → no wrap (one verse).
                int barInVerse = wrapBars > 0 ? j % wrapBars : j;
                int v = verseBase + (wrapBars > 0 ? j / wrapBars : 0);
                int bar = startBar + barInVerse;
                int mi = MeasureOf(bar);
                // A bar the score breaks inside fills TWO measures: the syllables before the
                // break in the first, the rest — timed from the break — in the second; the
                // written end bar line is the second half's.
                var split = splits?.At(bar);
                int endMeasure = split != null ? mi + 1 : mi;

                if (LyricSyllableReader.ClosingBarToken(measureNode) is { } barTok)
                {
                    BarlineType barEnd;
                    if (barTok == "|:")
                    {
                        // `|:` closes THIS bar plain and opens the NEXT one — the music
                        // path's HandleBarline semantic, mirrored.
                        barEnd = BarlineType.Single;
                        repeatOpens.Add(MeasureOf(bar + 1));
                    }
                    else
                    {
                        barEnd = MeasureCollector.ParseBarlineType(barTok);
                    }
                    barEnds[endMeasure] = barEnds.TryGetValue(endMeasure, out var prevEnd)
                        ? MeasureCollector.Stronger(prevEnd, barEnd)
                        : barEnd;
                }

                var sylls = RowSyllables(measureNode);
                if (sylls.Count > 0)
                {
                    var slotDur = measureLen * new Fraction(1, sylls.Count);
                    var spacers = ImmutableArray.CreateBuilder<MusicItem>(sylls.Count);
                    var timing = Fraction.Zero;
                    int tailFrom = -1; // the first syllable at or past the split
                    // ItemIndex = the syllable's slot (one spacer per syllable), so the
                    // bar gets widened for the lyric widths (SpacingRules.ApplyLyricSpacing).
                    // The engraver still takes X from Timing (IsLyricsRow path).
                    for (int k = 0; k < sylls.Count; k++)
                    {
                        var (text, conn, pos) = sylls[k];
                        bool inTail = split is { } s && timing >= s.Offset;
                        if (inTail && tailFrom < 0)
                            tailFrom = k;
                        // A quoted blank keeps its slot and prints nothing.
                        if (text.Length > 0)
                            _lyrics.Add(new LyricItem(
                                Text: text, MeasureIndex: inTail ? mi + 1 : mi,
                                ItemIndex: inTail ? k - tailFrom : k,
                                ConnectorType: conn, VoiceId: staffIndex, VerseNumber: v,
                                StanzaLabel: v == verseBase ? stanzaLabel : 0,
                                OpensStanzaRun: v == verseBase && stanzaLabel > 0 && j == 0 && k == 0,
                                Timing: inTail ? timing - split!.Value.Offset : timing, SourcePosition: pos,
                                StaffIndex: staffIndex, IsLyricsRow: true,
                                HideStanza: hideStanza));
                        spacers.Add(new RestItem(slotDur, 0, pos) { IsSpacer = true });
                        timing += slotDur;
                    }
                    if (split is { } cut)
                    {
                        var (head, tail) = ChordNameCollector.SplitSpacers(spacers.MoveToImmutable(), cut.Offset);
                        if (!measureItems.TryGetValue(mi, out var existingHead) || existingHead.Length < head.Length)
                            measureItems[mi] = head;
                        if (!measureItems.TryGetValue(mi + 1, out var existingTail) || existingTail.Length < tail.Length)
                            measureItems[mi + 1] = tail;
                    }
                    // Keep the widest verse's slot count at this bar (verses usually match).
                    else if (!measureItems.TryGetValue(mi, out var existing) || existing.Length < sylls.Count)
                        measureItems[mi] = spacers.MoveToImmutable();
                    maxIndex = Math.Max(maxIndex, endMeasure);
                }
                j++;
            }
            return j;
        }

        // A run wraps within its OWN section's bars (up to the next section start) so a
        // short section's verse 2 doesn't overrun into the next section; a top-level run
        // wraps at the whole piece's length.
        int SectionWrap(int startMeasure)
        {
            // In BARS: the starts are model indices, totalBars already a bar count.
            int startBar = Bar(startMeasure);
            int sectionEnd = totalBars;
            foreach (var st in sectionStartMeasure.Values)
            {
                int stBar = Bar(st);
                if (stBar > startBar && stBar < sectionEnd)
                    sectionEnd = stBar;
            }
            return sectionEnd - startBar;
        }
        static int VersesFrom(int bars, int wrapBars) =>
            wrapBars > 0 && bars > 0 ? (bars + wrapBars - 1) / wrapBars : 1;

        // Rows stack per section start; a `verse N { }` takes the next free row too and
        // keeps its number as the row's label.
        var nextVerseBySection = new Dictionary<int, int>();

        // One line at an absolute start: wrap within the section, count at the start's
        // next free row, label it with the verse's number, and remember where the next
        // line at this start begins.
        void PlaceVerse(IReadOnlyList<SyntaxNode> run, int start, int label, bool hideLabel)
        {
            int wrap = SectionWrap(start);
            int vb = nextVerseBySection.TryGetValue(start, out var v0) ? v0 : 1;
            int bars = PlaceRun(run, start, wrap, vb, hideLabel, label);
            int next = vb + VersesFrom(bars, wrap);
            if (!nextVerseBySection.TryGetValue(start, out var cur) || next > cur)
                nextVerseBySection[start] = next;
        }

        // Every written-out occurrence of a section, so a reprise's row carries its
        // words too (fallback: the first start, same as the note-bound path).
        List<int> StartsFor(string sectionName)
        {
            if (sectionAllStarts != null && sectionAllStarts.TryGetValue(sectionName, out var all) && all.Count > 0)
                return all;
            // A section the form does not play has no bars: its words stand nowhere. They were
                // set from bar 1, over the words that are sung there (found writing a band
                // chart to try the grammar, 2026-11-12: a form shortened to find a fault drew the
                // dropped section's words and warned of them).
                return sectionStartMeasure.TryGetValue(sectionName, out int only) ? [only] : [];
        }

        foreach (var block in blocks)
        {
            // By-part track (`lyrics name { section A { .. } .. }`): each inner
            // section's verse spreads across THAT named section's bars — the `section
            // NAME { … }` wrapper is structure, not literal "section"/"NAME" syllables
            // (which is what the flat reader below would otherwise emit). Plays
            // and `verse N { }` verses read exactly as on the note-bound path.
            if (block.HasSections)
            {
                foreach (var section in block.Sections)
                    PlaceSectionOccurrences(SectionLyricMeasures(section).ToList(),
                        StartsFor(section.SectionName), section.SectionName, PlaceVerse);
                continue;
            }

            string? enclosing = null;
            for (var n = block.Parent; n != null; n = n.Parent)
            {
                if (n is SectionDeclarationSyntax section
                    && sectionStartMeasure.ContainsKey(section.SectionName))
                {
                    enclosing = section.SectionName;
                    break;
                }
            }

            if (enclosing != null)
            {
                PlaceSectionOccurrences(block.Syllables.ToList(), StartsFor(enclosing), enclosing, PlaceVerse);
                continue;
            }
            // Written in a section the form does not play: no bars, no words (as above).
            if (EnclosingSectionName(block) != null)
                continue;

            // Top level, no section to repeat under: take the first verse only (also
            // flattens away any stray brackets so they never render as literal words)
            // and wrap at the whole piece's length into stacked verses.
            int vb0 = nextVerseBySection.TryGetValue(0, out var t0) ? t0 : 1;
            int barCount = PlaceRun(FirstVerse(block.Syllables.ToList()), 0, totalBars, vb0);
            nextVerseBySection[0] = vb0 + VersesFrom(barCount, totalBars);
        }

        if (maxIndex < 0)
            return ImmutableArray<Measure>.Empty;

        var emptyBar = ImmutableArray.Create<MusicItem>(
            new RestItem(measureLen, 0, 0) { IsSpacer = true });
        var measures = ImmutableArray.CreateBuilder<Measure>(maxIndex + 1);
        for (int i = 0; i <= maxIndex; i++)
        {
            // A measure that is one half of a split bar says so — whether or not this row
            // wrote that bar: its bar lines and its length must agree with the music's.
            var (isHead, isTail, cut) = ChordNameCollector.SplitHalfAt(splits, i);
            var items = measureItems.TryGetValue(i, out var it) ? it
                : isHead ? ImmutableArray.Create<MusicItem>(new RestItem(cut, 0, 0) { IsSpacer = true })
                : isTail ? ImmutableArray.Create<MusicItem>(new RestItem(measureLen - cut, 0, 0) { IsSpacer = true })
                : emptyBar;
            // A row bar keeps its WRITTEN barline type (plain `|` = Single, so a
            // standalone lyrics-only lead sheet still shows its measure grid). The
            // score-wide barline sync merges these harmlessly with any music staff
            // (Stronger picks the significant one at each boundary).
            // ⚠️ The last measure used to get BarlineType.Final here — removed with the
            // same rule in MeasureCollector.FinalizeMeasures: `|.` is written, not inferred.
            var end = isHead ? BarlineType.None
                : barEnds.TryGetValue(i, out var typed) ? typed : BarlineType.Single;
            var start = repeatOpens.Contains(i) ? BarlineType.RepeatStart : BarlineType.None;
            // `:|` meeting `|:` at one boundary is ONE combined glyph — the same
            // back-to-back fold the music path applies in FinalizeMeasures
            // (LILYPOND-REF: scm/bar-line.scm ":|.|:" is a single declared bar line).
            if (start == BarlineType.RepeatStart && i > 0
                && measures[i - 1].EndBarline
                    is BarlineType.RepeatEnd or BarlineType.RepeatBoth)
            {
                if (measures[i - 1].EndBarline == BarlineType.RepeatEnd)
                    measures[i - 1] = measures[i - 1] with { EndBarline = BarlineType.RepeatBoth };
                start = BarlineType.None;
            }
            measures.Add(new Measure(items, start, end, null, 0, 0,
                hasBreakAfter: isHead, breaksMidBar: isHead, continuesBar: isTail));
        }
        return measures.MoveToImmutable();
    }

    /// <summary>
    /// Extracts one bar's lyric syllables (text + connector) from a lyric-measure node,
    /// applying the hyphen ("a-" / "-" / "--") and extender ("~" / "_") markers — the
    /// barline token and melisma-only markers are dropped.
    /// </summary>
    private static List<(string Text, LyricConnectorType Conn, int Pos)> RowSyllables(SyntaxNode measureNode)
    {
        var result = new List<(string, LyricConnectorType, int)>();
        void SetPrevConnector(LyricConnectorType conn)
        {
            if (result.Count > 0)
                result[^1] = (result[^1].Item1, conn, result[^1].Item3);
        }

        for (int i = 0; i < measureNode.SlotCount; i++)
        {
            var child = measureNode.GetChild(i);
            if (child == null) continue;
            var (role, text, pos) = LyricSyllableReader.Read(child);
            if (role != LyricSyllableReader.Marker.Blank && string.IsNullOrEmpty(text)) continue;

            switch (role)
            {
                case LyricSyllableReader.Marker.Barline:
                    break; // a measure boundary, never a word
                case LyricSyllableReader.Marker.Hyphen:
                    SetPrevConnector(LyricConnectorType.Hyphen);
                    break;
                // A row holds no notes, so an extender/melisma marker just draws an
                // extender line off the previous syllable.
                case LyricSyllableReader.Marker.Extender:
                case LyricSyllableReader.Marker.Melisma:
                    SetPrevConnector(LyricConnectorType.Extender);
                    break;
                case LyricSyllableReader.Marker.Blank:
                    result.Add(("", LyricConnectorType.None, pos));
                    break;
                case LyricSyllableReader.Marker.HyphenWord:
                    result.Add((text, LyricConnectorType.Hyphen, pos));
                    break;
                default: // Syllable
                    result.Add((text, LyricConnectorType.None, pos));
                    break;
            }
        }
        return result;
    }

    /// <summary>(measureIndex, itemIndex, timing, busy) of every note/chord (not rests) in a
    /// voice's measures — the notes a lyric line's syllables map onto. The timing
    /// (musical moment in the measure) lets a bound voice's syllable land over its real
    /// column even when that voice's rhythm differs. <c>Busy</c> marks a note the voice
    /// reaches IN a melisma: it takes no syllable of its own.</summary>
    /// <remarks>
    /// LILYPOND-REF: lily/lyric-combine-music-iterator.cc — a syllable is taken for a note
    ///   only when the voice is not <c>melisma_busy</c>; ly/engraver-init.ly
    ///   <c>melismaBusyProperties</c> lists <c>slurMelismaBusy</c> and <c>tieMelismaBusy</c>
    ///   (set by the Slur and Tie engravers while a slur or tie runs).
    /// So a slur's FIRST note takes a syllable and every note after it, up to and including
    /// the one that closes it, is busy; a note a tie arrives at is busy. A rest never is — it
    /// is no slot at all — but a slur runs on across it. Owner's decision 2026-09-24
    /// (session 569): Lily# used to hand every note a syllable and let only the lyric-side
    /// markers hold one, so <c>c'4( d e) f</c> with <c>la __ la</c> put the second syllable on
    /// e where LilyPond puts it on f.
    /// <para>A grace note is no slot, and a slur or tie that opens on one does not hold the main
    /// note after it: that note takes the syllable (pending_grace_moment_, with includeGraceNotes
    /// off, its default). Until 2026-11-04 a grace note took a syllable here, and every word of
    /// the bar stood a note early.</para>
    /// LILYPOND-REF: lily/lyric-combine-music-iterator.cc:298-338 Lyric_combine_music_iterator::process
    /// </remarks>
    internal static List<(int MeasureIndex, int ItemIndex, Fraction Timing, bool Busy, bool TieHeld)> BuildNoteIndices(
        IReadOnlyList<Measure> measures)
    {
        var noteIndices = new List<(int MeasureIndex, int ItemIndex, Fraction Timing, bool Busy, bool TieHeld)>();
        bool slurOpen = false, tiedIn = false, openedOnGrace = false;
        for (int m = 0; m < measures.Count; m++)
        {
            var timing = Fraction.Zero;
            var items = measures[m].Items;
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                var (isNote, slurStart, slurEnd, tieStart) = item switch
                {
                    NoteItem n => (true, n.HasSlurStart, n.HasSlurEnd, n.HasTieStart),
                    ChordItem c => (true, c.HasSlurStart, c.HasSlurEnd, c.HasTieStart),
                    RestItem r => (false, r.HasSlurStart, r.HasSlurEnd, false),
                    _ => (false, false, false, false),
                };
                if (isNote && item.GraceTime)
                {
                    openedOnGrace |= !slurOpen && !tiedIn && (slurStart || tieStart);
                    tiedIn = tieStart;
                }
                else if (isNote)
                {
                    // TieHeld says WHICH hold it is, for the overflow warning's advice: a tied
                    // note is held whatever slur it also sits in.
                    noteIndices.Add((m, i, timing, !openedOnGrace && (slurOpen || tiedIn), !openedOnGrace && tiedIn));
                    tiedIn = tieStart;
                    openedOnGrace = false;
                }
                else if (item.Duration > Fraction.Zero)
                    tiedIn = false;   // a tie does not reach across a rest
                // The slur state AFTER this item: a closing note is still inside (busy
                // above), and a note that closes one slur and opens the next keeps it open.
                if (slurEnd) slurOpen = false;
                if (slurStart) slurOpen = true;
                timing += item.Duration;
            }
        }
        return noteIndices;
    }

    /// <summary>The first expanded-measure index a lyrics block aligns to: the start of
    /// the section it is written in (0 when it is top-level or its section was never
    /// reached by the structure).</summary>
    private static int ResolveStartMeasure(
        LyricsBlockSyntax lyricsBlock, IReadOnlyDictionary<string, int> sectionStartMeasure)
    {
        for (var n = lyricsBlock.Parent; n != null; n = n.Parent)
            if (n is SectionDeclarationSyntax section
                && sectionStartMeasure.TryGetValue(section.SectionName, out int start))
                return start;
        return 0;
    }

    /// <summary>The name of the section a flat lyrics block is written inside, or null
    /// at top level — used to repeat its verse under every occurrence of that section.</summary>
    private static string? EnclosingSectionName(LyricsBlockSyntax block)
    {
        for (var n = block.Parent; n != null; n = n.Parent)
            if (n is SectionDeclarationSyntax section)
                return section.SectionName;
        return null;
    }

    /// <summary>The lyric measures of a lyric-track inner section (the nodes between
    /// its name and closing brace).</summary>
    private static IEnumerable<SyntaxNode> SectionLyricMeasures(SectionDeclarationSyntax section)
    {
        // Slots: 0 keyword, 1 '~', 2 name, 3 label, 4 '{', items, n-1 '}' — tokens skipped.
        for (int i = 3; i < section.SlotCount - 1; i++)
            if (section.GetChild(i) is SyntaxNode node and not SyntaxTokenNode)
                yield return node;
    }
}
