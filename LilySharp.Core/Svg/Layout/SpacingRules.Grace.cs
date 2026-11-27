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
    /// Creates a spring for grace note spacing with tighter parameters.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-basic.cc:163-180 grace note spring
    /// LILYPOND-REF: scm/define-grobs.scm:1721 GraceSpacing
    /// Grace notes use: spacing-increment=0.8, shortest-duration-space=1.6,
    /// inverse_stretch_strength = increment / 2.0
    /// </remarks>
    public static Spring CreateGraceSpring(Fraction graceDuration,
                                            GraceSpacingParameters? graceParams = null,
                                            double? baseShortestDuration = null)
    {
        var gp = graceParams ?? GraceSpacingParameters.Default;

        double durationValue = graceDuration.ToDouble();
        if (durationValue <= 0)
            durationValue = gp.BaseShortestDuration;

        // LILYPOND-REF: lily/grace-spacing-engraver.cc — use per-group common shortest duration
        double bsd = baseShortestDuration ?? gp.BaseShortestDuration;

        // Same Gourlay formula as regular notes, but with grace parameters
        double ratio = durationValue / bsd;
        double spaceFactor = ratio < 1.0
            ? gp.ShortestDurationSpace + ratio - 1.0
            : gp.ShortestDurationSpace + Math.Log2(ratio);

        double idealDistance = spaceFactor * gp.SpacingIncrement;
        double minDistance = gp.SpacingIncrement;

        // LILYPOND-REF: spacing-basic.cc:174
        // inverse_stretch_strength = increment / 2.0 (more rigid than normal)
        double inverseStretchStrength = gp.SpacingIncrement / 2.0;

        return new Spring(idealDistance, minDistance, inverseStretchStrength);
    }

    /// <summary>
    /// Calculates the common shortest duration within a grace note group.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/grace-spacing-engraver.cc — common-shortest-duration per grace sequence
    /// Each grace group independently determines its base shortest duration,
    /// rather than using a global default. This ensures that a group of sixteenth
    /// grace notes spaces differently from a group of eighth grace notes.
    /// </remarks>
    public static double CalculateGraceGroupShortestDuration(
        ImmutableArray<GraceColumnInfo> notes)
    {
        double shortest = double.MaxValue;

        foreach (var note in notes)
        {
            // The MOMENT, dots included — see GraceColumnInfo.Length. LilyPond compares
            // grace_part_ moments here, and a dotted eighth is longer than a plain one.
            double dur = note.Length.ToDouble();
            if (dur > 0 && dur < shortest)
                shortest = dur;
        }

        // Fall back to default grace duration (eighth note)
        return shortest < double.MaxValue
            ? shortest
            : GraceSpacingParameters.Default.BaseShortestDuration;
    }

    /// <summary>
    /// Where a grace run's columns sit: an offset per grace from the run's FIRST column,
    /// plus the distance from the LAST grace column to the main note's column.
    /// </summary>
    /// <remarks>
    /// One object because the run is one chain: the reservation, the drawn heads and the
    /// beam quanter's x frame all have to read the same numbers. Until 2026-08-01 they read
    /// four different ones — see <see cref="GraceColumns"/>.
    /// <para>
    /// <c>Gaps</c>, one per column (the last is the gap to the main note), is what each gap
    /// gives under compression: its ROD and its inverse compress strength. Default for a
    /// run that stays rigid.
    /// </para>
    /// <para>
    /// <c>Wishes</c>, one per gap, is the Note_spacing wish the gap was floored from — its ideal
    /// and its minimum before <c>merge_springs</c>' headroom — so runs of several staves at one
    /// moment can be merged as LilyPond merges them (<see cref="SharedGraceChain"/>); NaN for a
    /// gap that is no plain wish (a spacer's, a breathing sign's). <c>Moments</c> is each column's
    /// grace time before the main note. Both default outside <see cref="GraceColumns"/>.
    /// </para>
    /// </remarks>
    internal readonly record struct GraceColumnLayout(
        ImmutableArray<double> Offsets, double ToMain,
        ImmutableArray<(double Rod, double InverseCompress)> Gaps = default,
        ImmutableArray<(double Ideal, double Min, double Base)> Wishes = default,
        ImmutableArray<Fraction> Moments = default,
        ImmutableArray<double> Shifts = default)
    {
        /// <summary>Column <paramref name="k"/>'s Note_collision shift right of its shared column
        /// (<see cref="GraceColumnInfo.CollisionShift"/>), already folded into the offsets; 0 when
        /// not recorded.</summary>
        public double Shift(int k) => Shifts.IsDefaultOrEmpty || k >= Shifts.Length ? 0.0 : Shifts[k];

        /// <summary>The natural length of gap <paramref name="k"/>.</summary>
        public double Gap(int k) => k + 1 < Offsets.Length ? Offsets[k + 1] - Offsets[k] : ToMain;

        /// <summary>First grace column → the main note's column.</summary>
        public double Span => (Offsets.IsDefaultOrEmpty ? 0 : Offsets[^1]) + ToMain;
    }

    /// <summary>
    /// A grace run's column positions, LilyPond's way: one spring per column, floored by the
    /// two columns' facing separation skylines.
    /// </summary>
    /// <remarks>
    /// <para>
    /// LilyPond has no grace-column WIDTH. Every gap of the run — including the last grace to
    /// the main note, which is not a junction of its own — is
    /// <c>max(ideal, min_dist + 0.3)</c>:
    /// </para>
    /// <list type="bullet">
    /// <item>LILYPOND-REF: lily/spacing-basic.cc:163-180 <c>Spacing_spanner::note_spacing</c> —
    ///   when <c>delta_t.grace_part_</c> is non-zero the spring's options come from the
    ///   GraceSpacing grob: <c>len = grace_opts.get_duration_space (delta_t.grace_part_)</c>.</item>
    /// <item>LILYPOND-REF: lily/spacing-options.cc:71-107 <c>Spacing_options::get_duration_space</c>
    ///   — the Gourlay formula, here with GraceSpacing's own parameters
    ///   (scm/define-grobs.scm:1721-1725: <c>shortest-duration-space</c> 1.6,
    ///   <c>spacing-increment</c> 0.8).</item>
    /// <item>LILYPOND-REF: scm/output-lib.scm:1403-1422 grace-spacing::calc-shortest-duration
    ///   — the ratio is taken against the
    ///   MINIMUM gap of the run's OWN columns, so a run of equal graces always has ratio 1
    ///   whatever the note value, and the ratio-below-1 branch is unreachable here.</item>
    /// <item>LILYPOND-REF: lily/note-spacing.cc:42-115 <c>Note_spacing::get_spacing</c> —
    ///   <c>ideal = base.ideal_distance () - increment + left_head_end</c>, where
    ///   <c>left_head_end</c> is the RIGHT edge of the left column's first note head measured
    ///   in that column, and <c>min_dist</c> is the facing skylines' distance.</item>
    /// <item>LILYPOND-REF: lily/spring.cc:103-129 <c>merge_springs</c>, :122 — the
    ///   <see cref="SpringHeadroom"/> above the minimum, applied even to a single wish
    ///   (lily/spacing-spanner.cc:392-393).</item>
    /// </list>
    /// <para>
    /// MEASURED (audit/lp-geometry/probes/grace-column-width.ly, 14 books, ledger
    /// <c>grace.column.*</c>): the corpus texture reads the FLOOR, not the spring —
    /// 1.6*0.8 - 0.8 + 0.917939 = 1.397939 against a floor of 0.917939 + 0.1 + 0.1 + 0.3 =
    /// 1.417939, and LilyPond draws 1.417939. Only a run with mixed durations gets far
    /// enough above the floor to read the ideal (2.197939 for the eighth of a run whose
    /// minimum is a sixteenth), which is why the mixed books are in the ledger.
    /// </para>
    /// </remarks>
    internal static GraceColumnLayout GraceColumns(
        ImmutableArray<GraceColumnInfo> notes, MusicItem? mainItem,
        GraceSpacingParameters? graceParams = null)
    {
        if (notes.IsDefaultOrEmpty)
            return new GraceColumnLayout(ImmutableArray<double>.Empty, 0);

        var gp = graceParams ?? GraceSpacingParameters.Default;
        double dtMin = CalculateGraceGroupShortestDuration(notes);
        // The beam covers the run's leading COLUMNS and stops at the first rest, so whether a
        // column carries a flag — which is ink in its own RIGHT skyline — is a per-column
        // question. THE gate is GraceNoteEngraver.BeamedPrefix, the same sentence
        // QuantGraceBeam, .Dots and the renderer's DrawGraceStemsAndBeam read, so a column
        // cannot be beamed for one of them and flagged for another (it was spelt three ways
        // until session 299 wrote a fourth, and was run-wide until session 308 measured that
        // LilyPond beams only the prefix).
        int beamedPrefix = GraceNoteEngraver.BeamedPrefix(notes);

        // Per gap (the last is the gap to the main note): its natural length, its rod and its
        // inverse compress strength — gathered first, because the column DECORATIONS (a chord
        // symbol's name chain, a diagram's box; session 964) rod gaps the loop has already
        // priced, and the offsets are summed once those rods are in.
        var gapLengths = new double[notes.Length];
        var rods = new double[notes.Length];
        var compresses = new double[notes.Length];
        var wishes = new (double Ideal, double Min, double Base)[notes.Length];
        for (int i = 0; i < notes.Length; i++)
        {
            bool beamed = i < beamedPrefix;
            GraceColumnInfo? next = i + 1 < notes.Length ? notes[i + 1] : null;
            bool nextBeamed = i + 1 < beamedPrefix;
            double minDistance, rod, correction;
            if (notes[i].TabDigitHalfWidth > 0 && (next is { } tn ? !tn.IsRest : mainItem is not null))
            {
                // A TAB-ONLY run (GraceColumnInfo.TabDigitHalfWidth): the columns are fret
                // digits, drawn centred TabGraceHeadCenterOffset right of the column's X, with no
                // stem — LilyPond's TabStaff stems are invisible, so stem_dir_correction returns
                // before any branch (lily/note-spacing.cc:248-249 Stem::is_invisible). The floor is
                // the two digits' boxes on one row (⒝: the digits' strings are not read), the main
                // note's digit centred TabHeadCenterOffset right of its column (one digit wide: ⒝ a
                // two-digit main fret reaches further left).
                // LILYPOND-REF: lily/note-spacing.cc:42-115 Note_spacing::get_spacing — left_head_end is the digit's right edge.
                double mainLeft = next is { } ng
                    ? ng.TabDigitHalfWidth - EngravingDefaults.TabGraceHeadCenterOffset
                    : TabConstants.FretGlyphWidthAtDefault(notes[i].TabStringCount, "0") / 2.0 - EngravingDefaults.TabHeadCenterOffset;
                minDistance = EngravingDefaults.TabGraceHeadCenterOffset + notes[i].TabDigitHalfWidth + DefaultExtraSpacingWidth
                              + mainLeft + DefaultExtraSpacingWidth;
                rod = minDistance + SeparationRodPadding;
                correction = 0;
            }
            else if (!notes[i].IsRest && (next is { } n ? !n.IsRest : mainItem is not null))
            {
                // Two sounding columns: LilyPond's own Note_spacing pair — the skylines' distance
                // for the minimum (a grace and its neighbour at different heights need not meet)
                // and the optical stem correction on the ideal. MEASURED (Lab sessions/p728/first):
                // 1.147939 / 1.647939 / 1.726510 where the flat reaches gave 1.417939 to all three.
                // LILYPOND-REF: lily/note-spacing.cc:78-83 Note_spacing::get_spacing — the minimum; :111 the correction.
                // …as the PAPER column holds them: a column of a staff column shared by voices
                // (GraceColumnInfo.Companions) brings every voice's column with it, each at its
                // Note_collision shift, and the main column every voice's main note.
                (minDistance, rod) = SkylineFloorPair(
                    MergedGraceWishSkyline(notes[i], beamed, HorizontalDirection.Right),
                    next is { } nc
                        ? MergedGraceWishSkyline(nc, nextBeamed, HorizontalDirection.Left)
                        : MergedMainLeftSkyline(notes[i], mainItem!));
                correction = GraceStemCorrection(notes[i], beamed, next, nextBeamed, mainItem,
                    NoteSpacingParameters.Default, gp.SpacingIncrement);
            }
            else
            {
                // A REST on either side keeps the flat reaches (GraceColumnRightReach's remarks
                // carry its glyph and the spacer's measured width) and no stem correction.
                double rightReach = GraceColumnRightReach(notes[i], beamed);
                double leftReach = next is { } nr
                    ? GraceColumnLeftReach(nr)
                    : MainColumnLeftReach(mainItem);
                minDistance = rightReach + leftReach;
                rod = minDistance + SeparationRodPadding;
                correction = 0;
            }
            double dotRod = GraceDotRod(notes[i], beamed, next, mainItem);
            double ideal = GraceIdeal(notes[i], dtMin, gp, correction);
            // The companions' wishes — one Note_spacing per voice's note column — average into
            // the merged spring's ideal with this one's; the floor is the merged skylines'.
            // LILYPOND-REF: lily/spring.cc:103-129 merge_springs — the average distance, the
            //   largest minimum; lily/spacing-spanner.cc:380-393 — one wish per note column.
            if (!notes[i].Companions.IsDefaultOrEmpty && !notes[i].IsRest)
                ideal = AveragedWithCompanions(ideal, notes[i], next, nextBeamed, mainItem, dtMin, gp);
            double gap = Math.Max(GraceColumnGapOfIdeal(ideal, minDistance), dotRod);
            wishes[i] = (ideal, minDistance, CreateGraceSpring(notes[i].Length, gp, dtMin).IdealDistance);
            rod = Math.Max(rod, dotRod);
            // A slur from this column to the next (or out to the main note) rods the two
            // columns the Slur's minimum-length apart — the rule SlurPairRod states for the
            // main grid. MEASURED (2.26.0, Lab sessions/p727/span/inner.ly): 1.5 with the slur,
            // the 1.417939 floor without it.
            // LILYPOND-REF: lily/spanner.cc:429-473 set_spacing_rods — minimum-length between the bound columns.
            bool nextEndsSlur = i + 1 < notes.Length
                ? notes[i + 1].SlurEnd
                : mainItem is not null
                  && Collector.SlurDetector.TryGetSlurFlags(mainItem, out _, out bool mainEnd) && mainEnd;
            // The PHRASING slur's minimum-length rods its two columns the same way (session 926).
            // MEASURED (2.26.0, probes/grace-phrasing.ly PHD): `\grace { d16\( e16\) }` stands its
            // two heads 1.5 apart. LILYPOND-REF: scm/define-grobs.scm PhrasingSlur — (minimum-length . 1.5), the Slur's own value.
            bool nextEndsPhrasing = i + 1 < notes.Length
                ? notes[i + 1].PhrasingSlurEnd
                : mainItem is { HasPhrasingSlurEnd: true };
            if ((notes[i].SlurStart && nextEndsSlur) || (notes[i].PhrasingSlurStart && nextEndsPhrasing))
            {
                gap = Math.Max(gap, SlurScoringProblem.MinimumLengthSpaces);
                rod = Math.Max(rod, SlurScoringProblem.MinimumLengthSpaces);
            }
            // Under compression the gap closes to its rod at the grace spring's own compress
            // strength — Spring (len, increment) defaults it to len - increment, and neither
            // Note_spacing nor merge_springs (one wish) changes it. MEASURED (2.26.0, Lab
            // sessions/p732/compress, ledger grace.compress.*): 1.417939 -> 1.217939 = the
            // padding-free skyline 1.117939 + 0.1.
            // LILYPOND-REF: lily/spring.cc:204-210 set_default_compress_strength — ideal - min, run by the constructor:
            // LILYPOND-REF: lily/spacing-basic.cc:163-175 Spacing_spanner::note_spacing — ret = Spring (len, min) in the grace branch.
            // LILYPOND-REF: lily/spacing-spanner.cc:228-297 set_column_rods — the rod, padding + skyline distance.
            double inverseCompress = Math.Max(0.0,
                CreateGraceSpring(notes[i].Length, gp, dtMin).IdealDistance - gp.SpacingIncrement);
            // An AFTERGRACE's last gap (session 940): the run's main column is the closing
            // spacer's — LilyPond's EMPTY musical column at the grace's main moment — which holds
            // no note, so no Note_spacing wish reaches it: the gap is the bare grace spring, its
            // minimum dropped to 0 (lily/spacing-spanner.cc:380-391 musical_column_spacing, no
            // wishes and a musical right column), and the column's empty extent puts no rod on it.
            // MEASURED (2.26.0, Lab sessions/p940/lp/ag.ly P1/P2): the last grace -> that column
            // 1.28 = 1.6 x 0.8, where the Note_spacing pair would give 1.938627.
            // LILYPOND-REF: lily/spacing-basic.cc:163-175 Spacing_spanner::note_spacing — the grace branch, Spring (len, increment).
            // A SPACER inside the run (session 942) is such a column too, on either side: no wish
            // leaves it and none reaches it (its note column holds nothing), so the gap into it
            // and the gap out of it are both the bare grace spring of their left column.
            // MEASURED (2.26.0, Lab sessions/p942/lp/sp.ly, sp2.ly): `\grace { d16 s16 e16 }` d -> e
            // 2.56 = 1.28 + 1.28 (Lily# drew 3.34 off the spacer's invented width); `{ d16 s8 e16 }`
            // 1.28 + 2.08; `{ d16 s16 } e4` d -> main 2.56. A LEADING spacer's gap out is the same,
            // and the approach into it is the bare duration spring x 0.8 (session 943,
            // SpacingRules.LeadingGraceOpensOnSpacer).
            if ((i + 1 == notes.Length && mainItem is RestItem { IsSpacer: true, LeadingGrace.IsDefaultOrEmpty: false })
                || notes[i].IsSpacer || next is { IsSpacer: true })
            {
                gap = CreateGraceSpring(notes[i].Length, gp, dtMin).IdealDistance;
                rod = 0.0;
                wishes[i] = (double.NaN, double.NaN, double.NaN);
            }
            // A breathing sign between this column and the next (session 936) stands in a column
            // of its own there: the gap is the two springs in series, grace → sign and sign →
            // next grace (InnerBreathSprings), each at its own length.
            if (InnerBreathSprings(notes, i, mainItem) is { } breath)
            {
                gap = breath.Into.IdealDistance + breath.Out.IdealDistance;
                // ⒝ UNDER COMPRESSION the pair closes as ONE gap — its rods and compress
                // strengths summed — where LilyPond closes each part to its own rod; at force
                // 0 and stretched (the sign's spring is fixed-space: it does not stretch) the
                // lengths are LilyPond's.
                // A grace whose ink never reaches the sign's height (a caesura at the top line over
                // a low grace) has no rod into it — the skylines' distance is −∞ — and the gap's
                // floor there is the spring's own minimum. Summed as −∞ it emptied the whole rod,
                // so a compressed line could close the run without end and its beam quanted NaN.
                rod = Math.Max(breath.IntoRod, breath.Into.MinDistance) + Math.Max(breath.OutRod, breath.Out.MinDistance);
                inverseCompress = breath.Into.InverseCompressStrength + breath.Out.InverseCompressStrength;
                wishes[i] = (double.NaN, double.NaN, double.NaN);
            }
            gapLengths[i] = gap;
            rods[i] = rod;
            compresses[i] = inverseCompress;
        }
        ApplyChordNameChain(notes, gapLengths, rods);
        ApplyDiagramRods(notes, mainItem, beamedPrefix, gapLengths, rods);

        // The chain runs between the SHARED columns; a column of a staff column shared by voices
        // is drawn its CollisionShift right of its shared column (Note_collision), and that is
        // folded in here — the first column's own shift sets the run's x, the last one's comes
        // off the gap to the main note — so every reader of the run's offsets (the placement,
        // the beam quanter, the published column X's, the reservation) draws the shifted column.
        var offsets = ImmutableArray.CreateBuilder<double>(notes.Length);
        var gaps = ImmutableArray.CreateBuilder<(double Rod, double InverseCompress)>(notes.Length);
        var moments = new Fraction[notes.Length];
        var tail = Fraction.Zero;
        for (int i = notes.Length - 1; i >= 0; i--)
            moments[i] = tail += notes[i].Length;
        double x = 0, toMain = 0;
        double firstShift = notes[0].CollisionShift;
        for (int i = 0; i < notes.Length; i++)
        {
            offsets.Add(x + notes[i].CollisionShift - firstShift);
            gaps.Add((Math.Min(rods[i], gapLengths[i]), compresses[i]));
            if (i + 1 < notes.Length) x += gapLengths[i]; else toMain = gapLengths[i] - notes[i].CollisionShift;
        }
        return new GraceColumnLayout(offsets.ToImmutable(), toMain, gaps.MoveToImmutable(),
            ImmutableArray.Create(wishes), ImmutableArray.Create(moments),
            notes.Select(c => c.CollisionShift).ToImmutableArray());
    }

    /// <summary>
    /// The ONE column chain of the grace runs that stand at one moment in several staves — the
    /// grace columns are paper columns, shared by every staff, so a column at a grace moment
    /// holds every run's column at that moment, and each pair of neighbouring columns is one
    /// spring merged from the wishes of the runs that have a column at both ends. Null when
    /// fewer than two runs stand here, or when a pair is one this does not merge (no run spans
    /// it, a gap that is no plain wish, a run whose columns a voice collision shifts) — the
    /// widest run then stands for all, as before.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:336-393 musical_column_spacing — every wish whose
    ///   right item is in the pair's right column, merged by merge_springs.
    /// LILYPOND-REF: lily/spring.cc:103-129 merge_springs — the average ideal, the largest
    ///   minimum, the ideal floored at that minimum + 0.3.
    /// LILYPOND-REF: lily/spacing-basic.cc:163-180 note_spacing, the grace branch, and
    ///   scm/output-lib.scm:1403-1422 grace-spacing::calc-shortest-duration — the base spring
    ///   every wish over a pair is built on (note-spacing.cc:77) comes from the moment's ONE
    ///   GraceSpacing (a Score-level grob), whose shortest is the shortest step between its
    ///   columns, whichever staff they come from; so each run's wish is re-based on that spring.
    /// A gap a run widened past its own wish (a dot's rod, a slur's minimum length, a chord
    /// name) keeps that floor: a rod over the pair holds whatever the spring says.
    /// MEASURED (2.26.0, Lab sessions/p1393/m): <c>grace { g''16 }</c> over <c>grace { f16 }</c>
    ///   stand in one column 1.938 before the main notes — the treble's wish, 1.814 the bass's
    ///   alone (s6); an eighth grace over two sixteenths stands at the first sixteenth's column
    ///   (s8); <c>grace { g''8 a''8 }</c> over <c>grace { f8 e16 d16 }</c> stands its eighths
    ///   2.198 apart in both staves — the sixteenth the shortest of the shared columns (s11),
    ///   where the treble's own run is 1.418.
    /// </remarks>
    internal static GraceColumnLayout? SharedGraceChain(in ItemColumn items)
    {
        List<GraceColumnLayout>? runs = null;
        List<ImmutableArray<GraceColumnInfo>>? runColumns = null;
        for (int i = 0; i < items.Count; i++)
        {
            var grace = GraceNotesOf(items[i]);
            if (grace.IsDefaultOrEmpty)
                continue;
            (runs ??= new()).Add(GraceColumns(grace, items[i]));
            (runColumns ??= new()).Add(grace);
        }
        if (runs is null || runs.Count < 2)
            return null;

        // The columns: every run's moments, earliest (longest tail) first.
        var union = new SortedSet<Fraction>(Comparer<Fraction>.Create((a, b) => b.CompareTo(a)));
        foreach (var r in runs)
            foreach (var mo in r.Moments)
                union.Add(mo);
        var columns = union.ToArray();
        int n = columns.Length;
        // The one GraceSpacing of the moment: its shortest is the shortest step between ANY two
        // of the shared columns, so every staff's wish over a pair stands on the same base spring.
        var gp = GraceSpacingParameters.Default;
        var steps = new Fraction[n];
        double shortest = double.MaxValue;
        for (int u = 0; u < n; u++)
        {
            steps[u] = u + 1 < n ? columns[u] - columns[u + 1] : columns[u];
            if (steps[u].ToDouble() > 0)
                shortest = Math.Min(shortest, steps[u].ToDouble());
        }
        if (shortest == double.MaxValue)
            return null;
        var gapLengths = new double[n];
        var rods = new double[n];
        var compresses = new double[n];
        var wishes = new (double Ideal, double Min, double Base)[n];
        for (int u = 0; u < n; u++)
        {
            Fraction? right = u + 1 < n ? columns[u + 1] : null;
            double sharedBase = CreateGraceSpring(steps[u], gp, shortest).IdealDistance;
            double idealSum = 0, min = double.NegativeInfinity, floor = double.NegativeInfinity;
            double rod = double.NegativeInfinity;
            int count = 0;
            for (int ri = 0; ri < runs.Count; ri++)
            {
                var r = runs[ri];
                var rc = runColumns![ri];
                int k = r.Moments.IndexOf(columns[u]);
                // A SPACER column holds no note: no wish leaves it, and the wish before it
                // reaches the next NOTE column (lily/note-spacing-engraver.cc — a skip makes no
                // note column, so no spacing item), so it takes part in no pair here.
                if (k < 0 || rc[k].IsSpacer)
                    continue;
                int next = k + 1;
                while (next < rc.Length && rc[next].IsSpacer)
                    next++;
                Fraction? theirRight = next < r.Moments.Length ? r.Moments[next] : null;
                if (theirRight != right)
                    continue;   // its wish reaches a later column, not this pair's
                var (ideal, wishMin, ownBase) = r.Wishes[k];
                if (double.IsNaN(ideal) || next != k + 1)
                    return null;
                // The gap between the SHARED columns: the run's offsets carry each column's
                // Note_collision shift (GraceColumns folds it in), which comes off again here.
                double gap = r.Gap(k) + r.Shift(k) - (k + 1 < r.Offsets.Length ? r.Shift(k + 1) : 0.0);
                // The wish as its run priced it, on the run's own base spring; re-based.
                idealSum += ideal - ownBase + sharedBase;
                min = Math.Max(min, wishMin);
                if (gap > GraceColumnGapOfIdeal(ideal, wishMin) + 1e-9)
                    floor = Math.Max(floor, gap);
                rod = Math.Max(rod, r.Gaps[k].Rod);
                count++;
            }
            if (count == 0)
            {
                // No run has a column at both ends (every wish from the left column reaches a
                // later one): the bare base spring, its minimum 0, and no rod — the two columns'
                // heads stand in different staves.
                // LILYPOND-REF: lily/spacing-spanner.cc:380-391 musical_column_spacing — no wishes: set_min_distance (0.0).
                // MEASURED (2.26.0, Lab sessions/p1394/m v5, v7): `grace { g''4 }` over
                // `grace { f16 e16 }` stands f 2.080 after g'' (the eighth's base spring), and
                // `grace { g''8 a''8 }` over `grace { f16 }` stands f 1.280 after a''.
                wishes[u] = (sharedBase, 0.0, sharedBase);
                gapLengths[u] = sharedBase;
                rods[u] = 0.0;
                compresses[u] = Math.Max(0.0, sharedBase - gp.SpacingIncrement);
                continue;
            }
            wishes[u] = (idealSum / count, min, sharedBase);
            gapLengths[u] = Math.Max(GraceColumnGapOfIdeal(idealSum / count, min), floor);
            rods[u] = rod;
            // LILYPOND-REF: lily/spring.cc:204-210 set_default_compress_strength — the base spring's ideal - min.
            compresses[u] = Math.Max(0.0, sharedBase - gp.SpacingIncrement);
        }
        var offsets = ImmutableArray.CreateBuilder<double>(n);
        var gaps = ImmutableArray.CreateBuilder<(double Rod, double InverseCompress)>(n);
        double x = 0;
        for (int u = 0; u < n; u++)
        {
            offsets.Add(x);
            gaps.Add((Math.Min(rods[u], gapLengths[u]), compresses[u]));
            if (u + 1 < n) x += gapLengths[u];
        }
        return new GraceColumnLayout(offsets.MoveToImmutable(), gapLengths[n - 1], gaps.MoveToImmutable(),
            ImmutableArray.Create(wishes), ImmutableArray.Create(columns));
    }

    /// <summary>
    /// One run's own columns read off the shared chain of its moment
    /// (<see cref="SharedGraceChain"/>): each column where the chain's column at its grace moment
    /// stands, offsets from the run's first. Null when a column of the run is not in the chain.
    /// </summary>
    internal static GraceColumnLayout? RunOnSharedChain(GraceColumnLayout shared, ImmutableArray<GraceColumnInfo> run)
    {
        if (run.IsDefaultOrEmpty || shared.Moments.IsDefaultOrEmpty || shared.Offsets.Length != shared.Moments.Length)
            return null;
        var at = new int[run.Length];
        var tail = Fraction.Zero;
        for (int k = run.Length - 1; k >= 0; k--)
        {
            tail += run[k].Length;
            at[k] = shared.Moments.IndexOf(tail);
            if (at[k] < 0)
                return null;
        }
        double first = shared.Offsets[at[0]] + run[0].CollisionShift;   // the run's x is its first column as drawn
        var offsets = ImmutableArray.CreateBuilder<double>(run.Length);
        var gaps = ImmutableArray.CreateBuilder<(double Rod, double InverseCompress)>(run.Length);
        for (int k = 0; k < run.Length; k++)
        {
            // …and each column drawn its own shift right of the shared column.
            // LILYPOND-REF: lily/note-collision.cc:424-468 calc_positioning_done — the shift within the paper column.
            offsets.Add(shared.Offsets[at[k]] + run[k].CollisionShift - first);
            int end = k + 1 < run.Length ? at[k + 1] : shared.Offsets.Length;
            double rod = 0, compress = 0;
            for (int j = at[k]; j < end; j++)
                if (!shared.Gaps.IsDefaultOrEmpty)
                {
                    rod += shared.Gaps[j].Rod;
                    compress += shared.Gaps[j].InverseCompress;
                }
            gaps.Add((rod, compress));
        }
        double toMain = shared.Span - shared.Offsets[at[^1]] - run[^1].CollisionShift;
        return new GraceColumnLayout(offsets.MoveToImmutable(), toMain,
            shared.Gaps.IsDefaultOrEmpty ? default : gaps.MoveToImmutable());
    }

    /// <summary>
    /// A grace column's wish skyline as the PAPER column holds it: the column's own and, for a
    /// column of a staff column shared by voices (<see cref="GraceColumnInfo.Companions"/>),
    /// every companion's, each standing at its own <see cref="GraceColumnInfo.CollisionShift"/>.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:228-297 set_column_rods; lily/note-spacing.cc:78-83 get_spacing
    ///   — the skylines are the paper column's (Separation_item over every grob of it, whichever
    ///   voice's), and the grace column IS one paper column for the voices.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1115/v1): <c>grace { d'16 }</c> over
    ///   <c>grace { g16 }</c> — the d' needs 1.939 before the main note and the g alone 1.418;
    ///   both stand at 1.939.
    /// </remarks>
    private static HorizontalSkyline MergedGraceWishSkyline(
        GraceColumnInfo column, bool beamed, HorizontalDirection direction)
    {
        var sky = ItemSkylineFactory.CreateGraceWishSkyline(column, beamed, direction, column.CollisionShift);
        if (!column.Companions.IsDefaultOrEmpty)
            foreach (var c in column.Companions)
                sky.Merge(ItemSkylineFactory.CreateGraceWishSkyline(c.Column, c.Beamed, direction, c.Column.CollisionShift));
        return sky;
    }

    /// <summary>The main column's left wish skyline as the paper column holds it: this voice's
    /// main item and, through the run's last column's companions, the other voices' main items
    /// at that moment (<see cref="GraceCompanion.MainItem"/>).</summary>
    private static HorizontalSkyline MergedMainLeftSkyline(GraceColumnInfo last, MusicItem mainItem)
    {
        var sky = ItemSkylineFactory.SharedWishLeftSkylineAtColumn(mainItem, 0.0, 0.0);
        if (!last.Companions.IsDefaultOrEmpty)
            foreach (var c in last.Companions)
                if (c.MainItem is { } theirs)
                    sky.Merge(ItemSkylineFactory.SharedWishLeftSkylineAtColumn(theirs, 0.0, 0.0));
        return sky;
    }

    /// <summary>
    /// The merged spring's ideal over a shared column: the average of this column's wish and each
    /// companion's — every voice's Note_spacing wish, with its own stem correction against ITS
    /// next column (the companion of this run's next column from the same voice, else its main
    /// note), over the one floor the merged skylines gave.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/spring.cc:103-129 merge_springs — <c>avg_distance /= springs.size ()</c>.</remarks>
    private static double AveragedWithCompanions(double ideal, GraceColumnInfo column,
        GraceColumnInfo? next, bool nextBeamed, MusicItem? mainItem, double dtMin, GraceSpacingParameters gp)
    {
        double sum = ideal;
        int count = 1;
        foreach (var c in column.Companions)
        {
            if (c.Column.IsRest)
                continue;
            GraceColumnInfo? theirNext = null;
            bool theirNextBeamed = false;
            if (next is { } nx && !nx.Companions.IsDefaultOrEmpty)
                foreach (var cn in nx.Companions)
                    if (cn.VoiceIndex == c.VoiceIndex)
                    {
                        theirNext = cn.Column;
                        theirNextBeamed = cn.Beamed;
                        break;
                    }
            // A companion whose wish reaches ANOTHER column than this run's next one takes no part
            // in this pair: its next column is later (we go on, it does not stand at our next
            // moment) or earlier (we end on the main note, its run goes on). LilyPond counts a wish
            // only when its right column is the pair's.
            // LILYPOND-REF: lily/spacing-spanner.cc:350-364 musical_column_spacing — found_matching_column.
            // MEASURED (2.26.0, Lab sessions/p1394/m v9): `grace { g''8 a''8 }` over a later
            // `grace { f'16 e'16 }` in one staff stands f' → e' 1.418 apart; with a''8's wish to
            // its main note averaged in, Lily# stood them 1.673.
            if (next is not null ? theirNext is null : c.MainItem is null)
                continue;
            var theirMain = theirNext is null ? (c.MainItem ?? mainItem) : null;
            double correction = GraceStemCorrection(c.Column, c.Beamed, theirNext, theirNextBeamed, theirMain,
                NoteSpacingParameters.Default, gp.SpacingIncrement);
            sum += GraceIdeal(c.Column, dtMin, gp, correction);
            count++;
        }
        return sum / count;
    }

    /// <summary>
    /// The CHORD SYMBOLS on a run's columns (session 964): LilyPond's ChordName rods, name to
    /// name — a named column stands its symbol's width + 0.5 + 0.5 + 0.1 before the next NAMED
    /// column, a grace column's or the main note's (<see cref="GraceColumnInfo.MainHasChordName"/>),
    /// across any unnamed column between them. A deficit is split evenly over the gaps it
    /// spans — LilyPond's rod over several springs of one strength stretches each the same.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:837-855 ChordName extra-spacing-width (-0.5 . 0.5);
    ///   lily/spacing-spanner.cc:228-297 set_column_rods — the rod reaches every earlier column
    ///   whose box still meets it, grace columns among them, plus the column padding 0.1.
    /// MEASURED (2.26.0, Lab sessions/p964/lp/probe.ly): `c4 \grace { d8 } e4` with names C, D, E
    ///   stands the grace 2.977882 = 1.877882 (C) + 1.1 past c's head and e 2.977882 past the
    ///   grace (GCA); with no name on the grace the gaps are the bare 2.401796 / 1.938627
    ///   (GCB); a wide C♯m7 on the grace holds e 7.352762 off (GCC); the second of two graces
    ///   named stands its D 2.977882 before e while the first keeps the bare gap (GCD); a name
    ///   on the grace alone (GCG) leaves the grace → e gap bare and rods only to the next name.
    /// ⒝ The symbol's width is read in the bundled faces (<see cref="Rendering.ScoreTextMetrics.Bundled"/>):
    ///   the run's placement and its spacing share this one reading and neither is handed the
    ///   score's fonts, as the tab digits' (TabConstants.FretGlyphWidthAtDefault). A score whose
    ///   <c>fonts { }</c> restyle the chord face prices the default's width here.
    /// </remarks>
    private static void ApplyChordNameChain(ImmutableArray<GraceColumnInfo> notes, double[] gapLengths, double[] rods)
    {
        int n = notes.Length;
        for (int i = 0; i < n; i++)
        {
            if (notes[i].ChordName is not { } symbol)
                continue;
            int j = -1;
            for (int k = i + 1; k < n && j < 0; k++)
                if (notes[k].ChordName != null)
                    j = k;
            if (j < 0 && notes[i].MainHasChordName)
                j = n;
            if (j < 0)
                continue;
            double needed = ChordNameEngraver.FootprintWidth(Rendering.ScoreTextMetrics.Bundled, symbol)
                            + 2 * ChordNameExtraSpacingWidth + SeparationRodPadding;
            double natural = 0, rod = 0;
            for (int k = i; k < j; k++)
            {
                natural += gapLengths[k];
                rod += rods[k];
            }
            int gapsSpanned = j - i;
            if (natural < needed)
            {
                double each = (needed - natural) / gapsSpanned;
                for (int k = i; k < j; k++)
                    gapLengths[k] += each;
            }
            if (rod < needed)
            {
                double each = (needed - rod) / gapsSpanned;
                for (int k = i; k < j; k++)
                    rods[k] += each;
            }
        }
    }

    /// <summary>
    /// The CHORD DIAGRAMS on a run's columns (session 964): Lily#'s own side-by-side rule
    /// (<see cref="ApplyFretFrameSpacing"/>, LilyPond's <c>\textLengthOn</c>) rods a column's
    /// diagram box against the column before it and the column after it — a grace's or the
    /// main note's — the box's height being unbounded.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: the owner's decision of session 646 (diagrams side by side, the bar
    ///   widening), carried into the run as the twin's <c>\textLengthOn</c> carries it.
    ///   departs from: LilyPond's default, which lets a TextScript overhang its neighbours.
    ///   goes away when: never (the owner's rule).
    ///   observed by: GraceChordNameAndDiagramTests (ADiagramOnAGrace_RodsTheRunsNeighbours),
    ///   ledger diagram.grace.textlength.*.
    /// MEASURED (2.26.0 with \textLengthOn, Lab sessions/p964/lp/probe3.ly GDD/GDF): the
    ///   grid's left edge stands 0.2 past the previous head's right (its 0.1 extra-spacing-width
    ///   plus the column padding 0.1), and the next head 0.6 past the grid's right (0.4 + 0.1 +
    ///   0.1) — on a grace column exactly as on a full-size one (session 835's 4.542).
    /// ⒝ The box is measured in the bundled faces, as the name chain's width is.
    /// </remarks>
    private static void ApplyDiagramRods(ImmutableArray<GraceColumnInfo> notes, MusicItem? mainItem,
        int beamedPrefix, double[] gapLengths, double[] rods)
    {
        int n = notes.Length;
        for (int i = 0; i < n; i++)
        {
            if (notes[i].FrameSpec is not { } spec)
                continue;
            var box = FretFrameGeometry.Box(spec, Rendering.ScoreTextMetrics.Bundled);
            double centre = FretFrameGeometry.GridCentreFromColumnOrigin(box);
            double leftReach = -(centre + box.Left);
            double rightReach = centre + box.Right + TextLengthRightExtra;
            if (i > 0)
            {
                double before = GraceColumnRightReach(notes[i - 1], i - 1 < beamedPrefix)
                                + SeparationRodPadding + leftReach;
                gapLengths[i - 1] = Math.Max(gapLengths[i - 1], before);
                rods[i - 1] = Math.Max(rods[i - 1], before);
            }
            double after = rightReach + SeparationRodPadding
                           + (i + 1 < n ? GraceColumnLeftReach(notes[i + 1]) : MainColumnLeftReach(mainItem));
            gapLengths[i] = Math.Max(gapLengths[i], after);
            rods[i] = Math.Max(rods[i], after);
        }
    }

    /// <summary>
    /// Where the grace column standing as item <paramref name="itemIndex"/> of
    /// <paramref name="measure"/> belongs: the index of the item its run hangs off (the main
    /// note, or an afterGrace's closing spacer — the item whose <c>LeadingGrace</c> is the run)
    /// and the column's index in that run; null when the item is no grace column of a run.
    /// </summary>
    /// <remarks>
    /// Read off the ITEMS alone, so that a reader holding only a voice's measures — the chord
    /// name and figured bass engravers, the spacing's symbol pricing — can find a grace column
    /// without the score-level groups: the run's columns are the note, chord and rest items in
    /// grace time between the run's first and its anchor, in order (DeriveGraceColumns reads
    /// them the same way).
    /// </remarks>
    internal static (int AnchorIndex, int Column)? LeadingGraceColumnOf(Measure measure, int itemIndex)
    {
        var items = measure.Items;
        if (itemIndex < 0 || itemIndex >= items.Length || !items[itemIndex].GraceTime)
            return null;
        // The anchor: the next sounding column out of grace time. A breathing sign the body
        // ends on, or a clef / key / meter written after the run, stands between the two and
        // is no column of either (GraceBodySupport.CarriedBreath; MeasureBuilder's
        // WrittenAfterGrace).
        int anchor = itemIndex + 1;
        while (anchor < items.Length && (items[anchor].GraceTime || !IsColumnItem(items[anchor])))
            anchor++;
        if (anchor >= items.Length)
            return null;
        var run = GraceNotesOf(items[anchor]);
        if (run.IsDefaultOrEmpty)
            return null;
        // The run's columns are the grace items before the anchor, counted back to the first
        // sounding column out of grace time.
        int fromEnd = -1;
        for (int i = anchor - 1; i >= 0; i--)
        {
            if (!items[i].GraceTime)
            {
                if (IsColumnItem(items[i]))
                    break;
                continue;
            }
            if (!IsColumnItem(items[i]))
                continue;
            fromEnd++;
            if (i == itemIndex)
                return fromEnd < run.Length ? (anchor, run.Length - 1 - fromEnd) : null;
        }
        return null;

        static bool IsColumnItem(MusicItem item) => item is NoteItem or ChordItem or RestItem;
    }

    /// <summary>
    /// Where a symbol on a grace column stands in its run (session 964): the column's index,
    /// the run's column count, and the natural distance from the column to the one the run
    /// hangs off — the run's span less the column's offset (<see cref="GraceColumns"/> at
    /// force 0). What the timing-column spacing reads to price the symbol
    /// (<see cref="ApplyChordRowSpacing"/>, <see cref="ApplyFretFrameSpacing"/>): the run's
    /// springs are the parts of the series spring into its main column, part 0 the approach
    /// and part k + 1 the gap after column k.
    /// </summary>
    internal readonly record struct GraceSymbolPlace(int Column, int Columns, double ToMain);

    /// <summary>
    /// The <see cref="GraceSymbolPlace"/> of the grace column standing as item
    /// <paramref name="itemIndex"/> of measure <paramref name="measureIndex"/>, or null when the
    /// item is no grace column of a run.
    /// </summary>
    internal static GraceSymbolPlace? LeadingGraceColumnPlace(ImmutableArray<Measure> measures, int measureIndex, int itemIndex)
    {
        if (measures.IsDefault || measureIndex < 0 || measureIndex >= measures.Length)
            return null;
        var measure = measures[measureIndex];
        if (LeadingGraceColumnOf(measure, itemIndex) is not { } at)
            return null;
        var anchorItem = measure.Items[at.AnchorIndex];
        var run = GraceColumns(GraceNotesOf(anchorItem), anchorItem);
        return at.Column < run.Offsets.Length
            ? new GraceSymbolPlace(at.Column, run.Offsets.Length, run.Span - run.Offsets[at.Column])
            : null;
    }

    /// <summary>
    /// The inverse stretch strength of ONE grace spring — half the GraceSpacing increment:
    /// "Grace notes should not stretch very much".
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-basic.cc:163-175 Spacing_spanner::note_spacing — set_inverse_stretch_strength (grace_opts.increment_ / 2.0).
    /// MEASURED (2.26.0, Lab sessions/p729/stretch): on a justified line every grace gap of
    /// `\grace { d''16 e''16 } c''4` grows by the same amount, and that amount over a quarter
    /// spring's growth is 0.4 / 1.698 (the quarter's fraction · (len − min)).
    /// </remarks>
    internal static double GraceSpringInverseStretch(GraceSpacingParameters? graceParams = null)
        => (graceParams ?? GraceSpacingParameters.Default).SpacingIncrement / 2.0;

    /// <summary>
    /// A grace run's columns at the system's solved <paramref name="force"/>: each of its
    /// springs — column to column, and the last one to the main note — grows by
    /// force × <see cref="GraceSpringInverseStretch"/>, as every spring of a LilyPond line does.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spring.cc:218-237 Spring::length — distance + force × inverse_stretch_strength.
    /// The run is drawn hanging off its main column, so the main column's position already
    /// carries the stretch of the spring INTO the run (SpringIntoGraceRun adds the run's
    /// springs' inverse strengths in series); this puts the same stretch back between the run's
    /// own columns.
    /// On a COMPRESSED line (force &lt; 0) each gap closes by force × its own compress
    /// strength down to its rod (<see cref="GraceColumnLayout"/>.Gaps) — the lengths the
    /// series spring into the run (<see cref="SpringIntoGraceRun"/>) gave the solver, so the
    /// drawn run and the solved main column agree.
    /// </remarks>
    internal static GraceColumnLayout StretchGraceColumns(GraceColumnLayout columns, double force,
        GraceSpacingParameters? graceParams = null)
    {
        if (force < 0 && !columns.Offsets.IsDefaultOrEmpty && !columns.Gaps.IsDefaultOrEmpty)
        {
            var closed = ImmutableArray.CreateBuilder<double>(columns.Offsets.Length);
            double at = 0, last = 0;
            for (int k = 0; k < columns.Offsets.Length; k++)
            {
                closed.Add(at);
                var (rod, inverseCompress) = columns.Gaps[k];
                last = Math.Max(rod, columns.Gap(k) + force * inverseCompress);
                at += last;
            }
            return new GraceColumnLayout(closed.MoveToImmutable(), last, columns.Gaps);
        }
        if (!(force > 0) || columns.Offsets.IsDefaultOrEmpty)
            return columns;
        double grow = force * GraceSpringInverseStretch(graceParams);
        var offsets = ImmutableArray.CreateBuilder<double>(columns.Offsets.Length);
        for (int k = 0; k < columns.Offsets.Length; k++)
            offsets.Add(columns.Offsets[k] + k * grow);
        return new GraceColumnLayout(offsets.MoveToImmutable(), columns.ToMain + grow);
    }

    /// <summary>
    /// The paper-column ROD a dotted grace column puts on its gap: 0.1 plus the distance from
    /// its dots' right skyline to the next column's left one. Negative infinity when there is
    /// nothing to measure — no dots, or no next column known.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/separation-item.cc:47-68 Separation_item::set_distance — padding plus
    ///   <c>lines[LEFT][RIGHT].distance (right)</c>, the right column's left skyline merged with
    ///   its conditional one. The rod and the spring (<see cref="GraceColumnGapOfIdeal"/>) are separate
    ///   constraints, and the gap is the larger.
    /// MEASURED (2.26.0, scratch/p393/lpdump, grace-dot-flag-column, main note c''1): the rods
    /// through the dots are 2.4559 (d''8., d''16.), 2.3151 (g'16.) and 1.9352 (g'16. to a
    /// beamed g'16), each the drawn gap to four places; g'8.'s rod 1.7945 loses to its spring
    /// 1.9386. The g'16.'s 2.3151 is its dot box's lower corner against the main head's upper
    /// one, which no flat reach can give.
    /// </remarks>
    private static double GraceDotRod(GraceColumnInfo left, bool beamed,
                                      GraceColumnInfo? next, MusicItem? mainItem)
    {
        // The half-ties are the column's other rod elements (session 930): an l.v. off this
        // column, a repeat tie on the next (CreateGraceDotRightSkyline / CreateGraceLeftSkyline).
        bool semiTies = !left.SemiTieBoxes.IsDefaultOrEmpty
                        || next is { SemiTieBoxes.IsDefaultOrEmpty: false };
        if ((left.Dots == 0 && !semiTies) || left.IsRest)
            return double.NegativeInfinity;
        HorizontalSkyline? nextLeft = next is { } n
            ? ItemSkylineFactory.CreateGraceLeftSkyline(n)
            : mainItem is not null
                ? ItemSkylineFactory.SharedLeftSkylineAtColumn(mainItem, 0.0, 0.0)
                : null;
        if (nextLeft is null)
            return double.NegativeInfinity;
        return SeparationRodPadding
               + ItemSkylineFactory.CreateGraceDotRightSkyline(left, beamed).Distance(nextLeft);
    }

    /// <summary>
    /// The spring from a run's LAST grace column into a mid-measure change column written
    /// after the grace, and the column rod over the same pair. Null for a run that ends on a
    /// rest or a tab digit, whose last column this does not price.
    /// </summary>
    /// <param name="notes">The run.</param>
    /// <param name="changeLeft">The change column's left skyline, in its own frame.</param>
    /// <param name="changeWidth">The change column's extent right of its origin.</param>
    /// <remarks>
    /// A Note_spacing spring like the run's others, whose right column is NonMusical:
    /// LILYPOND-REF: lily/spacing-basic.cc:163-180 Spacing_spanner::note_spacing — the grace branch, Spring (len, increment), stretch increment / 2.
    /// LILYPOND-REF: lily/note-spacing.cc:42-115 Note_spacing::get_spacing — :77 ideal = base - increment + left_head_end;
    ///   :78-83 min_dist, the skylines' distance with the NonMusical column's skyline-vertical-padding (none);
    ///   :103-108 no staff-bar group, so ideal -= the column's extent right, floored at (ideal + min_dist) / 2;
    ///   :111 stem_dir_correction answers nothing toward a column with no note column; :113 max (0.0, ideal).
    /// LILYPOND-REF: lily/spring.cc:122 merge_springs — min_distance + 0.3 (one wish); its strengths are the wish's.
    /// No 0.8: the change column's moment is the main note's, with no grace part
    /// (lily/spacing-spanner.cc:396-403 musical_column_spacing asks the RIGHT column).
    /// ⒝ The rod reads the WISH skyline and the dots (<see cref="GraceDotRod"/>'s view) where
    /// LilyPond reads the grace paper column's — the reading <see cref="GraceColumns"/> takes
    /// for every gap of a run.
    /// </remarks>
    internal static (Spring Spring, double Rod)? GraceIntoChangeColumn(
        ImmutableArray<GraceColumnInfo> notes, HorizontalSkyline changeLeft, double changeWidth,
        int column = -1)
    {
        if (notes.IsDefaultOrEmpty)
            return null;
        // The run's LAST column by default; an inner breathing sign's column (session 936,
        // InnerBreathSprings) names its own.
        if (column < 0)
            column = notes.Length - 1;
        var last = notes[column];
        if (last.IsRest || last.TabDigitHalfWidth > 0)
            return null;
        var gp = GraceSpacingParameters.Default;
        double dtMin = CalculateGraceGroupShortestDuration(notes);
        bool beamed = column < GraceNoteEngraver.BeamedPrefix(notes);
        var baseSpring = CreateGraceSpring(last.Length, gp, dtMin);

        double ideal = baseSpring.IdealDistance - gp.SpacingIncrement + GraceHeadEnd(last);
        var wish = ItemSkylineFactory.CreateGraceWishSkyline(last, beamed, HorizontalDirection.Right);
        double minDistance = Math.Max(0.0, wish.Distance(changeLeft, NonMusicalColumnSkylineVerticalPadding));
        double minDesiredSpace = (ideal + minDistance) / 2.0;
        ideal = Math.Max(ideal - changeWidth, minDesiredSpace);
        ideal = Math.Max(0.0, ideal);
        ideal = Math.Max(ideal, minDistance + SpringHeadroom);

        double rod = SeparationRodPadding + wish.Distance(changeLeft);
        if (last.Dots > 0)
            rod = Math.Max(rod, SeparationRodPadding
                + ItemSkylineFactory.CreateGraceDotRightSkyline(last, beamed).Distance(changeLeft));

        var spring = new Spring(ideal, minDistance, GraceSpringInverseStretch(gp),
            Math.Max(0.0, baseSpring.IdealDistance - gp.SpacingIncrement));
        return (spring, rod);
    }

    /// <summary>
    /// The two springs across a breathing sign written on INNER column <paramref name="column"/>
    /// of a run (<see cref="GraceColumnInfo.BreathAfter"/>, session 936) — the grace column into
    /// the sign's column, and the sign's column to the next grace (or rest, or an afterGrace's
    /// closing spacer) — with each pair's column rod. Null when the column carries no sign, when
    /// either side is a tab digit or the next is a spacer written in the body, or when the run's
    /// LAST column is not followed by an afterGrace's closing spacer.
    /// </summary>
    /// <remarks>
    /// The sign's column stands at the NEXT grace's moment, so it is the shape of a change
    /// written before a grace (<see cref="MidMeasureChangeBeforeGraceSeries"/>) with a grace
    /// column on its left as well: into it the Note_spacing wish <see cref="GraceIntoChangeColumn"/>
    /// prices — its right column has a grace part, but the 0.8 is not taken there (the left
    /// column has one too) — and out of it Staff_spacing scaled by 0.8.
    /// LILYPOND-REF: lily/spacing-spanner.cc:396-403 musical_column_spacing — *= 0.8 only when the right column has a grace part and the left none.
    /// LILYPOND-REF: lily/spacing-spanner.cc:519-527 breakable_column_spacing — the right spring *= 0.8 (the grace column has a grace part).
    /// MEASURED (2.26.0, audit/lp-geometry/probes/grace-breath.ly GBF-GBI, ledger
    /// breath.grace.inner.*): the grace → comma 0.891339 as on the last grace (GBA), the comma's
    /// ink left → the next grace 1.205280 = (0.5066 + 1.0) × 0.8; the caesura's 2.4 = (2.0 + 1.0) × 0.8.
    /// </remarks>
    internal static (Spring Into, double IntoRod, Spring Out, double OutRod)? InnerBreathSprings(
        ImmutableArray<GraceColumnInfo> notes, int column, MusicItem? mainItem = null)
    {
        if (notes.IsDefaultOrEmpty || column < 0 || column >= notes.Length
            || notes[column].BreathAfter is not { } type)
            return null;
        // An AFTERGRACE's last column (session 939): the run hangs off the spacer that closes its
        // main note — LilyPond's EMPTY musical column at the grace's main moment (Lab
        // sessions/p939/lp/cols.ly: `when=3/8`, extent empty) — and the sign's column stands in
        // front of it. That column has no grace part, so the spring out of the sign is NOT scaled
        // (lily/spacing-spanner.cc:519-527 asks the right column), and its empty extent puts no
        // minimum or rod under it.
        bool beforeSpacer = column + 1 == notes.Length;
        if (beforeSpacer && mainItem is not RestItem { IsSpacer: true })
            return null;
        GraceColumnInfo? next = beforeSpacer ? null : notes[column + 1];
        // A REST next (session 938) is priced the same way: its left skyline is empty, so the
        // sign's spring keeps its ideal and the rest's left edge stands there (GBK/GBL); so is a
        // SPACER (session 942, Lab sessions/p942/lp/sp.ly SA: the spacer's column 1.205280 on).
        if (next is { TabDigitHalfWidth: > 0 })
            return null;
        // The sign's column, read by the change column's own rules (its box at the top line,
        // its width, its space-alist) — a breathing sign reads no text font.
        var fonts = Rendering.ScoreTextMetrics.Bundled;
        var signColumn = new ItemColumn(new BreathingSignItem(type, 0));
        var (width, _, lastChange) = MeasureChangeColumn(fonts, signColumn);
        if (lastChange == null
            || GraceIntoChangeColumn(notes, ChangeColumnLeftSkyline(fonts, signColumn, default), width, column)
               is not { } into)
            return null;
        if (next is not { } nextColumn)
            return (into.Spring, into.Rod, ChangeColumnStaffSpacing(width, lastChange, 0.0), double.NegativeInfinity);
        double rightDistance = ChangeColumnRightSkyline(fonts, signColumn)
            .Distance(ItemSkylineFactory.CreateGraceLeftSkyline(nextColumn));
        var outOf = ChangeColumnStaffSpacing(width, lastChange, Math.Max(0.0, rightDistance))
            .Scale(GraceApproachScale);
        return (into.Spring, into.Rod, outOf, SeparationRodPadding + rightDistance);
    }

    /// <summary>One gap of a grace run — the spring, floored by the skyline distance.</summary>
    private static double GraceIdeal(GraceColumnInfo left, double dtMin,
                                     GraceSpacingParameters gp, double stemCorrection)
    {
        var baseSpring = CreateGraceSpring(left.Length, gp, dtMin);
        // LILYPOND-REF: lily/note-spacing.cc:77 — ideal = base.ideal - increment + left_head_end.
        // LILYPOND-REF: lily/note-spacing.cc:111-113 stem_dir_correction — added, then floored at 0.
        // A tab-only grace's head is its fret digit (GraceColumnInfo.TabDigitHalfWidth: drawn
        // centred TabGraceHeadCenterOffset right of the column, so its right edge is that far on).
        // …measured in the PAPER column: a head Note_collision shifted right ends that much further right.
        // LILYPOND-REF: lily/note-spacing.cc:47-70 Note_spacing::get_spacing — left_head_end = g->extent (col, X_AXIS)[RIGHT], col the paper column.
        // MEASURED (2.26.0, Lab
        // sessions/p1396/m v11): `grace { e''16 b'16 }` over `grace { c'16 a'16 }` — a' shifted
        // 0.918, and the last columns stand 1.857 before the main notes = the average of b''s
        // 1.398 and a''s 1.28 − 0.8 + 1.836; Lily# measured a''s head in its own column, 1.548.
        double headEnd = left.TabDigitHalfWidth > 0
            ? EngravingDefaults.TabGraceHeadCenterOffset + left.TabDigitHalfWidth
            : GraceHeadEnd(left) + left.CollisionShift;
        return Math.Max(0.0,
            baseSpring.IdealDistance - gp.SpacingIncrement + headEnd + stemCorrection);
    }

    /// <summary>The gap a grace spring of ideal <paramref name="ideal"/> takes over the floor
    /// <paramref name="minDistance"/> — the two halves <see cref="GraceIdeal"/> and the skyline
    /// floor, joined as LilyPond joins them.</summary>
    /// <remarks>LILYPOND-REF: lily/note-spacing.cc:78-83 set_min_distance, then lily/spring.cc:122.</remarks>
    private static double GraceColumnGapOfIdeal(double ideal, double minDistance)
        => Math.Max(ideal, minDistance + SpringHeadroom);

    /// <summary>
    /// The grace note head's right edge in its own column — LilyPond's
    /// <c>left_head_end</c> for a grace spring.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-spacing.cc:47-70 — <c>left_head_end =
    /// g-&gt;extent (col, X_AXIS)[RIGHT]</c>, the head's right edge IN THE FONT ITS GROB READS.
    /// MEASURED: LilyPond reports 0.917939 for a grace head and 1.304200 for a full-size
    /// black one. The grace one is NOT the full-size one scaled (that is 0.922205): Emmentaler
    /// is optically sized, so a font-size −3 grob reads the FOURTEEN design's head, 1.298161
    /// in its own staff spaces, and magstep(−3) of that is 0.917939 — LilyPond's own number to
    /// six places. <see cref="GraceColumnInfo.Font"/> is that font (the −7 one inside a cue),
    /// so this reads a width and multiplies nothing.
    /// </remarks>
    private static double GraceHeadEnd(GraceColumnInfo column) => column.HeadBox.Width;

    /// <summary>
    /// How far a grace column's ink reaches RIGHT of its origin, in the separation-skyline
    /// sense: the head (plus its flag when the run is not beamed) widened by
    /// <see cref="DefaultExtraSpacingWidth"/>.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/separation-item.cc:120-190 Separation_item::boxes — every grob's box
    /// is widened by its own <c>extra-spacing-width</c>, defaulting to <c>(-0.1 . 0.1)</c>
    /// (:166-167). MEASURED: a beamed grace column's right skyline is 1.017939 and a flagged
    /// one's is 1.538627 (probes/grace-column-width.ly, books GCW2 and GCW1).
    /// </remarks>
    private static double GraceColumnRightReach(GraceColumnInfo note, bool beamed)
    {
        // A REST'S COLUMN IS AS WIDE AS ITS FULL-SIZE GLYPH, and it carries no flag whatever
        // its value: a rest has no stem to hang one off.
        // ⚠️ FULL SIZE, not the grace's — general-grace-settings never names Rest, so the
        // glyph comes out of the staff's own font (see GraceColumnInfo.IsRest). MEASURED:
        // the gap after a rest is 1.7000 where the gap after a grace head is 1.4180
        // (scratch/p308/lp2, r1_split and r3_resthead), and Lily# draws 1.70 against 1.42.
        //
        // A SPACER's flat reach is 0: it has no ink. ⚠️ Since session 942 this reach no longer
        // sets a spacer's gaps: GraceColumns prices the gap into a spacer and the gap out of it as
        // bare grace springs (no Note_spacing wish leaves or reaches a column with no note) —
        // MEASURED (2.26.0, Lab sessions/p942/lp/sp.ly): `grace { d'16 s16 e'16 }` d -> e 2.56,
        // where this reach's floor and the flagged d's spring drew 3.34 (scratch/p308/lp2 had
        // measured the same 0.78 and left it open, observed by nothing; now ledger spacer.grace.*).
        if (note.IsRest)
            return (note.IsSpacer
                       ? 0
                       : GlyphMetrics.GetRestBBox(GlyphMetrics.NoteValueOf(note.BaseDuration)).Right)
                   + DefaultExtraSpacingWidth;
        double ink = GraceHeadEnd(note);
        // A CHORD widens the head half of this: a reversed second is drawn on the far side of
        // the stem, so the column's head ink ends at that head's right edge instead of the
        // support head's. A column with one head, or with no seconds, answers GraceHeadEnd
        // again and the single-note books stay byte-identical.
        // ⚠️ GraceHeadEnd is the head's WIDTH and HeadInkRight is its RIGHT edge; they are the
        // same number only because an Emmentaler notehead's box starts at 0 (its Left is
        // 0.000000 in every design). The max below keeps the two readings from disagreeing.
        if (note.Heads.Length > 1)
            ink = Math.Max(ink, GraceColumnHeads.HeadInkRight(note));
        if (!beamed && note.BaseDuration.Numerator == 1 && note.BaseDuration.Denominator >= 8)
        {
            // The flag hangs off the STEM, so its reach is the stem's x plus the flag's own
            // width — both read from the grace's OWN font (see GraceHeadEnd). The stem's x is
            // the one house, LayoutUtilities.StemAttachX, which is where the drawn flag is
            // put too (SharedRenderer.DrawGraceStemsAndBeam).
            // MEASURED: 0.852939 + 0.585689 = 1.438627 is LilyPond's own reading to nine
            // places (ledger grace.column.single.to-main). It hung off the head's ADVANCE
            // until 2026-08-02, 0.063472 too far right.
            // A lower voice's grace hangs its flag off a DOWN stem (GraceColumnInfo.StemDown):
            // the same two terms in that direction.
            var font = note.Font;
            bool up = note.StemUp;
            var flag = GlyphMetrics.GetFlagBBox(font, note.BaseDuration.Denominator, stemUp: up);
            if (flag != default)
                ink = Math.Max(ink,
                    LayoutUtilities.StemAttachX(
                        up, GlyphMetrics.NoteValueOf(note.BaseDuration),
                        note.HeadStyle, font)
                    + flag.Width);
        }
        // ⚠️ THE DOTS ARE NOT ADDED HERE, and not because they reserve nothing: a Dots grob is
        // an element of the PAPER column, not of the note column, so it reaches a neighbour
        // through the ROD and never through this spring floor — GraceDotRod, a skyline, is
        // where it is priced (session 392). A flat term here was tried in session 299 and
        // LilyPond disagreed: `grace { d'8. }` and `grace { d'8 }` engrave with the SAME staff
        // width (scratch/p299/lp), because the dot's box sits at a row the main head does not
        // occupy. GraceBodyValidatorTests.ADottedGrace_IsDrawn still watches that book.
        return ink + DefaultExtraSpacingWidth;
    }

    /// <summary>
    /// How far a grace column's ink reaches LEFT of its origin: nothing but the head, unless
    /// the grace carries an accidental, which hangs left and declares a wider box.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:40 Accidental's extra-spacing-width <c>(extra-spacing-width . (-0.2 . 0.0))</c>
    /// — see <see cref="AccidentalExtraSpacingWidthLeft"/>. MEASURED (book GCWA): an
    /// accidental on the SECOND grace of a pair pushes that gap from 1.417939 to 2.560895,
    /// which is 1.017939 + (1.042957 + 0.2) + 0.3.
    /// </remarks>
    internal static double GraceColumnLeftReach(GraceColumnInfo column)
    {
        // A rest carries no accidental, so its column reaches left by the default box alone.
        if (column.IsRest)
            return DefaultExtraSpacingWidth;
        // The LEFTMOST of the column's packed accidentals — for a single head that is its one
        // accidental, and for a chord it is whichever the stacking pushed out furthest. Both
        // answers come out of GraceColumnHeads, which is also what the renderer draws from.
        double ink = GraceColumnHeads.AccidentalInkLeft(column);
        double reach = ink > 0 ? ink + AccidentalExtraSpacingWidthLeft : DefaultExtraSpacingWidth;
        // A scoop's or plop's curve stands further left than either (2026-11-14).
        // Lily#'s own device, as the full-size column's room is (CalculateLeftExtent).
        return column.ApproachGesture != 0
            ? Math.Max(reach, ArticulationEngraver.BendApproachLeftReach + DefaultExtraSpacingWidth)
            : reach;
    }

    /// <summary>The same reading for the MAIN note's column, which closes the run.</summary>
    private static double MainColumnLeftReach(MusicItem? mainItem)
    {
        if (mainItem is null)
            return DefaultExtraSpacingWidth;
        double acc = CalculateLeftExtent(mainItem);
        return acc > 0 ? acc + AccidentalExtraSpacingWidthLeft : DefaultExtraSpacingWidth;
    }

    /// <summary>
    /// The distance a grace run needs in front of its main note — the first grace column to
    /// the main column.
    /// </summary>
    /// <remarks>
    /// This is <see cref="GraceColumnLayout.Span"/>, i.e. the sum of the run's own gaps and
    /// nothing else. There is no junction padding:
    /// LILYPOND-REF lily/spacing-basic.cc:163 Spacing_spanner::note_spacing
    /// takes the grace branch for the last-grace-to-main pair too, because
    /// <c>delta_t.grace_part_</c> is non-zero there. Lily# used to add 0.4 here and another
    /// 0.4 when placing the group; MEASURED (ledger grace.column.*.to-main) LilyPond adds
    /// neither.
    /// <para>
    /// A LEADING accidental is the one thing outside the chain: it hangs left of the FIRST
    /// column, so a caller reserving room in front of the main note has to add that reach on
    /// top of the span. (LilyPond does not add it either — it falls out of the approach
    /// spring's own min_dist, which this measure stands in for.)
    /// </para>
    /// </remarks>
    public static double CalculateGraceGroupSpringWidth(
        ImmutableArray<GraceColumnInfo> notes,
        GraceSpacingParameters? graceParams = null,
        MusicItem? mainItem = null)
    {
        if (notes.IsDefaultOrEmpty)
            return 0;
        // The main item decides only an AFTERGRACE's last gap (its closing spacer: the bare grace
        // spring, GraceColumns) — session 940; every other run spans the same without it.
        double span = GraceColumns(notes,
            mainItem is RestItem { IsSpacer: true, LeadingGrace.IsDefaultOrEmpty: false } ? mainItem : null,
            graceParams).Span;
        return span + GraceColumnLeftReach(notes[0]) - DefaultExtraSpacingWidth;
    }

    /// <summary>
    /// Adjusts a spring's MinDistance to accommodate grace notes before the next item.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/grace-spacing-engraver.cc:36-80 Grace_spacing::calc_springs
    /// Uses spring-based grace group width when note info is available,
    /// falls back to fixed-width calculation for backward compatibility.
    /// </remarks>
    public static Spring AdjustSpringForGraceNotes(Spring spring, int graceNoteCount)
    {
        if (graceNoteCount <= 0)
            return spring;

        double graceWidth = GraceNoteEngraver.GetGraceGroupWidth(graceNoteCount);
        double newMin = Math.Max(spring.MinDistance, spring.MinDistance + graceWidth);
        double newIdeal = Math.Max(spring.IdealDistance, newMin);

        return new Spring(newIdeal, newMin, spring.InverseStretchStrength);
    }

    /// <summary>
    /// What LilyPond charges the spring that RUNS INTO a grace: it is scaled by
    /// <c>0.8</c> — LilyPond's own comment on the number is "Ugh. 0.8 is arbitrary."
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:396-403 in musical_column_spacing — applied when the RIGHT column has a
    ///   grace part and the LEFT column has none, i.e. exactly once per grace run, at its
    ///   approach. The spring itself is an ORDINARY note spring: lily/spacing-basic.cc takes
    ///   the main-part branch because the left column carries no grace.
    /// MEASURED (ledger grace.column.approach): LilyPond spaces that gap at 2.401796 where
    /// the same book's ordinary quarter gap is 3.002245, and 3.002245 × 0.8 = 2.401796 to
    /// fifteen places.
    /// </remarks>
    public const double GraceApproachScale = 0.8;

    /// <summary>
    /// Makes room for the grace notes hanging left of the next column: the approach is
    /// SHRUNK the way LilyPond shrinks it, and the run's own width is what is added.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:396-403 musical_column_spacing (the 0.8);
    ///   lily/grace-spacing-engraver.cc:36-80 Grace_spacing::calc_springs (the run's own
    ///   springs, whose total is <see cref="CalculateGraceGroupSpringWidth"/>).
    /// <para>
    /// ⚠️ THE TWO ENGINES MAKE ROOM IN OPPOSITE DIRECTIONS, and this used to make room the
    /// other way: it added the run's width to the spring and left the approach alone, so the
    /// gap before a grace came out 0.850449 too wide (ledger grace.column.approach, open
    /// since 2026-08-01). LilyPond does not widen anything — it takes the spring it already
    /// had and shrinks it, then the grace columns live inside the run's own springs.
    /// </para>
    /// <para>
    /// Lily# draws a run as glyphs hanging off the main column rather than as columns of its
    /// own, so both halves land on ONE spring here: scale first (that is the approach), then
    /// add the run (that is what the grace columns would have spanned). The scaling is
    /// <see cref="Spring.Scale"/>, which is LilyPond's <c>Spring::operator*=</c> and so
    /// refuses to push the ideal below the rod.
    /// </para>
    /// </remarks>
    public static Spring AdjustSpringForGraceNotes(Spring spring,
        ImmutableArray<GraceColumnInfo> graceNotes,
        GraceSpacingParameters? graceParams = null,
        MusicItem? mainItem = null,
        (double SkyMin, double Rod)? approachFloor = null)
        => graceNotes.IsDefaultOrEmpty
            ? spring
            : SpringIntoGraceRun(spring,
                GraceColumns(graceNotes, mainItem, graceParams),
                CalculateGraceGroupSpringWidth(graceNotes, graceParams, mainItem),
                GraceSpringInverseStretch(graceParams), approachFloor);

    /// <summary>
    /// The spring that runs into a grace run, given how wide the run itself is: LilyPond's
    /// 0.8 on the approach, then the run.
    /// </summary>
    /// <remarks>
    /// ⚠️ ONE HOME for the rule, because Lily# builds springs in two places and they must
    /// agree — the column system (<see cref="AdjustSpringForGraceNotes(Spring,
    /// ImmutableArray{Model.GraceColumnInfo}, GraceSpacingParameters, Model.MusicItem, System.Nullable{System.ValueTuple{double, double}})"/>) and the drawn
    /// timing-column system (MeasureLayouter). The 0.8 was added to the first alone at
    /// first and the ledger did not move a hair, because the drawn output comes from the
    /// second (HANDOFF §2 A's "two places computing one quantity", in its spring form).
    /// <para>
    /// The run's own springs are in SERIES with the approach, and the result is a series
    /// spring (<see cref="Spring.Series"/>): under one force their lengths add, so the
    /// stretch strengths add (StretchGraceColumns hands the same stretch back to the run's
    /// columns when the run is placed), and on a compressed line each grace spring stops at
    /// its own rod while the approach still gives — until session 732 the run was one rigid
    /// block there.
    /// LILYPOND-REF: lily/spring.cc:218-237 Spring::length — distance + force × inverse_stretch_strength.
    /// LILYPOND-REF: lily/simple-spacer.cc:232-287 compress_line — each spring blocks at its own force.
    /// </para>
    /// </remarks>
    /// <param name="run">
    /// The run's columns as they are PLACED. Its span — the ANCHOR-TO-ANCHOR width, first
    /// grace to main note — is what the ideal grows by, because it is the distance the drawn
    /// glyphs actually occupy between two column origins; its gaps become the series parts.
    /// </param>
    /// <param name="graceRunClearance">
    /// The same plus whatever ink hangs LEFT of the first grace's anchor. This is what the
    /// MIN grows by. ⚠️ Putting it in the ideal instead pushes the approach out by exactly
    /// that ink (0.2 in the ledger's book): LilyPond keeps the clearance in the approach
    /// spring's own min_dist, so it binds only when the line is squeezed and never widens a
    /// comfortable line.
    /// </param>
    /// <param name="gapStretch">
    /// The inverse stretch strength of ONE of the run's springs —
    /// <see cref="GraceSpringInverseStretch"/> (each column has its spring to the next, the
    /// last one to the main note).
    /// </param>
    /// <param name="approachFloor">
    /// The previous column against the run's FIRST grace column
    /// (<see cref="GraceApproachFloor"/>): the approach's own minimum, which sets its compress
    /// strength, and its rod. Null where no previous note column is known (a run opening a
    /// line), which keeps the approach's minimum the main note's plus the run's left ink.
    /// </param>
    public static Spring SpringIntoGraceRun(
        Spring spring, GraceColumnLayout run, double graceRunClearance, double gapStretch,
        (double SkyMin, double Rod)? approachFloor = null)
    {
        if (graceRunClearance <= 0)
            return spring;

        double graceRunSpan = run.Span;
        var approach = spring.Scale(GraceApproachScale);
        double newMin = approach.MinDistance + graceRunClearance;
        double newIdeal = Math.Max(approach.IdealDistance + graceRunSpan, newMin);
        int columns = run.Offsets.IsDefaultOrEmpty ? 0 : run.Offsets.Length;
        if (columns == 0 || run.Gaps.IsDefaultOrEmpty)
            return new Spring(newIdeal, newMin, approach.InverseStretchStrength + columns * gapStretch);

        // The approach is LilyPond's note spring between the previous column and the FIRST
        // grace column, scaled: operator*= leaves its compress strength ideal - min, the min
        // being the skyline distance to that grace, and the rod over the same pair floors it.
        // MEASURED (2.26.0, ledger grace.compress.*): at the line's force -0.80 the beamed
        // run's approach compresses at 0.898 and the flagged eighth's at 1.079 — the two
        // runs' different first-grace skylines.
        // LILYPOND-REF: lily/spring.cc:85-93 Spring::operator*= — inverse_compress_strength_ = max (0, ideal - min).
        double headIdeal = newIdeal - graceRunSpan;
        var parts = new Spring[columns + 1];
        parts[0] = approachFloor is { } floor
            ? new Spring(headIdeal, floor.Rod,
                approach.InverseStretchStrength, Math.Max(0.0, headIdeal - floor.SkyMin))
            : new Spring(headIdeal, newMin - graceRunSpan,
                approach.InverseStretchStrength, approach.InverseCompressStrength);
        for (int k = 0; k < columns; k++)
            parts[k + 1] = new Spring(run.Gap(k), run.Gaps[k].Rod, gapStretch, run.Gaps[k].InverseCompress);
        return Spring.InSeries(ImmutableArray.Create(parts), newMin);
    }

    /// <summary>
    /// The spring into <paramref name="main"/>'s grace run, floored: <paramref name="prev"/>'s
    /// column against the run's FIRST grace column — the padding-free skyline distance (the
    /// spring's minimum) and the rod (padding + the separation skylines' distance). Null when
    /// <paramref name="main"/> leads with no grace.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/note-spacing.cc:78-83 Note_spacing::get_spacing — min_dist, the skylines' distance.
    /// LILYPOND-REF: lily/separation-item.cc:47-68 Separation_item::set_distance — the rod.
    /// ⒝ The grace column's side of both is its wish skyline (CreateGraceWishSkyline), as
    /// <see cref="GraceColumns"/> reads it.
    /// </remarks>
    internal static (double SkyMin, double Rod)? GraceApproachFloor(MusicItem prev, MusicItem main,
        int staffLines = EngravingDefaults.DefaultStaffLines)
    {
        var grace = GraceNotesOf(main);
        if (grace.IsDefaultOrEmpty)
            return null;
        var first = ItemSkylineFactory.CreateGraceWishSkyline(
            grace[0], GraceNoteEngraver.BeamedPrefix(grace) > 0, HorizontalDirection.Left);
        double sky = SkylineFloorPair(
            ItemSkylineFactory.SharedWishRightSkylineAtColumn(prev, 0.0, 0.0, staffLines), first).SkyMin;
        var prevRight = ItemSkylineFactory.SharedRightSkylineAtColumn(prev, 0.0, 0.0, staffLines);
        double rod = SkylineFloorPair(prevRight, first).Rod;
        // A repeat tie on the first grace (session 930) is a paper-column element left of its
        // head, so the rod reads it as it reads a full-size one. MEASURED (2.26.0,
        // probes/grace-semitie.ly RTA): the bow stands 0.34 after the previous head and the grace
        // 0.5424 right of where it stands without it (ledger semitie.grace.rt.start-to-previous).
        if (!grace[0].SemiTieBoxes.IsDefaultOrEmpty)
            rod = Math.Max(rod, SeparationRodPadding
                + prevRight.Distance(ItemSkylineFactory.CreateGraceLeftSkyline(grace[0])));
        return (sky, rod);
    }

    /// <summary>
    /// The column a spring coming from the left actually ARRIVES at: the FIRST GRACE when a
    /// run leads the item, the item itself otherwise.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:396-403 musical_column_spacing — the spring
    ///   whose RIGHT column has the grace part is the one that stops at the grace, so that
    ///   column is what the pair is built from.
    /// LILYPOND-REF: lily/note-spacing.cc:162-197 same_direction_correction — the rule that
    ///   then reads the two stems, and which wants the head ranges more than one staff
    ///   position apart.
    /// LILYPOND-REF: scm/music-functions.scm:652-656 score-grace-settings —
    ///   <c>((Voice Stem direction ,UP))</c>, why the stand-in's stem is forced up — and
    ///   :666-674 make-voice-props-set, why a lower voice's is DOWN (GraceColumnInfo.StemDown).
    /// <para>
    /// LilyPond's spring stops at the grace column — the run is columns of its own, so the
    /// pair whose stems the optical correction compares is (previous note, first grace), not
    /// (previous note, main note). Lily# hangs the run off the main column and therefore has
    /// ONE spring where LilyPond has three, so the correction has to be told which column
    /// the spring's right end really is.
    /// </para>
    /// <para>
    /// MEASURED, and it is the whole of what was left of grace.column.approach: in that book
    /// the ordinary spring arrives at 3.252245 against the control's 3.002245, and c→f is
    /// three staff positions (the correction fires) where c→d is one (LilyPond's
    /// lily/note-spacing.cc:162-197 same_direction_correction wants more than one). The 0.25
    /// it added became 0.2 after the approach scaling.
    /// </para>
    /// <para>
    /// ⚠️ The stand-in's stem is STATED, not derived from its pitch: a grace stem is up
    /// whatever the note (scm/music-functions.scm:652-656 score-grace-settings, the same
    /// rule GraceNoteEngraver draws by), down in a lower voice (GraceColumnInfo.StemDown).
    /// Letting the pitch decide would flip the correction's sign on any grace above the
    /// middle line.
    /// </para>
    /// </remarks>
    private static MusicItem? ApproachColumn(MusicItem? item)
    {
        if (item == null)
            return null;
        var grace = GraceNotesOf(item);
        if (grace.IsDefaultOrEmpty)
            return item;

        // A CHORD stands in as a CHORD, so the correction reads the whole head RANGE rather
        // than one of its heads: LilyPond's same_direction_correction takes a
        // Drul_array<Interval> of head positions (lily/note-spacing.cc:162-197), and
        // CalculateStemCorrection's StemSpacingInfo already answers that interval for a
        // ChordItem. Picking one head here would have been a second, narrower spelling of a
        // rule this repository already owns.
        // The column's own direction — UP, or a lower voice's DOWN (GraceColumnInfo.StemDown).
        return GraceColumnHeads.StandIn(grace[0], sourcePosition: 0, stemUpOverride: grace[0].StemUp);
    }

    /// <summary>
    /// The stem band the approach's correction reads at its RIGHT end — the first grace's own
    /// (<see cref="GraceStemBand"/>) when <paramref name="item"/> leads with a run, else the
    /// item's (<see cref="StemSpacingInfo"/>).
    /// </summary>
    /// <remarks>
    /// ⚠️ NOT THE STAND-IN'S: <see cref="ApproachColumn"/> answers a full-size note, whose stem
    /// meets the head at the full-size attachment and runs the full-size length. Only the
    /// opposite-direction branch reads the band, and nothing reached it until a grace could
    /// turn its stem against the previous note's (session 933): MEASURED (2.26.0,
    /// probes/grace-stem-direction.ly SDA) `c'4 \grace { d'16 }` with the grace stem DOWN
    /// overlaps the c's up stem by 0.399 positions — the grace head's own attachment — where
    /// the stand-in's gave 0.255 (ledger stemdir.grace.down.from-previous, −0.0082).
    /// LILYPOND-REF: lily/note-spacing.cc:272-273 stem_dir_correction — the right stem's
    /// pure_y_extent, the grace Stem's own.
    /// </remarks>
    private static (bool StemUp, double StemMin, double StemMax, double HeadMin, double HeadMax,
                    int? BeamId)? ApproachStemBand(MusicItem? item, MusicItem? approach)
    {
        var grace = item is null ? default : GraceNotesOf(item);
        return grace.IsDefaultOrEmpty
            ? StemSpacingInfo(approach)
            : GraceStemBand(grace[0], GraceNoteEngraver.BeamedPrefix(grace) > 0);
    }

    /// <summary>
    /// The bar line's optical correction when a grace run opens the bar: the max over the
    /// columns that carry a leading grace, each read through its first grace
    /// (<see cref="ApproachColumn"/>) — the grace column's own stems, which are the only note
    /// columns of that paper column.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/staff-spacing.cc:95-110 next_notes_correction — the max of
    /// optical_correction over the right column's note columns.
    /// LILYPOND-REF: lily/staff-spacing.cc:43-67 Staff_spacing::optical_correction — the stem's
    ///   pure_y_extent, the GRACE Stem's own.
    /// ⚠️ THE GRACE'S OWN STEM BAND (<see cref="GraceStemBand"/>), not the stand-in's
    /// (<see cref="ApproachColumn"/> answers a full-size note: its stem leaves the full-size
    /// head's attachment and runs the full-size length). Until session 950 this read the stand-in,
    /// and a lower voice's grace d'' opened its bar 0.005861 wide, a b' 0.003281 narrow (LilyPond
    /// 2.26.0, ledger grace.voice-two.bar-opening*) — the session-933 mistake
    /// (<see cref="ApproachStemBand"/>) in the bar line's correction.
    /// </remarks>
    private static double LeadGraceOpticalCorrection(in ItemColumn firstItems)
    {
        double max = 0;
        for (int i = 0; i < firstItems.Count; i++)
        {
            var grace = GraceNotesOf(firstItems[i]);
            if (grace.IsDefaultOrEmpty)
                continue;
            if (GraceStemBand(grace[0], GraceNoteEngraver.BeamedPrefix(grace) > 0)
                is { StemUp: false } band)
                max = Math.Max(max, DownStemOpticalCorrection(band.StemMin / 2, band.StemMax / 2, 2.0));
        }
        return max;
    }

    /// <summary>The leading grace notes hanging left of an item's column, if any.</summary>
    internal static ImmutableArray<GraceColumnInfo> GraceNotesOf(MusicItem item) => item switch
    {
        NoteItem n => n.LeadingGrace,
        ChordItem c => c.LeadingGrace,
        // An afterGrace's run hangs off the spacer that ends its main note (RestItem.LeadingGrace).
        RestItem r => r.LeadingGrace,
        _ => ImmutableArray<GraceColumnInfo>.Empty
    };

    /// <summary>
    /// Whether a grace run hangs in front of <paramref name="item"/> — i.e. whether LilyPond
    /// has a GRACE column between the previous column and this item's own.
    /// </summary>
    /// <remarks>
    /// Lily# hangs the run off the main column, so a caller asking about the column AFTER a bar
    /// line has to be told that LilyPond's spring stops one column earlier. That changes
    /// <c>fills_measure</c>: its <c>next</c> column is then the main note, which is musical, so a
    /// whole note behind a grace earns no full-measure-extra-space.
    /// LILYPOND-REF: lily/spacing-spanner.cc:446-455 Spacing_spanner::fills_measure — false when the next column is musical
    /// </remarks>
    internal static bool HasLeadingGraceColumn(MusicItem? item) =>
        item != null && !GraceNotesOf(item).IsDefaultOrEmpty;

    /// <summary>
    /// Whether <paramref name="measure"/> OPENS with a grace run: its first musical column, at the
    /// bar's onset, leads with one. The bar line in front of it then stands at the grace's moment.
    /// </summary>
    /// <remarks>See <see cref="IntoBarBeforeGrace"/>.</remarks>
    internal static bool OpensWithLeadingGrace(Measure? measure)
    {
        if (measure == null)
            return false;
        var t = Fraction.Zero;
        foreach (var item in measure.Items)
        {
            if (t > Fraction.Zero)
                return false;
            if (IsMusicalColumn(item))
                return HasLeadingGraceColumn(item);
            t += item.Duration;
        }
        return false;
    }

    /// <summary>
    /// The spring from a bar's last column into its closing bar line when the NEXT bar opens with
    /// a grace run: scaled by 0.8 like any spring into a column with a grace part — the bar line's
    /// column stands at the grace's moment, since the bar starts there.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/spacing-spanner.cc:396-403 musical_column_spacing — spring *= 0.8 when the right column has a grace part and the left none.
    /// LILYPOND-REF: lily/spring.cc:85-93 Spring::operator*= (<see cref="Spring.Scale"/>).
    /// Applied after merge_springs (:380-393), before the column rod, as LilyPond orders them.
    /// MEASURED (2.26.0, Lab sessions/p832/lsg m1/m3, mid-line, ragged): `c'1 | \grace {d'16 e'}
    /// f'4` puts the bar line 4.848 after the whole note — its plain 6.06 × 0.8 — and `c'2 c' |`
    /// the same bar 3.292 after the half, 4.115 × 0.8. Lily# kept the plain spring until session
    /// 832. ⚠️ At a LINE END the scale is taken in another frame — <see cref="IntoLineEndBeforeGrace"/>,
    /// which the line applies, since the spring does not know whether a line ends here.
    /// </remarks>
    internal static Spring IntoBarBeforeGrace(Spring spring) => spring.Scale(GraceApproachScale);

    /// <summary>
    /// <see cref="IntoBarBeforeGrace"/>'s spring re-scaled for a bar line that ENDS a line: the
    /// 0.8 taken against the end-of-line column's origin, <paramref name="originOffset"/> right
    /// of the bar line's left edge (the bar line's width, and the courtesy group's when one is
    /// drawn).
    /// </summary>
    /// <remarks>
    /// LilyPond's spring runs to the column's origin, and at a line end that origin is the
    /// end-of-line break-align group's right edge — the bar line's, or past a courtesy key or
    /// meter, the group's right-edge member (scm/define-grobs.scm:1946, :1995, :3951). The spring
    /// Lily# builds runs to the bar line's left edge, O shorter, with the same minimum in its own
    /// frame, so Spring::operator*= in LilyPond's frame is max (min + O, 0.8 (ideal + O)) − O =
    /// max (min, 0.8 ideal − 0.2 O): the bar-line-framed scale less 0.2 O, floored at the minimum
    /// — which the column rod after the scale floors as well, so it is read off the finished
    /// spring.
    /// LILYPOND-REF: lily/spacing-spanner.cc:396-403 musical_column_spacing — the 0.8.
    /// LILYPOND-REF: lily/spring.cc:85-93 Spring::operator*= — max (min_distance, factor × distance).
    /// MEASURED (2.26.0, Lab sessions/p832/lsg + p842/le, ragged, `c'1 | \break \grace {d'16 e'}
    /// f'4`): the bar line ending the line stands 4.810 after the whole note — (6.06 + 0.19) × 0.8
    /// − 0.19 — where the bar-line-framed scale gave 4.848 (+0.038); with a courtesy key (D major,
    /// O = 3.88) 4.08 where Lily# stood +0.77, with a courtesy 3/4 +0.61.
    /// </remarks>
    internal static Spring IntoLineEndBeforeGrace(Spring scaled, double originOffset)
    {
        if (scaled.IsSeries || originOffset <= 0)
            return scaled;
        double ideal = Math.Max(scaled.MinDistance,
            scaled.IdealDistance - (1 - GraceApproachScale) * originOffset);
        return new Spring(ideal, scaled.MinDistance, scaled.InverseStretchStrength,
            Math.Max(0, ideal - scaled.MinDistance));
    }

    // ========================================
    // Mid-measure change items (the missing non-musical column)
    // ========================================

}
