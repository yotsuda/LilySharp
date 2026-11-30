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
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Collects every chord-name source into <see cref="ChordNameItem"/>s: inline marks on
/// notes (<c>c:m</c>, added by the main walk via <see cref="AddInline"/>), parallel
/// <c>chordnames { … }</c> streams, and independent <c>chords name { … }</c> rows.
/// Pulled out of <see cref="MeasureCollector"/> so all chord-name logic — symbol
/// resolution and the chord-row rhythm — lives in one place. The collection-time
/// context it needs (the section→measure map, the time signature, the current staff
/// index) is passed in, as it is built by the main pass.
/// </summary>
internal sealed class ChordNameCollector
{
    private readonly List<ChordNameItem> _items = new();
    private readonly List<ChordRowGridWarning> _gridWarnings = new();

    /// <summary>What the row's grid walk recorded as a side effect — read back by
    /// <c>ChordRowGridValidator</c> (the BeamPairingValidator pattern: the warning
    /// can never disagree with what is drawn, because the walk that draws is the
    /// walk that recorded it).</summary>
    public IReadOnlyList<ChordRowGridWarning> GridWarnings => _gridWarnings;

    /// <summary>How this score spells a chord symbol — <c>layout { chordNames …
    /// minorChords … }</c>, set by the collector once the plan is resolved (before any
    /// row is walked). <see cref="Semantics.ChordSpelling.Default"/> until then, which is
    /// what a book that writes neither key gets.</summary>
    public Semantics.ChordSpelling Spelling { get; set; } = Semantics.ChordSpelling.Default;

    /// <summary>The score's <c>layout { chordDiagrams written|none|all }</c> — which chords draw
    /// a diagram — set by the collector with <see cref="Spelling"/>, before any row is walked.</summary>
    public Semantics.ChordDiagramScope DiagramScope { get; set; }

    /// <summary>The score's <c>layout { chordTuning … }</c> word as written, or null when absent
    /// (the guitar) — set by the collector with <see cref="DiagramScope"/>.</summary>
    public string? TuningWord { get; set; }

    /// <summary><c>chordDiagrams all</c>: every chord name draws a diagram.</summary>
    private bool DiagramsAll => DiagramScope == Semantics.ChordDiagramScope.All;

    /// <summary>The file's shape table (<c>chordShapes { … }</c>: the chords that draw wherever
    /// they are named, <see cref="LilySharp.Core.Music.ChordShapeTable"/>), or null — set by the
    /// collector with <see cref="DiagramScope"/>.</summary>
    public LilySharp.Core.Music.ChordShapeTable? Table { get; set; }

    /// <summary>The fretted tuning of the staff the row being collected stands over
    /// (<see cref="Semantics.ChordDiagramScores.StaffWord"/> / <see cref="Semantics.ChordDiagramScores.RowStaffWord"/>),
    /// or null (a lead-sheet row, a piano staff) — set by the collector before each row.</summary>
    public TuningType? RowStaffTuning { get; set; }

    /// <summary>How many semitones down the row being collected names its chords
    /// (<see cref="Semantics.ConcertPitch.ChordNameDrop"/>: the staff it stands over prints a
    /// transposing part for its player), 0 for as written — set by the collector before each row.</summary>
    public int RowNameDrop { get; set; }

    /// <summary>How many semitones the row's LETTERS stand above what sounds
    /// (<see cref="Semantics.ChordTrackPitch.TypedDrop"/>: a track typed <c>for</c> a transposing
    /// part in its player's letters), 0 for a sounding track — set with <see cref="RowNameDrop"/>.
    /// The structure is moved by it first, so the MIDI, the hover and the diagrams read what sounds.</summary>
    public int RowTypedDrop { get; set; }

    /// <summary>The semitones the file's and the score's <c>transpose</c> move the row by
    /// (<see cref="Semantics.FileTranspose"/>), 0 for none — set by the collector before each row,
    /// beside <see cref="RowInterval"/>, which moves the NAMES. This one decides the DIAGRAMS:
    /// under a transpose a written shape is the written chord's, so the row draws the moved
    /// chord's usual shape instead (<see cref="DiagramOf"/>).</summary>
    public int RowShift { get; set; }

    /// <summary>The c→target interval of the file's and the score's own <c>transpose</c>, or null: the
    /// row's names move by it as the score's notes do (owner's report 2026-11-03; the file's since
    /// 2026-11-16). Set with <see cref="RowShift"/>, which carries its semitones for the diagrams.</summary>
    public (int Step, int Alter)? RowInterval { get; set; }

    /// <summary>
    /// True while a row is collected that the SAME track on the SAME tuning is placed AGAIN
    /// below (<c>chords prog</c> over <c>chords prog as roman</c>): its entries draw no
    /// diagram — the LAST such row draws the shapes, under every name of the track, and an
    /// earlier row would print each of them again (owner's request 2026-11-01: name, name,
    /// diagram). Set by the collector before each row; a different tuning (a row over a
    /// ukulele part) is a different diagram and draws.
    /// </summary>
    public bool DiagramsDrawOnALaterRow { get; set; }

    /// <summary>The <c>@todo</c> a chords-row entry or rest carries (docs/todo-memo-design.md §5),
    /// as <see cref="ChordNameItem.TodoKey"/> / <see cref="ChordNameItem.TodoMemo"/> /
    /// <see cref="ChordNameItem.TodoBelow"/> hold it — read the way a note's is
    /// (<c>MeasureCollector.TodoKeyOf</c>): the marks are the host's child nodes.</summary>
    /// <remarks>An <c>@or</c> (<see cref="Semantics.OrAnnotation"/>) is shown the same way, in grey,
    /// its memo the first candidate (<c>or Bm?</c>) — owner's decision 2026-11-17, the way Orecchiante
    /// had written <c>@todo("or Bm?")</c>. Beside a <c>@todo</c>, the todo's red ring stands and the
    /// candidate follows its memo.</remarks>
    private static (string? Key, string? Memo, bool Below, bool Grey) TodoOf(SyntaxNode host)
    {
        string? orMemo = Semantics.OrAnnotation.OfHost(host) is { Problem: null } or ? or.Memo : null;
        foreach (var child in host.ChildNodes())
            if (Semantics.TodoAnnotation.Of(child) is { } todo)
            {
                string? memo = string.IsNullOrEmpty(todo.Memo) ? null : todo.Memo;
                if (orMemo != null)
                    memo = memo == null ? orMemo : memo + "  " + orMemo;
                return (todo.Key ?? "", memo, child is MusicMarkSyntax mark && mark.ForcedAbove == false, false);
            }
        return orMemo != null ? ("", orMemo, false, true) : (null, null, false, false);
    }

    /// <summary>
    /// The diagram spec a row entry draws under its symbol, or null: a WRITTEN shape (owner's
    /// decision 2026-09-28) — else the chordShapes table's shape for the chord (<see cref="Table"/>,
    /// in the section the entry is written in) — in a <c>chordDiagrams all</c> score, else the
    /// default shape of <paramref name="structure"/> (the chord the entry names, a degree resolved
    /// in its key) — on the staff's fretted instrument's tuning, else the layout's, else the
    /// guitar's (<see cref="Semantics.ChordDiagramsKey.Resolve"/>); never under <c>chordDiagrams none</c>.
    /// </summary>
    private string? DiagramOf(ChordEntrySyntax entry, LilySharp.Core.Music.ChordStructure? structure)
    {
        var words = entry.ShapeWords;
        if (DiagramsDrawOnALaterRow
            || (words.Count == 0 && !DiagramsAll && Table == null)
            || Semantics.ChordDiagramsKey.Resolve(DiagramScope, TuningWord, RowStaffTuning) is not { } tuning)
            return null;
        // Under a transpose the written shapes are the WRITTEN chord's (FileTranspose's
        // remarks): the diagram draws the shifted chord's usual shape — a written shape still
        // asks for a diagram, it just cannot be the one drawn, so the entry is read as if the
        // score drew every chord. The spelling does not matter to a shape (pitch classes
        // decide it), so the pressed name is read in C.
        bool drawsDefault = DiagramsAll;
        if (RowShift != 0 && structure != null)
        {
            structure = structure.Pressed(Semantics.FileTranspose.RowDrop(0, RowShift), 0);
            drawsDefault |= words.Count > 0;
            words = [];
        }
        LilySharp.Core.Music.ChordShapes.ParseWords(
            [.. words.Select(w => w.Text)], entry.SymbolText, out var shapes);
        string? section = Table != null ? Semantics.ChordDiagramScores.SectionNameOf(entry) : null;
        return LilySharp.Core.Music.ChordShapes.Drawn(tuning, shapes, drawsDefault, structure, Table, section,
            Spelling.Capo)?.FrameSpec;
    }

    /// <summary>The key timeline for Roman-numeral degrees: (start measure, tonic step
    /// 0=C..6=B, signature ±sharps) sorted ascending, so a chord's degree follows the
    /// key in force at its bar (a mid-piece modulation re-bases the degrees). Set by
    /// the collector before use; defaults to C major.</summary>
    public IReadOnlyList<(int Measure, int TonicStep, int Sharps)> KeyByMeasure { get; set; }
        = new[] { (0, 0, 0) };

    // The `key`s the run being read writes (CollectPart's ProcessRun), by the measure each opens.
    private readonly List<(int From, int TonicStep, int Sharps)> _runKeys = new();

    /// <summary>The <c>key</c>s the row collected last writes at a bar's head, by the measure each
    /// opens — the chart's "Key: D" words over that bar (<see cref="KeyNameMarks"/>).</summary>
    public List<(int Measure, KeySignatureSyntax Key)> RowKeys { get; } = new();

    /// <summary>The (tonic step, sharps) in force at <paramref name="measure"/> — the
    /// last timeline entry that begins at or before it.</summary>
    private (int TonicStep, int Sharps) KeyAt(int measure)
    {
        // The row's own `key` (owner's decision 2026-11-16), from its bar to the run's end.
        for (int i = _runKeys.Count - 1; i >= 0; i--)
            if (_runKeys[i].From <= measure)
                return (_runKeys[i].TonicStep, _runKeys[i].Sharps);
        (int TonicStep, int Sharps) eff = (0, 0);
        foreach (var e in KeyByMeasure)
        {
            if (e.Measure <= measure) eff = (e.TonicStep, e.Sharps);
            else break;
        }
        return eff;
    }

    /// <summary>The chord's Roman degree in the key at <paramref name="measure"/>, or
    /// null with no resolved structure.</summary>
    private string? Roman(LilySharp.Core.Music.ChordStructure? structure, int measure)
    {
        if (structure == null)
            return null;
        var (tonicStep, sharps) = KeyAt(measure);
        return structure.ToRomanNumeral(tonicStep, sharps);
    }

    /// <summary>The meter timeline of the score's measures: (start measure, beats, beat type)
    /// sorted ascending — the score's meter in force at each bar, read off the music's
    /// measures (<c>MeasureCollector.MeterTimeline</c>) or, on a rows-only sheet, its section
    /// headers — so a row's bar is gridded on the meter of THAT bar. Set by the collector
    /// before any row is walked; empty falls back to the meter the walk was handed (the
    /// score's). Until 2026-11-07 every bar of a row took that one meter: a <c>G . A</c> under
    /// a section's <c>time 3/4</c> was gridded on 4/4 (LYS2009 said so, wrongly) and only the
    /// fit to the music's bar length put A on the beat; under 5/8 the groups differ outright.</summary>
    public IReadOnlyList<(int Measure, int Beats, int BeatType)> MeterByMeasure { get; set; } = [];

    /// <summary>The meter in force at <paramref name="measure"/> — the last timeline entry that
    /// begins at or before it, else the fallback the walk was handed.</summary>
    private (int Beats, int BeatType) MeterAt(int measure, int fallbackBeats, int fallbackBeatType)
    {
        (int Beats, int BeatType) eff = (fallbackBeats, fallbackBeatType);
        foreach (var e in MeterByMeasure)
        {
            if (e.Measure <= measure) eff = (e.Beats, e.BeatType);
            else break;
        }
        return eff;
    }

    /// <summary>The score's PICKUP bars, by measure, each with its length — read off the music's
    /// measures or, on a rows-only sheet, its section headers, as <see cref="MeterByMeasure"/>
    /// is, and set with it before any row is walked. A row's bar there is gridded on the beats
    /// the pickup has (<see cref="ChordRhythm.BeatsOf"/>), not on the whole meter's.</summary>
    public IReadOnlyDictionary<int, Fraction> PickupByMeasure { get; set; } = new Dictionary<int, Fraction>();

    /// <summary>The length of the pickup bar at <paramref name="measure"/>, or null for a bar
    /// that is not one.</summary>
    private Fraction? PickupAt(int measure)
        => PickupByMeasure.TryGetValue(measure, out var length) ? length : null;

    /// <summary>EVERY start measure of each section across the structure, so a chord
    /// track repeats under a reprise (A played again as "A2" gets its chords again).
    /// Null falls back to the single first-occurrence start.</summary>
    public IReadOnlyDictionary<string, List<int>>? SectionStarts { get; set; }

    /// <summary>The bars the score's line breaks split (MidBarBreakTable's remarks). A chord
    /// grid is written in BARS while the measures it fills are the model's, so a bar the
    /// table splits fills TWO measures: its symbols before the break in the first, the rest
    /// — timed from the break — in the second. Null when no bar is split.</summary>
    internal MidBarBreakTable? MidBarBreaks { get; set; }

    /// <summary>The model measure a grid bar fills: bar <paramref name="localBar"/> of a run
    /// opening at measure <paramref name="startMeasure"/>, and the split that bar carries
    /// (null for an unsplit bar).</summary>
    private int MeasureOfBar(int startMeasure, int localBar, out MidBarSplit? split)
    {
        if (MidBarBreaks is not { IsEmpty: false } table)
        {
            split = null;
            return startMeasure + localBar;
        }
        int logical = table.ToLogical(startMeasure) + localBar;
        split = table.At(logical);
        return table.ToPhysical(logical);
    }

    /// <summary>Moves the symbols emitted since <paramref name="from"/> that stand at or
    /// after <paramref name="offset"/> into the bar's second half: the next measure, timed
    /// from the break.</summary>
    private void MoveSymbolsAfterSplit(int from, int headMeasure, Fraction offset)
    {
        for (int k = from; k < _items.Count; k++)
        {
            var it = _items[k];
            if (it.MeasureIndex == headMeasure && it.Timing >= offset)
                _items[k] = it with { MeasureIndex = headMeasure + 1, Timing = it.Timing - offset };
        }
    }

    /// <summary>Which half of a split bar model measure <paramref name="physical"/> is, and
    /// the split's offset: (head, tail, offset). Both false for an unsplit bar.</summary>
    internal static (bool IsHead, bool IsTail, Fraction Offset) SplitHalfAt(MidBarBreakTable? table, int physical)
    {
        if (table is not { IsEmpty: false })
            return (false, false, Fraction.Zero);
        int logical = table.ToLogical(physical);
        if (table.At(logical) is not { } split)
            return (false, false, Fraction.Zero);
        bool isHead = table.ToPhysical(logical) == physical;
        return (isHead, !isHead, split.Offset);
    }

    /// <summary>Cuts one bar's spacers at <paramref name="offset"/> into the two halves'
    /// spacers (a spacer sounding across the cut becomes two).</summary>
    internal static (ImmutableArray<MusicItem> Head, ImmutableArray<MusicItem> Tail) SplitSpacers(
        ImmutableArray<MusicItem> rests, Fraction offset)
    {
        var head = ImmutableArray.CreateBuilder<MusicItem>();
        var tail = ImmutableArray.CreateBuilder<MusicItem>();
        var onset = Fraction.Zero;
        foreach (var r in rests)
        {
            var end = onset + r.Duration;
            if (end <= offset)
                head.Add(r);
            else if (onset >= offset)
                tail.Add(r);
            else
            {
                head.Add(new RestItem(offset - onset, 0, r.SourcePosition) { IsSpacer = true });
                tail.Add(new RestItem(end - offset, 0, r.SourcePosition) { IsSpacer = true });
            }
            onset = end;
        }
        return (head.ToImmutable(), tail.ToImmutable());
    }

    /// <summary>All collected chord-name items.</summary>
    public IReadOnlyList<ChordNameItem> Items => _items;

    /// <summary>
    /// Scales the timings of one chord row's symbols in one bar by
    /// <paramref name="to"/>/<paramref name="from"/> — the share each keeps when
    /// <c>MeasureCollector.FitRowsToMusicBars</c> refits that bar's spacers from
    /// <paramref name="from"/> to the music's <paramref name="to"/> (a pickup, a header meter
    /// longer or shorter than the book's). The symbols were gridded on the book's meter
    /// (<see cref="ChordRhythm"/>) and are drawn at their timing on the row's columns
    /// (<c>ChordNameEngraver.SymbolX</c>), so a bar refitted without them left `Am F` of a
    /// 3/2 bar at 0 and 2/4 where the twin's slots stand at 0 and 3/4
    /// (<c>LilyPondExporter.ChordBarText</c>, which scales the same way).
    /// </summary>
    internal void RescaleRowBar(int staffIndex, int measureIndex, Fraction from, Fraction to)
    {
        for (int k = 0; k < _items.Count; k++)
        {
            var it = _items[k];
            if (it.IsChordRow && it.UseTiming && it.StaffIndex == staffIndex && it.MeasureIndex == measureIndex)
                _items[k] = it with { Timing = it.Timing * to / from };
        }
    }

    /// <summary>The mutable list, for the checkpoint/resume probe only — inline
    /// <c>@chord</c> items are appended DURING the primary walk, so a resumed walk
    /// adopts this table's prefix like the collector's own lists
    /// (<c>MeasureCollector.CumulativeSideTables</c>).</summary>
    internal List<ChordNameItem> ItemsList => _items;

    /// <summary>Resets between reused collection passes.</summary>
    public void Clear()
    {
        _items.Clear();
        _gridWarnings.Clear();
        RowEndings.Clear();
        RowScoreMarks.Clear();
        RowPercents.Clear();
        RowKeys.Clear();
        _runKeys.Clear();
        MeterByMeasure = [];
        PickupByMeasure = new Dictionary<int, Fraction>();
    }

    /// <summary>Adds one inline chord name (a <c>@chord(c:m)</c> mark on a note). The
    /// main walk parses the mark text/structure and supplies the note's
    /// measure/item/onset/position. The structure lets it render as a Roman degree if the
    /// staff's attached chords are shown that way (see <see cref="ApplyDisplayMode"/>).
    /// <c>UseTiming</c> stays false — the symbol is drawn at its note's item — but
    /// <paramref name="timing"/> is the note's onset, the column the spacing prices the
    /// symbol on (see <c>MeasureCollector.CollectChordNames</c>).</summary>
    /// <returns>The symbol added — a grace column's is stamped on the column
    /// (<c>GraceColumnInfo.ChordName</c>, session 964).</returns>
    public ChordNameItem AddInline(string text, int measureIndex, int itemIndex, Fraction timing,
        int position, int staffIndex, LilySharp.Core.Music.ChordStructure? structure = null,
        int superFrom = LilySharp.Core.Music.ChordSymbolText.NoSuperscript,
        int bracketSuperFrom = LilySharp.Core.Music.ChordSymbolText.NoSuperscript,
        string? drawnShape = null, int voiceIndex = 0, bool fromItem = false)
    {
        var item = new ChordNameItem(text, measureIndex, itemIndex, position, staffIndex,
            timing: timing, structure: structure)
        {
            SuperFrom = superFrom, BracketSuperFrom = bracketSuperFrom, DrawnShape = drawnShape,
            VoiceIndex = voiceIndex,
            // A chord(…) item's: where the chord changes, and at a system's head (ItemDiagramRuns).
            IsItemName = fromItem,
        };
        _items.Add(item);
        return item;
    }

    /// <summary>Applies a display mode to the INLINE <c>@chord</c> symbols already
    /// collected on a staff (aligned/row items already carry their own mode). Called
    /// when a staff attaches chords <c>as roman</c>, so an inline mark on the same
    /// staff shows the same way instead of clashing with the track's symbol.</summary>
    public void ApplyDisplayMode(int staffIndex, ChordDisplayMode mode)
    {
        if (mode == ChordDisplayMode.Names)
            return;
        for (int k = 0; k < _items.Count; k++)
        {
            var it = _items[k];
            // Inline marks are placed by item index (UseTiming false); aligned/row
            // symbols use timing and already carry the mode.
            if (it.StaffIndex == staffIndex && !it.UseTiming)
                _items[k] = it with
                {
                    DisplayMode = mode,
                    RomanText = Roman(it.Structure, it.MeasureIndex),
                };
        }
    }

    // (CollectBlocks — the nameless `chords { }` auto-attach — was removed with the
    // form itself, LYS0032: a chord part renders only where a score places it.)

    /// <summary>
    /// Aligns a NAMED chord part's symbols above a staff
    /// (<c>staff NAME with chords CHORDPART</c>) — the same part can also feed a
    /// lead-sheet row, so a progression is written once and reused.
    /// </summary>
    public void CollectAttached(
        SyntaxNode root, string partName,
        IReadOnlyDictionary<string, int> sectionStartMeasure, int staffIndex,
        int timeBeats, int timeBeatType,
        ChordDisplayMode mode = ChordDisplayMode.Names)
    {
        CollectAligned(
            root.KindSites(SyntaxKind.ChordPartBlock).OfType<ChordPartBlockSyntax>()
                .Where(b => b.PartName == partName),
            sectionStartMeasure, staffIndex, mode, timeBeats, timeBeatType);
        // An inline @chord on this staff should follow the same display as the track.
        ApplyDisplayMode(staffIndex, mode);
    }

    private void CollectAligned(
        IEnumerable<ChordPartBlockSyntax> alignedBlocks,
        IReadOnlyDictionary<string, int> sectionStartMeasure, int staffIndex, ChordDisplayMode mode,
        int timeBeats, int timeBeatType)
    {
        var blocks = alignedBlocks.ToList();
        if (blocks.Count == 0)
            return;

        foreach (var block in blocks)
        {
            // By-part chord track: each inner section's chords align under its own
            // named section's bars — at EVERY occurrence (a reprise gets them too).
            // Flat form: the whole block aligns under the section it is written inside.
            if (block.HasSections)
                foreach (var section in block.Sections)
                    foreach (int start in StartsFor(section.SectionName, sectionStartMeasure))
                        CollectAlignedItems(SectionItems(section), start, staffIndex, mode, timeBeats, timeBeatType);
            else
                foreach (int start in BlockStarts(block, sectionStartMeasure))
                    CollectAlignedItems(block.Items, start, staffIndex, mode, timeBeats, timeBeatType);
        }
    }

    /// <summary>Every start measure a section occupies (each structure replay), or the
    /// single first-occurrence anchor when the all-starts map is absent/empty — and none for a
    /// section the form does not play, where other sections have their places.</summary>
    /// <remarks>Until session 1363 such a section was placed at measure 0: `form { A B }` with
    /// a section C written for later printed C's chords crammed into A's bars, and an excerpt
    /// score (`score practice { form practice … }`) printed every other section's chords over
    /// its own (Lab sessions/p1362/eval5 jpop r-07, r-07b). A score that has no places at all
    /// (a row read on its own) keeps the first bar.</remarks>
    private IEnumerable<int> StartsFor(string sectionName, IReadOnlyDictionary<string, int> single)
    {
        if (SectionStarts != null && SectionStarts.TryGetValue(sectionName, out var all) && all.Count > 0)
            return all;
        if (single.TryGetValue(sectionName, out int start))
            return new[] { start };
        bool placed = single.Count > 0 || SectionStarts is { Count: > 0 };
        return placed ? [] : new[] { 0 };
    }

    /// <summary>Start measures for a FLAT (in-section) chord block: every occurrence of
    /// its enclosing section, or 0 at top level.</summary>
    private IEnumerable<int> BlockStarts(SyntaxNode block, IReadOnlyDictionary<string, int> single)
    {
        for (var n = block.Parent; n != null; n = n.Parent)
            if (n is SectionDeclarationSyntax section)
                return StartsFor(section.SectionName, single);
        return new[] { 0 };
    }

    private void CollectAlignedItems(IEnumerable<SyntaxNode> items, int startMeasure, int staffIndex,
        ChordDisplayMode mode, int timeBeats, int timeBeatType)
    {
        int localMeasure = 0;
        var pending = new List<SyntaxNode>();

        // One bar's slots, placed on the meter's beat grid. r / R print the
        // no-chord symbol at their slot; a '.' prints nothing (the previous slot's
        // symbol holds — or, at a bar's head, nothing does). All occupy their slot.
        // LILYPOND-REF: scm/scheme-engravers.scm:1520-1527 Current_chord_text_engraver
        //   — general-rest-event → currentChordText = noChordSymbol;
        // LILYPOND-REF: ly/engraver-init.ly:952 noChordSymbol = "N.C.", below ignatzek-chord-names.
        void Commit()
        {
            if (pending.Count == 0)
                return;
            int mi = MeasureOfBar(startMeasure, localMeasure, out var split);
            int emittedFrom = _items.Count;
            var (barBeats, barBeatType) = MeterAt(mi, timeBeats, timeBeatType);
            ForEachSlotGroup(pending, barBeats, barBeatType, PickupAt(mi), (node, timing, _) =>
            {
                if (node is RestSyntax rest)
                {
                    var (key, memo, below, grey) = TodoOf(rest);
                    _items.Add(new ChordNameItem(
                        "N.C.", mi, itemIndex: -1, rest.RestToken.SourceStart, staffIndex,
                        useTiming: true, timing: timing)
                    { TodoKey = key, TodoMemo = memo, TodoBelow = below, TodoGrey = grey });
                }
                else if (node is ChordEntrySyntax entry)
                {
                    var (sym, structure) = ResolveChordEntry(entry, mi);
                    string? diagram = DiagramOf(entry, structure);
                    var (key, memo, below, grey) = TodoOf(entry);
                    _items.Add(new ChordNameItem(
                        sym.Text, mi, itemIndex: -1, entry.SourceStart, staffIndex,
                        useTiming: true, timing: timing, structure: structure)
                    {
                        TodoKey = key, TodoMemo = memo, TodoBelow = below, TodoGrey = grey,
                        SuperFrom = sym.SuperFrom,
                        BracketSuperFrom = sym.BracketSuperFrom,
                        RomanText = Roman(structure, mi),
                        DisplayMode = mode,
                        FrameSpec = diagram,
                        DrawnShape = diagram,
                    });
                }
            });
            // A bar the score breaks inside: the symbols after the break stand in its
            // second half, timed from the break (MidBarBreakTable's remarks).
            if (split is { } cut)
                MoveSymbolsAfterSplit(emittedFrom, mi, cut.Offset);
            pending.Clear();
        }

        foreach (var item in items)
        {
            if (item is BarlineSyntax alignedBar)
            {
                if (Semantics.ChordRowBarLines.Closes(alignedBar, pending.Count > 0))
                {
                    Commit();
                    localMeasure++;
                }
                continue;
            }
            // An ending's `]` with no bar line after it closes its bar (ChordRowBarLines.EndCloses).
            if (item is VoltaEndSyntax alignedEnd && Semantics.ChordRowBarLines.EndCloses(alignedEnd, pending.Count > 0))
            {
                Commit();
                localMeasure++;
                continue;
            }
            if (item is ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax)
                pending.Add(item);
        }
        Commit();
    }

    /// <summary>
    /// The <c>break</c> / <c>noBreak</c> / <c>pageBreak</c> / <c>noPageBreak</c> written in the
    /// file's chords tracks — EVERY track, placed in the score or not — each at the model
    /// measure it stands after (owner's decision 2026-11-13: a break is the score's, taken
    /// from every part and chords track; <c>MeasureCollector.TakeBreaksFromEveryPart</c> lays
    /// them on the measures). Null when no track writes one, which is almost every file.
    /// </summary>
    /// <remarks>
    /// WHERE A WORD STANDS is what a part's music reads (<c>MeasureBuilder.SetBreak</c>'s two
    /// arms): after the bar's chords (<c>F break |</c>) it is that bar's; before any chord of
    /// its bar (<c>| break G</c>, <c>| break |</c>, after the last bar line) it is the bar
    /// before's — the section before's last bar at a section's head — and the very first
    /// bar's own when nothing is before it. With chords on both sides it is LYS1069 and is
    /// passed by. A split bar's break stands after its second half. The bars are counted as
    /// <see cref="CollectPart"/> counts them, and a section this score's form does not play
    /// places nothing. Reads <see cref="SectionStarts"/> and <see cref="MidBarBreaks"/>.
    /// </remarks>
    internal List<WrittenBreak>? WrittenBreaks(SyntaxNode root, IReadOnlyDictionary<string, int> sectionStartMeasure)
    {
        List<WrittenBreak>? found = null;
        // Green pre-filter: only a block that holds one of the words is made red.
        foreach (var site in root.GreenSites(static g => (
            g.Kind == SyntaxKind.ChordPartBlock && HoldsABreak(g), Descend: true)))
        {
            if (site is not ChordPartBlockSyntax block)
                continue;
            string track = block.PartName ?? SyntaxFacts.UnnamedChordsName;
            if (block.HasSections)
            {
                foreach (var section in block.Sections)
                    if (Plays(section.SectionName))
                        foreach (int start in StartsFor(section.SectionName, sectionStartMeasure))
                            Run(SectionItems(section).ToList(), start, track);
            }
            else
            {
                SectionDeclarationSyntax? inside = null;
                for (var n = block.Parent; n != null && inside == null; n = n.Parent)
                    inside = n as SectionDeclarationSyntax;
                if (inside == null || Plays(inside.SectionName))
                    foreach (int start in BlockStarts(block, sectionStartMeasure))
                        Run(block.Items.ToList(), start, track);
            }
        }
        return found;

        bool Plays(string section) => sectionStartMeasure.ContainsKey(section)
            || (SectionStarts != null && SectionStarts.TryGetValue(section, out var all) && all.Count > 0);

        void Run(List<SyntaxNode> items, int startMeasure, string track)
        {
            int localMeasure = 0;
            bool chordsBefore = false;
            for (int i = 0; i < items.Count; i++)
            {
                switch (items[i])
                {
                    case BarlineSyntax bar:
                        // CollectPart.ProcessRun's count (Semantics.ChordRowBarLines).
                        if (Semantics.ChordRowBarLines.Closes(bar, chordsBefore))
                            localMeasure++;
                        chordsBefore = false;
                        break;
                    case VoltaEndSyntax end when Semantics.ChordRowBarLines.EndCloses(end, chordsBefore):
                        localMeasure++;
                        chordsBefore = false;
                        break;
                    case ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax:
                        chordsBefore = true;
                        break;
                    case BreakSyntax brk:
                        bool chordsAfter = false;
                        for (int k = i + 1; k < items.Count && items[k] is not BarlineSyntax && !chordsAfter; k++)
                            chordsAfter = items[k] is ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax;
                        if (chordsBefore && chordsAfter)
                            break;      // inside the bar: LYS1069, read by nobody
                        int head = MeasureOfBar(startMeasure, localMeasure, out var split);
                        int measure = chordsBefore || head == 0 ? head + (split != null ? 1 : 0) : head - 1;
                        (found ??= new List<WrittenBreak>()).Add(
                            new WrittenBreak(measure, brk.Directive, brk.SourceStart, track));
                        break;
                }
            }
        }
    }

    /// <summary>Whether any chords track of the file writes a break directive — the green
    /// question <see cref="WrittenBreaks"/> opens with, for a caller deciding whether to ask.</summary>
    internal static bool WritesABreak(SyntaxNode root)
    {
        foreach (var _ in root.GreenSites(static g => (
            g.Kind == SyntaxKind.ChordPartBlock && HoldsABreak(g), Descend: true)))
            return true;
        return false;
    }

    /// <summary>Whether a chords block's green holds a break directive, in its own items or in
    /// an inner section's (<see cref="WrittenBreaks"/>'s pre-filter).</summary>
    private static bool HoldsABreak(Syntax.InternalSyntax.GreenNode block)
    {
        for (int i = 0; i < block.SlotCount; i++)
        {
            var child = block.GetSlot(i);
            if (child == null)
                continue;
            if (child.Kind == SyntaxKind.Break)
                return true;
            if (child.Kind == SyntaxKind.SectionDeclaration)
                for (int k = 0; k < child.SlotCount; k++)
                    if (child.GetSlot(k)?.Kind == SyntaxKind.Break)
                        return true;
        }
        return false;
    }

    /// <summary>
    /// Walks ONE BAR's written slots — entries, rests, '.' extensions — on the
    /// meter's beat grid: each entry/rest opens a group that its trailing '.'
    /// slots extend, and <paramref name="emit"/> receives (node, start timing,
    /// merged duration) per group. A slot count that fits no grid shape falls
    /// back to equal division; that, and a '.' at the bar's head (its own silent
    /// group — the time still passes), are recorded in <see cref="GridWarnings"/>
    /// for ChordRowGridValidator to surface.
    /// </summary>
    private void ForEachSlotGroup(List<SyntaxNode> items, int timeBeats, int timeBeatType, Fraction? pickup,
        Action<SyntaxNode, Fraction, Fraction> emit)
    {
        var groups = SlotGroups(items, timeBeats, timeBeatType, out bool equalFallback, pickup);
        foreach (var (node, timing, dur) in groups)
            emit(node, timing, dur);
        if (equalFallback)
            _gridWarnings.Add(new ChordRowGridWarning(
                PositionOf(items[0]), items.Count, timeBeats, timeBeatType,
                pickup is { } p && p > Fraction.Zero && p < new Fraction(timeBeats, timeBeatType) ? p : null));
    }

    /// <summary>
    /// ONE BAR's written slots as groups — the one grouping every reader of a chord row
    /// shares: the page (<see cref="ForEachSlotGroup"/>) and the LilyPond twin
    /// (<c>LilyPondExporter</c>'s <c>\chordmode</c> bars). Each entry/rest opens a group its
    /// trailing '.' slots extend; a '.' at the bar's head is its own silent group (the time
    /// still passes). <paramref name="equalFallback"/> reports a slot count that fits no grid
    /// shape and was divided equally (the page's LYS2009).
    /// </summary>
    /// <param name="pickup">The bar's length when it is a pickup, shorter than the meter's bar:
    /// its slots are read on the beats it has (<see cref="ChordRhythm.BeatsOf"/>), and the
    /// equal division is of that length. Every reader hands the same one — the page
    /// (<see cref="PickupByMeasure"/>), the sound, the MusicXML and the twin.</param>
    internal static List<(SyntaxNode Node, Fraction Timing, Fraction Duration)> SlotGroups(
        IReadOnlyList<SyntaxNode> items, int timeBeats, int timeBeatType, out bool equalFallback,
        Fraction? pickup = null)
    {
        int slotCount = items.Count;
        var meterBar = new Fraction(timeBeats, timeBeatType);
        if (pickup is { } p && (p <= Fraction.Zero || p >= meterBar))
            pickup = null;
        var slots = ChordRhythm.SlotDurations(slotCount, timeBeats, timeBeatType, pickup);
        equalFallback = slots == null;
        if (slots == null)
        {
            var equal = (pickup ?? meterBar) * new Fraction(1, slotCount);
            var eq = System.Collections.Immutable.ImmutableArray.CreateBuilder<Fraction>(slotCount);
            for (int i = 0; i < slotCount; i++)
                eq.Add(equal);
            slots = eq.MoveToImmutable();
        }

        var groups = new List<(SyntaxNode, Fraction, Fraction)>();
        var timing = Fraction.Zero;
        int at = 0;
        while (at < slotCount)
        {
            var node = items[at];
            var dur = slots.Value[at];
            int next = at + 1;
            while (next < slotCount && items[next] is ChordExtendSyntax)
            {
                dur += slots.Value[next];
                next++;
            }
            // A '.' opening the group at a bar's head has nothing before it in THIS bar
            // to extend ('.' never crosses a barline): the group is the bar's silent
            // slot — it prints nothing and keeps its time. That IS the spelling for a
            // chord-less slot (owner decision 2026-09-04, HANDOFF §3; it was LYS2010, an
            // error, while `s` was the spacer).
            groups.Add((node, timing, dur));
            timing += dur;
            at = next;
        }
        return groups;
    }

    private static int PositionOf(SyntaxNode node) => node switch
    {
        RestSyntax rest => rest.RestToken.SourceStart,
        ChordExtendSyntax dot => dot.DotToken.SourceStart,
        _ => node.SourceStart,
    };

    /// <summary>The chord entries and barlines of a chord-track inner section (the
    /// nodes between its name and closing brace).</summary>
    internal static IEnumerable<SyntaxNode> SectionItems(SectionDeclarationSyntax section)
    {
        // Slots: 0 keyword, 1 '~', 2 name, 3 label, 4 '{', items, n-1 '}' — tokens skipped.
        for (int i = 3; i < section.SlotCount - 1; i++)
            if (section.GetChild(i) is SyntaxNode node and not SyntaxTokenNode)
                yield return node;
    }

    /// <summary>
    /// Collects independent chord parts (<c>chords name { … }</c>) into chord-name
    /// items. A chord row is measure-relative (GRAMMAR_AUDIT 8.1): each bar's
    /// written slots — entries, rests, '.' extensions — divide it on the meter's
    /// beat grid (<see cref="ChordRhythm.SlotDurations"/>); no durations are
    /// written.
    /// </summary>
    /// <returns>
    /// The chord row's measure skeleton: one measure per bar, each filled with
    /// invisible spacer rests at the chord rhythm. The rests are never drawn (the
    /// renderer skips chord rows) but give the layout timing columns so the bar gets
    /// width even with no music staff (standalone lead sheet).
    /// </returns>
    /// <summary>Bar count of a chord part block: one per written barline —
    /// except a lone bare '|' OPENING the run, which only anchors it — plus a
    /// trailing bar when entries follow the last barline (the same
    /// segmentation CollectPart commits by).</summary>
    public static int CountBars(ChordPartBlockSyntax block)
        => CountBars(block.Items, out _);

    /// <summary>As <see cref="CountBars(ChordPartBlockSyntax)"/>, and whether the last bar
    /// is still OPEN (entries after the last bar line) — see
    /// <see cref="SectionBarCounts.SemanticVoice.TrailingOpen"/>.</summary>
    public static int CountBars(ChordPartBlockSyntax block, out bool trailingOpen)
        => CountBars(block.Items, out trailingOpen);

    /// <summary>Bar count of a by-part chord-track inner section
    /// (<c>chords X { section NAME { … } }</c>): its chords sit directly in the section, so
    /// count them there rather than in a nested chord block.</summary>
    public static int CountSectionBars(SectionDeclarationSyntax section)
        => CountBars(SectionItems(section), out _);

    /// <summary>As <see cref="CountSectionBars(SectionDeclarationSyntax)"/>, with the
    /// open-last-bar flag.</summary>
    public static int CountSectionBars(SectionDeclarationSyntax section, out bool trailingOpen)
        => CountBars(SectionItems(section), out trailingOpen);

    /// <summary>
    /// The <c>time</c>s a chord row writes (Orecchiante's request 13, owner's decision 2026-11-16): each
    /// at the bar of its row it stands in — counted as <see cref="CountBars(IEnumerable{SyntaxNode}, out bool)"/>
    /// counts, the one rule — and whether it stands after that bar's first entry (<c>MidBar</c>:
    /// refused by the validator, and read by nobody). For <see cref="SectionMeterPlan"/>, which makes a
    /// row's change at a bar's head the score's meter from that bar, as a part's.
    /// </summary>
    internal static List<(int Bar, TimeSignatureSyntax Time, bool MidBar)> TimesAtBars(SyntaxNode container)
    {
        var found = new List<(int, TimeSignatureSyntax, bool)>();
        IEnumerable<SyntaxNode> items = container switch
        {
            ChordPartBlockSyntax block => block.Items,
            SectionDeclarationSyntax section => SectionItems(section),
            _ => [],
        };
        int bars = 0;
        bool pendingEntries = false;
        foreach (var item in items)
        {
            if (item is BarlineSyntax bar)
            {
                if (Semantics.ChordRowBarLines.Closes(bar, pendingEntries))
                    bars++;
                pendingEntries = false;
            }
            else if (item is VoltaEndSyntax end && Semantics.ChordRowBarLines.EndCloses(end, pendingEntries))
            {
                bars++;
                pendingEntries = false;
            }
            else if (item is ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax)
                pendingEntries = true;
            else if (item is TimeSignatureSyntax time)
                found.Add((bars, time, pendingEntries));
        }
        return found;
    }

    private static int CountBars(IEnumerable<SyntaxNode> items, out bool trailingOpen)
    {
        int bars = 0;
        bool pendingEntries = false;
        foreach (var item in items)
        {
            if (item is BarlineSyntax bar)
            {
                // Mirror ProcessRun (Semantics.ChordRowBarLines, the one rule): any drift
                // here mis-sizes the row grid.
                if (Semantics.ChordRowBarLines.Closes(bar, pendingEntries))
                    bars++;
                pendingEntries = false;
            }
            else if (item is VoltaEndSyntax end && Semantics.ChordRowBarLines.EndCloses(end, pendingEntries))
            {
                bars++;
                pendingEntries = false;
            }
            else if (item is ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax)
            {
                pendingEntries = true;
            }
        }
        trailingOpen = pendingEntries;
        return bars + (pendingEntries ? 1 : 0);
    }

    /// <summary>The volta endings the row collected last writes (<c>[1. … ]</c>, or closed by
    /// its <c>:|</c>), as the brackets a part's inline endings make
    /// (<c>MeasureCollector</c>'s <c>PendingInlineVoltas</c>): the collector adds them to the
    /// score's, one bracket an ending.</summary>
    public List<VoltaBracketItem> RowEndings { get; } = new();

    /// <summary>The marks of the score the row collected last writes — the "N×" of its
    /// <c>:|*N</c> and its navigation marks (<c>fine</c>, <c>segno</c> …) — at the bars a
    /// part's would stand at (<c>MeasureCollector.NavigationMarkMeasure</c>'s rule): the
    /// collector prints each once a bar, the row's where no part wrote it. Until session 1271
    /// a row's signs repeated and jumped, and the page said neither.</summary>
    public List<MusicMarkItem> RowScoreMarks { get; } = new();

    /// <summary>The bar-repeat signs (<c>%</c>) of the row collected last, each in its bar, on the
    /// row (owner's decision 2026-11-16).</summary>
    public List<PercentRepeatItem> RowPercents { get; } = new();

    public ImmutableArray<Measure> CollectPart(
        SyntaxNode root, string partName, int staffIndex,
        IReadOnlyDictionary<string, int> sectionStartMeasure, int timeBeats, int timeBeatType,
        ChordDisplayMode mode = ChordDisplayMode.Names)
    {
        var blocks = root.KindSites(SyntaxKind.ChordPartBlock).OfType<ChordPartBlockSyntax>()
            .Where(b => b.PartName == partName).ToList();
        if (blocks.Count == 0)
            return ImmutableArray<Measure>.Empty;

        RowEndings.Clear();
        RowScoreMarks.Clear();
        RowPercents.Clear();
        RowKeys.Clear();
        var measureItems = new Dictionary<int, ImmutableArray<MusicItem>>();
        // Where each bar's text ends (Commit), and the bar line about to close the bar being read.
        var measureEnds = new Dictionary<int, int>();
        int closingAt = -1;
        // Source barline types per measure. A chord row carries its own `|`, `:|`,
        // `||` etc. so a standalone lead sheet draws a real measure grid (and the
        // score-wide barline sync propagates a repeat/final set here into the music
        // staves of a mixed score, exactly as for a written staff). End barline
        // defaults to Single (a drawn boundary); the last bar is finalised below.
        var measureStartBar = new Dictionary<int, BarlineType>();
        var measureEndBar = new Dictionary<int, BarlineType>();
        int maxIndex = -1;
        int lastWrittenBar = -1;

        // Process one run of chord items (flat block, or one inner section) whose
        // first bar sits at absolute measure <paramref>startMeasure</paramref>.
        void ProcessRun(IEnumerable<SyntaxNode> items, int startMeasure)
        {
            int localMeasure = 0;
            _runKeys.Clear();
            // Chord entries AND rests: r / R print the no-chord symbol at their
            // moment, s prints nothing; all three advance the timing like an entry
            // (EmitChordPartMeasure). Same rule as the attached path.
            // LILYPOND-REF: scm/scheme-engravers.scm:1520-1527 Current_chord_text_engraver
            //   — general-rest-event (r and R, not s) → currentChordText = noChordSymbol.
            var pending = new List<SyntaxNode>();
            var pendingStart = BarlineType.None;
            // The ending being read: its mark and the measure it opened at.
            (InlineVoltaSyntax Mark, int First)? ending = null;
            void CloseEnding(int last, bool hooked)
            {
                if (ending is { } open)
                    RowEndings.Add(new VoltaBracketItem(open.First, Math.Max(open.First, last),
                        open.Mark.PrintedText, hooked, open.Mark.SourceStart));
                ending = null;
            }

            // The measure a bar of the run ENDS in: its second half where the score breaks it.
            int EndMeasureOfBar(int local)
            {
                int mi = MeasureOfBar(startMeasure, local, out var split);
                return split != null ? mi + 1 : mi;
            }

            // Close the current measure with the given end barline (None = trailing
            // measure, no written closer → defaults to Single in the build below).
            void Commit(BarlineType endBar)
            {
                int mi = MeasureOfBar(startMeasure, localMeasure, out var split);
                // A bar the score breaks inside fills TWO measures: the slots before the
                // break, then the rest timed from it; its written end bar line is the
                // second half's (MidBarBreakTable's remarks).
                int endMeasure = split != null ? mi + 1 : mi;
                // Where the bar's text ends — the bar line closing it, else its last entry — as a
                // part's bar has it (Measure.SourceEnd): the preview lights the bar the editor's
                // caret is in by it. A row's bar had none, so a bar of one chord held the caret
                // nowhere and the next bar on the line lit instead (owner's report 2026-11-16: a
                // click on bar 13 of My Life lit bar 16, the line's one bar of two chords).
                if (pending.Count > 0)
                {
                    // (with no bar line, just past the last entry: a bar of one letter still spans)
                    int textEnd = closingAt >= 0 ? closingAt : pending[^1].Span.End;
                    measureEnds[mi] = textEnd;
                    if (endMeasure != mi)
                        measureEnds[endMeasure] = textEnd;
                }
                closingAt = -1;
                // `%`: the bar before, again — the sign in the bar, no names (RowPercents).
                if (pending.Count == 1 && pending[0] is PercentMarkSyntax percent)
                {
                    RowPercents.Add(new PercentRepeatItem(mi, percent.SourceStart, staffIndex));
                    maxIndex = Math.Max(maxIndex, endMeasure);
                    pending.Clear();
                }
                if (pending.Count > 0)
                {
                    int emittedFrom = _items.Count;
                    var (barBeats, barBeatType) = MeterAt(mi, timeBeats, timeBeatType);
                    var rests = EmitChordPartMeasure(pending, mi, staffIndex, barBeats, barBeatType, mode);
                    if (split is { } cut)
                    {
                        MoveSymbolsAfterSplit(emittedFrom, mi, cut.Offset);
                        (measureItems[mi], measureItems[mi + 1]) = SplitSpacers(rests, cut.Offset);
                    }
                    else
                        measureItems[mi] = rests;
                }
                if (pending.Count > 0)
                    maxIndex = Math.Max(maxIndex, endMeasure);
                if (endBar != BarlineType.None)
                    lastWrittenBar = Math.Max(lastWrittenBar, endMeasure);
                if (pendingStart != BarlineType.None)
                    measureStartBar[mi] = pendingStart;
                if (endBar != BarlineType.None)
                    measureEndBar[endMeasure] = endBar;
                pendingStart = BarlineType.None;
                localMeasure++;
                pending.Clear();
            }

            // The endings that follow another with no ':|' between them: the one before goes
            // back all the same, and its last bar takes the repeat bar the writer left out.
            var unsaid = Semantics.ChordRowBarLines.EndingsAfterAnUnsaidRepeat(items as IReadOnlyList<SyntaxNode> ?? items.ToList());
            foreach (var item in items)
            {
                if (item is BarlineSyntax bar)
                {
                    closingAt = bar.BarTokenStart;
                    // A '|' OPENING the run closes an EMPTY chord bar, like any other
                    // written barline (the bare-barline rule; same as music and lyrics).
                    // ⚠️ IT USED TO ANCHOR THE START and create nothing. That is what put
                    // amazing-grace's chords a bar early: the book writes a leading '|' for
                    // the `partial 4` pickup, which carries no chord, and the row began at
                    // bar 1 anyway — G landed on the pickup note and the last bar got
                    // nothing (measured: the SVG was byte-identical with the '|' deleted).
                    var t = MeasureCollector.ParseBarlineType(bar.BarText);
                    if (t == BarlineType.RepeatStart)
                    {
                        // |: opens the NEXT measure; it closes what stands before it first —
                        // an empty bar too, as a bare '|' does (Semantics.ChordRowBarLines).
                        if (Semantics.ChordRowBarLines.Closes(bar, pending.Count > 0))
                            Commit(BarlineType.Single);
                        closingAt = -1;     // (it opens the next bar; no bar line of that one)
                        pendingStart = BarlineType.RepeatStart;
                    }
                    else if (t == BarlineType.RepeatBoth)
                    {
                        // :|: ends this measure AND opens the next.
                        Commit(BarlineType.RepeatEnd);
                        pendingStart = BarlineType.RepeatStart;
                    }
                    else
                    {
                        Commit(t);
                        // The `:|` an ending is written before closes it, as it closes a
                        // part's (`[1. G :|`): the bar just committed is its last.
                        if (t == BarlineType.RepeatEnd)
                            CloseEnding(MeasureOfBar(startMeasure, localMeasure - 1, out _), hooked: false);
                    }
                    // `:|*4`: the count over the bar just closed, as a part's and a form's.
                    if (bar.HasExplicitRepeatCount && bar.RepeatCount > 2 && localMeasure > 0)
                        RowScoreMarks.Add(new MusicMarkItem(MusicMarkType.RepeatCount,
                            bar.RepeatCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + "×",
                            EndMeasureOfBar(localMeasure - 1), bar.BarTokenStart));
                }
                // A navigation mark of the row: a sign (segno, coda) on the bar it opens, a
                // text (fine, dc …) on the bar it ends — the bar before, written at a bar line.
                else if (item is NavigationMarkSyntax nav)
                {
                    var navType = MeasureCollector.NavigationToMusicMark(nav.MarkType);
                    bool sign = MusicMarkItem.PositionOf(navType) == MusicMarkPosition.Beginning;
                    int navMeasure = pending.Count == 0 && !sign && localMeasure > 0
                        ? EndMeasureOfBar(localMeasure - 1)
                        : MeasureOfBar(startMeasure, localMeasure, out _);
                    RowScoreMarks.Add(new MusicMarkItem(navType, navMeasure, nav.SourceStart));
                }
                // A `tempo` at a bar's head (owner's decision 2026-11-16): the score's mark over the
                // bar it opens, as a part's. After a chord of its bar it is LYS1073, unread.
                // A `key` at a bar's head: this row's key from that bar (KeyAt), and its words.
                else if (item is KeySignatureSyntax rowKey && pending.Count == 0)
                {
                    int keyMeasure = MeasureOfBar(startMeasure, localMeasure, out _);
                    if (Semantics.ChordRowBarLines.KeyOf(rowKey) is { } k)
                        _runKeys.Add((keyMeasure, k.TonicStep, k.Sharps));
                    RowKeys.Add((keyMeasure, rowKey));
                }
                else if (item is TempoDeclarationSyntax rowTempo && pending.Count == 0)
                {
                    if (MeasureCollector.TempoMark(rowTempo, MeasureOfBar(startMeasure, localMeasure, out _), 0, Fraction.Zero) is { } tempoMark)
                        RowScoreMarks.Add(tempoMark);
                }
                else if (item is ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax)
                {
                    pending.Add(item);
                }
                // A row's ending (docs/inline-repeat-design.md): `[1.` opens it at the bar
                // about to be read, `]` closes it on the bar it is written in.
                else if (item is InlineVoltaSyntax opens)
                {
                    CloseEnding(MeasureOfBar(startMeasure, localMeasure - 1, out _), hooked: false);
                    if (unsaid.Contains(opens) && pending.Count == 0 && localMeasure > 0)
                        measureEndBar[MeasureOfBar(startMeasure, localMeasure - 1, out _)] = BarlineType.RepeatEnd;
                    ending = (opens, MeasureOfBar(startMeasure, localMeasure, out _));
                }
                else if (item is VoltaEndSyntax end)
                {
                    // With no bar line after it, the `]` closes its bar as one would
                    // (Semantics.ChordRowBarLines.EndCloses): `[1. A7] [2. ]` is two bars.
                    if (Semantics.ChordRowBarLines.EndCloses(end, pending.Count > 0))
                        Commit(BarlineType.Single);
                    CloseEnding(MeasureOfBar(startMeasure, pending.Count > 0 ? localMeasure : localMeasure - 1, out _), hooked: true);
                }
            }
            // A trailing measure with no closing barline still counts.
            if (pending.Count > 0 || pendingStart != BarlineType.None)
                Commit(BarlineType.None);
            // An ending nothing closed runs to the row's last bar.
            CloseEnding(MeasureOfBar(startMeasure, localMeasure - 1, out _), hooked: false);
        }

        foreach (var block in blocks)
        {
            // By-part chord track: each inner section fills its own named section's
            // bars, at EVERY occurrence. Flat form: the enclosing section's occurrences.
            if (block.HasSections)
                foreach (var section in block.Sections)
                    foreach (int start in StartsFor(section.SectionName, sectionStartMeasure))
                        ProcessRun(SectionItems(section), start);
            else
                foreach (int start in BlockStarts(block, sectionStartMeasure))
                    ProcessRun(block.Items, start);
        }
        _runKeys.Clear();   // the row's own keys are its own: no later reader of KeyAt sees them

        if (maxIndex < 0)
            return ImmutableArray<Measure>.Empty;
        // A written bar line closes a bar whether or not it holds a chord: the empty bars that END
        // a row are bars too, as the sound and the LilyPond twin always had them. A row with no
        // chord at all stays nothing to draw (above).
        maxIndex = Math.Max(maxIndex, lastWrittenBar);

        var measures = ImmutableArray.CreateBuilder<Measure>(maxIndex + 1);
        for (int i = 0; i <= maxIndex; i++)
        {
            // A measure that is one half of a split bar says so — whether or not this row
            // wrote that bar: its bar lines and its length must agree with the music's
            // (the score-wide bar-line sync merges the two by index).
            var (isHead, isTail, cut) = SplitHalfAt(MidBarBreaks, i);
            var (barBeats, barBeatType) = MeterAt(i, timeBeats, timeBeatType);
            var barLength = new Fraction(barBeats, barBeatType);
            // An empty bar (the explicit "| |" pair) gets one whole-measure spacer rest so
            // it keeps its width even with no music staff (standalone lead sheet), matching
            // how empty lyric measures work.
            var items = measureItems.TryGetValue(i, out var it) ? it
                : isHead ? ImmutableArray.Create<MusicItem>(new RestItem(cut, 0, 0) { IsSpacer = true })
                : isTail ? ImmutableArray.Create<MusicItem>(new RestItem(barLength - cut, 0, 0) { IsSpacer = true })
                : ImmutableArray.Create<MusicItem>(new RestItem(barLength, 0, 0) { IsSpacer = true });
            var start = measureStartBar.GetValueOrDefault(i, BarlineType.None);
            var end = isHead ? BarlineType.None : measureEndBar.GetValueOrDefault(i, BarlineType.Single);
            measures.Add(new Measure(items, start, end, null, 0, measureEnds.GetValueOrDefault(i),
                hasBreakAfter: isHead, breaksMidBar: isHead, continuesBar: isTail));
        }
        // ⚠️ NO AUTOMATIC FINAL BARLINE — the same rule (and the same removal) as
        // MeasureCollector.FinalizeMeasures: `|.` is written, never inferred. A chord row
        // that stamped Final here also dominated the score-wide barline merge, so it put a
        // final barline on the music staff of any lead sheet.
        return measures.MoveToImmutable();
    }

    /// <summary>
    /// Emits the chord-name items for one measure of a chord part and returns the
    /// matching invisible spacer rests. Timing comes from the bar's slot grid
    /// (<see cref="ChordRhythm.SlotDurations"/>): each entry/rest takes its slot
    /// plus its trailing '.' extensions, merged into one spacer, so <c>| C . . G7 |</c>
    /// carries two spacers (a dotted half and a quarter) just as the explicit
    /// durations used to.
    /// </summary>
    private ImmutableArray<MusicItem> EmitChordPartMeasure(
        List<SyntaxNode> entries, int measureIndex, int staffIndex, int timeBeats, int timeBeatType,
        ChordDisplayMode mode = ChordDisplayMode.Names)
    {
        var rests = ImmutableArray.CreateBuilder<MusicItem>();
        ForEachSlotGroup(entries, timeBeats, timeBeatType, PickupAt(measureIndex), (node, timing, dur) =>
        {
            int position = PositionOf(node);
            if (node is ChordEntrySyntax entry)
            {
                var (sym, structure) = ResolveChordEntry(entry, measureIndex);
                string? diagram = DiagramOf(entry, structure);
                var (key, memo, below, grey) = TodoOf(entry);
                _items.Add(new ChordNameItem(
                    sym.Text, measureIndex, itemIndex: -1, position,
                    staffIndex: staffIndex, useTiming: true, timing: timing, structure: structure,
                    isChordRow: true)
                {
                    TodoKey = key, TodoMemo = memo, TodoBelow = below, TodoGrey = grey,
                    SuperFrom = sym.SuperFrom,
                    BracketSuperFrom = sym.BracketSuperFrom,
                    RomanText = Roman(structure, measureIndex),
                    DisplayMode = mode,
                    FrameSpec = diagram,
                    DrawnShape = diagram,
                });
            }
            else if (node is RestSyntax restNode)
            {
                // r / R print "N.C." at their slot and occupy it (see ProcessRun's
                // remark). A bar-head '.' group prints nothing and occupies its slot too.
                var (key, memo, below, grey) = TodoOf(restNode);
                _items.Add(new ChordNameItem(
                    "N.C.", measureIndex, itemIndex: -1, position,
                    staffIndex: staffIndex, useTiming: true, timing: timing,
                    isChordRow: true)
                { TodoKey = key, TodoMemo = memo, TodoBelow = below, TodoGrey = grey });
            }
            // BaseDuration = the resolved fraction (Dots 0): only its Duration drives
            // the spacing spring, so a dotted/compound value spaces correctly too.
            rests.Add(new RestItem(dur, 0, position) { IsSpacer = true });
        });
        return rests.ToImmutable();
    }

    /// <summary>
    /// Resolves a chord entry — the printed symbol its token run spells — to its
    /// display text and (when the quality is registered) its structure, through
    /// the ONE string grammar <c>@chord</c> uses too
    /// (<see cref="Music.ChordStructure.TryParseChordEntry(string, out Music.ChordStructure)"/>). An unregistered
    /// quality on a valid root keeps the raw suffix: the interval set is unknown
    /// (no note expansion), but the root resolves to a Roman degree, so
    /// <c>Cm13</c> shows "Cm13" / "Im13" instead of an un-converted literal.
    /// </summary>
    private (LilySharp.Core.Music.ChordSymbolText Symbol, LilySharp.Core.Music.ChordStructure? Structure) ResolveChordEntry(
        ChordEntrySyntax entry, int measure)
    {
        var resolved = ResolveChordEntryText(entry, measure);
        if (Facts != null)
            Facts[entry.Span.Start] = new MeasureCollector.ChordHoverFacts(
                resolved.Symbol.Text, Roman(resolved.Structure, measure), TonesOf(resolved.Structure));
        return resolved;
    }

    /// <summary>Where the editor's hover facts go (<see cref="MeasureCollector.RecordsChordFacts"/>):
    /// null for every render, so a chord row records nothing it is not asked for.</summary>
    internal Dictionary<int, MeasureCollector.ChordHoverFacts>? Facts { get; set; }

    /// <summary>
    /// A symbol's tones as the chord row SOUNDS them — the window voicing the MIDI plays
    /// (<see cref="LilySharp.Core.Music.ChordVoicing"/>), lowest first, each with its octave:
    /// G7/B → B2 G3 B3 D4 F4. A symbol voices no octave of its own; this one is Lily#'s, and
    /// the hover shows it so the ear and the eye agree.
    /// </summary>
    private static System.Collections.Immutable.ImmutableArray<string> TonesOf(
        LilySharp.Core.Music.ChordStructure? structure)
    {
        var tones = System.Collections.Immutable.ImmutableArray.CreateBuilder<string>();
        if (structure == null)
            return tones.ToImmutable();
        foreach (var t in LilySharp.Core.Music.ChordVoicing.Window(structure))
            tones.Add("CDEFGAB"[((t.Step % 7) + 7) % 7] + t.Alter switch
            {
                >= 2 => "x", 1 => "#", -1 => "b", <= -2 => "bb", _ => "",
            } + t.Octave);
        return tones.ToImmutable();
    }

    private (LilySharp.Core.Music.ChordSymbolText Symbol, LilySharp.Core.Music.ChordStructure? Structure) ResolveChordEntryText(
        ChordEntrySyntax entry, int measure)
    {
        string symbol = entry.SymbolText;
        var (tonicStep, sharps) = KeyAt(measure);
        // The key at the bar spells a capo score's pressed name (ChordStructure.Pressed), and
        // the name a transposing staff's player reads (RowNameDrop) the same way: the chord that
        // many semitones down, spelled in the key that many down. The STRUCTURE stays sounding —
        // the MIDI, the hover and the diagrams read what sounds.
        return StructureOf(symbol, tonicStep, sharps) is { } typed
               && Semantics.ChordTrackPitch.Sounding(typed, symbol, RowTypedDrop, sharps) is var structure
            ? (Printed(structure, sharps), structure)
            // Unparseable root — show the raw run with no structure at all.
            : (LilySharp.Core.Music.ChordSymbolText.Flat(symbol), null);
    }

    /// <summary>The name a chord prints on this row: pressed down to its reader's letters, then moved
    /// by the score's own <c>transpose</c>, each in the key it comes to.</summary>
    private LilySharp.Core.Music.ChordSymbolText Printed(LilySharp.Core.Music.ChordStructure chord, int sharps)
    {
        if (RowNameDrop != 0)
        {
            chord = chord.Pressed(RowNameDrop, sharps);
            sharps = LilySharp.Core.Music.ChordStructure.PressedKeySharps(sharps, RowNameDrop);
        }
        if (RowInterval is { } moved)
        {
            chord = chord.TransposedBy(moved.Step, moved.Alter);
            sharps += Semantics.PitchTransposer.KeySignatureFifthsShift(moved.Step, moved.Alter);
        }
        return chord.PrintedSymbol(Spelling, sharps);
    }

    /// <summary>
    /// What a chord-row entry's symbol MEANS, in the key <paramref name="tonicStep"/> /
    /// <paramref name="sharps"/> in force at its bar — the one reading the page and the MIDI
    /// share (MidiExporter plays <c>chords { }</c> rows through it): an absolute symbol, a
    /// Roman degree of the key, or a root with an unregistered quality (a raw suffix, whose
    /// intervals are unknown). Null when not even the root parses.
    /// </summary>
    internal static LilySharp.Core.Music.ChordStructure? StructureOf(string symbol, int tonicStep, int sharps)
    {
        if (LilySharp.Core.Music.ChordStructure.TryParseChordEntry(symbol, out var parsed))
            return parsed;

        // A ROMAN degree of the key in force at this bar (Imaj7, V7, bVII, V7/V, I/3). It
        // resolves to the SAME structure an absolute symbol would give, so everything
        // downstream — the printed name, the degree the `as roman` display re-derives, the
        // transposition — is the one road. That is also what makes the WRITTEN form and the
        // DISPLAYED form independent: a chart written in degrees prints absolute names by
        // default, and one written in names prints degrees under `as roman`.
        // ⚠️ Tried AFTER the absolute parse, and the two cannot both match: an absolute
        // root is A-G, a numeral is I or V.
        if (LilySharp.Core.Music.ChordStructure.TryParseRomanEntry(symbol, tonicStep, sharps, out var degree))
            return degree;

        int slash = symbol.IndexOf('/');
        string main = slash >= 0 ? symbol[..slash] : symbol;
        string? bassText = slash >= 0 ? symbol[(slash + 1)..] : null;
        if (!LilySharp.Core.Music.ChordStructure.TryParseSymbolPitch(main, out int step, out int alter, out string qual))
            return null;
        int? bassStep = null, bassAlter = null;
        if (bassText != null
            && LilySharp.Core.Music.ChordStructure.TryParseSymbolPitch(
                bassText, out int bs, out int ba, out string bassRest)
            && bassRest.Length == 0)
        {
            bassStep = bs;
            bassAlter = ba;
        }
        return new LilySharp.Core.Music.ChordStructure(
            step, alter, LilySharp.Core.Music.ChordQuality.Major,
            bassStep, bassAlter, RawSuffix: qual);
    }
}
/// <summary>One grid fault a chord-row walk recorded, surfaced by
/// <c>ChordRowGridValidator</c>: a bar whose slot count fits no beat-grid shape
/// (the bar fell back to equal division, LYS2009). A '.' at a bar's head used to be
/// the second kind (LYS2010); since 2026-09-04 it is the silent slot and no fault.</summary>
/// <param name="Pickup">The bar's length when it is a pickup (its slots were read on the beats
/// it has, <see cref="ChordRhythm.BeatsOf"/>), else null.</param>
public readonly record struct ChordRowGridWarning(
    int SourcePosition, int SlotCount, int Beats, int BeatType, Fraction? Pickup = null);
