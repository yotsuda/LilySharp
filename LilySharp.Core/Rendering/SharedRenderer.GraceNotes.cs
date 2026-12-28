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
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Layout;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;

namespace LilySharp.Core.Rendering;

internal static partial class SharedRenderer
{
    // ---------- Grace notes ----------

    /// <summary>
    /// Draws grace-note groups: small noteheads (with optional accidentals)
    /// scaled to GraceNoteLayout.Scale (GraceNoteItem.ScaleFactor), placed before the
    /// main note's column.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/grace-engraver.cc:36-80 Grace_engraver
    /// LILYPOND-REF: scm/define-grobs.scm:1721 GraceSpacing grob
    /// </remarks>
    private static void DrawGraceNotes(ScoreTextMetrics fonts, ScoreLayout layout, Dictionary<int, double> sysTopYUp,
        in OssiaShrink os, IDrawingContext gc, double pageHeight)
    {
        if (layout.GraceNoteLayouts.IsDefaultOrEmpty) return;
        foreach (var g in layout.GraceNoteLayouts)
        {
            if (!sysTopYUp.TryGetValue(g.MeasureIndex, out var syUp)) continue; // other page

            // Tab staff: grace notes are small fret numbers on the string lines,
            // not noteheads. No stems/beam/slur/ledger — tab grace is just the
            // shrunken digit before the main fret.
            if (g.Tuning is { } graceTuning)
            {
                DrawTabGraceNotes(fonts, g, syUp, graceTuning, g.TabClef, g.TabTransposition, gc);
                continue;
            }

            // StaffYOffset places the grace over its OWN staff in a multi-staff
            // score (0 for the first staff / single-staff). Y-up: below the system
            // top is smaller Y-up.
            double staffMiddleY = syUp - g.StaffYOffset - StaffHeight / 2;
            // The staff the run is drawn on — the other one when every note of it @cross moved
            // (GraceNoteLayout.CrossStaffIndex, session 1122): its offset above, its affine below.
            int drawnStaff = g.DrawnStaff;
            // On an ossia staff the whole group shrinks again: head Ys go
            // through the staff-top affine and the grace's own scale compounds
            // with the ossia scale (a grace on a magnified staff is scaled
            // twice in LP too — fontSize composes).
            double eff = os.Size(g.Scale, drawnStaff);
            // The run's column offsets come from the LAYOUT — the same chain the reservation
            // and the beam quanter read (SpacingRules.GraceColumns). The renderer places, it
            // does not decide: it used to step by its own literal (1.2 + 0.3) * eff, which
            // was neither of the two widths the layout had reserved. The offsets are in
            // grace-scaled staff spaces already, so only the OSSIA factor is applied here.
            // ⚠️ THE ORDINARY PASS DOES NOT APPLY IT, because it does not have to: an ossia
            // staff draws inside a group transform that scales the glyphs and leaves X on the
            // shared spacing columns (SharedRenderer.DrawSystem's UnscaledXDrawingContext),
            // which is also the frame the run's reservation was made in. This factor is what
            // keeps the BEAM, drawn out here in the overlay pass, over the heads the staff
            // pass drew — and it is why an ossia grace is the one place the two houses can
            // still disagree about X (HANDOFF §2 U8 ⒝2; test/ossia-beams is the book).
            double unit = os.Size(1.0, drawnStaff);
            // THE FONT the beam's stems attach through — the design the head's font-size
            // selected, magnified again by the ossia the staff carries (fontSize composes in
            // LilyPond too). It is the same table the LAYOUT reserved with and the same one
            // the QUANTER measured its x frame in, so the beam cannot land off its stems.
            var graceFont = unit == 1.0
                ? GraceNoteItem.HeadFontOf(g.Columns)
                : GraceNoteItem.HeadFontOf(g.Columns).Scaled(unit);
            var colX = g.ColumnOffsets;
            double currentX = g.X;
            int headIndex = 0;
            // Per-head geometry, collected so the beam can be drawn once the whole group's
            // positions are known.
            var headX = new List<double>(g.Columns.Length);
            var headY = new List<double>(g.Columns.Length);
            // The stem FOOT and the stem TIP anchor are two numbers for a chord and
            // one for a single head; see the note where they are filled.
            var headTopY = new List<double>(g.Columns.Length);
            var beamCounts = new List<int>(g.Columns.Length);
            // Each stem's own direction (GraceColumnInfo.StemDown, session 935): a kneed beam
            // carries stems on both sides.
            var stemUps = new List<bool>(g.Columns.Length);
            // WHICH columns the one beam covers. Asked ONCE, of the house that owns the
            // sentence, and handed down rather than re-decided — the ordinary pass withholds
            // its stems from exactly these columns by asking the same question
            // (SharedRenderer.BuildBeamedItemsSet).
            int beamedPrefix = GraceNoteEngraver.BeamedPrefix(g.Columns);
            using (gc.Source(g.SourcePosition))
            {
                foreach (var note in g.Columns)
                {
                    if (!colX.IsDefault && headIndex < colX.Length)
                        currentX = g.X + colX[headIndex] * unit;
                    // A REST HOLDS A COLUMN AND DRAWS NO HEAD, so it takes none of the
                    // per-head geometry below and contributes NO entry to headX/headY: it has
                    // no stem, no flag and no beam, and adding one would put a stem on a rest.
                    // Its column is still counted (headIndex++), because the offsets the
                    // layout handed down are per COLUMN.
                    // ⚠️ AND IT IS NO LONGER DRAWN HERE. The ordinary note pass draws it, off
                    // the item it actually is, at the address the layout published
                    // (SharedRenderer.CollectStaffItems / ScoreLayout.GraceColumnXs) — the
                    // first grob family to come home under HANDOFF §2 U8 ⒝2, chosen first
                    // because general-grace-settings never names Rest, so it was already
                    // drawn at the staff's own size and moving it changes no size and no
                    // glyph. What it does change is the SOURCE: the drawn rest now carries
                    // its own data-pos instead of the whole group's opening one.
                    if (note.IsRest)
                    {
                        headIndex++;
                        continue;
                    }
                    // WHAT THIS COLUMN OWNS IS DRAWN BY THE ORDINARY ENGRAVERS — the head,
                    // its ledgers, its accidental, and (outside the beamed prefix) its stem,
                    // flag and acciaccatura stroke. They reach it because the grace body is
                    // walked by the ordinary walker and the layout publishes the column's X
                    // (ScoreLayout.GraceColumnXs / SharedRenderer.DrawStaffMeasures), and they
                    // draw it at the size each GROB states (GrobFontSize), which is what
                    // LilyPond does: grace is not a context, it is `\consists Grace_engraver`
                    // inside the ordinary Voice setting a per-grob table
                    // (scm/music-functions.scm:636-650 general-grace-settings).
                    // WHAT IS LEFT HERE is the group's own BEAM over its prefix, whose thickness,
                    // length-fraction and prefix rule are all stated for the grace and nowhere
                    // else, and NOTHING ELSE: the SLUR to the main note went home in session 724
                    // (an ordinary slur — ElementCoordinator.WithGraceSlurs). The DOTS went home
                    // in session 315 with the stem they are measured
                    // against: DrawNote's dot column hangs its flag support off the stem it has
                    // just drawn, so a grace's dot now moves with the SHORTENING, which is what
                    // LilyPond does and what a flat side-model stem could not do
                    // (scratch/p315/measurements.md).
                    // The beam needs the run's head geometry, which is what this loop gathers.
                    double lowestY = double.MaxValue, highestY = double.MinValue;
                    foreach (var head in note.Heads)
                    {
                        double hy = os.YUp(staffMiddleY + head.StaffPosition / 2.0,
                            drawnStaff, g.MeasureIndex);
                        lowestY = Math.Min(lowestY, hy);
                        highestY = Math.Max(highestY, hy);
                    }
                    headX.Add(currentX);
                    // A stem-up stem stands on the BOTTOM of the head column and is measured
                    // from its TOP — Stem::chord_start_y is head_positions(me)[my_dir], the
                    // top head for UP (lily/stem.cc:114-122), while the drawn extent starts
                    // at the other end. For a single head the two are one number.
                    headY.Add(lowestY);
                    headTopY.Add(highestY);
                    beamCounts.Add(BeamCountForDuration(note.BaseDuration.Denominator));
                    stemUps.Add(note.StemUp);
                    headIndex++;
                }

                // THE BEAM AND THE STEMS UNDER IT. Every other stem in the run is the
                // ordinary engraver's now; these are not, because a beamed stem ends ON the
                // beam and the beam is the grace's own — its thickness, its length-fraction
                // and the rule for which columns it covers are all stated for the grace and
                // for nothing else (HANDOFF §2 U8 ⒝2 keeps the prefix and the quant here).
                // The ordinary pass is told to leave these columns alone through the same set
                // an ordinary beam uses (SharedRenderer.BuildBeamedItemsSet).
                // LILYPOND-REF: scm/music-functions.scm:652-656 score-grace-settings —
                //   ((Voice Stem direction ,UP) (Voice Slur direction ,DOWN)): grace
                //   stems are forced up regardless of pitch, and the auto-slur bows down — a
                //   lower voice's run DOWN (GraceColumnInfo.StemDown, make-voice-props-set).
                // The beam's own height comes from the QUANTER, in the layout stage
                // (GraceNoteEngraver.QuantGraceBeam) — the renderer places it, it does not
                // decide it. The pair is in staff positions at the beam's OUTER STEMS, which
                // is where BeamScoringProblem.Solve answers (its last step is AtOuterStems);
                // they land in this frame through the staff middle and the ossia affine.
                // ⚠️ This comment said "at the beam's drawn ends" until 2026-08-01, and the
                //   renderer below believed it — that misreading was half the grace beam's
                //   residual (ledger beam.quant.grace.left).
                (double, double)? beamEnds =
                    g.BeamLeftY is { } bl && g.BeamRightY is { } br
                        ? (os.YUp(staffMiddleY + bl / 2.0, drawnStaff, g.MeasureIndex),
                           os.YUp(staffMiddleY + br / 2.0, drawnStaff, g.MeasureIndex))
                        : null;
                DrawGraceBeam(headX, headY, headTopY, beamCounts, stemUps, eff, graceFont,
                    beamEnds, beamedPrefix, GraceNoteItem.BeamRanksOf(g.Columns), gc);

                // The grace slur (last grace column → main note) is NOT drawn here any more:
                // since session 724 it is an ordinary slur, laid out with the rest
                // (ElementCoordinator.WithGraceSlurs) and drawn by DrawSlurs.
            }
        }
    }

    /// <summary>
    /// Draws a grace group on a TAB staff: each grace note becomes a small fret
    /// number on its string line (resolved from the note's MIDI pitch + tuning),
    /// scaled by the grace scale. No stems, beams, slurs, or ledger lines — tab
    /// grace notes are just the shrunken digits ahead of the main fret.
    /// </summary>
    private static void DrawTabGraceNotes(ScoreTextMetrics fonts, GraceNoteLayout g, double syUp, TuningType tuning,
        ClefType clef, int transposition, IDrawingContext gc)
    {
        double tabTopY = syUp - g.StaffYOffset;
        double stringSpace = EngravingDefaults.TabStringSpace(Tunings.GetStringCount(tuning));
        // Tab grace digits sit only slightly below the main fret size (NOT the notehead
        // grace scale, GraceNoteItem.ScaleFactor): on a tab staff the fret number IS the
        // note, so the size contrast that reads as "grace" in notation would here just
        // make the digit illegibly tiny.
        int stringCount = Tunings.GetStringCount(tuning);
        double fontSize = TabFretEm(fonts, stringCount) * TabGraceFretScale;
        // The columns are the ones the layout reserved (SpacingRules.GraceColumns), the same
        // as for a notation grace. ⚠️ LILYSHARP-OWN, and knowingly so: LilyPond's TabStaff
        // draws no stem and no beam, so its grace run has no Beam grob and this geometry has
        // no twin to be measured against (HANDOFF §1 ④ — a tab beam reads -76.5 through that
        // path). What is NOT own is the step: reading the reserved columns rather than a
        // literal 1.2 is what keeps the drawn digits inside the room the spacing gave them.
        using (gc.Source(g.SourcePosition))
        {
            foreach (var d in TabGraceDigits(fonts, g, tuning, clef, transposition))
            {
                double noteY = tabTopY - (d.StringNum - 1) * stringSpace;
                // No occluding box: the string line is broken around this digit instead, and
                // the bite was booked by the tab staff pass (SharedRenderer.Tab —
                // TabGraceDigits is the shared producer, so the hole and the glyph cannot
                // disagree about where the digit is).
                // A dead grace note: the cross in the number's place, as a full-size dead note's
                // (DrawTabFret), at the grace digit's scale (2026-11-13, rock/r-06).
                if (d.IsDead)
                {
                    gc.DrawGlyph(Music(MusicGlyph.NoteheadXBlack), d.CenterX - d.Width / 2, noteY,
                        FontSize * TabDeadHeadScale * TabGraceFretScale * d.Scale, Color.Black);
                    continue;
                }
                double size = fontSize * d.Scale;
                gc.DrawText(d.Text, d.CenterX,
                    noteY - LilySharp.Core.Svg.Layout.TabConstants.FretBaselineDrop(fonts, stringCount, d.Text, size),
                    size, TextRole.TabFret,
                    LilySharp.Core.Svg.Layout.TabConstants.FretStyle(fonts, stringCount), TextAnchor.Middle, Color.Black);
            }
        }
    }

    /// <summary>One tab grace digit: which string it sits on, its text, and its drawn span.</summary>
    /// <param name="IsDead">The head is a dead note: the cross is drawn for the number, and
    /// <paramref name="Width"/> is the cross's.</param>
    /// <param name="Scale">The digit's size against an ordinary grace digit's: a cue's magstep
    /// (<see cref="EngravingDefaults.CueScale"/>) for a grace written inside <c>cue { }</c>, 1
    /// elsewhere. <paramref name="Width"/> is already at it.</param>
    internal readonly record struct TabGraceDigit(
        int StringNum, string Text, double CenterX, double Width, bool IsDead = false, double Scale = 1);

    /// <summary>
    /// The fret digits a tab grace run draws — the ONE producer, read both by the renderer
    /// that draws them and by the tab staff pass that has to break its string lines around
    /// them.
    /// </summary>
    /// <remarks>
    /// The two used to be impossible to disagree because there was only one of them (the
    /// digit painted its own opaque box). With the box replaced by a hole in the line, the
    /// hole is computed in a different pass from the glyph — so the geometry has to come from
    /// a single place or the two drift, which is the defect this repository keeps re-finding
    /// under other names.
    /// </remarks>
    internal static IEnumerable<TabGraceDigit> TabGraceDigits(
        ScoreTextMetrics fonts, GraceNoteLayout g, TuningType tuning, ClefType clef, int transposition)
    {
        int[] tuningArray = Tunings.GetTuning(tuning);
        int octaveShift = Tunings.SoundingShift(clef, transposition);
        double fontSize = TabFretEm(fonts, tuningArray.Length) * TabGraceFretScale;
        var colX = g.ColumnOffsets;
        // A grace number stands under its grace head's centre (EngravingDefaults.TabGraceHeadCenterOffset).
        double originX = g.X + EngravingDefaults.TabGraceHeadCenterOffset;
        double currentX = originX;
        int headIndex = 0;
        foreach (var note in g.Columns)
        {
            if (!colX.IsDefault && headIndex < colX.Length)
                currentX = originX + colX[headIndex];
            headIndex++;
            // A grace inside `cue { }` is a cue's size on the tab too, as its head is on the staff
            // (GraceColumnInfo.ContextFontSizeStep). LilyPond's TabNoteHead takes the CueVoice's
            // fontSize on top of the grace's own −4 (2.26.0, Lab sessions/p1447/cue: 0.8729 against
            // an ordinary grace number's 1.3862 = magstep(−4)). Until session 1447 the tab drew it
            // at an ordinary grace's size. The digit keeps the ordinary grace's centre — the axis
            // every other reader of a grace digit takes.
            double cue = note.ContextFontSizeStep == 0
                ? 1 : LilySharp.Core.Svg.Layout.EmmentalerDesignSize.Magstep(note.ContextFontSizeStep);
            // ONE DIGIT PER HEAD: a tab chord prints a fret number on every string it sounds,
            // and a grace chord is no different. The resolver is asked per head so two pitches
            // of one column can land on two strings.
            // ⚠️ THE DIGITS ARE NOT SPREAD HORIZONTALLY. A tab chord's members stand on
            // different STRING LINES, so the seconds shift a notation staff needs has no
            // counterpart here — which is why this loop asks GraceColumnHeads for nothing.
            foreach (var head in note.Heads)
            {
                // When no string gives the pitch, CalculateFret would clamp it to the lowest
                // string — fret 0 below it, a fret past 24 above — a note that is not the one
                // written. The tab leaves it out, as it does a main note there
                // (NoteItem.TabOutOfRange) and a chord member there (TabResolver). Until session
                // 1445 the page drew the 0 below, until session 1446 the fret above (51 on a
                // guitar's low E for a g''').
                if (!Tunings.IsFrettable(head.Midi + octaveShift, tuningArray))
                    continue;
                // The '\N' written on the grace note, when there is one. A string number is
                // not a grob but the resolver's INPUT, so a grace can honour it although it
                // is not a measure item (GraceHeadInfo.StringNumber); 0 means "pick a string".
                var (stringNum, fret) = Tunings.CalculateFret(
                    head.Midi + octaveShift, tuningArray, head.StringNumber ?? 0);
                string fretText = fret.ToString();
                yield return new TabGraceDigit(
                    stringNum, fretText, currentX,
                    head.IsDead
                        ? TabDeadHeadWidth * TabGraceFretScale * cue
                        : LilySharp.Core.Svg.Layout.TabConstants.FretGlyphWidth(fonts, tuningArray.Length, fretText, fontSize * cue),
                    head.IsDead, cue);
            }
        }
    }

    /// <summary>Number of beams/flag-hooks for a duration denominator
    /// (8th=1, 16th=2, 32nd=3, …); 0 for quarter and longer.</summary>
    private static int BeamCountForDuration(int denominator)
    {
        int beams = 0;
        for (int d = denominator; d >= 8; d /= 2) beams++;
        return beams;
    }

    /// <summary>
    /// Draws a grace group's BEAM over the columns it covers, and the stems that end on it.
    /// Nothing when the group has no beam — every other stem, flag and stroke in the run is
    /// the ordinary engraver's.
    /// </summary>
    /// <remarks>
    /// ⚠️ WHY THIS IS STILL THE GRACE'S OWN AND THE STEMS BESIDE IT ARE NOT. A beamed stem
    /// ends ON the beam, so it cannot be drawn without it; and the beam is a grob LilyPond
    /// states separately for the grace —
    /// LILYPOND-REF: scm/music-functions.scm:636-650 general-grace-settings —
    ///   <c>(Voice Beam beam-thickness 0.384)</c> and <c>(Voice Beam length-fraction 0.8)</c>,
    ///   against 0.48 in scm/define-grobs.scm — plus the PREFIX rule, which is measured and
    ///   not derived: the beam covers the leading run of head columns and stops at the first
    ///   rest, so <c>{ d'16 e'16 r16 f'16 }</c> quants to the same four digits as
    ///   <c>{ d'16 e'16 }</c> and the <c>f'</c> takes a flag (scratch/p308/lp2/measurements.md).
    /// LILYPOND-REF: scm/music-functions.scm:652-656 score-grace-settings — grace
    ///   stems are forced UP (so a stem-up beam stacks its secondary beams toward
    ///   the heads, i.e. downward on the page). The ordinary pass is told the same, at the
    ///   item (SharedRenderer.DrawStaffMeasures).
    /// LILYPOND-REF: scm/music-functions.scm:666-674 make-voice-props-set — a lower voice's
    ///   graceSettings name no direction, so its run is DOWN (<paramref name="stemUps"/>): the
    ///   stems stand on the TOP heads, the beam hangs below, the secondaries stack upward.
    /// LILYPOND-REF: lily/beam.cc secondary beams translated by beam-thickness + gap.
    /// </remarks>
    /// <param name="stemUps">Each column's own stem direction (GraceColumnInfo.StemDown) — both,
    /// in a kneed run (session 935).</param>
    /// <param name="beamEnds">
    /// The quanted beam's Y at its two OUTER STEMS, from GraceNoteEngraver.QuantGraceBeam —
    /// which is where BeamScoringProblem.Solve answers, its last step being AtOuterStems.
    /// ⚠️ NOT at the beam's drawn ends: those sit half a stem thickness further out, and
    /// reading these two numbers there draws a flatter line than the one that was scored.
    /// ⚠️ Not optional in practice either: the fallback is the pre-2026-08-01 device —
    /// equal-length stems with the beam parallel to the head contour — which is off
    /// LilyPond's quant grid entirely. It survives only for a group the layout could not
    /// quant (a test constructing a GraceNoteLayout by hand), and it now shares this frame,
    /// its stem ends being at the stems by construction.
    /// </param>
    /// <param name="headFont">
    /// The font the HEADS came out of — an up stem attaches at that font's head advance, so
    /// the stem stands where the drawn head ends and not where a scaled 20 would have.
    /// </param>
    /// <param name="ys">Each column's stem FOOT — the bottom of its head column.</param>
    /// <param name="topYs">Each column's stem TIP ANCHOR — the top of its head column,
    /// which is what a stem's LENGTH is measured from for an up stem
    /// (Stem::chord_start_y, lily/stem.cc:114-122). Equal to <paramref name="ys"/>
    /// entry for entry unless a column is a chord.</param>
    /// <param name="beaming">The beamed prefix's beamlet counts and line ranks
    /// (GraceNoteItem.BeamRanksOf), entry for entry with the first <paramref name="beamedCount"/>
    /// heads (a rest ends the prefix, so none stands among them).</param>
    private static void DrawGraceBeam(
        List<double> xs, List<double> ys, List<double> topYs, List<int> beamCounts, List<bool> stemUps,
        double scale,
        MusicFontDesign headFont,
        (double Left, double Right)? beamEnds, int beamedCount,
        (BeamSubdivision.StemBeaming[] Stems, BeamSubdivision.StemRanks[] Ranks)? beaming,
        IDrawingContext gc)
    {
        // ONE COLUMN IS A FLAG, NOT A BEAM, and the ordinary pass has already drawn it: the
        // gate is the same one BuildBeamedItemsSet applies when it decides which columns to
        // withhold from that pass, so the two cannot disagree about who draws a stem.
        if (beamedCount < 2 || xs.Count == 0) return;

        // A grace stem is drawn exactly as wide as a full-size one.
        // LILYPOND-REF: lily/stem.cc:909-913 Stem::thickness = thickness x line_thickness.
        //   The property is declared 1.3 at scm/define-grobs.scm:3469, so a
        //   stem is 0.13 staff spaces wide — and a fontSize does not reach LINE thickness, so
        //   the grace scaling never touches it.
        // ⚠️ MEASURED, not read (audit/lp-geometry/probes/grace-stem-frame.ly): thickness 1.3
        //   and a drawn stem extent 0.130000 wide in BOTH the grace book and the full-size
        //   control, with the stem standing 0.065 left of its notehead's right edge in both.
        //   Ledger grace.stem.thickness (and its full-size control, exact from the first run).
        double stemThick = EngravingDefaults.StemThickness;
        // THE FALLBACK LENGTH, and its only reader since session 315 took the dots home —
        // see GraceNoteEngraver.StemLength for what it departs from.
        double stemLen = GraceNoteEngraver.StemLength(scale);
        // THE one house for where a stem stands, and the whole point of using it here: it is
        // the expression the beam was SCORED in (BeamScoringProblem's StemXOf reads the same
        // LayoutUtilities.StemX from the same head font) and the one the collision collector
        // reads. Spelling it a second time here is what let the two frames drift — the second
        // spelling pulled the stem back by half a SCALED thickness while the quanter used the
        // unscaled one, and nothing observed either.
        // ⚠️ NOT PORTED — the per-duration grace head, in the STEM's frame: this argument
        //   decides where an up stem attaches, and it must follow the head the ordinary pass
        //   actually draws. That pass resolves the glyph from the duration
        //   (MusicGlyphs.Notehead in DrawNote/DrawChord), so a beamed grace whose
        //   column is longer than an eighth would attach its stem at a black head's width
        //   while a half head is drawn. Unreachable as it stands — a beam needs two columns
        //   of an eighth or shorter, so every column this method sees is a black head — and
        //   spelt as a constant rather than read off the column because THIS method is not
        //   handed the durations, only their beam counts.
        //   LILYPOND-REF: lily/note-head.cc:207 internal_print — the glyph comes from the
        //     duration log.
        const int graceHeadNoteValue = 4;
        // Each stem stands on its OWN side of its head (stemUps — a kneed beam has both);
        // The BEAM's side (GraceNoteItem.BeamStemUpOf) is the quanter's; here only the stack's side is.
        double StemX(int i) =>
            LayoutUtilities.StemX(xs[i], up: stemUps[i], graceHeadNoteValue,
                NoteheadStyle.Default, headFont);
        // Stem end: the up-stem runs from the head to stemLen above it — up is larger
        // Y-up, so add in the native page Y-up frame. Only the FALLBACK reads it (a group
        // the layout could not quant); a quanted beam gives every stem its own end.
        // A lower voice's DOWN stem (GraceColumnInfo.StemDown) runs the other way, from the top
        // head down past the bottom one.
        double StemEndY(int i) => stemUps[i] ? topYs[i] + stemLen : ys[i] - stemLen;
        // The stem's FOOT is the head at the far end from the beam, at that head's own
        // attachment point (StemAttachYOffset, the grace font's).
        // MEASURED (2.26.0, Lab sessions/p1378/m b3): `grace { g'8 a' }` begins its stems 0.114
        // from the heads' centres, as an unbeamed grace's; Lily# began them at the centres until
        // session 1378.
        double StemFootY(int i) => (stemUps[i] ? ys[i] : topYs[i])
            - StemAttachYOffset(NoteheadStyle.Default, stemUps[i], graceHeadNoteValue, headFont);

        // OVER THE PREFIX, NOT OVER THE RUN. beamedCount is GraceNoteEngraver.BeamedPrefix —
        // the same sentence the reservation, the quanter and the ordinary pass's withholding
        // set read — counted over the columns that HAVE HEADS, which is exactly what reaches
        // this method (a rest contributes no entry, having no stem). So the stack depth is
        // the prefix's too: a 32nd standing AFTER the beam is a flag the ordinary pass drew,
        // and letting its beam count into maxBeams would space this beam's lines for a
        // level it never draws (BeamTranslationOf takes maxBeams).
        int maxBeams = 0;
        for (int i = 0; i < beamedCount && i < beamCounts.Count; i++)
            maxBeams = Math.Max(maxBeams, beamCounts[i]);
        if (maxBeams == 0) return;

        // Beamed group. The beam is ONE straight line at a fixed stem length above
        // the heads; each stem then runs from its head to that SLOPED line at its own
        // x (a fixed per-stem length would leave the inner stems short of the beam and
        // read as jagged). The beam ends extend half a stem past the outer stems so
        // the corner squares off against the vertical stem edge.
        // LILYPOND-REF: lily/beam.cc — stems terminate on the beam; beam.cc:631
        //   horizontal_[dir] += dir * stem_width / 2 (flush end).
        // The quanter's frame: BeamScoringProblem.Solve ends in AtOuterStems, so what comes
        // back is the scored line's Y AT THE OUTER STEMS — not at the beam's drawn ends,
        // which sit half a stem thickness further out (lily/beam.cc:631). Anchoring the line
        // at the stems is therefore the whole of it: evaluated back out at the drawn ends it
        // reproduces the configuration the scorer chose, and evaluated at any inner stem it
        // gives that stem its length. Reading these two numbers at the EDGES instead drew the
        // configuration flattened by 0.13 / x_span, which is where +-0.014991541 of the
        // grace beam's residual came from (ledger beam.quant.grace.left).
        // THE PREFIX'S OUTER STEMS, not the run's: the quanter scored this beam over
        // [0, beamedCount) and answered AT ITS OUTER STEMS, so anchoring it anywhere else
        // draws a configuration the scorer never chose.
        int last = beamedCount - 1;
        double edgeL = StemX(0), edgeR = StemX(last);
        double beamLeftY = beamEnds?.Left ?? StemEndY(0);
        double beamRightY = beamEnds?.Right ?? StemEndY(last);
        double span = edgeR - edgeL;
        double beamSlope = span > 0.001 ? (beamRightY - beamLeftY) / span : 0.0;
        double BeamY(double x) => beamLeftY + beamSlope * (x - edgeL);

        // EACH LINE STANDS AT ITS RANK, and each stem runs THROUGH the lines to the one of its
        // extreme rank toward its own side (GraceNoteItem.BeamRanksOf — LilyPond's rank walk).
        // Without a knee that is the old picture (the secondaries hang toward the heads, every
        // stem ends on the primary); in a knee the stack can stand on either side.
        // MEASURED (2.26.0, Lab sessions/p935/lp knee.ly — beam-segments' vertical-count): KA
        // (d16 turned down, e16; the beam UP) stacks the second line ABOVE the first, the down
        // stem of d ending at the first line's lower face and the up stem of e at the second
        // line's upper face; KF (d16 up, e16 f16 turned down; the beam DOWN) stacks it BELOW.
        // And (Lab sessions/p944/lp kneedump2.ly SC) `d8 (down) e16` stacks e's beamlet BELOW the
        // UP beam, e's stem ending on the primary — not on the first stem's head side.
        // Drawn to the far line's centre, as every beamed grace stem is (ledger
        // stemdir.grace.down.beamed.first-stem).
        // LILYPOND-REF: lily/beam.cc:1113-1157 Beam::calc_stem_y — beam_translation * beam_multiplicity[stem_dir].
        if (beaming is not { } bm || bm.Ranks.Length != beamedCount) return;
        double stackTrans = EngravingDefaults.BeamTranslationOf(
            EngravingDefaults.GraceBeamThickness, EngravingDefaults.GraceBeamLengthFraction, maxBeams);
        double StemTipY(int i) => BeamY(StemX(i))
            + stackTrans * bm.Ranks[i].Multiplicity(stemUps[i] ? 1 : -1);
        using (gc.Kind("stem"))
            for (int i = 0; i < beamedCount; i++)
                gc.DrawLine(StemX(i), StemFootY(i), StemX(i), StemTipY(i), Color.Black, stemThick);

        // A grace beam's thickness is DECLARED, not scaled: scm/music-functions.scm:635-648
        // general-grace-settings has (Voice Beam beam-thickness 0.384) where
        // scm/define-grobs.scm declares 0.48, and the
        // gap between its lines follows from that (lily/beam.cc:130-145). Both are the numbers
        // the QUANTER was handed (GraceNoteEngraver passes the same two constants), so drawing
        // from anything else draws a beam that is not the configuration that was scored.
        // ⚠️ It used to be BeamThickness × scale with scale = magstep(-3) = 0.7071 — 0.339411
        // thick, 0.572757 apart, against LilyPond's 0.384 and 0.648. The grace's HEADS scale by
        // magstep(-3); its beam does not, and the two are different numbers (0.7071 vs 0.8).
        // MEASURED on 2.26.0 (audit/lp-geometry/probes/beam-grace.ly): the grace Beam grob's
        // drawn height is 1.390 = 0.384 + 0.648 + its own dy 0.358, against 1.480 = 0.48 +
        // 0.81 + 0.19 for the full-size control. Ledger grace.beam.thickness / .stack-gap.
        double beamThick = EngravingDefaults.GraceBeamThickness;
        double beamTrans = EngravingDefaults.BeamTranslationOf(
            EngravingDefaults.GraceBeamThickness,
            EngravingDefaults.GraceBeamLengthFraction,
            maxBeams);
        // The beam's ends reach half a stem thickness past its outer stems — the SAME
        // unscaled 0.065 the quanter measured its x_span_ with, so the corner lands exactly
        // on the scored configuration and squares off against the stem's own edge.
        // LILYPOND-REF: lily/beam.cc:631 horizontal_[d] += d * stem_width / 2.
        // Ledger grace.beam.overhang.left / .right.
        double halfStem = stemThick / 2;

        // LILYPOND-REF: lily/lookup.cc Lookup::beam — the beam quad is a parallelogram
        // (sloped by `slope` over `width`, thickness `thick`) whose corners are offset
        // by the blot so the ends stay vertical.
        // A beam is a PARALLELOGRAM with vertical ends (LP Lookup::beam): a plain
        // sloped thick line caps its ends perpendicular to the slope and leaves a
        // triangle poking past the vertical stem. Corners are the left/right ends
        // (extended half a stem) at ±half the (vertical) beam thickness.
        double beamHalf = beamThick / 2;
        void Beam(double xL, double xR, double off)
        {
            double yL = BeamY(xL) + off, yR = BeamY(xR) + off;
            // Quad corner offsets flip with the Y-up frame so each vertex keeps its
            // original device Y (and emit slot).
            using var kind = gc.Kind("beam");
            gc.DrawFilledQuad(
                (xL, yL + beamHalf), (xR, yR + beamHalf),
                (xR, yR - beamHalf), (xL, yL - beamHalf), Color.Black);
        }

        // THE SEGMENTS ARE THE ORDINARY BEAM'S: each rank merged across the stems that carry it,
        // a rank one stem carries alone a BEAMLET (beamlet-default-length 1.1, capped at 0.75 of
        // the gap to the neighbour). Until session 944 a grace beam drew only the lines two
        // neighbours share, and no beamlet. MEASURED (2.26.0, Lab sessions/p944/lp mixed.ly):
        // `\grace { d16 e8 f16 }` — d's beamlet 1.128 long to the right (the cap: 0.75 x 1.418 +
        // 0.065) and f's 1.165 to the left.
        // LILYPOND-REF: lily/beam.cc:457-631 Beam::calc_beam_segments.
        var stems = new BeamSubdivision.StemBeaming[beamedCount];
        for (int i = 0; i < beamedCount; i++)
            stems[i] = bm.Stems[i] with { X = StemX(i) };
        var segments = BeamSubdivision.RentSegments();
        BeamSubdivision.CalcBeamSegments(stems, bm.Ranks,
            EngravingDefaults.BeamletLength, EngravingDefaults.BeamletMaxLengthProportion,
            halfStem, segments);
        // Drawn nearest-rank first — the primary, then outward — the order the levels were drawn
        // in before, so a page whose beam did not change keeps its bytes.
        int farthest = 0;
        foreach (var seg in segments)
            farthest = Math.Max(farthest, Math.Abs(seg.Rank));
        for (int reach = 0; reach <= farthest; reach++)
            foreach (var seg in segments)
                if (Math.Abs(seg.Rank) == reach)
                    Beam(seg.XLeft, seg.XRight, seg.Rank * beamTrans);
        BeamSubdivision.GiveSegments(segments);
        // Beamed acciaccatura would carry the slash on the beam itself
        // (Beam.stencil = slashed-stencil); not yet ported — only the lone-note
        // flag dash above is. acciaccatura groups are almost always a single note.
    }

    /// <summary>
    /// Draws the acciaccatura slash: a diagonal stroke through the (up) stem just
    /// below the flag, lower-left to upper-right, with the stem top as origin.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: mf/feta-flags.mf:1228-1260 "grace dash (up)" (flags.ugrace) —
    ///   stroke from z1=(-hip_width·0.72, -foot_depth·0.72) to z2=(hip_width, -flare),
    ///   pen = 1.5·stemthickness; with flare = 1 ss, foot_depth = 3 ss,
    ///   hip_width = upflag_width − hip_thickness/2,
    ///   upflag_width = .65·notehead_width + stemthickness/2,
    ///   hip_thickness = linethickness + .069 ss. All scaled by the grace scale.
    /// LILYPOND-REF: mf/feta-flags.mf:1263-1298 downflag_width, "grace dash (down)" (flags.dgrace) —
    ///   the same stroke with flare = .99 ss, foot_depth = total_depth = 2.85 ss and
    ///   hip_width = downflag_width − hip_thickness/2 (downflag_width = .833·notehead_width +
    ///   stemthickness/2, feta-flags.mf:30), then y_mirror_char: it hangs UP from the end of a
    ///   down stem. A lower voice's acciaccatura reaches it (MusicItem.GraceStemDown).
    /// </remarks>
    private static void DrawGraceSlash(double stemX, double stemEndY, double scale, bool stemUp,
        IDrawingContext gc)
    {
        const double hipDepthRatio = 0.72;
        double footDepth = stemUp ? 3.0 : 2.85;   // staff spaces
        double flare = stemUp ? 1.0 : 0.99;       // staff spaces
        double flagWidth = (stemUp ? 0.65 : 0.833) * EngravingDefaults.NoteheadBlackWidth
                         + EngravingDefaults.StemThickness / 2;
        double hipThickness = EngravingDefaults.LineThickness + 0.069;
        double hipWidth = flagWidth - hipThickness / 2;

        // feta y is up; the page frame is now Y-up too, so a feta y of -k is k
        // staff-spaces below the stem end (= −k in Y-up). The down glyph is the same
        // stroke mirrored (y_mirror_char), so its y's change sign.
        double sign = stemUp ? 1 : -1;
        double x1 = stemX - hipWidth * hipDepthRatio * scale;
        double y1 = stemEndY - sign * footDepth * hipDepthRatio * scale;   // the foot, toward the head
        double x2 = stemX + hipWidth * scale;
        double y2 = stemEndY - sign * flare * scale;                       // the hip, at the flag
        using var kind = gc.Kind("graceSlash");
        gc.DrawLine(x1, y1, x2, y2, Color.Black, 1.5 * EngravingDefaults.StemThickness * scale);
    }


}
