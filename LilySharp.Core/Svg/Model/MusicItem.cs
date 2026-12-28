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
using LilySharp.Core.Semantics;

namespace LilySharp.Core.Svg.Model;

/// <summary>
/// Notehead style from a <c>@notehead.x</c>-family annotation.
/// LILYPOND-REF: scm/define-grobs.scm NoteHead style property.
/// </summary>
public enum NoteheadStyle
{
    /// <summary>Default (plain) notehead.</summary>
    Default,
    /// <summary>Cross "x" notehead (<c>@notehead.x</c>) for ghost/percussion notes.</summary>
    Cross,
    /// <summary>Diamond notehead (<c>@notehead.diamond</c>) for harmonics.</summary>
    Diamond,
    /// <summary>Triangle notehead (<c>@notehead.triangle</c>) for the shape-note "do".</summary>
    Triangle,
    /// <summary>Slash notehead (<c>@notehead.slash</c>) for rhythm/comping notation.</summary>
    Slash,
    /// <summary>Crossed-circle notehead (<c>@notehead.xcircle</c>) for hi-hat and similar.</summary>
    XCircle,
    /// <summary>The open harmonic diamond at every duration — <c>@harmonic</c> on a chord
    /// member, the touched note of an artificial harmonic (owner-approved 2026-11-13, grammar
    /// evaluation 3). No <c>@notehead(…)</c> argument names it.
    /// LILYPOND-REF: ly/script-init.ly <c>harmonic = #(make-music 'HarmonicEvent)</c> —
    /// lily/new-fingering-engraver.cc:119-121 sets the head's style to <c>harmonic</c>.</summary>
    Harmonic,
    /// <summary>The harmonic diamond, open down to the half note and filled from the quarter
    /// on — the head of <c>@harmonic(12)</c>, a natural harmonic at a fret (owner-approved
    /// 2026-11-13, grammar evaluation 3).
    /// LILYPOND-REF: ly/music-functions-init.ly <c>harmonicByFret</c> — style
    /// <c>harmonic-mixed</c>.</summary>
    HarmonicMixed,
}

/// <summary>
/// Which engraving voice — LilyPond's <c>Voice</c> CONTEXT — an item was routed into.
/// </summary>
/// <remarks>
/// Only horizontal spacing asks: LilyPond's left-head refinement of a column pair runs once
/// per <c>NoteSpacing</c> wish, and a wish's <c>right-items</c> are filled by
/// <c>last_spacing_</c>, an INSTANCE member of a Voice engraver — so a pair no single context
/// occupies at both ends is linked by nothing and keeps its raw duration spring.
/// LILYPOND-REF: lily/note-spacing-engraver.cc:75-78 add_spacing_item — the previous wish of
/// THIS engraver gets the new column;
/// LILYPOND-REF: ly/engraver-init.ly:419 Note_spacing_engraver — consisted by <c>Voice</c>.
/// <para>
/// ⚠️ NOT A LITERAL PORT: LilyPond never records this on an event, because there the context
/// IS the object that owns the engraver. Lily# flattens the combiner's five contexts into two
/// item sequences, which discards exactly which one each item came from, so the fact has to
/// ride the item. Derived from LilyPond, so cited as such (HANDOFF §7.6 ⒝).
/// </para>
/// </remarks>
public enum VoiceContextId
{
    /// <summary>Not routed by the part combiner: the staff's ordinary voice.</summary>
    Default,

    /// <summary>
    /// A cue region. ⚠️ DERIVED, NOT STAMPED — <see cref="NoteItem.IsCue"/> is a per-note
    /// flag and the only thing a cue item carries today, so spacing maps it onto this value
    /// rather than reading it here. Two adjacent cue regions are two <c>CueVoice</c> contexts
    /// in LilyPond and are still one value here; that departure is named at
    /// <c>SpacingRules.CrossesVoiceBoundary</c>.
    /// </summary>
    Cue,

    /// <summary>The part combiner's <c>one</c> context (part one, kept apart).</summary>
    CombineOne,

    /// <summary>The part combiner's <c>two</c> context (part two, kept apart).</summary>
    CombineTwo,

    /// <summary>The part combiner's <c>shared</c> context (both parts, one voice).</summary>
    CombineShared,

    /// <summary>The part combiner's <c>solo</c> context (one part sounding alone).</summary>
    CombineSolo,
}

/// <summary>
/// How the form reaches one play of a section — stamped on the play's first timed item
/// (<see cref="MusicItem.BeginsSectionPlay"/>). Ordered by strength: when a play writes no
/// timed item at all its stamp merges into the next one, and the stronger edge wins.
/// </summary>
public enum SectionPlayEdge : byte
{
    /// <summary>Not the first item of a play.</summary>
    None,

    /// <summary>The play simply follows the one before it: a span may be carried over.</summary>
    Sequential,

    /// <summary>The play is a volta ending, or follows one: what precedes it differs from pass
    /// to pass, so no slur, phrasing slur or hairpin may be carried over (a tie may — it is
    /// carried along the PLAYED order, <see cref="Collector.SectionPlayGraph"/>).</summary>
    Volta,

    /// <summary>A repeat sign (<c>|:</c>, <c>:|</c>, <c>:|:</c>) or a jump mark (segno, coda,
    /// D.S., D.C., fine) stands between the play and the one before it: no slur, phrasing slur
    /// or hairpin may be carried over (a tie may, as for <see cref="Volta"/>).</summary>
    Repeat,
}

/// <summary>
/// What a section play is to a form repeat — stamped with <see cref="MusicItem.BeginsSectionPlay"/>
/// so the PLAYED order can be rebuilt from the engraved one (<see cref="Collector.SectionPlayGraph"/>),
/// the order MIDI plays: each run's body once per pass, then that pass's ending.
/// </summary>
public enum SectionRepeatRole : byte
{
    /// <summary>Not inside a form repeat block.</summary>
    None,
    /// <summary>A play of a repeat block's body.</summary>
    Body,
    /// <summary>One of a repeat block's endings (<c>[1. A]</c>), in written order — the play of
    /// its FIRST section.</summary>
    Ending,
    /// <summary>A later section of the same ending (<c>D</c> in <c>[1. C D]</c>): played right
    /// after the one before it, on the same pass.</summary>
    EndingContinued,
}

/// <summary>
/// The <see cref="MusicItem"/> fields almost no item writes, held behind ONE reference so the
/// ordinary item neither stores nor copies them — the base's half of the split
/// <see cref="NoteItemRare"/> describes, under the same rules. Every item type pays for the
/// base, so <c>RestItem</c> and <c>ChordItem</c> get thinner with it.
/// </summary>
internal sealed record MusicItemRare
{
    internal static readonly MusicItemRare Empty = new();

    public VoiceContextId VoiceContext { get; init; }
    public bool BeginsCueRegion { get; init; }
    public SectionPlayEdge BeginsSectionPlay { get; init; }
    public string? SectionPlayName { get; init; }
    public SectionRepeatRole SectionRepeatRole { get; init; }
    public bool SectionRepeatRunStart { get; init; }
    public int SectionRepeatCount { get; init; }
    public PassSet SectionEndingPasses { get; init; }
    public bool SectionPlayRewinds { get; init; }
    public string? SectionPlayMarksBefore { get; init; }
    public string? SectionPlayMarksAfter { get; init; }
    public string? ScoreSignsBefore { get; init; }
    public string? ScoreSignsAfter { get; init; }
    public bool GraceSlash { get; init; }
    public bool GraceStemDown { get; init; }
    public bool WrittenAfterGrace { get; init; }
    public Fraction? AfterGracePlaying { get; init; }
    public bool HasPhrasingSlurStart { get; init; }
    public bool HasPhrasingSlurEnd { get; init; }
    public int PhrasingSlurDirection { get; init; }
    public BowLine SlurLine { get; init; }
    public BowLine TieLine { get; init; }
    public BowLine PhrasingSlurLine { get; init; }
    public bool BeamBreakBefore { get; init; }
    public int PhrasingSlurStartSourcePosition { get; init; } = MusicItem.NoSourcePosition;
    public int PhrasingSlurEndSourcePosition { get; init; } = MusicItem.NoSourcePosition;
    public int LaissezVibrerSourcePosition { get; init; } = MusicItem.NoSourcePosition;
    public int RepeatTieSourcePosition { get; init; } = MusicItem.NoSourcePosition;
    public string? TodoKey { get; init; }
    public string? TodoMemo { get; init; }
    public bool TodoBelow { get; init; }
    public bool TodoSideWritten { get; init; }
    public bool CrossWritten { get; init; }
    public int CrossStaffIndex { get; init; } = -1;
    public bool ClosesWithoutWish { get; init; }
    public double DotColumnShift { get; init; }
    public SpanArpeggioPart SpanArpeggio { get; init; }
    public int ApproachGesture { get; init; }
    public int LeavingGesture { get; init; }
}

/// <summary>
/// Base type for all music items that have duration.
/// </summary>
public abstract record MusicItem
{
    // The rarely-written base fields; null when the item writes none of them. See
    // MusicItemRare — `with` shares the box until an init below replaces it.
    private MusicItemRare? _rareBase;

    // Identity, not value equality: see ModelIdentity. One declaration here answers for the whole hierarchy.
    public virtual bool Equals(MusicItem? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public override int GetHashCode() => ModelIdentity.HashOf(this);

    /// <summary>
    /// How much MEASURE TIME this item takes, as a fraction of a whole note — zero in grace
    /// time, whatever <see cref="SoundingDuration"/> says outside it.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE GRACE ARM IS HERE AND NOWHERE ELSE, because the clock is read in far too many
    /// walks to patch one at a time: the item springs, the column grid, the measure-fill
    /// check, the beam grouper and the bar-completion rule all step by this number, and a
    /// grace note that reported its WRITTEN sixteenth to them shoved every column after it
    /// along by a sixteenth's worth of time (measured: that alone moved nine snapshots and
    /// nineteen ledger points the day the grace body started being walked).
    /// <para>
    /// LILYPOND-REF: lily/moment.cc / lily/grace-engraver.cc — LilyPond keeps grace time in a
    /// SEPARATE part of the Moment (<c>grace_part_</c>) precisely so the main clock does not
    /// see it. <see cref="GraceTime"/> is the Lily# form of standing in that part.
    /// </para>
    /// </remarks>
    public Fraction Duration => GraceTime ? Fraction.Zero : SoundingDuration;

    /// <summary>
    /// The item's own written length before grace time is taken into account — the notation's
    /// answer, which a grace note keeps (its head, flag and beam count are read from
    /// <c>BaseDuration</c> and its dots, and those are unaffected).
    /// </summary>
    protected abstract Fraction SoundingDuration { get; }

    /// <summary>
    /// Which engraving voice engraved this item; <see cref="VoiceContextId.Default"/> for
    /// everything the part combiner did not route. Stamped by
    /// <c>Collector.PartCombiner.InContext</c> and read only by horizontal spacing — see
    /// <see cref="VoiceContextId"/> for why the fact has to be on the item at all.
    /// </summary>
    public VoiceContextId VoiceContext
    {
        get => _rareBase?.VoiceContext ?? VoiceContextId.Default;
        init { if (value != VoiceContext) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { VoiceContext = value }; }
    }

    /// <summary>
    /// Whether the note wrote <c>@cross</c>. What that moves it to is only known once the
    /// score's staves are (<see cref="CrossStaffIndex"/>).
    /// </summary>
    public bool CrossWritten
    {
        get => _rareBase?.CrossWritten ?? false;
        init { if (value != CrossWritten) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { CrossWritten = value }; }
    }

    /// <summary>
    /// The global index of the staff this note is DRAWN on when <c>@cross</c> moved it, −1 when
    /// it stands on its own part's staff. The note's <c>StaffPosition</c> is then read under
    /// that staff's clef, about that staff's middle line — LilyPond's <c>\change Staff</c>
    /// moves the note's Voice, and the heads ask the staff they are now in
    /// (LILYPOND-REF: lily/staff-symbol-referencer.cc:65-68 get_position).
    /// </summary>
    public int CrossStaffIndex
    {
        get => _rareBase?.CrossStaffIndex ?? -1;
        init { if (value != CrossStaffIndex) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { CrossStaffIndex = value }; }
    }

    /// <summary>
    /// How far up, in staff positions, the staff a moved note stands on is from its own part's
    /// staff at the PURE distance, 0 for a note that did not move. A column's skyline holds its
    /// parts in one frame, the system's: the note's <c>StaffPosition</c> is about the other
    /// staff's middle line, and this is what brings it into its neighbours' frame.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-interface.cc:78-85 Spacing_interface::skylines — each
    ///   separation item's skyline is shifted by its staff's
    ///   <c>pure_relative_y_coordinate (system)</c> before the two sides meet.
    /// Written in place, once the staves it depends on have their notes
    /// (<c>MeasureCollector.RestampMovedBeams</c>), and public so that it enters
    /// <c>MeasureContentKey</c>: an edit on the other staff can move it.
    /// </remarks>
    public double CrossPureShift => _crossPureShift;
    private double _crossPureShift;

    internal void StampCrossPureShift(double shift) => _crossPureShift = shift;

    /// <summary>
    /// The last column of a bar whose voice stands on another staff at the bar line (the next
    /// bar's first note is drawn elsewhere, <c>@cross</c>): no Note_spacing wish reaches the bar
    /// line from it, so the closing spring is the bare duration's.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-spacing-engraver.cc:110-120 stop_translation_timestep — the bar
    ///   line's column joins <c>last_spacings_[parent]</c>, the wish filed under the staff the
    ///   voice is in NOW; lily/spacing-spanner.cc:380-393 — no wish, no merge_springs.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1094/w3/bar2.ly): moved then home 2.400, moved
    /// then moved 2.754, home then moved 2.400, home then home 2.254, and the stem correction
    /// moves only the second and the last.
    /// </remarks>
    public bool ClosesWithoutWish
    {
        get => _rareBase?.ClosesWithoutWish ?? false;
        init { if (value != ClosesWithoutWish) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { ClosesWithoutWish = value }; }
    }

    /// <summary>How far right of this item's own dots the dot column it shares stands: voices at
    /// one moment have one column (<c>ElementCoordinator.StampDotColumns</c>).</summary>
    /// <remarks>
    /// LILYPOND-REF: lily/dot-column.cc:229-232 calc_positioning_done — the one column is translated
    ///   by the configuration's x_offset, the rightmost any of its dots needs.
    /// </remarks>
    public double DotColumnShift
    {
        get => _rareBase?.DotColumnShift ?? 0;
        init { if (value != DotColumnShift) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { DotColumnShift = value }; }
    }

    /// <summary>
    /// The invisible arpeggio of its own this note or chord holds under a cross-staff one
    /// (<c>@arpeggio(cross)</c>): the lower staff's chord or note the line runs down to, and a
    /// single note that writes the mark. The column keeps the room an arpeggio of its own
    /// would take; the one drawn line is the upper chord's <see cref="ArpeggioItem"/>.
    /// </summary>
    /// <remarks>
    /// A chord that writes the mark itself says so with <c>ChordItem.HasArpeggio</c> /
    /// <c>HasArpeggioBracket</c> as any rolled chord does; this is for the columns that have
    /// neither. Stamped on the lower staff once every staff is collected
    /// (<c>Collector.CrossArpeggios.Connect</c>), and public so that it enters
    /// <c>MeasureContentKey</c>: an edit on the staff above can change it.
    /// </remarks>
    public SpanArpeggioPart SpanArpeggio
    {
        get => _rareBase?.SpanArpeggio ?? SpanArpeggioPart.None;
        init { if (value != SpanArpeggio) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SpanArpeggio = value }; }
    }

    /// <summary>
    /// The curve that arrives at this note or chord FROM THE LEFT — <c>@scoop</c> (+1, it
    /// rises into the head from below) or <c>@plop</c> (−1, it falls into it from above) — or
    /// 0. On the item so that its column keeps the curve's room
    /// (<c>ArticulationEngraver.BendApproachLeftReach</c>); the mark itself is drawn off its
    /// <see cref="ArticulationItem"/>. Not stamped on a grace note, whose run is spaced by
    /// its own springs.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: LilyPond has no scoop or plop (grammar evaluation 4, 2026-11-13).
    ///   departs from: nothing — there is no LilyPond counterpart to depart from.
    ///   goes away when: LilyPond grows one.
    ///   observed by: EngravingCollisions4Tests (the curve clears what stands before it).
    /// </remarks>
    public int ApproachGesture
    {
        get => _rareBase?.ApproachGesture ?? 0;
        init { if (value != ApproachGesture) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { ApproachGesture = value }; }
    }

    /// <summary>
    /// The curve that LEAVES this note or chord to the right — <c>@doit</c> (+1, it rises) or
    /// <c>@fall</c> (−1, it drops), LilyPond's BendAfter — or 0. On the item so that its
    /// column keeps the curve's shortest form clear of the next column's ink
    /// (<c>ItemSkylineFactory.AddLeavingGesture</c>, where the reason is); the mark itself is
    /// drawn off its <see cref="ArticulationItem"/>. Not stamped on a grace note.
    /// </summary>
    public int LeavingGesture
    {
        get => _rareBase?.LeavingGesture ?? 0;
        init { if (value != LeavingGesture) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { LeavingGesture = value }; }
    }

    /// <summary>
    /// The item's <c>@todo</c> mark: its key, <c>""</c> when the mark names none, or null
    /// when there is no mark. Engraves nothing and plays nothing; the drawing stamps the
    /// item's glyphs <c>data-todo</c> with it, which is what the preview colours
    /// (<c>Semantics.TodoAnnotation</c>).
    /// </summary>
    public string? TodoKey
    {
        get => _rareBase?.TodoKey;
        init { if (value != TodoKey) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { TodoKey = value }; }
    }

    /// <summary>
    /// The mark's memo (<c>@todo("memo")</c>), or null without one. Like <see cref="TodoKey"/>
    /// it engraves nothing and takes no space: the preview draws it as red ink OVER the page —
    /// a callout beside the staff with a leader to the ringed head (<c>SharedRenderer.DrawTodoMarks</c>),
    /// above by default, below for <see cref="TodoBelow"/>. Owner's decisions
    /// 2026-10-10: nothing on the page moves for a mark, as nothing moves for a pencilled note.
    /// </summary>
    public string? TodoMemo
    {
        get => _rareBase?.TodoMemo;
        init { if (value != TodoMemo) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { TodoMemo = value }; }
    }

    /// <summary>
    /// The memo's side: below the staff for <c>.down</c>, and — owner's decision 2026-10-17 —
    /// for a note of the LOWER voice of a staff that has two (the stems-down voice of
    /// <c>voice { } { }</c>, or the second part of a shared staff), since that voice is read
    /// below; <c>.up</c> keeps such a memo above. Set with the voice's direction
    /// (<c>MeasureCollector.Stems</c>, <c>PartCombiner</c>) unless <see cref="TodoSideWritten"/>.
    /// </summary>
    public bool TodoBelow
    {
        get => _rareBase?.TodoBelow ?? false;
        init { if (value != TodoBelow) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { TodoBelow = value }; }
    }

    /// <summary>True when the mark wrote its side (<c>.up</c> / <c>.down</c>), so the voice's
    /// direction leaves <see cref="TodoBelow"/> alone.</summary>
    public bool TodoSideWritten
    {
        get => _rareBase?.TodoSideWritten ?? false;
        init { if (value != TodoSideWritten) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { TodoSideWritten = value }; }
    }

    /// <summary>This item's memo moved to the side its voice reads from — below for the lower
    /// voice — unless the mark wrote its side. Identity for an item without a memo.</summary>
    public MusicItem WithTodoSideOfVoice(bool up)
        => TodoMemo == null || TodoSideWritten || TodoBelow == !up ? this : this with { TodoBelow = !up };

    /// <summary>
    /// Whether this item is the FIRST note or chord of its <c>cue { … }</c> region — the stamp
    /// that tells two ADJACENT regions apart, which a per-note cue flag alone cannot.
    /// </summary>
    /// <remarks>
    /// <c>cue { … } cue { … }</c> is two <c>CueVoice</c> contexts in LilyPond, and it refuses
    /// BOTH things that straddle their shared edge: a slur or tie across it (MEASURED
    /// 2026-08-15, scratch/cue-span-probe/cs5-between-cues.ly — the slur form warns
    /// "unterminated slur" / "cannot end slur", the tie form is dropped IN SILENCE) and the
    /// spring refinement across it (MEASURED, probe voice-boundary-spacing.ly section F — the
    /// step reads the raw duration ideal, ledger <c>cue.column.region-edge</c>). Both ends
    /// answer <c>IsCue</c> true, so that edge is invisible to the flag and had to be stamped.
    /// <para>
    /// ⚠️ ON THE BASE, though only a note or chord ever carries it, for the reason
    /// <see cref="VoiceContext"/> is: the readers hold <c>MusicItem</c>, and one property is one
    /// house — the diagnostic (LYS4012) and horizontal spacing
    /// (<c>SpacingRules.CrossesVoiceBoundary</c>) must give the same answer about one edge.
    /// A rest inside a region does not carry it, and cannot: <c>RestItem</c> has no cue flag at
    /// all (a known gap, named on test/cue-region-measure).
    /// </para>
    /// <para>
    /// ⚠️ A FLAG ON THE EDGE, NOT AN ID FOR THE REGION, and that is the point: an ordinal would
    /// have to survive the collect resume's suffix splice, whose adopted tail carries the numbers
    /// of the walk that recorded it — a second delta to renumber and to get wrong. This flag is a
    /// function of the item's own place in its own region, so an adopted tail is already right (a
    /// region never straddles a splice: <c>MeasureCollector.WalkCarriesNothing</c> demands
    /// <c>_cueDepth == 0</c> at every checkpoint), and it is position-independent, so
    /// <c>MeasureContentKey</c> keeps folding it while an edit shifts the text under it.
    /// Consumers that need the region IDENTITY derive it where they ALREADY walk:
    /// <c>SlurPairingScanner</c> counts regions as it scans; a tie's target is the very next
    /// note, so "the target begins a region" IS "the target is in another region"; and spacing
    /// asks only whether a region reaches back over the column pair.
    /// </para>
    /// </remarks>
    public bool BeginsCueRegion
    {
        get => _rareBase?.BeginsCueRegion ?? false;
        init { if (value != BeginsCueRegion) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { BeginsCueRegion = value }; }
    }

    /// <summary>
    /// Whether this item is the FIRST timed item (a note, a chord or a rest, spacer included;
    /// never a grace) of one PLAY of a section, and how the form reached that play:
    /// <see cref="SectionPlayEdge.None"/> on every other item.
    /// </summary>
    /// <remarks>
    /// The edge a slur, phrasing slur, tie or hairpin may be carried over: a span open when a
    /// section ends continues into the section the form plays NEXT, and must end there
    /// (<see cref="Collector.SectionPlayCursor"/> holds the rule, and every reader of these spans
    /// asks it). Played order is the collector's order, so <c>form { C D C E }</c> gives four
    /// stamps and the second C's slur is carried into E, not into the D written after C.
    /// <para>
    /// ⚠️ A FLAG ON THE EDGE, NOT AN ORDINAL, for the reason <see cref="BeginsCueRegion"/>
    /// gives: it is a function of the item's own place in its own play, so a resumed or spliced
    /// collect adopts it unchanged, and it is position-independent CONTENT for
    /// <c>MeasureContentKey</c>. Readers count plays as they walk.
    /// </para>
    /// </remarks>
    public SectionPlayEdge BeginsSectionPlay
    {
        get => _rareBase?.BeginsSectionPlay ?? SectionPlayEdge.None;
        init { if (value != BeginsSectionPlay) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { BeginsSectionPlay = value }; }
    }

    /// <summary>The name of the section whose play <see cref="BeginsSectionPlay"/> opens —
    /// for the words of a diagnostic only; null on every other item.</summary>
    public string? SectionPlayName
    {
        get => _rareBase?.SectionPlayName;
        init { if (value != SectionPlayName) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionPlayName = value }; }
    }

    /// <summary>On a play's first item: what the play is to a form repeat block (body or
    /// ending). With <see cref="SectionRepeatRunStart"/>, <see cref="SectionRepeatCount"/> and
    /// <see cref="SectionPlayRewinds"/> it is what <see cref="Collector.SectionPlayGraph"/>
    /// rebuilds the PLAYED order from — position-free content, like the edge.</summary>
    public SectionRepeatRole SectionRepeatRole
    {
        get => _rareBase?.SectionRepeatRole ?? SectionRepeatRole.None;
        init { if (value != SectionRepeatRole) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionRepeatRole = value }; }
    }

    /// <summary>On a play's first item: the play opens a repeat RUN (a block's first play, or
    /// the first after a <c>:|:</c> inside it).</summary>
    public bool SectionRepeatRunStart
    {
        get => _rareBase?.SectionRepeatRunStart ?? false;
        init { if (value != SectionRepeatRunStart) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionRepeatRunStart = value }; }
    }

    /// <summary>On a run's first item: the written <c>:|*N</c> play count, 0 when none.</summary>
    public int SectionRepeatCount
    {
        get => _rareBase?.SectionRepeatCount ?? 0;
        init { if (value != SectionRepeatCount) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionRepeatCount = value }; }
    }

    /// <summary>On an ending's first item (<see cref="SectionRepeatRole.Ending"/>): the passes
    /// its bracket names (<c>[1-2. B]</c> is {1, 2}) — which passes of the run the play follows
    /// the body on. <see cref="PassSet.None"/> on every other item.</summary>
    public PassSet SectionEndingPasses
    {
        get => _rareBase?.SectionEndingPasses ?? PassSet.None;
        init { if (value != SectionEndingPasses) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionEndingPasses = value }; }
    }

    /// <summary>On a play's first item: a one-sided form <c>:|</c> stands before the play, so
    /// the piece so far is played again before it.</summary>
    public bool SectionPlayRewinds
    {
        get => _rareBase?.SectionPlayRewinds ?? false;
        init { if (value != SectionPlayRewinds) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionPlayRewinds = value }; }
    }

    /// <summary>On a play's first item: the form-level navigation marks (segno, coda, fine,
    /// to coda, the jump texts) standing between the play before and this one, in form order —
    /// <c>Collector.NavMarkStamp</c>'s spelling, null when none. With
    /// <see cref="SectionPlayMarksAfter"/> it is what lets <see cref="Collector.SectionPlayGraph"/>
    /// rebuild the form's mark sequence and follow the jump texts (session 792). Content, like
    /// its siblings: the marks between two plays depend on the form text there alone.</summary>
    public string? SectionPlayMarksBefore
    {
        get => _rareBase?.SectionPlayMarksBefore;
        init { if (value != SectionPlayMarksBefore) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionPlayMarksBefore = value }; }
    }

    /// <summary>On the LAST play's first item: the form-level navigation marks standing after
    /// the last play (<c>… B dc al fine</c>), in form order; null on every other item and when
    /// the form ends on a play.</summary>
    public string? SectionPlayMarksAfter
    {
        get => _rareBase?.SectionPlayMarksAfter;
        init { if (value != SectionPlayMarksAfter) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SectionPlayMarksAfter = value }; }
    }

    /// <summary>On a bar's first item, in a book that writes repeat signs, endings or navigation
    /// marks in its MUSIC: the score's signs standing at the bar line the bar opens on — the
    /// form's and the music's, whichever voice writes them — in <c>Semantics.RepeatStream.Encode</c>'s
    /// spelling; null where no sign stands, and in every book that writes its repeats in the
    /// form alone. What lets <see cref="Collector.SectionPlayGraph"/> rebuild the score's sign
    /// column from one finished voice (docs/inline-repeat-design.md §4). Stamped by the
    /// collector as it finishes the voice (<c>MeasureCollector.StampTheScoresSigns</c>).</summary>
    public string? ScoreSignsBefore
    {
        get => _rareBase?.ScoreSignsBefore;
        init { if (value != ScoreSignsBefore) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { ScoreSignsBefore = value }; }
    }

    /// <summary>On the LAST bar's first item: the signs standing at the bar line that closes
    /// the voice (<see cref="ScoreSignsBefore"/>'s spelling); null on every other item.</summary>
    public string? ScoreSignsAfter
    {
        get => _rareBase?.ScoreSignsAfter;
        init { if (value != ScoreSignsAfter) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { ScoreSignsAfter = value }; }
    }

    /// <summary>
    /// True when this item was engraved in GRACE TIME — inside a <c>grace { }</c> body. It
    /// takes no measure time (<see cref="Collector.MeasureBuilder.EnterGraceTime"/> adds it
    /// without duration) and it is drawn at the grace font size.
    /// </summary>
    /// <remarks>
    /// ⚠️ A TIME DOMAIN, NOT A CONTEXT, and the distinction is LilyPond's own, read in its
    /// source at v2.26.0 (session 309): <c>ly/engraver-init.ly:432</c> declares
    /// <c>\name CueVoice</c>, so a cue IS a context and Lily# gives it
    /// <see cref="VoiceContextId.Cue"/>; <c>grep -c "name Grace"</c> over that same file is
    /// <c>0</c>. What a grace has instead is <c>\consists Grace_engraver</c> INSIDE
    /// <c>\name Voice</c> (:368, commented "sets properties"), and
    /// <c>lily/grace-engraver.cc</c> makes no grob at all — its <c>process_music</c> only
    /// calls <c>consider_change_grace_settings</c>. A grace note is therefore an ORDINARY
    /// event of an ordinary Voice, engraved by the same Note_heads / Stem / Beam / Slur /
    /// Tie / Script engravers as everything else, with the font switched underneath it.
    /// <para>
    /// ⚠️ THIS IS WHY THERE IS NO <c>VoiceContextId.Grace</c>: adding one would carve into
    /// the model a separation LilyPond does not have — an invention, not a port.
    /// </para>
    /// <para>
    /// ⚠️ ON THE BASE for the reason <see cref="BeginsCueRegion"/> is: the readers hold
    /// <c>MusicItem</c>, and a note, a chord and a rest can all stand in grace time.
    /// </para>
    /// </remarks>
    public bool GraceTime { get; init; }

    /// <summary>
    /// True when this item stands in an <c>acciaccatura { }</c> body, whose stem carries the
    /// diagonal stroke. Meaningless off <see cref="GraceTime"/>.
    /// </summary>
    /// <remarks>
    /// ⚠️ A PROPERTY OF THE FLAG, WHICH IS WHY IT RIDES THE ITEM RATHER THAN THE GROUP.
    /// LilyPond states the slash as a grob property on the note's own Flag —
    /// LILYPOND-REF: ly/grace-init.ly, <c>acciaccatura</c> sets
    /// <c>Flag.stroke-style = "grace"</c>, read by lily/flag.cc's stencil, and
    /// mf/feta-flags.mf:1228-1260 is the "grace dash" that stroke draws. So the stroke is
    /// drawn where the flag is drawn, by whoever draws the flag, and does not need the group
    /// to be re-consulted at draw time.
    /// <para>
    /// ⚠️ BEAMED ACCIACCATURAS DO NOT READ THIS. LilyPond puts the stroke on the BEAM there
    /// (<c>Beam.stencil</c> = a slashed stencil), which Lily# has never ported; the flagged
    /// case is the whole of what is drawn, here as before.
    /// </para>
    /// </remarks>
    public bool GraceSlash
    {
        get => _rareBase?.GraceSlash ?? false;
        init { if (value != GraceSlash) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { GraceSlash = value }; }
    }

    /// <summary>
    /// True on a mid-measure clef / key / time change that was written AFTER a <c>grace { }</c>
    /// whose items stand later in the list — <c>\grace e16 \clef bass f4</c>.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE LIST DOES NOT SAY IT: a grace waits for the next sounding item before its body
    /// is walked (MeasureCollector.OpenSoundingItem), so a change written between the grace and
    /// its main note is added FIRST and the two orders produce the same item list. LilyPond
    /// engraves the change at the moment it was written — after the grace, the main note's
    /// (t, 0) rather than the grace's — so the change column stands between the last grace
    /// column and the main note's (SpacingRules.ChangeStandsBeforeGrace reads this).
    /// LILYPOND-REF: lily/paper-column-engraver.cc:223-234 Paper_column_engraver::stop_translation_timestep — a column's "when" is its timestep's now_mom.
    /// </remarks>
    public bool WrittenAfterGrace
    {
        get => _rareBase?.WrittenAfterGrace ?? false;
        init { if (value != WrittenAfterGrace) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { WrittenAfterGrace = value }; }
    }

    /// <summary>
    /// The WRITTEN length of an afterGrace's main note — <c>c2</c> in <c>c2 afterGrace { d16 }</c>
    /// — when this item is one; null otherwise (session 940). The item sounds 3/4 of it in the
    /// list (<see cref="Duration"/>), and a spacer carrying the run holds the rest, but LilyPond's
    /// note is ONE event of the written length under a parallel skip, so the spacing engraver
    /// holds it playing for all of it: the column at the grace and the column after it are both
    /// priced as fractions of the main note's own spring
    /// (<c>SpacingRules.ComputeShortestPlayingAt</c>).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/music-functions-init.ly afterGrace — the main event keeps its duration under a parallel skip and \grace (afterGraceFraction).
    /// MEASURED (2.26.0, Lab sessions/p940/lp/ag.ly P1): `\afterGrace c2 { d16 } e2` — the empty
    /// column at 3/8 stands 1.024511 before the e, a quarter of the c2's spring (4.098045).
    /// </remarks>
    public Fraction? AfterGracePlaying
    {
        get => _rareBase?.AfterGracePlaying;
        init { if (value != AfterGracePlaying) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { AfterGracePlaying = value }; }
    }

    /// <summary>
    /// True when this grace-time item's stem points DOWN — a grace written by a lower voice of
    /// a <c>voice { } { }</c> span. Meaningless off <see cref="GraceTime"/>.
    /// </summary>
    /// <remarks>
    /// LilyPond pushes <c>(Voice Stem direction ,UP)</c> for a grace body only through
    /// <c>score-grace-settings</c>, the DEFAULT <c>graceSettings</c>; <c>\voiceOne</c> …
    /// <c>\voiceFour</c> replace <c>graceSettings</c> with <c>general-grace-settings</c>, which
    /// states no direction, so a voice's grace keeps the voice's own Stem direction.
    /// LILYPOND-REF: scm/music-functions.scm:652-656 score-grace-settings (Stem direction UP)
    /// LILYPOND-REF: scm/music-functions.scm:666-674 make-voice-props-set (graceSettings = general-grace-settings)
    /// MEASURED (LilyPond 2.26.0, Lab sessions/p725/tabgrace/stemdir.ly): under <c>\voiceTwo</c>
    /// both grace stems answer direction −1.
    /// <para>
    /// ⚠️ ONE ANSWER, STAMPED BY ONE HAND: <c>MeasureCollector.ProcessGraceRegion</c> decides it
    /// from the writing voice and the builder stamps it here and on every
    /// <see cref="GraceColumnInfo.StemDown"/> of the group, so the drawn stem and the spaced,
    /// beamed, slurred column cannot disagree. Rides the item for the reason
    /// <see cref="GraceSlash"/> does: the stem is drawn by whoever draws the note.
    /// </para>
    /// </remarks>
    public bool GraceStemDown
    {
        get => _rareBase?.GraceStemDown ?? false;
        init { if (value != GraceStemDown) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { GraceStemDown = value }; }
    }

    /// <summary>Source position in the syntax tree for click-to-source mapping.
    /// <c>init</c> (and declared on the base, not per subtype) so the collect
    /// resume's suffix splice can re-home an adopted item across an edit with a
    /// single <c>with</c> — positions are click-to-source data only, never read
    /// by the engravers (they key on measure/item indices).</summary>
    public int SourcePosition { get; init; }

    /// <summary>The value a bow offset takes when nothing wrote it — a grace slur
    /// (implied by <c>grace { }</c>) and a tab bow copied from a notation slur have no
    /// character of their own. Negative, so <c>CollectTailShifter.Window.TryShift</c>
    /// passes it through as the sentinel it is.</summary>
    public const int NoSourcePosition = -1;

    /// <summary>Source position of the <c>~</c> that opened a tie on this item, or
    /// <see cref="NoSourcePosition"/>.</summary>
    /// <remarks>
    /// ⚠️ THE MARKER'S OFFSET, NOT THIS ITEM'S — <see cref="SourcePosition"/> is where the
    /// NOTE stands and the tie mark is written after it, so the two are never equal. The
    /// bow is what cites this (SharedRenderer.Curves wraps it in a <c>Source</c> scope), so
    /// a caret on <c>~</c> lights the tie rather than the nearest preceding address.
    /// <para>
    /// ⚠️ ON THE BASE for the reason <see cref="SourcePosition"/> is: the suffix splice
    /// re-homes an adopted item with a single <c>with</c>
    /// (<c>CollectTailShifter.ShiftItem</c>), and <c>MeasureContentKey</c> must exclude
    /// every position field from the content key or an edit above the note churns it.
    /// Both are held to it by <c>CollectResumeTests.ShifterInventory_CoversEveryPositionField</c>.
    /// </para>
    /// </remarks>
    public int TieStartSourcePosition { get; init; } = NoSourcePosition;

    /// <summary>Source position of the <c>(</c> that opened a slur on this item, or
    /// <see cref="NoSourcePosition"/>. See <see cref="TieStartSourcePosition"/>.</summary>
    public int SlurStartSourcePosition { get; init; } = NoSourcePosition;

    /// <summary>Source position of the <c>)</c> that closed a slur on this item, or
    /// <see cref="NoSourcePosition"/>. The bow carries this as its <c>data-alt</c> alias —
    /// one slur is written at TWO places, and the caret must find it from either.</summary>
    public int SlurEndSourcePosition { get; init; } = NoSourcePosition;

    /// <summary>Whether a phrasing slur (<c>@phrasingSlur</c>) opens on this item. Only a
    /// note, a chord or a sounding rest is given one — the columns a PhrasingSlur binds to,
    /// as a slur does (<c>SlurDetector</c>).</summary>
    /// <remarks>
    /// ⚠️ ON THE BASE, AND SET IN ONE PLACE: the walk leaves the item's annotations with the
    /// builder, and the builder's two doors (<c>MeasureBuilder.TakePendingPhrasingSlur</c>)
    /// stamp the first column that arrives. A flag per constructor would be
    /// a dozen sites to keep in step. The bool is CONTENT (it enters
    /// <c>MeasureContentKey</c>); the two positions below are excluded and shifted, exactly
    /// like the slur trio above.
    /// </remarks>
    public bool HasPhrasingSlurStart
    {
        get => _rareBase?.HasPhrasingSlurStart ?? false;
        init { if (value != HasPhrasingSlurStart) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { HasPhrasingSlurStart = value }; }
    }

    /// <summary>Whether a phrasing slur (<c>@!phrasingSlur</c>) closes on this item. See
    /// <see cref="HasPhrasingSlurStart"/>.</summary>
    public bool HasPhrasingSlurEnd
    {
        get => _rareBase?.HasPhrasingSlurEnd ?? false;
        init { if (value != HasPhrasingSlurEnd) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { HasPhrasingSlurEnd = value }; }
    }

    /// <summary>The side the phrasing slur opening here was FORCED to — +1 for
    /// <c>@phrasingSlur.up</c>, −1 for <c>.down</c>, 0 when the slur's own rule decides.
    /// Content, like the two bools.</summary>
    /// <remarks>LILYPOND-REF: lily/slur-engraver.cc:190-191 Slur_engraver::create_slur —
    /// <c>if (dir) set_grob_direction (slur, dir)</c>, the direction of the event
    /// (<c>^\(</c> / <c>_\(</c>).</remarks>
    public int PhrasingSlurDirection
    {
        get => _rareBase?.PhrasingSlurDirection ?? 0;
        init { if (value != PhrasingSlurDirection) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { PhrasingSlurDirection = value }; }
    }

    /// <summary>No AUTOMATIC beam reaches this item from the one before it: it starts a
    /// syllable in a <c>beaming syllabic</c> part (owner-approved 2026-11-13, grammar evaluation
    /// 3; <c>PartHeaderDefaults.BeamingSyllabic</c>). Content — <c>BeamDetector</c>'s walk ends
    /// its run here, and its memo folds the flag. A manual <c>[ ]</c> does not ask.</summary>
    public bool BeamBreakBefore
    {
        get => _rareBase?.BeamBreakBefore ?? false;
        init { if (value != BeamBreakBefore) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { BeamBreakBefore = value }; }
    }

    /// <summary>How the slur that BEGINS on this item is drawn — <c>c4@slur(dashed)( d e)</c>
    /// (owner-approved 2026-11-13, grammar evaluation 3); <see cref="BowLine.Solid"/> for
    /// every other. Content: the page differs by it. Read by <c>SlurDetector</c> onto
    /// <see cref="SlurItem.Line"/>.</summary>
    public BowLine SlurLine
    {
        get => _rareBase?.SlurLine ?? BowLine.Solid;
        init { if (value != SlurLine) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { SlurLine = value }; }
    }

    /// <summary>How the tie (a chord's ties) that begins on this item is drawn —
    /// <c>c2@tie(dashed)~ c2</c>. See <see cref="SlurLine"/>; read by <c>TieDetector</c> onto
    /// <see cref="TieItem.Line"/>.</summary>
    public BowLine TieLine
    {
        get => _rareBase?.TieLine ?? BowLine.Solid;
        init { if (value != TieLine) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { TieLine = value }; }
    }

    /// <summary>How the PHRASING slur that begins on this item is drawn —
    /// <c>c4@phrasingSlur(dashed) d e f@!phrasingSlur</c> (owner-approved 2026-11-13). Content,
    /// like <see cref="SlurLine"/>; stamped with the curve's other marks
    /// (<c>MeasureBuilder.TakePendingPhrasingSlur</c>) and read by <c>SlurDetector</c> onto
    /// <see cref="SlurItem.Line"/>.</summary>
    public BowLine PhrasingSlurLine
    {
        get => _rareBase?.PhrasingSlurLine ?? BowLine.Solid;
        init { if (value != PhrasingSlurLine) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { PhrasingSlurLine = value }; }
    }

    /// <summary>Source position of the <c>@</c> of the <c>@phrasingSlur</c> on this item, or
    /// <see cref="NoSourcePosition"/>. The curve's click target, as
    /// <see cref="SlurStartSourcePosition"/> is a slur's.</summary>
    public int PhrasingSlurStartSourcePosition
    {
        get => _rareBase?.PhrasingSlurStartSourcePosition ?? NoSourcePosition;
        init { if (value != PhrasingSlurStartSourcePosition) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { PhrasingSlurStartSourcePosition = value }; }
    }

    /// <summary>Source position of the <c>@</c> of the <c>@!phrasingSlur</c> on this item,
    /// or <see cref="NoSourcePosition"/> — the curve's <c>data-alt</c> alias.</summary>
    public int PhrasingSlurEndSourcePosition
    {
        get => _rareBase?.PhrasingSlurEndSourcePosition ?? NoSourcePosition;
        init { if (value != PhrasingSlurEndSourcePosition) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { PhrasingSlurEndSourcePosition = value }; }
    }

    /// <summary>Source position of the <c>@</c> that wrote the <c>@laissezVibrer</c> on this
    /// item, or <see cref="NoSourcePosition"/>. See <see cref="TieStartSourcePosition"/>.</summary>
    /// <remarks>
    /// ⚠️ THE ANNOTATION'S OFFSET, NOT THE NOTE'S — and not for the same reason as the bow
    /// trio above. A tie is written <c>~</c> and a slur <c>( )</c>; this bow is the THIRD
    /// family, written by an ANNOTATION. The rule the reader set for the other two — a bow
    /// names the characters that wrote it — lands here, so a caret on <c>@laissezVibrer</c>
    /// lights the tie. <see cref="SourcePosition"/> is the note's own address and citing it
    /// would light the note head instead, which is the side the slur decision rejected.
    /// <para>⚠️ A chord's members carry their OWN copy
    /// (<see cref="ChordNoteInfo.LaissezVibrerSourcePosition"/>): a chord-level
    /// <c>@laissezVibrer</c> half-ties every head from ONE annotation, a member-level one
    /// half-ties just its head from its own.</para>
    /// </remarks>
    public int LaissezVibrerSourcePosition
    {
        get => _rareBase?.LaissezVibrerSourcePosition ?? NoSourcePosition;
        init { if (value != LaissezVibrerSourcePosition) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { LaissezVibrerSourcePosition = value }; }
    }

    /// <summary>Source position of the <c>@</c> that wrote the <c>@repeatTie</c> on this
    /// item, or <see cref="NoSourcePosition"/>. See
    /// <see cref="LaissezVibrerSourcePosition"/>.</summary>
    public int RepeatTieSourcePosition
    {
        get => _rareBase?.RepeatTieSourcePosition ?? NoSourcePosition;
        init { if (value != RepeatTieSourcePosition) _rareBase = (_rareBase ?? MusicItemRare.Empty) with { RepeatTieSourcePosition = value }; }
    }

    /// <summary>
    /// Whether this item is a "loose" column that does not participate in spacing.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:200-280
    /// Loose grobs (tuplet brackets, fermata marks, etc.) are skipped during
    /// spring creation. They are positioned relative to their parent columns
    /// rather than being spacing contributors.
    /// </remarks>
    public virtual bool IsLoose => false;

    /// <summary>
    /// The staff position of this item's curve-side edge note: a chord's TOP note
    /// when <paramref name="preferTop"/> (e.g. an up-curving slur or tie), its BOTTOM
    /// note otherwise; a single note is its own edge. Null for items with no note
    /// head (rests, spacers, barlines).
    /// </summary>
    public static int? EdgeStaffPosition(MusicItem item, bool preferTop) => item switch
    {
        NoteItem n => n.StaffPosition,
        ChordItem c when c.Notes.Length > 0
            => preferTop ? c.Notes.Max(n => n.StaffPosition) : c.Notes.Min(n => n.StaffPosition),
        _ => null
    };

}

/// <summary>
/// The <see cref="NoteItem"/> fields almost no note writes, held behind ONE reference so the
/// ordinary note neither stores nor copies them.
/// </summary>
/// <remarks>
/// ⚠️ A STORAGE SPLIT, NOT A MODEL CHANGE. Every field below is still a public property of
/// <see cref="NoteItem"/>, reads the same, takes the same <c>with</c>, and answers the same to
/// the reflective nets (<c>CollectTailShifterTests</c>, <c>IncrementalReuseSoundnessTests</c>,
/// <c>ModelDeepDiff</c>); item equality was already identity (<c>MusicItem.Equals</c>).
/// Nothing about WHEN a value may be written has moved.
/// <para>
/// MEASURED (session 515, the user corpus: 326 books, 123,067 drawn notes): not one of these
/// fields is ever non-default, and a NoteItem costs 216 B — of which they are 80. The bake in
/// <c>MeasureCollector.ResolveBeamStemDirections</c> alone copies a NoteItem 563.18 times per
/// keystroke, and the type as a whole allocates 249,138 B per keystroke (1,153 copies).
/// </para>
/// <para>
/// ⚠️ THE BOX IS ONLY BUILT WHEN A VALUE IS ACTUALLY NON-DEFAULT — the constructor tests the
/// nine it takes before building one, and every <c>init</c> below compares first. Building it
/// unconditionally would make every note pay 88 B to save 72, which is the wrong way round.
/// </para>
/// </remarks>
internal sealed record NoteItemRare
{
    internal static readonly NoteItemRare Empty = new();

    public int TremoloBeams { get; init; }
    public int TremoloPairBeams { get; init; }
    public int TremoloGapCount { get; init; }
    public NoteheadStyle Notehead { get; init; }
    public bool HasGlissando { get; init; }
    public int FeatherDirection { get; init; }
    public bool IsCourtesy { get; init; }
    public double? AccidentalX { get; init; }
    public bool IsCue { get; init; }
    public string? EditorialAccidental { get; init; }
    public int? Fingering { get; init; }
    public bool HasLaissezVibrer { get; init; }
    public bool? LaissezVibrerUp { get; init; }
    public bool HasRepeatTie { get; init; }
    public bool? RepeatTieUp { get; init; }
    public bool? ForcedStemUp { get; init; }
    public bool ShiftOff { get; init; }
    public bool? VoiceStemUp { get; init; }
    public bool TabOutOfRange { get; init; }
    public string? LineStartAccidental { get; init; }
    public bool Parenthesized { get; init; }
    public int HarmonicFret { get; init; }
    public bool HarmonicOffString { get; init; }
}

/// <summary>
/// A single note.
/// </summary>
public sealed record NoteItem : MusicItem
{
    // The rarely-written fields; null when the note writes none of them. See NoteItemRare —
    // the record's synthesized copy constructor carries this reference, so `with` shares the
    // box until an init below replaces it (the box is immutable, so sharing is safe).
    private NoteItemRare? _rare;

    // init so a post-pass (e.g. OttavaTransposer) can shift the DISPLAY position
    // an octave without disturbing pitch/MIDI (which live in Midi/the syntax tree).
    /// <summary>The note's clef-relative vertical staff position, in diatonic steps from the middle staff line.</summary>
    public int StaffPosition { get; init; }
    /// <summary>The written note value before dots and tuplet scaling, as a fraction of a whole note.</summary>
    public Fraction BaseDuration { get; }
    /// <summary>The number of augmentation dots on the note.</summary>
    public int Dots { get; }
    /// <summary>The accidental glyph drawn left of the notehead (e.g. <c>sharp</c>, <c>flat</c>), or null for none.</summary>
    /// <remarks><c>init</c> so a per-STAFF post-pass can take it away: a tablature context
    /// has no Accidental grob at all (see <see cref="Collector.TabResolver.RemoveAccidentals"/>),
    /// and the accidental is decided once per PART, before the score binds that part to a
    /// staff.</remarks>
    public string? Accidental { get; init; }
    /// <summary>The displayed pitch <see cref="Accidental"/> was decided for, packed
    /// (<see cref="Model.WrittenPitch"/>), or 0 where none was (a drum or slash note).</summary>
    /// <remarks>The collect decides an accidental one VOICE at a time; this is what lets the
    /// per-staff pass (<see cref="Collector.StaffAccidentals"/>) read every voice's heads in
    /// time order afterwards, as LilyPond's Staff-context Accidental_engraver does.</remarks>
    public int WrittenPitch { get; init; }
    /// <summary>Number of tremolo beams (0 = no tremolo, 1-3 = tremolo).</summary>
    public int TremoloBeams => _rare?.TremoloBeams ?? 0;
    /// <summary>Two-note (chord) tremolo: the BETWEEN-stems beam count. The
    /// pair is written at the tremolo's total duration and sounds half of it
    /// each (TimeScale ½). 0 = not part of a pair.
    /// LILYPOND-REF: lily/chord-tremolo-engraver.cc.</summary>
    public int TremoloPairBeams
    {
        get => _rare?.TremoloPairBeams ?? 0;
        init { if (value != TremoloPairBeams) _rare = (_rare ?? NoteItemRare.Empty) with { TremoloPairBeams = value }; }
    }
    /// <summary>How many of the pair's beams are GAPPED — drawn short of the
    /// stems so the repeat symbol can't be read as an ordinary beam. 0 for a
    /// half-note pair (halves can't appear in a regular beam, so their tremolo
    /// beams reach the stems).
    /// LILYPOND-REF: lily/chord-tremolo-engraver.cc:117-140 acknowledge_stem —
    /// gap-count = min(flags, intlog2(repeat_count) + 1), set unless
    /// duration_log == 1.</summary>
    public int TremoloGapCount
    {
        get => _rare?.TremoloGapCount ?? 0;
        init { if (value != TremoloGapCount) _rare = (_rare ?? NoteItemRare.Empty) with { TremoloGapCount = value }; }
    }
    /// <summary>Notehead style (x / diamond / triangle / slash / xcircle).</summary>
    public NoteheadStyle Notehead
    {
        get => _rare?.Notehead ?? NoteheadStyle.Default;
        init { if (value != Notehead) _rare = (_rare ?? NoteItemRare.Empty) with { Notehead = value }; }
    }
    /// <summary>The head stands in parentheses (<c>@parenthesize</c>, LilyPond's
    /// <c>\parenthesize</c>) — a drummer's ghost note above all. Drawn around the head, its
    /// accidental and its dots; it takes no room (LilyPond's Parentheses grob widens nothing).</summary>
    public bool Parenthesized
    {
        get => _rare?.Parenthesized ?? false;
        init { if (value != Parenthesized) _rare = (_rare ?? NoteItemRare.Empty) with { Parenthesized = value }; }
    }
    /// <summary>Whether this note starts a tie to the next note.</summary>
    public bool HasTieStart { get; }
    /// <summary>Whether this note starts a slur.</summary>
    public bool HasSlurStart { get; }
    /// <summary>Whether this note ends a slur.</summary>
    public bool HasSlurEnd { get; }
    /// <summary>Whether this note starts a manual beam group.</summary>
    public bool HasBeamStart { get; init; }
    /// <summary>Whether this note ends a manual beam group.</summary>
    public bool HasBeamEnd { get; init; }
    /// <summary>
    /// Identity of the beam this note's stem belongs to, or null when it carries no beam.
    /// Set by <see cref="Collector.MeasureCollector"/> once BeamDetector has resolved the
    /// groups; the number itself is meaningless — only equality with another item's
    /// <see cref="BeamId"/> is.
    /// </summary>
    /// <remarks>
    /// This stands in for a Beam grob pointer. LilyPond asks whether two adjacent note
    /// columns share a beam by comparing the two <c>Stem::get_beam</c> results directly —
    /// LILYPOND-REF: lily/note-spacing.cc:288-293 stem_dir_correction
    /// (<c>beams_drul[LEFT] == beams_drul[RIGHT]</c> selects knee_correction over
    /// different_directions_correction). Nothing else about the beam is needed there, so
    /// nothing else is carried here.
    /// </remarks>
    public int? BeamId { get => _beamId; init => _beamId = value; }
    private int? _beamId;

    /// <summary>
    /// The PURE tip of this note's beamed stem, in staff positions (+up): the extreme of
    /// the beam group's same-direction members' UNBEAMED stem tips. Null when unbeamed.
    /// Baked by <c>MeasureCollector.ResolveBeamStemDirections</c> — the Lily# form of
    /// LilyPond's per-stem pure-height cache — and consumed by
    /// <c>SpacingRules.StemSpacingInfo</c>, whose whole band every spacing reader shares.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/stem.cc:387-447 Stem::internal_pure_height — the calc_beam
    ///   branch unites the same-direction members' unbeamed heights and clips the
    ///   NON-stem side back to this stem's own (:443 iv.intersect); the clip means one
    ///   number (the stem-side extreme) carries the whole result.
    /// LILYPOND-REF: lily/stem.cc:449-458 Stem::cache_pure_height — LilyPond itself
    ///   stores the answer on each stem, which is what baking it here mirrors.
    /// </remarks>
    public double? PureBeamedStemTip { get => _pureBeamedStemTip; init => _pureBeamedStemTip = value; }
    private double? _pureBeamedStemTip;

    /// <summary>Whether this note belongs to a beam group (set by BeamDetector once the
    /// group is resolved). Unlike <see cref="HasBeamStart"/>/<see cref="HasBeamEnd"/> this
    /// is true for a mid-beam note too, so slur edge scoring can ask "is this note beamed".
    /// It is exactly "<see cref="BeamId"/> is set" — one fact, one field.</summary>
    public bool IsBeamed => BeamId is not null;
    /// <summary>Whether this note has a glissando to the next note.</summary>
    public bool HasGlissando => _rare?.HasGlissando ?? false;
    /// <summary>Feathered beam direction: 0=none, 1=right (accel), -1=left (rit).</summary>
    /// <remarks>LILYPOND-REF: beam.cc:1039-1082 grow-direction</remarks>
    public int FeatherDirection => _rare?.FeatherDirection ?? 0;
    /// <summary>Whether this accidental is a courtesy (cautionary) accidental shown in parentheses.</summary>
    /// <remarks>LILYPOND-REF: lily/accidental.cc:147-148 parenthesized property</remarks>
    public bool IsCourtesy => _rare?.IsCourtesy ?? false;

    /// <summary>
    /// This note's accidental ink-left X, in staff spaces from the NOTE COLUMN's reference
    /// point, once the whole staff column's accidentals have been packed together — or null
    /// where nothing but this item stands on the column and the per-item solve is the same
    /// answer. See <see cref="Collector.StaffAccidentalColumns"/>.
    /// </summary>
    /// <remarks>
    /// The frame is the COLUMN, not this item: LilyPond's accidentals do NOT ride the
    /// note-collision shift (MEASURED — audit/lp-geometry/probes/cross-voice-accidental.ly,
    /// book XVA: the shifted voice's own flat still sits 0.35 left of the OTHER voice's head).
    /// Every reservation site already measures from the column, so they read this bare; the
    /// renderer draws at the shifted X and must subtract that shift back off.
    /// </remarks>
    public double? AccidentalX
    {
        get => _rare?.AccidentalX;
        init { if (value != AccidentalX) _rare = (_rare ?? NoteItemRare.Empty) with { AccidentalX = value }; }
    }
    /// <summary>Whether this note is a cue note (drawn at reduced size).</summary>
    /// <remarks>LILYPOND-REF: ly/engraver-init.ly CueVoice context — fontSize = #-4, magstep(-4) ≈ 0.66</remarks>
    public bool IsCue => _rare?.IsCue ?? false;

    /// <summary>
    /// The accidental a tie swallowed: this note is a tie's right head and would print this
    /// glyph, but LilyPond prints it only when the note starts a system (a broken tie's
    /// reminder). <see cref="Accidental"/> is null on such a note, so mid-line nothing reads,
    /// spaces or draws it; the line-start readers ask <see cref="TiedAccidentals.LineStartView"/>.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/accidental-engraver.cc:352-379 stop_translation_timestep — the right head's Accidental gets
    /// the tie; lily/accidental.cc:102-117 remove_tied — it suicides after line breaking
    /// unless the tie was broken (<c>tie-&gt;original ()</c>) or the accidental forced;
    /// lily/accidental-placement.cc:86-100 split_accidentals — until then it is a
    /// break reminder, which spacing counts only on a line-start column.
    /// </remarks>
    public string? LineStartAccidental
    {
        get => _rare?.LineStartAccidental;
        init { if (value != LineStartAccidental) _rare = (_rare ?? NoteItemRare.Empty) with { LineStartAccidental = value }; }
    }

    /// <summary>
    /// Editorial (suggestion) accidental kind ("sharp", "flat", "natural", ...)
    /// shown as a small accidental ABOVE the note (musica ficta), or null.
    /// When set, the regular left-of-note <see cref="Accidental"/> is
    /// suppressed — the suggestion replaces it.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:96-123 AccidentalSuggestion —
    /// (direction . UP), (font-size . -2), centered on the notehead.
    /// Different from IsCourtesy: editorial accidentals are musicological
    /// suggestions, while courtesy accidentals are reminders of canceled
    /// accidentals (parenthesized, left of the note).
    /// </remarks>
    /// <remarks><c>init</c> for the same reason as <see cref="Accidental"/>: the
    /// Accidental_engraver makes AccidentalSuggestion grobs too, so removing it removes
    /// these as well.</remarks>
    public string? EditorialAccidental
    {
        get => _rare?.EditorialAccidental;
        init { if (value != EditorialAccidental) _rare = (_rare ?? NoteItemRare.Empty) with { EditorialAccidental = value }; }
    }

    /// <summary>Whether this note carries an editorial (suggestion) accidental.</summary>
    public bool IsEditorial => EditorialAccidental != null;
    /// <summary>
    /// Optional finger number (1..5) attached to this note. Null when no fingering.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/fingering-engraver.cc — Fingering grob from finger event
    /// LilyPond syntax: <c>c4-1</c>; LilySharp surface: <c>c4@finger.1</c> via the
    /// existing compound-mark parser (no parser change required).
    /// </remarks>
    public int? Fingering
    {
        get => _rare?.Fingering;
        init { if (value != Fingering) _rare = (_rare ?? NoteItemRare.Empty) with { Fingering = value }; }
    }

    /// <summary>
    /// True when this note has a laissez-vibrer (l.v.) tie — a half-tie pointing
    /// to the right from the note, indicating "let ring".
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/laissez-vibrer-engraver.cc — LaissezVibrerTie grob
    /// LilyPond syntax: <c>c4\laissezVibrer</c>; LilySharp surface: <c>c4@laissezVibrer</c>.
    /// </remarks>
    public bool HasLaissezVibrer => _rare?.HasLaissezVibrer ?? false;

    /// <summary>
    /// Forced curve side of the l.v. tie from <c>@laissezVibrer.up/.down</c>
    /// (LP's <c>^\laissezVibrer</c>/<c>_\laissezVibrer</c>); null = automatic
    /// (the standard-directions rule — see TieVariantEngraver.SemiTiesOf).
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/laissez-vibrer-engraver.cc:99-103 acknowledge_note_head
    /// — the event's direction property is copied onto the tie.</remarks>
    public bool? LaissezVibrerUp
    {
        get => _rare?.LaissezVibrerUp;
        init { if (value != LaissezVibrerUp) _rare = (_rare ?? NoteItemRare.Empty) with { LaissezVibrerUp = value }; }
    }

    /// <summary>
    /// True when this note has a repeat-tie — a half-tie pointing in from the LEFT,
    /// typically used after a repeat barline to indicate continuation from the
    /// previous volta.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/repeat-tie-engraver.cc — RepeatTie grob
    /// LilyPond syntax: <c>c4\repeatTie</c>; LilySharp surface: <c>c4@repeatTie</c>.
    /// </remarks>
    public bool HasRepeatTie => _rare?.HasRepeatTie ?? false;

    /// <summary>
    /// Forced curve side of the repeat tie from <c>@repeatTie.up/.down</c>
    /// (LP's <c>^\repeatTie</c>/<c>_\repeatTie</c>); null = automatic.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/laissez-vibrer-engraver.cc:99-103 acknowledge_note_head
    /// — the event's direction is copied onto the tie; Repeat_tie_engraver inherits
    /// this whole path (repeat-tie-engraver.cc:27-33, a Laissez_vibrer_engraver that
    /// only swaps the event class and grob names).</remarks>
    public bool? RepeatTieUp
    {
        get => _rare?.RepeatTieUp;
        init { if (value != RepeatTieUp) _rare = (_rare ?? NoteItemRare.Empty) with { RepeatTieUp = value }; }
    }

    /// <summary>
    /// Time scale applied by enclosing tuplets (base/ratio, compounded when
    /// nested); 1 outside tuplets. <see cref="BaseDuration"/> stays the
    /// written notation; <see cref="SoundingDuration"/> is actual time (and
    /// <see cref="MusicItem.Duration"/> is that, or zero in grace time).
    /// </summary>
    public Fraction TimeScale { get; init; } = new Fraction(1, 1);

    /// <summary>The sounding duration with dots and tuplet <see cref="TimeScale"/> applied, as a fraction of a whole note.</summary>
    protected override Fraction SoundingDuration =>
        (Dots > 0 ? BaseDuration.Dotted(Dots) : BaseDuration) * TimeScale;

    /// <summary>
    /// Beam-resolved stem direction. A beam forces ONE direction onto all its
    /// members; the collector bakes that in here so spacing (skyline rods,
    /// stem-direction corrections) sees the same stems the renderer draws.
    /// LilyPond resolves directions in the engravers BEFORE spacing runs.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/beam.cc:182-246 Beam::calc_direction.</remarks>
    public bool? StemUpOverride { get => _stemUpOverride; init => _stemUpOverride = value; }
    private bool? _stemUpOverride;

    /// <summary>
    /// The beam bake's one door: <c>MeasureCollector.ResolveBeamStemDirections</c> writes the
    /// three stamps IN PLACE, and clears them on every item before it stamps any.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE ONLY MUTATION ON THIS MODEL, and it is confined to the collect phase, before
    /// the item is handed to anything that measures or draws it. The bake used to spell the
    /// same write as <c>n with { … }</c> — a whole 144-byte record per beamed note,
    /// 563.18 times a keystroke (session 514 measured 121,637 B; session 516 made the record
    /// itself smaller).
    /// <para>
    /// ⚠️ WHY <see cref="ClearBeamStamp"/> HAS TO EXIST. The collect resume's recording
    /// (<c>CollectWalkProbe.PreFinalizeMeasures</c>) is snapshotted BEFORE the bake runs and
    /// SHARES these item instances, so a stamp written here is visible to the prefix a later
    /// keystroke adopts. While the bake copied, the recording kept the unstamped originals
    /// and no stamped item ever reached the bake (MEASURED, session 514: zero). Writing in
    /// place ends that, so every bake now starts by clearing — a note that stops being a beam
    /// member must not keep the direction and tip of a beam it is no longer in.
    /// <see cref="StemUpOverride"/> and <see cref="PureBeamedStemTip"/> enter
    /// <c>MeasureContentKey</c> (only <see cref="BeamId"/> is excluded there, because its
    /// VALUE is meaningless), so a stale one would be believed rather than noticed.
    /// </para>
    /// </remarks>
    internal void StampBeam(bool stemUp, int beamId, double? pureTip)
    {
        _stemUpOverride = stemUp;
        _beamId = beamId;
        if (pureTip is not null)
            _pureBeamedStemTip = pureTip;
    }

    /// <summary>Takes the bake's three stamps off, so a re-bake cannot inherit the last
    /// one's answer. See <see cref="StampBeam"/>.</summary>
    /// <remarks>
    /// ⚠️ INSURANCE WITH NO OBSERVER, kept by decision (owner, 2026-11-07, session 1118).
    /// MEASURED (session 517, Lab sessions/p517): 9.3% of the items a bake receives arrive
    /// already stamped (340,977 of 3,683,264 — the re-bake is no idle path), yet every
    /// re-bake wrote back the SAME three values (RE-BAKE DIFFERED 0), so taking this clear
    /// out moves no test, no book of the corpus and neither of the two books written to
    /// break it. The argument above is still sound — a note that leaves its beam between two
    /// keystrokes would keep a stale direction and tip that MeasureContentKey believes — but
    /// no keystroke that does so has been found. Do not read a green poison here as a net;
    /// the two tests nearby pin the neighbouring behaviour only.
    /// </remarks>
    internal void ClearBeamStamp()
    {
        _stemUpOverride = null;
        _beamId = null;
        _pureBeamedStemTip = null;
    }

    /// <summary>
    /// A stem direction the WRITER asked for — <c>@stemUp</c> / <c>@stemDown</c> — or null.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc:894-905 Beam::get_default_dir and :946-956
    /// set_stem_directions — LilyPond keeps the asked-for direction and the derived one in
    /// SEPARATE properties (<c>direction</c>, set by <c>\stemUp</c>, against
    /// <c>default-direction</c>, the pitch callback), and the beam reads both: a stem that
    /// already carries a <c>direction</c> makes <c>force_dir</c> true — which turns OFF the
    /// "farthest head decides" rule and hands the beam to a vote among the stems — and it
    /// KEEPS its own direction when the beam stamps the group's onto the others.
    /// <para>
    /// ⚠️ THIS USED TO BE THE SAME FIELD AS <see cref="StemUpOverride"/>, and that is exactly
    /// why <c>@stemDown</c> did nothing to a beamed note: the beam resolver wrote the group's
    /// direction over every member and the annotation vanished without a word. Two quantities
    /// in one slot — the mirror of the trap HANDOFF 5.2 records about a bow's two heights.
    /// </para>
    /// </remarks>
    public bool? ForcedStemUp
    {
        get => _rare?.ForcedStemUp;
        init { if (value != ForcedStemUp) _rare = (_rare ?? NoteItemRare.Empty) with { ForcedStemUp = value }; }
    }

    /// <summary>
    /// The writer's <c>@shiftOff</c> (OMR REQUESTS #25): this note's column stays in its voice
    /// group's first slot, whatever the voice's number would give it.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/property-init.ly <c>shiftOff</c> — <c>NoteColumn.horizontal-shift</c> 0.
    /// One note's wish, as <c>\once \shiftOff</c>; read by <c>NoteCollision.HorizontalShift</c>.
    /// </remarks>
    public bool ShiftOff
    {
        get => _rare?.ShiftOff ?? false;
        init { if (value != ShiftOff) _rare = (_rare ?? NoteItemRare.Empty) with { ShiftOff = value }; }
    }

    /// <summary>
    /// The direction a polyphonic span's voice props set on this note (<c>\voiceOne</c> up,
    /// <c>\voiceTwo</c> down, …; a combined staff's "one" and "two" voices the same) — or null
    /// outside a span, for voices 5+, and in a combined staff's shared and solo voices.
    /// </summary>
    /// <remarks>
    /// <c>MeasureCollector.ResolveVoiceStemDirections</c> (and <c>PartCombiner.WithVoiceDirection</c>)
    /// writes it beside <see cref="StemUpOverride"/>, which carries the same answer on a notation
    /// staff but is ALSO the notation beam's pitch-derived direction — so a tab staff, whose
    /// stems read strings and not pitches, cannot tell the two apart there. <c>TabStaffGeometry</c>
    /// reads this one as a set direction: LilyPond's voice props reach the TabVoice's Stem like
    /// any other. It is also what a tie, a slur and a half-tie read for their side, and so it is
    /// set even when the writer asked the STEM a direction (<see cref="ForcedStemUp"/> keeps the
    /// stem; LilyPond's \stemDown overrides Stem.direction and no other grob's) — until 2026-09-29
    /// (第663 ⑼) a written stem direction left it null and those bows to the pitch rule.
    /// LILYPOND-REF: scm/music-functions.scm:666-674 make-voice-props-set — Stem.direction,
    ///   and every other grob of direction-polyphonic-grobs (:617-634).
    /// </remarks>
    public bool? VoiceStemUp
    {
        get => _rare?.VoiceStemUp;
        init { if (value != VoiceStemUp) _rare = (_rare ?? NoteItemRare.Empty) with { VoiceStemUp = value }; }
    }

    /// <summary>
    /// Grace notes written immediately before this note, "hanging" to the left of
    /// its column. Like a mid-measure clef change, they occupy horizontal space in
    /// FRONT of this column, so the spacing reserves their width via the same
    /// prefix-width mechanism (see MeasureLayouter). Empty when there is none.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/grace-spacing-engraver.cc — grace columns precede the main note's column.</remarks>
    public ImmutableArray<GraceColumnInfo> LeadingGrace { get; init; } = ImmutableArray<GraceColumnInfo>.Empty;

    /// <summary>
    /// Explicit tab string number (1 = highest-pitch string) from a <c>\N</c>
    /// annotation, or null for automatic string selection. On a tab staff the
    /// fret is computed for THIS string; ignored on a notation staff.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/tab-note-heads-engraver.cc — string number forces the fret's string.</remarks>
    public int? StringNumber { get; init; }

    /// <summary>The absolute sounding MIDI note number (clef-independent), used by
    /// the tab staff to compute frets — <see cref="StaffPosition"/> is a
    /// clef-relative visual position and must not be used for pitch.</summary>
    public int Midi { get; init; }

    /// <summary>
    /// True when this note is the DESTINATION of a tie (the held continuation).
    /// On a tab staff its fret number is hidden — the held string is not re-struck,
    /// so only the tie line shows the continuation (the rhythm/stem still draws).
    /// Ignored on a notation staff, which shows the tied notehead normally.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/tab-note-heads-engraver.cc — tied tab heads are transparent.</remarks>
    public bool IsTieTarget { get; init; }

    /// <summary>
    /// True when this is a dead (muted / ghost) note — a cross notehead
    /// (<see cref="Notehead"/> is <see cref="NoteheadStyle.Cross"/>, set with this) in
    /// notation and the same cross glyph in place of the fret number in tab. Read by the
    /// tab renderer and the exporters; the staff's head reads the STYLE.
    /// </summary>
    /// <remarks>LILYPOND-REF: ly/property-init.ly xNote / deadNote — <c>\tweak style #cross-style</c>
    /// on the note, nothing else; scm/output-lib.scm:782-786 note-head::calc-glyph-name — the
    /// style picks the glyph (select-head-glyph), so the cross is the head's own.</remarks>
    public bool IsDead { get; init; }

    /// <summary>
    /// True when no string of the tab frets this note at 0..24 — it sounds below the lowest
    /// string, or above the 24th fret of the highest — so it cannot be fretted (below, it would
    /// clamp to a wrong open string, fret 0; above, to the lowest string at a fret past 24). On a
    /// tab staff nothing is drawn for it — no fret number, no stem, no beam — since a wrong
    /// pitch is worse than a gap. Set per tab staff (TabResolver); ignored on notation staves,
    /// which show the note at its true pitch. LYS5002 still fires (TabRangeValidator).
    /// </summary>
    public bool TabOutOfRange
    {
        get => _rare?.TabOutOfRange ?? false;
        init { if (value != TabOutOfRange) _rare = (_rare ?? NoteItemRare.Empty) with { TabOutOfRange = value }; }
    }

    /// <summary>
    /// The fret of a natural harmonic, <c>e,4@harmonic(12)</c> — one of
    /// <see cref="Music.Harmonics.Frets"/> — or 0 for a note that is none (owner-approved
    /// 2026-11-13, grammar evaluation 3). The note's own pitch (<see cref="Midi"/>, its staff
    /// position, its accidental) is what the harmonic SOUNDS, the written open string raised by
    /// <see cref="Music.Harmonics.NaturalInterval"/>, and its head is
    /// <see cref="NoteheadStyle.HarmonicMixed"/>; a tab staff's own copy is put back on the
    /// open string at this fret (<c>TabResolver.ResolveTabStrings</c>) and draws the number in
    /// angle brackets.
    /// </summary>
    /// <remarks>LILYPOND-REF: ly/music-functions-init.ly harmonicByFret — the pitch moved by
    /// calc-harmonic-pitch, the head's style set to harmonic-mixed, TabNoteHead.stencil
    /// overridden to print the fret.</remarks>
    public int HarmonicFret
    {
        get => _rare?.HarmonicFret ?? 0;
        init { if (value != HarmonicFret) _rare = (_rare ?? NoteItemRare.Empty) with { HarmonicFret = value }; }
    }

    /// <summary>A natural harmonic (<see cref="HarmonicFret"/>) whose written note is no open
    /// string of its part's tuning: drawn and sounded all the same, and said
    /// (<c>Semantics.HarmonicOpenStringValidator</c>, LYS4073), which reads this off the collect
    /// — where the note's pitch is known.</summary>
    public bool HarmonicOffString
    {
        get => _rare?.HarmonicOffString ?? false;
        init { if (value != HarmonicOffString) _rare = (_rare ?? NoteItemRare.Empty) with { HarmonicOffString = value }; }
    }

    /// <summary>
    /// The slash note <c>/4</c>: a slash head with no pitch (MeasureCollector.CreateSlashNoteItem
    /// gives it Midi 0). On a tab staff it is <see cref="TabOutOfRange"/> — no string, no fret
    /// number — but, unlike a note too low to fret, it is rhythm: it keeps its stem and its
    /// beam (owner's decision 2026-10-01; the beam used to run over slashes that drew no stem),
    /// and it draws no LYS5002.
    /// </summary>
    public bool IsPitchlessSlash => Notehead == NoteheadStyle.Slash && Midi == 0;

    /// <summary>A tab staff draws nothing at all for this note: it is off the fretboard and
    /// is no slash note (<see cref="IsPitchlessSlash"/> keeps its stem and beam).</summary>
    public bool TabHidden => TabOutOfRange && !IsPitchlessSlash;

    /// <summary>Stem direction: beam-resolved if beamed, else asked for, else by staff position.</summary>
    public bool StemUp => StemUpOverride ?? ForcedStemUp ?? StaffPosition < 0;

    /// <summary>This note with a laissez-vibrer and/or a repeat tie added — the half-ties a tie
    /// carried over a repeat draws (<c>Collector.SectionTieCarry</c>), exactly as if
    /// <c>@laissezVibrer</c> / <c>@repeatTie</c> were written on it.</summary>
    internal NoteItem WithHalfTies(bool laissezVibrer, bool repeatTie)
    {
        var copy = this with { };
        var rare = copy._rare ?? NoteItemRare.Empty;
        copy._rare = rare with
        {
            HasLaissezVibrer = rare.HasLaissezVibrer || laissezVibrer,
            HasRepeatTie = rare.HasRepeatTie || repeatTie,
        };
        return copy;
    }

    /// <summary>Whether this note has a tremolo marking.</summary>
    public bool HasTremolo => TremoloBeams > 0;

    /// <summary>Initializes a new <see cref="NoteItem"/>.</summary>
    public NoteItem(int staffPosition, Fraction baseDuration, int dots, string? accidental, int sourcePosition, int tremoloBeams = 0, bool hasTieStart = false, bool hasSlurStart = false, bool hasSlurEnd = false, bool hasBeamStart = false, bool hasBeamEnd = false, bool hasGlissando = false, int featherDirection = 0, bool isCourtesy = false, bool isCue = false, string? editorialAccidental = null, int? fingering = null, bool hasLaissezVibrer = false, bool hasRepeatTie = false)
    {
        StaffPosition = staffPosition;
        BaseDuration = baseDuration;
        Dots = dots;
        Accidental = accidental;
        HasTieStart = hasTieStart;
        HasSlurStart = hasSlurStart;
        HasSlurEnd = hasSlurEnd;
        HasBeamStart = hasBeamStart;
        HasBeamEnd = hasBeamEnd;
        SourcePosition = sourcePosition;

        // The nine rarely-written parameters share one box, and the box is built ONLY when at
        // least one of them is non-default — see NoteItemRare. Clamping happens here, as it
        // always did, so the stored value is the clamped one and the getters stay bare.
        // ⚠️ NO UPPER BOUND: LilyPond's flag-count is plain arithmetic
        // (lily/stem-engraver.cc:63-104), so `a8:64` has three slashes. The cap at 3 that
        // stood here dropped one (ledger beam.tremolo.down-three.slash-count, session 574).
        int tremolo = Math.Max(tremoloBeams, 0);
        int feather = Math.Clamp(featherDirection, -1, 1);
        if (tremolo != 0 || feather != 0 || hasGlissando || isCourtesy || isCue
            || editorialAccidental != null || fingering != null
            || hasLaissezVibrer || hasRepeatTie)
        {
            _rare = new NoteItemRare
            {
                TremoloBeams = tremolo,
                FeatherDirection = feather,
                HasGlissando = hasGlissando,
                IsCourtesy = isCourtesy,
                IsCue = isCue,
                EditorialAccidental = editorialAccidental,
                Fingering = fingering,
                HasLaissezVibrer = hasLaissezVibrer,
                HasRepeatTie = hasRepeatTie,
            };
        }
    }
}

/// <summary>
/// A rest.
/// </summary>
public sealed record RestItem : MusicItem
{
    /// <summary>The written rest value before dots and tuplet scaling, as a fraction of a whole note.</summary>
    public Fraction BaseDuration { get; }
    /// <summary>The number of augmentation dots on the rest.</summary>
    public int Dots { get; }

    /// <summary>Tuplet time scale; see <see cref="NoteItem.TimeScale"/>.</summary>
    public Fraction TimeScale { get; init; } = new Fraction(1, 1);

    /// <summary>
    /// Written inside a <c>cue { }</c> region, as <see cref="NoteItem.IsCue"/> says of a note:
    /// the rest is drawn and boxed in the cue font (<c>GrobFontSize.StepOf</c>, the cue's
    /// context-wide <c>fontSize</c> reaching every grob the region prints). Until session 1034
    /// a rest carried no flag and a cue's rests came out full size (OMR request 2026-10-30 #12).
    /// LILYPOND-REF: ly/engraver-init.ly CueVoice — <c>fontSize = #-4</c> is a context property.
    /// </summary>
    public bool IsCue { get; init; }

    /// <summary>
    /// An invisible time-filler (LilyPond <c>s</c> skip), used by chord rows to give
    /// the layout timing columns without drawing anything. Never rendered, and never
    /// collapses into a multi-measure rest.
    /// </summary>
    public bool IsSpacer { get; init; }

    /// <summary>
    /// An afterGrace's notes, hanging left of this SPACER's column (<see cref="NoteItem.LeadingGrace"/>):
    /// <c>c2 afterGrace { d16 }</c> is LilyPond's <c>&lt;&lt; c2 { s4. \grace d16 } &gt;&gt;</c> in one voice
    /// — the main note sounds 3/4 of its length in the item list, and a spacer of the last
    /// quarter carries the grace run, so the run stands at 3/4 of the note, before the next
    /// column or the bar line (ly/music-functions-init.ly afterGrace, afterGraceFraction 3/4).
    /// </summary>
    public ImmutableArray<GraceColumnInfo> LeadingGrace { get; init; } = ImmutableArray<GraceColumnInfo>.Empty;

    /// <summary>
    /// The collector's padding in front of a <c>voice { } { }</c> span's later voice where the
    /// span opens mid-bar — not written music. Its length is where the span, and so the
    /// \voiceOne forcing of the first voice, begins in that bar (<see cref="VoiceDefaults.SpanStartIn"/>);
    /// a spacer the writer put first in a block (<c>{ s4 c }</c>) is music, and LilyPond forces
    /// the first voice from the span's own start regardless.
    /// </summary>
    public bool IsSpanLead { get; init; }

    /// <summary>
    /// A spacer the collector wrote for an iteration a percent sign stands for
    /// (<c>MeasureCollector.MusicWalk</c>, <c>WriteRepetitionAsSpacers</c>) — the one event
    /// LilyPond's iterator hands the context in place of the body's music. Nothing a reader
    /// wrote stands here: a tie reaching it reaches no note (<c>TieTargetScanner</c>,
    /// LYS4007), where a spacer the writer put down (<c>s4</c>) is padding and stays quiet.
    /// LILYPOND-REF: lily/percent-repeat-iterator.cc:75-111 Percent_repeat_iterator::next_element
    /// </summary>
    public bool IsRepetitionSpacer { get; init; }

    /// <summary>Whether this rest opens a manual beam group.</summary>
    /// <remarks>
    /// ⚠️ A REST IS A LEGAL BEAM BOUND, the same way it is a legal slur bound
    /// (<see cref="HasSlurStart"/>). LilyPond gives EVERY NoteColumn a stem, a rest's
    /// included, and beams that stem like any other — MEASURED 2026-09-07
    /// (scratch/p345/beamrest.ly): <c>r8[ c' c' c']</c> comes back with the Beam's
    /// <c>stems</c> = (STEMLESS note note note), and the beam reaches the rest.
    /// LILYPOND-REF: lily/beaming-pattern.cc:33-35 <c>Beam_rhythmic_element</c> — "Sometimes
    ///   (for example, if the stem belongs to a rest and stemlets aren't used) the stem will
    ///   be invisible."
    /// </remarks>
    public bool HasBeamStart { get; init; }

    /// <summary>Whether this rest closes a manual beam group. See <see cref="HasBeamStart"/>.</summary>
    public bool HasBeamEnd { get; init; }

    /// <summary>
    /// True iff this rest was written as an explicit multi-measure rest (LilyPond's
    /// capital <c>R</c>), which is centred between the bar lines as a Multi_measure_rest.
    /// A plain lowercase <c>r</c> that happens to fill the measure is an ordinary Rest:
    /// it sits at its rhythmic moment (beat 1) and is never collapsed/centred.
    /// LILYPOND-REF: scm/define-grobs.scm Rest vs MultiMeasureRest.
    /// </summary>
    public bool IsMultiMeasure { get; init; }

    /// <summary>
    /// True iff this item IS a written rest event, rather than one of the 2nd..Nth
    /// measures an <c>R&lt;dur&gt;*N</c> expands into. In LilyPond a multi-measure rest is ONE
    /// spanner per written event: <c>\compressMMRests</c> compresses an N-measure event,
    /// it does not fuse separately written rests. So <c>R1 | R1 | R1</c> engraves THREE
    /// one-bar rests (no count printed) while <c>R1*3</c> engraves one three-bar rest —
    /// measured on 2.26.0, audit/lpreg/pcmsh-r1.log (bars=1,1,1 with no MMNUM vs
    /// bars=3 with MMNUM "3"). <c>MultiMeasureRestEngraver.OpensNewRun</c> reads this so a
    /// run never swallows the next written event.
    /// Default true: every other way a rest is built (a plain <c>r</c>/<c>R</c>, a spacer, a
    /// combined part's rest) IS its own written event, so only the expansion loop in
    /// <c>MeasureCollector.MusicWalk</c> clears it.
    /// <para>
    /// ⚠️ NOT a literal port, and LilyPond has no field like it — the fact it carries is
    /// LilyPond's, but the need for a field is ours. There, the <c>*N</c> factor rides ONE
    /// event all the way to the engraver, so "which bar did the writer start a rest on" is
    /// never lost and never has to be recorded. Lily# expands the event into N identical
    /// per-bar items during collection, which discards exactly that, so the fact has to be
    /// carried on the items instead. Derived from LilyPond, so it is cited as such rather
    /// than as <c>LILYSHARP-OWN</c> (HANDOFF §7.6 ⒝).
    /// </para>
    /// <para>
    /// ⚠️ The default is silent: a future site that builds a rest standing for the 2nd..Nth
    /// bar of an event would get <c>true</c> and be wrong. Only the expansion loop makes such
    /// items today, which is what makes the default safe — not the type.
    /// </para>
    /// LILYPOND-REF: lily/parser.yy:3117-3120 MULTI_MEASURE_REST — the <c>*N</c> factor rides
    /// ONE event; LILYPOND-REF: lily/multi-measure-rest-engraver.cc process_music — one
    /// Multi_measure_rest spanner per event.
    /// </summary>
    public bool OpensWrittenRun { get; init; } = true;

    /// <summary>
    /// The PURE estimate of how far a beam will push this rest, in staff positions from
    /// its default origin (up-positive), 0 when the rest is under no beam. Baked by
    /// <c>MeasureCollector.ResolveBeamStemDirections</c> for every rest a manual beam
    /// runs over, so the horizontal spacing sees the rest roughly where the beam will
    /// put it — BEFORE any beam is quanted, exactly LilyPond's split: spacing reads the
    /// estimate, the print reads the real collision shift.
    /// LILYPOND-REF: lily/beam.cc:1421-1494 Beam::pure_rest_collision_callback —
    /// the closest beam is guessed four staff positions past the neighbouring heads'
    /// average, never crossing the staff centre by more than two.
    /// </summary>
    public double PureBeamShift { get => _pureBeamShift; init => _pureBeamShift = value; }
    private double _pureBeamShift;

    /// <summary>The bake's door for a rest a manual beam runs over; see
    /// <see cref="NoteItem.StampBeam"/> for why it writes in place and why the clear
    /// below has to run first.</summary>
    internal void StampPureBeamShift(double shift) => _pureBeamShift = shift;

    /// <inheritdoc cref="NoteItem.ClearBeamStamp"/>
    internal void ClearBeamStamp() => _pureBeamShift = 0.0;

    /// <summary>
    /// The voice direction forced on this rest by a <c>voice { } { }</c> span
    /// (+1 up / −1 down), 0 outside any span. Baked by
    /// <c>MeasureCollector.BakeVoicedRestDirections</c> from the same
    /// <c>VoiceDefaults.GetDefaultStemUpAt</c> reading every other consumer spends,
    /// so the horizontal spacing can price the rest at its PURE voiced position —
    /// LilyPond's Rest carries <c>direction</c> from the voice-props layer and its
    /// separation box reads the pure Y that direction produces.
    /// LILYPOND-REF: scm/music-functions.scm:666-674 make-voice-props-set —
    /// direction on direction-polyphonic-grobs (Rest is in the list);
    /// LILYPOND-REF: lily/separation-item.cc:163 boxes — pure_y_extent.
    /// </summary>
    public int VoiceDirection { get; init; }

    /// <summary>
    /// Where a PITCHED rest (<c>a4@rest</c>) was told to sit, in staff positions about
    /// the middle line — the position a notehead of that pitch would take. Null for an
    /// ordinary <c>r</c>, which takes its position from its voice and the collisions.
    /// </summary>
    /// <remarks>
    /// This is LilyPond's <c>staff-position</c> PROPERTY, and its being a number is what
    /// LilyPond itself tests: <c>Rest_engraver</c> sets it from the event's pitch, and
    /// two readers branch on it. <c>staff_position_internal</c> takes it verbatim (no
    /// voiced position, no aligning to a line — "trust the client on good positioning";
    /// a semibreve still hangs a line above it), and <c>Rest_collision</c> computes no
    /// translation for it and does not count it toward "too many colliding rests".
    /// Writing the pitch is therefore how a writer overrules the collision, which is
    /// exactly what LilyPond's own rest-avoid-note.ly does with its two pitched rests.
    /// LILYPOND-REF: lily/rest-engraver.cc:62-80 process_music — staff-position from
    /// the event's pitch plus middleCPosition;
    /// LILYPOND-REF: lily/rest.cc:53-74 staff_position_internal — position_override;
    /// LILYPOND-REF: lily/rest-collision.cc:228-233 calc_positioning_done — pre-positioned
    /// rests are skipped.
    /// </remarks>
    public int? StaffPosition { get; init; }

    /// <summary>
    /// True when a slur OPENS on this rest (LilyPond <c>r16(</c>). A rest is a
    /// legal slur bound: LilyPond's rests live inside NoteColumn grobs, so the
    /// Slur_engraver binds to them like any column ("slur-rest-direction.ly").
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/slur-scoring.cc:587-619 get_base_attachments —
    /// a rest bound is NOT a note-column bound to the scorer (extremes_ carries
    /// no note_column_): the fallback loop reads the first/last ENCOMPASSED
    /// column's Y extent — the rest's own ink — plus dir·0.5·staff-space.
    /// MEASURED with debug-slur-scoring (the all-rest 16th slur's winner is
    /// idx=0 TOTAL=0.00 at ink-bottom 2.05 + 0.5 = 2.55); an earlier remark here
    /// claimed the note-column branch (:543-573), which that measurement
    /// refuted.</remarks>
    public bool HasSlurStart { get; init; }

    /// <summary>True when a slur CLOSES on this rest (LilyPond <c>r)</c>).
    /// See <see cref="HasSlurStart"/>.</summary>
    public bool HasSlurEnd { get; init; }

    /// <summary>
    /// LilyPond's <c>slash-count</c> when this spacer is the column a BEAT SLASH stands in —
    /// the RepeatSlash (N ≥ 1) or DoubleRepeatSlash (0, mixed durations) grob that each
    /// repetition of a percent repeat with a body shorter than a bar engraves in place
    /// of the body — and null for every other spacer.
    /// </summary>
    /// <remarks>
    /// A skip engraves NO grob and its column is unused; this spacer's column is USED and
    /// holds a rhythmic grob with no note head, and the spacing must read it as LilyPond
    /// does: a NoteSpacing wish whose <c>left_head_end</c> is 0 (the ideal is the duration
    /// space LESS the increment) and a separation box of the slash group's ink (the rod to
    /// the next column and to the bar line). Until session 367 the column was priced as a
    /// wishless skip and audit/lpreg/slashprobe.lys read +1.1 ss too wide a bar.
    /// The moment and the picture stay on <c>PercentRepeatItem</c> (BeatTiming, SlashCount);
    /// both are written in the same collector step, so this flag and that item name the
    /// same column by construction.
    /// LILYPOND-REF: lily/slash-repeat-engraver.cc:56-66 Slash_repeat_engraver::process_music
    ///   — the item is made from the RepeatSlashEvent;
    /// LILYPOND-REF: scm/define-grobs.scm:2909-2918 RepeatSlash — rhythmic-grob-interface;
    /// LILYPOND-REF: lily/note-spacing-engraver.cc:87-91 Note_spacing_engraver::acknowledge_rhythmic_grob
    ///   — the wish is filed for every rhythmic grob, note column or not.
    /// </remarks>
    public int? RepeatSlashCount { get; init; }

    /// <summary>True iff this spacer is the column a beat slash stands in — see
    /// <see cref="RepeatSlashCount"/>.</summary>
    public bool IsRepeatSlash => RepeatSlashCount is not null;

    /// <summary>The sounding duration with dots and tuplet <see cref="TimeScale"/> applied, as a fraction of a whole note.</summary>
    protected override Fraction SoundingDuration =>
        (Dots > 0 ? BaseDuration.Dotted(Dots) : BaseDuration) * TimeScale;

    /// <summary>Initializes a new <see cref="RestItem"/>.</summary>
    public RestItem(Fraction baseDuration, int dots, int sourcePosition)
    {
        BaseDuration = baseDuration;
        Dots = dots;
        SourcePosition = sourcePosition;
    }
}

/// <summary>
/// Information about a single note within a chord.
/// </summary>
public readonly record struct ChordNoteInfo(
    int StaffPosition,
    string? Accidental,
    // Whether this accidental is a courtesy (cautionary) accidental shown in parentheses.
    bool IsCourtesy = false,
    // Optional per-pitch finger number attached via @finger.N inside a chord.
    // LILYPOND-REF: lily/fingering-engraver.cc — FingeringColumn stacking.
    int? Fingering = null,
    // Explicit tab string number (1 = highest) via \N inside a chord, or null for auto.
    int? StringNumber = null,
    // Per-note notehead style (drum chords mix heads: bd default,
    // hh cross); Default falls back to the chord-level style.
    NoteheadStyle Notehead = NoteheadStyle.Default,
    // A member struck with the chord and let go (`<c e g@struck>`, Music.StruckNotes): the small
    // black head on the chord's stem, with no dot of its own.
    bool IsStruck = false,
    // Absolute sounding MIDI number (clef-independent), for tab frets.
    int Midi = 0,
    // Source offset of THIS member's pitch token (so the interactive preview can
    // highlight/select one chord note at a time and jump the caret to its exact
    // pitch, not the chord's '<'). -1 = fall back to the chord's SourcePosition.
    int SourcePosition = -1,
    // This member's accidental ink-left X in staff spaces from the NOTE COLUMN's
    // reference point, once the whole staff column's accidentals have been packed
    // together — null where this chord stands alone on its column and the per-item
    // solve is the same answer. Same frame and same reason as NoteItem.AccidentalX.
    double? AccidentalX = null,
    // Laissez-vibrer half-tie on THIS member. A chord-level @laissezVibrer marks
    // every member; a member-level one marks just its own head.
    // LILYPOND-REF: lily/laissez-vibrer-engraver.cc:66-108 acknowledge_note_head —
    // "use the heard event_ for all note heads, or an individual event for just
    // a single note head (attached as an articulation inside a chord)".
    bool HasLaissezVibrer = false,
    // Forced curve side from ^/_ on the l.v. event (acknowledge_note_head copies
    // the event's direction onto the tie, :99-103); null = automatic.
    bool? LaissezVibrerUp = null,
    // Repeat-tie half-tie on THIS member — the same fan as the l.v. above:
    // Repeat_tie_engraver IS a Laissez_vibrer_engraver (it only swaps the event
    // class and the grob names), so a chord-level @repeatTie half-ties every
    // member and a member-level one just its own head.
    // LILYPOND-REF: lily/repeat-tie-engraver.cc:27-33 Repeat_tie_engraver —
    // class Repeat_tie_engraver final : public Laissez_vibrer_engraver.
    bool HasRepeatTie = false,
    // Forced curve side from ^/_ on the repeat-tie event; null = automatic.
    bool? RepeatTieUp = null,
    // Source offset of the '@' that wrote THIS member's @laissezVibrer, or -1 when the
    // chord-level annotation marked it (then the tie cites
    // MusicItem.LaissezVibrerSourcePosition) or nothing did. The half-tie names the
    // characters that wrote it, the rule the reader set for ties and slurs; the member's
    // own SourcePosition above is its PITCH token and would light the head instead.
    int LaissezVibrerSourcePosition = -1,
    // Source offset of the '@' that wrote THIS member's @repeatTie; see above.
    int RepeatTieSourcePosition = -1,
    // The accidental a tie swallowed on THIS member — drawn and spaced only when the chord
    // starts a system (Accidental is null meanwhile). See NoteItem.LineStartAccidental.
    string? LineStartAccidental = null,
    // THIS member's head stands in parentheses (a member's @parenthesize, or the chord's for
    // every member) — see NoteItem.Parenthesized.
    bool Parenthesized = false,
    // The displayed pitch the accidental was decided for, packed (WrittenPitch) — 0 where
    // none was (a drum member). See NoteItem.WrittenPitch.
    int WrittenPitch = 0,
    // A '~' is written on THIS member inside the brackets (<c f d~>), so the chord's tie is
    // this note's and not the others'. See ChordItem.Ties.
    bool TiedAlone = false,
    // THIS member is a dead (muted) note — its own @dead inside the brackets, or the
    // chord's for every member: a cross head on the staff (Notehead says that) and the
    // cross in place of the fret number on a tab. See NoteItem.IsDead.
    bool IsDead = false,
    // THIS member is held by a tie from the item before (TabResolver.ResolveVoiceTabTies):
    // a tab hides its fret number, as it hides a single tied note's (NoteItem.IsTieTarget).
    bool IsTieTarget = false
);

/// <summary>
/// The displayed pitch an accidental is decided for — diatonic step, octave and alteration —
/// packed into one int that a note or chord member carries, so a per-STAFF pass can read the
/// accidentals of all the staff's voices together (<see cref="Collector.StaffAccidentals"/>).
/// 0 means "none recorded".
/// </summary>
public static class WrittenPitch
{
    /// <summary>Packs a step (0–6), an alteration in semitones (−2…2), an octave, and the
    /// quarter tone written on top of the alteration (<c>cih</c> +1, <c>ceh</c> −1).</summary>
    /// <remarks>The alteration is held in QUARTER tones, as the voice's accidental memory holds
    /// it (MeasureCollector.GetDisplayAccidental) and as LilyPond's is a Rational. Until
    /// 2026-11-14 a quarter-tone head recorded 0 ("none"), so the staff's pass
    /// (<see cref="Collector.StaffAccidentals"/>) neither read it nor remembered it: a second
    /// voice's <c>c'</c> after the first voice's <c>cih'</c> printed no natural.</remarks>
    public static int Pack(int step, int alter, int octave, int quarter = 0)
        => 1 + step + 7 * (octave + 50) + 1000 * (2 * alter + quarter + 8);

    /// <summary>The (step, octave) part — equal for two heads of the same note name in the
    /// same octave, whatever their alterations.</summary>
    public static int StepOctave(int packed) => packed % 1000;

    /// <summary>The diatonic step (0–6) of a packed pitch.</summary>
    public static int Step(int packed) => (packed % 1000 - 1) % 7;

    /// <summary>The octave of a packed pitch.</summary>
    public static int Octave(int packed) => (packed % 1000 - 1) / 7 - 50;

    /// <summary>The alteration of a packed pitch, in QUARTER tones: a sharp is 2,
    /// <c>cih</c> 1.</summary>
    public static int Quarters(int packed) => packed / 1000 - 8;
}

/// <summary>
/// The line-start face of an item whose tied accidental waits for a line break
/// (<see cref="NoteItem.LineStartAccidental"/>): the same item with that accidental put back.
/// </summary>
/// <remarks>
/// The model is one score for every system, so the reminder is not a separate item; the
/// readers that know they stand on a system's first note column — the line-start spring
/// (LineStartColumn.FirstNoteBoxes, which the break DP and the laid-out system share) and
/// the renderer's first column — ask for this view, and nobody else sees the glyph.
/// </remarks>
public static class TiedAccidentals
{
    /// <summary>The item as a system's first note column draws it, or the item itself when it
    /// holds no reminder.</summary>
    public static MusicItem LineStartView(MusicItem item)
    {
        switch (item)
        {
            case NoteItem { LineStartAccidental: { } acc } n:
                return n with { Accidental = acc, LineStartAccidental = null };
            case ChordItem c:
            {
                var notes = c.Notes;
                ChordNoteInfo[]? copy = null;
                for (int i = 0; i < notes.Length; i++)
                    if (notes[i].LineStartAccidental is { } acc)
                        (copy ??= notes.ToArray())[i] = notes[i] with { Accidental = acc, LineStartAccidental = null };
                return copy == null ? c : c with { Notes = ImmutableArray.Create(copy) };
            }
            default:
                return item;
        }
    }
}

/// <summary>
/// A chord (multiple notes played simultaneously).
/// </summary>
public sealed record ChordItem : MusicItem
{
    /// <summary>The notes making up this chord.</summary>
    public ImmutableArray<ChordNoteInfo> Notes { get; init; }

    /// <summary>The whole chord stands in ONE pair of parentheses (<c>&lt;c e g&gt;4@parenthesize</c>,
    /// LilyPond's <c>\parenthesize &lt;c e g&gt;</c>, which gives the chord's heads one
    /// parenthesis-id); a member's own pair is <see cref="ChordNoteInfo.Parenthesized"/>.</summary>
    /// <remarks>LILYPOND-REF: ly/music-functions-init.ly:1575-1586 unique-parenthesis-id — parenthesize: an event-chord
    /// takes (tweak 'parenthesis-id (gensym …)).</remarks>
    public bool Parenthesized { get; init; }

    /// <summary>
    /// Whether this chord's accidentals were packed with the rest of its staff column
    /// (<see cref="Collector.StaffAccidentalColumns"/>), i.e. whether any member carries a
    /// <see cref="ChordNoteInfo.AccidentalX"/>.
    /// </summary>
    /// <remarks>
    /// ⚠️ A HAND-WRITTEN LOOP, ON PURPOSE. Five layout sites ask this per chord, and spacing
    /// asks it once per item per column on every break attempt; the obvious
    /// <c>Notes.Any(n =&gt; n.AccidentalX.HasValue)</c> boxes ImmutableArray's struct
    /// enumerator on each of those calls. Measured on the corpus's polyphonic books, that is
    /// the only allocation this predicate needs to not make.
    /// </remarks>
    public bool HasPackedAccidentals
    {
        get
        {
            var notes = Notes;
            for (int i = 0; i < notes.Length; i++)
                if (notes[i].AccidentalX.HasValue)
                    return true;
            return false;
        }
    }
    /// <summary>The written chord value before dots and tuplet scaling, as a fraction of a whole note.</summary>
    public Fraction BaseDuration { get; }
    /// <summary>The number of augmentation dots on the chord.</summary>
    public int Dots { get; }
    /// <summary>Two-note tremolo between-beams count (see NoteItem).</summary>
    public int TremoloPairBeams { get; init; }
    /// <summary>Gapped tremolo-pair beam count (see <see cref="NoteItem.TremoloGapCount"/>).</summary>
    public int TremoloGapCount { get; init; }
    /// <summary>Notehead style applied to ALL heads of this chord.</summary>
    public NoteheadStyle Notehead { get; init; }
    /// <summary>Whether this chord starts glissandi to the next note/chord — one line
    /// per member head, paired in written order (see <see cref="GlissandoItem"/>).</summary>
    /// <remarks>LILYPOND-REF: scm/scheme-engravers.scm:2519-2579 Glissando_engraver —
    ///   the start column contributes every note head as a left bound.</remarks>
    public bool HasGlissando { get; init; }
    /// <summary>Number of tremolo beams (0 = no tremolo, 1-3 = tremolo).</summary>
    public int TremoloBeams { get; }
    /// <summary>Whether this chord starts a manual beam group (init so the
    /// tremolo-pair path can join the pair, like NoteItem's).</summary>
    public bool HasBeamStart { get; init; }
    /// <summary>Whether this chord ends a manual beam group.</summary>
    public bool HasBeamEnd { get; init; }
    /// <summary>Identity of the beam this chord's stem belongs to; see
    /// <see cref="NoteItem.BeamId"/>.</summary>
    public int? BeamId { get => _beamId; init => _beamId = value; }
    private int? _beamId;
    /// <summary>The PURE tip of this chord's beamed stem, in staff positions (+up); see
    /// <see cref="NoteItem.PureBeamedStemTip"/>.</summary>
    public double? PureBeamedStemTip { get => _pureBeamedStemTip; init => _pureBeamedStemTip = value; }
    private double? _pureBeamedStemTip;
    /// <summary>Whether this chord belongs to a beam group (set by BeamDetector; true for a
    /// mid-beam chord too). See <see cref="NoteItem.IsBeamed"/>.</summary>
    public bool IsBeamed => BeamId is not null;
    /// <summary>Whether this chord has an arpeggio marking.</summary>
    public bool HasArpeggio { get; }
    /// <summary>
    /// Whether that marking is a BRACKET rather than a wiggle — <c>@arpeggio(bracket)</c>,
    /// LilyPond's <c>\nonArpeggiato</c>: the chord is NOT to be rolled.
    /// </summary>
    /// <remarks>
    /// ⚠️ SEPARATE FROM <see cref="HasArpeggio"/> BECAUSE THEY ARE DIFFERENT GROBS AND THE
    /// SPACING HAS TO TELL THEM APART. LilyPond's Arpeggio_engraver makes ONE item per chord
    /// whose type is Arpeggio, ChordBracket or ChordSlur
    /// (lily/arpeggio-engraver.cc:132-148 process_music), and their widths differ: a wiggle is
    /// the <c>scripts.arpeggio</c> glyph's 0.800000, a bracket is line-thickness plus
    /// protrusion, 0.500000. Both are reserved for — :124-129 <c>acknowledge_note_column</c>
    /// adds whichever one was made to the note column as a conditional item, blind to type.
    /// <para>
    /// Until 2026-08-03 nothing carried this to the spacing: <c>ItemSkylineFactory.AddArpeggio</c>
    /// gated on <see cref="HasArpeggio"/>, which <c>HasArpeggioArticulation</c> sets only for a
    /// plain <c>@arpeggio</c>, so a bracketed chord reserved NOTHING and a compressed column
    /// came closer than the bracket's own ink — measured as audit/lp-geometry
    /// <c>chordbracket.x.previous-head-to-bracket.compressed</c>, 0.300000 of column pitch.
    /// </para>
    /// </remarks>
    public bool HasArpeggioBracket { get; init; }
    /// <summary>Whether this chord is a cue chord (drawn at reduced size).</summary>
    /// <remarks>LILYPOND-REF: ly/engraver-init.ly CueVoice context — fontSize = #-4, magstep(-4) ≈ 0.66</remarks>
    public bool IsCue { get; }


    /// <summary>Tuplet time scale; see <see cref="NoteItem.TimeScale"/>.</summary>
    public Fraction TimeScale { get; init; } = new Fraction(1, 1);

    /// <summary>The sounding duration with dots and tuplet <see cref="TimeScale"/> applied, as a fraction of a whole note.</summary>
    protected override Fraction SoundingDuration =>
        (Dots > 0 ? BaseDuration.Dotted(Dots) : BaseDuration) * TimeScale;

    /// <summary>Beam-resolved stem direction; see <see cref="NoteItem.StemUpOverride"/>.</summary>
    public bool? StemUpOverride { get => _stemUpOverride; init => _stemUpOverride = value; }
    private bool? _stemUpOverride;

    /// <inheritdoc cref="NoteItem.StampBeam"/>
    internal void StampBeam(bool stemUp, int beamId, double? pureTip)
    {
        _stemUpOverride = stemUp;
        _beamId = beamId;
        if (pureTip is not null)
            _pureBeamedStemTip = pureTip;
    }

    /// <inheritdoc cref="NoteItem.ClearBeamStamp"/>
    internal void ClearBeamStamp()
    {
        _stemUpOverride = null;
        _beamId = null;
        _pureBeamedStemTip = null;
    }

    /// <summary>A stem direction the writer asked for; see <see cref="NoteItem.ForcedStemUp"/>.</summary>
    public bool? ForcedStemUp { get; init; }

    /// <summary>The writer's <c>@shiftOff</c>; see <see cref="NoteItem.ShiftOff"/>.</summary>
    public bool ShiftOff { get; init; }

    /// <summary>The voice props' stem direction; see <see cref="NoteItem.VoiceStemUp"/>.</summary>
    public bool? VoiceStemUp { get; init; }

    /// <summary>Leading grace notes hanging left of this chord's column; see
    /// <see cref="NoteItem.LeadingGrace"/>.</summary>
    public ImmutableArray<GraceColumnInfo> LeadingGrace { get; init; } = ImmutableArray<GraceColumnInfo>.Empty;

    /// <summary>Stem direction: beam-resolved if beamed, else down unless the
    /// midpoint of the EXTREME heads lies below the middle line. LilyPond weighs
    /// the notes farthest from centre (top and bottom of the chord), not the
    /// mean of all heads, so a lopsided chord straddling the middle line takes
    /// its stem from the side with the more distant note.</summary>
    /// <remarks>LILYPOND-REF: lily/stem.cc:800-805 calc_default_direction —
    /// dir = sign(ddistance − udistance) = sign(−(hp[UP] + hp[DOWN])).</remarks>
    public bool StemUp => StemUpOverride ?? ForcedStemUp ?? (Notes.Length > 0
        && Notes.Max(n => n.StaffPosition) + Notes.Min(n => n.StaffPosition) < 0);

    /// <summary>Whether this chord has a tremolo marking.</summary>
    public bool HasTremolo => TremoloBeams > 0;

    /// <summary>
    /// True when the chord is followed by <c>~</c>: every matching pitch in the
    /// next chord/note is tied (LP TieColumn behaviour).
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/tie-column.cc — TieColumn groups chord ties.</remarks>
    public bool HasTieStart { get; }

    /// <summary>Whether this chord's tie reaches this member: all of them under a <c>~</c> on the
    /// chord, only the members that carry their own under <c>&lt;c f d~&gt;</c>.</summary>
    public bool Ties(ChordNoteInfo member)
    {
        if (!HasTieStart)
            return false;
        if (member.TiedAlone)
            return true;
        foreach (var n in Notes)
            if (n.TiedAlone)
                return false;
        return true;
    }

    /// <summary>Whether this chord opens a slur (a <c>(</c> follows it).</summary>
    public bool HasSlurStart { get; }
    /// <summary>Whether this chord closes a slur (a <c>)</c> follows it).</summary>
    public bool HasSlurEnd { get; }

    /// <summary>The staff position of the member a <c>(</c> written INSIDE the brackets
    /// follows — <c>&lt;c e( g&gt;</c> starts its slur on the e's head, not on the chord —
    /// or null when the chord's slur (if any) starts on the whole chord.</summary>
    /// <remarks>LILYPOND-REF: lily/slur-engraver.cc:138-152 acknowledge_note_column — a slur
    /// event written on a chord NOTE binds the slur to that note head, which "overrides the
    /// column bounds"; the scorer then reads the head alone (slur-scoring.cc:216-219, 505-509,
    /// 574-582).</remarks>
    public int? SlurStartHeadPosition { get; init; }

    /// <summary>The staff position of the member a <c>)</c> written inside the brackets
    /// follows, or null. See <see cref="SlurStartHeadPosition"/>.</summary>
    public int? SlurEndHeadPosition { get; init; }

    /// <summary>Initializes a new <see cref="ChordItem"/>.</summary>
    public ChordItem(ImmutableArray<ChordNoteInfo> notes, Fraction baseDuration, int dots, int sourcePosition, int tremoloBeams = 0, bool hasBeamStart = false, bool hasBeamEnd = false, bool hasArpeggio = false, bool isCue = false, bool hasTieStart = false, bool hasSlurStart = false, bool hasSlurEnd = false)
    {
        Notes = notes;
        BaseDuration = baseDuration;
        Dots = dots;
        TremoloBeams = Math.Max(tremoloBeams, 0);   // no cap — see NoteItem's constructor
        HasBeamStart = hasBeamStart;
        HasBeamEnd = hasBeamEnd;
        HasArpeggio = hasArpeggio;
        IsCue = isCue;
        HasTieStart = hasTieStart;
        HasSlurStart = hasSlurStart;
        HasSlurEnd = hasSlurEnd;
        SourcePosition = sourcePosition;
    }
}

/// <summary>
/// A mid-measure clef change. Has zero duration — occupies horizontal space
/// but does not advance the timing position.
/// </summary>
/// <remarks>
/// LILYPOND-REF: lily/clef-engraver.cc — mid-measure clef changes use smaller
/// "_change" glyph variants (e.g., clefs.G_change instead of clefs.G).
/// LILYPOND-REF: lily/clef.cc:29-52 — calc_glyph_name appends "_change" suffix.
/// </remarks>
public sealed record ClefChangeItem : MusicItem
{
    /// <summary>The new clef type after the change.</summary>
    public ClefType NewClef { get; }

    /// <summary>Always <c>Fraction.Zero</c> — the clef change occupies horizontal space but no time.</summary>
    protected override Fraction SoundingDuration => Fraction.Zero;

    /// <summary>
    /// True for the two clefs a <c>cue &lt;clef&gt; { … }</c> region raises — LilyPond's
    /// <c>\cueClef</c> and <c>\cueClefUnset</c>.
    /// </summary>
    /// <remarks>
    /// MEASURED (audit/lp-geometry/probes/cue-span.ly, book D-WITH): a cue clef is the
    /// PLAIN glyph at font-size −4, not the <c>_change</c> variant an ordinary mid-measure
    /// change uses — <c>glyph=clefs.F fontsize=-4</c> going in and <c>glyph=clefs.G
    /// fontsize=-4</c> coming back out. Both are drawn; the region's notes are positioned
    /// in the cue clef, and without the closing one the change leaks into the rest of the
    /// staff (book D-NOUNSET reads the following note 12 staff positions away).
    /// LILYPOND-REF: ly/music-functions-init.ly cueClef / cueClefUnset;
    ///   scm/define-grobs.scm CueClef / CueEndClef.
    /// </remarks>
    public bool IsCue { get; }

    /// <summary>
    /// Whether NO staff holding this voice engraves a clef — a one-line staff (<c>as lines 1</c>,
    /// LilyPond's RhythmicStaff, which removes the Clef_engraver; <see cref="Svg.Layout.SpacingRules.EngravesClef"/>)
    /// — so the change draws nothing and puts nothing in the non-musical column: no glyph, no
    /// width, no break-align gap, no space-alist distance. It still moves the running clef,
    /// which places the notes after it.
    /// </summary>
    /// <remarks>
    /// The clef's counterpart of <see cref="KeySignatureChangeItem.Blanked"/>, set by the same
    /// pass (<c>MeterStencil.Blank</c>). Per VOICE rather than per score: a clef is a staff's
    /// own grob, so a five-line staff beside the one-line staff keeps its change, and a voice
    /// shown on both a one-line and a multi-line staff (the same objects, RenderSpec.ToStaffGroups)
    /// keeps the glyph for the staff that draws it. Until session 913 a one-line staff drew the
    /// small change clef (and its 8) and paid its column, although its line-start clef is not
    /// engraved at all (SpacingRules.EngravesClef).
    /// </remarks>
    public bool Blanked { get; init; }

    /// <summary>Initializes a new <see cref="ClefChangeItem"/>.</summary>
    public ClefChangeItem(ClefType newClef, int sourcePosition, bool isCue = false)
    {
        NewClef = newClef;
        SourcePosition = sourcePosition;
        IsCue = isCue;
    }
}

/// <summary>
/// A breathing sign or caesura standing BETWEEN two notes of a measure — a column of its own
/// that takes horizontal room. Zero duration: it sits at the moment the next note starts,
/// after the note it follows, as a mid-measure clef change does.
/// </summary>
/// <remarks>
/// LILYPOND-REF: scm/define-grobs.scm:697-731 BreathingSign, break-align-symbol breathing-sign —
///   breathing-sign, non-musical #t: a NON-MUSICAL column between the two musical ones, spaced
///   like a mid-measure clef (the note before it by Note_spacing, the note after it by its
///   space-alist's first-note fixed-space 1.0).
/// MEASURED, LilyPond 2.26.0 (Lab sessions/p851/breath): c'4\breathe d'4 puts the comma's ink
/// 1.1915 right of the c's head and the d's head exactly 1.0 right of the comma; Lily# drew
/// the comma 0.55 past the head and reserved nothing, so a caesura ran into the next stem.
/// <para>
/// This item carries the SPACING only. The glyph is still drawn by the note's
/// <see cref="ArticulationItem"/> (its Y and its skyline as before), placed at this column
/// by <c>ArticulationEngraver</c>. A breath on the LAST note of a measure belongs to the bar
/// line's column in LilyPond (before staff-bar) and does not create this item.
/// </para>
/// </remarks>
public sealed record BreathingSignItem : MusicItem
{
    /// <summary>Breath or caesura.</summary>
    public LilySharp.Core.Syntax.ArticulationType Type { get; }

    /// <summary>Always <c>Fraction.Zero</c> — the sign takes room but no time.</summary>
    protected override Fraction SoundingDuration => Fraction.Zero;

    /// <summary>The glyph's ink width — the column's extent (the LILC box LilyPond reads:
    /// the comma 0.5066, the straight caesura 2.0).</summary>
    public double InkWidth => Type == LilySharp.Core.Syntax.ArticulationType.Caesura
        ? Layout.MusicFont.Current.FullSize.Box(MusicGlyph.Caesura).Width
        : Layout.MusicFont.Current.FullSize.Box(MusicGlyph.BreathMarkComma).Width;

    /// <summary>Initializes a new <see cref="BreathingSignItem"/>.</summary>
    public BreathingSignItem(LilySharp.Core.Syntax.ArticulationType type, int sourcePosition)
    {
        Type = type;
        SourcePosition = sourcePosition;
    }
}

/// <summary>
/// A mid-measure key signature change. Has zero duration — occupies horizontal space
/// but does not advance the timing position.
/// </summary>
/// <remarks>
/// LILYPOND-REF: lily/key-engraver.cc — process_music() creates KeySignature grob
/// when keyAlterations changes. Cancellation naturals show notes removed from previous key.
/// </remarks>
public sealed record KeySignatureChangeItem : MusicItem
{
    /// <summary>The new key signature after the change.</summary>
    public KeySignature NewKey { get; }

    /// <summary>The previous key signature (for cancellation naturals).</summary>
    public KeySignature PreviousKey { get; }

    /// <summary>
    /// The clef in effect on this staff at the change's moment — after any clef change of the
    /// same moment. The accidentals' staff positions read it, and so do the naturals' kerning
    /// and the change's width.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/output-lib.scm:1056 key-signature-interface::alteration-positions — positions from the staff's c0-position
    /// Stamped by the collector, the one walk that knows the running clef, so every reader —
    /// the draw, the break-align column, the mid-measure change column, the skyline — prices
    /// and draws one geometry without resolving the clef for itself.
    /// </remarks>
    public ClefType Clef { get; init; } = ClefType.Treble;

    /// <summary>
    /// Whether NO staff of the score this item belongs to engraves a key signature (drum and
    /// tab staves alone), so the change puts nothing in the non-musical column — no width,
    /// no break-align gap, no space-alist distance. It still moves the running key.
    /// </summary>
    /// <remarks>
    /// The key's counterpart of <see cref="TimeSignatureChangeItem.Blanked"/>, set by the same
    /// pass (<c>MeterStencil.Blank</c>) for the same score-level reason: a paper column is the
    /// union of every staff, so one notation staff gives the change its width however many
    /// drum or tab staves stand beside it (<see cref="Svg.Layout.SpacingRules.AnyStaffEngravesKey"/>).
    /// The walks that consult it are the ones the meter's already does
    /// (<see cref="Svg.Layout.SpacingRules.ChangeItemHasInk"/>, the boundary column, the
    /// multi-measure rest's gate). Unlike the meter LilyPond has no grob to blank here — the
    /// Key_engraver is removed (ly/engraver-init.ly:297 DrumStaff, :1214 TabStaff) — but an
    /// absent grob and one with an empty extent are stepped over alike.
    /// </remarks>
    public bool Blanked { get; init; }

    /// <summary>Always <c>Fraction.Zero</c> — the key change occupies horizontal space but no time.</summary>
    protected override Fraction SoundingDuration => Fraction.Zero;

    /// <summary>Initializes a new <see cref="KeySignatureChangeItem"/>.</summary>
    public KeySignatureChangeItem(KeySignature newKey, KeySignature previousKey, int sourcePosition)
    {
        NewKey = newKey;
        PreviousKey = previousKey;
        SourcePosition = sourcePosition;
    }
}

/// <summary>
/// A mid-piece time signature change. Has zero duration — occupies horizontal
/// space and is printed at the change point, but does not advance timing.
/// </summary>
/// <remarks>
/// LILYPOND-REF: lily/time-signature-engraver.cc — a new TimeSignature grob is
/// created when the measureLength/timeSignatureFraction changes.
/// </remarks>
public sealed record TimeSignatureChangeItem : MusicItem
{
    /// <summary>The new time signature after the change.</summary>
    public TimeSignature NewTime { get; }

    /// <summary>
    /// Whether NO staff of the score this item belongs to gives a time signature a stencil,
    /// so the grob stands in the non-musical column with an EMPTY X extent. A blanked change
    /// still re-arms the measure length and still belongs to the non-musical column; what it
    /// no longer does is put ink, width or a space-alist distance into it.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/engraver-init.ly:1214-1220 — the TabStaff block that \remove Key_engraver opens; a bare TabStaff carries
    /// <c>\override TimeSignature.stencil = ##f</c>, so LilyPond BLANKS the grob rather than
    /// removing the Time_signature_engraver. This flag is the port of that <c>##f</c>, and
    /// the two walks that consult it are the port of the two places LilyPond skips an empty
    /// extent: lily/break-alignment-interface.cc:144-156 calc_positioning_done (no offset,
    /// no width) and lily/spacing-interface.cc:217-220 extremal_break_aligned_grob (never the
    /// <c>last_grob</c> whose space-alist prices the following note). See
    /// <see cref="Svg.Layout.SpacingRules.ChangeItemHasInk"/>.
    /// <para>
    /// ⚠️ SCORE-LEVEL, NOT STAFF-LEVEL, and the difference is the whole reason it lives on the
    /// ITEM rather than being asked per staff at the drawing site. A paper column aggregates
    /// every staff, so one notation staff engraving a meter gives the column its width however
    /// many blanked tab staves stand beside it — the question the spacing model asks is
    /// <see cref="Svg.Layout.SpacingRules.AnyStaffEngravesTime"/>, the OR over
    /// <see cref="Svg.Layout.SpacingRules.ContributesToTimeColumnWidth"/>. The DRAWING walk
    /// asks the per-staff one (SharedRenderer.Tab's <c>engravesMeter</c>) because each staff
    /// draws its own; the two are not two spellings of one question.
    /// </para>
    /// <para>
    /// Set once, by <c>MeterStencil.Blank</c> at the end of the collect phase — the staves do
    /// not exist until the voices they are built from do, so no earlier point can answer.
    /// </para>
    /// <para>
    /// …and set at CREATION for a <c>time none</c> change (<see cref="TimeSignature.SenzaMisura"/>),
    /// which is blanked on every staff: LilyPond's <c>\cadenzaOn</c> is a property set
    /// (LILYPOND-REF: ly/property-init.ly cadenzaOn = <c>\set Timing.timing = ##f</c>), not a
    /// TimeSignature grob, so there is no column for it to widen — and the drawing walk already
    /// draws nothing for it (<c>SharedRenderer.Prefix.DrawTimeSignature</c>).
    /// </para>
    /// </remarks>
    public bool Blanked { get; init; }

    /// <summary>Always <c>Fraction.Zero</c> — the time-signature change occupies horizontal space but no time.</summary>
    protected override Fraction SoundingDuration => Fraction.Zero;

    /// <summary>Initializes a new <see cref="TimeSignatureChangeItem"/>.</summary>
    public TimeSignatureChangeItem(TimeSignature newTime, int sourcePosition)
    {
        NewTime = newTime;
        SourcePosition = sourcePosition;
    }
}
