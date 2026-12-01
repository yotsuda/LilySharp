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

using System.Collections.Immutable;
using LilySharp.Core.Music;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Svg.Collector;

// Annotation collection for MeasureCollector: figured bass, chord names,
// cross-staff, grob overrides/reverts, articulations & text annotations, and
// trill-spanner pairing. Split out of MeasureCollector.cs as a partial class;
// same instance state, no behavior change.
public sealed partial class MeasureCollector
{
    /// <summary>
    /// Collects figured bass annotations from note/chord modifiers.
    /// </summary>
    /// <remarks>
    /// <para>LILYPOND-REF: lily/figured-bass-engraver.cc - listen_bass_figure</para>
    /// <para>
    /// Written <c>@figuredBass(6)</c> (single), <c>@figuredBass(3 5)</c> (two figures), <c>@figuredBass(6 s)</c>
    /// (with sharp). One question, asked once:
    /// <see cref="Semantics.AnnotationValues.Figures"/> answers null both for "not a
    /// figured bass" and for "spells no figures", which is the only distinction this
    /// caller ever made.
    /// </para>
    /// <para>
    /// ⚠️ There is no dotted spelling. This remark used to say "Syntax: @fig.6 …
    /// @fig.6.4"; that was the INTERNAL name the reader used to be handed, and as a
    /// spelling it does not parse — measured 2026-08-15, <c>c4@fig.6</c> reports LYS0016
    /// and produces no figure. A session read this line, believed it, and wrote a corpus
    /// claim on top of it (HANDOFF's retired ▶ ⒯ (value-site typing, NOT §2 F ⒯)⑸). If you write a spelling in a remark, parse it
    /// first. The internal name is gone from this path as of §9.5.3 ⑴.
    /// </para>
    /// </remarks>
    /// <param name="node">The note, chord or slash that carries the annotation.</param>
    /// <param name="measureIndex">Its bar.</param>
    /// <param name="itemIndex">Its item in that bar.</param>
    /// <param name="anchorTiming">Its onset from the bar's start.</param>
    /// <param name="duration">Its sounding length — what the comma form
    /// (<c>a2@figuredBass(4, 3)</c>, owner-approved 2026-11-13) divides into equal parts.</param>
    private void CollectFiguredBass(SyntaxNode node, int measureIndex, int itemIndex,
        Fraction anchorTiming, Fraction duration)
    {
        // In grace time too (session 964, GraceBodySupport.IsCarriedFiguredBass): a grace
        // column is a measure item, and FiguredBassEngraver stands the group at the grace
        // column's X (ElementCoordinator.LeadingGraceColumnHeadLeftX). Until then this returned
        // at `_v.GraceDepth > 0` and LYS4020 reported the figures.
        var articulations = ArticulationsOf(node);

        foreach (var child in articulations)
        {
            if (child is MusicMarkSyntax markSyntax)
            {
                var groups = Semantics.AnnotationValues.FigureGroups(markSyntax);
                if (groups != null)
                {
                    // The comma form: each part on an equal share of the note. The first is the
                    // note's own group; the later ones stand INSIDE the note, each at the start
                    // of its share (FiguredBassItem.UseTiming). A grace note has no length to
                    // divide (LYS1068) and keeps its first group alone, undivided.
                    bool divided = groups.Value.Length > 1 && _v.GraceDepth == 0 && duration > Fraction.Zero;
                    var share = divided ? duration * new Fraction(1, groups.Value.Length) : Fraction.Zero;
                    for (int part = 0; part < (divided ? groups.Value.Length : 1); part++)
                        _figuredBasses.Add(new FiguredBassItem(
                            groups.Value[part],
                            measureIndex,
                            itemIndex,
                            markSyntax.SourceStart,
                            _v.Cursor.StaffIndex)
                        {
                            UseTiming = part > 0,
                            Timing = divided ? anchorTiming + share * new Fraction(part, 1) : default,
                            Duration = share,
                        });
                    // One group a note: a second one is refused (LYS1067) and was drawn on
                    // the first; the first stands, as in the exports.
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Collects the chord symbols written on a note or chord — <c>@chord(c:m7)</c>, and
    /// the bare <c>@chord</c> that derives its symbol from the notes it sits on — and on a
    /// rest or a spacer (<c>s1@chord(C)</c>): a chord symbol belongs to the beat, not to a
    /// note (owner's decision 2026-09-28).
    /// </summary>
    /// <remarks>
    /// <para>
    /// One question, asked once: <see cref="Semantics.AnnotationValues.Chord(MusicMarkSyntax, ChordSpelling, out ChordStructure?, int)"/> answers
    /// null for "not a chord annotation", the empty string for "a chord annotation that
    /// names nothing itself" (bare <c>@chord</c>, and the <c>@chord()</c> the completion
    /// leaves behind), and the symbol otherwise (VALUE_SITE_AUDIT §9.5.3 ⑶).
    /// </para>
    /// <para>
    /// ⚠️ <c>@chord.c</c> leaves the '.c' outside the node (LYS0023), so it reaches here as a
    /// bare <c>@chord</c> with no argument; <c>@chord.up</c> parses to no music mark
    /// whatsoever. The net is <c>ChordNameTests.ABareChord_…</c>.
    /// </para>
    /// <para>
    /// <paramref name="anchorTiming"/> is the note's onset from its bar's start — the same
    /// moment the articulations on the note anchor at. The symbol is DRAWN at the note's
    /// item (<c>ChordNameItem.ItemIndex</c>), but it is PRICED on the bar's timing column at
    /// this moment (<c>SpacingRules.ApplyChordRowSpacing</c>), which is where LilyPond's
    /// ChordName grob would stand: a chord symbol above a note is an item in that note's
    /// paper column. Until 2026-09-05 an inline symbol carried no moment, so the spacing
    /// could not find its column and reserved nothing for it — two whole-note chords with
    /// wide names printed straight through each other (scratch/ベースタブLy/bench.lys).
    /// </para>
    /// LILYPOND-REF: scm/scheme-engravers.scm:1513 - Current_chord_text_engraver
    /// </remarks>
    private void CollectChordNames(SyntaxNode node, int measureIndex, int itemIndex,
        Fraction anchorTiming)
    {
        if (RecordsChordFacts && node is ChordSyntax or ArpeggioSyntax or ChordRepetitionSyntax)
            RecordChordFacts(node, measureIndex);
        // In grace time too (session 964, GraceBodySupport.IsCarriedChordName): the symbol is
        // the ordinary ChordNameItem at the grace's item index — ChordNameEngraver stands it on
        // the grace column (ElementCoordinator.LeadingGraceColumnHeadLeftX), and the run's
        // springs price it (GraceColumnInfo.ChordName, stamped through _v.GraceChordNames by
        // DeriveGraceColumns). Until then this returned at `_v.GraceDepth > 0`.
        var articulations = ArticulationsOf(node);

        foreach (var child in articulations)
            if (child is MusicMarkSyntax markSyntax && Semantics.ChordAnnotation.Of(markSyntax) is { } markWords)
                CollectChordName(node, markSyntax, markWords, measureIndex, itemIndex, anchorTiming);
        // A chord(…) item prints its name as a bare @chord on it would (owner's decision
        // 2026-10-31, docs/chord-syntax-design.md) — unless an @chord on it names it already;
        // spread in a << >> group, once, over its first note.
        // In a << >> group the name is the group's, read here at its start: its first chord(…) member.
        var item = node switch
        {
            ChordSyntax { ShowsName: true } named when IsFirstSpreadNote(named) => named,
            ArpeggioSyntax group => group.DescendantNodes<ChordSyntax>().FirstOrDefault(c => c.ShowsName),
            _ => null,
        };
        if (item != null && !articulations.Any(a => a is MusicMarkSyntax { Name: "chord" })
            && Music.ShapeChords.Words(item) is { IsBare: false } itemWords)
            CollectChordName(node, item, itemWords with { Problems = [], FromShapeItem = true, FromChordItem = true },
                measureIndex, itemIndex, anchorTiming);
    }

    /// <summary>Whether <paramref name="chord"/> is not being spread in a <c>&lt;&lt; &gt;&gt;</c>
    /// group (<see cref="Music.ArpeggioSpread"/>, lowest first), or is at its first note there:
    /// what the item draws over itself, it draws once.</summary>
    private bool IsFirstSpreadNote(ChordSyntax chord)
        => _v.SpreadNote is not { } spread || !ReferenceEquals(spread.Item, chord.Green)
           || spread.Note == Music.ShapeChords.Notes(chord, _partShapeTuning,
               _partSoundingShift - _chordSpelling.Capo, WrittenKeySharps(), _chordSpelling.Capo, _partFrettedTuning != null).MinBy(n => n.SoundingMidi);

    /// <summary>One chord name at <paramref name="site"/> — an <c>@chord</c> mark, or a
    /// <c>chord(…)</c> item — read from <paramref name="words"/>; see
    /// <see cref="CollectChordNames"/>.</summary>
    private void CollectChordName(SyntaxNode node, SyntaxNode site, Semantics.ChordAnnotation words,
        int measureIndex, int itemIndex, Fraction anchorTiming)
    {
        bool graceTime = _v.GraceDepth > 0;
        {
            // The chord diagram (owner's decisions 2026-09-28, HANDOFF §2 K): drawn where a
            // shape is WRITTEN — and, in a `chordDiagrams all` score, for every name, the
            // default shape when none is written (a bare @chord's derived name included) — on the
            // part's fretted instrument's tuning, else the one the score's layout names, else the
            // guitar's (ChordDiagramsKey.Resolve); `chordDiagrams none` draws none.
            var diagramTuning = Semantics.ChordDiagramsKey.Resolve(_chordDiagramScope, _chordTuningWord, _partFrettedTuning);
            // The file's shape table lists chords that draw wherever they are named, per the
            // section the mark is WRITTEN in (ChordShapeTable); read only when a table exists.
            string? section = _chordDiagramTable != null ? Semantics.ChordDiagramScores.SectionNameOf(site) : null;
            // The file's and the score's own `transpose` move the name with the notes, name by
            // name, and a written shape is the written chord's (owner's decisions 2026-11-03,
            // 2026-11-16: the file's transpose moves the whole piece).
            var move = Semantics.PitchTransposer.ChordMoveOf(PieceMove);
            Music.ChordStructure? Moved(Music.ChordStructure? chord)
                => move is { } m ? chord?.TransposedBy(m.Step, m.Alter) : chord;
            Music.ChosenShape? DiagramFor(Music.ChordStructure? derived)
                => diagramTuning is not { } dt ? null
                    : move != null && derived != null
                        ? words.DrawnMoved(dt, _chordDiagramScope == Semantics.ChordDiagramScope.All, derived, _chordDiagramTable, section, _chordSpelling.Capo)
                        : words.Drawn(dt, _chordDiagramScope == Semantics.ChordDiagramScope.All, derived, _chordDiagramTable, section, _chordSpelling.Capo);

            // The key as written here spells a capo score's pressed name (ChordStructure.Pressed),
            // and the key it comes to, a moved one.
            int keySharps = WrittenKeySharps()
                + (move is { } moved ? Semantics.PitchTransposer.KeySignatureFifthsShift(moved.Step, moved.Alter) : 0);
            var chordSymbol = Semantics.AnnotationValues.Chord(
                words, _chordSpelling, out var structure, keySharps);
            if (move != null && chordSymbol is { Text.Length: > 0 } && structure != null)
            {
                structure = Moved(structure);
                chordSymbol = structure!.PrintedSymbol(_chordSpelling, keySharps);
            }
            if (chordSymbol is not { } sym)
            {
                // @chord(x32010): a shape with no symbol. The diagram draws (on a diagram
                // score whose tuning it fits), and the name is the one its notes spell — by the
                // recognizer a bare @chord uses on notes — on the diagram tuning when the shape
                // fits it, else on the part's; or none, which LYS1038 reports. In an `all` score
                // a shape the tuning cannot take draws the default of the chord it names.
                if (words is { NamesFromDiagram: true }
                    && words.NamingShape(diagramTuning, _partTuning) is { } naming)
                {
                    var fromFrets = Moved(Semantics.ChordAnnotation.NameFromFrets(
                        naming.Frets, naming.Tuning, WrittenKeySharps()));
                    var diagram = DiagramFor(fromFrets);
                    if (diagram != null)
                        AddChordDiagram(site, diagram.FrameSpec, measureIndex, itemIndex, words.FromShapeItem);
                    if (fromFrets != null)
                    {
                        var named = fromFrets.PrintedSymbol(_chordSpelling, keySharps);
                        var shapeSymbol = _chordNameCollector.AddInline(
                            named.Text, measureIndex, itemIndex, anchorTiming, site.SourceStart,
                            _v.Cursor.StaffIndex, fromFrets, named.SuperFrom, named.BracketSuperFrom,
                            diagram?.FrameSpec, _v.Cursor.VoiceIndex, words.FromShapeItem);
                        if (graceTime)
                            (_v.GraceChordNames ??= new())[itemIndex] = shapeSymbol;
                    }
                }
                return;
            }
            string chordText = sym.Text;
            int superFrom = sym.SuperFrom;
            int bracketSuperFrom = sym.BracketSuperFrom;

            // Bare '@chord' auto-derives the symbol from the notes it's on. On a
            // chord (or a << >> arpeggio — a broken chord names the same way) we
            // recognize it; on a single note there is nothing to derive, so it
            // shows nothing — nor on a rest or a spacer, which has no notes at all
            // (AnnotationNameValidator warns there, naming the fix: write the name).
            if (chordText.Length == 0)
            {
                // Its notes have moved already: this names them as they stand.
                structure = NameFromNotes(node);
                if (structure == null)
                    return;
                var derived = structure.PrintedSymbol(_chordSpelling, keySharps);
                chordText = derived.Text;
                superFrom = derived.SuperFrom;
                bracketSuperFrom = derived.BracketSuperFrom;
            }

            // A bare @chord names its notes and writes no shape, so it draws no diagram (the
            // shape the notes spell on the staff is not a fingering) — save in an `all` score,
            // where its derived name draws the default like any name; nor does a name with no
            // shape for the tuning. Quoted text names no chord: never a diagram.
            var drawn = DiagramFor(structure);
            var symbol = _chordNameCollector.AddInline(
                chordText, measureIndex, itemIndex, anchorTiming, site.SourceStart,
                _v.Cursor.StaffIndex, structure, superFrom, bracketSuperFrom, drawn?.FrameSpec,
                _v.Cursor.VoiceIndex, words.FromShapeItem);
            if (graceTime)
                (_v.GraceChordNames ??= new())[itemIndex] = symbol;
            if (drawn != null)
                AddChordDiagram(site, drawn.FrameSpec, measureIndex, itemIndex, words.FromShapeItem);
        }
    }

    /// <summary>
    /// The chord diagram an <c>@chord</c> chose, as the page's diagram — the very item
    /// <c>@diagram(…)</c> makes, so its size, its place in the outside-staff stack, the
    /// side-by-side spacing and its drawing are that annotation's, not a second copy of them.
    /// </summary>
    /// <remarks>
    /// ★ BELOW THE NAME, which is the owner's picture (LilyPond's ChordNames standing over a
    /// FretBoards line): the diagram is an above-staff script that declares no outside-staff
    /// priority (<see cref="ArticulationItem.UnderChordName"/>), so it is in the staff's
    /// script-augmented up-skyline, and the chord-name line is placed OVER that skyline
    /// (<c>ChordNameEngraver.Calculate</c>'s line floor) — the name rises above the diagram.
    /// ⚠️ The ONE difference from <c>@diagram</c>'s item is that flag: left a 450 mover, the
    /// diagram was lifted over its own name (the name is the movers' support).
    /// ⚠️ ALWAYS ABOVE: <c>@chord</c> takes no <c>.up</c>/<c>.down</c> (the parser reads the
    /// placement word after <c>@text</c> and <c>@diagram</c> only), and a diagram under the
    /// staff with its name over it would not be a chord symbol any more.
    /// </remarks>
    private void AddChordDiagram(SyntaxNode markSyntax, string frameSpec,
        int measureIndex, int itemIndex, bool fromItem)
    {
        var diagram = new ArticulationItem(
            ArticulationType.FretFrame, measureIndex, itemIndex, true,
            markSyntax.SourceStart, _v.Cursor.StaffIndex)
        {
            // The chosen shape's spec, its barre included (a predefined shape's; the fingers it
            // carries too are not drawn on a markup diagram — FretFrameGeometry).
            FrameSpec = frameSpec,
            VoiceIndex = _v.Cursor.VoiceIndex,
            UnderChordName = true,
        };
        // A chord(…) item's: where the chord changes, and at a system's head (ItemDiagramRuns).
        _articulations.Add(fromItem ? diagram with { IsItemDiagram = true } : diagram);
        // On a grace column the run's spacing rods the box (GraceColumnInfo.FrameSpec, session 964).
        if (_v.GraceDepth > 0)
            (_v.GraceFrameSpecs ??= new())[itemIndex] = frameSpec;
    }

    /// <summary>
    /// The <c>@diagram</c> marks after a <c>&lt;&lt; &gt;&gt;</c> group's <c>&gt;&gt;</c>, over its
    /// first note — where its <c>@chord</c> name stands (review 2026-10-31, D2: the page dropped
    /// them with LYS4008 while the <c>.ly</c> twin drew them). A bare one draws the group's notes,
    /// <paramref name="midis"/>, as the part's strings fret them, as on a <c>&lt;…&gt;</c> chord.
    /// </summary>
    private void CollectGroupDiagrams(ArpeggioSyntax group, int measureIndex, int itemIndex, List<int> midis)
    {
        if (_v.GraceDepth > 0 || _v.PercentCoveredDepth > 0
            || Semantics.ChordDiagramsKey.Resolve(_chordDiagramScope, _chordTuningWord, _partFrettedTuning) is null)
            return;
        foreach (var mark in group.Articulations.OfType<MusicMarkSyntax>())
        {
            if (mark.Name != "diagram"
                || (Semantics.AnnotationValues.Frame(mark)
                    ?? (Semantics.AnnotationValues.IsNotesDiagram(mark) && midis.Count > 0
                        ? Music.ChordFingering.FrameSpec([.. midis.Distinct()],
                            Tablature.Tunings.GetTuning(_partFrettedTuning ?? TuningType.Guitar))
                        : null)) is not { } spec)
                continue;
            _articulations.Add(new ArticulationItem(
                ArticulationType.FretFrame, measureIndex, itemIndex, mark.ForcedAbove != false,
                mark.SourceStart, _v.Cursor.StaffIndex)
            {
                FrameSpec = spec,
                VoiceIndex = _v.Cursor.VoiceIndex,
                DirectionForced = mark.ForcedAbove is not null,
                UnderChordName = mark.ForcedAbove != false
                    && (PrintsAName(group) || group.DescendantNodes<ChordSyntax>().Any(c => c.ShowsName)),
                IsItemDiagram = true,
            });
        }
    }

    /// <summary>The shape a <c>diagram(…)</c> item draws. Under a score's own <c>transpose</c> a named
    /// item draws the moved chord's usual shape (owner's decision 2026-11-03: as an <c>@chord</c>
    /// does); a shape with no name has no chord to move, and stays.</summary>
    private string? ItemDiagramShape(ChordSyntax chord)
    {
        var words = Music.ShapeChords.Words(chord);
        var tuning = _partFrettedTuning ?? TuningType.Guitar;
        return Semantics.PitchTransposer.ChordMoveOf(PieceMove) is { } move && words.Structure is { } named
            ? words.DrawnMoved(tuning, all: true, named.TransposedBy(move.Step, move.Alter), capo: _chordSpelling.Capo) is { } drawn
                ? Music.ChordVoicings.Spell(drawn.Frets) : null
            : Music.ShapeChords.ShapeFor(words, tuning, _chordSpelling.Capo);
    }

    /// <summary>Whether <paramref name="host"/> — the note, chord or rest an <c>@diagram</c> is on —
    /// prints a chord name too: an <c>@chord</c> on it, or a <c>chord(…)</c> item.</summary>
    private static bool PrintsAName(SyntaxNode? host)
        => host is ChordSyntax { ShowsName: true }
           || host != null && ArticulationsOf(host).Any(a => a is MusicMarkSyntax { Name: "chord" });

    /// <summary>The key signature as WRITTEN at this point of the walk — the one a chord
    /// named from notes is spelled in (<see cref="TryNameChord"/> reads it the same way).</summary>
    private int WrittenKeySharps() => _v.Meta.KeySharps - _v.Octave.KeyShift;

    /// <summary>The open strings of the part being collected, LOW string first
    /// (<see cref="Semantics.PartHeaderDefaults.Tuning"/>): what a symbol-less
    /// <c>@chord(x32010)</c> is NAMED on when the score draws no diagrams on a tuning it fits.
    /// The guitar until a part says otherwise.</summary>
    private int[] _partTuning = Tablature.Tunings.Guitar;

    /// <summary>The fretted tuning of the part being collected
    /// (<see cref="Semantics.PartHeaderDefaults.FrettedTuning"/>), or null: what its
    /// <c>@chord</c> diagrams draw on when the layout names no <c>chordDiagrams</c> tuning.</summary>
    private TuningType? _partFrettedTuning;

    /// <summary>The score's <c>layout { chordDiagrams written|none|all }</c> — which chords draw a
    /// diagram — set with the plan (<c>CollectDefinitions</c>), before any walk.</summary>
    private Semantics.ChordDiagramScope _chordDiagramScope;

    /// <summary>The score's <c>layout { chordTuning … }</c> word as written, or null when absent
    /// (the guitar) — set with <see cref="_chordDiagramScope"/>.</summary>
    private string? _chordTuningWord;

    /// <summary>The file's shape table (<c>chordShapes { Cm7 x35343 … }</c>): the chords that
    /// draw wherever they are named — or null. Set with <see cref="_chordDiagramScope"/>.</summary>
    private Music.ChordShapeTable? _chordDiagramTable;

    /// <summary>The fretted tuning of the single staff <paramref name="voiceName"/> — the one its
    /// attached row <paramref name="rowName"/> stands over (<see cref="Semantics.ChordDiagramScores.StaffWord"/>)
    /// — or null (no part, or one that frets nothing).</summary>
    /// <remarks>⚠️ The part is PASSED, not read from the collector's part state: the harvest
    /// of the parts a score omits collects them through this same collector, which leaves the
    /// last omitted part's tuning behind (measured: <c>staff uk with chords prog</c> drew the
    /// guitar's shape until this took the name).</remarks>
    private static TuningType? StaffDiagramTuning(SyntaxNode root, RenderSpec? spec, string? voiceName, string rowName)
        => voiceName != null
           && Semantics.ChordDiagramScores.StaffWord(root, spec, voiceName, rowName) is { } word
            ? Tablature.Tunings.Parse(word)
            : null;

    /// <summary>How many semitones down a row placing chord track <paramref name="track"/> — with its
    /// own <c>for</c> <paramref name="rowFor"/> — names what the track sounds on THIS score's page:
    /// to the reading of the part the row or the track is <c>for</c>
    /// (<see cref="Semantics.ChordTrackPitch.ReaderDrop"/> — the staff below decides nothing,
    /// owner's decision 2026-10-28). The file's transpose moves the row by its interval instead
    /// (<see cref="SetRowMove"/>), so the names spell as the notes do.</summary>
    /// <remarks>Also sets the collector's <see cref="ChordNameCollector.RowTypedDrop"/>: the
    /// letters reach what sounds before the reader's reading is taken.</remarks>
    private int ChordRowDrop(SyntaxNode root, string track, string? rowFor)
    {
        _chordNameCollector.RowTypedDrop = Semantics.ChordTrackPitch.TypedDrop(root, track, _fileIsConcert);
        return Semantics.ChordTrackPitch.ReaderDrop(root, track, rowFor, _fileIsConcert, PagePitchOf);
    }

    /// <summary>What moves the whole piece on this score's page: the file's top-level
    /// <c>transpose</c> (<see cref="Semantics.FileTranspose"/>) with the score's own outside it — the
    /// interval a chord row, an <c>@chord</c> and a <c>diagram(…)</c> move by, as the notes do.</summary>
    private (int step, int alt, int oct)? PieceMove
        => Semantics.PitchTransposer.Compose(FileShiftInterval, ScoreTranspose);

    /// <summary>What moves a chord row besides its reader: the file's <c>transpose</c> and this
    /// score's (<see cref="PieceMove"/>). Its written shapes are the written chord's under either
    /// (<see cref="ChordNameCollector.RowShift"/>).</summary>
    private void SetRowMove()
    {
        var move = PieceMove;
        _chordNameCollector.RowShift = move is { } t ? Semantics.PitchTransposer.IntervalSemitones(t.step, t.alt, t.oct) % 12 : 0;
        _chordNameCollector.RowInterval = Semantics.PitchTransposer.ChordMoveOf(move);
    }

    /// <summary>Reads the tuning of <paramref name="partName"/> for the names its symbol-less
    /// <c>@chord</c> shapes derive, and its fretted tuning for the diagrams they draw.</summary>
    private void SetPartTuning(SyntaxNode root, string? partName)
    {
        var header = partName == null ? null
            : Semantics.PartHeaderDefaults.Read(Semantics.ConcertPitch.FindPart(root, partName));
        _partTuning = header == null ? Tablature.Tunings.Guitar : Tablature.Tunings.GetTuning(header.Tuning);
        _partFrettedTuning = header?.FrettedTuning;
        _partShapeTuning = Music.ShapeChords.TuningOf(header);
        _partSoundingShift = header?.SoundingShiftSemitones ?? 0;
        _partBeamingSyllabic = header?.BeamingSyllabic ?? false;
    }

    /// <summary>Whether the part being collected is beamed by syllable (<c>beaming syllabic</c>,
    /// <see cref="Semantics.PartHeaderDefaults.BeamingSyllabic"/>): set with its tuning.</summary>
    private bool _partBeamingSyllabic;

    /// <summary>The tuning a <c>diagram(…)</c> item of the part being collected sounds on
    /// (<see cref="Music.ShapeChords.TuningOf"/>: its fretted instrument, else the guitar).</summary>
    private TuningType _partShapeTuning = TuningType.Guitar;

    /// <summary>The part's written→sounding shift (<see cref="Semantics.PartHeaderDefaults.SoundingShiftSemitones"/>):
    /// what a <c>diagram(…)</c> item's sounding strings are written less.</summary>
    private int _partSoundingShift;

    /// <summary>
    /// When set, every chord, <c>&lt;&lt; &gt;&gt;</c> arpeggio and <c>q</c> this collect walks
    /// records what the editor's hover shows of it (<see cref="ChordFacts"/>): the symbol a
    /// bare <c>@chord</c> on it would print, whether or not it carries one, and the pitches
    /// it sounds. Off for every render: the facts are paid only by the request that asks.
    /// A <c>chords { }</c> entry records too (<see cref="ChordNameCollector"/>): its printed
    /// symbol, its degree, and the tones its window voicing sounds (ChordVoicing).
    /// </summary>
    public bool RecordsChordFacts
    {
        get => _chordFacts != null;
        init
        {
            _chordFacts = value ? new() : null;
            _chordNameCollector.Facts = _chordFacts;
        }
    }

    /// <summary>What <see cref="RecordsChordFacts"/> recorded, keyed by the node's span start
    /// (trivia excluded). A chord walked more than once (a repeated phrase) keeps its last
    /// walk's facts.</summary>
    public IReadOnlyDictionary<int, ChordHoverFacts> ChordFacts =>
        _chordFacts ?? (IReadOnlyDictionary<int, ChordHoverFacts>)ImmutableDictionary<int, ChordHoverFacts>.Empty;

    private Dictionary<int, ChordHoverFacts>? _chordFacts;

    private void RecordChordFacts(SyntaxNode node, int measureIndex)
    {
        var pitches = ImmutableArray.CreateBuilder<string>();
        // A chord sounds its members at once: they list lowest first. A `q` resolves
        // nothing of its own — it copies the original's members, displaced by the octaves
        // its chain of marks adds (CreateChordRepetitionItem).
        var (chord, displacement) = node switch
        {
            ChordSyntax c => (c, 0),
            ChordRepetitionSyntax rep when ChordRepetitions.OriginalOf(rep) is { } original
                => (original, ChordRepetitions.DisplacementOf(rep)),
            _ => ((ChordSyntax?)null, 0),
        };
        if (chord != null)
        {
            if (_resolvedChordMembers.TryGetValue(chord, out var members))
                // …and of two members a quarter tone apart (`<c cih>`, one MIDI key), the lower.
                foreach (var member in members.OrderBy(m => m.Midi).ThenBy(m => m.QuarterOffset))
                    if (member.DisplacedBy(displacement) is { Step: { } s, Alter: { } a, Octave: { } o })
                        pitches.Add(FormatPitch(s, a, o, member.QuarterOffset));
        }
        else if (node is ArpeggioSyntax && RecordsPitchTrace)
        {
            // An arpeggio sounds its members in turn: they list in played order — the
            // trace entries its members wrote as they resolved, just before this call.
            int start = node.Span.Start, end = node.Span.End, first = _pitchTrace.Count;
            while (first > 0 && _pitchTrace[first - 1].Position >= start)
                first--;
            for (int i = first; i < _pitchTrace.Count; i++)
                if (_pitchTrace[i].Position < end)
                    pitches.Add(_pitchTrace[i].Pitch);
        }
        var structure = NameFromNotes(node);
        string? symbol = structure?.PrintedSymbol(_chordSpelling).Text;
        // The degree in the key in force at this bar — the timeline `as roman` reads
        // (BuildKeyTimeline, ChordNameCollector.KeyAt), up to this bar of the walk.
        string? roman = null;
        if (structure != null)
        {
            (int tonic, int sharps) = (_v.Meta.KeyTonicStep, _v.Meta.InitialKeySharps);
            foreach (var (m, key) in _keyByMeasure)
            {
                if (m > measureIndex) break;
                if (m > 0) (tonic, sharps) = (key.TonicStep, key.Sharps);
            }
            roman = structure.ToRomanNumeral(tonic, sharps);
        }
        if (symbol != null || pitches.Count > 0)
            _chordFacts![node.Span.Start] = new ChordHoverFacts(symbol, roman, pitches.ToImmutable(), structure);
    }

    /// <summary>The chord a bare <c>@chord</c> on <paramref name="node"/> names from its
    /// notes, or null: a chord or arpeggio names itself, and a <c>q</c> or a bare duration
    /// names what it repeats.</summary>
    private ChordStructure? NameFromNotes(SyntaxNode node) => node switch
    {
        ChordSyntax autoChord when TryNameChord(autoChord, out var s) => s,
        ArpeggioSyntax arp when TryNameArpeggio(arp, out var s) => s,
        // A `q` names what it repeats — derive from the original chord.
        ChordRepetitionSyntax rep when ChordRepetitions.OriginalOf(rep) is { } orig
            && TryNameChord(orig, out var s) => s,
        // A bare duration likewise, when what it repeats is a chord.
        BareDurationSyntax bd when BareDurations.OriginalOf(bd) is ChordSyntax bdOrig
            && TryNameChord(bdOrig, out var s) => s,
        _ => null,
    };

    /// <summary>
    /// Derives a chord symbol from a chord's notes (root = first member; the
    /// remaining members' pitch classes give the quality). Returns false when the
    /// notes match no known quality. Named-pitch and scale-degree members are both
    /// resolved to pitch classes (degrees against the written key).
    /// </summary>
    private bool TryNameChord(ChordSyntax chord, out ChordStructure? structure)
    {
        structure = null;

        // Prefer the RESOLVED members — the notes as they sound, with their octaves —
        // so the root is found from the pitches rather than from whichever member was
        // typed first, and the lowest note becomes the slash bass of an inversion.
        // CollectChordNames runs after the chord item is built, so this entry is there
        // for every chord this walk has engraved; the syntax path below still answers
        // for anything that never became one (and for a drum chord, whose members carry
        // no step at all).
        if (_resolvedChordMembers.TryGetValue(chord, out var resolved)
            && resolved.Length > 0
            && resolved.All(m => m.Step is not null && m.Alter is not null))
        {
            var sounding = resolved
                .OrderBy(m => m.Midi)
                .Select(m => (Step: m.Step!.Value, Alter: m.Alter!.Value))
                .ToList();
            if (ChordStructure.TryRecognize(sounding, out structure))
                return true;
            // Fall through: a set the inversion-aware reader cannot name is not going to
            // be named by the write-order reader either, but letting it try keeps this
            // change from being able to LOSE a name.
        }
        int keySharps = _v.Meta.KeySharps - _v.Octave.KeyShift; // written key
        // (Until 2026-08-28 a shifted phrase reference — Melody'(3) — made the chord
        // SOUND a diatonic interval away from what is written, and this named what
        // sounded. That spelling is gone, so written and sounding are the same again.)
        static (int Step, int Alter) Sounding(int s, int a) => (s, a);
        var pcs = new List<int>();
        int rootStep, rootAlter;

        if (chord.Root is { } rootPitch)
        {
            rootStep = GetPitchIndex(rootPitch.PitchName.ToLowerInvariant()[0]);
            rootAlter = rootPitch.AccidentalOffset;
            foreach (var p in chord.Pitches)
            {
                var (s, a) = Sounding(GetPitchIndex(p.PitchName.ToLowerInvariant()[0]), p.AccidentalOffset);
                pcs.Add(RelativeOctave.StepSemitoneOf(s) + a);
            }
        }
        else if (chord.Degrees.Any())
        {
            // Omitted root (<1 3 5>): the degrees stack on the key's tonic.
            rootStep = _v.AmbientTonicValid ? _v.AmbientTonicStep : 0;
            rootAlter = LilySharp.Core.Music.KeySpelling.Alteration(rootStep, keySharps);
        }
        else
        {
            return false;
        }

        foreach (var d in chord.Degrees)
        {
            var (ds, dalter, _) = ChordDegrees.Resolve(
                rootStep, 4, d.Number, d.Alteration, d.OctaveOffset, keySharps);
            var (s, a) = Sounding(ds, dalter);
            pcs.Add(RelativeOctave.StepSemitoneOf(s) + a);
        }

        // The chord's ROOT for naming is the FIRST DEGREE, not the key tonic that the
        // degrees are measured from: <2 4 6> in C major is D-F-A, i.e. Dm rooted on D,
        // not a C chord. (A named root already IS the chord root.)
        int recogStep = rootStep, recogAlter = rootAlter;
        if (chord.Root is null && chord.Degrees.Any())
        {
            var first = chord.Degrees.First();
            var (fs, fa, _) = ChordDegrees.Resolve(
                rootStep, 4, first.Number, first.Alteration, first.OctaveOffset, keySharps);
            recogStep = fs;
            recogAlter = fa;
        }
        (recogStep, recogAlter) = Sounding(recogStep, recogAlter);

        return ChordStructure.TryRecognize(recogStep, recogAlter, pcs, out structure);
    }

    /// <summary>
    /// Derives a chord symbol from a broken chord's members, the way
    /// <see cref="TryNameChord"/> does for a stacked chord: the naming root is the
    /// FIRST sounding member; every member (a nested chord contributes its pitches,
    /// a degree resolves against the anchor in the written key) gives a pitch class.
    /// The anchor for degrees = the first pitched member, or the key tonic when the
    /// group opens with degrees — the same rule the octave semantics use.
    /// </summary>
    private bool TryNameArpeggio(ArpeggioSyntax arp, out ChordStructure? structure)
    {
        structure = null;
        int keySharps = _v.Meta.KeySharps - _v.Octave.KeyShift; // written key
        var members = arp.Members
            .Where(m => m is PitchSyntax or ChordSyntax or ScaleDegreeSyntax).ToList();
        if (members.Count == 0)
            return false;

        var firstPitch = members
            .Select(m => m switch { PitchSyntax p => p, ChordSyntax c => c.Root, _ => null })
            .FirstOrDefault(p => p != null);
        int anchorStep;
        if (members[0] is ChordSyntax { IsShapeChord: true } firstShape
            && Music.ShapeChords.Lowest(ShapeNotesOf(firstShape)) is { } lowest)
            anchorStep = lowest.Step;   // the group's root is the shape's lowest note
        else if (members[0] is ScaleDegreeSyntax || firstPitch is null)
            anchorStep = _v.AmbientTonicValid ? _v.AmbientTonicStep : 0;
        else
            anchorStep = GetPitchIndex(firstPitch.PitchName.ToLowerInvariant()[0]);

        var pcs = new List<int>();
        int recogStep = -1, recogAlter = 0;
        // (Same as TryNameChord: the removed phrase interval argument was the only
        // thing that made a group sound away from what it is written as.)
        void Add(int step, int alter)
        {
            if (recogStep < 0) { recogStep = step; recogAlter = alter; }
            pcs.Add(RelativeOctave.StepSemitoneOf(step) + alter);
        }
        void AddPitch(PitchSyntax p) =>
            Add(GetPitchIndex(p.PitchName.ToLowerInvariant()[0]), p.AccidentalOffset);
        void AddDegree(ScaleDegreeSyntax d, int rootStep)
        {
            var (s, alter, _) = ChordDegrees.Resolve(
                rootStep, 4, d.Number, d.Alteration, d.OctaveOffset, keySharps);
            Add(s, alter);
        }

        foreach (var member in members)
        {
            switch (member)
            {
                case PitchSyntax p:
                    AddPitch(p);
                    break;
                // A diagram(…) member sounds its shape's notes, lowest first (ArpeggioSpread).
                case ChordSyntax { IsShapeChord: true } shape:
                    foreach (var n in Music.ShapeChords.Ascending(ShapeNotesOf(shape)))
                        Add(n.Step, n.Alter);
                    break;
                case ChordSyntax c:
                    foreach (var p in c.Pitches) AddPitch(p);
                    int cRoot = c.Root is { } r
                        ? GetPitchIndex(r.PitchName.ToLowerInvariant()[0]) : anchorStep;
                    foreach (var d in c.Degrees) AddDegree(d, cRoot);
                    break;
                case ScaleDegreeSyntax d:
                    AddDegree(d, anchorStep);
                    break;
            }
        }
        return recogStep >= 0 && ChordStructure.TryRecognize(recogStep, recogAlter, pcs, out structure);
    }

    /// <summary>
    /// Detects @cross annotation on a note or chord for cross-staff rendering.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc:1497 Beam::is_cross_staff (calc_cross_staff @ 1509)
    /// Syntax: @cross marks a note for rendering on the other staff in a grand staff.
    ///
    /// The note itself carries <see cref="MusicItem.CrossWritten"/>, and the staff it moves to is
    /// settled when the staves are known (MoveCrossStaffNotes). This table is what the measure's
    /// content key reads, and what tells the collector any note moves at all.
    /// </remarks>
    private void CollectCrossStaff(SyntaxNode node, int measureIndex, int itemIndex)
    {
        // A grace run moves to the other staff whole — every note of it writes @cross
        // (GraceBodySupport.AllColumnsWriteCross, session 1122) — or not at all: a partial
        // mark is the validator's (LYS4020), and until that session every grace @cross was.
        if (_v.GraceDepth > 0 && !_v.GraceAllCross)
            return;
        var articulations = ArticulationsOf(node);

        foreach (var child in articulations)
        {
            // @cross is parsed as ArticulationSyntax (single Identifier, no dot)
            if (child is ArticulationSyntax artSyntax && artSyntax.Name == "cross")
            {
                _crossStaffItems.Add(new CrossStaffItem(
                    measureIndex,
                    itemIndex,
                    artSyntax.SourceStart));
                return;
            }
        }
    }

    /// <summary>
    /// A rest that writes <c>@cross</c> moves to the other staff as a note does (owner's
    /// decision 2026-11-21, docs/cross-rest-design.md §2): stamped and listed as
    /// <see cref="DecorateSoundingItem"/> and <see cref="CollectCrossStaff"/> do a note. Inside a
    /// grace run only when the run moves whole (§2-3); a spacer and a bar rest do not move.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/change-iterator.cc:74-99 Change_iterator::process — the
    /// Voice is re-parented, rests included: its Rest grobs are the new Staff's.</remarks>
    private RestItem WithCrossRest(RestItem rest, SyntaxNode node, int measureIndex, int itemIndex)
    {
        if (rest.IsSpacer || rest.IsMultiMeasure || (_v.GraceDepth > 0 && !_v.GraceAllCross) || !WritesCross(node))
            return rest;
        CollectCrossStaff(node, measureIndex, itemIndex);
        return rest with { CrossWritten = true };
    }

    /// <summary>Whether the note or chord <paramref name="node"/> writes <c>@cross</c>.</summary>
    private static bool WritesCross(SyntaxNode node)
    {
        foreach (var child in ArticulationsOf(node))
            if (child is ArticulationSyntax { Name: "cross" })
                return true;
        return false;
    }

    /// <summary>
    /// Collects a grob property override from an OverrideDeclarationSyntax.
    /// LILYPOND-REF: lily/context-property.cc (push)
    /// </summary>
    private void CollectOverride(OverrideDeclarationSyntax node, int measureIndex, int itemIndex, bool isOnce, int? staffIndex)
    {
        string grobType = node.GrobName.Text;
        string propertyName = node.PropertyName.Text;
        // The token becomes a VALUE here — the one place that reads the spelling. Both
        // normalisations that used to live in this method (a quoted value stores its
        // CONTENT, and a folded negative number drops the interior whitespace it keeps
        // for round-tripping) moved into LysValue.FromToken, because they are properties
        // of the token rather than of any consumer. docs/VALUE_SITE_AUDIT.md §2.
        var value = LysValue.FromToken(node.ValueToken.Kind, node.ValueToken.Text);
        _grobOverrides.Add(new GrobOverride(grobType, propertyName, value, measureIndex, itemIndex, isOnce, staffIndex, _v.Cursor.VoiceScope));
    }

    /// <summary>
    /// Collects a grob property revert from a RevertDeclarationSyntax.
    /// LILYPOND-REF: lily/context-property.cc (pop)
    /// </summary>
    private void CollectRevert(RevertDeclarationSyntax node, int measureIndex, int itemIndex, int? staffIndex)
    {
        string grobType = node.GrobName.Text;
        string propertyName = node.PropertyName.Text;
        _grobReverts.Add(new GrobRevert(grobType, propertyName, measureIndex, itemIndex, staffIndex, _v.Cursor.VoiceScope));
    }

    /// <summary>
    /// Gets the feathered beam direction from a note's articulations.
    /// Returns 0 (none), 1 (right), or -1 (left).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc:773 get_property (me, "grow-direction") — that read is
    ///   Beam::print's, and it feathers the beam's own outline, not the stems.
    /// LILYPOND-REF: lily/beam.cc:1112-1157 Beam::calc_stem_y — where the feather direction
    ///   acts on stem length; the read that reaches it is the second one, at :1201 in
    ///   set_stem_lengths, handed over at :1221.
    ///   Beam grow-direction property @ define-grobs.scm; feather doc @ beam.cc:1597
    /// Syntax: @feather(right) (accelerando) or @feather(left) (ritardando)
    /// </remarks>
    private static int GetFeatherDirection(SyntaxNode node)
    {
        if (node is not NoteSyntax note)
            return 0;

        foreach (var child in note.Articulations)
            if (child is MusicMarkSyntax markSyntax
                && Semantics.AnnotationValues.Feather(markSyntax) is not 0 and var direction)
                return direction;
        return 0;
    }

    /// <summary>
    /// Collects articulation marks from note/chord modifiers.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: script-engraver.cc:92-125 Script_engraver::acknowledge_note_head
    /// </remarks>
    private void CollectArticulations(SyntaxNode node, int measureIndex, int itemIndex, bool stemUp,
        string? editorialAccidental = null, Fraction anchorTiming = default)
    {
        // IN GRACE TIME, ONLY THE ANNOTATIONS THAT ASK FOR NO COLUMN. The grace group is
        // still engraved from its derived GraceNoteItem, which has no per-column address for
        // a script to hang off, so collecting one here would file it against an item index
        // nothing draws at. That is exactly the loss LYS4020 reports, and it stays reported
        // until the ordinary engravers draw grace time (HANDOFF §2 U8 ⒝2).
        // ⚠️ AND THE STEM-SIDE SCRIPTS (session 916, ⒟'s first family): a grace note IS a
        // measure item now (⒝2), and ArticulationEngraver places a script on a grace column at
        // the grace's X and Script size. Only what GraceBodySupport.IsCarriedScript names is
        // kept — the one predicate the drop list (LYS4020) reads too.
        bool graceTime = _v.GraceDepth > 0;
        if (graceTime)
            CollectGraceColumnlessAnnotations(ArticulationsOf(node), measureIndex);
        // Under a % sign nothing that rides a note is collected — see _v.PercentCoveredDepth.
        if (_v.PercentCoveredDepth > 0)
            return;
        // The note after an instrument change carries the new instrument's name (§1), the first
        // note of `pass 2 { … }` the region's "2nd time only" (§3; docs/eval4-features-design.md):
        // each the picture of `@text("…").up` on it.
        if (!graceTime)
            foreach (var (markText, markSource, change) in Semantics.OnsetMarks.TextsOver(node))
                _dynamics.Add(new DynamicItem(markText, measureIndex, itemIndex, markSource, _v.Cursor.StaffIndex)
                {
                    // An instrument change heads the staff's later systems with its short name.
                    IsInstrumentChange = change != null,
                    InstrumentShortName = change?.ShortName,
                    InstrumentReturnsHome = change != null && Semantics.InstrumentSwitchValidator.ReturnsHome(change),
                    IsAbove = true,
                    VoiceIndex = _v.Cursor.VoiceIndex,
                    Moment = anchorTiming.Denominator != 0 ? anchorTiming : null,
                    OnMultiMeasureRest = node is RestSyntax { RestText: "R" },
                });
        // A chord's scripts come from the whole-chord post-events AND from each
        // member (<c@staccato e@accent>), and the two are DIFFERENT GROBS in
        // LilyPond, not one list: a chord/note-level script is Script_engraver's,
        // a member script is New_fingering_engraver's (add_script) — they join the
        // same script column, but only Script_engraver acknowledges ties, which is
        // why the member flag rides along (see ArticulationItem.IsChordMember).
        // LILYPOND-REF: lily/script-engraver.cc (listen_articulation);
        //   lily/new-fingering-engraver.cc:109-110,144-157 add_script.
        // ⚠️ WALKED, NOT QUERIED, and the order is the claim the Concat used to make: a
        // chord's own scripts first, then each member's, member by member. The chain this
        // replaced (Select / Concat / SelectMany over the two lists) built one query object
        // on EVERY call — 599.65 calls a keystroke, 38,378 B/keystroke (session 445) — to
        // walk a list that is usually empty. Collect is a local function and is never turned
        // into a delegate, so what it captures rides a ref struct and costs nothing.
        switch (node)
        {
            case NoteSyntax note:
                foreach (var a in note.Articulations)
                    Collect(a, isChordMember: false);
                break;
            case ChordSyntax chord:
                foreach (var a in chord.Articulations)
                    Collect(a, isChordMember: false);
                foreach (var pitch in chord.Pitches)
                    foreach (var a in pitch.Articulations)
                        Collect(a, isChordMember: true);
                // A drum member's own script (<hh sn@accent>), like a pitch member's.
                foreach (var drum in chord.DrumNames)
                    foreach (var a in drum.Articulations)
                        Collect(a, isChordMember: true);
                // A chord from a shape draws its shape (owner's decision 2026-10-30: written
                // diagram(C x32010), the item IS its diagram) — save where an @chord on it draws
                // its name and diagram, an @diagram another, or the score draws none
                // (`chordDiagrams none`: the notes alone). A chord(…) item draws it under its name
                // (CollectChordNames), as an @chord on it would.
                if (chord.IsShapeChord && !chord.ShowsName && !graceTime
                    && !chord.Articulations.Any(a => a is MusicMarkSyntax { Name: "chord" or "diagram" })
                    // Spread in a << >> group (ArpeggioSpread, lowest first): once, over its first note.
                    && IsFirstSpreadNote(chord)
                    && Semantics.ChordDiagramsKey.Resolve(_chordDiagramScope, _chordTuningWord, _partFrettedTuning) is not null
                    && ItemDiagramShape(chord) is { } shape
                    && Music.ChordShapes.TryRead(shape, out var shapeFrets, out _))
                    _articulations.Add(new ArticulationItem(
                        ArticulationType.FretFrame, measureIndex, itemIndex, true, chord.SourceStart, _v.Cursor.StaffIndex)
                    {
                        FrameSpec = Music.ChordVoicings.ToFrameSpec(shapeFrets),
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        // Where the chord changes, and at a system's head (ItemDiagramRuns).
                        IsItemDiagram = true,
                    });
                break;
            case ChordRepetitionSyntax rep:
                foreach (var a in rep.Articulations)
                    Collect(a, isChordMember: false);
                break;
            case SlashNoteSyntax slashNote:
                foreach (var a in slashNote.Articulations)
                    Collect(a, isChordMember: false);
                break;
            // A drum note's own scripts — the snare's accent above all. Until 2026-10-11 this
            // arm did not exist and `sn4@accent` drew no accent, in silence (found writing
            // the drums { } chart); its automatic "+"/"○" came through AddDrumMark only.
            case DrumNoteSyntax drumNote:
                foreach (var a in drumNote.Articulations)
                    Collect(a, isChordMember: false);
                break;
            case BareDurationSyntax bareDur:
                foreach (var a in bareDur.Articulations)
                    Collect(a, isChordMember: false);
                break;
            case RestSyntax rest:
                foreach (var a in rest.Articulations)
                    // A scoop, a fall, a bend on a rest has no pitch to bend: refused (LYS4079)
                    // and not drawn (2026-11-14; it was drawn in front of the rest).
                    if (!Semantics.GestureHosts.IsOnARest(a))
                        Collect(a, isChordMember: false);
                break;
            // A bare << >> member is a note of its own (one head, one column), so its
            // scripts are Script_engraver's like a note's, not a chord member's.
            case PitchSyntax { Parent: ArpeggioSyntax } member:
                foreach (var a in member.Articulations)
                    Collect(a, isChordMember: false);
                break;
        }
        // A run of marks it stands in and did not open (`c8@staccato d e f@!staccato`, owner's
        // decision 2026-11-12): the opening mark, read as if written on this note — the same
        // type, the same forced side, this note's own stem side. The list is empty for every
        // note of a file that writes no run (Semantics.ArticulationRuns).
        foreach (var opener in Semantics.ArticulationRuns.Covering(node))
            Collect(opener, isChordMember: false);

        // The value the note just collected was written with, dots and all — the voice's
        // running duration, which the item has just set.
        Fraction WrittenValue()
        {
            int pow = 1 << Math.Clamp(_v.DefaultDots, 0, 8);
            return _v.DefaultDuration * new Fraction(2 * pow - 1, pow);
        }

        void Collect(SyntaxNode articulation, bool isChordMember)
        {
            if (graceTime && !Semantics.GraceBodySupport.IsCarriedScript(articulation)
                && !Semantics.GraceBodySupport.IsCarriedBendAfter(articulation)
                && !Semantics.GraceBodySupport.IsCarriedGesture(articulation)
                && !Semantics.GraceBodySupport.IsCarriedTabTechnique(articulation)
                && !Semantics.GraceBodySupport.IsCarriedThumb(articulation)
                && !Semantics.GraceBodySupport.IsCarriedText(articulation)
                && !Semantics.GraceBodySupport.IsCarriedTextSpan(articulation)
                && !Semantics.GraceBodySupport.IsCarriedPedal(articulation)
                && !Semantics.GraceBodySupport.IsCarriedTrillSpan(articulation)
                && !Semantics.GraceBodySupport.IsCarriedOttava(articulation)
                && !Semantics.GraceBodySupport.IsCarriedEditorial(articulation)
                // The chord diagram (session 964): a TextScript on the grace column.
                && !Semantics.GraceBodySupport.IsCarriedDiagram(articulation)
                // The breathing sign the body ends on (session 934) — a body-level answer, so it
                // is matched by where it was written (_v.CarriedGraceBreathStart).
                && !(articulation is ArticulationSyntax { Type: ArticulationType.Breath or ArticulationType.Caesura } breathSign
                     && (breathSign.SourceStart == _v.CarriedGraceBreathStart
                         // …and the ones on its inner columns (session 936; _v.InnerGraceBreathStarts).
                         || _v.InnerGraceBreathStarts?.Contains(breathSign.SourceStart) == true)))
                return;
            if (articulation is ArticulationSyntax articulationSyntax)
            {
                var type = articulationSyntax.Type;
                // A chord member's `@harmonic` is that member's HEAD, the open diamond
                // (CreateChordItem; owner-approved 2026-11-13, grammar evaluation 3), and draws
                // no flageolet circle. `@flageolet` on a member stays the circle.
                if (isChordMember && type == ArticulationType.Flageolet
                    && articulationSyntax.Name == Music.Harmonics.Name
                    && articulationSyntax.Parent is PitchSyntax { Parent: ChordSyntax })
                    return;
                if (type != ArticulationType.None)
                {
                    // LILYPOND-REF: script-interface.cc:23-45 direction calculation
                    // Articulations go opposite to stem direction by default
                    bool isAbove = !stemUp;

                    // Fermata and ornaments always go above
                    // LILYPOND-REF: scm/script.scm:128 fermata (direction . UP);
                    // ornaments (trill/prall/mordent/turn) carry their own direction in
                    // the same script-alist (scm/script.scm).
                    if (type == ArticulationType.Fermata ||
                        type == ArticulationType.Trill ||
                        type == ArticulationType.Mordent ||
                        type == ArticulationType.Prall ||
                        type == ArticulationType.Turn ||
                        type == ArticulationType.InvertedTurn ||
                        type == ArticulationType.PrallTriller ||
                        // Breathing signs always sit at the top of the staff.
                        type == ArticulationType.Breath ||
                        type == ArticulationType.Caesura)
                    {
                        isAbove = true;
                    }

                    // An explicit '.up' / '.down' qualifier overrides the automatic side.
                    bool directionForced = false;
                    if (articulationSyntax.ForcedAbove is bool forcedAbove)
                    {
                        isAbove = forcedAbove;
                        directionForced = true;
                    }

                    // A portato over a stem tremolo (`<fis b dis' fis'>2.:8@portato`, owner's
                    // decision 2026-11-20, Calamo request 33): the arc over one dot a stroke,
                    // over the stem's tip whatever the stem, as the old prints stand it
                    // (Kücken Op.47-3 bar 73 stem up, bars 78-79 stem down) — '.down' still wins.
                    int strokes = type == ArticulationType.Portato && !isChordMember
                        ? Music.TremoloStrokes.Of(Music.TremoloStrokes.TremoloOf(node), WrittenValue())
                        : 0;
                    if (strokes >= 2 && !directionForced)
                        isAbove = true;
                    _articulations.Add(new ArticulationItem(type, measureIndex, itemIndex, isAbove,
                        articulationSyntax.SourceStart, _v.Cursor.StaffIndex)
                    {
                        DirectionForced = directionForced,
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        IsChordMember = isChordMember,
                        TremoloStrokes = strokes >= 2 ? strokes : 0,
                    });
                }
                else
                {
                    // The trill spanner's START, '@trillSpan' (its end is '@!trillSpan', read
                    // with the other terminators below). Until 2026-10-28 the pair was
                    // '@startTrillSpan' / '@stopTrillSpan', LilyPond's two words; it is now
                    // written like every other span, opened and closed by one name (owner's
                    // decision 2026-10-28).
                    // LILYPOND-REF: scm/scheme-engravers.scm — \startTrillSpan / \stopTrillSpan
                    // Names are case-sensitive (owner's decision 2026-09-27).
                    var nameText = articulationSyntax.Name;
                    if (nameText == "trillSpan")
                    {
                        // .up/.down forces the spanner's direction — LilyPond's
                        // ^\startTrillSpan / _\startTrillSpan, which the engraver sets
                        // on the grob over the voice default. Until 2026-08-09 the
                        // suffix was accepted and silently dropped (trillsdir-probe).
                        // LILYPOND-REF: scm/scheme-engravers.scm:1818-1820 Trill_spanner_engraver.
                        int forcedDir = articulationSyntax.ForcedAbove switch
                        {
                            true => 1, false => -1, null => 0,
                        };
                        _trillSpannerEvents.Add((true, measureIndex, itemIndex, articulationSyntax.SourceStart, _v.Cursor.StaffIndex, _v.Cursor.VoiceIndex, forcedDir));
                    }
                    else if (nameText == Semantics.BendReleases.Name)
                    {
                        // '@release' (owner-approved 2026-11-13, grammar evaluation 3). On the
                        // bent note itself the bend's own item draws it (the arm that reads
                        // '@bend'); on the note AFTER a bent one it is the arrow down to this
                        // note. With no bend before it it is an error and draws nothing.
                        if (Semantics.BendReleases.Of(articulationSyntax) == BendRelease.ToTheNote)
                            _articulations.Add(new ArticulationItem(
                                ArticulationType.Bend, measureIndex, itemIndex, true,
                                articulationSyntax.SourceStart, _v.Cursor.StaffIndex)
                            { BendRelease = BendRelease.ToTheNote, VoiceIndex = _v.Cursor.VoiceIndex });
                    }
                    else if (nameText == "vibrato" && _partFrettedTuning != null && !graceTime)
                    {
                        // A fretted instrument's vibrato (owner-approved 2026-11-13, grammar
                        // evaluation 3): the wavy line above the note, for the note's length —
                        // an event of the trill pairing that is its own start and end
                        // (VibratoEvent; PairTrillSpannerEvents). On any other part '@vibrato'
                        // is a singer's mark and draws nothing (AnnotationValues.Vibrato).
                        _trillSpannerEvents.Add((true, measureIndex, itemIndex, articulationSyntax.SourceStart, _v.Cursor.StaffIndex, _v.Cursor.VoiceIndex, VibratoEvent));
                    }
                    else if (nameText == "courtesy")
                    {
                        // LILYPOND-REF: lily/accidental.cc:147-148 — parenthesized property
                        // Explicit @courtesy annotation forces courtesy (parenthesized) accidental
                        _courtesySourcePositions.Add(node.SourceStart);
                    }
                    else if (nameText == "editorial"
                             && (isChordMember
                                 ? _memberEditorialBySource.GetValueOrDefault(articulationSyntax.SourceStart)
                                 : editorialAccidental) is { } editorialKind)
                    {
                        // Editorial (suggestion) accidental: a small accidental
                        // ABOVE the note; the kind was resolved in CreateNoteItem.
                        // LILYPOND-REF: scm/define-grobs.scm:96-123 AccidentalSuggestion
                        _articulations.Add(new ArticulationItem(
                            ArticulationItem.EditorialTypeFor(editorialKind),
                            measureIndex, itemIndex, isAbove: true,
                            articulationSyntax.SourceStart, _v.Cursor.StaffIndex)
                        { VoiceIndex = _v.Cursor.VoiceIndex, IsChordMember = isChordMember });
                    }
                    else
                    {
                        // Check if this articulation is a MusicMark (cresc, rit, ottava,
                        // ped, etc.). A rehearsal mark cannot arrive here: this is an
                        // ARTICULATION, whose name is one token, while @mark("A") writes
                        // an argument and is a MusicMarkSyntax. (Measured: 341
                        // articulation names across the 299 corpus and fixture books, not
                        // one of them contains a '.'.) Until the label moved to its
                        // argument this arm carried a copy of the rehearsal reading that
                        // no book could reach.
                        // Anchor to the host note's column so note-attached
                        // marks (e.g. pedal "Ped.") sit at the note, not the
                        // measure start. BuildPlain resolves the text a text-span
                        // START prints (@rit → "rit."), which the type does not carry.
                        // The phrasing slur is not a mark: the walk stamped it onto the item
                        // (PhrasingSlurMarksOn) and the slur pass draws it.
                        // A playing-technique word (@pizz, @arco, @conSord: Semantics.PlayingTechniques, owner's decision
                        // 2026-12-01) prints its word as @text("pizz.").up does — above, unless written .down.
                        if (Semantics.PlayingTechniques.Printed(nameText) is { } techniqueText)
                        {
                            _dynamics.Add(new DynamicItem(
                                techniqueText, measureIndex, itemIndex, articulationSyntax.SourceStart, _v.Cursor.StaffIndex)
                            {
                                IsAbove = articulationSyntax.ForcedAbove != false,
                                VoiceIndex = _v.Cursor.VoiceIndex,
                                Moment = anchorTiming.Denominator != 0 ? anchorTiming : null,
                            });
                        }
                        else if (!Semantics.AnnotationValues.IsPhrasingSlurName(nameText)
                            && MusicMarkItem.BuildPlain(nameText, isSpanEnd: false, measureIndex,
                                articulationSyntax.SourceStart, itemIndex, anchorTiming) is { } mark)
                        {
                            _musicMarks.Add(mark with
                            {
                                StaffIndex = _v.Cursor.StaffIndex,
                                VoiceIndex = _v.Cursor.VoiceIndex,
                            });
                        }
                    }
                }
            }
            else if (articulation is MusicMarkSyntax markSyntax)
            {
                // Compound mark syntax, and the terminators '@!X'.
                if (markSyntax.IsSpanEnd && markSyntax.Name == "trillSpan")
                {
                    // The trill spanner's end: an event of the trill pairing, not a mark.
                    // …on an empty chord, an end that includes no note (EmptyChordStop).
                    _trillSpannerEvents.Add((false, measureIndex, itemIndex, markSyntax.SourceStart, _v.Cursor.StaffIndex, _v.Cursor.VoiceIndex,
                        node is ChordSyntax { IsEmpty: true } ? EmptyChordStop : 0));
                }
                else if (markSyntax.IsSpanEnd)
                {
                    // '@!X' — the TERMINATOR, read first because the '!' changes what the
                    // name means and every arm below reads names. Only the text spanner has
                    // a terminator today; any other name written this way was already
                    // reported by AnnotationNameValidator, and is dropped here rather than
                    // quietly turned into the mark '@X' would have made.
                    if (MusicMarkItem.ParseSpanEndName(markSyntax.Name) is { } endType
                        && endType != MusicMarkType.PhrasingSlurStop)
                    {
                        // An ottava's end INCLUDES its note (owner's decision 2026-10-28: "@! は線が
                        // かかる最後の音符に書く"): the octavation stops at the END of the note it
                        // is written on, so the mark stands at that moment and past that item —
                        // what LilyPond's `\ottava #0` before the next note says. The pairing, the
                        // display transposition and the bracket's last column then read it as
                        // they read a closer at the next note (OttavaBracketEngraver.BracketFrom).
                        // ⚠️ On a grace, or with no onset to add to, it stays at its note's onset:
                        // a grace has no length on the bar's clock.
                        var (endItem, endTiming) = (itemIndex, anchorTiming);
                        // ⚠️ Nor on an empty chord (`<>@!8va`): it added no item, the last added one
                        // is the note BEFORE it, and its moment is already the end of that note.
                        // Until session 1314 that note's length was added once more: the mark
                        // stood past the NEXT item, so `f' <>@!8va | g'1` kept the g under the
                        // bracket, and as a piece's last thing it named an item the voice has not.
                        if (endType == MusicMarkType.OttavaStop && !graceTime && anchorTiming.Denominator != 0
                            && node is not ChordSyntax { IsEmpty: true }
                            && _v.LastAddedItem is { } carrier && carrier.Duration > Fraction.Zero)
                            (endItem, endTiming) = (itemIndex + 1, anchorTiming + carrier.Duration);
                        _musicMarks.Add(new MusicMarkItem(
                            endType, measureIndex, markSyntax.SourceStart, endItem, endTiming)
                        {
                            StaffIndex = _v.Cursor.StaffIndex,
                            VoiceIndex = _v.Cursor.VoiceIndex,
                            // '@!palmMute' / '@!letRing' / '@!barre' close their own line.
                            SpanFamily = endType == MusicMarkType.TextSpanStop
                                ? MusicMarkItem.TextSpanFamilyOf(markSyntax.Name)
                                : TextSpanFamily.Text,
                        });
                    }
                }
                else if (Semantics.AnnotationValues.OrnamentAccidental(markSyntax) is { } ornament)
                {
                    // @trill(sharp) (owner's decision 2026-11-12): the ornament as the bare
                    // mark draws it, and over it its accidental — a second script of the same
                    // column, at the AccidentalSuggestion's size, added right after its
                    // ornament so the column's walk stacks it on the sign
                    // (ArticulationItem.AccidentalOfOrnament).
                    _articulations.Add(new ArticulationItem(ornament.Ornament, measureIndex, itemIndex, true,
                        markSyntax.SourceStart, _v.Cursor.StaffIndex)
                    {
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        IsChordMember = isChordMember,
                    });
                    _articulations.Add(new ArticulationItem(
                        ArticulationItem.EditorialTypeFor(ornament.Accidental), measureIndex, itemIndex, true,
                        markSyntax.SourceStart, _v.Cursor.StaffIndex)
                    {
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        IsChordMember = isChordMember,
                        AccidentalOfOrnament = ornament.Ornament,
                    });
                }
                else if (Semantics.AnnotationValues.Pluck(markSyntax) is { } pluckLetter)
                {
                    // p-i-m-a right-hand fingering, printed BELOW the note.
                    _articulations.Add(new ArticulationItem(
                        ArticulationType.Pluck, measureIndex, itemIndex, false,
                        markSyntax.SourceStart, _v.Cursor.StaffIndex)
                    { PluckLetter = pluckLetter, VoiceIndex = _v.Cursor.VoiceIndex });
                }
                // `chordDiagrams none` draws no diagram at all, an @diagram's included (owner's
                // review 2026-10-31: it drew one there while the items and the bare form did not).
                else if (Semantics.ChordDiagramsKey.Resolve(_chordDiagramScope, _chordTuningWord, _partFrettedTuning) is not null
                         && (Semantics.AnnotationValues.Frame(markSyntax)
                          // A bare @diagram on a <…> chord: its own notes as the part's strings fret
                          // them (owner's request 2026-10-30), the guitar's for a part with none.
                          // On a single note, where that note is held: its lowest fret (owner's
                          // decision 2026-10-31 — c@diagram is xxxx1x on a guitar).
                          ?? (Semantics.AnnotationValues.IsNotesDiagram(markSyntax) && _v.LastAddedItem is ChordItem notes
                              ? Music.ChordFingering.FrameSpec([.. notes.Notes.Select(n => n.Midi)],
                                  Tablature.Tunings.GetTuning(_partFrettedTuning ?? TuningType.Guitar))
                              : Semantics.AnnotationValues.IsNotesDiagram(markSyntax) && _v.LastAddedItem is NoteItem single
                                ? Music.ChordFingering.FrameSpec([single.Midi],
                                    Tablature.Tunings.GetTuning(_partFrettedTuning ?? TuningType.Guitar))
                                : null)) is { } spec)
                {
                    // @diagram(x32010) — chord diagram above the note (ArticulationEngraver's
                    // IsForcedAbove), or below with an explicit `.down`.
                    _articulations.Add(new ArticulationItem(
                        ArticulationType.FretFrame, measureIndex, itemIndex,
                        markSyntax.ForcedAbove != false,
                        markSyntax.SourceStart, _v.Cursor.StaffIndex)
                    {
                        FrameSpec = spec,
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        DirectionForced = markSyntax.ForcedAbove is not null,
                        // Over a note that also prints a name — an @chord on it, a chord(…) item —
                        // the diagram stands under the name, as @chord(NAME SHAPE)'s does (owner's
                        // report 2026-10-31: <f a c>1@chord@diagram drew the diagram over its name).
                        UnderChordName = markSyntax.ForcedAbove != false && PrintsAName(markSyntax.Parent),
                        // Strum after strum, it stands where the diagram changes and at a system's
                        // head, as an item's does (owner's decision 2026-10-31; ItemDiagramRuns).
                        IsItemDiagram = !graceTime,
                    });
                    // On a grace column (session 964, GraceBodySupport.IsCarriedDiagram) the
                    // run's spacing rods the box against its neighbours (GraceColumnInfo.FrameSpec).
                    if (graceTime)
                        (_v.GraceFrameSpecs ??= new())[itemIndex] = spec;
                }
                else if (Semantics.AnnotationValues.Bend(markSyntax) is { } semitones)
                {
                    // @bend(full|half|N) — guitar bend-up, N in semitones.
                    _articulations.Add(new ArticulationItem(
                        ArticulationType.Bend, measureIndex, itemIndex, true,
                        markSyntax.SourceStart, _v.Cursor.StaffIndex)
                    {
                        BendSemitones = semitones,
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        // 'a4@bend(full)@release': up and back within the note.
                        BendRelease = node.DescendantNodes().OfType<ArticulationSyntax>().Any(a => a.Name == Semantics.BendReleases.Name)
                            ? BendRelease.WithinTheNote : BendRelease.None,
                    });
                }
                else if (Semantics.AnnotationValues.IsTextSpanAnnotation(markSyntax))
                {
                    // '@textSpan("poco rit.")' — the general text spanner START. An empty
                    // '@textSpan' opens one with NO word, which is a bare dashed rule and is
                    // what LilyPond's own \startTextSpan draws until the writer sets
                    // TextSpanner.bound-details.left.text — so it is not a mistake and gets
                    // no diagnostic.
                    _musicMarks.Add(new MusicMarkItem(
                        MusicMarkType.TextSpanStart, Semantics.AnnotationValues.TextSpan(markSyntax) ?? "",
                        measureIndex, markSyntax.SourceStart, itemIndex, anchorTiming)
                    {
                        StaffIndex = _v.Cursor.StaffIndex,
                        VoiceIndex = _v.Cursor.VoiceIndex,
                    });
                }
                else if (Semantics.AnnotationValues.Barre(markSyntax) is { } barre)
                {
                    // '@barre(7)' / '@barre(7 half)' (owner-approved 2026-11-13, grammar
                    // evaluation 3): a text spanner of its own family whose word is the fret,
                    // "CVII" / "½CVII". With no '@!barre' after it it is the label alone
                    // (TextSpannerEngraver.PairTextSpanners).
                    _musicMarks.Add(new MusicMarkItem(
                        MusicMarkType.TextSpanStart, MusicMarkItem.BarreText(barre.Fret, barre.Half),
                        measureIndex, markSyntax.SourceStart, itemIndex, anchorTiming)
                    {
                        StaffIndex = _v.Cursor.StaffIndex,
                        VoiceIndex = _v.Cursor.VoiceIndex,
                        SpanFamily = TextSpanFamily.Barre,
                    });
                }
                else if (markSyntax.Name.Equals("notehead", StringComparison.Ordinal)
                         && markSyntax.HasArgumentList)
                {
                    // Consumed by ExtractNoteheadStyle at item creation — not a
                    // printed mark. The STYLE is not read here, so this arm asks only
                    // what was written: an unrecognised one draws an ordinary head
                    // (and the validator has already warned about it).
                }
                else if (Semantics.AnnotationValues.Finger(markSyntax) is { } finger)
                {
                    // LILYPOND-REF: lily/fingering-engraver.cc — finger event attaches to
                    // the host note. Keyed by the note's source position.
                    _fingeringByPosition[node.SourceStart] = finger;
                }
                else if (markSyntax.Name.Equals("text", StringComparison.Ordinal))
                {
                    // @text("dolce")[.up/.down] — free expressive text on the host
                    // note. Rides the DynamicText pipeline as expressive text: it
                    // is NOT a dynamic level, so hairpins ignore it and MIDI is
                    // untouched. LILYPOND-REF: TextScript (LP's c^"text"/c_"text"),
                    // direction DOWN by default.
                    // On a multi-measure rest (`R1*4@text("tacet")`, and the one-bar `R1` too —
                    // the capital R is the multi-measure event whatever its count) LilyPond makes
                    // a MultiMeasureRestText, not a TextScript: direction UP by default, X centred
                    // on the rest's span, Y sided off the rest's count number — placed by
                    // DynamicEngraver.PlaceOnMultiMeasureRests once the rest's span is laid out
                    // (2026-09-30; a TextScript below the column until then).
                    // LILYPOND-REF: scm/define-grobs.scm:2425-2438 MultiMeasureRestText (outside-staff-priority 450);
                    //   lily/multi-measure-rest-engraver.cc:150-164 Multi_measure_rest_engraver::initialize_grobs
                    // The fermata is MultiMeasureRestScript (UP, :2450-2452) and already stands
                    // up, from the rest arm's stemUp: false.
                    bool onMmr = node is RestSyntax { RestText: "R" };
                    if (Semantics.AnnotationValues.Text(markSyntax) is { } freeText)
                        _dynamics.Add(new DynamicItem(
                            freeText, measureIndex, itemIndex, markSyntax.SourceStart, _v.Cursor.StaffIndex)
                        {
                            IsAbove = onMmr ? markSyntax.ForcedAbove != false : markSyntax.ForcedAbove == true,
                            VoiceIndex = _v.Cursor.VoiceIndex,
                            // Its item's moment, as a level's (CollectDynamics): what a
                            // condensed staff compares two parts' texts by.
                            Moment = anchorTiming.Denominator != 0 ? anchorTiming : null,
                            OnMultiMeasureRest = onMmr,
                        });
                }
                else if (MusicMarkItem.ParseMarkName(markSyntax.MarkName) is { } compoundMark
                         && (IsNoteAnchoredPedalMark(compoundMark) || IsOttavaMark(compoundMark)))
                {
                    // A compound OTTAVA mark (the down forms @ottava(bassa) /
                    // @quindicesima(bassa)) written ON a note. The pedals reach this
                    // predicate too, but they are plain one-word names now
                    // (@!sustain), so they arrive through the articulation path
                    // above. Like the plain @ottava, anchor it to the
                    // host note's column via itemIndex/anchorTiming and — crucially —
                    // carry _v.Cursor.StaffIndex so the bracket and its octave
                    // transposition land on the AUTHORING staff. Without this the
                    // statement-level handler created it with no staff (defaulting to
                    // staff 0), so on a grand staff a lower-staff 8vb was attributed to
                    // the top staff. The statement-level handler then de-dupes this by
                    // source position. Non-pedal, non-ottava compound marks are left to
                    // that handler — except the rehearsal mark, which is built by the arm
                    // right below for the reason written there.
                    // LILYPOND-REF: piano-pedal-engraver.cc / ottava-engraver.cc.
                    _musicMarks.Add(new MusicMarkItem(
                        compoundMark, measureIndex, markSyntax.SourceStart, itemIndex, anchorTiming)
                    {
                        StaffIndex = _v.Cursor.StaffIndex,
                        VoiceIndex = _v.Cursor.VoiceIndex,
                    });
                }
                else if (Semantics.AnnotationValues.Rehearsal(markSyntax, out _) is { } rehearsalLabel)
                {
                    // @mark("A") — BUILT HERE, at the host note, and no longer deferred to
                    // the statement-level handler.
                    // ⚠️⚠️ THE DEFERRAL WAS THE DEFECT (user report, 2026-08-30). That handler
                    // only ever sees a mark the walk hands out as a SIBLING of its host note,
                    // and only the top-level walk does that: MusicSitesLazy descends INTO the
                    // note, so its @mark child follows it in the flat list. Every container
                    // that owns its own walk gathers its body's DIRECT children instead
                    // (`volta.Items`, `repeat.Body.Items`, `cue.Body.Items`,
                    // `tuplet.Body.Items`), so the child never became a site and the handler
                    // never ran — a rehearsal mark inside an inline ending, a tuplet, a
                    // repeat or a cue drew NOTHING, silently. MEASURED on the 2026-08-30
                    // corpus: 45 of the reader's own books, 120 restored letters, 0 texts
                    // lost. This is the ONLY mark family that was blind, because every other
                    // one (@rit, @text, @sustain, the compound ottava above) is already built
                    // on this path. Do not move it back up.
                    // ⚠️ The measure/position/label are the ones the statement handler wrote,
                    // and the anchoring is deliberately NOT the one the arm above uses: a
                    // rehearsal mark belongs to the BAR, so it takes no itemIndex and no
                    // anchorTiming. Handing it the note's column moves every mark already on
                    // the page. The LilyPond address for the label is on
                    // <see cref="Semantics.AnnotationValues.Rehearsal"/> — one home, not two.
                    // ⚠️⚠️ THE POSITION DE-DUPE MOVES WITH THE BUILD. The statement handler
                    // opened with MusicMarkExistsAt and that guard was doing REAL work, not
                    // guarding against itself: one written part collected onto TWO rendered
                    // staves (`staff bassline` + `tab bassline`, which is how most of the
                    // reader's books are scored) walks its notes once per staff, so this arm
                    // is reached twice for the same written mark. MEASURED without the
                    // guard: 秋桜 and Take On Me printed every letter TWICE, while a
                    // one-staff score (ポリリズム) was correct — the shape that makes a
                    // missing guard look like a working change. One written @mark is one
                    // printed mark, however many times it is walked or played.
                    // The statement handler keeps its own copy of this guard, so a mark
                    // that reaches BOTH paths is still built once, and its fallback stays
                    // for a mark that rode no note at all.
                    // ⚠️ EXCEPT MID-BAR (session 838): a mark on a note after the bar's first
                    // moment is LilyPond's own non-musical column at that moment, and the
                    // mark is centred on that column, not on the bar line — so it keeps the
                    // note's moment (still no itemIndex: it is not the note's grob). A mark at
                    // the bar's first moment keeps the default timing and stays the bar's.
                    // LILYPOND-REF: scm/define-grobs.scm:2876-2899 RehearsalMark — non-musical, break-alignable-interface.
                    if (!MusicMarkExistsAt(markSyntax.SourceStart))
                        _musicMarks.Add(new MusicMarkItem(
                            MusicMarkType.Rehearsal, rehearsalLabel, measureIndex, markSyntax.SourceStart,
                            anchorTiming: anchorTiming.Denominator != 0 && anchorTiming > Fraction.Zero
                                ? anchorTiming : default));
                }
                else
                {
                    // Everything still here is BUILT by the statement-level handler. That
                    // handler runs after this note has been added, so it can no longer see
                    // which measure the mark was written in; record it while the host note
                    // still says so. The mark is still made in exactly one place: only the
                    // measure travels. See _markHostMeasure.
                    _markHostMeasure[markSyntax.SourceStart] = measureIndex;
                }
            }
        }
    }

    /// <summary>The <c>forcedDir</c> of a trill event that is a fretted instrument's
    /// <c>@vibrato</c> (2026-11-13): a wave over its one note, not a start or an end of a trill
    /// span. Outside −1 / 0 / +1, the directions a <c>@trillSpan</c> is written with.</summary>
    private const int VibratoEvent = 2;

    /// <summary>The <c>forcedDir</c> slot of a trill spanner's STOP written on an empty chord
    /// (<c>&lt;&gt;@!trillSpan</c>) — a stop has no direction, and this one includes no note
    /// (<see cref="PairTrillSpannerEvents"/>).</summary>
    private const int EmptyChordStop = 3;

    /// <summary>
    /// True for the pedal music marks that anchor to the host note's column
    /// (the engage/release marks, @sustain … @treCorde). They are plain
    /// one-word names, so they arrive as ordinary note articulations and need this
    /// anchoring; compound marks (rehearsal, etc.) are handled at the statement
    /// level instead.
    /// </summary>
    private static bool IsNoteAnchoredPedalMark(MusicMarkType type) =>
        type is MusicMarkType.SustainOn or MusicMarkType.SustainOff
             or MusicMarkType.SostenutoOn or MusicMarkType.SostenutoOff
             or MusicMarkType.UnaCordaOn or MusicMarkType.UnaCordaOff;

    /// <summary>
    /// True for the ottava music marks. The down forms (@ottava(bassa) /
    /// @quindicesima(bassa)) arrive as compound MusicMarkSyntax note articulations
    /// and, like pedals, must be anchored WITH the staff index so a grand staff's
    /// lower-staff 8vb is drawn and transposed on its own staff. (The up forms are
    /// plain @ottava / @quindicesima identifiers handled on the simple mark path.)
    /// </summary>
    private static bool IsOttavaMark(MusicMarkType type) =>
        type is MusicMarkType.OttavaUp or MusicMarkType.OttavaDown
             or MusicMarkType.QuindicesUp or MusicMarkType.QuindicesDown;

    /// <summary>
    /// Pairs trill spanner start/stop events into TrillSpannerItems.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/scheme-engravers.scm:1798 Trill_spanner_engraver
    /// <para>
    /// The section carry rule (2026-09-29, with <paramref name="plays"/>): a trill open when
    /// its section ends is carried into the section played next and must end there — by a
    /// stop, a new start, or the score's end; a trill whose end is refused is cut at the end
    /// of its own section, as the hairpin is, and reported to <paramref name="carrySink"/>.
    /// A stop at a section's start with nothing open is the rule's D2 (nothing carried in) —
    /// until now such a stop was ignored in silence.
    /// </para>
    /// </remarks>
    private ImmutableArray<TrillSpannerItem> PairTrillSpannerEvents(int measureCount,
        SectionPlays? plays = null, List<SectionCarryWarning>? carrySink = null)
    {
        if (_trillSpannerEvents.Count == 0)
            return ImmutableArray<TrillSpannerItem>.Empty;

        var items = ImmutableArray.CreateBuilder<TrillSpannerItem>();
        (bool isStart, int measureIndex, int itemIndex, int sourcePosition, int staffIndex,
            int voiceIndex, int forcedDir)? pendingStart = null;
        var startedIn = plays != null ? new HashSet<int>() : null;

        // The spanner from `start` to (endMeasure, endItem) — cut at its own section's end
        // when the carry rule refuses the end.
        TrillSpannerItem Closed(
            (bool isStart, int measureIndex, int itemIndex, int sourcePosition, int staffIndex, int voiceIndex, int forcedDir) start,
            int endMeasure, int endItem, bool inclusive = false)
        {
            if (plays?.Judge(start.measureIndex, endMeasure) is { } fault)
            {
                carrySink?.Add(plays.Refused(start.sourcePosition, SectionSpanKind.Trill, fault, start.measureIndex));
                endMeasure = plays.CutMeasure(start.measureIndex);
                endItem = 0;
                inclusive = false;
            }
            return new TrillSpannerItem(start.measureIndex, start.itemIndex, endMeasure, endItem,
                start.sourcePosition, start.staffIndex, start.voiceIndex, Direction: start.forcedDir,
                EndInclusive: inclusive);
        }

        foreach (var evt in _trillSpannerEvents)
        {
            if (evt.forcedDir == VibratoEvent)
            {
                // One note's wave: from its note to the next (EndInclusive), no "tr", and no
                // part in the pairing of the trill spans around it.
                items.Add(new TrillSpannerItem(evt.measureIndex, evt.itemIndex, evt.measureIndex, evt.itemIndex,
                    evt.sourcePosition, evt.staffIndex, evt.voiceIndex, Direction: 1, EndInclusive: true, WaveOnly: true));
                continue;
            }
            if (evt.isStart)
            {
                // A NEW START while a spanner runs ENDS the running one at the new
                // start's own column — LilyPond's `ender = (or stop-event start-event)`:
                // the ended trill's right bound becomes the column the new one begins
                // on. Until 2026-08-09 the pending start was simply overwritten and the
                // running trill vanished without a mark (trill-spanner-direction.ly
                // chains four starts with no stop and lost the first three).
                // LILYPOND-REF: scm/scheme-engravers.scm:1809-1814 Trill_spanner_engraver
                //   process-music — the ender path; :1833-1837 note-column-interface
                //   acknowledger — the ended trill's right bound is the current column.
                if (pendingStart != null)
                    items.Add(Closed(pendingStart.Value, evt.measureIndex, evt.itemIndex));
                pendingStart = evt;
                startedIn?.Add(plays!.PlayAt(evt.measureIndex));
            }
            else if (pendingStart != null)
            {
                // The START event's voice owns the spanner: LilyPond's engraver lives in
                // that Voice context and makes the grob there (scheme-engravers.scm:1816),
                // so its supports and its left bound are that voice's columns.
                // An @!trillSpan INCLUDES its note (owner's decision 2026-10-28): the trill
                // runs to the next note (TrillSpannerItem.EndInclusive).
                // ⚠️ On an empty chord there is no note to include: the trill ends at the
                // chord's moment, as one ended by the next start does. Until session 1315 it
                // was "inclusive" there too — `e'2 <>@!trillSpan | g'1` ran over the g, and
                // after a piece's last note it ran to a note no bar has and was not drawn.
                items.Add(Closed(pendingStart.Value, evt.measureIndex, evt.itemIndex, inclusive: evt.forcedDir != EmptyChordStop));
                pendingStart = null;
            }
            else if (plays != null && plays.OnUnmatchedStop(evt.measureIndex,
                         startedIn!.Contains(plays.PlayAt(evt.measureIndex))) is { } closeFault)
                carrySink?.Add(plays.RefusedClose(evt.sourcePosition, SectionSpanKind.Trill, closeFault, evt.measureIndex));
        }

        // A start with no @!trillSpan runs to the END OF THE SCORE (it used to
        // be dropped without a mark). Encoded as a virtual stop at item 0 of the
        // measure PAST the last one, it rides the existing to-barline branch —
        // the engraver's endsOnMeasureStart allows EndMeasureIndex ==
        // measureLayouts.Length exactly for this — so the line stops short of the
        // final barline by the same term a written stop-at-bar does (LP measured:
        // both gaps 1.75, trillimpl/trillbar twins). Under the carry rule that end is
        // judged like any other: past the section played next, the trill is cut.
        // LILYPOND-REF: scm/scheme-engravers.scm:1798 Trill_spanner_engraver —
        //   finalize ends an open spanner at the piece's end column.
        if (pendingStart != null)
            items.Add(Closed(pendingStart.Value, measureCount, 0));

        return items.ToImmutable();
    }
}
