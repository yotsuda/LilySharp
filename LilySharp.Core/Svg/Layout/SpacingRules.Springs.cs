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
using LilySharp.Core.Svg.Model;

namespace LilySharp.Core.Svg.Layout;

internal static partial class SpacingRules
{
    /// <summary>
    /// Creates a spring between two music items.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-basic.cc:108-111 Spacing_spanner::note_spacing
    /// LILYPOND-REF: lily/note-spacing.cc:204-315 stem_dir_correction()
    /// - the duration spring: ideal fraction * get_duration_space(controlling), minimum
    ///   fraction * increment, stretch fraction * max(0.1, len - increment)
    /// - min_distance REPLACED by the skyline distance (set_min_distance) for a note pair
    /// - stem direction optical correction applied to ideal (set_ideal_distance —
    ///   the strengths stay the duration spring's)
    /// </remarks>
    /// <param name="prevItem">The left item.</param>
    /// <param name="nextItem">The right item, or null for the bar line.</param>
    /// <param name="prevDuration">The time between the two columns — <c>delta_t</c>. For a
    /// single voice with no skip between the items this is the left item's own duration.</param>
    /// <param name="noteParams">Note spacing parameters.</param>
    /// <param name="spacing">The score's spacing options — the common shortest duration and
    /// the increment (<see cref="SpacingOptions"/>); null uses LilyPond's defaults.</param>
    /// <param name="shortestPlaying">The shortest duration sounding at the left column —
    /// the left item's own, in a single voice — when it is SHORTER than
    /// <paramref name="prevDuration"/>: a note followed by a skip whose unused column is
    /// gone runs to the next kept column over the skip's time, and LilyPond prices that
    /// leg as <c>fraction = delta_t / shortest_playing</c> of the note's own spring, not as
    /// the duration space of the whole span. Null (or a value equal to the delta) is the
    /// single-column case, fraction 1.
    /// LILYPOND-REF: lily/spacing-basic.cc:147-162 Spacing_spanner::note_spacing —
    ///   <c>Spring (fraction * len, fraction * min)</c> with
    ///   <c>set_inverse_stretch_strength (fraction * max (0.1, len - min))</c>.</param>
    /// <param name="fonts">The score's text metrics — a mid-measure meter change's column
    /// width reads the plan for a compound numerator's <c>+</c>
    /// (<see cref="GetTimeSignatureChangeWidth"/>), and that width is in the skyline the
    /// bar-line pair is priced from.</param>
    public static Spring CreateSpring(Rendering.ScoreTextMetrics fonts,
                                      MusicItem? prevItem, MusicItem? nextItem, Fraction prevDuration,
                                      NoteSpacingParameters? noteParams = null,
                                      SpacingOptions? spacing = null,
                                      Fraction? shortestPlaying = null)
    {
        var np = noteParams ?? NoteSpacingParameters.Default;
        var so = spacing ?? SpacingOptions.Default;

        // The controlling duration and the share of its spring this leg takes.
        // LILYPOND-REF: lily/spacing-basic.cc:151-157 note_spacing — len from the
        //   shortest playing duration, fraction = delta_t / shortest_playing.
        // ⚠️ LONGER than the delta too (session 940): an afterGrace's main note plays on past its
        // own column and its closing spacer's (MusicItem.AfterGracePlaying), and each leg is a
        // fraction of ITS spring — LilyPond takes shortest_playing whatever the delta.
        Fraction controlling = shortestPlaying is { } sp && sp > Fraction.Zero
            ? sp : prevDuration;

        // LilyPond builds a note spring in ONE ORDER, and this is it — the same order the
        // timing-column system (MeasureLayouter.CreateInterColumnSpring) takes, so the two
        // spring systems cannot drift on anything but their inputs:
        //   ⑴ the duration spring Spring (fraction * len, fraction * increment), whose
        //     strengths are fixed HERE — stretch fraction * max (0.1, len − increment),
        //     compress fraction * (len − increment) — and never recomputed by what follows;
        //   ⑵ set_min_distance (skyline distance) — the minimum is REPLACED, not maxed with
        //     the increment, so merge_springs' +0.3 headroom stands on the skyline;
        //   ⑶ set_ideal_distance (ideal + stem correction) — the strengths stay ⑴'s.
        // Until session 572 this builder took max (fraction * increment, skyline) for the
        // minimum and ideal + correction − increment (without the fraction) for the stretch,
        // a second spelling of a spring the column system already built LilyPond's way.
        // LILYPOND-REF: lily/spacing-basic.cc:147-162 Spacing_spanner::note_spacing;
        // LILYPOND-REF: lily/note-spacing.cc:78-83 and :111-113 Note_spacing::get_spacing;
        // LILYPOND-REF: lily/spring.cc:131-153 set_ideal_distance / set_min_distance.
        var spring = CreateTimingSpringMultiVoice(prevDuration, controlling, so, np);

        // Skyline-based collision distance (the wish's minimum). A leg into the bar line
        // (no right item) keeps the increment under it: the caller raises it to the bar
        // pair's skyline with ensure, exactly as MeasureLayouter.CreateLastToBarlineSpring does.
        double skylineDistance = CalculateSkylineDistance(fonts, prevItem, nextItem, staffY: 0);
        spring = nextItem is not null
            ? spring.WithMinDistance(Math.Max(0.0, skylineDistance))
            : spring.EnsureMinDistance(skylineDistance);

        // --- Stem direction optical correction ---
        // LILYPOND-REF: lily/note-spacing.cc:204-315 stem_dir_correction
        // — not across a cue region's edge, where no wish spans the pair (VoicePairCrossesContexts).
        if (prevItem is null || nextItem is null || !VoicePairCrossesContexts(prevItem, nextItem))
            spring = spring.WithIdealDistance(
                spring.IdealDistance + CalculateStemCorrection(prevItem, nextItem, np, so.Increment));

        // A whole-display tremolo pair whose RIGHT half carries accidentals gets the
        // Beam's minimum-length as a spacing rod between its two columns, so the
        // gapped beam keeps printable width past the accidentals. MEASURED: the
        // accidental book's three such pairs space head-origin to head-origin at
        // exactly 6.00 (m2 27.93→33.93, m3 39.88→45.88, b''–cis''' 84.82→90.82);
        // the accidental-free pair keeps its natural 4.86.
        // LILYPOND-REF: lily/beam.cc:429-449 tremolo_springs_and_rods — gated on
        //   the accidentals and on duration_log <= 0, it calls set_spacing_rods;
        //   the distance is the Beam grob's minimum-length 6.0
        //   (scm/define-grobs.scm Beam) via lily/spanner.cc:429-473 set_spacing_rods.
        // A slur from the one to the other rods them minimum-length apart (SlurPairRod).
        return spring.EnsureMinDistance(
            Math.Max(TremoloPairRod(prevItem, nextItem), SlurPairRod(prevItem, nextItem)));
    }

    /// <summary>The Beam grob's minimum-length (scm/define-grobs.scm Beam), the rod a
    /// whole-display tremolo pair with accidentals spans between its two columns.</summary>
    private const double TremoloPairAccidentalRod = 6.0;

    /// <summary>
    /// The tremolo pair's spacing rod between <paramref name="prev"/> and
    /// <paramref name="next"/>: the Beam's minimum-length (6.0) when they are the two
    /// halves of a whole-DISPLAY pair whose right half carries accidentals, else 0.
    /// One house for BOTH spring systems (this file's estimate and the
    /// timing-column layout), so the pair cannot drift.
    /// </summary>
    internal static double TremoloPairRod(MusicItem? prev, MusicItem? next) =>
        IsWholeTremoloPairStart(prev) && IsTremoloPairEndWithAccidentals(next)
            ? TremoloPairAccidentalRod
            : 0.0;

    /// <summary>
    /// The slur's spacing rod between <paramref name="prev"/> and <paramref name="next"/>: the
    /// Slur's minimum-length (1.5) when a slur runs from the one to the other, else 0. One
    /// house for BOTH spring systems, as <see cref="TremoloPairRod"/> is.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:3176-3178 springs-and-rods — Slur's (minimum-length . 1.5)
    ///   and (springs-and-rods . ly:spanner::set-spacing-rods)
    /// LILYPOND-REF: lily/spanner.cc:429-473 set_spacing_rods — a rod of minimum-length between
    ///   the slur's two bound columns (Rod::add_to_cols, lily/rod.cc:33-54: column origin to
    ///   column origin), read raw — no staff_space, unlike the scorer's use of the same number.
    /// MEASURED (2.26.0, Lab sessions/p727/span/inner.ly): `\grace { d''16( e''16) }` stands its
    ///   two grace heads 1.5 apart where the same run without the slur stands them 1.417939.
    /// <para>
    /// ⒝ ADJACENT COLUMNS ONLY: the two items are neighbours in one voice, so a slur from the
    /// one to the other is the one open on the stack — a '(' on <paramref name="prev"/> is the
    /// innermost open slur when <paramref name="next"/>'s ')' pops (SlurDetector's pairing). A
    /// slur over three or more columns spans two springs or more and is not rodded here; over
    /// 998 books (Lab sessions/p727/census.txt) no such slur's ends stand under 1.5. A slur
    /// across a bar line is not rodded either (its ends are not one spring's two items).
    /// </para>
    /// </remarks>
    internal static double SlurPairRod(MusicItem? prev, MusicItem? next) =>
        prev is not null && next is not null
        && Collector.SlurDetector.TryGetSlurFlags(prev, out bool prevStart, out _) && prevStart
        && Collector.SlurDetector.TryGetSlurFlags(next, out _, out bool nextEnd) && nextEnd
            ? SlurScoringProblem.MinimumLengthSpaces
            : 0.0;

    /// <summary>The LEFT half of a whole-DISPLAY two-note tremolo pair (the only beam
    /// whose stems are invisible).</summary>
    private static bool IsWholeTremoloPairStart(MusicItem? item) => item switch
    {
        NoteItem { TremoloPairBeams: > 0, HasBeamStart: true } n =>
            GlyphMetrics.NoteValueOf(n.BaseDuration) <= 1,
        ChordItem { TremoloPairBeams: > 0, HasBeamStart: true } c =>
            GlyphMetrics.NoteValueOf(c.BaseDuration) <= 1,
        _ => false,
    };

    /// <summary>The RIGHT half of a two-note tremolo pair, carrying at least one
    /// accidental (LilyPond's get_accidentals reads the LAST stem's heads).</summary>
    private static bool IsTremoloPairEndWithAccidentals(MusicItem? item) => item switch
    {
        NoteItem { TremoloPairBeams: > 0, HasBeamEnd: true } n => n.Accidental != null,
        ChordItem { TremoloPairBeams: > 0, HasBeamEnd: true } c =>
            c.Notes.Any(x => x.Accidental != null),
        _ => false,
    };

    /// <summary>
    /// Calculates stem direction optical correction for spacing ([Wanske] p.138:
    /// up-stem→down-stem needs extra space, down-stem→up-stem less).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-spacing.cc:204-315 stem_dir_correction:
    /// - opposite directions, BOTH STEMS IN ONE BEAM → the knee correction, which
    ///   REPLACES the overlap one: −note_head_width · rightDir ·
    ///   knee-spacing-correction (knee_correction, :117-137, selected at :288-293)
    /// - opposite directions otherwise → correction scales with the stems' vertical
    ///   OVERLAP: min(|overlap|/7, 1) · leftDir · stem-spacing-correction
    ///   (different_directions_correction, :140-160)
    /// - same direction → only when the head ranges do NOT overlap and the gap
    ///   exceeds one staff position: ±same-direction-correction depending on
    ///   which side is lower (same_direction_correction, :162-197); skipped
    ///   when an accidental sticks out of the right side (:305-308)
    /// - a FLAG hanging from the LEFT stem (an unbeamed eighth or shorter) → no correction
    ///   of any kind (:260-266, "Correction doesn't seem appropriate when there is a large
    ///   flag hanging from the note"). Until 2026-09-03 this gate was a documented
    ///   simplification; MEASURED (2.26.0, scratch/p322/fx/w-h8-bass-fis.ly) it is the
    ///   whole of a +0.10 per bar that <c>fis,,2 fis,,8 fis,, r cis,</c> carried into the
    ///   bar line — LilyPond's flagged eighth → bar line gap is 2.567400, the flag's
    ///   skyline + the 0.3 headroom and nothing else, where the correction read 0.1653.
    /// Stem directions ARE beam-resolved — the collector bakes the beam's
    /// direction, and its identity (<see cref="NoteItem.BeamId"/>), into the items.
    /// </remarks>
    internal static double CalculateStemCorrection(MusicItem? prevItem, MusicItem? nextItem,
                                                   NoteSpacingParameters noteParams,
                                                   double increment)
        => StemCorrectionOf(StemSpacingInfo(prevItem), StemSpacingInfo(nextItem),
            prevItem, nextItem, accidentalsSeen: true, noteParams, increment);

    /// <summary>
    /// <see cref="CalculateStemCorrection"/> on bands already read — the staff's
    /// (<see cref="StemSpacingInfo"/>) or a full tab's (<see cref="TabStemSpacingInfo"/>).
    /// <paramref name="accidentalsSeen"/> is false on a tab, whose TabVoice engraves none.
    /// </summary>
    private static double StemCorrectionOf(
        (bool StemUp, double StemMin, double StemMax, double HeadMin, double HeadMax, int? BeamId)? left,
        (bool StemUp, double StemMin, double StemMax, double HeadMin, double HeadMax, int? BeamId)? right,
        MusicItem? prevItem, MusicItem? nextItem, bool accidentalsSeen,
        NoteSpacingParameters noteParams, double increment)
    {
        if (left is not { } l || right is not { } r)
            return 0;

        // LILYPOND-REF: lily/note-spacing.cc:264-266 stem_dir_correction — the left-side
        // flag gate returns before any branch below, the same-direction one included.
        if (HasHangingFlag(prevItem, l.BeamId))
            return 0;

        int leftDir = l.StemUp ? 1 : -1;
        int rightDir = r.StemUp ? 1 : -1;

        if (leftDir != rightDir)
        {
            // LILYPOND-REF: note-spacing.cc:288-293 knee_correction replaces
            // different_directions_correction — inside ONE beam the knee branch takes over
            // entirely (LilyPond writes it as an if/else, not as a sum).
            if (l.BeamId is { } leftBeam && leftBeam == r.BeamId)
                return KneeCorrection(nextItem, rightDir, noteParams, increment);

            // LILYPOND-REF: note-spacing.cc:140-160 different_directions_correction
            double lo = Math.Max(l.StemMin, r.StemMin);
            double hi = Math.Min(l.StemMax, r.StemMax);
            if (hi <= lo)
                return 0;
            // Overlap in staff positions (half-spaces); 7 is LilyPond's hardcoded scale.
            return Math.Min((hi - lo) / 7.0, 1.0) * leftDir * noteParams.StemSpacingCorrection;
        }

        // LILYPOND-REF: note-spacing.cc:305-308 — same-direction correction only
        // without accidentals sticking out of the right hand side.
        if (accidentalsSeen && HasAccidental(nextItem))
            return 0;

        // LILYPOND-REF: note-spacing.cc:162-197 same_direction_correction —
        // applies only when the two head ranges are disjoint by more than one
        // staff position; sign depends on which side is lower.
        bool headsOverlap = Math.Max(l.HeadMin, r.HeadMin) <= Math.Min(l.HeadMax, r.HeadMax);
        if (headsOverlap)
            return 0;

        int lowest = l.HeadMin > r.HeadMax ? 1 : -1; // +1 = RIGHT side is lower
        double delta = lowest > 0 ? l.HeadMin - r.HeadMax : r.HeadMin - l.HeadMax;
        return delta > 1 ? -lowest * noteParams.SameDirectionCorrection : 0;
    }

    /// <summary>
    /// An unbeamed eighth or shorter — a note whose stem carries a FLAG. The beam is the
    /// band's (<paramref name="beamId"/>): on a staff the item's own, which the collector
    /// resolved before any spacing runs; on a numbers-only tab only a manual one
    /// (<see cref="TabStemSpacingInfo"/>).
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/note-spacing.cc:264-266 stem_dir_correction —
    /// <c>Stem::duration_log (stem) &gt; 2 &amp;&amp; !Stem::get_beam (stem)</c>.</remarks>
    private static bool HasHangingFlag(MusicItem? item, int? beamId)
        => beamId is null && item is NoteItem or ChordItem && GetNoteValue(item) >= 8;

    /// <summary>
    /// The optical correction for a KNEE — two columns of one beam whose stems point
    /// opposite ways. Unlike the overlap correction it does not scale with anything the
    /// two stems share: it is one note-head width, signed by the RIGHT stem's direction,
    /// so an up→down pair is pushed apart by as much as a down→up pair is pulled together.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-spacing.cc:117-137 knee_correction —
    /// <c>-note_head_width * get_grob_direction (right_stem) * knee-spacing-correction</c>,
    /// where note_head_width is the right stem's SUPPORT HEAD extent[RIGHT] taken in the
    /// column's frame, less the stem's own thickness (:131), and the spacing increment
    /// stands in when that stem has no head at all (:120).
    /// <para>
    /// MEASURED (2.26.0, audit/lp-geometry/probes/beam-column-spacing.ly): for a black head
    /// the term is 1.304200 − 0.130000 = 1.174200, and LilyPond's kneed bar
    /// <c>c'8 c' c' c'''</c> has column gaps 2.5042 / 2.5042 / 3.6784 — the last one wide by
    /// exactly that. Perturbing knee-spacing-correction to 0 / 0.5 / 2 moves both signs of
    /// the term in proportion (2.5042 flat / ±0.5871 / +2.3484), which is what says this is
    /// the term and not the overlap branch beside it: that branch never reads this property.
    /// The down→up gap saturates at 1.8042 under a large correction because the spring's
    /// MINIMUM distance stops it — the rod, not this term.
    /// </para>
    /// </remarks>
    private static double KneeCorrection(MusicItem? rightItem, int rightDir,
                                         NoteSpacingParameters noteParams, double increment)
    {
        // LILYPOND-REF: note-spacing.cc:120 knee_correction's note_head_width seed — the
        // spacing increment (Spacing_options::increment_) when the stem carries
        // no head. Written as LilyPond writes it. Nothing head-less reaches here today
        // (StemSpacingInfo already returned null for it), but that is a property of this
        // caller, not of the rule.
        double noteHeadWidth = increment;

        if (SupportHeadRightExtent(rightItem) is { } headRight)
        {
            noteHeadWidth = headRight;
            // LILYPOND-REF: note-spacing.cc:131 note_head_width -= Stem::thickness (right_stem)
            // — and the stem's thickness is a LINE thickness, not a head quantity:
            // LILYPOND-REF: lily/stem.cc:909-913 Stem::thickness = thickness · line_thickness
            // (scm/define-grobs.scm:3469 Stem (thickness . 1.3) over the 0.1 ss line).
            noteHeadWidth -= EngravingDefaults.StemThickness;
        }

        return -noteHeadWidth * rightDir * noteParams.KneeSpacingCorrection;
    }

    /// <summary>
    /// The right edge of the stem's support head, measured in its COLUMN's frame — the
    /// quantity <c>head-&gt;extent (head-&gt;get_column (), X_AXIS)[RIGHT]</c> reads. Null
    /// for an item with no head.
    /// </summary>
    /// <remarks>
    /// The support head is the one the stem starts from —
    /// LILYPOND-REF: lily/stem.cc:179-204 Stem::support_head, the head with the widest part
    /// inside the stem, which for a chord of one glyph is the first, i.e. the extreme head
    /// in the stem's direction. That head
    /// is never the displaced one: <see cref="ChordHeadPositioning"/> gives it offset 0 and
    /// walks the reversals off it, so its column-frame right edge is the head glyph's own
    /// right edge — the same <c>ell</c> that file takes from stem.cc:684.
    /// </remarks>
    private static double? SupportHeadRightExtent(MusicItem? item) => item switch
    {
        // A cue head's own box, and NoteHead.scale's (HeadFontOf), as every other reader of a
        // column's head — and the head's own style's.
        NoteItem or ChordItem => GlyphMetrics.GetNoteheadBBox(
            HeadFontOf(item) ?? GlyphMetrics.StaffHeadFont,
            GlyphMetrics.HeadStyleOf(item), GetNoteValue(item)).Right,
        _ => null,
    };

    /// <summary>
    /// Stem-direction optical correction for the spring that runs from a note column
    /// INTO a bar line, where the bar line stands in for the right-hand stem.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-spacing.cc:281-286 stem_dir_correction — when the right
    /// column carries a bar line, LilyPond synthesises the right-hand stem from the bar:
    /// <code>
    ///   stem_dirs[RIGHT] = -stem_dirs[LEFT];
    ///   stem_posns[RIGHT] = bar_yextent;
    ///   stem_posns[RIGHT] *= 2;
    /// </code>
    /// so the directions are opposite BY CONSTRUCTION and
    /// different_directions_correction always runs, then is HALVED (:299-300).
    /// ⚠️ THE THREE ADDRESSES IN THIS BLOCK WERE ALL WRONG UNTIL 2026-08-04 (session 84),
    /// each by about thirty-eight lines: :243-248 is the accidentals check and the stemless
    /// guard, :263-264 is the large-flag gate, and :200-201 is a comment. The citation
    /// ratchet only checks that a symbol name shares the line with an address, so a stale
    /// range that names the right function survives it — the range has to be opened.
    /// LILYPOND-REF: lily/staff-spacing.cc:73 Staff_spacing::bar_y_positions — the bar's Y extent divided
    /// by the staff space, i.e. staff-spaces; the <c>*= 2</c> above converts it to staff
    /// POSITIONS (half-spaces), the unit StemSpacingInfo already reports.
    ///
    /// A plain bar line spans the staff, so on a normal five-line staff that extent is
    /// ±2 staff-spaces → ±4 staff positions. (LilyPond takes this from the bar grob and
    /// only for glyphs beginning "|" or "."; this path is the ordinary staff bar, and
    /// like the item→bar-line skyline beside it, it assumes the standard staff.)
    ///
    /// Returns 0 when the left column has no visible stem — a whole note or a rest —
    /// which is LilyPond's `if (!stem || Stem::is_invisible (stem)) return;` (:248-249)
    /// and is why `c'1 c'1` needs no correction at all.
    /// </remarks>
    internal static double CalculateStemCorrectionToBarline(
        MusicItem? prevItem, NoteSpacingParameters noteParams)
        => StemCorrectionToBarlineOf(StemSpacingInfo(prevItem), prevItem, 4.0, noteParams);

    /// <summary>
    /// <see cref="CalculateStemCorrectionToBarline"/> on a band already read, against a bar
    /// whose half-height is <paramref name="barHalfHeightPositions"/> staff positions.
    /// </summary>
    private static double StemCorrectionToBarlineOf(
        (bool StemUp, double StemMin, double StemMax, double HeadMin, double HeadMax, int? BeamId)? left,
        MusicItem? prevItem, double barHalfHeightPositions, NoteSpacingParameters noteParams)
    {
        if (left is not { } l)
            return 0;

        // The left-side flag gate stands BEFORE the bar branch in stem_dir_correction's
        // loop, so a flagged note before a bar line takes no correction either.
        // LILYPOND-REF: lily/note-spacing.cc:264-266 stem_dir_correction.
        if (HasHangingFlag(prevItem, l.BeamId))
            return 0;

        int leftDir = l.StemUp ? 1 : -1;
        double lo = Math.Max(l.StemMin, -barHalfHeightPositions);
        double hi = Math.Min(l.StemMax, barHalfHeightPositions);
        if (hi <= lo)
            return 0;

        double correction =
            Math.Min((hi - lo) / 7.0, 1.0) * leftDir * noteParams.StemSpacingCorrection;

        // LILYPOND-REF: note-spacing.cc:263-264 — halved when the right side is a bar.
        return correction * 0.5;
    }

    /// <summary>The grace time a column's leading run takes before it — the moment its first
    /// grace column stands at, counted back from the main note; zero with no run.</summary>
    private static Fraction GraceRunLength(MusicItem item)
    {
        var run = GraceNotesOf(item);
        var length = Fraction.Zero;
        if (!run.IsDefaultOrEmpty)
            foreach (var c in run)
                length += c.Length;
        return length;
    }

    /// <summary>
    /// Merges the per-voice stem-direction spacing wishes for the column pair
    /// (<paramref name="tLeft"/> → <paramref name="tRight"/>) into a single spring.
    /// Each voice with a note/chord column at BOTH moments contributes one wish:
    /// the duration-proportional <paramref name="baseSpring"/> refined by that
    /// voice's stem-direction correction. The wishes are combined with
    /// <see cref="Spring.MergeSprings"/>, exactly as LilyPond merges the simultaneous
    /// voices' spacing wishes for a musical column pair.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:322-393 Spacing_spanner::musical_column_spacing
    ///   — collect each voice's Note_spacing wish, then <c>spring = merge_springs (springs)</c>.
    /// LILYPOND-REF: lily/spring.cc:101-131 merge_springs.
    /// For monophonic music exactly one voice contributes, so the result equals
    /// that single wish (base + its own correction) — identical to applying the
    /// correction directly, which keeps all single-voice spacing unchanged.
    /// <para>
    /// ⚠️ WHEN THE RIGHT MOMENT OPENS WITH A GRACE RUN IN ANY VOICE, only the voices whose own
    /// right column leads with that run wish here. LilyPond's spring stops at the first grace
    /// column, and a wish counts only when its Note_spacing's right column IS the pair's right
    /// column; a voice with no grace there has its wish end at the main column, so it takes
    /// part in neither the approach nor the grace → main spring.
    /// LILYPOND-REF: lily/spacing-spanner.cc:345-357 Spacing_spanner::musical_column_spacing —
    ///   <c>if (Note_spacing::left_column (wish) != left_col || (wish_rcol != right_col
    ///   &amp;&amp; wish_rcol != right_col->original_)) continue;</c>
    /// MEASURED 2.26.0 (Lab sessions/p1392/m s1–s4): `e''2 grace { g''16 } f''2` over
    /// `c,2 d2` puts the grace and the f'' where the treble staff alone does (3.421 / 5.359),
    /// and the run in the bass staff where the bass alone does (3.621 / 5.559). Lily# averaged
    /// the other staff's c,→d wish in: 0.176 wide, and 0.100 narrow.
    /// The first grace column is the EARLIEST run's (the runs share their columns,
    /// <see cref="SharedGraceChain"/>): a voice whose run starts later wishes into a later
    /// column. MEASURED (Lab sessions/p1393/m s17): `grace { a''8 }` over `grace { f8 e16 d16 }`
    /// stands the bass f 3.621 after c, — the bass's wish alone; Lily# averaged the treble's
    /// e''→a'' wish in, 3.520.
    /// </para>
    /// </remarks>
    internal static Spring MergeVoiceStemWishes(
        Spring baseSpring, IReadOnlyList<Measure> voices,
        Fraction tLeft, Fraction tRight, NoteSpacingParameters noteParams, double increment,
        IReadOnlyList<Staff>? staves = null)
    {
        var wishes = RentWishes(); // given back once MergeSprings has read it (see RentWishes)
        // Whether some voice's right column leads with a grace run (the doc's ⚠️).
        // …and the first grace column is the earliest run's: a run that starts later stands its
        // first column further right, so its voice's wish ends there, not at the pair's column.
        bool graceRight = false;
        var earliest = Fraction.Zero;
        for (int v = 0; v < voices.Count; v++)
            if (WishColumnAt(voices[v], tRight) is { } r && GraceRunLength(r) is var len && len > Fraction.Zero)
            {
                graceRight = true;
                if (len > earliest)
                    earliest = len;
            }
        // Indexed, not foreach, here and in MergeVoiceStemWishesToBarline: `voices` is an
        // interface, so foreach would box an enumerator on every spring (RULES §5.3).
        for (int v = 0; v < voices.Count; v++)
        {
            var voice = voices[v];
            var left = WishColumnAt(voice, tLeft);
            var right = WishColumnAt(voice, tRight);
            if (left is null || right is null)
                continue;
            if (graceRight && GraceRunLength(right) != earliest)
                continue;
            // A voice whose two columns are two contexts (a cue region's edge) has no wish
            // spanning them, so it makes no correction either (VoicePairCrossesContexts).
            if (VoicePairCrossesContexts(left, right))
                continue;
            // A rest's voice wishes all the same, uncorrected: stem_dir_correction returns at the
            // first column with no stem (note-spacing.cc:248-249), and the wish still goes into
            // the average. MEASURED, 2.26.0 (Lab sessions/p1102): `f''4. c''8` over `r4. c'8`,
            // the up-stem pair's −0.25 halved by the rest's wish, 4.10; charged whole, 3.98.
            if (left is RestItem || right is RestItem)
            {
                wishes.Add(baseSpring.WithIdealDistance(Math.Max(0.0, baseSpring.IdealDistance)));
                continue;
            }

            var approach = ApproachColumn(right);
            double corr = TabOf(staves, voices.Count, v) is { } tab
                ? StemCorrectionOf(TabStemSpacingInfo(left, tab, voice),
                    TabStemSpacingInfo(approach, tab, voice),
                    left, approach, accidentalsSeen: false, noteParams, increment)
                : StemCorrectionOf(StemSpacingInfo(left), ApproachStemBand(right, approach),
                    left, approach, accidentalsSeen: true, noteParams, increment);
            // LILYPOND-REF: lily/note-spacing.cc:111-113 Note_spacing::get_spacing — stem_dir_correction adjusts the
            // ideal and hands it to base.set_ideal_distance, which does not touch either
            // strength (lily/spring.cc:131-141). The clamp is at ZERO, not at the minimum
            // (:113 max (0.0, ideal)) — the caller has already replaced the base spring's
            // minimum with the skyline distance, and a knee pull may legitimately take
            // the ideal below the old increment floor (spacing-correction-accidentals.ly:
            // the down→up pair's ideal is 1.330, under the 1.2 + 0.3 headroom the old
            // min-clamped spelling froze it at).
            // ⚠️ UNCONDITIONAL since session 379: :113 clamps every wish, a zero correction
            // included, and the ideal handed in is :77's unclamped one (ApplyLeftHeadWidth).
            wishes.Add(baseSpring.WithIdealDistance(Math.Max(0.0, baseSpring.IdealDistance + corr)));
        }
        var merged = wishes.Count > 0 ? Spring.MergeSprings(wishes) : baseSpring;
        GiveWishes(wishes);
        return merged;
    }

    /// <summary>The tab staff voice <paramref name="v"/> stands on, or null — its wish is
    /// corrected by the TabVoice's own stems (<see cref="TabStemSpacingInfo"/>), drawn on a
    /// full tab, zero-length on a numbers-only one.</summary>
    /// <remarks>
    /// MEASURED (2.26.0, LilySharp-Lab sessions/p576): a numbers-only TabVoice's wish between
    /// flagged 16ths is the bare base − increment + digit edge (2.2892 whatever the stems of
    /// the paired staff do) — the flag gate, not a missing stem: from a quarter up the stub
    /// takes its ±0.25 (sessions/p661, see <see cref="TabStemSpacingInfo"/>).
    /// </remarks>
    private static Staff? TabOf(IReadOnlyList<Staff>? staves, int voiceCount, int v)
        => staves is { } s && s.Count == voiceCount && s[v] is { IsTab: true } tab ? tab : null;

    /// <summary>
    /// <see cref="StemSpacingInfo"/> for a tab's column: the band of the TabVoice's own stem,
    /// in the tab's own staff positions — heads on their strings, the direction the tab's rule
    /// gives (a beamed stem its whole beam's), the head-side end where the digit's glyph puts
    /// it, and the tip: a full tab's drawn one (a beamed tip at the group's farthest unbeamed
    /// reach), a numbers-only tab's zero-length stub.
    /// </summary>
    /// <remarks>
    /// Until session 634 a tab voice's wish read the NOTATION stem — the item's pitch, its
    /// notation beam's direction — so a run on one string took the ±0.25 of the pitches'
    /// contour and a string change took none. MEASURED (2.26.0, LilySharp-Lab sessions/p634/
    /// sp.ly, NoteColumn X and the Stem's pure height dumped): every gap of the probe within
    /// 0.0001 of LilyPond once the tab's own band is read.
    /// <para>
    /// A NUMBERS-ONLY tab's stems are not drawn (<c>Stem.stencil = ##f</c>) but are still
    /// normal stems — <c>Stem::is_normal_stem</c> reads the heads and the duration, not the
    /// stencil — so from a half note up they take part in every correction a full tab's do
    /// (until session 661 Lily# gave them none, from a probe of flagged 16ths, which the flag
    /// gate silences anyway). Their <c>details.lengths</c> are 0: the end is the stem-side
    /// digit's position, the length is |end − begin| = the attachment, and the pure extent
    /// runs from the begin one attachment further, i.e. to 2 · begin − end. And the TabStaff
    /// sets <c>autoBeaming = ##f</c>, so only a MANUAL beam is a beam there.
    /// MEASURED (2.26.0, LilySharp-Lab sessions/p661/tabstem): bass tab, <c>e,,4</c> up
    /// (−1.399, −0.548), <c>&lt;e,, d,&gt;4</c> up (1.601, 2.452) — the chord's stem begins
    /// at the d, (the stem-side digit), under <c>\tabFullNotation</c> as well; and the open-
    /// string quarters <c>e,, → a,,</c> 3.0372 / <c>g, → d,</c> 2.5372 against 2.7872 on one
    /// string, 0.0405 either way into the bar line (q.ly).
    /// </para>
    /// LILYPOND-REF: lily/note-spacing.cc:268-275 stem_dir_correction — head_positions and
    ///   pure_y_extent · 2 / staff_space, on the TabVoice's own stem.
    /// LILYPOND-REF: lily/stem.cc:934-963 internal_calc_stem_begin_position — the reference
    ///   head's position (get_reference_head: last_head, the stem-side one, under the TabStaff's
    ///   avoid-note-head) plus first_head's height at its stem attachment, which on a
    ///   TabNoteHead is (0, ±1.35) (lily/note-head.cc:221-234 calc_tab_stem_attachment).
    /// LILYPOND-REF: lily/stem.cc:481-596 Stem::internal_calc_stem_end_position — hp[dir] +
    ///   dir · length, with length 0 from the TabStaff's details (ly/engraver-init.ly:1252).
    /// LILYPOND-REF: lily/stem.cc:846-887 Stem::internal_height — begin + dir · length.
    /// LILYPOND-REF: lily/stem.cc:399-418 Stem::internal_pure_height — a beamed stem's pure
    ///   tip unites the same-direction members' unbeamed ones (MeasureCollector.RebakePureBeamedTips
    ///   on a staff).
    /// ⚠️ The beam is the members of this MEASURE with the same beam id: a beam over a bar
    /// line is read in halves, and on a numbers-only tab such a beam's second half, or a
    /// beam opened on a rest, carries no manual start among its notes and is read unbeamed.
    /// </remarks>
    internal static (bool StemUp, double StemMin, double StemMax, double HeadMin, double HeadMax,
                    int? BeamId)?
        TabStemSpacingInfo(MusicItem? item, Staff tab, Measure voice)
    {
        if (item is not (NoteItem or ChordItem) || NoteColumnLayout.Of(item) is not { HasStem: true })
            return null;
        var geom = TabGeometryOf(tab);
        var (stemUp, beamId, members) = TabStemOf(item, tab, voice, geom);

        double begin = Begin(item);
        double tip = Tip(item, begin);
        if (members is not null)
            foreach (var m in members)
                tip = stemUp ? Math.Max(tip, Tip(m, Begin(m))) : Math.Min(tip, Tip(m, Begin(m)));

        var (lo, hi) = geom.HeadPositionRange(item);
        return (stemUp, Math.Min(begin, tip), Math.Max(begin, tip), lo, hi, beamId);

        double Begin(MusicItem m)
        {
            var (mLo, mHi) = geom.HeadPositionRange(m);
            int rootFret = geom.StemRootDigit(m, stemUp).Fret;
            // A cue's digit is a cue's size (TabConstants.StemBeginOffset's cue overload).
            return (stemUp ? mHi : mLo)
                + (stemUp ? 1 : -1) * 1.35 * LilyPondTabDigitHalfHeight(rootFret) * TabConstants.CueScaleOf(m)
                    * 2 / geom.StringSpace;
        }

        double Tip(MusicItem m, double mBegin)
        {
            var (mLo, mHi) = geom.HeadPositionRange(m);
            return tab.TabNumbersOnly
                ? 2 * mBegin - (stemUp ? mHi : mLo)
                : StemCalculator.CalculateStemEndPosition(
                    stemUp, StemCalculator.GetDurationLog(GlyphMetrics.NoteValueOf(m)),
                    stemUp ? mHi : mLo, TabConstants.StemDetailsOf(m), geom.StaffRadius);
        }
    }

    /// <summary>The tab's geometry in its own frame (staff top at 0) — the one the spacing
    /// readings of a TabVoice's stems and digits share.</summary>
    internal static TabStaffGeometry TabGeometryOf(Staff tab)
        => new(Rendering.ScoreTextMetrics.Bundled,
            tab.Tuning ?? Syntax.TuningType.Guitar, 0, tab.TabSourceClef, tab.Transposition);

    /// <summary>
    /// The direction of a TabVoice's stem on <paramref name="item"/>, and the beam it answers
    /// to: a beamed stem takes its whole beam's direction (the members are this measure's),
    /// a lone one its digits' — and on a NUMBERS-ONLY tab only a manual beam is a beam
    /// (the TabStaff sets <c>autoBeaming = ##f</c>). See <see cref="TabStemSpacingInfo"/>.
    /// </summary>
    internal static (bool StemUp, int? BeamId, List<MusicItem>? Members) TabStemOf(
        MusicItem item, Staff tab, Measure voice, TabStaffGeometry geom)
    {
        int? beamId = item switch { NoteItem n => n.BeamId, ChordItem c => c.BeamId, _ => null };

        List<MusicItem>? members = null;
        if (beamId is { } id)
        {
            bool manual = false;
            members = new List<MusicItem>();
            foreach (var m in voice.Items)
            {
                if (!m.GraceTime && m switch { NoteItem n => n.BeamId == id, ChordItem c => c.BeamId == id, _ => false })
                    members.Add(m);
                manual |= m switch
                {
                    NoteItem n => n.BeamId == id && n.HasBeamStart,
                    ChordItem c => c.BeamId == id && c.HasBeamStart,
                    _ => false,
                };
            }
            if (tab.TabNumbersOnly && !manual)
                (beamId, members) = (null, null);
        }
        bool stemUp = members is { Count: > 0 } ? geom.GroupStemUp(members) : geom.TabStemUp(item);
        return (stemUp, beamId, members);
    }

    /// <summary>
    /// Half the height of LilyPond's TabNoteHead for a fret — its digits' glyphs, vertically
    /// centred, so a multi-digit fret is its tallest digit's.
    /// </summary>
    /// <remarks>
    /// MEASURED (2.26.0, LilySharp-Lab sessions/p634/digits.ly, the TabNoteHead's Y extent at
    /// the default size): 0.630334 for 0 3 5 6 7 8 9, 0.618114 for 1 and 4, 0.621598 for 2;
    /// "10" 0.630334, "11" 0.618114, "12" 0.621598. LilyPond's digit, not Lily#'s larger one —
    /// the same reading <see cref="LilyPondTabHeadRight"/> takes (owner's decision, session 576).
    /// </remarks>
    private static double LilyPondTabDigitHalfHeight(int fret)
    {
        double half = 0;
        foreach (char ch in Math.Max(0, fret).ToString(System.Globalization.CultureInfo.InvariantCulture))
            half = Math.Max(half, ch switch
            {
                '1' or '4' => 0.6181138933316929,
                '2' => 0.6215982444943404,
                _ => 0.6303341297059546,
            });
        return half;
    }

    /// <summary>
    /// The wish list <see cref="MergeVoiceStemWishes"/>, <see cref="MergeVoiceStemWishesToBarline"/>
    /// and <see cref="LineStartColumn.LineStartSpring"/> gather a column pair's spacing wishes
    /// into before <see cref="Spring.MergeSprings"/> averages them — lent from one list the
    /// thread keeps between pairs.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): 37.81 + 7.03 + 4.05 wish lists a keystroke at 1.37 / 1.60 / 1.74 wishes each
    /// (max 2 in all three), and all 90,343 built were unreachable by the time the render
    /// that built them returned — <see cref="Spring.MergeSprings"/> reads the list and returns
    /// a new spring. The lists and their arrays were 3,831 B a keystroke, 0.11% of it.
    /// <para>
    /// ⚠️ HANDOFF (w) PRICED THE OTHER REPAIR for the first house: a span over an inline
    /// two-slot buffer, which would need <see cref="Spring.MergeSprings"/>'s parameter and
    /// all five callers changed together. A parked list asks for neither and keeps the
    /// <see cref="Spring"/> records themselves, which were never in this price.
    /// </para>
    /// <para>
    /// RENTING TAKES IT OUT OF THE DRAWER (session 421's idiom), THE CLEARING IS ON GIVE
    /// (session 456) — a list given back dirty would average the previous pair's wishes into
    /// this pair's spring. None of the three nests and none throws between the rent and the
    /// give; <see cref="LineStartColumn.LineStartSpring"/> has two exits and gives at both.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static List<Spring>? t_wishes;

    /// <summary>Takes the thread's wish list, or makes the thread's first.</summary>
    internal static List<Spring> RentWishes()
    {
        var wishes = t_wishes;
        if (wishes is null)
            return new List<Spring>();
        t_wishes = null;
        return wishes;
    }

    /// <summary>Puts a merged pair's wish list back, emptied, with its capacity.</summary>
    internal static void GiveWishes(List<Spring> wishes)
    {
        wishes.Clear();
        t_wishes = wishes;
    }

    /// <summary>
    /// Merges the per-voice stem-direction spacing wishes for the pair
    /// (last note column at <paramref name="tLeft"/> → the bar line) into a single
    /// spring — the bar-line counterpart of <see cref="MergeVoiceStemWishes"/>.
    /// Every voice sounding a note/chord column at that moment contributes one wish:
    /// the base spring refined by that voice's correction against the bar line's
    /// virtual stem.
    /// </summary>
    /// <remarks>
    /// LilyPond runs the note → bar-line pair through the SAME per-voice merge as a
    /// note → note pair: spacing-spanner.cc:183-199 generate_pair_spacing dispatches on
    /// the LEFT column being musical, so a musical → breakable pair also goes to
    /// musical_column_spacing (:322-393), which collects one Note_spacing wish per voice
    /// and ends in <c>merge_springs</c>. The wish itself carries the bar-line branch of
    /// the stem correction (note-spacing.cc:243-264), ported as
    /// <see cref="CalculateStemCorrectionToBarline"/>.
    ///
    /// Verified on LilyPond 2.24.4, last-column → bar-line-column distance over one 4/4
    /// bar of quarters: stems up throughout 3.393249, stems down throughout 3.192257,
    /// and the two as simultaneous voices 3.292753 — exactly their average, which is
    /// what merge_springs does when the wishes share a min distance.
    ///
    /// This depends on the voice-forced stem directions being resolved into the model
    /// before spacing (MeasureCollector.ResolveVoiceStemDirections); with the
    /// pitch-derived directions it saw previously, the merge moved the spring the wrong
    /// way in polyphony.
    ///
    /// LILYPOND-REF: lily/note-spacing.cc:113 — the corrected ideal is clamped at 0.0
    /// (not at the min distance), matching the single-voice path this replaces.
    /// </remarks>
    internal static Spring MergeVoiceStemWishesToBarline(
        Spring baseSpring, IReadOnlyList<Measure> voices,
        Fraction tLeft, NoteSpacingParameters noteParams,
        IReadOnlyList<Staff>? staves = null)
    {
        var wishes = RentWishes(); // given back once MergeSprings has read it (see RentWishes)
        for (int v = 0; v < voices.Count; v++)
        {
            // A voice gone to another staff by the bar line files no wish toward it
            // (MusicItem.ClosesWithoutWish; MeasureLayouter.CreateLastToBarlineSpring).
            if (WishColumnAt(voices[v], tLeft) is not { } left || left.ClosesWithoutWish)
                continue;
            // As in MergeVoiceStemWishes: the rest's wish counts, with no correction of its own.
            if (left is RestItem)
            {
                wishes.Add(baseSpring.WithIdealDistance(Math.Max(0.0, baseSpring.IdealDistance)));
                continue;
            }

            double corr = TabOf(staves, voices.Count, v) is { } tab
                // The bar spans the tab's own lines: ±(strings − 1) of its positions.
                // LILYPOND-REF: lily/staff-spacing.cc:69-93 Staff_spacing::bar_y_positions.
                ? StemCorrectionToBarlineOf(TabStemSpacingInfo(left, tab, voices[v]), left,
                    Tablature.Tunings.GetStringCount(tab.Tuning ?? Syntax.TuningType.Guitar) - 1,
                    noteParams)
                : CalculateStemCorrectionToBarline(left, noteParams);
            // LILYPOND-REF: lily/note-spacing.cc:111-113 Note_spacing::get_spacing, as in MergeVoiceStemWishes — clamped
            // for every wish, a zero correction included (session 379).
            wishes.Add(baseSpring.WithIdealDistance(Math.Max(0.0, baseSpring.IdealDistance + corr)));
        }
        var merged = wishes.Count > 0 ? Spring.MergeSprings(wishes) : baseSpring;
        GiveWishes(wishes);
        return merged;
    }

    /// <summary>
    /// The optical correction a DOWN stem standing just after a bar line earns, taken as
    /// the maximum over the columns at that moment.
    /// </summary>
    /// <remarks>
    /// "A stem following a bar-line creates an optical illusion similar to the one
    /// mentioned in note-spacing.cc. We correct for it here." The correction is the length
    /// of the overlap between the stem and the bar line, over 7, clamped to 1, times
    /// StaffSpacing's stem-spacing-correction — and it applies ONLY to a down stem, so an
    /// up stem after a bar line earns nothing.
    /// <para>
    /// UNITS: staff-spacing works in staff-SPACES here (it divides the bar's Y extent by
    /// the staff space, giving ±2), whereas note-spacing.cc multiplies that same extent by
    /// 2 and works in staff POSITIONS. Both then divide by 7, so the two are NOT
    /// interchangeable — see CalculateStemCorrectionToBarline, which is the positions one.
    /// StemSpacingInfo reports positions, hence the halving below.
    /// </para>
    /// <para>
    /// Verified on 2.24.4, bar-line ink right edge → next notehead ink left edge with
    /// `c'4 d' e' f'` before the bar line:
    ///   `g'4 a' b' c''`            up stems            0.900000  (correction 0)
    ///   `\clef bass c,4 d, e, f,`  up stems, clef      0.900000  (correction 0)
    ///   `a''4 b'' c''' d'''`       down, head pos 6    1.042857  (correction 0.142857)
    ///   `\clef bass g4 a b c'`     down, head pos 3    1.089365  (correction 0.189365)
    /// The last two reproduce exactly: pos 6 gives a stem spanning (-0.5, 2.813894) ss,
    /// clipped by the bar to (-0.5, 2.0), length 2.5 → 2.5/7 × 0.4 = 0.14285714; pos 3
    /// gives (-2.0, 1.313894), already inside the bar, length 3.313894 → 0.18936537.
    /// This also disproves the reading that the residual came from the CLEF: a clef with
    /// up stems earns nothing, and a down stem with no clef earns a third value.
    /// </para>
    /// LILYPOND-REF: lily/staff-spacing.cc:36-67 optical_correction, :69-93
    ///   bar_y_positions, :95-110 next_notes_correction, :206-208 (applied to BOTH
    ///   fixed and ideal).
    /// </remarks>
    internal static double BarlineToNextNotesCorrection(in ItemColumn nextItems)
    {
        if (nextItems.Count == 0)
            return 0;
        double maxOptical = 0;
        for (int i = 0; i < nextItems.Count; i++)
            maxOptical = Math.Max(maxOptical, BarlineToStemOpticalCorrection(nextItems[i]));
        return maxOptical;
    }

    /// <summary>
    /// <see cref="BarlineToNextNotesCorrection"/> for a bar whose voices include a tab, ONE
    /// PER STAFF — in the order <c>MeasureLayouter.StaffItemsAt</c> lists the staves (first
    /// appearance, text rows skipped) — or empty when no voice stands on a tab, so every other
    /// bar keeps the column reading. Each staff's is every voice's first column (a tab's read
    /// by the TabVoice's own stem, in its own frame: drawn on a full tab, a zero-length stub on
    /// a numbers-only one) against THAT staff's bar.
    /// </summary>
    /// <remarks>
    /// LilyPond's optical correction intersects the stem's pure extent — in the STEM's staff,
    /// NOT divided by its staff space — with the bar's extent divided by the bar's staff space.
    /// On a tab the two differ by that division: a six-string tab's bar is ±2.5 there, and a
    /// quarter on the top string stems down over (−1.5, 2.899). MEASURED (2.26.0,
    /// LilySharp-Lab sessions/p634/sp.ly): the two bars that open on a top-string down stem
    /// were each 0.039 short of LilyPond with the notation stem read here. A numbers-only tab's
    /// stub counts too (Stem::is_normal_stem does not read the stencil): MEASURED (2.26.0,
    /// LilySharp-Lab sessions/p661/tabstem/q.ly) a bass tab's bar opening on the top string's
    /// quarter is 0.0486 wider than one opening on the bottom string's — the stub (0.548,
    /// 1.399) inside the bar's ±1.5, over 7, times 0.4. Until session 661 that tab took the
    /// notation stems of its staff's pitches.
    /// <para>
    /// EVERY STAFF'S COLUMN AGAINST EACH STAFF'S BAR. A Staff_spacing's right-items is the
    /// musical PaperColumn, so each staff's wish reads every staff's note columns — against its
    /// OWN bar (bar_y_positions) — and the wishes are then averaged. On staves of one bar
    /// height that is the column's max on every staff; beside a tab the bars differ, and a
    /// stem is intersected with each in its own page units. MEASURED (2.26.0, LilySharp-Lab
    /// sessions/p661/merge/m2.ly, staff + four-string numbers-only tab, against an up/up bar):
    /// a bar opening on the staff's down-stem d' over the tab's up stub is 0.100000 wider =
    /// (0.114286 against the staff's ±2 + 0.085714 against the tab's ±1.5) / 2; one opening
    /// on the staff's g over the tab's down stub 0.175074 = (0.189360 + 0.160788) / 2. Until
    /// session 661 every staff took the column's max against the bars of its own voices
    /// (0.114286 / 0.189360).
    /// </para>
    /// LILYPOND-REF: lily/staff-spacing.cc:43-67 Staff_spacing::optical_correction,
    ///   :72-93 bar_y_positions and :95-110 next_notes_correction.
    /// LILYPOND-REF: lily/separating-line-group-engraver.cc:147-150 Separating_line_group_engraver::stop_translation_timestep — right-items = currentMusicalColumn
    /// LILYPOND-REF: lily/spring.cc:104-129 merge_springs — the staves' wishes averaged.
    /// <para>
    /// The span is a thread-owned buffer, valid until the next call on the thread — the
    /// caller reads it at once (a bar with a tab is most of a bass player's books, and this
    /// runs on every such bar).
    /// </para>
    /// </remarks>
    internal static ReadOnlySpan<double> TabBarlineToNextNotesCorrections(
        IReadOnlyList<Measure> voices, IReadOnlyList<Staff>? staves)
    {
        if (staves is null || staves.Count != voices.Count)
            return default;
        bool anyTab = false;
        for (int v = 0; v < voices.Count && !anyTab; v++)
            anyTab = TabOf(staves, voices.Count, v) is not null;
        // …or when a staff is silent in this bar (see IsSilentToItsNextChange): its wish reads
        // no note column at all, which the column reading cannot say.
        bool anySilent = false;
        for (int s = 0; s < voices.Count && !anyTab && !anySilent; s++)
            anySilent = !staves[s].IsTextRow && !IsSeenBefore(staves, s) && IsSilentToItsNextChange(voices, staves, s);
        if (!anyTab && !anySilent)
            return default;

        var buffer = t_opticalByStaff is { } b && b.Length >= voices.Count
            ? b : t_opticalByStaff = new double[Math.Max(4, voices.Count)];
        int count = 0;
        for (int s = 0; s < voices.Count; s++)
        {
            // The staves in StaffItemsAt's order: each at its first voice, text rows skipped.
            var staff = staves[s];
            if (staff.IsTextRow || IsSeenBefore(staves, s))
                continue;
            double barHalf = BarHalfSpaces(staff);
            double max = 0;
            for (int v = 0; v < voices.Count && !IsSilentToItsNextChange(voices, staves, s); v++)
            {
                if (staves[v].IsTextRow || NoteColumnAt(voices[v], Fraction.Zero) is not { } item)
                    continue;
                max = Math.Max(max, StaffSpacingOpticalCorrection(item, staves[v], voices[v], barHalf));
            }
            buffer[count++] = max;
        }
        return buffer.AsSpan(0, count);

        static bool IsSeenBefore(IReadOnlyList<Staff> staves, int s)
        {
            for (int k = 0; k < s; k++)
                if (ReferenceEquals(staves[k], staves[s]))
                    return true;
            return false;
        }
    }

    /// <summary>
    /// Whether the staff of <paramref name="voices"/>[<paramref name="s"/>] has no note and no
    /// rest between this bar's opening bar line and its own next break-aligned grob — the next
    /// bar line, or a clef, key or meter change inside the bar: a bar of spacers, a
    /// multi-measure rest (<c>R1</c>), a percent repeat's bar. Such a staff's wish earns NO
    /// down-stem correction, whatever the other staves' first column holds.
    /// </summary>
    /// <remarks>
    /// A Staff_spacing's right-items is the musical column at the bar line's moment — every
    /// staff's note columns — but only until the staff's NEXT non-musical item: when that one
    /// arrives and the staff has made no NoteSpacing since (no note, no rest: a spacer makes no
    /// grob, a MultiMeasureRest and a percent sign are spanners), the engraver CLEARS the
    /// previous Staff_spacing's right-items and puts the new command column there, which holds
    /// no note column. next_notes_correction then finds nothing, and the staff's wish — still
    /// merged with the others — pulls the average down by its share of the correction.
    /// LILYPOND-REF: lily/separating-line-group-engraver.cc:95-110 Separating_line_group_engraver::acknowledge_item — with no note_spacings_ since the last staff_spacing_, `ga->clear (); ga->add (col);`
    /// LILYPOND-REF: lily/staff-spacing.cc:95-110 Staff_spacing::next_notes_correction — the max over right_note_columns.
    /// MEASURED (2.26.0, LilySharp-Lab sessions/p1236/bar, an upper staff of down-stem e''
    /// quarters, the head-to-head distance over the bar line; alone 4.045): the lower staff
    /// holding <c>s1</c>, <c>R1</c>, <c>R1*2</c> (each bar) or <c>s2 \clef treble c'2</c> 3.950 =
    /// 4.045 − 0.19 / 2; two such staves below 3.919 (− 0.19 × 2 / 3); <c>c1</c>, <c>r1</c>,
    /// <c>s2 c2</c>, <c>s2 r2</c> or a second voice's note 4.045; up stems above (e') 4.329 with
    /// or without. Until session 1236 every staff took the column's correction (4.04 in all).
    /// <para>
    /// The line's first bar asks the same question through the <see cref="Staff"/> overload
    /// (<c>LineStartColumn.LineStartSpring</c> — the correction is live there only behind an
    /// opening <c>|:</c>). MEASURED (session 1373, Lab sessions/p1373/wish r1/r2, a second line
    /// opening with <c>|:</c>, down-stem e'' above): the first head 7.513 over <c>c1</c>, 7.418
    /// over <c>s1</c> — the same 0.095. A bar opening with a grace run loses nothing to a
    /// silent staff (g1–g6: 5.023 and 5.929 with or without; Lily# 5.020 and 5.920 already),
    /// and a line start without a bar line earns no correction to lose (l1/l2).
    /// </para>
    /// </remarks>
    private static bool IsSilentToItsNextChange(IReadOnlyList<Measure> voices, IReadOnlyList<Staff> staves, int s)
    {
        // The staff's first change inside the bar, in any of its voices (one opening the bar
        // stands in the bar line's own column).
        Fraction? nextChange = null;
        for (int v = 0; v < voices.Count; v++)
            if (ReferenceEquals(staves[v], staves[s]))
                EarliestChange(voices[v], ref nextChange);
        for (int v = 0; v < voices.Count; v++)
            if (ReferenceEquals(staves[v], staves[s]) && EngravesBefore(voices[v], nextChange))
                return false;
        return true;
    }

    /// <summary>
    /// <see cref="IsSilentToItsNextChange(IReadOnlyList{Measure}, IReadOnlyList{Staff}, int)"/>
    /// for one staff's bar read off the staff itself — every voice's measure
    /// <paramref name="measureIndex"/> (a voice without one says nothing).
    /// </summary>
    internal static bool IsSilentToItsNextChange(Staff staff, int measureIndex)
    {
        Fraction? nextChange = null;
        foreach (var voice in staff.Voices)
            if ((uint)measureIndex < (uint)voice.Measures.Length)
                EarliestChange(voice.Measures[measureIndex], ref nextChange);
        foreach (var voice in staff.Voices)
            if ((uint)measureIndex < (uint)voice.Measures.Length
                && EngravesBefore(voice.Measures[measureIndex], nextChange))
                return false;
        return true;
    }

    /// <summary>Lowers <paramref name="nextChange"/> to the onset of the measure's first
    /// clef, key or meter change after its start.</summary>
    private static void EarliestChange(Measure measure, ref Fraction? nextChange)
    {
        var onset = Fraction.Zero;
        foreach (var item in measure.Items)
        {
            if (onset > Fraction.Zero && IsChangeItem(item) && (nextChange is not { } known || onset < known))
                nextChange = onset;
            onset += item.Duration;
        }
    }

    /// <summary>Whether the measure holds a note, a chord or a drawn rest (a NoteSpacing)
    /// before <paramref name="nextChange"/> — anywhere, when there is none. One <c>@cross</c>
    /// drew on another staff is that staff's: LilyPond's <c>\change Staff</c> moves the Voice,
    /// and its note column joins the other staff's Separating_line_group.</summary>
    /// <remarks>MEASURED (2.26.0, Lab sessions/p1373/wish w6/w3): a bar whose lower notes are
    /// ALL moved up opens 0.08 narrower than one keeping a note at home after the moved first
    /// (bar line → first head 1.1719 against 1.2522) — the lower staff's wish without the
    /// correction, as over spacers.</remarks>
    private static bool EngravesBefore(Measure measure, Fraction? nextChange)
    {
        var onset = Fraction.Zero;
        foreach (var item in measure.Items)
        {
            if (nextChange is { } change && onset >= change)
                break;
            if (item is NoteItem or ChordItem or RestItem { IsSpacer: false, IsMultiMeasure: false }
                && item.CrossStaffIndex < 0)
                return true;
            onset += item.Duration;
        }
        return false;
    }

    [ThreadStatic]
    private static double[]? t_opticalByStaff;

    /// <summary>A staff's bar line's half-height in its OWN staff spaces — LilyPond's
    /// <c>bar_y_positions</c>: ±2 on a five-line staff, ±(strings − 1) / 2 on a tab.</summary>
    /// <remarks>LILYPOND-REF: lily/staff-spacing.cc:72-93 Staff_spacing::bar_y_positions —
    ///   the bar's extent divided by its staff space. Every other staff is read as five-line,
    ///   as it always was here.</remarks>
    internal static double BarHalfSpaces(Staff staff)
        => staff.IsTab
            ? (Tablature.Tunings.GetStringCount(staff.Tuning ?? Syntax.TuningType.Guitar) - 1) / 2.0
            : 2.0;

    /// <summary>
    /// The bar line → note optical correction one column earns against a bar
    /// <paramref name="barHalfSpaces"/> high each way: its stem, if it points down — a tab
    /// voice's the TabVoice's own (<see cref="TabStemSpacingInfo"/>), any other its notation
    /// stem — in its own staff's page units, intersected with the bar, over 7, times the
    /// staff-spacing stem correction.
    /// </summary>
    /// <remarks>
    /// Positions → page units: × space / 2 on a tab, / 2 on a staff, whose space is 1. The
    /// stem is NOT divided by its staff space while the bar is (see
    /// <see cref="TabBarlineToNextNotesCorrections"/>).
    /// LILYPOND-REF: lily/staff-spacing.cc:43-67 Staff_spacing::optical_correction — `d == DOWN` only.
    /// </remarks>
    internal static double StaffSpacingOpticalCorrection(
        MusicItem item, Staff? staff, Measure? voice, double barHalfSpaces)
    {
        double lo, hi;
        if (staff is { IsTab: true } tab && voice is not null)
        {
            if (TabStemSpacingInfo(item, tab, voice) is not { StemUp: false } band)
                return 0;
            double space = EngravingDefaults.TabStringSpace(
                Tablature.Tunings.GetStringCount(tab.Tuning ?? Syntax.TuningType.Guitar));
            (lo, hi) = (band.StemMin * space / 2, band.StemMax * space / 2);
        }
        else
        {
            if (StemSpacingInfo(item) is not { StemUp: false } s)
                return 0;
            (lo, hi) = (s.StemMin / 2, s.StemMax / 2);
        }
        return DownStemOpticalCorrection(lo, hi, barHalfSpaces);
    }

    /// <summary>
    /// <see cref="StaffSpacingOpticalCorrection"/>'s arithmetic for a DOWN stem spanning
    /// <paramref name="lo"/> … <paramref name="hi"/> (page units about the staff middle): the
    /// part the bar line covers, over 7, at most 1, times stem-spacing-correction.
    /// </summary>
    internal static double DownStemOpticalCorrection(double lo, double hi, double barHalfSpaces)
    {
        lo = Math.Max(lo, -barHalfSpaces);
        hi = Math.Min(hi, barHalfSpaces);
        return hi > lo ? Math.Min((hi - lo) / 7.0, 1.0) * StaffSpacingStemCorrection : 0;
    }

    /// <remarks>
    /// A plain bar line spans the staff: ±2 staff-spaces, i.e. ±4 staff positions.
    /// LILYPOND-REF: lily/staff-spacing.cc:78-90 bar_y_positions — only for glyphs
    ///   beginning "|" or "."; an empty interval yields no correction at all.
    /// </remarks>
    private static double BarlineToStemOpticalCorrection(MusicItem? item)
        => item is null ? 0 : StaffSpacingOpticalCorrection(item, null, null, 2.0);

    /// <summary>
    /// The column a voice's <c>Note_spacing</c> wish reads at moment <paramref name="t"/>: a
    /// note, a chord or a rest, or null with none starting there.
    /// </summary>
    private static MusicItem? WishColumnAt(Measure measure, Fraction t)
    {
        var cur = Fraction.Zero;
        foreach (var item in measure.Items)
        {
            // Not a grace, as NoteColumnAt; a spacer makes no column, so it wishes nothing.
            if (cur == t && !item.GraceTime && item is NoteItem or ChordItem or RestItem { IsSpacer: false })
                return item;
            if (cur > t)
                return null;
            cur += item.Duration;
        }
        return null;
    }

    /// <summary>
    /// The note or chord column starting exactly at moment <paramref name="t"/> in
    /// <paramref name="measure"/>, or null if that voice rests (or has no column)
    /// there. Zero-duration change items sharing the moment are skipped.
    /// </summary>
    private static MusicItem? NoteColumnAt(Measure measure, Fraction t)
    {
        var cur = Fraction.Zero;
        foreach (var item in measure.Items)
        {
            // ⚠️ NOT A GRACE COLUMN. A grace takes no measure time, so it shares the moment of
            // the note it leads and stands BEFORE that note in the item list — first past the
            // post for a scan shaped like this one. The wish being refined belongs to the MAIN
            // note's column (LilyPond's Note_spacing reads the stem of the column the wish was
            // filed from, and a grace's stem lives in the grace part of the moment), so taking
            // a grace stem here priced the pair off the wrong stem: MEASURED, it moved
            // `c4 grace { d16 } f4 g4 a4`'s f→g spring by 0.250000 while the grace's own
            // approach stayed exact.
            if (cur == t && !item.GraceTime && item is NoteItem or ChordItem)
                return item;
            if (cur > t)
                return null;
            cur += item.Duration;
        }
        return null;
    }

    /// <summary>
    /// Stem and head vertical ranges (staff positions, +up) used by the stem
    /// direction correction, and the identity of the beam the stem hangs from
    /// (<see cref="NoteItem.BeamId"/>; null when unbeamed). Null for stemless items
    /// (rests, whole notes) — LilyPond's <c>if (!stem || Stem::is_invisible (stem))
    /// return;</c> at note-spacing.cc:248-249.
    /// <para>
    /// The SAME range is the stem's box in the column's horizontal skyline
    /// (<see cref="ItemSkylineFactory"/>) — LilyPond reads one Y-extent for both, so
    /// this stays one house. The two are otherwise unrelated mechanisms: the optical
    /// correction moves the spring's IDEAL, the skyline sets its MINIMUM.
    /// </para>
    /// <para>
    /// ✔ A CUE ITEM GETS A CUE RANGE (session 85). It used to get a full-size one, which the
    /// ledger measured: LilyPond's cue stem is shorter — dumped, its Y-extent is
    /// (0.0 . 2.4052059400555286) against a full stem's (−1.0 . 2.3138) — so at a bar line it
    /// overlaps the bar's band by 4 staff positions where the full stem overlaps by 6, and the
    /// correction differs by exactly (6−4)/7 × 0.25 = 1/14. That 1/14 was the whole of what
    /// ledger <c>cue.barline.prev.cue-head</c> recorded beyond the metrics table's rounding.
    /// MEASURED, DRIVEN AND CONTROLLED: probe voice-boundary-spacing.ly section D.
    /// </para>
    /// <para>
    /// ✔ THE LAW IS MEASURED (probe section E), and it is NOT "multiply the range by
    /// magstep(−4)". LILYPOND-REF: ly/engraver-init.ly:436 CueVoice — <c>\override
    /// Stem.length-fraction = #(magstep -4)</c>, applied at lily/stem.cc:557
    /// <c>length *= length-fraction</c> AFTER the shortening at :541-554. Three parts, and
    /// only the first is a scale — the port spends one line on each:
    /// <list type="number">
    /// <item>the length from the head's CENTRE is <c>(7 − shorten) × magstep(−4)</c> — measured
    ///   on a middle-line note as 6.666666666666667 × magstep = 4.199736832982911, equal to the
    ///   dumped value as doubles. <see cref="EngravingDefaults.CueStemDetails"/> carries the
    ///   fraction into the ONE length house;</item>
    /// <item>the rule that a stem outside the staff reaches the middle line then FLOORS it.
    ///   It is inactive at full size and active once scaled: a scaled g′′ stem would stop at
    ///   +0.590276325367943 and LilyPond stops it at 0.
    ///   <see cref="StemCalculator.CalculateStemEndY"/> already ran that rule after the length,
    ///   so it needed nothing — but Lily#'s OWN 2.5 floor below it did (see there);</item>
    /// <item><c>stem-begin-position</c> does NOT scale — 0.3724 → 0.18958811988894286, a
    ///   ratio of 0.509098 against magstep's 0.629961. It is the design-13 glyph's own
    ///   attachment, exactly as the head WIDTH is (0.815348908 is not 1.304200 × magstep), and
    ///   <see cref="StemBeginPosition"/> asks the cue FONT for it.</item>
    /// </list>
    /// ⚠️ EIGHTHS ARE STILL OPEN: a flagged stem is lengthened to carry its flag and the flag
    /// scales by its own font size, so the two terms are not one product and the probe does not
    /// separate them (4.039985 measured against this fraction's 4.252234 — nearer than the
    /// 6.750000 a full-size stem gave, and still not the law). Measure the flag term before
    /// porting anything about eighths.
    /// ⚠️ BEAMED CUES ARE UNTOUCHED: a beamed stem ends on the quanter's beam, and
    /// <see cref="BeamScoringProblem"/> takes a <c>lengthFraction</c> that only the grace and
    /// tab callers pass. This method's <c>BeamId</c> hands beamed columns to that path.
    /// </para>
    /// </summary>
    /// <param name="stemUpOverride">The direction to read the band at, instead of the item's
    /// own. ⚠️ FOR ONE CALLER AND ONE REASON: the collect-phase beam bake
    /// (<c>MeasureCollector.ResolveBeamStemDirections</c>) knows the direction it is ABOUT to
    /// stamp, and asking this house for the band at that direction is the only thing it needed
    /// the stamped item for. Passing the direction instead of materialising the stamp is what
    /// lets the bake build each note ONCE (MEASURED, session 192: the two-pass shape cost
    /// 3.00 MB of a 47.7 MB perf-plain1k keystroke, an extra NoteItem per beamed note).
    /// Null — every other caller — reads the item's own <c>StemUp</c>, unchanged.</param>
    internal static (bool StemUp, double StemMin, double StemMax, double HeadMin, double HeadMax,
                    int? BeamId)?
        StemSpacingInfo(MusicItem? item, bool? stemUpOverride = null)
    {
        switch (item)
        {
            case NoteItem n:
            {
                bool stemUp = stemUpOverride ?? n.StemUp;
                int noteValue = n.BaseDuration.Denominator;
                if (n.BaseDuration.Numerator != 1) noteValue = 1;
                if (noteValue < 2)
                    return null; // whole notes have no stem (Stem::is_invisible)
                // The stem's y-extent runs from where it MEETS THE HEAD (not the head
                // centre) to the tip; the head-side end sits a stem-attachment offset
                // off centre. LILYPOND-REF: lily/stem.cc:934-963.
                double beginPos = StemBeginPosition(n.StaffPosition, stemUp, noteValue, HeadFontOf(n));
                double endPos = StemEndPosition(n.StaffPosition, stemUp, noteValue, n.StaffPosition, n.IsCue);
                // A beamed stem's band is the PURE beamed one: the tip carries the beam
                // group's united reach (baked at collect time), the head side stays this
                // stem's own — the overshoot clip in one number. Every reader of this
                // house wants exactly that: LilyPond's skyline boxes, its note-spacing
                // stem correction and its staff-spacing optical correction all read
                // pure_y_extent, whose beamed branch this is.
                // LILYPOND-REF: lily/stem.cc:387-447 Stem::internal_pure_height;
                // LILYPOND-REF: lily/note-spacing.cc:272-273 stem_dir_correction —
                //   stem->pure_y_extent (stem, 0, INT_MAX) * (2 / ss);
                // LILYPOND-REF: lily/staff-spacing.cc:55-59 optical_correction —
                //   the same pure_y_extent, intersected with the bar's band.
                if (n.PureBeamedStemTip is { } beamedTip)
                    endPos = beamedTip;
                return (stemUp,
                    Math.Min(beginPos, endPos), Math.Max(beginPos, endPos),
                    n.StaffPosition, n.StaffPosition, n.BeamId);
            }
            case ChordItem c when c.Notes.Length > 0:
            {
                bool stemUp = stemUpOverride ?? c.StemUp;
                int noteValue = c.BaseDuration.Denominator;
                if (c.BaseDuration.Numerator != 1) noteValue = 1;
                if (noteValue < 2)
                    return null;
                int minPos = c.Notes.Min(x => x.StaffPosition);
                int maxPos = c.Notes.Max(x => x.StaffPosition);
                int tipPos = stemUp ? maxPos : minPos;
                // Head-side end: the reference head is the one the stem starts from
                // (lowest for an up stem, highest for a down stem), offset by the
                // stem attachment. LILYPOND-REF: lily/stem.cc:934-963.
                double beginPos = StemBeginPosition(stemUp ? minPos : maxPos, stemUp, noteValue, HeadFontOf(c));
                double endPos = StemEndPosition(tipPos, stemUp, noteValue, tipPos, c.IsCue);
                // The PURE beamed tip, exactly as in the NoteItem arm above.
                // LILYPOND-REF: lily/stem.cc:387-447 Stem::internal_pure_height.
                if (c.PureBeamedStemTip is { } beamedTip)
                    endPos = beamedTip;
                return (stemUp,
                    Math.Min(beginPos, endPos), Math.Max(beginPos, endPos),
                    minPos, maxPos, c.BeamId);
            }
            default:
                return null;
        }
    }

    /// <summary>
    /// <see cref="StemSpacingInfo"/> for a GRACE column — its stem's Y band in staff positions
    /// (+up) and its head range — or null for a rest or a stemless value.
    /// </summary>
    /// <remarks>
    /// The same two ends as a full-size stem's, each asked of the grace: the head side is the
    /// grace head's own attachment (the column's font — design 14 at magstep −3, the way the
    /// cue head reads design 13, see <see cref="StemBeginPosition"/>), the tip the grace stem
    /// rule (GrobFontSize.GraceStemDetails: length-fraction 0.8, no-stem-extend) from the head
    /// at the tip's end. LILYPOND-REF: lily/stem.cc:934-963 internal_calc_stem_begin_position.
    /// ⚠️ A BEAMED grace's tip is its UNBEAMED one: the quanted beam is answered after the
    /// spacing it depends on (GraceNoteEngraver.QuantGraceBeam reads the column offsets). The
    /// two readers — the wish skyline and the stem correction — meet a neighbour only near the
    /// HEAD side of a grace stem in every regime measured (Lab sessions/p728/first).
    /// <c>BeamId</c> is null: no grace shares a beam with its neighbour across a gap the
    /// correction prices (the knee arm), and the flag gate is the caller's (it knows the beam).
    /// </remarks>
    internal static (bool StemUp, double StemMin, double StemMax, double HeadMin, double HeadMax,
                    int? BeamId)?
        GraceStemBand(GraceColumnInfo column, bool beamed)
    {
        if (column.IsRest || column.Heads.IsDefaultOrEmpty)
            return null;
        int noteValue = column.BaseDuration.Numerator == 1 ? column.BaseDuration.Denominator : 1;
        if (noteValue < 2)
            return null;
        bool up = column.StemUp;
        int lo = column.Lowest.StaffPosition, hi = column.Highest.StaffPosition;
        double begin = (up ? lo : hi)
                       + (up ? 1 : -1) * GlyphMetrics.GetNoteheadStemAttachment(column.Font, noteValue).Y * 2.0;
        double end = StemCalculator.CalculateStemEndPosition(
            up, StemCalculator.GetDurationLog(noteValue), up ? hi : lo, GrobFontSize.GraceStemDetails);
        return (up, Math.Min(begin, end), Math.Max(begin, end), lo, hi, null);
    }

    /// <summary>
    /// The optical stem correction on a grace spring — <see cref="StemCorrectionOf"/> on the
    /// grace's own band (<see cref="GraceStemBand"/>) against the next column's: the next grace's,
    /// or the main note's.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-spacing.cc:111 Note_spacing::get_spacing — stem_dir_correction is
    ///   added to the ideal of EVERY note spring, a grace one included.
    /// LILYPOND-REF: lily/note-spacing.cc:264-266 stem_dir_correction — the left flag gate,
    ///   asked here of the grace (an unbeamed eighth or shorter).
    /// MEASURED (2.26.0, Lab sessions/p728/first/q.ly): `\grace { c''16 e''16 }` 1.647939 apart
    /// (ideal 1.397939 + same-direction 0.25); `\grace { f'16 g'16 } a''4` grace to main 1.726510
    /// (up to down, overlap); `\grace { f'16( g'16 } a'8)` 1.426422 (a' stem down, overlap 0.4).
    /// </remarks>
    internal static double GraceStemCorrection(GraceColumnInfo left, bool leftBeamed,
        GraceColumnInfo? nextGrace, bool nextBeamed, MusicItem? mainItem,
        NoteSpacingParameters noteParams, double increment)
    {
        if (!leftBeamed && !left.IsRest
            && left.BaseDuration.Numerator == 1 && left.BaseDuration.Denominator >= 8)
            return 0;
        // A KNEE inside the run's one beam (session 935): two beamed columns whose stems point
        // opposite ways take the knee term, which REPLACES the overlap one — read off the grace
        // head's own box, not the full-size stand-in's. MEASURED (2.26.0, Lab sessions/p935/lp
        // knee.ly KG): `\grace { d16 e16 }` with e turned down stands 2.185939 apart, the ideal
        // 1.397939 + (0.917939 − 0.13); turned the other way (KA) the term pulls and the
        // spring's minimum stops it, as at full size (KneeCorrection's remarks).
        // LILYPOND-REF: lily/note-spacing.cc:288-293 stem_dir_correction — beams_drul[LEFT] == beams_drul[RIGHT].
        if (leftBeamed && nextBeamed && nextGrace is { } kneeRight && !left.IsRest && !kneeRight.IsRest
            && left.StemUp != kneeRight.StemUp)
            return -(kneeRight.HeadBox.Right - EngravingDefaults.StemThickness)
                   * (kneeRight.StemUp ? 1 : -1) * noteParams.KneeSpacingCorrection;
        var leftBand = GraceStemBand(left, leftBeamed);
        var rightBand = nextGrace is { } g ? GraceStemBand(g, nextBeamed) : StemSpacingInfo(mainItem);
        MusicItem? nextItem = nextGrace is { } ng
            ? GraceColumnHeads.StandIn(ng, sourcePosition: 0, stemUpOverride: ng.StemUp)
            : mainItem;
        return StemCorrectionOf(leftBand, rightBand, prevItem: null, nextItem,
            accidentalsSeen: true, noteParams, increment);
    }

    /// <summary>
    /// Where the stem MEETS THE HEAD, in staff positions (+up) — the head-side end of
    /// the stem's y-extent. Not the head centre: the stem attaches a fraction of the
    /// head height off centre (up-stem above, down-stem below).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/stem.cc:934-963 internal_calc_stem_begin_position — :950 takes the
    ///   reference head's staff position, :954-959 add
    ///   <c>head_height.linear_combination (y_attach) * 2 / ss</c>.
    /// LILYPOND-REF: lily/note-head.cc:164-196 get_stem_attachment — the OTHER half of the
    ///   round trip: LilyPond NORMALISES the font's attachment point out of the FONT's box
    ///   (<c>att = 2 (wxwy − centre) / length</c>, over
    ///   <c>b = fm-&gt;get_indexed_char_dimensions (k)</c>), and stem.cc:954-959 puts it back
    ///   through <c>head-&gt;extent (head, Y_AXIS)</c> — the GROB's extent.
    /// <para>
    /// ⚠️ THIS METHOD IS NOT A LINE-FOR-LINE PORT, and the licence for collapsing it is a
    /// MEASUREMENT rather than an algebraic identity. LilyPond's two steps read TWO DIFFERENT
    /// EXPRESSIONS for the head's box — the font's char dimensions on the way out, the grob's
    /// Y-extent on the way back — and they cancel only when those two agree. For a plain
    /// notehead they do, and that was measured, not assumed: probe
    /// notehead-stem-attachment.ly dumps the grob extent as ±0.545 against the font table's
    /// ±0.545, and the resulting stem-begin-position as the attachment point itself. So this
    /// returns the attachment point directly. ⇒ IF A HEAD EVER GETS A STENCIL EXTENT THAT IS
    /// NOT ITS FONT BOX (a styled head, a scaled stencil, a grob with a custom stencil), this
    /// collapse stops being valid and the two steps have to be spelled out. Lily# has ONE box
    /// per head today, which is why writing them out would read as a round trip to nowhere.
    /// </para>
    /// <para>
    /// ✔ MEASURED ON THE LILYPOND THIS CORPUS USES (2.26.0), probe
    /// notehead-stem-attachment.ly, session 85 — both heads, on the middle line where the head
    /// position contributes nothing, and again one space lower as the falsifier:
    /// <code>
    ///                 stem-attachment       Y-extent   stem-begin-position
    ///   black s2      0.341651376146789     ±0.545     −0.372400   (= 0.186200 × 2)
    ///   half  s1      0.475229357798165     ±0.545     −0.518000   (= 0.259000 × 2)
    ///   the same heads at staff position −2, stem down:  −0.6276 and −0.4820
    ///                                                    (= −2 + the offset, to 15 digits)
    /// </code>
    /// ⚠️ THIS METHOD HELD TWO SPELLINGS OF THAT ONE QUANTITY UNTIL THE PROBE ABOVE. It kept
    /// LilyPond's normalised attachment as a pair of constants (black 0.34147639283381404,
    /// half 0.4752405486932206) and put them back through our own box, which gave 0.372209268
    /// and 0.518012198 — near, and not the dumps. THE BOX WAS NEVER THE PROBLEM: ours is
    /// ±0.545 and so is LilyPond's. The constants were, and their own doc comment said why —
    /// they were "dumped on LilyPond 2.24.4", and 2.26.0 REBUILT Emmentaler. A number copied
    /// out of one release and read against another font is stale in a way no arithmetic can
    /// show; only asking the version in use can. Reading the font removes the vintage
    /// entirely — there is now nothing here to go stale when the bundled font moves.
    /// </para>
    /// <para>
    /// ⚠️ THE <c>dir *</c> BELOW IS A SECOND DEPARTURE, and it is measured too. LilyPond does
    /// not multiply by the direction: <c>get_stem_attachment</c> asks the font for a point PER
    /// DIRECTION (<c>fm-&gt;attachment_point (key, dir)</c>) and negates only when that lookup
    /// says <c>rotate</c> (note-head.cc:182-192), so a font is free to give a head a down
    /// attachment that is not the mirror of its up one. Lily#'s extracted table holds the UP
    /// point only, so a sign flip is all it CAN do. That it is the right answer for these two
    /// heads was measured rather than assumed — the probe reads both directions:
    /// <c>(1.0 . 0.341651376146789)</c> for the up stem against
    /// <c>(−1.0 . −0.341651376146789)</c> for the down, and the begin positions come out
    /// −2 + 0.3724 and 0 − 0.3724. ⇒ The limit is that it has been measured for
    /// <c>noteheads.s1</c> and <c>s2</c> and nothing else; a head style whose font disagrees
    /// would need the down point extracted.
    /// </para>
    /// <para>
    /// A CUE HEAD THEREFORE NEEDS NO SPECIAL CASE, only its own font: design 13's attachment
    /// is 0.150476, and at magstep(−4) that is LilyPond's 0.18958811988894286 (probe
    /// voice-boundary-spacing.ly section E (3)). Scaling design 20's 0.3724 would have given
    /// 0.234598 and been wrong — the head WIDTH is not a scale either.
    /// </para>
    /// </remarks>
    private static double StemBeginPosition(int headPosition, bool stemUp, int noteValue,
        MusicFontDesign? headFont = null)
    {
        var font = headFont ?? MusicFont.Current.DesignAt(0);
        int dir = stemUp ? 1 : -1;
        return headPosition
               + dir * GlyphMetrics.GetNoteheadStemAttachment(font, noteValue).Y * 2.0;
    }

    /// <summary>
    /// Unbeamed stem end in staff positions (+up), via the LilyPond stem-length
    /// rules (stem.cc internal_calc_stem_end_position).
    /// </summary>
    private static double StemEndPosition(int attachPos, bool stemUp, int noteValue,
        int staffPosition, bool isCue = false)
    {
        // StemCalculator works in the renderer's Y-down staff-space frame with
        // the staff middle at staffTopDown + 2; use middle = 0 → staffTopDown = −2.
        double attachY = -attachPos * 0.5;
        double endY = StemCalculator.CalculateStemEndY(
            attachY, stemUp, staffTopDown: -2.0,
            StemCalculator.GetDurationLog(noteValue), staffPosition,
            isCue ? EngravingDefaults.CueStemDetails : null);
        return -endY * 2.0;
    }

}
