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
using System.Globalization;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;

namespace LilySharp.Core.Svg.Layout;

/// <summary>
/// Builds vertical and horizontal skylines for collision detection.
/// </summary>
/// <remarks>
/// LILYPOND-REF: lily/page-layout-problem.cc:1075-1124 build_system_skyline()
/// LILYPOND-REF: lily/skyline.cc
/// </remarks>
internal sealed class SkylineBuilder
{
    private readonly double _staffHeight;

    /// <summary>
    /// The faces this score's text is measured against — a FIELD because a builder is
    /// built per score and every text quantity it reserves has to come from the same
    /// answer. Defaults to the bundled faces so a builder made without one (tests,
    /// geometry probes) behaves exactly as it did before scores could name a face.
    /// </summary>
    private readonly Rendering.ScoreTextMetrics _fonts;

    // Set while AddEdgeStaffInk seeds the PAGE BREAKER's silhouette (pureBeams): a flag goes in as
    // its glyph's box, its pure height, instead of its outline (MergeFlagInk).
    private bool _pureFlagBoxes;

    /// <summary>
    /// The score this builder serves, when the caller gave it — what the line-start meter seed
    /// needs to find the system's shared time column (<see cref="SeedLineStartMeter"/>). Null
    /// for a builder made without one (tests, geometry probes): that seed is then skipped.
    /// </summary>
    private readonly MultiStaffScore? _score;

    public SkylineBuilder(double staffHeight, Rendering.ScoreTextMetrics? fonts = null,
        MultiStaffScore? score = null)
    {
        _staffHeight = staffHeight;
        _fonts = fonts ?? Rendering.ScoreTextMetrics.Bundled;
        _score = score;
    }

    /// <summary>
    /// Builds vertical skylines for a multi-staff system.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/page-layout-problem.cc:1075-1124 build_system_skyline()
    ///
    /// The skylines track the vertical extent of all music elements:
    /// - UP skyline: highest point at each X position (notes above staff, stems up)
    /// - DOWN skyline: lowest point at each X position (notes below staff, stems down)
    /// </remarks>
    public (VerticalSkyline Up, VerticalSkyline Down) BuildSystemSkylines(
        MultiStaffScore score,
        ImmutableArray<MeasureLayout> measureLayouts,
        double systemHeight = 0,
        double systemLeft = double.NaN,
        ImmutableArray<BeamLayout> firstStaffBeams = default,
        ImmutableArray<BeamLayout> lastStaffBeams = default,
        ImmutableArray<StaffGroupLayout> placed = default,
        IReadOnlyList<(VerticalSkyline Up, VerticalSkyline Down)>? staffSkylines = null,
        bool pureBeams = false,
        Func<Staff, ImmutableDictionary<RestShiftKey, double>>? restShiftsOf = null)
    {
        var upSkyline = new VerticalSkyline(VerticalDirection.Up);
        var downSkyline = new VerticalSkyline(VerticalDirection.Down);
        // Building a system skyline merges ~5-8 boxes PER NOTE; resolving each
        // merge individually is O(K^2) (measured: the dominant layout allocation
        // on large scores). Batch the boxes and resolve once at the end.
        upSkyline.BeginBatch();
        downSkyline.BeginBatch();

        // The two staves the silhouette is built from, AS PLACED. Both the element and its
        // height come from the layout, and they travel together: naming one staff and then
        // measuring at another's height is the frame error HANDOFF 5.2.1 (2) keeps catching.
        var (firstStaff, firstLayout) = OuterStaff(score, placed, fromTop: true);
        var (lastStaff, lastLayout) = OuterStaff(score, placed, fromTop: false);
        // Y-up from the system ORIGIN down to that staff's MIDDLE line — the frame every
        // seed below is in. Half a staff for a five-line staff, 3.750000 for a six-string tab
        // staff, and further still where a text row leads the system.
        double firstStaffMiddleUp = MiddleUp(firstLayout, -_staffHeight / 2);
        // A beamed stem is DRAWN to the quanter's length, which is not what
        // Stem::calc_length gives an unbeamed one — the same "draws right, reserves
        // stale" double model BuildStaffSkylines had between staves. When the caller
        // supplies the drawn beams, the members' fixed stems are suppressed and the
        // beam's own outer edge is seeded instead, exactly as BuildStaffSkylines does.
        // audit/lp-geometry system.beam-{under,over}-notes.
        // LILYPOND-REF: lily/page-layout-problem.cc:1075-1124 build_system_skyline —
        //   the system stencil the page spaces by carries the real Beam ink, not a
        //   fixed-length stem model.
        // ...with the edge staff's GRACE columns, seeded where the drawn run stands — the
        // page's silhouette carries a grace's flag exactly as the staff's own profile does.
        // ...and a rest another voice pushed out of the staff WHERE IT WAS PUSHED TO, as the staff's
        // own profile has it: the page read it at its default place and set the next system on it
        // (owner's report 2026-11-01, a three-voice guitar's rest on a stem of the system below).
        // LILYPOND-REF: lily/page-layout-problem.cc:1093-1108 build_system_skyline merges the
        //   elements' own skylines, the rest's as Rest_collision placed it.
        AddEdgeStaffInk(firstStaff, measureLayouts, firstStaffMiddleUp, firstStaffBeams,
            systemLeft, upSkyline, downSkyline,
            EdgeGraceSeeds(score, firstStaff, measureLayouts), pureBeams,
            firstStaff is null ? null : restShiftsOf?.Invoke(firstStaff));
        SeedLineStartKey(score, firstStaff, measureLayouts, firstStaffMiddleUp, systemLeft,
            upSkyline, downSkyline);
        // ...and the COUNT over the top staff's multi-measure rests, the one piece of a rest's
        // ink outside the staff: the page's top spring and the title spring are floored on this
        // silhouette, and until 2026-10-16 it carried no number — a first system's "4" stood
        // against the title (the OMR's report). The same seed the staff's own profile takes.
        if (firstStaff is not null)
            MultiMeasureRestEngraver.SeedCountNumbers(score, firstStaff, measureLayouts, upSkyline,
                MultiStaffLayouter.NotationStaffLinesOf(firstStaff), MultiStaffLayouter.LineSpacingOf(firstStaff),
                middleUp: firstStaffMiddleUp);

        // Process bottommost staff for DOWN skyline (elements below the system)
        // LILYPOND-REF: lily/page-layout-problem.cc:1075-1124 build_system_skyline
        // Both top and bottom staves contribute to the system's vertical extent.
        double lastStaffMiddleUp = MiddleUp(lastLayout, _staffHeight / 2 - systemHeight);
        // ⚠️ THE SAME ELEMENT, NOT AN EQUAL ONE. This asks whether the bottom edge is a
        // different staff from the top one — the positional question OuterStaff's own remark
        // says this pairing is read with — and `Staff` is a RECORD, so `!=` answered a
        // different one: are their FIELDS equal. A score that puts one part on two staves
        // (`staff melody` written twice) builds two Staff records whose fields are all equal —
        // same clef, same instrument name, and literally the same Voices array instance,
        // because MeasureCollector keys its voice table by part name and the second collection
        // overwrites the first — so value equality called the two ends one staff and the
        // bottom edge seeded NOTHING: neither its ink nor its staff symbol.
        // MEASURED on `staff melody` twice against the same music written as two parts: the
        // system's down extent read 0.000000 where the two-part twin reads 1.545000, the
        // inter-system distance fell to the pair's basic-distance 12.000000 from 20.145000,
        // and the second system was drawn through the first system's lower staff.
        // ⚠️ It is not "a duplicate part anywhere": `bass melody melody` was always right and
        // `melody bass melody` was always wrong, because only the two ENDS are compared.
        // ⚠️ AND IT IS ASKED BY COUNTING, not by reference identity. `OuterStaff` takes
        // StaffGroups[0].Staves[0] and StaffGroups[^1].Staves[^1], so the two ends are the
        // same element exactly when the score has one staff — that is a fact about THIS
        // walk. `!ReferenceEquals` also gives the right answer today, but only because
        // RenderSpec.ToStaffGroups happens to call Staff.Create afresh per entry; resting on
        // that is resting on an invariant of another file, which is the shape HANDOFF 5.2
        // names (the same reason StackStaves asks for GapSpan instead of deciding it).
        // ⚠️ LILYSHARP-OWN: THE TWO-EDGE MODEL ITSELF. LilyPond has no such pair —
        // build_system_skyline merges EVERY element raised by its own translation
        // (page-layout-problem.cc:1093-1108), so an inner staff's ink is in its silhouette
        // too. Lily# takes the outer two because the interior is covered by the staves'
        // own alignment; that holds while the inner staves are no wider than the outer ones.
        int staffCount = 0;
        foreach (var g in score.StaffGroups)
            staffCount += g.StaffCount;
        // A system on which hara-kiri left ONE staff standing has one end, not two — the two
        // edges then name the same placed element, and it is seeded once.
        bool twoEnds = lastStaff is not null && staffCount > 1 && systemHeight > 0
            && !(firstLayout is { } fl && lastLayout is { } ll && fl.StaffIndex == ll.StaffIndex);
        if (twoEnds)
            AddEdgeStaffInk(lastStaff, measureLayouts, lastStaffMiddleUp, lastStaffBeams,
                systemLeft, upSkyline, downSkyline,
                EdgeGraceSeeds(score, lastStaff, measureLayouts), pureBeams,
                lastStaff is null ? null : restShiftsOf?.Invoke(lastStaff));
        if (twoEnds)
            SeedLineStartKey(score, lastStaff, measureLayouts, lastStaffMiddleUp, systemLeft,
                upSkyline, downSkyline);

        // ★ EACH EDGE STAFF SEEDS ITS OWN STAFF SYMBOL — BOTH its lines, not one each
        // (2026-07-28). It used to seed the outer pair, the first staff's TOP and the last
        // staff's BOTTOM, which is the same silhouette exactly while both ends are staves: the
        // lines this adds are interior, and a merge keeps the extreme. MEASURED inert on the
        // whole corpus.
        // ⚠️ WHAT IT IS FOR is the end that is NOT a staff. A text row draws no lines, so with
        // an independent lyrics row under the staff the system had no bottom line at all and
        // the profile under the syllables read 3.000000 (the down-stems) — while LilyPond's
        // floor there decomposes as 2.050000 (that very line) + the syllable's ascender +
        // padding 0.500000 (audit/lp-geometry lyrics.two-staff.two-verse.staff-to-lyric).
        // LILYPOND-REF: lily/page-layout-problem.cc:1093-1108 — build_system_skyline merges
        // EVERY element raised by its own translation, so a StaffSymbol's lines are in the
        // union whatever stands under them.
        // ⚠️ AND AT THE HEIGHT THAT STAFF WAS PLACED AT. The lines are the same element as
        // the notes above, so they take the same middle: the span is read off the layout
        // (a six-string tab staff spans 7.500000, not 4.000000) and the middle is the middle
        // of that span, which is what makes a tab staff's own line the extreme of its
        // silhouette (audit/lp-geometry page.tab-only.first-staff-refpoint).
        var firstSpan = StaffSpan(firstStaff, firstLayout, firstStaffMiddleUp);
        SeedSystemStaffSymbol(measureLayouts, systemLeft,
            seed: firstStaff is not null,
            firstSpan.TopLineY, firstSpan.BottomLineY, upSkyline, downSkyline);
        if (twoEnds)
        {
            var lastSpan = StaffSpan(lastStaff, lastLayout, lastStaffMiddleUp);
            SeedSystemStaffSymbol(measureLayouts, systemLeft,
                seed: true, lastSpan.TopLineY, lastSpan.BottomLineY, upSkyline, downSkyline);
        }

        // ★ AND THE NON-SPACEABLE ROWS STANDING ABOVE THE FIRST SPACEABLE STAFF, each at its
        // OWN translation. This is build_system_skyline's loop for the elements the two-edge
        // shortcut above cannot reach: the shortcut's argument is that the interior is covered
        // by the STAVES' own alignment, and a chord or lyric ROW is not a staff — it draws no
        // lines, its ink is its own, and until 2026-08-25 none of it was in the system's
        // silhouette at all. A system written `chords / lyrics / staff` therefore reported its
        // topmost ink as the MELODY's, several staff spaces below the rows actually printed
        // there, and the page's top spring was floored on that (user report, session 255).
        // LILYPOND-REF: lily/page-layout-problem.cc:1093-1108 build_system_skyline merges
        //   every element's own vertical-skylines raised by its dy, spaceable or not.
        // ⚠️ THE UP SIDE ONLY, and that is not an asymmetry in LilyPond's favour: the rows
        // hanging BELOW the last spaceable staff already reach the page through
        // LayoutEngine.LyricReservationBelowSystem, which walks them at their ALIGNMENT
        // MINIMUM (page-layout-problem.cc:593-599) rather than where they are drawn. Merging
        // them here as well would put the drawn distance into the same floor — one quantity,
        // two representations, HANDOFF 5.2.1②.
        // ⚠️ A ROW'S OWN SKYLINE IS ABOUT ITS TEXT BASELINE (MultiStaffLayouter's
        // BuildAllStaffSkylines merges RowSkylines/LyricRowInk there), which is where
        // LilyPond's VerticalAxisGroup reference point is, so the raise is that refpoint's
        // own Y-up offset — StaffLayout.Y less RefpointBelowTop.
        if (staffSkylines is { Count: > 0 } && !placed.IsDefaultOrEmpty)
        {
            foreach (var group in placed)
            {
                if (group.Staves.IsDefaultOrEmpty) continue;
                bool reachedStaff = false;
                foreach (var lay in group.Staves)
                {
                    if (lay.IsHidden) continue;
                    if (lay.StaffAffinity is null) { reachedStaff = true; break; }
                    if (lay.StaffIndex < 0 || lay.StaffIndex >= staffSkylines.Count) continue;
                    var rowSky = staffSkylines[lay.StaffIndex];
                    double refpointUp = lay.Y - (lay.RefpointBelowTop ?? _staffHeight / 2.0);
                    if (rowSky.Up is { IsEmpty: false } up)
                        upSkyline.Merge(up.Buildings, 0, refpointUp);
                }
                if (reachedStaff) break;
            }
        }

        upSkyline.EndBatch();
        downSkyline.EndBatch();
        return (upSkyline, downSkyline);
    }

    /// <summary>
    /// Seeds ONE edge staff's own ink — its notes, its drawn beams and its clef — into the
    /// system's silhouette. The clef is here with the notes because on a plain score it is
    /// the extreme ink in both directions, further out than any note that stays inside the
    /// staff, so it is what the page's springs are floored by.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/page-layout-problem.cc:1093-1108 <c>build_system_skyline</c> —
    /// each element's own skyline is raised by its own translation and merged, which is the
    /// order this keeps: the staff's ink is built in the staff's frame and only then put
    /// where the staff sits.
    /// <para>
    /// ⚠️ AN OSSIA IS ENGRAVED SMALL and its ink was not, until 2026-07-28. The staff SYMBOL
    /// already came out right because <see cref="StaffSpan"/> reads the placed layout's own
    /// height, but every notehead, stem, beam and clef seeded here read full-size
    /// <c>GlyphMetrics</c> while the renderer draws them inside a 0.7071 group — so an ossia
    /// reserved a full-size staff's room. MEASURED: the page's top spring was floored at
    /// <c>GlyphMetrics.ClefG.Top</c> on BOTH halves of books OSSK/OSSKN and the two solved
    /// the identical force 0.214493, where LilyPond solves 0.212184 against 0.213548 — the
    /// ossia's smaller ink never reached the page at all
    /// (audit/lp-geometry page.ossia-pair.compressed.first-staff-refpoint).
    /// </para>
    /// <para>
    /// ⚠️ SCALED IN ITS OWN FRAME AND RAISED AFTERWARDS, in that order, because the scale is
    /// anchored on the staff's MIDDLE line — the point the renderer's group is anchored on
    /// too. Scaling after the raise would move the staff as well as shrink it.
    /// </para>
    /// </remarks>
    private void AddEdgeStaffInk(
        Staff? staff, ImmutableArray<MeasureLayout> measureLayouts, double staffMiddleUp,
        ImmutableArray<BeamLayout> beams, double systemLeft,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline,
        GraceSeeds? graceSeeds = null, bool pureBeams = false,
        IReadOnlyDictionary<RestShiftKey, double>? restShifts = null)
    {
        // ★ THE STAFF'S OWN SIZE, asked for once and carried into the seeds, so that every
        // quantity BELONGING to this staff arrives already at its size and no seed multiplies
        // anything. That is LilyPond's shape (a grob reads its font, and the font is its
        // context's), and it replaced a post-hoc squeeze of the finished silhouette which
        // could only reach the Y axis — see StaffSize.
        var size = StaffSize.Of(staff);
        if (staff is not null)
        {
            // The breaker's silhouette prices a flag by its box (MergeFlagInk's pureBox).
            _pureFlagBoxes = pureBeams;
            try
            {
                AddStaffToSkylines(staff, measureLayouts, staffMiddleUp, upSkyline, downSkyline,
                    beams, restShifts, graceSeeds: graceSeeds);
            }
            finally
            {
                _pureFlagBoxes = false;
            }
            SeedClef(staff, staffMiddleUp, systemLeft, size, upSkyline, downSkyline);
            SeedLineStartMeter(staff, measureLayouts, staffMiddleUp, systemLeft, size, upSkyline, downSkyline);
            SeedLineEndMeter(staff, measureLayouts, staffMiddleUp, systemLeft, upSkyline, downSkyline);
            SeedBarlines(staff, measureLayouts, staffMiddleUp, upSkyline, downSkyline);
        }
        // The same fork as BuildInsideStaffSkylines: a tab's stems and beams are seeded from
        // the tab's own geometry, so the page spaces against the beam the tab really draws.
        if (staff is { IsTab: true })
            AddTabStemsAndBeamsToSkylines(staff, measureLayouts, staffMiddleUp, beams,
                upSkyline, downSkyline, pureBeams);
        else if (pureBeams)
            AddPureBeamStemsToSkyline(beams, staffMiddleUp, size, upSkyline, downSkyline);
        else
            AddBeamsToSkyline(beams, staffMiddleUp, size, upSkyline, downSkyline);
    }

    /// <summary>
    /// The grace seeds of an EDGE staff of the system silhouette: the staff's global index is
    /// found by identity among the score's staves (the same element, not an equal one — see
    /// the twoEnds remark in <see cref="BuildSystemSkylines"/>), and null when the staff is
    /// not one of them.
    /// </summary>
    private static GraceSeeds? EdgeGraceSeeds(
        MultiStaffScore score, Staff? staff, ImmutableArray<MeasureLayout> measureLayouts)
    {
        if (staff is null || score.GraceNotes.IsDefaultOrEmpty)
            return null;
        foreach (var (_, st, gi) in score.EnumerateStaves())
            if (ReferenceEquals(st, staff))
                return GraceSeedsFor(staff, gi, score.GraceNotes, score.Articulations, measureLayouts,
                    i => StaffAt(score, i));
        return null;
    }

    /// <summary>
    /// The system's outermost ELEMENT and the layout that placed it — the two the silhouette
    /// is built from. A text row draws no staff and returns none, exactly as before.
    /// </summary>
    /// <remarks>
    /// ⚠️ LILYSHARP-OWN: THE SELECTION IS DELIBERATELY THE OLD ONE, and it is a KNOWN
    /// deviation rather than an oversight: LilyPond's <c>build_system_skyline</c> merges
    /// EVERY element of the
    /// alignment (page-layout-problem.cc:1093-1108), so a system whose outermost element is a
    /// Lyrics or ChordNames row still has its STAVES in its own silhouette, while this puts
    /// nothing there. Changing it to "the outermost SPACEABLE staff" was tried and MEASURED on
    /// 2026-07-28: it drops book LYRHKG's inter-system floor from 8.900000 to 1.707200 and the
    /// staves interleave, because the lyric rows Lily# leaves OUT of the skyline are then no
    /// longer standing in for the staff that was left out with them.
    /// ⚠️ HALF THE PAIR WENT 2026-08-20: the rows (and the note-bound verses) are IN the
    /// paging silhouette now, X-resolved at their alignment minimum
    /// (<c>LayoutEngine.LyricReservationBelowSystem</c> →
    /// <c>PagingAugmentProgram.Builder.AddLyricBand</c>, audit/lp-geometry
    /// lyrics.band-floor.*), so they stand for themselves. The STAFF half remains: a
    /// multi-staff system whose outer element is a row still puts no staff in its own
    /// silhouette, guarded by the four LYRHKG points (lyrics.hara-kiri.grouper.*, all
    /// exact) — closing it is a measured move on those, not a side effect.
    /// <para>
    /// ⚠️ WHAT DID CHANGE is the HEIGHT, not the choice: the middle line and the line span now
    /// come from the layout, so a staff that is not four staff spaces tall is seeded where it
    /// was drawn (audit/lp-geometry <c>page.tab-only.first-staff-refpoint</c>).
    /// </para>
    /// <para>
    /// ⚠️ WITHOUT <paramref name="placed"/> there is no layout and the caller keeps its
    /// derived height — the skyline-less overloads, which want only the scalar extents.
    /// </para>
    /// </remarks>
    private static (Staff? Staff, StaffLayout? Layout) OuterStaff(
        MultiStaffScore score, ImmutableArray<StaffGroupLayout> placed, bool fromTop)
    {
        if (placed.IsDefaultOrEmpty)
        {
            // No layout (the skyline-less overloads): the model's own end, as before.
            var end = fromTop
                ? score.StaffGroups[0].PrimaryStaff
                : score.StaffGroups[^1].Staves[^1];
            return end.IsTextRow ? (null, null) : (end, null);
        }

        // ★ THE OUTERMOST ELEMENT THIS SYSTEM ACTUALLY PLACED — a staff hara-kiri removed is
        // not one. It used to be the model's end staff paired with the last layout by
        // position, and on a system where that staff was removed the pair still seeded it:
        // its clef, its rests and its five lines, at a middle derived from the SYSTEM height
        // because the hidden layout has none — i.e. at the system's bottom, under the lyric
        // row that really ends it. MEASURED (audit/lp-geometry book ROWH, systems 1..19: the
        // melody, a lyrics row, and the removed lower staff): the down profile reached 10.440
        // below the origin, the removed staff's treble clef, and floored every system gap at
        // 13.220 (17.820 with a second verse) where LilyPond puts 12.000; the lyric
        // reservation under the same systems reaches 5.775.
        // LILYPOND-REF: lily/page-layout-problem.cc:1093-1108 build_system_skyline — the
        //   elements merged are the alignment's LIVE ones; lily/hara-kiri-group-spanner.cc
        //   consider_suicide takes a removed staff out of the alignment altogether.
        // ⚠️ A text row at the edge still returns none: the rows below the last spaceable
        // staff reach the page through LyricReservationBelowSystem (see BuildSystemSkylines).
        StaffLayout? layout = null;
        foreach (var group in placed)
        {
            if (group.Staves.IsDefaultOrEmpty) continue;
            foreach (var lay in group.Staves)
            {
                if (lay.IsHidden) continue;
                layout = lay;
                if (fromTop) break;
            }
            if (fromTop && layout is not null) break;
        }
        if (layout is null)
            return (null, null);

        foreach (var (_, st, idx) in score.EnumerateStaves())
            if (idx == layout.StaffIndex)
                return st.IsTextRow ? (null, null) : (st, layout);
        return (null, null);
    }

    /// <summary>Y-up from the system origin down to a placed staff's MIDDLE line.</summary>
    /// <remarks>
    /// <c>MultiStaffLayouter.StaffRefpoint</c> read in this builder's frame.
    /// <para>
    /// ⚠️ A TAB STAFF IS NOT 4.000000 TALL, which is the whole reason the height comes from
    /// the layout: LilyPond's TabStaff sets <c>StaffSymbol.staff-space = 1.5</c> for every
    /// string count, so six strings span <c>(6-1) * 1.5 = 7.500000</c> and its middle line is
    /// 3.750000 below its top one (pinned by <c>tab.staff.line-span.{six,four}-string</c> and
    /// by <c>page.tab-only.first-staff-refpoint</c>).
    /// </para>
    /// <para>
    /// ⚠️ LILYSHARP-OWN: THE FALLBACK TO THE DERIVED VALUE IS A SECOND ANSWER FOR ONE
    /// QUANTITY, the shape HANDOFF 5.2.1② calls the worst — a main path and an approximate
    /// one, where a port can land on the copy that never runs. LilyPond has no such branch:
    /// <c>build_system_skyline</c> is handed the elements as placed
    /// (page-layout-problem.cc:1093-1108) and there is nothing to fall back to. It is here
    /// only because two skyline-less overloads exist for callers that want the scalar extents;
    /// the product path always passes the layouts, so what it serves today is tests, and it
    /// goes when those overloads do.
    /// </para>
    /// </remarks>
    private static double MiddleUp(StaffLayout? layout, double derived)
        => layout is { } lay && lay.Height > 0 ? lay.Y - lay.Height / 2.0 : derived;

    /// <summary>
    /// A placed staff's TOP and BOTTOM line, device-DOWN from the system origin — its middle
    /// widened by half its own span, so the two travel together. ⚠️ The LINES' extent, not the
    /// band's, on a notation staff of other than five lines (MultiStaffLayouter.LineExtentOf —
    /// a one-line staff's band is the five-line one, its line is one).
    /// </summary>
    private (double TopLineY, double BottomLineY) StaffSpan(Staff? staff, StaffLayout? layout, double middleUp)
    {
        if (staff is { IsTab: false, IsTextRow: false } && staff.Lines != 5)
        {
            var (low, high) = MultiStaffLayouter.LineExtentOf(staff, _staffHeight);
            return (-middleUp - high, -middleUp - low);
        }
        double half = (layout is { } lay && lay.Height > 0 ? lay.Height : _staffHeight) / 2.0;
        return (-middleUp - half, -middleUp + half);
    }

    /// <summary>
    /// Seeds the inter-system skylines with the outer staff LINES over the full
    /// drawn width. The renderer draws the staff lines from the system indent
    /// (under the clef/key prefix — see SharedRenderer), so the system skylines
    /// must carry the same roof/floor: built from music items only, the skyline
    /// was empty left of the first measure, which let a neighbouring system's
    /// left-margin grobs (the line-start bar number) sit level with this
    /// system's staff lines. Text rows (lead-sheet chords/lyrics) print no
    /// staff lines and get no seed. <paramref name="systemLeft"/> = NaN skips
    /// seeding entirely (callers that only read the scalar extents).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/page-layout-problem.cc:1075-1124 build_system_skyline —
    /// each staff's vertical-skyline includes the StaffSymbol grob, whose
    /// stencil spans the whole system width.
    /// </remarks>
    private static void SeedSystemStaffSymbol(
        ImmutableArray<MeasureLayout> measureLayouts, double systemLeft,
        bool seed, double topLineY, double bottomLineY,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (!seed || double.IsNaN(systemLeft) || measureLayouts.IsDefaultOrEmpty)
            return;
        double xRight = double.NegativeInfinity;
        foreach (var ml in measureLayouts)
            xRight = Math.Max(xRight, ml.X + ml.Width);
        if (xRight <= systemLeft)
            return;

        // Staff lines are given in device Y from the system top; translate to the
        // skyline's Y-up frame by negating. The caller names the line's CENTRE, and what
        // belongs in a skyline is its INK, so each outer line reaches half its own
        // thickness further out — the same fact SeedStaffSymbol carries, seen from the
        // system's frame instead of the staff's.
        double halfLine = EngravingDefaults.StaffLineThickness / 2.0;
        upSkyline.MergeBox(
            systemLeft, xRight, -topLineY + halfLine, -topLineY + halfLine);
        downSkyline.MergeBox(
            systemLeft, xRight, -bottomLineY - halfLine, -bottomLineY - halfLine);
    }

    // The clef's X comes from EngravingDefaults, not from a literal copied out of the
    // renderer. It was written here as `0.3` first, which took a number that is already
    // Lily#'s own invention and made a SECOND home for it — exactly the habit that let
    // `SystemSpacing * 0.5` sit next to a LILYPOND-REF for years. One home, marked as
    // ours, or the next reader cannot tell which of the two is the real one.

    /// <summary>
    /// Seeds the key signature a system prints at its head into both skylines, where the
    /// renderer draws it (the shared key column, <c>SharedRenderer.DrawSystem</c>).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-940 skyline_spacing — a KeySignature is
    /// an inside-staff grob like the Clef beside it, so it is in the staff's skyline; and it is
    /// in the staff's begin-of-line pure heights at EVERY bar
    /// (lily/axis-group-interface.cc:359-474 adjacent_pure_heights — the Key_engraver prints a
    /// begin-of-line-visible signature at each bar line), which is where the page breaker reads
    /// a bar's staff top (<c>PagingAugmentProgram.ExecuteForBreaker</c>). Only a mid-measure
    /// key change was seeded until session 853. MEASURED (2.26.0, Lab sessions/p853,
    /// もう恋なんてしない in E major): the staff's begin heights stand 1.0 over the top line
    /// at every bar — the sharps — where Lily#'s line-start silhouette read 0.05, so the
    /// breaker lifted every mark 0.9 too high and put one system less on page 1 than LilyPond.
    /// The glyphs are the drawer's own walk (<c>SharedRenderer.KeySignatureGlyphs</c>), at the
    /// positions the mid-measure arm reads (AddMusicItemToSkylines).
    /// ⚠️ An ossia's signature is not seeded (it is drawn scaled, from the ossia's own column
    /// rule), nor a staff without a key column (a tab, a drum or one-line staff).
    /// </remarks>
    private void SeedLineStartKey(
        MultiStaffScore score, Staff? staff, ImmutableArray<MeasureLayout> measureLayouts,
        double staffMiddleUp, double systemLeft,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (staff is null || double.IsNaN(systemLeft) || measureLayouts.IsDefaultOrEmpty
            || staff.IsTextRow || staff.IsOssia
            || !SpacingRules.EngravesClef(staff) || !SpacingRules.ContributesToKeyColumnWidth(staff))
            return;
        bool isFirstSystem = measureLayouts[0].MeasureIndex == 0;
        var (key, clef) = Rendering.SharedRenderer.LineStartKey(staff, measureLayouts, isFirstSystem, score);
        if (SpacingRules.KeySignatureInkWidth(key) <= 0.0)
            return;
        double keyX = systemLeft + EngravingDefaults.ClefGlyphXOffset + SpacingRules.MaxClefWidth(score)
            + BreakAlignSpacing.GetSpacing(BreakAlignSymbol.Clef, BreakAlignSymbol.KeySignature).Value;
        var size = StaffSize.Of(staff);
        foreach (var (kind, dx, pos) in Rendering.SharedRenderer.KeySignatureGlyphs(key, clef, out _))
        {
            double originX = keyX + dx;
            double glyphY = staffMiddleUp + size.Span(pos * 0.5);
            MergeAccidentalInk(kind,
                originX + size.Ink(GlyphMetrics.GetAccidentalSkylineBBox(kind)).Left,
                glyphY, size, upSkyline, downSkyline);
        }
    }

    /// <summary>
    /// Seeds the meter a system prints at its head on <paramref name="staff"/>, where the
    /// renderer draws it (the shared time column, <c>SharedRenderer.SharedPrefixColumns</c>) —
    /// see <see cref="SeedMeter"/> for when there is anything to seed.
    /// </summary>
    private void SeedLineStartMeter(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts, double staffMiddleUp,
        double systemLeft, StaffSize size, VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (_score is null || double.IsNaN(systemLeft) || measureLayouts.IsDefaultOrEmpty
            || staff.IsTextRow || staff.IsOssia)
            return;
        bool isFirstSystem = measureLayouts[0].MeasureIndex == 0;
        if (Rendering.SharedRenderer.LineStartMeter(staff, measureLayouts, isFirstSystem, _score) is not { } ts
            || !MeterLeavesTheStaff(staff, ts))
            return;
        SeedMeter(staff, ts,
            Rendering.SharedRenderer.LineStartMeterX(_score, measureLayouts, isFirstSystem, systemLeft),
            staffMiddleUp, upSkyline, downSkyline);
    }

    /// <summary>
    /// Seeds the courtesy meter a system prints at its END on <paramref name="staff"/>, where the
    /// renderer draws it (<c>SharedRenderer.LineEndMeter</c>, the drawing's own x).
    /// </summary>
    private void SeedLineEndMeter(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts, double staffMiddleUp,
        double systemLeft, VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (_score is null || double.IsNaN(systemLeft) || measureLayouts.IsDefaultOrEmpty
            || staff.IsTextRow || staff.IsOssia)
            return;
        if (Rendering.SharedRenderer.LineEndMeter(_score, staff, measureLayouts) is { } m)
            SeedMeter(staff, m.Meter, m.X, staffMiddleUp, upSkyline, downSkyline);
    }

    /// <summary>
    /// Does <paramref name="staff"/> engrave a meter (<see cref="SpacingRules.ContributesToTimeColumnWidth"/>
    /// — not a numbers-only tab, not a text row) whose ink (<c>SharedRenderer.MeterInk</c> — the C glyph's or the digit rows',
    /// about the staff's middle — a tab's is its vertical centre) stands out of the staff's
    /// OWN outer lines? A five-line staff's are at ±2, a four-string bass tab's at ±2.25, a
    /// one-line staff's at 0 — where even Emmentaler's 2-space numerals stand out by two.
    /// </summary>
    private bool MeterLeavesTheStaff(Staff staff, TimeSignature ts)
    {
        if (staff.IsOssia || !SpacingRules.ContributesToTimeColumnWidth(staff))
            return false;
        var (low, high) = MultiStaffLayouter.LineExtentOf(staff, _staffHeight);
        double halfLine = EngravingDefaults.StaffLineThickness / 2.0;
        var (inkBottom, inkTop) = Rendering.SharedRenderer.MeterInk(ts);
        return inkTop > high + halfLine || inkBottom < low - halfLine;
    }

    /// <summary>
    /// Seeds a meter's ink box into both skylines — ONLY where it stands out of the staff.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-935 skyline_spacing — a TimeSignature
    /// carries no outside-staff-priority, so it is in the inside-staff skylines every mover
    /// clears. Lily# seeded no meter at all until session 871: Emmentaler's numerals (and
    /// Bravura's, Leland's) fill the staff exactly and stand inside its lines, so a seed there
    /// changes no profile. Petaluma's are taller (<c>SharedRenderer.MeterRows</c>) and stand 1.1
    /// over the top line, where a rehearsal mark at the line start was drawn on the numerator;
    /// and on a staff of fewer lines (a one-line rhythm staff) EVERY face's meter stands out.
    /// The gate (<see cref="MeterLeavesTheStaff"/>, against the staff's own outer lines)
    /// keeps every within-staff meter out, which is what keeps this inert where the digits fit.
    /// Seeded at the line start, at a change, and at the line end's courtesy. The box is the rows' ink over the meter's width
    /// (<c>GlyphMetrics.GetTimeSigWidth</c>, the reservation's own).
    /// </remarks>
    private void SeedMeter(
        Staff staff, TimeSignature ts, double x, double staffMiddleUp,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (staff.IsOssia || !MeterLeavesTheStaff(staff, ts))
            return;
        var (inkBottom, inkTop) = Rendering.SharedRenderer.MeterInk(ts);
        double width = GlyphMetrics.GetTimeSigWidth(_fonts, ts.BeatsText ?? ts.Beats.ToString(), ts.BeatType.ToString());
        upSkyline.MergeBox(x, x + width, staffMiddleUp + inkBottom, staffMiddleUp + inkTop);
        downSkyline.MergeBox(x, x + width, staffMiddleUp + inkBottom, staffMiddleUp + inkTop);
    }

    /// <summary>
    /// Seeds the bar lines of a notation staff of other than five lines into both skylines,
    /// where the renderer draws them (<c>SharedRenderer.StaffBars</c>, the drawing's own walk)
    /// at LilyPond's bar extent (<see cref="MultiStaffLayouter.BarExtentOf"/>).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-935 skyline_spacing — a BarLine has no
    /// outside-staff-priority, so it is inside-staff ink like the StaffSymbol. On five lines
    /// the bar stands inside the lines' ink (±2.0 against ±2.05) and changes no profile, so
    /// only the other staves are walked. ⚠️ Until session 871 a one-line staff's profile was
    /// the five-line band (±2.05), which hid its bars; with the band gone
    /// (MultiStaffLayouter.LineExtentOf) the bars are what stands ±1.0 at each bar line, as in
    /// LilyPond. ⚠️ The multi-measure-rest runs are not known here, so the plain bars inside
    /// one (which the page does not draw) are seeded too — a one-line staff's run reserves
    /// ±1.0 at bar lines it does not print.
    /// </remarks>
    private void SeedBarlines(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts, double staffMiddleUp,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (_score is null || measureLayouts.IsDefaultOrEmpty
            || staff.IsTab || staff.IsTextRow || staff.Lines == 5)
            return;
        var (low, high) = MultiStaffLayouter.BarExtentOf(staff, _staffHeight);
        var probe = new SystemLayout(measureLayouts[0].MeasureIndex == 0 ? 0 : 1, 0, 0, 0, measureLayouts);
        foreach (var bar in Rendering.SharedRenderer.StaffBars(_score, probe, staff, isMmrInner: null))
        {
            double right = bar.X + Rendering.SharedRenderer.GetVisualBarlineWidth(bar.Type);
            upSkyline.MergeBox(bar.X, right, staffMiddleUp + low, staffMiddleUp + high);
            downSkyline.MergeBox(bar.X, right, staffMiddleUp + low, staffMiddleUp + high);
        }
    }

    /// <summary>
    /// Seeds a staff's opening clef into both skylines.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-940 skyline_spacing —
    /// inside_staff_skylines carry every inside-staff grob, and a Clef is one, so it
    /// joins the staff's vertical skyline exactly as a notehead does.
    ///
    /// The anchor mirrors <c>SharedRenderer.DrawClef</c>: the glyph sits on the line it
    /// names, which is that clef's middle integer in
    /// LILYPOND-REF: scm/parser-clef.scm supported-clefs (treble G = staff position -2,
    /// bass F = +2, alto C = 0). Keeping the two in one shape is the point — a skyline
    /// that anchors the clef anywhere else reserves space where no ink is.
    /// </remarks>
    private void SeedClef(
        Staff staff, double staffMiddleUp, double systemLeft,
        StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        // NaN means the caller only wants the scalar extents (same contract as
        // SeedSystemStaffSymbol); a text row prints no clef — nor does a ONE-LINE staff
        // (SpacingRules.EngravesClef, the rule the drawing reads), which seeded a phantom clef
        // of its staff's type until session 871: a treble's ±3.8 on a rhythm staff that prints
        // no clef at all.
        if (double.IsNaN(systemLeft) || staff.IsTextRow
            || (!staff.IsTab && !SpacingRules.EngravesClef(staff)))
            return;

        if (staff.IsTab)
        {
            // A TAB staff prints clefs.tab, centred on its middle line and at the staff's own
            // size, and that glyph is an ordinary Clef grob in the staff's skyline like any
            // other (SharedRenderer.DrawTabStaff draws it so; DrawClef's remark carries the
            // LilyPond measurement).
            // LILYPOND-REF: ly/engraver-init.ly:1218 clef::print-modern-tab-if-set — the
            //   TabStaff context's Clef.stencil, with clefGlyph "clefs.tab" and clefPosition 0.
            // ★ UNTIL SESSION 336 THIS FELL THROUGH ClefGlyph(ClefType.Tab) TO THE G CLEF'S
            // OUTLINE — 3.55 below the middle and 3.8 above it — which a six-string tab
            // (strings at ±3.75) hides and a five-string bass tab (±3.0) does not: every bass
            // system carried 0.55 of phantom ink under its lowest string and 0.8 over its
            // highest. MEASURED: audit/lp-geometry page.staff-tab.compressed.last-staff-to-foot
            // read 0.49 more ink under the tab than LilyPond (3.54 against the string line's
            // 3.05), and that one rod was the whole of the compressed page's force
            // difference (0.0111 on every spring of book STBK).
            // No outline quads are baked for clefs.tab, so its LILC box is the seed; the
            // letters T A B fill their box nearly edge to edge, and the box (±2.888) sits
            // INSIDE the strings of every tab of five strings or more, so the approximation
            // reaches no reader on those. On a four-string bass tab (±2.25) the box does
            // protrude, 0.64 each way — exactly as LilyPond's glyph does.
            var tab = size.Ink(MusicFont.Current.FullSize.Outline(MusicGlyph.SixStringTabClef));
            double tabX = systemLeft + EngravingDefaults.ClefGlyphXOffset;
            upSkyline.MergeBox(
                tabX + tab.Left, tabX + tab.Right,
                staffMiddleUp + tab.Bottom, staffMiddleUp + tab.Top);
            downSkyline.MergeBox(
                tabX + tab.Left, tabX + tab.Right,
                staffMiddleUp + tab.Bottom, staffMiddleUp + tab.Top);
            return;
        }

        var (glyph, aboveMiddleStaff) = ClefGlyph(staff.Clef);
        // The glyph's OUTLINE, not a box around it: the two profiles of two facing staves are
        // compared pointwise, so the shape between the extremes is part of the answer. See
        // VerticalSkyline.FromGlyphOutline for the measurement that named this.
        // Placed through the RESOLVED-buildings cache below — a clef outline is hundreds
        // of contour edges and this seed runs per (staff, skyline build): spacing builds,
        // the below-pass profiles, the chord/lyric lookups all pay it.
        var (down, up) = MusicFont.Current.FullSize.VerticalSkylineQuads(glyph);
        // The line the glyph sits on, through THIS staff's own spaces.
        double aboveMiddle = size.Span(aboveMiddleStaff);
        // ⚠️ X here is the glyph ORIGIN. The outline carries its own left edge from there
        // (0.008 on the G clef, -0.052 on the F), so the span is the glyph's, not a box from
        // the origin as it was while this seeded a box. The anchor itself is still the
        // approximation it was: the correct one is the break-align GROUP's left ink
        // (SpacingRules.ClefGroupExtent, ported into DrawClef), a score-wide quantity this
        // method cannot see, holding only two staves. It feeds the VERTICAL skyline, where an
        // X that is off by a fraction costs a little page spacing and no position.
        double x = systemLeft + EngravingDefaults.ClefGlyphXOffset;
        double originUp = aboveMiddle + staffMiddleUp;
        // A clef the font bakes no outline for (Emmentaler's percussion clef) seats its ink box,
        // as the tab clef above does — the glyph's two bars fill it.
        if (up is null || up.Length == 0 || down is null || down.Length == 0)
        {
            var ink = size.Ink(MusicFont.Current.FullSize.Outline(glyph));
            upSkyline.MergeBox(x + ink.Left, x + ink.Right, originUp + ink.Bottom, originUp + ink.Top);
            downSkyline.MergeBox(x + ink.Left, x + ink.Right, originUp + ink.Bottom, originUp + ink.Top);
            return;
        }
        // PERTURBATION (temporary, 2026-07-28): UP back to a box to name the owner of the
        // 0.890000 the hara-kiri snapshot moved by.
        upSkyline.Merge(PlaceGlyphOutlineCached(VerticalDirection.Up, up, size, x, originUp));
        downSkyline.Merge(PlaceGlyphOutlineCached(VerticalDirection.Down, down, size, x, originUp));
    }

    // The RESOLVED baseline-origin glyph profiles, keyed by the baked quad ARRAY (a
    // static singleton per glyph, so reference identity is the key) and the staff
    // magnification. FromGlyphOutline's overlap resolve is the expensive step and is a
    // pure function of (quads, size); a placement is a shift/raise copy — a monotone
    // transform, which commutes with the resolve (the same cache shape
    // TextOutlineSkylines and DynamicOutline already use, and the session-31 +15ms
    // lesson applied here: SeedClef runs per staff per skyline build).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        (double[] Quads, VerticalDirection Dir, double Mag), SkylineBuilding[]>
        GlyphOutlineCache = new();

    private static VerticalSkyline PlaceGlyphOutlineCached(
        VerticalDirection direction, double[] quads, StaffSize size, double x, double originUp)
    {
        var resolved = GlyphOutlineCache.GetOrAdd((quads, direction, size.Magnification),
            k => VerticalSkyline.FromGlyphOutline(k.Dir, k.Quads, size, 0, 0)
                .Buildings.ToArray());
        return VerticalSkyline.FromPlacedProfile(direction, resolved, x, originUp);
    }

    /// <summary>
    /// Which clef GLYPH is engraved, and the staff-spaces above the MIDDLE line its glyph
    /// origin sits at — <c>SharedRenderer.DrawClef</c>'s <c>staffY - n</c> read in this frame,
    /// where the top line is 2 above the middle, so it is <c>2 - n</c>.
    /// </summary>
    /// <remarks>
    /// The percussion clef has no baked outline of its own; the font answers the C clef's for
    /// it (<c>EmmentalerMusicFont.VerticalSkylineQuads</c> — the approximation is named there).
    /// <para>
    /// ⚠️ THE GLYPH, NOT A BOX, because this feeds a SKYLINE. Until 2026-07-28 the caller
    /// seeded the OUTLINE'S BOUNDING BOX, which is right about how far the clef reaches and
    /// silent about WHERE, and a skyline distance is decided pointwise. See
    /// <see cref="VerticalSkyline.FromGlyphOutline"/>, and
    /// LILYPOND-REF: scm/define-grobs.scm:902-927 <c>grob::always-vertical-skylines-from-stencil</c>
    /// is what the Clef declares, and it is what routes a clef through the outline at all.
    /// </para>
    /// </remarks>
    private static (MusicGlyph Glyph, double AboveMiddle) ClefGlyph(ClefType clef) => clef switch
    {
        ClefType.Bass or ClefType.Bass8Below => (MusicGlyphs.StyledClef(MusicGlyph.FClef), 1.0),
        ClefType.Alto => (MusicGlyph.CClef, 0.0),
        ClefType.Tenor => (MusicGlyph.CClef, 1.0),
        ClefType.Soprano => (MusicGlyph.CClef, -2.0),
        ClefType.MezzoSoprano => (MusicGlyph.CClef, -1.0),
        ClefType.Baritone => (MusicGlyph.CClef, 2.0),
        ClefType.Percussion => (MusicGlyph.UnpitchedPercussionClef1, 0.0),
        _ => (MusicGlyphs.StyledClef(MusicGlyph.GClef), -1.0),
    };

    /// <remarks>
    /// ⚠️ A TEXT ROW HAS NO MUSIC INK. A lead sheet's chords/lyrics track carries a VOICE —
    /// that is what gives it the bar grid and the timings its symbols are placed by — but the
    /// renderer draws none of it (<c>SharedRenderer</c>: a text row draws no staff lines, no
    /// clef and no notes, only its text). Seeding those noteheads reserved ink that is never
    /// drawn: measured 2026-07-27, a chords row of whole notes put a flat ±0.500000 band in
    /// its skyline while its actual symbols were in no skyline at all. The row's OWN ink is
    /// seeded by <c>MultiStaffLayouter.BuildAllStaffSkylines</c> from the chord symbols.
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-940 <c>skyline_spacing</c> — a group's
    /// skyline is its MEMBERS' stencils, and a ChordNames group's members are ChordNames.
    /// </remarks>
    private void AddStaffToSkylines(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts,
        double staffMiddleUp,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline,
        ImmutableArray<BeamLayout> beams,
        IReadOnlyDictionary<RestShiftKey, double>? restShifts = null,
        GraceSeeds? graceSeeds = null)
    {
        if (staff.IsTextRow)
            return;

        // A TAB staff draws FRET DIGITS, not noteheads and stems at pitch positions, so the
        // notation seeds below describe ink that is never drawn — and, worse, omit the ink
        // that IS. Everything that reads a staff's silhouette (the chord row, the lyric row,
        // inter-system distance) was therefore placed against a tab staff it could not see.
        // MEASURED on test/tab-with-chords: growing the digits from 2.6 to 3.3 left the chord
        // name's baseline at y=11.70 to the hundredth — it had never depended on them — while
        // the digits grew up past it. The overlap was latent at 2.6 too, with 0.894 of digit
        // above the top line against 0.65 of clearance; enlarging them only made it visible.
        if (staff.IsTab)
        {
            AddTabStaffToSkylines(staff, measureLayouts, staffMiddleUp, upSkyline, downSkyline);
            return;
        }

        // A beamed stem is DRAWN to whatever length the quanter gives its beat, which is not
        // what Stem::calc_length gives an unbeamed one — the "draws right, reserves stale"
        // double model. When the drawn beams are known, the beamed members' fixed stems are
        // SUPPRESSED and the beam's own outer edge is seeded instead (AddBeamsToSkyline), the
        // way AddTiesToSkyline seeds the drawn bow.
        // audit/lp-geometry staff.staff.beam-{under,over}-notes.
        // ★ ASKED FOR HERE, past the two returns above, because it is read nowhere else: both
        // of this method's callers used to build it and hand it over, and a text row has no
        // stems while a tab staff is served by AddTabStaffToSkylines before the set is ever
        // touched — so 42.4% of the sets (2,774 of 6,536 a keystroke over the reader's corpus,
        // carrying 43,096 of the 101,644 keys) were built and dropped on the next line. One
        // home is also one spelling of the same quantity.
        // Lent, and given back at the end of the walk (see RentSuppressed).
        var suppressStems = RentSuppressed(beams);

        // The rest-dot column memo, once per staff (a static CWT hit) — the per-item
        // read below is a plain dictionary lookup.
        var restDotOffsets = ElementCoordinator.RestDotOffsetsOf(staff);

        // A voice the collision pass pushed sideways is reserved WHERE IT IS DRAWN.
        // The renderer adds this shift to every head, stem and ledger X it draws
        // (SharedRenderer via LayoutEngine.CalculateVoiceCollisions), so a seed without
        // it puts the whole shifted column one head-width from its ink — and the gap to
        // the next staff rests on ink that is not there. The answer is the one memoised
        // home the spacing pass reads too (SpacingRules.VoiceCollisionShiftsOf), not a
        // recomputation. LILYPOND-REF: lily/note-collision.cc calc_positioning_done runs
        // before vertical spacing reads the grobs, so LilyPond's skylines carry the
        // shift by construction. Measured: stems-clash-between-staves.ly, where the
        // shifted voice's down stem is the whole inter-staff constraint.
        // (A one-voice staff — every staff, mostly — asks nothing; a multi-voice bar that
        // moved nothing answers each item from an empty entry list.)
        var collisionShifts = staff.Voices.Length >= 2 || CrossCollisionMark.AnyIn(staff.Voices)
            ? SpacingRules.VoiceCollisionShiftsOf(staff)
            : null;

        for (int vi = 0; vi < staff.Voices.Length; vi++)
        {
            var voice = staff.Voices[vi];
            // Iterate over measureLayouts (which are for the current system only).
            // Use MeasureLayout.MeasureIndex to look up the correct voice measure.
            for (int layoutIndex = 0; layoutIndex < measureLayouts.Length; layoutIndex++)
            {
                var measureLayout = measureLayouts[layoutIndex];
                int measureIndex = measureLayout.MeasureIndex;

                if (measureIndex >= voice.Measures.Length)
                    continue;

                // Inside a voice { } span the stems are forced by voice (v1 up,
                // v2 down, ...), exactly as the renderer draws them. The note's own
                // pitch-based StemUp is wrong for the skyline then — a low bass note
                // in voice 2 is drawn stem-DOWN but its natural direction is up, so
                // its down-stem would be missing from the down-skyline and
                // lyrics/staves below would collide. Outside the span nothing forces
                // it — asked per item below (a span can open or close mid-bar).
                // LILYPOND-REF: scm/music-functions.scm:1042-1057 voicify-sublist / make-voice-props-set
                var measure = voice.Measures[measureIndex];
                for (int itemIndex = 0; itemIndex < measure.Items.Length; itemIndex++)
                {
                    if (measureLayout.Columns.IsDefaultOrEmpty
                        && itemIndex >= measureLayout.Items.Length)
                        continue;

                    var item = measure.Items[itemIndex];
                    // A note @cross moved is ink of the staff it stands on (the walk below).
                    if (item.CrossStaffIndex >= 0)
                        continue;
                    // GRACE TIME IS SEEDED HERE, by the ordinary seeds at the fonts its grobs
                    // state — LilyPond's own shape: a grace body is an ordinary stretch of an
                    // ordinary Voice, its NoteHead / Stem / Flag / Accidental are inside-staff
                    // grobs of the staff's VerticalAxisGroup like any other note's, and the
                    // outside-staff movers (a rehearsal mark, a text, a dynamic) clear them.
                    // LILYPOND-REF: lily/axis-group-interface.cc:914-935 skyline_spacing —
                    //   inside_staff_skylines collects every element with no
                    //   outside-staff-priority, and a grace's grobs declare none;
                    //   scm/music-functions.scm:636-650 general-grace-settings states only
                    //   their font-size.
                    // Until session 568 a grace was in NO vertical skyline at all, and the
                    // showcase petite-valse's section label B printed through the flag of its
                    // `grace { gis''16 }` (ledger mark.over-grace.staff-to-baseline). The X is
                    // the run's own placement — GraceNoteEngraver.RunPlacement, the same
                    // computation the drawn heads and the beam quanter read — keyed by the
                    // column's item address (GraceSeedsFor); a column the layout did not place
                    // is left unseeded, exactly as the renderer leaves it undrawn
                    // (SharedRenderer.CollectStaffItems). ⚠️ AT THE GRACE'S FONTS: reading a
                    // grace column as a full-size note reserved a head and a stem the page
                    // never draws — MEASURED, `acciaccatura { a16 } b4 r2 r4` grew 0.500000
                    // taller with identical ink — which is why every box below is asked of
                    // the grob's own font (GrobFontSize) and never of the twenty times a scale.
                    if (item.GraceTime)
                    {
                        if (graceSeeds is null
                            || !graceSeeds.Columns.TryGetValue(
                                (vi, measureIndex, itemIndex), out var seed))
                            continue;
                        AddMusicItemToSkylines(item, seed.X, staffMiddleUp, StaffSize.Of(staff),
                            upSkyline, downSkyline,
                            // LILYPOND-REF: scm/music-functions.scm:652-656 score-grace-settings
                            //   — (Voice Stem direction UP): a grace stem points up whatever
                            //   the pitch would ask — DOWN in a lower voice (the item's
                            //   GraceStemDown stamp), as the renderer reads it at the item
                            //   (SharedRenderer.DrawStaffMeasures).
                            forcedStemUp: !item.GraceStemDown,
                            // A column the run's beam covers ends its stem ON the beam, so the
                            // beam and those stems are seeded together (AddGraceBeamsToSkyline)
                            // — the same split the full-size walk makes with suppressStems.
                            reserveStem: !seed.Beamed,
                            // A grace REST the rest collision moved is reserved where it was
                            // moved to, as a full-size rest is below — and a grace rest is moved
                            // far more often: in one voice it stands clear ABOVE the staff over
                            // its main note. Until session 1237 the seed kept the default
                            // position, inside the staff, so nothing above the staff saw the
                            // rest: an `@8va` written on `grace { r16 }` printed its "8va"
                            // through it, and so did a trill, a text and a fermata on the main
                            // note (LilyPond 2.26.0 clears it with each of them, Lab
                            // sessions/p1237/ott).
                            restShiftUp: restShifts is not null && restShifts.TryGetValue(
                                new RestShiftKey(measureIndex, vi, itemIndex), out var graceRestShift)
                                ? graceRestShift * 0.5 : 0.0,
                            clef: staff.Clef, staffLines: staff.Lines);
                        // A grace's half-ties (session 930), at the column the run placed.
                        if (TieVariantEngraver.HasSemiTie(item))
                            AddSemiTiesToSkylines(voice, measureIndex, itemIndex, item, seed.X,
                                measureLayout, staffMiddleUp, StaffSize.Of(staff),
                                upSkyline, downSkyline, graceColumn: true);
                        continue;
                    }
                    double itemX = measureLayout.X + LayoutUtilities.GetItemXOffset(
                        voice.Measures, measureIndex, itemIndex, measureLayout);
                    // The item's half-ties, where they are drawn (before the collision shift
                    // below, which the drawn half-tie does not take either).
                    if (TieVariantEngraver.HasSemiTie(item))
                        AddSemiTiesToSkylines(voice, measureIndex, itemIndex, item, itemX,
                            measureLayout, staffMiddleUp, StaffSize.Of(staff),
                            upSkyline, downSkyline);

                    // ...plus the drawn collision shift (VoiceId is 1-based), RAW — not
                    // through StaffSize.Span. The renderer adds this offset to itemX in
                    // UNSCALED page X even on an ossia (SharedRenderer wraps ossia drawing
                    // in UnscaledXDrawingContext, so the X axis never scales, and voiceX is
                    // the full-size head width there too — a pre-existing renderer
                    // simplification this seed must MATCH, not correct). Scaling it here
                    // was tried first, from the seed rule "a staff-owned length scales":
                    // identical on a plain staff (Span is the identity), wrong by
                    // 1 − magstep(-3) of a head on an ossia's shifted voice. No corpus
                    // point reaches an ossia multi-voice collision yet — the audit caught
                    // it, not a measurement.
                    if (collisionShifts is not null)
                        itemX += collisionShifts.ShiftOf(measureIndex, vi + 1, itemIndex);

                    // A beamed note whose beam is seeded (AddBeamsToSkyline) must NOT also
                    // reserve an unbeamed stem, or the stale over-reservation would win.
                    bool reserveStem = suppressStems is null
                        || !suppressStems.Contains((vi, measureIndex, itemIndex));

                    // ...and a rest that another voice pushed out of the staff is reserved
                    // WHERE IT WAS PUSHED TO. Without this the seed reads the rest's default
                    // position while the renderer draws it elsewhere — the same two-spellings
                    // shape that made the whole rest seed unable to bind anything
                    // (audit/lp-geometry staff.staff.rest-under-notes).
                    double restShiftUp = restShifts is null
                        ? 0.0
                        : restShifts.TryGetValue(
                            new RestShiftKey(measureIndex, vi, itemIndex), out var rs)
                            ? rs * 0.5
                            : 0.0;

                    // ...and its DOT where the dot column put it (relative to the rest,
                    // so it rides the same shift) — the renderer's DrawRest reads the
                    // identical memo, which is what keeps this a seed and not a second
                    // spelling. Null falls to the solo default inside. The memo is
                    // fetched ONCE per staff (restDotOffsets above), not per item —
                    // this loop is per keystroke.
                    int? restDotRel = item is RestItem { Dots: > 0 }
                        && restDotOffsets.TryGetValue(
                            new RestShiftKey(measureIndex, vi, itemIndex), out var rd)
                        ? rd
                        : null;

                    // A mid-measure key change shares the NEXT note's timing column, but it
                    // is DRAWN at the change column — hung back from the note, or anchored
                    // just after the barline when it opens the measure (the renderer's
                    // CollectStaffItems change branches). Re-anchor the seed the same way,
                    // through the same SpacingRules/ChangeColumnItems homes, so the seeded
                    // ink stands where the glyphs print — seeded at the raw column x it sat
                    // a whole spring right of the sharps and the section label never met it.
                    double seedX = item is KeySignatureChangeItem or TimeSignatureChangeItem
                        ? KeyChangeSeedX(_fonts, measure, itemIndex, measureLayout, itemX,
                            firstMeasureOfLine: measureLayouts[0].MeasureIndex)
                        : itemX;
                    if (double.IsNaN(seedX))
                        continue; // a change folded into the line-start prefix (not drawn here)
                    // A meter change is drawn at the change column the key change's seed above
                    // re-anchors to (the same SpacingRules/ChangeColumnItems homes).
                    if (item is TimeSignatureChangeItem meterChange && !meterChange.NewTime.SenzaMisura)
                        SeedMeter(staff, meterChange.NewTime, seedX, staffMiddleUp, upSkyline, downSkyline);

                    AddMusicItemToSkylines(item, seedX, staffMiddleUp, StaffSize.Of(staff),
                        upSkyline, downSkyline,
                        VoiceDefaults.GetDefaultStemUpAt(staff.Voices, vi, measureIndex, itemIndex),
                        reserveStem, restShiftUp, restDotRel, staff.Clef, staff.Lines);
                }
            }
        }
        GiveSuppressed(suppressStems);
        // ...and the notes another part's @cross moved onto this staff. The head is this staff's
        // grob, and so is an unbeamed stem; a beamed one is left out (a cross-staff stem is in no
        // skyline).
        // LILYPOND-REF: lily/axis-group-interface.cc:850-858 skyline_spacing — "we just leave
        //   cross-staff grobs out of the skyline altogether"; a NoteHead is not one.
        foreach (var crossed in staff.CrossedIn)
        {
            if (crossed.MeasureIndex >= crossed.Measures.Length)
                continue;
            foreach (var measureLayout in measureLayouts)
            {
                if (measureLayout.MeasureIndex != crossed.MeasureIndex)
                    continue;
                double crossedX = measureLayout.X + LayoutUtilities.GetItemXOffset(
                    crossed.Measures, crossed.MeasureIndex, crossed.ItemIndex, measureLayout)
                    + crossed.CollisionShift;
                AddMusicItemToSkylines(crossed.Item, crossedX, staffMiddleUp, StaffSize.Of(staff),
                    upSkyline, downSkyline, forcedStemUp: null,
                    reserveStem: crossed.Item is NoteItem { BeamId: null } or ChordItem { BeamId: null },
                    clef: staff.Clef, staffLines: staff.Lines);
            }
        }
        // ...and the columns another staff's voice @cross moved onto this one (GraceSeeds.Foreign,
        // session 1122): the walk above never meets them, so they are seeded here with the same
        // boxes a column of this staff takes, at the X their run placed them.
        if (graceSeeds is not null)
            foreach (var (item, seed, restShiftUp) in graceSeeds.Foreign)
                AddMusicItemToSkylines(item, seed.X, staffMiddleUp, StaffSize.Of(staff),
                    upSkyline, downSkyline,
                    forcedStemUp: !item.GraceStemDown,
                    reserveStem: !seed.Beamed,
                    restShiftUp: restShiftUp,
                    clef: staff.Clef, staffLines: staff.Lines);
        // ...and the rests another staff's voice @cross moved onto this one, where this staff's
        // Rest_collision placed them (CrossedNote.RestShift; docs/cross-rest-design.md). A grace
        // rest is a column of its moved run, seeded above.
        foreach (var crossed in staff.RestsCrossedIn)
        {
            if (crossed.Item.GraceTime || crossed.MeasureIndex >= crossed.Measures.Length)
                continue;
            foreach (var measureLayout in measureLayouts)
            {
                if (measureLayout.MeasureIndex != crossed.MeasureIndex)
                    continue;
                double restX = measureLayout.X + LayoutUtilities.GetItemXOffset(
                    crossed.Measures, crossed.MeasureIndex, crossed.ItemIndex, measureLayout);
                AddMusicItemToSkylines(crossed.Item, restX, staffMiddleUp, StaffSize.Of(staff),
                    upSkyline, downSkyline, restShiftUp: crossed.RestShift * 0.5,
                    clef: staff.Clef, staffLines: staff.Lines);
            }
        }
        // ...and the beams of this staff's grace runs, with the stems that end on them — the
        // grace counterpart of AddBeamsToSkyline, run after the columns because it seeds
        // the drawn geometry the withheld stems above were left to.
        if (graceSeeds is not null)
            AddGraceBeamsToSkyline(graceSeeds, staffMiddleUp, StaffSize.Of(staff), upSkyline, downSkyline);
    }

    /// <summary>
    /// Seeds one item's HALF-TIES (<c>@laissezVibrer</c> / <c>@repeatTie</c>, and the repeat
    /// tie a tie carried back over a repeat sign draws) into the staff's inside profile, at the
    /// bow the page draws — <see cref="TieVariantEngraver.AppendItemSemiTies"/>, the drawing's
    /// own home, asked with the staff middle as the Y origin — so the outside-staff movers (a
    /// section label, a mark, a tempo, a volta bracket) stand clear of it.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm LaissezVibrerTie / RepeatTie — vertical-skylines
    ///   from the stencil (the Tie's grob::unpure-vertical-skylines-from-stencil) and NO
    ///   outside-staff-priority, so lily/axis-group-interface.cc:914-935 skyline_spacing puts
    ///   them in inside_staff_skylines like a Tie, and every outside-staff grob is placed
    ///   against them.
    /// ⚠️ UNTIL 2026-09-28 A HALF-TIE WAS IN NO VERTICAL SKYLINE: its box was in the
    /// horizontal spacing (ItemSkylineFactory.AddSemiTies) and nowhere else, so a section
    /// label at a repeat's second ending was drawn on the automatic repeat tie at its first
    /// note (SectionTieCarry) — the label sits over the barline, the tie reaches back to it.
    /// The bow's ink is the tie's bezier sandwich (DrawTieVariants passes TieMidThickness),
    /// seeded by the same outer-edge sampler as a Tie (<see cref="MergeBowOuterEdge"/>).
    /// </remarks>
    private static void AddSemiTiesToSkylines(
        Voice voice, int measureIndex, int itemIndex, MusicItem item, double columnX,
        MeasureLayout measureLayout, double staffMiddleUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline, bool graceColumn = false)
    {
        // A grace column has no item slot of its own (session 930): its X is the run's.
        double slotX = !graceColumn && itemIndex < measureLayout.Items.Length
            ? measureLayout.X + measureLayout.Items[itemIndex].X
            : columnX;
        var bows = new List<TieVariantLayout>(2);
        TieVariantEngraver.AppendItemSemiTies(bows, voice, measureIndex, itemIndex, item,
            columnX, slotX, staffMiddleDown: 0, staffIndex: -1, voiceIndex: 0);
        double halfCurve = size.Span(0.5 * EngravingDefaults.TieMidThickness);
        double halfPen = size.Span(0.5 * EngravingDefaults.BowEndRounding);
        foreach (var b in bows)
        {
            // Device-down about the staff middle → this skyline's Y-up frame, at this
            // staff's size (the SeedBowInk door, from the middle instead of the top line).
            double y = staffMiddleUp - size.Span(b.Y);
            (double X, double Y) c1 = (b.Control1.X, staffMiddleUp - size.Span(b.Control1.Y));
            (double X, double Y) c2 = (b.Control2.X, staffMiddleUp - size.Span(b.Control2.Y));
            bool up = (c1.Y + c2.Y) >= 2 * y;
            MergeBowOuterEdge(up ? upSkyline : downSkyline,
                up ? VerticalDirection.Up : VerticalDirection.Down,
                b.StartX, y, c1, c2, b.EndX, y, halfCurve, halfPen);
        }
    }

    /// <summary>
    /// One GRACE column as the inside-staff profile seeds it: the absolute X the run's
    /// placement gave it, and whether the run's beam covers it (its stem then ends ON the
    /// beam and is seeded with it).
    /// </summary>
    internal readonly record struct GraceColumnSeed(double X, bool Beamed);

    /// <summary>
    /// One GRACE run as the profile seeds its beam: where its first column stands, its
    /// column chain, how many leading columns the beam covers, and the quanted beam's Y at
    /// the outer stems (staff positions, up from the middle line) — null when the layout
    /// could not quant it.
    /// </summary>
    internal readonly record struct GraceRunSeed(
        GraceNoteItem Run, double X, SpacingRules.GraceColumnLayout Columns, int BeamedPrefix,
        double? BeamLeftY, double? BeamRightY);

    /// <summary>
    /// A staff's grace columns keyed the way the walk finds them — (voice, measure, item), the
    /// address <c>GraceNoteItem.ColumnItemIndices</c> publishes — and its beamed runs.
    /// </summary>
    /// <remarks>
    /// Built ONCE per (system, staff) by <see cref="GraceSeedsFor"/> and handed to the walk, so
    /// the per-item read is a dictionary lookup and the run's placement is computed once.
    /// </remarks>
    internal sealed class GraceSeeds
    {
        internal readonly Dictionary<(int Voice, int Measure, int Item), GraceColumnSeed> Columns = new();
        internal readonly List<GraceRunSeed> BeamedRuns = new();
        /// <summary>The columns of another staff's voice drawn on THIS staff — a run every note of
        /// which <c>@cross</c> moved (GraceNoteItem.CrossStaffIndex, session 1122) — each with the X
        /// the run placed it at. The staff's own walk never meets them (they are not its voices'
        /// items), so <c>AddStaffToSkylines</c> seeds them after it, with the same item boxes.</summary>
        internal readonly List<(MusicItem Item, GraceColumnSeed Seed, double RestShiftUp)> Foreign = new();
    }

    /// <summary>The staff at global index <paramref name="staffIndex"/> of <paramref name="score"/>,
    /// or null — the owner of a run another staff draws (<see cref="GraceSeeds.Foreign"/>).</summary>
    internal static Staff? StaffAt(MultiStaffScore score, int staffIndex)
    {
        foreach (var (_, st, gi) in score.EnumerateStaves())
            if (gi == staffIndex)
                return st;
        return null;
    }

    /// <summary>
    /// Where this staff's grace columns stand on THIS system, from the runs the score carries
    /// — null when the staff has none here, so the walk pays nothing for a book without graces.
    /// </summary>
    /// <remarks>
    /// The X is <see cref="GraceNoteEngraver.RunPlacement"/>'s, the one computation the drawn
    /// run reads (its heads through <c>ScoreLayout.GraceColumnXs</c>, its beam through
    /// <c>QuantGraceBeam</c>), so the profile cannot reserve a grace anywhere but where it is
    /// drawn. The run's measures are its own VOICE's — <c>MainNoteItemIndex</c> and
    /// <c>ColumnItemIndices</c> count in that voice's item list (GraceNoteItem's remarks) —
    /// which is the same two-step resolution the engraver makes.
    /// <para>
    /// A run whose measure is not on this system, or that published no column addresses (a
    /// hand-built group), contributes nothing. A TAB staff's graces are fret digits drawn by
    /// their own arm and are not seeded here either (AddTabStaffToSkylines).
    /// </para>
    /// </remarks>
    internal static GraceSeeds? GraceSeedsFor(
        Staff staff, int staffIndex, ImmutableArray<GraceNoteItem> graceNotes,
        ImmutableArray<ArticulationItem> articulations,
        ImmutableArray<MeasureLayout> measureLayouts, Func<int, Staff?>? staffOf = null)
    {
        if (graceNotes.IsDefaultOrEmpty || staff.IsTab || staff.IsTextRow)
            return null;
        GraceSeeds? seeds = null;
        foreach (var grace in graceNotes)
        {
            // The runs DRAWN on this staff: its own, and another staff's voice's that @cross
            // moved here whole (GraceNoteItem.CrossStaffIndex) — and, of one of its own that
            // moved away, only the rests that stayed (below).
            bool movedAway = grace.StaffIndex == staffIndex && grace.DrawnStaffIndex != staffIndex;
            if ((grace.DrawnStaffIndex != staffIndex && !movedAway) || grace.ColumnItemIndices.IsDefaultOrEmpty)
                continue;
            bool foreign = grace.StaffIndex != staffIndex;
            var owner = foreign ? staffOf?.Invoke(grace.StaffIndex) : staff;
            if (owner is null)
                continue;
            MeasureLayout? ml = null;
            foreach (var m in measureLayouts)
                if (m.MeasureIndex == grace.MeasureIndex) { ml = m; break; }
            if (ml is not { } measureLayout)
                continue;
            if (grace.VoiceIndex < 0 || grace.VoiceIndex >= owner.Voices.Length)
                continue;
            var graceMeasures = owner.Voices[grace.VoiceIndex].Measures;
            if (grace.MeasureIndex >= graceMeasures.Length)
                continue;
            var (x, _, columns) = GraceNoteEngraver.RunPlacement(
                grace, measureLayout, graceMeasures, articulations, owner.Voices);
            if (columns.Offsets.IsDefaultOrEmpty)
                continue;
            int beamedPrefix = GraceNoteEngraver.BeamedPrefix(grace.Columns);
            seeds ??= new GraceSeeds();
            int n = Math.Min(grace.ColumnItemIndices.Length, columns.Offsets.Length);
            var ownerItems = graceMeasures[grace.MeasureIndex].Items;
            for (int i = 0; i < n; i++)
            {
                var seed = new GraceColumnSeed(x + columns.Offsets[i], i < beamedPrefix);
                if (movedAway)
                {
                    // A rest of a run that moved away and does not write @cross stays on this
                    // staff (docs/cross-rest-design.md §2-3) and is drawn here at the column the
                    // run placed — so it takes this staff's room, as the walk seeds any grace
                    // column (with this staff's rest shift). Until session 1355 it was in no
                    // staff's profile: an `@text(…).up` over `grace { r16 e'16@cross }` in the
                    // lower hand of a grand staff stood 0.82 too low, through the rest
                    // (LilyPond 2.26.0 lifts it clear; Lab sessions/p1355/c2 u1).
                    int ci = grace.ColumnItemIndices[i];
                    if (ci >= 0 && ci < ownerItems.Length
                        && ownerItems[ci] is RestItem stayed
                        && stayed.CrossStaffIndex != grace.DrawnStaffIndex)
                        seeds.Columns[(grace.VoiceIndex, grace.MeasureIndex, ci)] = seed with { Beamed = false };
                }
                else if (!foreign)
                    seeds.Columns[(grace.VoiceIndex, grace.MeasureIndex, grace.ColumnItemIndices[i])] = seed;
                else if (grace.ColumnItemIndices[i] >= 0 && grace.ColumnItemIndices[i] < ownerItems.Length)
                {
                    // A rest of the run stands here only when it moved with it (it writes
                    // @cross), where the staff it moved to placed it (Staff.CrossedRestShifts);
                    // one that did not is drawn on its own staff, not here
                    // (docs/cross-rest-design.md §2-3).
                    var columnItem = ownerItems[grace.ColumnItemIndices[i]];
                    double restShiftUp = 0.0;
                    if (columnItem is RestItem)
                    {
                        if (columnItem.CrossStaffIndex != staffIndex)
                            continue;
                        restShiftUp = owner.CrossedRestShifts.TryGetValue(
                            new RestShiftKey(grace.MeasureIndex, grace.VoiceIndex, grace.ColumnItemIndices[i]),
                            out var rs) ? rs * 0.5 : 0.0;
                    }
                    seeds.Foreign.Add((columnItem, seed, restShiftUp));
                }
            }
            if (beamedPrefix >= 2 && !movedAway)   // a moved run's beam is the other staff's
            {
                var (beamLeftY, beamRightY) = GraceNoteEngraver.QuantGraceBeam(grace, columns.Offsets);
                seeds.BeamedRuns.Add(new GraceRunSeed(
                    grace, x, columns, beamedPrefix, beamLeftY, beamRightY));
            }
        }
        return seeds;
    }

    /// <summary>
    /// Seeds each beamed grace run's BEAM and the stems that end on it — the drawn geometry
    /// <c>SharedRenderer.DrawGraceBeam</c> draws, into the UP skyline (a grace stem is forced
    /// up, so its beam is the run's top edge) — or the DOWN one for a lower voice's run, whose
    /// stems point down (GraceColumnInfo.StemDown; make-voice-props-set,
    /// scm/music-functions.scm:666-674).
    /// </summary>
    /// <remarks>
    /// The same frame the renderer draws in: each stem stands at <c>LayoutUtilities.StemX</c>
    /// off the grace head font, the beam's Y at the two OUTER stems is the quanter's answer
    /// (staff positions from the middle line — <c>QuantGraceBeam</c>, read as
    /// <c>middle + y / 2</c> exactly as the renderer reads it), the line between them is
    /// evaluated at each stem, and the outer edge is that line plus half the grace beam's
    /// declared thickness. Secondary beams stack TOWARD the heads, so the primary's top is the
    /// extreme. A run the layout could not quant takes the renderer's own fallback length.
    /// LILYPOND-REF: scm/music-functions.scm:636-650 general-grace-settings —
    ///   (Voice Beam beam-thickness 0.384), (Voice Stem direction UP);
    /// LILYPOND-REF: lily/beam.cc:631 Beam::calc_beam_segments — <c>current.horizontal_[event_dir]
    ///   += event_dir * seg.width_ / 2</c>, the beam's ends reaching half a stem past the
    ///   outer stems.
    /// </remarks>
    private static void AddGraceBeamsToSkyline(
        GraceSeeds seeds, double staffMiddleUp, StaffSize size, VerticalSkyline upSkyline,
        VerticalSkyline downSkyline)
    {
        if (seeds.BeamedRuns.Count == 0)
            return;
        double halfStem = size.Span(EngravingDefaults.StemThickness / 2);
        double beamHalf = size.Span(EngravingDefaults.GraceBeamThickness / 2);
        foreach (var run in seeds.BeamedRuns)
        {
            // The run's own head font — a grace inside a cue reads the −7 one.
            var headFont = run.Run.HeadFont;
            int last = run.BeamedPrefix - 1;
            if (last < 1 || run.Columns.Offsets.Length <= last)
                continue;
            // ⚠️ NOT PORTED — the per-duration grace head, in the STEM's frame: the same
            // constant DrawGraceBeam spells for the same reason (a beam needs two columns of
            // an eighth or shorter, so every column here draws a black head).
            const int graceHeadNoteValue = 4;
            // A lower voice's run points DOWN (GraceColumnInfo.StemDown): its beam is the run's
            // BOTTOM edge, seeded into the down skyline from the bottom head, as the renderer
            // draws it.
            // A KNEED run (session 935) is not seeded, exactly as a kneed ordinary beam is not
            // (AddBeamsToSkyline): its stems stand on both sides of a beam that crosses the staff.
            if (GraceNoteItem.IsKneeOf(run.Run.Columns))
                continue;
            bool up = run.Run.BeamStemUp;
            double sign = up ? 1 : -1;
            double StemX(int i) => run.X + run.Columns.Offsets[i]
                + size.Span(LayoutUtilities.StemX(0.0, up, graceHeadNoteValue,
                    NoteheadStyle.Default, headFont));
            // The head at the beam's end of the column — the top one for up, the bottom for down.
            double TipHeadUp(int i)
                => staffMiddleUp + size.Span((up ? run.Run.Columns[i].Highest
                                                 : run.Run.Columns[i].Lowest).StaffPosition * 0.5);
            double edgeL = StemX(0), edgeR = StemX(last);
            double beamLeftY = run.BeamLeftY is { } bl
                ? staffMiddleUp + size.Span(bl / 2.0)
                : TipHeadUp(0) + sign * size.Span(GraceNoteEngraver.StemLength(run.Run.HeadScale));
            double beamRightY = run.BeamRightY is { } br
                ? staffMiddleUp + size.Span(br / 2.0)
                : TipHeadUp(last) + sign * size.Span(GraceNoteEngraver.StemLength(run.Run.HeadScale));
            double span = edgeR - edgeL;
            double slope = span > 0.001 ? (beamRightY - beamLeftY) / span : 0.0;
            double BeamY(double x) => beamLeftY + slope * (x - edgeL);

            var skyline = up ? upSkyline : downSkyline;
            for (int i = 0; i <= last; i++)
            {
                double sx = StemX(i);
                double foot = TipHeadUp(i);
                double tip = BeamY(sx);
                if (sign * (tip - foot) > 0)
                    skyline.MergeBox(sx - halfStem, sx + halfStem, Math.Min(foot, tip), Math.Max(foot, tip));
            }
            double xL = edgeL - halfStem, xR = edgeR + halfStem;
            skyline.MergeSlope(xL, BeamY(xL) + sign * beamHalf, xR, BeamY(xR) + sign * beamHalf, thickness: 0);
        }
    }

    /// <summary>
    /// The fonts a note's boxes are read from when it stands in GRACE TIME — the head's, the
    /// stem's length rule and the flag's, each asked of the grob (GrobFontSize) — and nothing
    /// for a full-size or a cue note, whose seeds keep the staff's own font.
    /// </summary>
    /// <remarks>
    /// ⚠️ A CUE IS DELIBERATELY NOT HERE. Its profile is seeded at full size today, a
    /// pre-existing simplification of its own (HANDOFF §2 U8c, "a reduced column's skyline is
    /// a separate island"); folding it in would move every cue book for a reason unrelated
    /// to the grace, and it wants its own measurement.
    /// </remarks>
    private static (MusicFontDesign? Head, StemDetails? Stem, MusicFontDesign? Flag)
        GraceFontsOf(MusicItem item)
        => item.GraceTime
            ? (GrobFontSize.FontOf(item, SizedGrob.NoteHead), GrobFontSize.GraceStemDetails,
               GrobFontSize.FontOf(item, SizedGrob.Flag))
            : (null, null, null);

    /// <summary>
    /// Merges a GRACE-TIME accidental's own outline — the glyph out of the design its
    /// <c>font-size</c> selects (−4, one step below the head's −3), at that magnification —
    /// with its ink starting at <paramref name="inkLeft"/> on the origin line
    /// <paramref name="headY"/> (Y-up). The reduced twin of <see cref="MergeAccidentalInk"/>.
    /// </summary>
    /// <remarks>
    /// The same pairing the renderer draws with (<c>DrawAccidentalAtInkLeft</c> inside
    /// <c>gc.MusicFace(GrobFontSize.DesignOf(…))</c> at <c>FontSize × ScaleOf(…)</c>), and
    /// the same rule <see cref="MergeAccidentalInk"/> states for the full-size glyph: the
    /// outline, not a box, because a mover clears it pointwise. The origin sits one bearing
    /// left of the ink, read off the reduced font's own box.
    /// LILYPOND-REF: scm/music-functions.scm:645-646 general-grace-settings —
    ///   (Voice Accidental font-size -4);
    /// LILYPOND-REF: scm/define-grobs.scm:35 Accidental grob::unpure-vertical-skylines-from-stencil.
    /// ⚠️ A restore-first composite (♮♯ / ♮♭) is merged as its main glyph alone here; no
    /// corpus book writes one in grace time.
    /// </remarks>
    private static void MergeReducedAccidentalInk(
        MusicItem item, string accidental, double inkLeft, double headY, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        var font = GrobFontSize.FontOf(item, SizedGrob.Accidental);
        string kind = GlyphMetrics.RestoreMainOf(accidental) ?? accidental;
        var bbox = GlyphMetrics.GetAccidentalBBox(font, kind);
        var (up, down) = TextOutlineSkylines.MusicGlyphProfile(
            MusicGlyphs.Accidental(kind),
            size.Span(Rendering.SharedRenderer.FontSize
                      * GrobFontSize.ScaleOf(item, SizedGrob.Accidental)),
            GrobFontSize.DesignOf(item, SizedGrob.Accidental));
        double originX = inkLeft - size.Span(bbox.Left);
        if (up.Count > 0 || down.Count > 0)
        {
            upSkyline.Merge(up, originX, headY);
            downSkyline.Merge(down, originX, headY);
            return;
        }
        upSkyline.MergeBox(inkLeft, inkLeft + size.Span(bbox.Width),
            headY + size.Span(bbox.Bottom), headY + size.Span(bbox.Top));
        downSkyline.MergeBox(inkLeft, inkLeft + size.Span(bbox.Width),
            headY + size.Span(bbox.Bottom), headY + size.Span(bbox.Top));
    }

    /// <summary>
    /// The x a mid-measure key change is DRAWN at — the renderer's change-column rules
    /// (SharedRenderer.CollectStaffItems), re-anchored from the raw timing-column
    /// <paramref name="itemX"/>: a change OPENING the measure anchors just after the
    /// barline (sequenced past earlier opening changes); a mid-measure one hangs back
    /// from the note column by the reserved gap. NaN = the change opens the LINE and is
    /// folded into the system-start prefix (not drawn as an item; the prefix key
    /// signature is not seeded — the same score-wide break-align x SeedClef's remark
    /// already names as out of this builder's reach).
    /// </summary>
    /// <remarks>
    /// The gaps and the column-run come from the SAME homes the renderer reads
    /// (<see cref="SpacingRules.MidMeasureChangeRightGap"/> /
    /// <see cref="SpacingRules.MidMeasureChangeOffsetWithin"/> /
    /// <c>SharedRenderer.ChangeColumnItems</c>), so the seed cannot drift from the drawn
    /// glyphs. Known simplification: the item-slot (single-staff) path already carries
    /// the change's own X in <paramref name="itemX"/> and is returned unchanged — only
    /// the timing-column path re-anchors, mirroring the renderer's
    /// <c>useColumnTiming</c> guard via <c>MeasureLayout.Columns</c>.
    /// </remarks>
    private static double KeyChangeSeedX(
        Rendering.ScoreTextMetrics fonts,
        Measure measure, int itemIndex, MeasureLayout ml, double itemX, int firstMeasureOfLine)
    {
        var timing = Fraction.Zero;
        for (int i = 0; i < itemIndex; i++)
            timing += measure.Items[i].Duration;

        bool columnPath = !ml.Columns.IsDefaultOrEmpty && ml.Columns.Length > 0;
        if (!columnPath)
            return itemX; // item-slot path: the slot x IS the change's own x

        if (timing == Fraction.Zero)
        {
            // A change folded into a later line's prefix is not drawn here.
            if (ml.MeasureIndex == firstMeasureOfLine && ml.MeasureIndex > 0)
                return double.NaN;
            double afterBar = measure.StartBarline != BarlineType.None
                ? Rendering.SharedRenderer.GetVisualBarlineWidth(measure.StartBarline)
                : 0;
            double x = ml.X + afterBar;
            // Sequence past earlier opening changes, the renderer's openChangeX walk.
            bool first = true;
            for (int i = 0; i < itemIndex; i++)
            {
                var earlier = measure.Items[i];
                if (earlier is not (ClefChangeItem or KeySignatureChangeItem
                    or TimeSignatureChangeItem))
                    continue;
                if (first)
                {
                    x += SpacingRules.GetBarlineToItemSpace(earlier);
                    first = false;
                }
                var next = i + 1 < measure.Items.Length
                    && measure.Items[i + 1] is ClefChangeItem or KeySignatureChangeItem
                        or TimeSignatureChangeItem
                    ? measure.Items[i + 1] : null;
                x += SpacingRules.ChangeColumnGlyphAdvance(fonts, earlier, next);
            }
            if (first)
                x += SpacingRules.GetBarlineToItemSpace(measure.Items[itemIndex]);
            return x;
        }

        var columnItems = Rendering.SharedRenderer.ChangeColumnItems(measure, itemIndex);
        double hung = itemX;
        hung -= ml.ChangeColumnHangs != null
                && ml.ChangeColumnHangs.TryGetValue(timing, out var hang)
            ? hang
            : SpacingRules.MidMeasureChangeRightGap(fonts, columnItems);
        hung += SpacingRules.MidMeasureChangeOffsetWithin(fonts, columnItems, measure.Items[itemIndex]);
        return hung;
    }

    /// <summary>
    /// A TAB staff's own ink: one box per fret digit, on the string line it is drawn on.
    /// </summary>
    /// <remarks>
    /// The tab analogue of <see cref="AddNoteBoxToSkylines"/>, and it exists for the same
    /// reason that one seeds a notehead's LILC ink rather than a nominal staff space — the
    /// silhouette has to be what gets drawn. A digit is centred on its string line and is
    /// <see cref="TabConstants.FretDigitHeight"/> tall, which is more than the 1.5 string gap,
    /// so the digits on the OUTER strings are the extreme of a tab staff's silhouette in both
    /// directions. Everything else about the staff (stems, beams, articulations) is seeded by
    /// the shared paths, which already read the tab geometry.
    /// <para>
    /// The string a note lands on is asked of <c>Tunings.CalculateFret</c> — the same call the
    /// renderer makes, with the same sounding shift — so the box is at the drawn string and
    /// not at a pitch position. The width follows the digit count for the same reason: a
    /// two-digit fret really is wider, and the chord row above it should know.
    /// </para>
    /// </remarks>
    private void AddTabStaffToSkylines(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts, double staffMiddleUp,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        int[] tuning = Tunings.GetTuning(staff.Tuning ?? TuningType.Guitar);
        if (tuning.Length == 0)
            return;
        double space = EngravingDefaults.TabStringSpace(tuning.Length);
        // String 1 is the TOP line; the middle of the span is this staff's reference point.
        double topLineUp = staffMiddleUp + (tuning.Length - 1) * space / 2.0;
        int shift = Tunings.SoundingShift(staff.TabSourceClef, staff.Transposition);
        // The digit's box is the score's (fonts { tab step … }), the same em the pen
        // and the column reservation read (TabConstants.FretEm).
        double fretEm = TabConstants.FretEm(_fonts, tuning.Length);
        double half = TabConstants.FretDigitHeight(_fonts, tuning.Length) / 2.0;

        foreach (var voice in staff.Voices)
        {
            foreach (var measureLayout in measureLayouts)
            {
                int measureIndex = measureLayout.MeasureIndex;
                if (measureIndex >= voice.Measures.Length)
                    continue;
                var measure = voice.Measures[measureIndex];
                for (int itemIndex = 0; itemIndex < measure.Items.Length; itemIndex++)
                {
                    var item = measure.Items[itemIndex];
                    // Grace time is drawn as a SMALL fret by GraceNoteEngraver — see the
                    // notation silhouette's skip above.
                    if (item.GraceTime)
                        continue;
                    // The digit sits under the notehead CENTRE, the same offset the renderer
                    // draws it at (SharedRenderer.Tab, TabHeadCenterOffset).
                    double x = measureLayout.X
                        + LayoutUtilities.GetItemXOffset(
                            voice.Measures, measureIndex, itemIndex, measureLayout)
                        + EngravingDefaults.TabHeadCenterOffset;
                    for (int s = 0, sc = TabSoundingNoteCount(item); s < sc; s++)
                    {
                        var (midi, preferred) = TabSoundingNote(item, s);
                        var (stringNum, fret) = Tunings.CalculateFret(midi + shift, tuning, preferred);
                        double lineUp = topLineUp - (stringNum - 1) * space;
                        double width = TabConstants.FretGlyphWidth(_fonts, tuning.Length,
                            fret.ToString(CultureInfo.InvariantCulture), fretEm);
                        upSkyline.MergeBox(
                            x - width / 2, x + width / 2, lineUp - half, lineUp + half);
                        downSkyline.MergeBox(
                            x - width / 2, x + width / 2, lineUp - half, lineUp + half);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Seeds a FULL-notation tab staff's DRAWN stems and beams — the tab's own geometry, not
    /// the notation quanter's — into its skylines. A numbers-only tab draws neither and seeds
    /// nothing.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/property-init.ly:822-839 tabFullNotation, tabvoice::draw-double-stem-for-half-notes
    ///   — that block's <c>\revert TabStaff.Stem.stencil</c> / <c>\revert TabStaff.Beam.stencil</c>
    ///   lines: on a full-notation tab the Stem and Beam grobs of the TabVoice print again, and
    ///   they are members of the TabStaff's axis group like any other ink.
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-940 skyline_spacing — a group's inside
    ///   skyline is its members' stencils, so those stems and beams are in it and every
    ///   outside-staff grob (a MetronomeMark above all) is placed clear of them.
    /// <para>
    /// ⚠️ THE NOTATION SEED IS WRONG FOR A TAB IN BOTH AXES, which is why this arm exists
    /// instead of letting <see cref="AddBeamsToSkyline"/> run: a tab beam's direction comes from
    /// the STRINGS (<see cref="TabStaffGeometry.GroupStemUp"/>, a bass run on the low strings
    /// beams UP where the notation staff beams DOWN) and its line is the tab quanter's
    /// (<see cref="TabBeamQuant"/>), so the notation <c>BeamLayout</c> positions describe ink the
    /// tab never draws. MEASURED 2026-09-02 on the owner's Billie Jean bassTab book and
    /// scratch/p321/fx/fx11-tempo-beam.lys: the tempo's quiet baseline (staff + 0.8) ran
    /// straight through the first bar's up-beam, while the notation staff of the same book —
    /// whose skyline carried its beam — lifted the tempo over it, as LilyPond does for the tab
    /// too (fx11-hand-tab.ly, 2.26.0).
    /// </para>
    /// <para>
    /// The frame: device Y grows DOWNWARD and the tab's middle sits at device 0, so the
    /// geometry's top line is at −(tabHeight/2) and a device y is <c>staffMiddleUp − y</c> in
    /// this skyline's Y-up. The beam edge is the same quanted line the renderer draws and the
    /// scripts clear (<see cref="ArticulationEngraver.TabBeamOuterEdgeY"/>); the unbeamed stem
    /// tip is <see cref="TabStaffGeometry.UnbeamedStemTipY"/>, the renderer's own reach, and
    /// the flag of an unbeamed eighth is the same box the notation seed claims (Flag::width),
    /// hung from that tip.
    /// </para>
    /// </remarks>
    private void AddTabStemsAndBeamsToSkylines(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts, double staffMiddleUp,
        ImmutableArray<BeamLayout> beams,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline, bool pureBeams = false)
    {
        if (staff.TabNumbersOnly || staff.Tuning is not { } tuning)
            return;
        int strings = Tunings.GetStringCount(tuning);
        if (strings == 0)
            return;
        double space = EngravingDefaults.TabStringSpace(strings);
        double tabHeight = (strings - 1) * space;
        var geom = new TabStaffGeometry(_fonts, tuning, -tabHeight / 2.0, staff.TabSourceClef, staff.Transposition);
        double YUp(double deviceY) => staffMiddleUp - deviceY;

        // Lent, and given back at the end of the walk (see RentSuppressed).
        var beamed = RentSuppressed(beams);
        if (!beams.IsDefaultOrEmpty)
        {
            foreach (var b in beams)
            {
                var g = b.Group;
                if (g.IsCrossStaff)
                    continue;
                double xLeft = Math.Min(b.LeftX, b.RightX);
                double xRight = Math.Max(b.LeftX, b.RightX);
                if (xRight <= xLeft)
                    continue;
                bool up = geom.GroupStemUp(g.MemberItems());
                if (pureBeams)
                {
                    // The page breaker's silhouette: each member's UNBEAMED stem in the
                    // group's direction, no beam (see AddPureBeamStemsToSkyline).
                    double half = EngravingDefaults.StemThickness / 2;
                    for (int i = 0; i < g.Members.Length; i++)
                    {
                        var item = g.ItemOf(i);
                        int headString = geom.StemHeadString(item, up);
                        if (geom.UnbeamedStemTipY(item, up, headString) is not { } pureTip)
                            continue;
                        double sx = b.MemberXPositions[i] + EngravingDefaults.TabHeadCenterOffset;
                        double yHead = YUp(geom.StringY(headString));
                        double yTip = YUp(pureTip);
                        if (up)
                            upSkyline.MergeBox(sx - half, sx + half, yHead, yTip);
                        else
                            downSkyline.MergeBox(sx - half, sx + half, yTip, yHead);
                    }
                    continue;
                }
                double yLeft = YUp(ArticulationEngraver.TabBeamOuterEdgeY(b, geom, xLeft));
                double yRight = YUp(ArticulationEngraver.TabBeamOuterEdgeY(b, geom, xRight));
                var sky = up ? upSkyline : downSkyline;
                sky.MergeSlope(xLeft, yLeft, xRight, yRight, thickness: 0);
            }
        }

        double halfStem = EngravingDefaults.StemThickness / 2;
        for (int vi = 0; vi < staff.Voices.Length; vi++)
        {
            var voice = staff.Voices[vi];
            foreach (var measureLayout in measureLayouts)
            {
                int measureIndex = measureLayout.MeasureIndex;
                if (measureIndex >= voice.Measures.Length)
                    continue;
                var measure = voice.Measures[measureIndex];
                for (int itemIndex = 0; itemIndex < measure.Items.Length; itemIndex++)
                {
                    var item = measure.Items[itemIndex];
                    if (item.GraceTime || item is not (NoteItem or ChordItem))
                        continue;
                    if (beamed is not null && beamed.Contains((vi, measureIndex, itemIndex)))
                        continue;
                    bool stemUp = geom.TabStemUp(item);
                    int headString = geom.StemHeadString(item, stemUp);
                    double headY = geom.StringY(headString);
                    if (geom.UnbeamedStemTipY(item, stemUp, headString) is not { } tipY)
                        continue;
                    // The stem stands on the digit axis (SharedRenderer.TabStemX).
                    double x = measureLayout.X
                        + LayoutUtilities.GetItemXOffset(
                            voice.Measures, measureIndex, itemIndex, measureLayout)
                        + EngravingDefaults.TabHeadCenterOffset;
                    double yHead = YUp(headY);
                    double yTip = YUp(tipY);
                    if (stemUp)
                        upSkyline.MergeBox(x - halfStem, x + halfStem, yHead, yTip);
                    else
                        downSkyline.MergeBox(x - halfStem, x + halfStem, yTip, yHead);

                    // ...and the FLAG of an unbeamed eighth or shorter — its glyph's outline,
                    // where SharedRenderer.Tab draws it (FlagDrawX, FlagPlacementY), as the
                    // notation seed takes it. \tabFullNotation reverts Flag.stencil too
                    // (ly/property-init.ly:833), so the flag is drawn and is in the axis
                    // group's skyline like the stem it hangs from.
                    // LILYPOND-REF: scm/define-grobs.scm:1633 Flag
                    //   grob::always-vertical-skylines-from-stencil;
                    //   lily/flag.cc:183-196 Flag::internal_calc_y_offset.
                    int noteValue = GlyphMetrics.NoteValueOf(item);
                    if (noteValue >= 8 && MusicGlyphs.Flag(noteValue, stemUp) is { } flagGlyph)
                    {
                        // A cue's flag is a cue's (SharedRenderer.Tab draws it at the cue's
                        // face and size), its box and outline read at the same.
                        bool cueFlag = GrobFontSize.IsReduced(item);
                        var (flagUp, flagDown) = cueFlag
                            ? TextOutlineSkylines.MusicGlyphProfile(
                                flagGlyph,
                                Rendering.SharedRenderer.FontSize * GrobFontSize.ScaleOf(item, SizedGrob.Flag),
                                GrobFontSize.DesignOf(item, SizedGrob.Flag))
                            : TextOutlineSkylines.MusicGlyphProfile(
                                flagGlyph, Rendering.SharedRenderer.FontSize);
                        var flagBox = cueFlag
                            ? GlyphMetrics.GetFlagBBox(GrobFontSize.FontOf(item, SizedGrob.Flag), noteValue, stemUp)
                            : GlyphMetrics.GetFlagBBox(noteValue, stemUp);
                        // ⚠️ The half-blot Y has no observer (session 812): the tab test reads
                        // the outline's shape, and an up flag's outline tops out under the tip.
                        double flagX = x + halfStem;
                        double flagUpY = yTip - (stemUp ? 1 : -1) * EngravingDefaults.BlotDiameter / 2;
                        // The page breaker's silhouette takes the flag's BOX, not its outline:
                        // a pure height is an interval, the glyph's extent from its origin.
                        // LILYPOND-REF: lily/flag.cc:183-196 internal_calc_y_offset (pure: the
                        //   stem's pure extent less half the blot); scm/define-grobs.scm Flag —
                        //   Y-extent from the stencil, the skyline from its outline.
                        // MEASURED (2.26.0, Lab sessions/p856, Alone Again score tab): an up
                        //   eighth's flag at 4.525 over the tab's middle where its stem ends at
                        //   4.5, a down one's at -3.025 under a stem ending at -3.0.
                        if (pureBeams && flagBox is var pb && pb != default)
                        {
                            upSkyline.MergeBox(flagX + pb.Left, flagX + pb.Right, flagUpY + pb.Bottom, flagUpY + pb.Top);
                            downSkyline.MergeBox(flagX + pb.Left, flagX + pb.Right, flagUpY + pb.Bottom, flagUpY + pb.Top);
                        }
                        else if (flagUp.Count > 0 || flagDown.Count > 0)
                        {
                            upSkyline.Merge(flagUp, flagX, flagUpY);
                            downSkyline.Merge(flagDown, flagX, flagUpY);
                        }
                        else if (flagBox is var fb && fb != default)
                        {
                            // No walkable music font: the glyph's designed box.
                            (stemUp ? upSkyline : downSkyline).MergeBox(
                                flagX + fb.Left, flagX + fb.Right, flagUpY + fb.Bottom, flagUpY + fb.Top);
                        }
                    }
                }
            }
        }
        GiveSuppressed(beamed);
    }

    /// <summary>How many fret digits an item draws — a note one, a chord its notes.</summary>
    /// <remarks>
    /// ⚠️ THIS PAIR EXISTS IN ORDER NOT TO ALLOCATE. It was one <c>yield return</c> method,
    /// and a C# iterator builds its state machine on the CALL — 64 bytes per tab item, whether
    /// the item sounds one digit or six. MEASURED (2026-09-20, session 446; the reader's
    /// corpus, 231 books x 8 forward keystrokes, Release): 37.57 calls a keystroke =
    /// 2,405 B/keystroke, spent to read at most a handful of ints (RULES §5.3).
    /// <para>
    /// ⚠️ NO TEST OBSERVES THE CHORD ARM — of either half. Session 446 poisoned it twice:
    /// reading note 0 for every digit of a chord left all 8,774 green, and so did a chord
    /// sounding NO digit at all. That is a debt written down, not a licence to change the
    /// shape (RULES §5.4: a green poison reports the absence of an observer).
    /// </para>
    /// </remarks>
    private static int TabSoundingNoteCount(MusicItem item) => item switch
    {
        NoteItem => 1,
        ChordItem chord => chord.Notes.Length,
        _ => 0
    };

    /// <summary>The (midi, preferred string) of the i-th fret digit an item draws.</summary>
    private static (int Midi, int PreferredString) TabSoundingNote(MusicItem item, int i)
        => item switch
        {
            NoteItem note => (note.Midi, note.StringNumber ?? 0),
            ChordItem chord => (chord.Notes[i].Midi, chord.Notes[i].StringNumber ?? 0),
            _ => default
        };

    /// <summary>
    /// Builds vertical skylines for a single staff about its REFERENCE POINT — Y=0 at the
    /// middle line, the frame LilyPond's own VerticalAxisGroup skylines are in. Used for
    /// staff-to-staff spacing within a multi-staff system.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/align-interface.cc:217-268 — per-staff skylines for spacing
    /// LILYPOND-REF: lily/page-layout-problem.cc:1075-1124 build_system_skyline()
    /// <para>
    /// ⚠️ THE ORIGIN IS THE MIDDLE LINE (changed 2026-07-27; it was the TOP line before).
    /// Every distance <c>Align_interface</c> computes is between two VerticalAxisGroup
    /// reference points, and a staff's reference point is its middle line — MEASURED, the
    /// probe dumps a staff group's extent as (-3.550000 . 3.800000), symmetric about the
    /// middle and not about the top. While this built about the top line, every consumer that
    /// wanted LilyPond's number added a half-staff back at its own call site, written out
    /// separately each time: a port acquires one frame adapter per call, and one of them
    /// eventually gets forgotten or doubled.
    /// </para>
    /// <para>
    /// ⚠️ STAFF-TO-STAFF DISTANCES DID NOT MOVE, and could not have: every staff's skyline
    /// shifts by the same <c>_staffHeight / 2</c> (this builder has ONE staff height, not one
    /// per staff), so <c>Skyline::distance</c> between any two of them is unchanged. What
    /// moved is the meaning of a single skyline's own numbers, so the consumers that read a
    /// HEIGHT out of one — rather than a distance between two — are the ones that changed
    /// with it: <c>LyricEngraver</c> (whose two adapters this removed) and the chord-row
    /// lookup in <c>LayoutEngine</c> (which now reflects once, at the edge).
    /// </para>
    /// <para>
    /// ⚠️ THE CLEF IS IN IT, and it was not until 2026-07-27. <see cref="SeedClef"/> used to
    /// be called only from <c>BuildSystemSkylines</c>, so the per-staff silhouette that
    /// <c>Align_interface</c> walks — staff-to-staff spacing, and the room a loose-line
    /// block is solved into — had never carried the one grob that reaches furthest out of
    /// a plain staff. LILYPOND-REF: lily/axis-group-interface.cc:914-940
    /// <c>skyline_spacing</c> — the inside-staff skylines carry every inside-staff grob and
    /// a Clef is one, the same sentence <see cref="SeedClef"/>'s own remark quotes.
    /// MEASURED on probe book LYRB before the fix: an up-height of 3.000000, which is a′'s
    /// stem tip and nothing else, where LilyPond dumps a VerticalAxisGroup up-extent of
    /// 3.800000 — its clef and its stems. The metric was never wrong: with
    /// <c>GlyphMetrics.ClefG</c> at (-2.550000 . 4.800000) on the G line at -1.000000 this
    /// now reads 3.800000, LilyPond's number exactly.
    /// ⚠️ <paramref name="systemLeft"/> IS WHERE THE CLEF IS, and NaN means "no clef" —
    /// the same contract <see cref="SeedClef"/> and <c>SeedSystemStaffSymbol</c> already
    /// had, for callers that want only the scalar extents.
    /// </para>
    /// <para>
    /// ⚠️ THE SEEDS ARRIVE IN TWO STAFF-LOCAL FRAMES and always did — see
    /// <c>StaffSkylineFrameTests</c>, which names each one. The staff symbol, noteheads,
    /// dynamics, articulations and beams are placed about the staff MIDDLE
    /// (<c>staffMiddleUp</c>); tuplet brackets, slurs and ties come from engravers run with no
    /// staff offset and are about the staff TOP (<c>staffTopUp</c>). The two read alike only
    /// while this origin was the top line, which is why the difference had never mattered.
    /// </para>
    /// </remarks>
    public (VerticalSkyline Up, VerticalSkyline Down) BuildStaffSkylines(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts,
        ImmutableArray<DynamicItem> dynamics = default,
        ImmutableArray<ArticulationLayout> articulationLayouts = default,
        ImmutableArray<TupletBracketLayout> tupletBrackets = default,
        ImmutableArray<SlurLayout> slurs = default,
        ImmutableArray<TieLayout> ties = default,
        ImmutableArray<BeamLayout> beams = default,
        double systemLeft = double.NaN,
        IReadOnlyDictionary<RestShiftKey, double>? restShifts = null)
        => PlaceDynamicsOn(
            BuildInsideStaffSkylines(staff, measureLayouts, articulationLayouts,
                tupletBrackets, slurs, ties, beams, systemLeft, restShifts),
            staff, dynamics, measureLayouts, beams, copyFirst: false,
            articulationLayouts: articulationLayouts, restShifts: restShifts);

    /// <summary>
    /// THE inside-staff skyline: every grob that declares no <c>outside-staff-priority</c> —
    /// the staff symbol, the clef, the notes (with the shifts a rest collision gave them),
    /// the scripts, tuplet brackets, slurs, ties and beams. Nothing that the outside-staff
    /// pass places is in it.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-935 inside_staff_skylines — the
    ///   elements whose priority is unset, collected ONCE; :952-972
    ///   add_grobs_of_one_priority then places the rest against it in priority order.
    /// <para>
    /// ★ ONE PER (system, staff), and every consumer reads the same object. Lily# used to
    /// rebuild this silhouette at five call sites, each passing its own subset of the side
    /// tables, which is the shape HANDOFF §5.2.1② names: the subsets could not agree, and
    /// they did not — the chain's closing staff and the chord row were missing scripts and
    /// beams, the stacker's seed was missing scripts. It also cost what a rebuild costs:
    /// measured on a 512-script page, one script's profile was merged FOUR times per layout.
    /// </para>
    /// </remarks>
    public (VerticalSkyline Up, VerticalSkyline Down) BuildInsideStaffSkylines(
        Staff staff, ImmutableArray<MeasureLayout> measureLayouts,
        ImmutableArray<ArticulationLayout> articulationLayouts = default,
        ImmutableArray<TupletBracketLayout> tupletBrackets = default,
        ImmutableArray<SlurLayout> slurs = default,
        ImmutableArray<TieLayout> ties = default,
        ImmutableArray<BeamLayout> beams = default,
        double systemLeft = double.NaN,
        IReadOnlyDictionary<RestShiftKey, double>? restShifts = null,
        ImmutableArray<FingeringLayout> fingerings = default,
        GraceSeeds? graceSeeds = null,
        List<ArticulationLayout>? clearedDiagrams = null)
    {
        var upSkyline = new VerticalSkyline(VerticalDirection.Up);
        var downSkyline = new VerticalSkyline(VerticalDirection.Down);

        // The middle line IS the origin: every helper that takes this places its ink relative
        // to the staff middle, so this one number says which frame the result is in.
        const double staffMiddleUp = 0;
        // ...and THIS staff's size says what a staff-space is worth here. Asked for once, at
        // the top, and carried into the seeds — LilyPond's own shape, where the size lives on
        // the context's font rather than being applied to a finished skyline (see StaffSize).
        var size = StaffSize.Of(staff);
        // ...and HOW TALL THIS STAFF IS, which is not the score's nominal height: a six-string
        // tab spans 7.500000 and a four-string one 4.500000, because LilyPond's TabStaff sets
        // StaffSymbol.staff-space = 1.5 whatever the string count. Asked of the one home
        // (MultiStaffLayouter.StaffHeightOf) rather than derived here, because the system
        // silhouette a few hundred lines up already reads the placed StaffLayout.Height and a
        // second answer is what let the two disagree.
        // ⚠️ ALREADY MAGNIFIED. An ossia's height carries OssiaScaleFactor, which is the same
        // number StaffSize.Magnification is, so this must NOT go through size.Span as the
        // nominal half did — the two spellings agree to the last digit for every ossia
        // (4.000000 / 2 * 0.707107 either way) and differ only for a tab, which is the staff
        // the nominal answer was wrong about.
        double staffHeight = MultiStaffLayouter.StaffHeightOf(staff, _staffHeight);
        // ...and the step to the OTHER staff-local frame, for the seeds whose engravers were
        // run with no staff offset and so measure from the staff's TOP line. Derived from the
        // origin rather than written as a half-staff, so the two cannot drift apart: it was 0
        // while the origin was the top line and is the half-staff now that it is the middle.
        double staffTopUp = staffMiddleUp + staffHeight / 2.0;

        // Everything up to the dynamics is a pure ACCUMULATION — one skyline built from many
        // boxes and outlines, with nothing reading it in between — which is what the batch
        // contract is for: append now, resolve once at EndBatch, instead of re-resolving the
        // whole profile at each of a staff's hundreds of seeds. Byte-identical (the resolve
        // keeps the highest at each point and max is commutative), and the same lever the
        // figure row's stacking needed for the same reason.
        // ⚠️ THE BATCH ENDS BEFORE AddDynamicsToSkyline, which READS the accumulated down
        // profile (its collision pass) and must see each dynamic it merges.
        upSkyline.BeginBatch();
        downSkyline.BeginBatch();

        // The staff symbol itself (the 5 lines, ±StaffHeight/2 around the middle)
        // is part of LilyPond's VerticalAxisGroup skyline, so adjacent staves are
        // spaced to clear each other's STAFF LINES — not just their notes. Seed it
        // first as the baseline; notes/ledgers then extend it outward.
        // LILYPOND-REF: lily/axis-group-interface.cc:914-940 skyline_spacing —
        //   inside_staff_skylines include the StaffSymbol grob.
        // ⚠️ A TEXT ROW HAS NO StaffSymbol GROB. A lead sheet's chords/lyrics track prints
        // no staff lines — the fact SeedSystemStaffSymbol and SeedClef already carry — so it
        // has none to put in a skyline. Until 2026-07-27 this seeded a full five-line box
        // (±2.050000) for a row that draws nothing: ink reserved where there is none, and
        // the reason a text row's skyline looked populated while the row's OWN ink was in no
        // skyline at all (MultiStaffLayouter.BuildAllStaffSkylines seeds that).
        if (!staff.IsTextRow)
            SeedStaffSymbol(measureLayouts, staffMiddleUp, size,
                MultiStaffLayouter.LineExtentOf(staff, _staffHeight),
                upSkyline, downSkyline);
        // ...and its bar lines, which on a staff of fewer lines reach past them (SeedBarlines).
        if (!staff.IsTextRow)
            SeedBarlines(staff, measureLayouts, staffMiddleUp, upSkyline, downSkyline);

        // ...and the clef, which on a plain staff is the extreme ink in BOTH directions —
        // further out than any note that stays inside the staff. The same seed the system
        // silhouette gets, in this staff's own frame.
        // LILYPOND-REF: lily/axis-group-interface.cc:914-940 skyline_spacing — the
        // inside-staff skylines carry every inside-staff grob, and a Clef is one, so it is
        // in the vertical skyline Align_interface walks exactly as a notehead is.
        SeedClef(staff, staffMiddleUp, systemLeft, size, upSkyline, downSkyline);
        // ...and the key signature after it, whose sharps and flats stand out of the staff — an
        // inside-staff grob like the clef (SeedLineStartKey's LILYPOND-REF). ⚠️ IT WAS SEEDED
        // ONLY INTO THE SYSTEM'S EDGE SKYLINES (the systems' spacing), so the marks, which stand
        // on this staff's own profile, never saw it: a section label at the head of the piece
        // stood at the staff's line beside an A major's G♯, which reaches 1.9 above the top line,
        // and touched it (owner's report 2026-10-25, LilySharp-Lab corpora/ベースタブLy/key-section;
        // LilyPond 2.26.0 lifts the box clear, its bottom 2.38 over the top line).
        if (_score is { } keyScore)
            SeedLineStartKey(keyScore, staff, measureLayouts, staffMiddleUp, systemLeft, upSkyline, downSkyline);
        // ...and the meter beside it, where a face's digits stand out of the staff (SeedMeter).
        SeedLineStartMeter(staff, measureLayouts, staffMiddleUp, systemLeft, size, upSkyline, downSkyline);
        SeedLineEndMeter(staff, measureLayouts, staffMiddleUp, systemLeft, upSkyline, downSkyline);

        AddStaffToSkylines(staff, measureLayouts, staffMiddleUp,
            upSkyline, downSkyline, beams, restShifts, graceSeeds);

        // A tab staff's above/below Scripts (fermata, flageolet, accent, …) are
        // engraved only after spacing, so they were absent from this skyline and a
        // forced-above fermata dropped into the gap onto the staff above's low
        // noteheads. Their staff-local extent is spacing-independent, so seed it now.
        AddArticulationLayoutsToSkyline(articulationLayouts, staffMiddleUp, size, upSkyline, downSkyline);

        // ...and the FINGERINGS beside them, for the same reason and by the same rule: a
        // Fingering declares no outside-staff-priority, so it is never MOVED by the collision
        // pass and is always IN the profile that pass starts from.
        // LILYPOND-REF: lily/axis-group-interface.cc:541-561 internal_calc_pure_relevant_grobs — a grob with no
        //   outside-staff-priority is left at -infinity and so is not a mover; :914-950
        //   inside_staff_skylines collects exactly those, and add_grobs_of_one_priority then
        //   places the movers against them.
        // ⚠️ NOTHING RESERVED A FINGERING UNTIL 2026-08-10, and the defect was reported by
        // eye before it was measured: on corpus book chord-repetition the down digit and the
        // \p printed on top of each other. MEASURED (ledger fingering.chord.dynamic-*, books
        // DYF/DYN/DYU): LilyPond puts that dynamic 1.495999 further down when the digit is
        // there and NOT ONE THOUSANDTH further when the same book's fingering goes up
        // instead — the pass, pointwise, clearing real ink.
        AddFingeringsToSkyline(fingerings, staffMiddleUp, size, upSkyline, downSkyline);

        // A tuplet bracket is ordinary ink INSIDE the staff's own axis group in LilyPond,
        // so the staff below must clear it exactly as it clears the clef. Nothing seeded
        // it here before, and the consequence was visible rather than theoretical: a
        // bracket over notes reaching towards the neighbour was drawn straight across that
        // neighbour's staff lines.
        AddTupletBracketsToSkyline(_fonts, tupletBrackets, staffTopUp, size, upSkyline, downSkyline);

        // A slur is an ordinary inside-staff grob in LilyPond too (no
        // outside-staff-priority), so it joins the staff's vertical skyline like the
        // clef and the tuplet bracket, and the staff below must clear its bow. Nothing
        // seeded it here before; the gap rested on the notes and a slur drooping into it
        // was reserved nowhere. audit/lp-geometry staff.staff.slur-{under,over}-notes.
        AddSlursToSkyline(slurs, staffTopUp, size, upSkyline, downSkyline);

        // A tie is the same kind of grob as the slur — vertical-skylines from its stencil,
        // no outside-staff-priority (scm/define-grobs.scm Tie) — so it joins the staff's own
        // skyline too, and a staff below must clear its bow. Ties were reserved nowhere;
        // audit/lp-geometry staff.staff.tie-{under,over}-notes measured the gap resting on
        // the notes alone (-0.560901).
        AddTiesToSkyline(ties, staffTopUp, size, upSkyline, downSkyline);

        // A beam is ordinary ink inside the staff's own axis group (scm/define-grobs.scm Beam
        // carries vertical-skylines from its stencil and sets no outside-staff-priority), so a
        // staff below must clear its outer edge exactly as it clears a tuplet bracket. The
        // members' fixed stems were suppressed above; this seeds the real drawn geometry.
        // A TAB staff's beams (and its unbeamed stems) are its OWN geometry — the string-based
        // direction and the tab quanter's line — so they take their own arm; the notation
        // BeamLayout positions describe ink a tab never draws (AddTabStemsAndBeamsToSkylines).
        if (staff.IsTab)
            AddTabStemsAndBeamsToSkylines(staff, measureLayouts, staffMiddleUp, beams,
                upSkyline, downSkyline);
        else
            AddBeamsToSkyline(beams, staffMiddleUp, size, upSkyline, downSkyline);

        // ...and the accumulation is complete: resolve once, before the one pass that reads.
        upSkyline.EndBatch();
        downSkyline.EndBatch();

        // ...and the chord diagrams an @chord chose, which READ it: each stands over the
        // whole inside profile under its grid (2026-09-28, see PlaceDiagramsUnderNames).
        PlaceDiagramsUnderNames(articulationLayouts, size, upSkyline, clearedDiagrams);

        return (upSkyline, downSkyline);
    }

    /// <summary>
    /// Places each chord diagram an <c>@chord</c> chose over the staff's finished inside
    /// profile (<see cref="ArticulationEngraver.DiagramYUpOverInk"/>) and merges it in there,
    /// so what stands on the staff after it — the chord-name line, the movers — clears the
    /// diagram where it is drawn. <paramref name="cleared"/>, when given, receives each
    /// diagram at its placed height: the drawn pass reads its positions from here
    /// (<c>LayoutEngine.ClearChordDiagramsOverStaffInk</c>), so the reserved diagram and the
    /// drawn one are one answer.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN (2026-09-28). Until then the diagram was merged with the other scripts at
    /// its Script side-position, which is supported by its note's heads and stem only; on the
    /// owner's "Shape chords" book the Cm grid stood in the ♭ of its top note. In order: a
    /// later diagram clears an earlier one it overhangs (the spacing stands them side by side,
    /// SpacingRules.ApplyFretFrameSpacing, so this binds only where that could not).
    /// </remarks>
    private static void PlaceDiagramsUnderNames(
        ImmutableArray<ArticulationLayout> articulationLayouts, StaffSize size,
        VerticalSkyline upSkyline, List<ArticulationLayout>? cleared)
    {
        if (articulationLayouts.IsDefaultOrEmpty)
            return;
        foreach (var a in articulationLayouts)
        {
            if (!ArticulationEngraver.IsDiagramUnderName(a))
                continue;
            var placed = a with
            {
                YUp = ArticulationEngraver.DiagramYUpOverInk(a, upSkyline, size.Magnification),
            };
            ArticulationEngraver.MergeScriptProfile(
                upSkyline, placed, size.Span(placed.YUp), size.Magnification);
            cleared?.Add(placed);
        }
    }

    /// <summary>
    /// The outside-staff pass at priority 250: places each dynamic against the accumulated
    /// inside-staff profile and merges its ink back in, exactly as LilyPond's
    /// <c>add_grobs_of_one_priority</c> does.
    /// </summary>
    /// <remarks>
    /// Dynamics LAST — they are OUTSIDE-staff grobs: LilyPond first builds the inside-staff
    /// skyline and then places each outside-staff grob against it, so a below dynamic's final
    /// position needs the full inside profile (the beam face is what pushes it in the DSB
    /// regime). The seed runs the same two steps the draw runs — the pointwise side-position
    /// quiet position, then the outside-staff collision pass over the accumulated down
    /// profile — and merges the label's own outline so the inter-staff gap reserves it.
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-950 skyline_spacing —
    ///   inside skylines first, then add_grobs_of_one_priority in priority order.
    /// audit/lp-geometry staff.staff.dynamic-{head-support,beam-avoid,stem-binding}.
    /// <para>
    /// ⚠️ <paramref name="copyFirst"/> is what lets the inside skyline be SHARED: this step
    /// mutates, so a caller holding the one per-(system, staff) inside profile must not hand
    /// it in directly. Copying a resolved skyline is a list copy; rebuilding it is hundreds
    /// of seeds and a resolve.
    /// </para>
    /// </remarks>
    public (VerticalSkyline Up, VerticalSkyline Down) PlaceDynamicsOn(
        (VerticalSkyline Up, VerticalSkyline Down) inside,
        Staff staff, ImmutableArray<DynamicItem> dynamics,
        ImmutableArray<MeasureLayout> measureLayouts,
        ImmutableArray<BeamLayout> beams = default, bool copyFirst = true,
        ImmutableArray<ArticulationLayout> articulationLayouts = default,
        IReadOnlyDictionary<RestShiftKey, double>? restShifts = null)
    {
        var upSkyline = copyFirst ? Copy(inside.Up) : inside.Up;
        var downSkyline = copyFirst ? Copy(inside.Down) : inside.Down;
        var size = StaffSize.Of(staff);
        // Priority 75 FIRST, then 250 — LilyPond's ascending order. The fermata family is
        // the only script that declares one, and the room reserves it where its engraver put
        // it (Lily#'s outside-staff pass runs later than this; see
        // AddArticulationLayoutsToSkyline's remark).
        // …except over a chord diagram, where it is reserved where the pass WILL put it.
        articulationLayouts = LiftMoversOverDiagrams(articulationLayouts, size, upSkyline);
        AddArticulationLayoutsToSkyline(articulationLayouts, staffMiddleUp: 0, size,
            upSkyline, downSkyline, moversInstead: true);
        AddDynamicsToSkyline(staff, dynamics, measureLayouts, staffMiddleUp: 0,
            size, upSkyline, downSkyline, beams, restShifts);
        return (upSkyline, downSkyline);
    }

    /// <summary>
    /// The scripts with each above-staff 75 mover (the fermata family) that stands over a
    /// chord diagram an <c>@chord</c> / <c>chord(…)</c> chose lifted to where the outside-staff
    /// pass will draw it — clear of <paramref name="insideUp"/>, which holds the diagram, by
    /// outside-staff-padding. Every other script is returned as it was (and so is the array,
    /// on a staff with no such diagram).
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN, found 2026-11-12 writing large scores to try the grammar:
    /// <c>chord(Gmaj9 3x0202)1@fermata</c> under a <c>chords</c> row drew the fermata through
    /// the row's symbol. The diagram is inside-staff ink here (the owner's decision of
    /// 2026-09-27, <see cref="ArticulationSpacing.OutsideStaffPriority(Model.ArticulationItem)"/>)
    /// and is placed over the head, so the fermata's engraver position is INSIDE the grid, and
    /// the outside-staff pass then lifts it over the whole diagram
    /// (<c>OutsideStaffStacker.PlaceArticulations</c>) — some six spaces. The room reserved it at
    /// the engraver position, where the diagram's own ink hid it, so the chord row was set on
    /// the diagram and the fermata arrived in the row.
    /// ⚠️ NARROW ON PURPOSE: everywhere else the engraver position stays the room's reservation
    /// (the standing approximation <see cref="AddArticulationLayoutsToSkyline"/> names), which
    /// the LilyPond-pinned books were measured with; a diagram is the one support tall enough
    /// that the two positions part by more than the row's padding.
    /// ⚠️ LilyPond's own picture is the other order — fermata (75) on the head, the diagram
    /// (a TextScript, 450) over it — and it is not reachable while the diagram is support:
    ///   departs from: lily/axis-group-interface.cc:952-972 add_grobs_of_one_priority — 75
    ///     is placed before 450, so the diagram clears the fermata.
    ///   goes away when: the diagram under a name is placed AFTER the 75 stage (a mover the
    ///     name line then stands over), which is the stacker's order to change, not the room's.
    ///   observed by: EngravingCollisions2Tests.AFermataOnAChordItem_StandsClearOfTheChordRowOverIt.
    /// LILYPOND-REF: lily/axis-group-interface.cc:45 default_outside_staff_padding_ = 0.46.
    /// </remarks>
    private static ImmutableArray<ArticulationLayout> LiftMoversOverDiagrams(
        ImmutableArray<ArticulationLayout> articulationLayouts, StaffSize size,
        VerticalSkyline insideUp)
    {
        if (articulationLayouts.IsDefaultOrEmpty)
            return articulationLayouts;
        ImmutableArray<ArticulationLayout>.Builder? lifted = null;
        for (int i = 0; i < articulationLayouts.Length; i++)
        {
            var a = articulationLayouts[i];
            if (!a.IsAbove || a.OutsideStaffPriority is not { } priority
                || ArticulationSpacing.IsTextScriptStage(priority))
                continue;
            double left = a.X + a.Ink.Left * size.Magnification;
            double right = a.X + a.Ink.Right * size.Magnification;
            bool overDiagram = false;
            foreach (var d in articulationLayouts)
                if (ArticulationEngraver.IsDiagramUnderName(d)
                    && d.X + d.Ink.Left * size.Magnification < right
                    && d.X + d.Ink.Right * size.Magnification > left)
                {
                    overDiagram = true;
                    break;
                }
            if (!overDiagram)
                continue;
            var (_, myDown) = ArticulationEngraver.ScriptSkylines(a, size.Span(a.YUp), size.Magnification);
            double push = myDown.Distance(insideUp) + OutsideStaffPadding;
            if (double.IsInfinity(push) || push <= 0)
                continue;
            (lifted ??= articulationLayouts.ToBuilder())[i] =
                a with { YUp = a.YUp + push / size.Magnification };
        }
        return lifted?.ToImmutable() ?? articulationLayouts;
    }

    /// <summary>An independent copy of a RESOLVED skyline — the cheap half of sharing one
    /// inside-staff profile between the consumers that mutate their own view of it.</summary>
    /// <remarks>
    /// ⚠️ "CHEAP" IS MEASURED, NOT ASSUMED (2026-08-05, session 93), because a handoff item
    /// had it named as the island's whole perf debt and the fix as "stop copying". COUNTED
    /// over one steady-state layout: a 256-script four-staff book makes 32 copies totalling
    /// 7 632 buildings = 238.50 KB against 80 972 KB of layout allocation — 0.29%. The
    /// script-free control is 62.50 KB of 11 907 KB and a tab book 76.12 KB of 17 545 KB.
    /// ⇒ REMOVING EVERY COPY CANNOT RETURN AN 11% DEBT. Whatever that number is, it is the
    /// profile's CONTENTS (a script is ~10 buildings of padded outline where it used to be
    /// one flat box, which is fidelity and not waste), not the sharing. Do not rewrite
    /// VerticalSkyline into an offset view on the strength of the old diagnosis.
    /// </remarks>
    internal static VerticalSkyline Copy(VerticalSkyline sky)
        => VerticalSkyline.FromResolvedBuildings(sky.Direction, sky.Buildings);

    /// <summary>
    /// The (voice, measure, item) keys of notes whose FIXED per-note stem must be suppressed
    /// because their beam's real geometry is seeded instead (see <see cref="AddBeamsToSkyline"/>).
    /// A beamed stem is drawn to the quanter's length, not <c>DefaultStemLength</c>, so leaving
    /// the fixed 3.5 stem in the box would over-reserve it and the seed would never bind.
    /// </summary>
    /// <remarks>
    /// A CROSS-STAFF beam's members are suppressed WITHOUT a seed: LilyPond leaves
    /// cross-staff grobs out of the vertical skylines altogether — the beam cannot be
    /// formatted until the staff distance is known, so spacing deliberately ignores it —
    /// and a stem whose beam is cross-staff is itself cross-staff, so the stems are out
    /// too (only the noteheads remain, and those this builder reserves regardless). The
    /// fixed 3.5 stem Lily# used to keep for them reserved ink LilyPond does not.
    /// LILYPOND-REF: lily/axis-group-interface.cc:850-858 ("we just leave cross-staff
    ///   grobs out of the skyline altogether"), :921,:954 skyline_spacing skips
    ///   cross-staff elements; lily/stem.cc:1278-1290 Stem::is_cross_staff — a stem is
    ///   cross-staff iff its beam is.
    /// A same-staff KNEED beam still keeps the per-note fixed stem: LilyPond DOES carry
    /// its real Beam/Stem stencils in the skylines, but Lily# has no faithful model of
    /// the knee's stencil band yet (a knee has stems on BOTH sides, so neither of
    /// OuterEdgeStaffSpaceAtX's two faces names its band), so porting it is deferred
    /// until the band is measured from LP — see HANDOFF §1.
    /// audit/lp-geometry staff.staff.beam-{under,over}-notes.
    /// </remarks>
    internal static IReadOnlySet<(int Voice, int Measure, int Item)> BeamedItemsToSuppress(
        ImmutableArray<BeamLayout> beams)
    {
        if (beams.IsDefaultOrEmpty)
            return NothingSuppressed;
        // ★ THE ROOM FIRST, so the set is built once at its final size instead of growing
        // through 3 -> 7 -> 17 -> ... and copying at every step. This is an UPPER BOUND on
        // purpose: it counts a kneed group's members too, which the walk below skips, so the
        // set can end up smaller than its room but never larger — and reading Members.Length
        // costs no allocation and does not re-ask IsKnee. MEASURED over the reader's corpus
        // (231 books x 8 keystrokes): 17.45 keys a call at 1,411.78 B, of which everything
        // above ~31 B a key was regrowth; no call ever adds the same key twice.
        int room = Room(beams);
        if (room == 0)
            return NothingSuppressed;
        var set = new HashSet<(int, int, int)>(room);
        FillBeamedItemsToSuppress(beams, set);
        return set;
    }

    private static int Room(ImmutableArray<BeamLayout> beams)
    {
        int room = 0;
        foreach (var b in beams)
            room += b.Group.Members.Length;
        return room;
    }

    private static void FillBeamedItemsToSuppress(
        ImmutableArray<BeamLayout> beams, HashSet<(int, int, int)> set)
    {
        foreach (var b in beams)
        {
            var g = b.Group;
            if (g.IsKnee && !g.IsCrossStaff)
                continue;
            foreach (var m in g.Members)
                set.Add((g.VoiceIndex, m.ResolveMeasureIndex(g.MeasureIndex), m.ItemIndex));
        }
    }

    /// <summary>
    /// <see cref="BeamedItemsToSuppress"/> into a set lent from one the thread keeps between
    /// staves — null for a staff with nothing to suppress. Given back with
    /// <see cref="GiveSuppressed"/> once the staff's walk is done.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 472's census at HEAD, Release, the reader's corpus, eight forward
    /// keystrokes a book): 1.81 sets a keystroke at 17.51 keys (max 42), 1,240 B a keystroke,
    /// and none reachable once the render that built it returned — both callers only ask
    /// <c>Contains</c> inside the staff walk they build it for.
    /// <para>
    /// RENTING TAKES IT OUT OF THE DRAWER (session 421's idiom), THE CLEARING IS ON GIVE
    /// (session 456) — a set given back dirty would suppress the next staff's stems at every
    /// (voice, measure, item) this staff's beams named. A throw between the rent and the give
    /// only costs the next staff a new set. WHAT IT RETAINS is one set a thread at that
    /// thread's most-beamed staff, emptied.
    /// </para>
    /// </remarks>
    private static HashSet<(int Voice, int Measure, int Item)>? RentSuppressed(
        ImmutableArray<BeamLayout> beams)
    {
        if (beams.IsDefaultOrEmpty)
            return null;
        int room = Room(beams);
        if (room == 0)
            return null;
        var set = t_suppressed ?? new HashSet<(int Voice, int Measure, int Item)>(room);
        t_suppressed = null;
        set.EnsureCapacity(room);
        FillBeamedItemsToSuppress(beams, set);
        return set;
    }

    /// <summary>Puts a finished staff's suppression set back, emptied, with its capacity.</summary>
    private static void GiveSuppressed(HashSet<(int Voice, int Measure, int Item)>? set)
    {
        if (set is null)
            return;
        set.Clear();
        t_suppressed = set;
    }

    [ThreadStatic]
    private static HashSet<(int Voice, int Measure, int Item)>? t_suppressed;

    /// <summary>
    /// The answer for a staff with nothing to suppress — one immutable instance for the whole
    /// process, because the set is READ and never written.
    /// </summary>
    private static readonly IReadOnlySet<(int Voice, int Measure, int Item)> NothingSuppressed =
        System.Collections.Frozen.FrozenSet<(int Voice, int Measure, int Item)>.Empty;

    /// <summary>
    /// Seeds the drawn beams into the per-staff skylines, so the inter-staff gap reserves the
    /// real beam geometry rather than the fixed stem <see cref="AddNoteBoxToSkylines"/> would
    /// give each member. The analogue of <see cref="AddTupletBracketsToSkyline"/> and
    /// <see cref="AddTiesToSkyline"/> for the beam.
    /// </summary>
    /// <remarks>
    /// The outer edge is <see cref="BeamLayout.OuterEdgeStaffSpaceAtX"/> — the stem tip plus
    /// half <c>Beam.thickness</c> (plus the stack for multiple beams) — the one canonical line
    /// scripts, slurs and tuplet brackets already clear a beam by, so the reservation and the
    /// drawing come from ONE computation. It is Y-up from the staff MIDDLE, so it is rebased
    /// to this skyline's origin (the staff top) by <c>+ staffMiddleUp</c>, exactly as the note
    /// boxes are. A beam sits entirely on its stems' side, so it joins only that direction's
    /// skyline, like the tuplet bracket. A CROSS-STAFF beam is not seeded — and its members'
    /// stems are suppressed all the same — because LilyPond leaves cross-staff grobs out of
    /// the skylines entirely (see <see cref="BeamedItemsToSuppress"/> for the references).
    /// A same-staff KNEED beam is not seeded either; its members keep the per-note fixed stem
    /// until the knee's stencil band is measured from LP (same remark).
    /// LILYPOND-REF: scm/define-grobs.scm Beam (vertical-skylines from the stencil,
    /// thickness 0.48); lily/beam.cc — a beamed stem ends at the beam's outer face.
    /// </remarks>
    internal static void AddBeamsToSkyline(
        ImmutableArray<BeamLayout> beams, double staffMiddleUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (beams.IsDefaultOrEmpty)
            return;
        foreach (var b in beams)
        {
            var g = b.Group;
            if (g.IsCrossStaff || g.IsKnee)
                continue;
            // The band is the DRAWN beam: from half a stem thickness outside the first stem
            // it carries (a bracketed rest's invisible one included) to the same outside the
            // last, at the face the drawn line has there. LilyPond's Beam skyline is its
            // stencil, which is exactly that extent.
            // LILYPOND-REF: lily/beam.cc:631 calc_beam_segments — horizontal_[dir] += dir * stem_width / 2.
            // ⚠️ Until 2026-09-07 the band stood at the COLUMN ANCHORS (LeftX/RightX), one
            // attach — 1.2392 for an up-stem beam — LEFT of the drawn beam at both ends, with
            // the face read at the stems. MEASURED by ledger staff.staff.beam-band-left-end:
            // a down stem standing in that window (at its column's left edge, under an
            // up-stem beam's first column) met the beam's band, 1.000000 above where LilyPond
            // lets it meet the staff lines; at the drawn beam the point reads 0.000000, and
            // its two controls (no stem / the beam a column later) are unchanged by the move.
            // The 920-book sweep moves 93 books by 0.01–0.12 in system or page position —
            // the same mechanism in small doses.
            double xLeft = b.DrawnLeftX;
            double xRight = b.DrawnRightX;
            if (xRight <= xLeft)
                continue;

            bool stemUp = g.StemUp;
            // The beam's edge is given in the STAFF's staff-spaces (the quanter works in
            // them), so it arrives at this staff's size; its X is the drawn column and does not.
            double yLeft = size.Span(b.OuterEdgeStaffSpaceAtX(xLeft, stemUp)) + staffMiddleUp;
            double yRight = size.Span(b.OuterEdgeStaffSpaceAtX(xRight, stemUp)) + staffMiddleUp;
            var direction = stemUp ? VerticalDirection.Up : VerticalDirection.Down;
            var sky = stemUp ? upSkyline : downSkyline;
            sky.MergeSlope(xLeft, yLeft, xRight, yRight, thickness: 0);
        }
    }

    /// <summary>
    /// The PURE twin of <see cref="AddBeamsToSkyline"/>, for the page breaker's silhouette:
    /// no beam, and every member's stem at its UNBEAMED length in the beam's direction.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/stem.cc:387-447 Stem::internal_pure_height — a beamed stem's pure
    /// height is its own unbeamed one (pure-calc-stem-end-position, :470-478) united with the
    /// beam's other same-direction stems; the Beam has no pure Y-extent (scm/define-grobs.scm
    /// Beam). The union adds nothing a line's or a bar's maximum can see, so each member
    /// stands for itself. The skips are <see cref="AddBeamsToSkyline"/>'s: a cross-staff beam
    /// (lily/axis-group-interface.cc:383-384 adjacent_pure_heights skips cross-staff grobs)
    /// and a kneed one, whose members keep their per-note stems.
    /// MEASURED (2.26.0, Lab sessions/p852/nb): 3.375 over the middle line where the drawn
    /// beam stood at 3.72 (BreakerPureHeightTests).
    /// </remarks>
    internal static void AddPureBeamStemsToSkyline(
        ImmutableArray<BeamLayout> beams, double staffMiddleUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (beams.IsDefaultOrEmpty)
            return;
        double halfStem = size.Span(EngravingDefaults.StemThickness / 2);
        foreach (var b in beams)
        {
            var g = b.Group;
            if (g.IsCrossStaff || g.IsKnee)
                continue;
            bool stemUp = g.StemUp;
            for (int i = 0; i < g.Members.Length; i++)
            {
                var m = g.Members[i];
                var item = g.ItemOf(i);
                int noteValue = GlyphMetrics.NoteValueOf(item);
                if (noteValue < 2)
                    continue;
                int head = stemUp ? m.HeadPositionMax : m.HeadPositionMin;
                double end = StemCalculator.CalculateStemEndPosition(
                    stemUp, StemCalculator.GetDurationLog(noteValue), head);
                double x = b.MemberStemX(i);
                double headUp = size.Span(head / 2.0) + staffMiddleUp;
                double tipUp = size.Span(end / 2.0) + staffMiddleUp;
                if (stemUp)
                    upSkyline.MergeBox(x - halfStem, x + halfStem, headUp, tipUp);
                else
                    downSkyline.MergeBox(x - halfStem, x + halfStem, tipUp, headUp);
            }
        }
    }

    /// <summary>
    /// Seeds the drawn tuplet bracket lines into the per-staff skylines, so the
    /// inter-staff gap reserves the room they occupy.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm TupletBracket — it carries
    /// <c>vertical-skylines</c> built from its own stencil and, although it lists
    /// <c>outside-staff-interface</c>, it sets NO <c>outside-staff-priority</c>, so
    /// <c>lily/axis-group-interface.cc</c> never pushes it out and it joins the staff's
    /// INSIDE skyline like the clef and the staff symbol do.
    /// <para>
    /// The layouts arrive in this skyline's own frame: <c>TupletBracketLayout.*YUp</c> is
    /// Y-up from the staff top line whenever the engraver is run without a staff offset,
    /// which is how the caller runs it here. Only the bracket LINE is seeded — the edge
    /// hooks point INWARD, towards the notes, and never reach the outward side (LilyPond's
    /// own grob reports extent (4.365 . 5.225) about positions 5.145: 0.08 out, 0.78 in).
    /// </para>
    /// <para>
    /// THE NUMBER IS THE OUTERMOST INK, not the bracket, and it is seeded too.
    /// <c>lily/tuplet-number.cc:342</c> gives the TupletNumber the bracket's own midpoint
    /// as its Y-offset for any tuplet that is not a knee against a beam, and <c>:227-228</c>
    /// aligns its stencil to CENTER on both axes — so the digit STRADDLES the bracket line
    /// and reaches half its own height past it, further out than the bracket's 0.08. The
    /// height comes from the font, per string, exactly as LilyPond's does
    /// (<see cref="Rendering.TextFontMetrics"/>); it was a named residual of -0.547717 on
    /// all four tuplet ledger entries for as long as Lily# had no way to measure text.
    /// </para>
    /// </remarks>
    /// <remarks>
    /// Also called by <c>LayoutEngine.AugmentSkylinesForPaging</c> for the PAGE's skyline.
    /// It works in either frame because it does nothing but translate the layouts it is
    /// given: the caller decides whether <c>*YUp</c> was produced with a staff offset
    /// (system frame) or without one (staff frame), and both are Y-up.
    /// </remarks>
    /// <param name="staffTopUp">
    /// The step from the bracket engraver's frame — the staff's TOP line, since it is run
    /// with no staff offset — to this skyline's. ⚠️ IT APPLIES TO BOTH SEEDS BELOW. The
    /// number reaches further out than the line it straddles, so converting the line alone
    /// moves the line and leaves the BINDING ink where it was: a change that looks like
    /// nothing until a staff below it collides. <c>StaffSkylineFrameTests</c> holds the
    /// number to the same frame as its line for exactly that reason.
    /// </param>
    // ⚠️ THE READS HERE ARE A MEMO KEY: PagingAugmentProgram stores a tuplet-group step's
    // key as exactly the per-bracket fields this method reads (IsStemUp, ShowBracket,
    // StartX/EndX, DrawnStartX/DrawnEndX, DrawnStartYUp/DrawnEndYUp, StartYUp/EndYUp, NumberText, NumberX, NumberYUp).
    // Reading a new layout field here without adding it to that key makes the paging memo stale.
    internal static void AddTupletBracketsToSkyline(
        Rendering.ScoreTextMetrics fonts,
        ImmutableArray<TupletBracketLayout> tupletBrackets, double staffTopUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (tupletBrackets.IsDefaultOrEmpty)
            return;

        double half = size.Span(EngravingDefaults.TupletBracketThickness / 2.0);
        foreach (var b in tupletBrackets)
        {
            double dir = b.IsStemUp ? 1.0 : -1.0;
            // The DRAWN ends, not the logical bounds: a TupletBracket's skyline is built
            // from its STENCIL, and shorten-pair puts that stencil 0.2 further out at each
            // end — TupletBracketLayout.DrawnStartX carries the rule.
            // LILYPOND-REF: scm/define-grobs.scm:4114 grob::unpure-vertical-skylines-from-stencil
            //   — TupletBracket's vertical-skylines come from its stencil, not its bounds.
            bool leftFirst = b.StartX <= b.EndX;
            double xLeft = leftFirst ? b.DrawnStartX : b.DrawnEndX;
            double xRight = leftFirst ? b.DrawnEndX : b.DrawnStartX;
            if (xRight <= xLeft)
                continue;

            var direction = b.IsStemUp ? VerticalDirection.Up : VerticalDirection.Down;
            var sky = b.IsStemUp ? upSkyline : downSkyline;

            // A fully beamed tuplet draws no bracket LINE (bracket-visibility =
            // if-no-beam), but its NUMBER still prints — and a printed grob is staff
            // skyline ink like any other. This used to skip the WHOLE tuplet ("its
            // number rides the beam"), assuming the beam's own seed covers the number;
            // it does not — the number hangs a bracket-padding past the beam's edge
            // (measured six-digit on 2.26.0: centre at beam edge + 1.100, ledger
            // staff.staff.beamed-tuplet-number, which read Lily# identical to its
            // no-tuplet control while LilyPond reads 1.427717 more).
            if (b.ShowBracket)
            {
                // The OUTWARD edge of the line, computed here rather than handed to
                // FromSlope's thickness parameter: that parameter's DOWN arm is
                // unexercised by any production caller and its sign is not pinned by a
                // test, while thickness 0 means "store exactly this edge" in both arms.
                // At the DRAWN ends, whose Y follows the slope out past the bounds.
                double yLeft = size.Span(leftFirst ? b.DrawnStartYUp : b.DrawnEndYUp) + dir * half + staffTopUp;
                double yRight = size.Span(leftFirst ? b.DrawnEndYUp : b.DrawnStartYUp) + dir * half + staffTopUp;
                sky.MergeSlope(xLeft, yLeft, xRight, yRight, thickness: 0);
            }

            // THE NUMBER, which reaches further out than the line it straddles. Centred on
            // the bracket's midpoint on both axes (tuplet-number.cc:342 and :227-228), so
            // half its own ink stands proud on the outward side. Measured from the font,
            // per string, because that is what LilyPond measures — a "3" and a "12" are
            // not the same width and an italic digit is not a nominal box.
            if (!string.IsNullOrEmpty(b.NumberText))
            {
                // ...at THIS staff's size, which is what a font size is: LilyPond's
                // fontSize applies to the number as to every other glyph in the context.
                double fontSize = size.Span(TupletBracketEngraver.NumberEm(fonts));
                var tupletStyle = TupletBracketEngraver.NumberStyle(fonts);
                double halfW = fonts.Advance(
                    b.NumberText, fontSize, Rendering.TextRole.Tuplet, tupletStyle) / 2;
                double halfH = fonts.InkHeight(
                    b.NumberText, fontSize, Rendering.TextRole.Tuplet, tupletStyle) / 2;
                double midYUp = size.Span(b.NumberYUp) + staffTopUp;
                sky.MergeBox(
                    b.NumberX - halfW, b.NumberX + halfW,
                    midYUp - halfH, midYUp + halfH);
            }
        }
    }

    /// <summary>
    /// Seeds the drawn WEDGES into the staff's profile on their own side (DOWN for a wedge
    /// that hangs below, UP for one that stands above its staff) — the hairpin half of
    /// <see cref="AddDynamicsToSkyline"/>, run after it: each wedge's real sloped outline
    /// (<see cref="HairpinEngraver.WedgeSkylines"/>) at the level its engraver gave it, pushed
    /// by the collision pass over everything accumulated before it, then merged — so the
    /// staff below is spaced off the arm where the arm actually is.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/axis-group-interface.cc:952-972 add_grobs_of_one_priority — the
    ///   DynamicLineSpanner (priority 250) is placed against the inside skyline and its
    ///   skyline merged into the group's; :648-676 avoid_outside_staff_collisions — the
    ///   push, at outside-staff padding.
    /// LILYPOND-REF: scm/define-grobs.scm Hairpin vertical-skylines =
    ///   grob::unpure-vertical-skylines-from-stencil — the profile is the drawn wedge.
    /// A wedge's level arrives Y-up from the top of the trivial system it was laid out on,
    /// whose top IS the staff's top line; this skyline's origin is the staff middle, half a
    /// staff below — the one conversion <c>HairpinEngraver</c> itself makes the other way.
    /// ⚠️ Full size only, as the dynamics' pointwise arm is: an ossia's mixed scale has no
    ///   measured regime, and it reserved no wedge before this either.
    /// </remarks>
    internal static void AddHairpinsToSkyline(
        ImmutableArray<HairpinLayout> hairpins, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (hairpins.IsDefaultOrEmpty || size.Span(1.0) != 1.0)
            return;
        foreach (var hp in hairpins)
        {
            var my = HairpinEngraver.WedgeSkylines(
                hp.StartX, hp.EndX, hp.StartOpening, hp.EndOpening,
                hp.YUp + EngravingDefaults.StaffMiddle, hp.CircleX);
            if (hp.IsAbove)
            {
                // The same pass on the other side: the staff ABOVE is spaced off the wedge.
                double up = DynamicEngraver.AboveCollisionMove(upSkyline, my.Down, OutsideStaffPadding);
                if (up != 0)
                    my.Up.Raise(up);
                upSkyline.Merge(my.Up);
                continue;
            }
            double move = DynamicEngraver.BelowCollisionMove(downSkyline, my.Up, OutsideStaffPadding);
            if (move != 0)
            {
                my.Up.Raise(move);
                my.Down.Raise(move);
            }
            downSkyline.Merge(my.Down);
        }
    }

    /// <summary>
    /// The dynamics re-seated on their hairpins' line (<see cref="DynamicAlignEngraver.AlignLines"/>),
    /// each label's own outline where the line put it, merged on its side — the reservation of the
    /// DynamicLineSpanner's texts, beside <see cref="AddHairpinsToSkyline"/>'s of its wedges.
    /// </summary>
    /// <remarks>
    /// The labels were reserved before where each stood alone (<see cref="PlaceDynamicsOn"/>); a
    /// label the line moved away from the staff was drawn past that room (evaluation 5, piano
    /// r-07). Merging adds room and never takes any, so a label the line left where it was costs
    /// nothing. Full size only, as the wedges' and the pointwise labels' arms are.
    /// LILYPOND-REF: lily/dynamic-align-engraver.cc:194-235 stop_translation_timestep — the
    ///   linked texts and wedges are one DynamicLineSpanner, whose skyline the group merges.
    /// </remarks>
    internal static void AddLineDynamicsToSkyline(
        Rendering.ScoreTextMetrics fonts, ImmutableArray<DynamicLayout> dynamics, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (dynamics.IsDefaultOrEmpty || size.Span(1.0) != 1.0)
            return;
        foreach (var d in dynamics)
        {
            var my = DynamicEngraver.LabelSkylines(fonts, d.Text, d.IsExpressiveText, d.X, d.YUp,
                d.IsSubito, d.IsEditorial);
            if (d.IsAbove)
                upSkyline.Merge(my.Up);
            else
                downSkyline.Merge(my.Down);
        }
    }

    /// <summary>
    /// Seeds the drawn slur bows into the per-staff skylines so the inter-staff gap
    /// reserves the room they occupy — the analogue of <see cref="AddTupletBracketsToSkyline"/>
    /// for slurs.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm Slur carries <c>vertical-skylines</c> from its
    /// stencil and sets NO <c>outside-staff-priority</c>, so lily/axis-group-interface.cc
    /// keeps it inside the staff's own axis group like the clef and the tuplet bracket.
    /// <para>
    /// The bow's control points are the CENTRELINE of a bezier sandwich (see
    /// <c>SharedRenderer.DrawBow</c> / lily/lookup.cc Lookup::slur): the drawn ink stands
    /// half the middle thickness plus half the round-cap stroke proud of it on the OUTWARD
    /// side. So the cubic is flattened into segments — as LilyPond flattens its own bezier
    /// for the skyline (lily/stencil-integral.cc add_draw_bezier_segments) — and each
    /// sample is pushed out by that half-extent before it is stored. The <c>*YUp</c> here
    /// is measured from the staff's top line (the caller runs the slur scorer with no staff
    /// offset), exactly this skyline's origin, the same frame the tuplet bracket arrives in.
    /// </para>
    /// </remarks>
    internal static void AddSlursToSkyline(
        ImmutableArray<SlurLayout> slurs, double staffTopUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (slurs.IsDefaultOrEmpty)
            return;
        foreach (var s in slurs)
        {
            // A slur over a note @cross moved is cross-staff: laid once the staff distance is
            // known, and out of the spacing that decides it (SlurLayout.CrossesStaves).
            if (s.CrossesStaves)
                continue;
            SeedBowInk(s.StartX, s.StartYUp, s.Control1, s.Control2, s.EndX, s.EndYUp,
                staffTopUp, size, upSkyline, downSkyline);
        }
    }

    /// <summary>
    /// Seeds the drawn tie bows into the per-staff skylines. A Tie is the same kind of grob
    /// as the Slur — <c>vertical-skylines</c> from its stencil, no <c>outside-staff-priority</c>
    /// (scm/define-grobs.scm Tie), same bezier-sandwich ink (<c>thickness 1.2</c> /
    /// <c>line-thickness 0.8</c>) — so it reserves its bow exactly as the slur does. See
    /// <see cref="SeedBowInk"/>. audit/lp-geometry staff.staff.tie-{under,over}-notes.
    /// </summary>
    internal static void AddTiesToSkyline(
        ImmutableArray<TieLayout> ties, double staffTopUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (ties.IsDefaultOrEmpty)
            return;
        foreach (var t in ties)
        {
            // A tie between notes @cross moved is read about the other staff; this frame
            // cannot say where it stands, and its heads already hold their room there.
            if (t.Tie.StartNote.CrossStaffIndex >= 0)
                continue;
            SeedBowInk(t.StartX, t.StartYUp, t.Control1, t.Control2, t.EndX, t.EndYUp,
                staffTopUp, size, upSkyline, downSkyline);
        }
    }

    /// <summary>
    /// Seeds one bow (slur or tie) into the per-staff skylines so the inter-staff gap
    /// reserves the ink it occupies — the analogue of <see cref="AddTupletBracketsToSkyline"/>
    /// for the curved spanners. Shared by <see cref="AddSlursToSkyline"/> and
    /// <see cref="AddTiesToSkyline"/> so the drawn bow and its reservation come from ONE model.
    /// </summary>
    /// <remarks>
    /// The control points are the CENTRELINE of a bezier sandwich (lily/lookup.cc:395-415
    /// Lookup::slur, used for the tie too): the two INTERIOR control points are pushed out by
    /// half the mid thickness, normal to the chord, to form the outer edge, and the whole
    /// outline is stroked with a round pen of the line thickness. The bow ENDS (control_[0]/[3])
    /// do NOT move, so the ink stands only half the pen proud at the ends and bulges to
    /// +0.375·curvethick at the peak — a taper, not a flat half-extent. The cubic is flattened
    /// into segments as LilyPond flattens its own bezier for the skyline
    /// (lily/stencil-integral.cc add_draw_bezier_segments). The <c>*YUp</c> is measured from
    /// the staff's top line (the caller runs the scorer with no staff offset), exactly this
    /// skyline's origin. LILYPOND-REF: lily/lookup.cc:403-407 (back.control_[1,2] +=
    /// 0.5·curvethick·perp) and :484-515 bezier_sandwich (stroked with line_thick).
    /// <para>
    /// The bow direction is read from the geometry — the control points sit above the chord
    /// for an up bow, below for a down one — so a Slur (which knows its CurveUp) and a Tie
    /// (which does not carry one) are handled identically. Slur and tie share the mid/line
    /// thickness (both 1.2 / 0.8 × line-thickness), so a single half-extent serves both.
    /// </para>
    /// </remarks>
    // ⚠️ internal for PagingAugmentProgram's bow-group step, whose key is exactly these
    // eight numbers (see that class's remark) — a new input here must join that key.
    internal static void SeedBowInk(
        double p0x, double p0y, (double X, double Y) c1, (double X, double Y) c2,
        double p3x, double p3y, double staffTopUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        // ⚠️ ONE CONVERSION AT THE DOOR: the bow scorer's frame is the staff's TOP line and
        // this skyline's is the staff's REFERENCE POINT. Applied to all four points here so
        // that every y below — including the direction test, which compares the controls
        // against the ends — is in one frame from this line on.
        // ...and the SIZE at the same door, for the same reason: the scorer works in the
        // staff's own staff-spaces, so its four Y values are this staff's before they are
        // the system's. X is the drawn column and stays.
        p0y = size.Span(p0y) + staffTopUp;
        p3y = size.Span(p3y) + staffTopUp;
        c1.Y = size.Span(c1.Y) + staffTopUp;
        c2.Y = size.Span(c2.Y) + staffTopUp;

        // The bow's own ink, which is font-sized like any other: a small staff's slur is
        // drawn with a thinner pen.
        double halfCurve = size.Span(0.5 * EngravingDefaults.SlurMidThickness);
        double halfPen = size.Span(0.5 * EngravingDefaults.BowEndRounding);

        // Up bow if the controls sit above the chord midline (Y-up), else down.
        bool curveUp = (c1.Y + c2.Y) >= (p0y + p3y);
        var sky = curveUp ? upSkyline : downSkyline;
        var direction = curveUp ? VerticalDirection.Up : VerticalDirection.Down;
        MergeBowOuterEdge(sky, direction, p0x, p0y, c1, c2, p3x, p3y, halfCurve, halfPen);
    }

    /// <summary>
    /// The sampling core of <see cref="SeedBowInk"/>: one bow's OUTER edge (centreline
    /// controls pushed out by <paramref name="halfCurve"/>, plus the
    /// <paramref name="halfPen"/> stroke), flattened into slope segments and merged into
    /// <paramref name="sky"/>. The four points arrive ALREADY in the target skyline's own
    /// Y-up frame — the callers each own their one conversion at their door (SeedBowInk's
    /// staff-top/size door; ArticulationEngraver's staff-middle door for the tie a script
    /// must clear). Split out so the drawn bow's reservation and the script's tie support
    /// read ONE outline model, not two spellings of the sandwich.
    /// </summary>
    internal static void MergeBowOuterEdge(
        VerticalSkyline sky, VerticalDirection direction,
        double p0x, double p0y, (double X, double Y) c1, (double X, double Y) c2,
        double p3x, double p3y, double halfCurve, double halfPen)
    {
        double dir = direction == VerticalDirection.Up ? 1.0 : -1.0;

        // The sandwich's two beziers, LilyPond's spelling: the interior controls moved by
        // ±perp, perp = halfCurve × the chord's unit normal — BOTH its components (the X one
        // moves a sloped bow's controls sideways too).
        // LILYPOND-REF: lily/lookup.cc Lookup::slur — perp = 0.5 * curvethick * (-dir_y, dir_x).
        double cdx = p3x - p0x, cdy = p3y - p0y;
        double clen = System.Math.Sqrt(cdx * cdx + cdy * cdy);
        double ux = clen > 1e-9 ? cdx / clen : 1.0, uy = clen > 1e-9 ? cdy / clen : 0.0;
        double perpX = -uy * halfCurve, perpY = ux * halfCurve;
        MergeStrokedBezier(sky, dir, p0x, p0y, c1.X + perpX, c1.Y + perpY,
            c2.X + perpX, c2.Y + perpY, p3x, p3y, halfPen);
        MergeStrokedBezier(sky, dir, p0x, p0y, c1.X - perpX, c1.Y - perpY,
            c2.X - perpX, c2.Y - perpY, p3x, p3y, halfPen);
    }

    /// <summary>
    /// One bezier of a stroked path as LilyPond puts it in a skyline: flattened into one
    /// segment per <see cref="BezierQuantizationUnit"/> of its control polygon's length, each
    /// segment's ends pushed OUT ALONG X by the pen's radius and the whole raised (toward
    /// <paramref name="dir"/>) by it. Until session 953 the bow was 16 fixed samples raised by
    /// the radius alone: on a sloped stretch the widened segment stands higher at a joint than
    /// the next one starts, which is the 0.025 a text over a slur's end stood low by (ledger
    /// slur.beamed.reserved-text).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/stencil-integral.cc:316-352 add_draw_bezier_segments — quantization =
    ///   len / QUANTIZATION_UNIT (0.2), points at t = i / quantization, last to control_[3].
    /// LILYPOND-REF: lily/include/lazy-skyline-pair.hh:66-94 add_segment —
    ///   radius = thickness / 2; p1 -= widen, p2 += widen (along X, the ends ordered by X), each
    ///   side's copy shifted by ± radius.
    /// </remarks>
    private static void MergeStrokedBezier(VerticalSkyline sky, double dir,
        double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3,
        double radius)
    {
        double len = System.Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0))
            + System.Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1))
            + System.Math.Sqrt((x3 - x2) * (x3 - x2) + (y3 - y2) * (y3 - y2));
        int quantization = (int)System.Math.Max(0.0, len / BezierQuantizationUnit);
        double lastX = x0, lastY = y0;
        for (int i = 1; i < quantization; i++)
        {
            double t = (double)i / quantization, mt = 1 - t;
            double b0 = mt * mt * mt, b1 = 3 * mt * mt * t, b2 = 3 * mt * t * t, b3 = t * t * t;
            double x = b0 * x0 + b1 * x1 + b2 * x2 + b3 * x3;
            double y = b0 * y0 + b1 * y1 + b2 * y2 + b3 * y3;
            MergeStrokedSegment(sky, dir, lastX, lastY, x, y, radius);
            lastX = x;
            lastY = y;
        }
        MergeStrokedSegment(sky, dir, lastX, lastY, x3, y3, radius);
    }

    private static void MergeStrokedSegment(VerticalSkyline sky, double dir,
        double ax, double ay, double bx, double by, double radius)
    {
        if (ax > bx)
            (ax, ay, bx, by) = (bx, by, ax, ay);
        double xl = ax - radius, xr = bx + radius;
        if (xr > xl)
            sky.MergeSlope(xl, ay + dir * radius, xr, by + dir * radius, thickness: 0);
    }

    /// <summary>The skyline's bezier flattening step, in staff spaces.</summary>
    /// <remarks>LILYPOND-REF: lily/stencil-integral.cc QUANTIZATION_UNIT = 0.2.</remarks>
    private const double BezierQuantizationUnit = 0.2;

    /// <summary>
    /// Seeds each fingering's drawn digit run as a box in the staff's own inside profile:
    /// the run's advance width about its centre, its ink from the baseline the engraver
    /// placed.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:1540-1568 Fingering — ly:script-interface::calc-positioning-done at :1553;
    ///   no outside-staff-priority anywhere in the block, which is what puts it here rather
    ///   than among the movers.
    /// LILYPOND-REF: lily/grob.cc:81-85 simple_vertical_skylines_from_extents — a grob with
    ///   no vertical-skylines declaration contributes its EXTENT box, and Fingering declares
    ///   none, so a box is the right shape and not an approximation of an outline.
    /// <para>
    /// The metric home is <see cref="FingeringEngraver.DigitRun"/> — the same run the pen
    /// draws and the script column stacks by, so the reserved band cannot drift from the
    /// printed one.
    /// </para>
    /// <para>
    /// ⚠️ THE POSITION SCALES WITH THE STAFF AND THE GLYPH DOES NOT, and that asymmetry is
    /// the PEN's, copied here rather than corrected: <c>SharedRenderer.DrawFingerings</c>
    /// draws the run at <c>FingeringGlyphRun.Em</c> flat while it reflects the baseline
    /// through the ossia shrink, and its own remark records that (the figured bass is the
    /// same). Scaling the ink here — which is what every neighbouring seed does, because
    /// every other grob's pen scales — would reserve 0.7 of the ink an ossia staff really
    /// prints. LilyPond has no such split (font-size is context-relative there, so the
    /// digits shrink with the staff); reserving what Lily# DRAWS keeps the two halves of
    /// one grob together, and the divergence stays one thing rather than two.
    /// </para>
    /// </remarks>
    private void AddFingeringsToSkyline(
        ImmutableArray<FingeringLayout> fingerings,
        double staffMiddleUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (fingerings.IsDefaultOrEmpty)
            return;
        foreach (var f in fingerings)
        {
            var (_, ink, width) = FingeringEngraver.DigitRun(_fonts, f.Number, f.FontSizeStep);
            double baseline = size.Span(f.YUp) + staffMiddleUp;
            double bottom = baseline + ink.Bottom;
            double top = baseline + ink.Top;
            double x0 = f.X - width / 2.0;
            var box = VerticalSkyline.FromBox(x0, x0 + width, bottom, top, VerticalDirection.Up);
            upSkyline.Merge(box);
            downSkyline.MergeBox(x0, x0 + width, bottom, top);
        }
    }

    /// <summary>
    /// Seeds staff-local Script articulation ink into the per-staff skylines so the
    /// inter-staff gap reserves room for them. The layouts carry Y relative to the
    /// staff top line (= this skyline's Y origin); the ink transform matches
    /// LayoutEngine.AugmentSkylinesWithScripts (BBox Top is up-positive).
    /// </summary>
    private void AddArticulationLayoutsToSkyline(
        ImmutableArray<ArticulationLayout> articulationLayouts,
        double staffMiddleUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline,
        bool moversInstead = false)
    {
        if (articulationLayouts.IsDefaultOrEmpty)
            return;
        foreach (var a in articulationLayouts)
        {
            if (moversInstead != (a.OutsideStaffPriority is not null))
                continue;
            // The diagram under a chord name goes in LAST, over everything else in the
            // profile (PlaceDiagramsUnderNames) — 2026-09-28.
            if (ArticulationEngraver.IsDiagramUnderName(a))
                continue;
            // ⚠️ A SCRIPT THAT DECLARES A PRIORITY IS A MOVER, NOT INSIDE-STAFF INK. The
            // fermata family declares 75 (scm/script.scm), so LilyPond leaves it OUT of
            // inside_staff_skylines and places it against them — a profile holding it would
            // make the mover clear ITSELF. Everything else declares none and belongs here.
            // LILYPOND-REF: lily/axis-group-interface.cc:914-935 inside_staff_skylines takes
            //   the elements whose priority is unset; :952-972 places the others.
            // ⚠️ MEASURED, 2026-08-05: feeding a profile that held them to the outside-staff
            // seed moved seven LP-EXACT ledger points (script.quiet / high-head /
            // stem-support / below / accidental / lower-staff, trill.fermata-priority) and
            // twelve snapshots — a mover avoiding its own ink, in person.
            // ⚠️ The ROOM still reserves them, at their engraver position, through
            // <see cref="PlaceDynamicsOn"/>'s movers pass — Lily# places them later than the
            // room runs, which is the standing approximation this split makes visible.
            // ArticulationLayout.YUp is Y-up (staff-spaces above the staff middle);
            // translate it to this skyline's Y-up frame (its origin is the staff top).
            // Both the offset and the glyph belong to this staff; a.X is the column.
            double y = size.Span(a.YUp) + staffMiddleUp;
            // THE Script grob's profile, from its one house: the glyph's real outline padded
            // by its own skyline-horizontal-padding. The same object the movers of this very
            // grob are placed with, because LilyPond has ONE vertical-skylines per grob and
            // hands it to every consumer.
            // LILYPOND-REF: scm/define-grobs.scm:3006 grob::always-vertical-skylines-from-stencil
            //   — the Script's own declaration; lily/axis-group-interface.cc:914-935
            //   inside_staff_skylines merges exactly that property, and the outside-staff
            //   movers then clear it.
            ArticulationEngraver.MergeScriptProfile(
                a.IsAbove ? upSkyline : downSkyline, a, y, size.Magnification);
        }
    }

    /// <summary>
    /// Seeds both skylines with the staff symbol's own vertical extent (its outer lines'
    /// centres at <paramref name="lines"/> about the middle — MultiStaffLayouter.LineExtentOf,
    /// the band's ±half on five lines). LilyPond's per-staff spacing
    /// skyline includes the StaffSymbol, so a neighbour's high/low notes must
    /// clear these lines, not merely the notes at the same X.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-940.
    /// <para>
    /// ⚠️ THE HEIGHT IS THIS STAFF'S, NOT THE SCORE'S. It was the score's until 2026-08-29,
    /// which put a six-string tab staff's own bottom line 1.750000 inside its profile — and a
    /// lyrics row under a tab read exactly that floor, so a system whose frets all sat inside
    /// the strings had nothing else to clear and its syllables were engraved ON the strings
    /// (user report, <c>scratch/ベースタブLy/Untitled-6.lys</c>; minimal book
    /// <c>test/tab-lyrics-inside-strings.lys</c>). A system with a fret hanging below the
    /// staff hid it, which is why the same book was right on its other systems.
    /// </para>
    /// </remarks>
    private void SeedStaffSymbol(
        ImmutableArray<MeasureLayout> measureLayouts, double staffMiddleUp, StaffSize size,
        (double Bottom, double Top) lines, VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (measureLayouts.IsDefaultOrEmpty)
            return;
        double xLeft = double.PositiveInfinity, xRight = double.NegativeInfinity;
        foreach (var ml in measureLayouts)
        {
            xLeft = Math.Min(xLeft, ml.X);
            xRight = Math.Max(xRight, ml.X + ml.Width);
        }
        if (xRight <= xLeft)
            return;

        // Half the staff PLUS half a line's thickness: a staff line is ink, and a
        // skyline carries a grob's ink, not the path its centre follows. Measured on the
        // grob itself — probes/glyph-skyline.ly asks StaffSymbol for its extent and its
        // vertical-skylines and gets (-2.05 . 2.05) for both, where the outermost line
        // CENTRES are at 2.0. Written as the derivation rather than as 2.05 so that a
        // staff of a different size or line weight still gets its own ink.
        // ⚠️ AT THIS STAFF'S SIZE, and the two terms carry it differently: the height
        // already holds an ossia's magnification (MultiStaffLayouter.StaffHeightOf) while the
        // line's own weight still has to be scaled, exactly as magnifyStaff makes it (it sets
        // staff-space and fontSize together). Written as one Span over both, an ossia's
        // magnification landed on its height twice.
        double halfLine = size.Span(EngravingDefaults.StaffLineThickness / 2.0);

        // The top line sits above the origin, the bottom line below.
        double staffTop = lines.Top + halfLine + staffMiddleUp;         // Y-up of the top line's ink
        double staffBottom = lines.Bottom - halfLine + staffMiddleUp;   // Y-up of the bottom line's ink

        // UP skyline takes the top line; DOWN skyline takes the bottom line.
        upSkyline.MergeBox(xLeft, xRight, staffBottom, staffTop);
        downSkyline.MergeBox(xLeft, xRight, staffBottom, staffTop);
    }

    /// <summary>
    /// Adds each dynamic's extent to the inter-staff skyline so staff-to-staff spacing
    /// reserves room for it (mirrors <see cref="DynamicEngraver"/>'s Y): a below dynamic
    /// widens the gap to the staff BELOW (DOWN skyline), a forced-above one (@f.up) widens
    /// the gap to the staff ABOVE (UP skyline).
    /// </summary>
    private void AddDynamicsToSkyline(
        Staff staff, ImmutableArray<DynamicItem> dynamics,
        ImmutableArray<MeasureLayout> measureLayouts,
        double staffMiddleUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline,
        ImmutableArray<BeamLayout> beams = default,
        IReadOnlyDictionary<RestShiftKey, double>? restShifts = null)
    {
        if (dynamics.IsDefaultOrEmpty)
            return;

        var voices = staff.Voices;
        var primaryMeasures = staff.PrimaryVoice.Measures;
        var beamMembers = DynamicEngraver.BuildBeamMembers(beams);

        // Same-column dynamics stack AWAY from the staff (see DynamicEngraver); track
        // depth per side so the reservation reflects the outermost stacked glyph.
        var stackAt = new Dictionary<(int, int, bool), int>();
        foreach (var dyn in InTurnOrder())
        {
            int layoutIdx = -1;
            for (int i = 0; i < measureLayouts.Length; i++)
            {
                if (measureLayouts[i].MeasureIndex == dyn.MeasureIndex)
                {
                    layoutIdx = i;
                    break;
                }
            }
            if (layoutIdx < 0)
                continue;
            var measureLayout = measureLayouts[layoutIdx];
            // A dynamic on a GRACE note is not seeded here: its X is the grace run's, which this
            // per-staff pass is not handed (DynamicEngraver.Calculate places it in the
            // annotation pass). LILYSHARP-OWN, named: the inter-staff profile misses that label.
            if (DynamicEngraver.AnchorItem(voices, dyn.VoiceIndex, dyn.MeasureIndex, dyn.ItemIndex)
                is { GraceTime: true })
                continue;

            var key = (dyn.MeasureIndex, dyn.ItemIndex, dyn.IsAbove);
            int depth = stackAt.GetValueOrDefault(key, 0);
            stackAt[key] = depth + 1;

            // The column X and the label's anchor — the SAME two X's the engraver
            // computes (DynamicEngraver.Calculate), so seed and draw agree.
            double xColumn = measureLayout.X + LayoutUtilities.GetItemXOffset(
                primaryMeasures, dyn.MeasureIndex, dyn.ItemIndex, measureLayout);
            double xLabel = xColumn + (dyn.IsExpressiveText
                ? DynamicEngraver.LabelHalfWidth(_fonts, dyn.Text ?? string.Empty, expressive: true)
                : DynamicEngraver.DynamicAnchorCentreOffset(
                    voices, dyn.VoiceIndex, dyn.MeasureIndex, dyn.ItemIndex));

            int mi = dyn.MeasureIndex, ii = dyn.ItemIndex;
            int dynStaff = dyn.StaffIndex;
            double baselineUp = DynamicEngraver.PointwiseBaselineY(_fonts, dyn.IsAbove, voices,
                dyn.VoiceIndex, mi, ii, xColumn, xLabel, dyn.Text, dyn.IsExpressiveText,
                vi => beamMembers.TryGetValue((dynStaff, vi, mi, ii), out var b) ? b : null,
                MultiStaffLayouter.NotationStaffLinesOf(staff), restShifts);

            // This label's own ink, from the font. LilyPond's DynamicText extent IS the
            // drawn glyph's ink, so it differs per dynamic — see DynamicEngraver.InkOf.
            var (ascent, descent) = DynamicEngraver.InkOf(_fonts, dyn.Text, dyn.IsExpressiveText);

            if (dyn.IsAbove)
            {
                // Upward reach (text ascends from the above baseline); reserve room
                // toward the staff above; stacking pushes it further UP (+).
                // At full size the label's own outline, pushed off the accumulated UP
                // profile by the collision pass — the below arm's mirror. A dynamic above
                // its staff is the ordinary case on a staff with lyrics under it, where the
                // old 1.3 × 0.5 box (kept for an ossia's mixed scale, as below) let the
                // letters' real width and the pass's push go unreserved.
                // A WORD the same (`@text("…").up`), since 2026-11-13: it kept the old box — a
                // level's width at its middle, at the quiet height — so a chords row over the
                // staff was set where the words were then drawn, and "Vamp (repeat till
                // ready)" was printed through the row's names (grammar evaluation 3).
                // LILYPOND-REF: lily/axis-group-interface.cc:952-972 add_grobs_of_one_priority —
                //   a placed TextScript's skyline joins the group's, which the ChordNames line
                //   is then spaced off.
                if (size.Span(1.0) == 1.0)
                {
                    var mine = DynamicEngraver.LabelSkylines(_fonts, dyn.Text, dyn.IsExpressiveText, xLabel,
                        baselineUp + staffMiddleUp, dyn.IsSubito, dyn.IsEditorial);
                    double up = DynamicEngraver.AboveCollisionMove(
                        upSkyline, mine.Down, OutsideStaffPadding);
                    if (up != 0)
                        mine.Up.Raise(up);
                    upSkyline.Merge(mine.Up);
                    continue;
                }
                double topUp = size.Span(baselineUp + depth * DynamicEngraver.StackStep
                    + ascent) + staffMiddleUp;
                double dynamicWidth = size.Span(1.3);
                var box = VerticalSkyline.FromBox(
                    xLabel - dynamicWidth / 2, xLabel + dynamicWidth / 2,
                    topUp - size.Span(0.5), topUp, VerticalDirection.Up);
                upSkyline.Merge(box);
            }
            else
            {
                // The outside-staff collision pass over the ACCUMULATED down profile
                // (staff symbol, clef, notes, real stems, scripts, brackets, bows,
                // beams — everything merged before this call): the quiet side-position
                // Y only cleared the dynamic's OWN column; the pass clears everything
                // else, pointwise, at outside-staff padding — the beam face reaches the
                // dynamic HERE (DSB), while a thin stem tucks beside the f's outline.
                // LILYPOND-REF: lily/axis-group-interface.cc:648-676 avoid_outside_staff_collisions
                //   (padding 0.46).
                // ⚠️ Pointwise runs at FULL size only: an ossia staff's mixed scale has
                // no measured regime yet, so it keeps the former box reservation.
                if (size.Span(1.0) == 1.0)
                {
                    var my = DynamicEngraver.LabelSkylines(_fonts, 
                        dyn.Text, dyn.IsExpressiveText, xLabel, baselineUp + staffMiddleUp, dyn.IsSubito, dyn.IsEditorial);
                    double move = DynamicEngraver.BelowCollisionMove(
                        downSkyline, my.Up, OutsideStaffPadding);
                    if (move != 0)
                    {
                        my.Up.Raise(move);
                        my.Down.Raise(move);
                    }
                    // The label's own outline joins the down profile, so the staff
                    // below is spaced off the glyph's real ink — and a LATER dynamic's
                    // collision pass sees this one (the priority-order accumulation).
                    downSkyline.Merge(my.Down);
                }
                else
                {
                    baselineUp -= depth * DynamicEngraver.StackStep;
                    double bottomUp = size.Span(baselineUp - descent) + staffMiddleUp;
                    double dynamicWidth = size.Span(1.3);
                    var box = VerticalSkyline.FromBox(
                        xLabel - dynamicWidth / 2, xLabel + dynamicWidth / 2,
                        bottomUp, bottomUp + size.Span(0.5), VerticalDirection.Down);
                    downSkyline.Merge(box);
                }
            }
        }

        // The order the drawing's outside-staff pass places them in (OutsideStaffStacker's
        // 250 turn): above ones as they come, then the below dynamics by their LEFT edge,
        // then the below free texts (TextScript's 450) by theirs.
        // LILYPOND-REF: lily/axis-group-interface.cc:880-907 skyline_spacing — Skyline_key
        //   (priority, left_extent), std::stable_sort.
        IEnumerable<DynamicItem> InTurnOrder()
        {
            List<(int Stage, double Left, int Seq, DynamicItem D)>? below = null;
            foreach (var d in dynamics)
            {
                if (d.IsAbove)
                {
                    yield return d;
                    continue;
                }
                double left = double.PositiveInfinity;
                foreach (var ml in measureLayouts)
                {
                    if (ml.MeasureIndex != d.MeasureIndex)
                        continue;
                    double xColumn = ml.X + LayoutUtilities.GetItemXOffset(
                        primaryMeasures, d.MeasureIndex, d.ItemIndex, ml);
                    double half = DynamicEngraver.LabelHalfWidth(_fonts, d.Text ?? string.Empty, d.IsExpressiveText);
                    double xLabel = xColumn + (d.IsExpressiveText
                        ? half
                        : DynamicEngraver.DynamicAnchorCentreOffset(
                            voices, d.VoiceIndex, d.MeasureIndex, d.ItemIndex));
                    left = xLabel - half - (d.IsSubito && !d.IsExpressiveText ? DynamicEngraver.SubitoWidth(_fonts) : 0)
                        - (d.IsEditorial && !d.IsExpressiveText ? DynamicEngraver.EditorialReach(_fonts, d.Text ?? string.Empty, left: true) : 0);
                    break;
                }
                below ??= new();
                below.Add((d.IsExpressiveText ? 1 : 0, left, below.Count, d));
            }
            if (below is null)
                yield break;
            below.Sort(static (a, b) => a.Stage != b.Stage ? a.Stage.CompareTo(b.Stage)
                : a.Left != b.Left ? a.Left.CompareTo(b.Left) : a.Seq.CompareTo(b.Seq));
            foreach (var b in below)
                yield return b.D;
        }
    }

    // LILYPOND-REF: scm/define-grobs.scm outside-staff-padding default = 0.46
    //   (lily/axis-group-interface.cc:45 default_outside_staff_padding_).
    private const double OutsideStaffPadding = 0.46;

    /// <summary>The same 0.46, readable by the pedal solver (PedalEngraver) so the
    /// collision step it runs at skyline-build time is spelled from the one home.</summary>
    internal const double OutsideStaffPaddingValue = OutsideStaffPadding;

    /// <summary>
    /// Adds a music item's bounding boxes to the skylines.
    /// Dispatches to appropriate handler based on item type.
    /// </summary>
    private void AddMusicItemToSkylines(
        MusicItem item,
        double x,
        double staffMiddleUp,
        StaffSize size,
        VerticalSkyline upSkyline,
        VerticalSkyline downSkyline,
        bool? forcedStemUp = null,
        bool reserveStem = true,
        double restShiftUp = 0.0,
        int? restDotRel = null,
        ClefType clef = ClefType.Treble,
        int staffLines = 5)
    {
        switch (item)
        {
            // A mid-measure key change is inside-staff ink like a Clef or an Accidental —
            // no outside-staff-priority — so the outside-staff movers must see it in the
            // profile they clear: the section label of the report (2026-08-13,
            // scratch/ベースタブLy/Untitled-3.lys) printed straight ON the new signature's
            // sharps because they were in no skyline. LilyPond lifts the mark over them
            // (the twin's B mark rides 0.93 higher than its A). Geometry is the DRAWER'S
            // OWN walk (SharedRenderer.KeyChangeGeometry — one home, not a second
            // spelling); its StaffPosition is LilyPond's alteration-positions value —
            // half-steps from the MIDDLE line, up-positive, the same frame
            // NoteItem.StaffPosition speaks (treble a-major: f♯=4, c♯=1, g♯=5) — so the
            // glyph line is staffMiddle + position/2, exactly as a note accidental's.
            // ⚠️ A first cut read the drawer's y-expression instead of
            // KeySigStaffPosition's output and invented an "(8 − position)" flip; it was
            // right ONLY at position 4, seeded the c♯ 3 ss high, and the section label
            // cleared thin air 1.2 ss above the real sharps (the follow-up report).
            // The positions read the clef the change CARRIES (KeySignatureChangeItem.Clef), not
            // the line's, so a clef change earlier in the line moves them exactly as it moves
            // the draw.
            // LILYPOND-REF: scm/output-lib.scm:1056 key-signature-interface::alteration-positions
            //   — staff positions about the middle line.
            // LILYPOND-REF: lily/axis-group-interface.cc:914-935 skyline_spacing —
            //   KeySignature/KeyCancellation carry no outside-staff-priority.
            case KeySignatureChangeItem keyChange when clef != ClefType.Tab:
                foreach (var (kind, dx, pos) in
                    Rendering.SharedRenderer.KeyChangeGeometry(keyChange).Glyphs)
                {
                    double originX = x + size.Span(dx);
                    double glyphY = staffMiddleUp + size.Span(pos * 0.5);
                    MergeAccidentalInk(kind,
                        originX + size.Ink(GlyphMetrics.GetAccidentalSkylineBBox(kind)).Left,
                        glyphY, size, upSkyline, downSkyline);
                }
                break;
            case NoteItem note:
                AddNoteToSkylines(note, x, staffMiddleUp, size,
                    upSkyline, downSkyline, forcedStemUp, reserveStem, staffLines);
                // A STEMLESS note's tremolo strokes (see MergeStemlessTremolo).
                if (note.HasTremolo && reserveStem && note.BeamId is null && !note.GraceTime)
                    MergeStemlessTremolo(
                        LayoutUtilities.GetNoteValueFromFraction(note.BaseDuration),
                        note.TremoloBeams, x, note.StaffPosition,
                        note.ForcedStemUp ?? forcedStemUp ?? note.StemUp,
                        staffMiddleUp, size, upSkyline, downSkyline);
                // The augmentation dots the renderer draws, as their EXTENT boxes: a Dots
                // grob declares no vertical-skylines, so it enters LilyPond's inside-staff
                // profile through the default — a box from its extents — and the
                // outside-staff pass then clears it pointwise (a wide fermata over a
                // dotted note binds on the DOT, its short sibling on the head; LP prints
                // three levels where an unseeded dot gave two).
                // LILYPOND-REF: scm/define-grobs.scm:1272-1288 Dots — dots::calc-dot-stencil,
                //   dot-count, staff-position; NO vertical-skylines entry among them, so the
                //   extents default applies.
                // LILYPOND-REF: lily/grob.cc:81-85 simple_vertical_skylines_from_extents_proc
                //   — the vertical-skylines default for a grob that declares none (the same
                //   sentence the notehead seed above cites).
                // LILYPOND-REF: lily/axis-group-interface.cc:914-935 skyline_spacing —
                //   Dots is an inside-staff grob, so it is in what the movers clear.
                // ⚠️ A GRACE'S DOTS ARE NOT SEEDED YET. Their X is the dot column's grace
                // answer (DotColumn.ReservedForGrace, off the shortened stem's flag) and not
                // this full-size arithmetic; seeding them here at the twenty's box would be
                // the "reserved what the page never draws" shape the head seed just avoided.
                //   departs from: lily/axis-group-interface.cc:914-935 inside_staff_skylines —
                //     a grace's Dots is an inside-staff grob like any other and is in the
                //     profile the movers clear.
                //   goes away when: the dot seed asks DotColumn for the grace column's answer,
                //     as SharedRenderer.DrawNote does.
                //   observed by: NOTHING — no corpus book puts a dotted grace under a mover.
                if (note.Dots > 0 && !note.GraceTime)
                {
                    // The renderer's own column X and Dot_configuration position
                    // (SharedRenderer.Noteheads, single-note branch): base X = head INK
                    // right + one dot width, position = the badness solve with the
                    // voice-wide preferred direction. The NoteCollision DotAdjustment
                    // (ColumnMinX push / direction flip) is NOT read here — the seed has
                    // no collision tables, the same simplification the head seed already
                    // makes about collision X offsets.
                    int dottedValue = LayoutUtilities.GetNoteValueFromFraction(note.BaseDuration);
                    double noteDotX = x + size.Ink(GlyphMetrics.GetNoteheadBBox(dottedValue)).Right
                        + size.Span(EngravingDefaults.DotPadding(MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot).Width));
                    int noteDotDir = forcedStemUp switch { true => 1, false => -1, null => 0 };
                    int noteDotPos = DotConfiguration.Resolve(
                        new[] { note.StaffPosition },
                        noteDotDir != 0 ? new[] { noteDotDir } : null)[0];
                    MergeDotRow(note.Dots, noteDotX,
                        staffMiddleUp + size.Span(noteDotPos * 0.5),
                        size, upSkyline, downSkyline);
                }
                if (note.Accidental != null)
                {
                    double accY = size.Span(note.StaffPosition * 0.5) + staffMiddleUp;
                    // A grace's accidental: placed by the same position_apes the renderer
                    // places it with (DrawNote → AccidentalPlacement.CalculateSinglePosition
                    // at the −4 accidental font against the −3 head), its outline out of the
                    // reduced design.
                    if (note.GraceTime)
                    {
                        double? graceInkLeft = note.AccidentalX is { } graceX
                            ? x + size.Span(graceX)
                            : AccidentalStagger.CalculateSinglePosition(note,
                                GrobFontSize.FontOf(note, SizedGrob.Accidental),
                                GrobFontSize.FontOf(note, SizedGrob.NoteHead)) is { } al
                                ? x + size.Span(al.XOffset)
                                : null;
                        if (graceInkLeft is { } inkLeft)
                            MergeReducedAccidentalInk(note, note.Accidental, inkLeft, accY, size,
                                upSkyline, downSkyline);
                    }
                    // Packed with the rest of the staff column when another voice stands on
                    // it, and `x` IS that column (Collector.StaffAccidentalColumns).
                    else if (note.AccidentalX is { } packedX)
                        MergeAccidentalInk(note.Accidental, x + size.Span(packedX), accY, size,
                            upSkyline, downSkyline);
                    else
                        AddAccidentalToSkylines(note.Accidental, x, accY, size,
                            upSkyline, downSkyline);
                }
                break;
            case ChordItem chord:
                int chordNoteValue = LayoutUtilities.GetNoteValueFromFraction(chord.BaseDuration);
                // Every note of a chord shares the chord's single stem, so the
                // stem box must use the chord's resolved direction — not a
                // per-note threshold. Mirrors the note case (note.StemUp) and
                // the renderer (chord.StemUp). A multi-voice staff forces it.
                // LILYPOND-REF: lily/stem.cc — one Stem per NoteColumn.
                // Writer's @stemUp/@stemDown outranks the voice default, as the
                // renderer draws it (SharedRenderer.DrawNote).
                bool chordStemUp = chord.ForcedStemUp ?? forcedStemUp ?? chord.StemUp;
                // A grace chord's boxes come out of the grace fonts (GraceFontsOf); a
                // full-size chord's keep the staff's own.
                foreach (var chordNote in chord.Notes)
                {
                    AddNoteBoxToSkylines(chordNote.StaffPosition, x, staffMiddleUp, size,
                        chordStemUp, chordNoteValue,
                        upSkyline, downSkyline, reserveStem, chord.Notehead,
                        graceItem: chord.GraceTime ? chord : null, staffLines: staffLines);
                }
                // A STEMLESS chord's tremolo strokes, off its outermost head on the would-be
                // stem's side (see MergeStemlessTremolo).
                if (chord.HasTremolo && reserveStem && chord.BeamId is null && !chord.GraceTime
                    && chord.Notes.Length > 0)
                {
                    int outerHead = chord.Notes[0].StaffPosition;
                    foreach (var chordNote in chord.Notes)
                        outerHead = chordStemUp
                            ? Math.Max(outerHead, chordNote.StaffPosition)
                            : Math.Min(outerHead, chordNote.StaffPosition);
                    MergeStemlessTremolo(chordNoteValue, chord.TremoloBeams, x, outerHead,
                        chordStemUp, staffMiddleUp, size, upSkyline, downSkyline);
                }
                // Chord accidentals go through the REAL placement machinery
                // (stagger columns, reversed-head offsets) so the skyline
                // carries each glyph at its true X — the same call the
                // renderer draws with. A grace chord's go through it at the grace's two
                // fonts (GraceColumnHeads.AccidentalOffsets' pairing) and merge the reduced
                // outline.
                // LILYPOND-REF: lily/accidental-placement.cc position_apes.
                foreach (var (acc, accPos, accOffset) in ChordAccidentalXs(chord, chordStemUp, chordNoteValue))
                {
                    // Head Y in the skyline's Y-up frame: staff-position → staff-spaces
                    // above the middle (pos*0.5), then to the skyline origin (staff top).
                    double accHeadY = size.Span(accPos * 0.5) + staffMiddleUp;
                    // The stagger's offset is a distance in staff-spaces from the column, so
                    // it belongs to this staff too; `x` alone is the column.
                    double accX = x + size.Span(accOffset);
                    if (chord.GraceTime)
                        MergeReducedAccidentalInk(chord, acc, accX, accHeadY, size,
                            upSkyline, downSkyline);
                    else
                        MergeAccidentalInk(acc, accX, accHeadY, size,
                            upSkyline, downSkyline);
                }
                // The chord's dot rows, as the renderer draws them (see the NoteItem case
                // for why a drawn dot belongs in this profile): one row per member, all in
                // one column right of the heads — reversed heads push the column right, so
                // the same offsets solve feeds it. The collision DotAdjustment is not read
                // here either (NoteItem case's remark). A grace chord's dots are not seeded
                // (the NoteItem case says why).
                if (chord.Dots > 0 && chord.Notes.Length > 0 && !chord.GraceTime)
                {
                    // The staff's own font, like every other box this profile reads — a
                    // reduced column's skyline is a separate island (docs/HANDOFF.md §2 U8c).
                    var chordHeadOffsets = ChordHeadPositioning.CalculateOffsets(
                        chord.Notes, chordStemUp, chordNoteValue);
                    double chordDotX = x + size.Ink(GlyphMetrics.GetNoteheadBBox(chordNoteValue)).Right
                        + size.Span(Math.Max(0, chordHeadOffsets.Max()))
                        + size.Span(EngravingDefaults.DotPadding(MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot).Width));
                    int chordDotDir = forcedStemUp switch { true => 1, false => -1, null => 0 };
                    int[] chordDotted = DotColumn.DottedHeadPositions(chord);
                    var chordDotPositions = DotConfiguration.Resolve(
                        chordDotted,
                        chordDotDir != 0
                            ? Enumerable.Repeat(chordDotDir, chordDotted.Length).ToArray()
                            : null);
                    foreach (int p in chordDotPositions)
                        MergeDotRow(chord.Dots, chordDotX,
                            staffMiddleUp + size.Span(p * 0.5),
                            size, upSkyline, downSkyline);
                }
                break;
            case RestItem restItem:
                // The GLYPH THE RENDERER DRAWS, at the ORIGIN IT DRAWS IT AT — not a nominal
                // box. LilyPond has no rest-size constant: a Rest's extent is its stencil's,
                // so the reservation and the ink are one quantity there and must be one here.
                // LILYPOND-REF: lily/rest.cc:33-45 y_offset_callback — the Y is
                //   `staff_position_internal` times half a staff space, and :47-145
                //   staff_position_internal is where the whole rest's own line comes from;
                //   lily/rest.cc:229-257 brew_internal_stencil takes the stencil from
                //   `find_by_name` on the glyph the duration-log selects, so the extent IS
                //   the glyph's.
                // ⚠️ THE ORIGIN RULE IS SHARED WITH THE DRAWING — one home, not a second
                // spelling: ElementCoordinator.NeutralRestPosition, the letter
                // SharedRenderer.DrawRest draws unshifted on THIS staff's lines (a whole
                // rest hangs from the line above the middle, everything else sits on the
                // line at or below it). Until 2026-08-04 this seeded a 1.0 x 1.0 square
                // centred on the middle line for every duration alike, which is the
                // two-spellings shape HANDOFF 7.7 names — and a square the staff symbol's
                // own 2.05 swallowed whole, so the seed could not bind anything at all
                // (audit/lp-geometry staff.staff.rest-under-notes).
                int restValue = GlyphMetrics.NoteValueOf(restItem.BaseDuration);
                // The SKYLINE box, not the LILC one: LilyPond's vertical-skylines are the
                // traced outline and its extent is the metric box, and for a quarter rest
                // they differ by 0.030000 at the bottom. See GetRestSkylineBBox.
                var restGlyph = MusicGlyphs.Rest(restValue,
                    ElementCoordinator.NeutralRestPosition(staffLines, restValue) + restShiftUp * 2.0, staffLines);
                // …out of the font the rest is drawn in: a cue rest's outline is the cue font's.
                var restBox = size.Ink(GlyphMetrics.GetRestSkylineBBox(restItem, restValue,
                    ledgered: restGlyph is MusicGlyph.RestWholeLegerLine or MusicGlyph.RestHalfLegerLine
                        or MusicGlyph.RestDoubleWholeLegerLine));
                // Y-up of the glyph's own origin, in this skyline's frame: the middle line is
                // this frame's zero, and the neutral letter is so many half spaces above it.
                double restOriginUp = staffMiddleUp
                    + size.Span(ElementCoordinator.NeutralRestPosition(staffLines, restValue) / 2.0)
                    + size.Span(restShiftUp);
                // ...and the OUTLINE ITSELF, not its box (session 813): an eighth or sixteenth
                // rest reaches its lowest point only in its stem's narrow foot and stands high
                // at its right end, where the box stayed flat at the foot across the whole
                // width (staff.staff.rest-outline.sixteenth). The glyph origin is x — the
                // outline box's Left is its own bearing about that origin.
                // LILYPOND-REF: scm/define-grobs.scm Rest
                //   grob::unpure-vertical-skylines-from-stencil, walked by
                //   lily/stencil-integral.cc:535-563 add_named_glyph_segments.
                // ⚠️ THE GLYPH AT THE REST'S OWN POSITION, ledger included: a breve, whole or
                // half rest pushed off the staff lines prints its "o" cut, and LilyPond's
                // skyline is that stencil's outline — the ledger reaches 0.1 above a whole
                // rest's line and 0.624 to each side. MEASURED, LilyPond 2.26.0 (Lab
                // sessions/p850/hk3, test/hara-kiri's third system): the staves' skylines
                // touch at a whole rest pushed to +10, upper down -3.333 against lower up 5.1,
                // distance 8.433 + padding 1 = 9.433; this read the unledgered glyph (position
                // 0 always) until 2026-10-06 and set the staves 9.34 apart. The position is
                // the renderer's (DrawRest's staffPosition: the neutral letter plus the shift).
                // ⚠️ NO OBSERVER for the X origin (poisons, session 813): shifting it by the
                // outline's own bearing (≤ 0.104) moves no point — the sixteenth's high right
                // end stays clear of the next staff's stem either way.
                MergeRestGlyph(restGlyph, restItem, restBox, x, restOriginUp, size, upSkyline, downSkyline);
                // The rest's dots, where the renderer puts them (SharedRenderer.DrawRest):
                // one dot width right of the rest's LILC ink, at the dot-column answer
                // RELATIVE to the glyph origin — riding the same shift the glyph took.
                // Until 2026-08-09 this seeded a fixed "space above the middle line" while
                // the drawn dot followed the shifted rest (the comment here even claimed
                // the drawing did not follow — it did), the two-spellings shape again.
                // The default arm is DrawRest's: +1 off the origin's line, −1 for a
                // hanging semibreve.
                if (restItem.Dots > 0)
                {
                    double restDotX = x + size.Ink(GlyphMetrics.GetRestBBox(restItem, restValue)).Right
                        + size.Span(EngravingDefaults.DotPadding(
                            GrobFontSize.FontOf(restItem, SizedGrob.Dots).Box(MusicGlyph.AugmentationDot).Width));
                    double restDotUp = restOriginUp + size.Span(
                        (restDotRel ?? ElementCoordinator.RestDotDefaultOffset(restValue)) * 0.5);
                    MergeDotRow(restItem.Dots, restDotX, restDotUp,
                        size, upSkyline, downSkyline);
                }
                break;
        }
    }

    /// <summary>The drawn rest glyph's OUTLINE, origin at (<paramref name="x"/>,
    /// <paramref name="restOriginUp"/>), into both skylines — its box when the music font
    /// cannot be walked.</summary>
    private static void MergeRestGlyph(MusicGlyph restGlyph, RestItem restItem,
        GlyphMetrics.BBox restBox, double x, double restOriginUp,
        StaffSize size, VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        var (restUp, restDown) = TextOutlineSkylines.MusicGlyphProfile(
            restGlyph, size.Span(Rendering.SharedRenderer.FontSize * GrobFontSize.ScaleOf(restItem, SizedGrob.Rest)),
            GrobFontSize.ProfileDesignOf(restItem, SizedGrob.Rest));
        if (restUp.Count > 0 || restDown.Count > 0)
        {
            upSkyline.Merge(restUp, x, restOriginUp);
            downSkyline.Merge(restDown, x, restOriginUp);
        }
        else
        {
            // No walkable music font: the outline's box.
            double restTop = restOriginUp + restBox.Top;
            double restBottom = restOriginUp + restBox.Bottom;
            upSkyline.MergeBox(
                x + restBox.Left, x + restBox.Right, restBottom, restTop);
            downSkyline.MergeBox(
                x + restBox.Left, x + restBox.Right, restBottom, restTop);
        }
    }

    /// <summary>
    /// A rest's drawn glyph as a side-position SUPPORT: its outline at the position the rest
    /// collision left it (<paramref name="restShiftUp"/> staff spaces off its neutral line),
    /// about the staff middle, at full size — the same glyph, origin and outline the staff's
    /// own profile seeds (<see cref="AddMusicItemToSkylines"/>'s rest arm), so the support and
    /// the profile cannot read one rest two ways.
    /// </summary>
    internal static void MergeRestSupport(RestItem restItem, double x, double restShiftUp, int staffLines,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        int restValue = GlyphMetrics.NoteValueOf(restItem.BaseDuration);
        var neutral = ElementCoordinator.NeutralRestPosition(staffLines, restValue);
        var restGlyph = MusicGlyphs.Rest(restValue, neutral + restShiftUp * 2.0, staffLines);
        var restBox = GlyphMetrics.GetRestSkylineBBox(restItem, restValue,
            ledgered: restGlyph is MusicGlyph.RestWholeLegerLine or MusicGlyph.RestHalfLegerLine
                or MusicGlyph.RestDoubleWholeLegerLine);
        MergeRestGlyph(restGlyph, restItem, restBox, x, neutral / 2.0 + restShiftUp,
            StaffSize.FullSize, upSkyline, downSkyline);
    }

    /// <summary>
    /// Merges one drawn dot row — <paramref name="dotCount"/> augmentation dots advancing
    /// two dot widths apart from <paramref name="dotStartX"/> (the renderer's spacing) —
    /// into both skylines as ONE extent box at <paramref name="dotUp"/> (Y-up, this
    /// skyline's frame).
    /// </summary>
    /// <remarks>
    /// ONE BOX FOR THE WHOLE ROW, deliberately, and a box rather than an outline: the
    /// Dots grob's stencil is the entire row — <c>ly:dots::print</c> stacks
    /// <c>dot-count</c> copies of the dot stencil with one dot width of padding — and
    /// Dots declares no <c>vertical-skylines</c>, so LilyPond's profile for it is the
    /// extents default over that WHOLE stencil: the inter-dot gaps are inside the box.
    /// Per-dot boxes would leave those gaps open, which is a shape LilyPond never shows
    /// anybody. The same extents choice the notehead seed makes, and the opposite of the
    /// Clef/Accidental outline walks beside it.
    /// LILYPOND-REF: scm/output-lib.scm:686-690 ly:dots::print — stack-stencils of
    ///   dot-count dot stencils, padding = one dot width.
    /// LILYPOND-REF: scm/define-grobs.scm:1272-1288 Dots — <c>dots::calc-dot-stencil</c>,
    ///   <c>Y-extent</c> from stencil; no vertical-skylines entry among them.
    /// LILYPOND-REF: lily/grob.cc:81-85 simple_vertical_skylines_from_extents_proc — the
    ///   extents default that entry's absence falls to.
    /// </remarks>
    private static void MergeDotRow(int dotCount, double dotStartX, double dotUp,
        StaffSize size, VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (dotCount <= 0)
            return;
        var dotBox = size.Ink(MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot));
        double advance = 2 * size.Span(MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot).Width);
        double left = dotStartX + dotBox.Left;
        double right = dotStartX + (dotCount - 1) * advance + dotBox.Right;
        upSkyline.MergeBox(left, right, dotUp + dotBox.Bottom, dotUp + dotBox.Top);
        downSkyline.MergeBox(left, right, dotUp + dotBox.Bottom, dotUp + dotBox.Top);
    }

    /// <summary>
    /// Seeds a printed accidental (left of its head) into the skylines. LilyPond's skylines
    /// are built from every grob's stencil, accidentals included — omitting them made
    /// everything spaced against these skylines (the chord-name line, page stacking) graze a
    /// sharp or flat over a high note, papered over by a flat allowance until now.
    /// Chord accidental COLUMNS go through the real placement machinery
    /// (see the ChordItem case in AddMusicItemToSkylines).
    /// LILYPOND-REF: lily/stencil-integral.cc — every stencil contributes its box.
    /// </summary>
    private static void AddAccidentalToSkylines(
        string accidental, double headX, double headY, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        var bbox = size.Ink(GlyphMetrics.GetAccidentalSkylineBBox(accidental));
        double right = headX - size.Span(GlyphMetrics.AccidentalNoteGap);
        MergeAccidentalInk(accidental, right - bbox.Width, headY, size,
            upSkyline, downSkyline);
    }

    /// <summary>Placement machinery shared with the renderer, for chord
    /// accidental columns (see the ChordItem case).</summary>
    private static readonly AccidentalPlacement AccidentalStagger = new();

    /// <summary>
    /// Each of a chord's accidentals as (glyph, staff position, ink-left X from the column):
    /// the packing the whole staff column got when another voice stands on it
    /// (<see cref="Collector.StaffAccidentalColumns"/>), else this chord's own solve.
    /// </summary>
    private static IEnumerable<(string Accidental, int StaffPosition, double X)> ChordAccidentalXsFullSize(
        ChordItem chord, bool stemUp, int noteValue)
    {
        if (chord.HasPackedAccidentals)
        {
            foreach (var n in chord.Notes)
                if (n.Accidental is { } acc && n.AccidentalX is { } x)
                    yield return (acc, n.StaffPosition, x);
            yield break;
        }

        foreach (var al in AccidentalStagger.CalculatePositions(
            chord.Notes,
            ChordHeadPositioning.CalculateOffsets(chord.Notes, stemUp, noteValue),
            stem: AccidentalStem.Of(chord, stemUp)))
            yield return (al.Accidental, al.StaffPosition, al.XOffset);
    }

    /// <summary>
    /// <see cref="ChordAccidentalXsFullSize"/> for a full-size chord; for a chord in GRACE
    /// TIME the same solve at the grace's two fonts — the accidental's −4 against the head's
    /// −3, the pairing <see cref="GraceColumnHeads.AccidentalOffsets"/> states — unless the
    /// staff column packed them, in which case the packed X is the one drawn either way.
    /// </summary>
    private static IEnumerable<(string Accidental, int StaffPosition, double X)> ChordAccidentalXs(
        ChordItem chord, bool stemUp, int noteValue)
    {
        if (!chord.GraceTime || chord.HasPackedAccidentals)
            return ChordAccidentalXsFullSize(chord, stemUp, noteValue);
        var headFont = GrobFontSize.FontOf(chord, SizedGrob.NoteHead);
        var accFont = GrobFontSize.FontOf(chord, SizedGrob.Accidental);
        return AccidentalStagger.CalculatePositions(
                chord.Notes,
                ChordHeadPositioning.CalculateOffsets(chord.Notes, stemUp, noteValue, headFont),
                accFont, headFont, AccidentalStem.Of(chord, stemUp, headFont))
            .Select(al => (al.Accidental, al.StaffPosition, al.XOffset));
    }

    /// <summary>
    /// Merges one accidental's OWN PROFILE — the drawn glyph's outline, walked — into the
    /// staff skylines, its ink starting at <paramref name="inkLeft"/> and its origin line at
    /// <paramref name="headY"/> (Y-up).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:35 Accidental grob::unpure-vertical-skylines-from-stencil
    ///   — so what enters a staff's profile is the glyph's OUTLINE, and the walk is
    ///   lily/stencil-integral.cc:535-563 add_named_glyph_segments, which
    ///   <see cref="TextOutlineSkylines.PlaceMusicGlyph"/> reproduces (the same house the
    ///   Script's own profile reads, so a mover and the ink it clears cannot drift apart).
    /// <para>
    /// ⚠️ IT USED TO BE A FLAT BOX AT THE OUTLINE'S TOP, and pointwise that is a WALL where
    /// the glyph is a spike: a flat's ascender is 0.216 wide against a glyph 0.92 wide
    /// (LilyPond's own dump, ledger script.accidental.staff-to-ink-bottom), so a fermata over
    /// an accidental-bearing head cleared 1.86 of ink that is not above it. The X is
    /// unchanged by this — the glyph is placed so its ink lands exactly where the box's edges
    /// were — and only the SHAPE between them is now the font's.
    /// </para>
    /// </remarks>
    private static void MergeAccidentalInk(
        string accidental, double inkLeft, double headY, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        // A restore-first composite (♮♯ / ♮♭) is two glyphs — merge each at its place in
        // the composed stencil, the same offsets the box and the renderer use
        // (GlyphMetrics.RestoreMainOf / RestoreMainOffset).
        if (GlyphMetrics.RestoreMainOf(accidental) is { } restoreMain)
        {
            var natBox = GlyphMetrics.GetAccidentalSkylineBBox("natural");
            double mainOrigin = GlyphMetrics.RestoreMainOffset(MusicFont.Current.DesignAt(0), restoreMain);
            var mainBox = GlyphMetrics.GetAccidentalSkylineBBox(restoreMain);
            MergeAccidentalInk("natural", inkLeft, headY, size, upSkyline, downSkyline);
            // The main glyph's ink left in the composite, converted through the same
            // origin frame: composite origin = inkLeft − natural.Left.
            MergeAccidentalInk(restoreMain,
                inkLeft + size.Span(mainOrigin + mainBox.Left - natBox.Left),
                headY, size, upSkyline, downSkyline);
            return;
        }
        // headY is Y-up; the outline's own Y is measured from the same origin line the
        // renderer draws the glyph on (SharedRenderer.DrawAccidentalAtInkLeft's noteheadY).
        var bbox = size.Ink(GlyphMetrics.GetAccidentalSkylineBBox(accidental));
        // The glyph ORIGIN: the outline carries its own left bearing, so the origin sits one
        // bearing left of where the ink starts — the same conversion the renderer makes.
        // The RESOLVED profile, merged with its placement rather than copied into a skyline
        // of its own first: an accidental's outline is about eight buildings and a staff
        // carries hundreds of them (see VerticalSkyline.Merge's own remark for the measurement).
        var (up, down) = TextOutlineSkylines.MusicGlyphProfile(
            MusicGlyphs.Accidental(accidental),
            size.Span(Rendering.SharedRenderer.FontSize));
        if (up.Count > 0 || down.Count > 0)
        {
            double originX = inkLeft - bbox.Left;
            upSkyline.Merge(up, originX, headY);
            downSkyline.Merge(down, originX, headY);
            return;
        }
        // No walkable glyph — the bundled music font could not be located. The designed
        // outline box, which is what this seeded before the walk existed.
        upSkyline.MergeBox(inkLeft, inkLeft + bbox.Width,
            headY + bbox.Bottom, headY + bbox.Top);
        downSkyline.MergeBox(inkLeft, inkLeft + bbox.Width,
            headY + bbox.Bottom, headY + bbox.Top);
    }

    /// <summary>
    /// Merges the tremolo strokes of a STEMLESS note (a whole note or a breve) — the stack
    /// <c>SharedRenderer.DrawStemlessTremolo</c> draws 1.5 beyond the head on the would-be
    /// stem's side — as its extent box. Nothing for a stemmed duration: its strokes lie
    /// inside the stem's own span, which is seeded.
    /// </summary>
    /// <remarks>
    /// Found 2026-11-12, writing large scores to try the grammar: <c>d1:32@pp</c> in the bass
    /// clef printed the <c>pp</c> on top of the strokes. They were in no skyline — with a stem
    /// the stem's box happens to cover them, and the <c>a,1:32@ff</c> beside it has its strokes
    /// on the other side of the head — so the below pass saw only the head and the staff's
    /// bottom line under a stem-down whole note standing inside the staff.
    /// LILYPOND-REF: scm/define-grobs.scm:3492-3512 StemTremolo (stem-tremolo-interface) — a
    ///   Y-extent from the stencil and NO vertical-skylines entry, so it gets a box from its extents:
    /// LILYPOND-REF: lily/grob.cc:81-85 simple_vertical_skylines_from_extents_proc.
    /// LILYPOND-REF: lily/dynamic-align-engraver.cc:240-244 ADD_ACKNOWLEDGER (rhythmic_head) and
    ///   its neighbours — dynamic, stem, footnote_spanner: a StemTremolo is NOT a side-position
    ///   support of the DynamicLineSpanner, so what clears it is the outside-staff pass over
    ///   the inside-staff skylines (lily/axis-group-interface.cc:937-950 skyline_spacing) —
    ///   this profile.
    /// LILYPOND-REF: lily/stem-tremolo.cc:349-366 y_offset (the whole-note branch: 1.5 off the
    ///   head), :115-125 get_beam_translation (0.81 apart), :81-94 calc_width (1.5),
    ///   :45-79 calc_slope (0.25), :127-169 raw_stencil (beam-thickness 0.48, vertical ends).
    /// The geometry is the renderer's, constant for constant; the direction is the note's own
    /// stem direction, as the renderer takes it (its remark on calc_direction).
    /// </remarks>
    private static void MergeStemlessTremolo(
        int noteValue, int beamCount, double x, int headPosition, bool stemUp,
        double staffMiddleUp, StaffSize size,
        VerticalSkyline upSkyline, VerticalSkyline downSkyline)
    {
        if (noteValue >= 2 || beamCount <= 0)
            return;
        const double width = 1.5;
        const double slope = 0.25;
        const double translation = 0.81;
        double dir = stemUp ? 1.0 : -1.0;
        // Centred on the head, as the renderer centres it (the head's box width, halved).
        double centreX = x + size.Span(GlyphMetrics.GetNoteheadBBox(noteValue).Width / 2);
        double headUp = size.Span(headPosition * 0.5);
        // A stroke rises width × slope across its span and is a beam thickness tall at each
        // (vertical) end: half of each either way of its centre.
        double halfHeight = size.Span(width / 2 * slope + EngravingDefaults.BeamThickness / 2);
        double inner = headUp + dir * size.Span(1.5);
        double outer = headUp + dir * size.Span(1.5 + translation * (beamCount - 1));
        double bottom = staffMiddleUp + Math.Min(inner, outer) - halfHeight;
        double top = staffMiddleUp + Math.Max(inner, outer) + halfHeight;
        double halfWidth = size.Span(width / 2);
        upSkyline.MergeBox(centreX - halfWidth, centreX + halfWidth, bottom, top);
        downSkyline.MergeBox(centreX - halfWidth, centreX + halfWidth, bottom, top);
    }

    /// <summary>
    /// Adds a note's bounding boxes to the skylines.
    /// All coordinates in staff spaces.
    /// </summary>
    private void AddNoteToSkylines(
        NoteItem note,
        double x,
        double staffMiddleUp,
        StaffSize size,
        VerticalSkyline upSkyline,
        VerticalSkyline downSkyline,
        bool? forcedStemUp = null,
        bool reserveStem = true,
        int staffLines = EngravingDefaults.DefaultStaffLines)
    {
        int noteValue = LayoutUtilities.GetNoteValueFromFraction(note.BaseDuration);
        // Writer's @stemUp/@stemDown outranks the voice default, as the
        // renderer draws it (SharedRenderer.DrawNote).
        bool stemUp = note.ForcedStemUp ?? forcedStemUp ?? note.StemUp;

        // A grace note's boxes come out of the grace fonts (GraceFontsOf); a full-size
        // note's keep the staff's own.
        AddNoteBoxToSkylines(note.StaffPosition, x, staffMiddleUp, size,
            stemUp, noteValue, upSkyline, downSkyline, reserveStem, note.Notehead,
            graceItem: note.GraceTime ? note : null, staffLines: staffLines);
    }

    /// <summary>
    /// Merges a flag's own outline with its origin at (<paramref name="originX"/>,
    /// <paramref name="originUp"/>), the point the renderer draws it at — a GRACE flag's
    /// (<paramref name="graceItem"/>) out of the design its <c>font-size</c> selects, at that
    /// magnification, a full-size one's out of the score's own. Falls back to the glyph's box
    /// out of <paramref name="flagFont"/> (the twenty's for a full-size flag) when the music
    /// font cannot be walked.
    /// </summary>
    private static void MergeFlagInk(
        MusicItem? graceItem, int noteValue, bool stemUp, double originX, double originUp,
        StaffSize size, VerticalSkyline upSkyline, VerticalSkyline downSkyline,
        MusicFontDesign? flagFont, bool pureBox = false)
    {
        if (MusicGlyphs.Flag(noteValue, stemUp) is not { } flagGlyph)
            return;
        // The page breaker's silhouette: a full-size flag's BOX, its pure height
        // (AddTabStemsAndBeamsToSkylines carries the same rule and its measurement).
        // MEASURED (2.26.0, Lab sessions/p856/net/n.lys, a bass-clef d, eighth): the rest-of-line
        // bottom 1.400 under the bottom line, 0.025 past the stem's end; the outline gave 1.375.
        if (pureBox && graceItem is null
            && size.Ink(GlyphMetrics.GetFlagBBox(flagFont ?? MusicFont.Current.DesignAt(0), noteValue, stemUp)) is var pb
            && pb != default)
        {
            upSkyline.MergeBox(originX + pb.Left, originX + pb.Right, originUp + pb.Bottom, originUp + pb.Top);
            downSkyline.MergeBox(originX + pb.Left, originX + pb.Right, originUp + pb.Bottom, originUp + pb.Top);
            return;
        }
        var (up, down) = graceItem is { } item
            ? TextOutlineSkylines.MusicGlyphProfile(
                flagGlyph,
                size.Span(Rendering.SharedRenderer.FontSize * GrobFontSize.ScaleOf(item, SizedGrob.Flag)),
                GrobFontSize.DesignOf(item, SizedGrob.Flag))
            : TextOutlineSkylines.MusicGlyphProfile(
                flagGlyph, size.Span(Rendering.SharedRenderer.FontSize));
        if (up.Count > 0 || down.Count > 0)
        {
            upSkyline.Merge(up, originX, originUp);
            downSkyline.Merge(down, originX, originUp);
            return;
        }
        if ((flagFont ?? (graceItem is null ? MusicFont.Current.DesignAt(0) : null)) is not { } font)
            return;
        var fb = size.Ink(GlyphMetrics.GetFlagBBox(font, noteValue, stemUp));
        if (fb == default)
            return;
        (stemUp ? upSkyline : downSkyline).MergeBox(
            originX + fb.Left, originX + fb.Right, originUp + fb.Bottom, originUp + fb.Top);
    }

    /// <summary>
    /// Adds bounding boxes for a note at the given position.
    /// Includes notehead, stem, and ledger lines.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/grob.cc:85-89 simple_vertical_skylines_from_extents
    /// LILYPOND-REF: lily/stencil-integral.cc:55-62 add_*_segments functions
    /// Each graphical element contributes its bounding box to the vertical skyline.
    ///
    /// COORDINATE SYSTEM: like <see cref="StemCalculator"/> and the engravers, the
    /// extents below are reasoned in LilyPond's native <b>Y-up</b> frame — staff-
    /// spaces above the staff middle line, up-positive — so a stem-up box ADDS its
    /// length (matching <c>stem.cc</c>) and ledgers/flags read sign-for-sign against
    /// <c>grob.cc</c>. The skyline itself stores Y-up too (origin at the system/staff
    /// top): the local <c>ToSystemUp</c> only re-bases from the staff middle to that
    /// origin (no reflection), sign-for-sign with <c>skyline.cc</c>. The note center's
    /// Y-up coordinate is just its staff position in staff-spaces (<c>staffPosition/2</c>).
    /// </remarks>
    private void AddNoteBoxToSkylines(
        int staffPosition,
        double x,
        double staffMiddleUp,
        StaffSize size,
        bool stemUp,
        int noteValue,
        VerticalSkyline upSkyline,
        VerticalSkyline downSkyline,
        bool reserveStem = true,
        NoteheadStyle headStyle = NoteheadStyle.Default,
        // GRACE TIME: the item itself, so the head's font, the stem's length rule and the
        // flag's outline are each asked of the grob (GraceFontsOf / GrobFontSize). Null keeps
        // every full-size seed byte for byte.
        MusicItem? graceItem = null,
        // The staff's drawn line count: the ledgers the head carries are THIS staff's
        // (EngravingDefaults.LedgerPositions) — on one line they start at ±2, not ±6.
        int staffLines = EngravingDefaults.DefaultStaffLines)
    {
        var (headFont, stemDetails, flagFont) = graceItem is { } sizedItem
            ? GraceFontsOf(sizedItem)
            : (null, null, null);
        // Translate a Y-up coordinate (staff-spaces above THIS staff's middle line)
        // into the shared skyline Y-up frame (whose origin is the system/staff top).
        // No reflection — the skyline now stores Y-up sign-for-sign with skyline.cc.
        double ToSystemUp(double up) => up + staffMiddleUp;

        // ⚠️ THE ONLY BARE NUMBER IN THIS METHOD IS `x`, and that is the rule the port rests
        // on (see StaffSize): x is a paper column shared with every staff of the system and
        // must not scale, while every OTHER quantity here belongs to this staff and does.
        // Each X extent below is written as `x ± <a length>`, so the split is visible in the
        // arithmetic itself.
        double noteUp = size.Span(staffPosition * 0.5);   // staff-spaces above middle, up+

        // The head's VERTICAL extent is the glyph's own ink, from the font's LILC table
        // (GlyphMetricsGenerated), not a nominal staff space. LilyPond builds a grob's
        // skyline from its stencil, so a notehead contributes 0.545 above and below its
        // centre, not 0.5 — measured against 2.26.0 on audit/lp-geometry probe W, where
        // the ink below the last system's refpoint is 3.545000 (= 3.0 + 0.545) and Lily#
        // read 3.500000. That 0.045 propagated into last-bottom-spacing's floor and from
        // there into the page's whole force.
        // LILYPOND-REF: lily/grob.cc:81-85 Grob::simple_vertical_skylines_from_extents_proc — the `vertical-skylines` default, set for a grob that declares none
        //   The extents are the stencil's, and those come from the font's LILC table.
        // LILYPOND-REF: lily/open-type-font.cc:288-289,389-393 lily_character_table_ — load_scheme_table ("LILC", face_), then the per-glyph `bbox` alist read out of it
        //   22673bbb moved the X axis onto the same table.
        // ⚠️ THE ADDRESS SAID :85-89 UNTIL 2026-08-05 (session 96), AND THAT IS THE
        //   HORIZONTAL BRANCH — `horizontal-skylines`, three lines further down. The name
        //   beside it was right and the range pointed at the neighbour, which is the exact
        //   failure HANDOFF §7 records from 2026-07-28 ("範囲だけ書いて別の分岐を指した").
        //   Found by re-reading the source to name a symbol for a NEW citation next door.
        // ⚠️ THE EXTENT, DELIBERATELY, and it is not the same choice the Clef and the
        // Accidental make a few lines away: NoteHead declares NO vertical-skylines, so it
        // falls to the default above, while Clef and Accidental ask for skylines from their
        // STENCIL and therefore get the glyph outline.
        // LILYPOND-REF: scm/define-grobs.scm:2595 NoteHead — no vertical-skylines entry, so grob::simple-vertical-skylines-from-extents applies
        // MEASURED, LilyPond dumping both for one glyph
        // (audit/lp-geometry/probes/glyph-skyline.ly): the notehead reports 0.545 for its
        // extent AND its skyline, while its outline stops at 0.544 — so seeding the outline
        // here would be an invention that happens to land 0.001 away.
        // ...and OUT OF THE HEAD'S OWN FONT when it states one: a grace head is the
        // fourteen design's outline at magstep(−3), not the twenty's shrunk (GrobFontSize).
        // ...and OF THE HEAD THE PAGE DRAWS (headStyle): a rhythm slash's box is ±1.05, not the
        // round head's ±0.545. The style reached the stem's attachment below but not this box
        // until session 871, and with the five-line band gone from a one-line staff's profile
        // (MultiStaffLayouter.LineExtentOf) a chords row stood on the round head's 0.545 —
        // LilyPond 2.26.0 clears the slash: baseline 1.61 over the line against Lily#'s 1.09
        // (Lab sessions/p871, quarter slashes under chords).
        var headBox = size.Ink(GlyphMetrics.GetNoteheadBBox(
            headFont ?? GlyphMetrics.StaffHeadFont, headStyle, noteValue));

        // Notehead bounding box (head spans noteUp + the glyph's ink in the up frame).
        // ⚠️ X IS THE COLUMN, AND THE GLYPH STARTS THERE (2026-07-29): the renderer
        // draws the head at x as its glyph ORIGIN (left edge) and the dots after
        // x + advance, while this seed used to centre a box ON x — half a head left of
        // every drawn head, stem and ledger. Boxes read the same against a flat
        // neighbour profile, which is why nothing pointwise had caught it; the below
        // outside-staff pass (dynamics vs the real stem/beam X) reads the difference.
        // Same drawn frame the beams, clef and accidentals already seed in.
        // ⚠️ BOTH AXES COME FROM headBox. X read the ADVANCE until 2026-08-05 (session 95)
        // while Y read the ink, in this one expression — the same split the dynamics'
        // support box carried, and the paragraph above already states the rule the X side
        // was breaking: a NoteHead's skyline is its EXTENT, and the extent is the stencil's.
        // MEASURED (audit/lp-geometry/probes/dynamic-support.ly with NoteHead added to the
        // dump): LilyPond reads x=(8.7034 . 10.6654) for the whole head, width 1.9620 —
        // the ink — against the 1.960 advance, and 1.3042 against 1.304 on the black one.
        double noteLeft = x + headBox.Left;
        double noteRight = x + headBox.Right;
        double noteheadWidth = headBox.Right - headBox.Left;
        double headTopUp = noteUp + headBox.Top;
        double headBottomUp = noteUp + headBox.Bottom;

        upSkyline.MergeBox(noteLeft, noteRight, ToSystemUp(headBottomUp), ToSystemUp(headTopUp));
        downSkyline.MergeBox(noteLeft, noteRight, ToSystemUp(headBottomUp), ToSystemUp(headTopUp));

        // LILYPOND-REF: lily/ledger-line-spanner.cc:228-230 — `Interval head_extent =
        //   h->extent (common_x, X_AXIS); ledger_extent.widen (length_fraction *
        //   head_extent.length ())`. BOTH the base interval and the basis of the fraction
        //   are the head's grob EXTENT, so both are the ink here too.
        // (noteheadWidth is already this staff's, so the fraction of it needs no second scale.)
        double ledgerExtension = EngravingDefaults.LedgerLengthFraction * noteheadWidth;
        double ledgerThickness = size.Span(EngravingDefaults.LegerLineThickness);
        double ledgerLeft = noteLeft - ledgerExtension;
        double ledgerRight = noteRight + ledgerExtension;

        // The ledger lines THIS staff gives the head — Staff_symbol::ledger_positions, ±6 and
        // beyond on five lines, ±2 and beyond on one (the five-line ±6 was written in here
        // until 2026-10-10). Each sits at the staff position it serves: its Y-up coordinate is
        // pos/2; one above the middle goes to the up skyline, one below to the down, and the
        // timbales pair's ledger ON the middle to both.
        // LILYPOND-REF: lily/ledger-line-spanner.cc:220-221, :354-356, :400-403 Ledger_line_spanner::print.
        System.Span<int> ledgers = stackalloc int[EngravingDefaults.LedgerCapacity(staffPosition)];
        // A slash carries none (EngravingDefaults.HeadTakesLedgers) — the DRAW half's rule.
        int ledgerCount = EngravingDefaults.HeadTakesLedgers(headStyle)
            ? EngravingDefaults.LedgerPositions(staffPosition, staffLines, ledgers) : 0;
        // From the staff outward, the order the boxes were always merged in.
        for (int li = 0; li < ledgerCount; li++)
        {
            int pos = ledgers[staffPosition < 0 ? ledgerCount - 1 - li : li];
            double ledgerUp = size.Span(pos * 0.5);
            double ledgerTopUp = ledgerUp + ledgerThickness / 2;
            double ledgerBottomUp = ledgerUp - ledgerThickness / 2;
            if (pos >= 0)
                upSkyline.MergeBox(ledgerLeft, ledgerRight,
                    ToSystemUp(ledgerBottomUp), ToSystemUp(ledgerTopUp));
            if (pos <= 0)
                downSkyline.MergeBox(ledgerLeft, ledgerRight,
                    ToSystemUp(ledgerBottomUp), ToSystemUp(ledgerTopUp));
        }

        // Stem bounding box. A whole note or a breve has NO stem, so it must not reserve
        // one: the head is the outermost ink and the staff's own line is what a neighbour
        // clears. LILYPOND-REF: lily/stem.cc Stem::is_normal_stem — a stem exists only for
        // duration-log >= 1, i.e. half notes and shorter, which is noteValue >= 2 here.
        //
        // The renderer has always had this test (SharedRenderer.Noteheads.cs, noteValue >= 2)
        // and this side never did, so a whole note was DRAWN stemless and SPACED as though
        // it carried 3.5 of stem. Nothing could see it until the ledger grew a two-staff
        // point: on a single staff the clef reaches further than any of this, and between
        // systems basic-distance wins. audit/lp-geometry staff.staff.lower-note-to-upper-lines
        // measured it as +1.450000 against LilyPond, the whole of which is this stem.
        //
        // A BEAMED note's stem is not this fixed length either: it is drawn to the beam the
        // quanter placed, so when the beam is seeded (AddBeamsToSkyline) reserveStem is false
        // and the stem and its phantom flag are left to the beam. audit/lp-geometry
        // staff.staff.beam-{under,over}-notes.
        if (noteValue < 2 || !reserveStem)
            return;

        // The stem the RENDERER draws, through the same port: Stem::calc_length is not the
        // details.lengths entry, it is that entry LESS the shortening a stem takes when it
        // points the way its own head already lies (stem.cc:519-555). A middle-line head —
        // position 0, which stem.cc:522's `dir * hp[dir] >= 0` includes — is the deepest ink
        // a plain system has, so seeding EngravingDefaults.DefaultStemLength here reserved
        // more room than LilyPond does and the page's last-bottom spring sat on a floor that
        // was too tall. audit/lp-geometry page.{stretched,compressed}.staff-staff-inside and
        // system.{stretched,compressed}-distance.two-staff are four readings of the two
        // forces that error produced.
        // The length rule is a named read in the single house of a column's reach
        // (NoteColumnLayout — HANDOFF §5.2.1②); this seed applies it per HEAD of a chord.
        // LILYPOND-REF: lily/stem.cc:506-557 internal_calc_stem_end_position.
        // A GRACE stem takes its own details — length-fraction 0.8 and no-stem-extend —
        // through the same calculator the renderer draws it with (StemDetailsOf).
        double stemLength = size.Span(stemDetails is { } sd
            ? StemCalculator.CalculateStemLength(
                stemUp, StemCalculator.GetDurationLog(noteValue), staffPosition, sd)
            : NoteColumnLayout.RendererStemLength(stemUp, noteValue, staffPosition));

        // The stem's REAL drawn span: the renderer attaches an up stem at THIS head's right
        // edge (per shape — a half head's is 0.073200 wider) and a down stem at the head's
        // left edge, StemThickness wide (SharedRenderer.Noteheads). The old seed gave a ±1 ss box —
        // wide enough that the below outside-staff pass would push a dynamic off a
        // stem LilyPond's thin sliver lets it tuck beside (DSQ).
        // LILYPOND-REF: lily/stem.cc internal_calc_stem_offset_from_head;
        //   scm/define-grobs.scm Stem thickness 1.3 (line-thickness units).
        // Per head SHAPE too: a styled head's stem stands at that glyph's own
        // attachment point (the head BOX above stays the default head's — a separate
        // pre-existing simplification, out of this seed's stem claim).
        // ...standing at the head's own font's attachment point when it states one (the
        // renderer's DrawNote reads the same overload for a reduced head).
        double stemCentre = x + size.Span(headFont is { } attachFont
            ? LayoutUtilities.StemAttachX(stemUp, noteValue, headStyle, attachFont)
            : LayoutUtilities.StemAttachX(stemUp, noteValue, headStyle));
        double stemHalfWidth = size.Span(EngravingDefaults.StemThickness / 2);

        if (stemUp)
        {
            // Stem extends UPWARD from the head: tip = noteUp + stemLength.
            double stemTipUp = noteUp + stemLength;
            double stemBaseUp = noteUp;
            upSkyline.MergeBox(stemCentre - stemHalfWidth, stemCentre + stemHalfWidth,
                ToSystemUp(stemBaseUp), ToSystemUp(stemTipUp));

            // The flag is its own glyph's OUTLINE (a grace's out of the grace design), hung
            // where the renderer hangs it — on the stem's right edge (FlagDrawX), half a blot
            // inside the stem's end (FlagPlacementY).
            // ⚠️ THE OUTLINE, NOT A BOX, and the difference is measured twice: the sixteenth
            // grace flag's box tops its origin by 0.058, but that ink is not at the stem, and
            // LilyPond's mark over `grace { gis'16 }` stands off the STEM's top (5.100000,
            // ledger mark.over-grace.staff-to-baseline) — a box seed read 0.018409 too high;
            // and a full-size flag was a nominal 1.2 × 2.5 box flat at the tip until session
            // 812, which reached over the next staff's stem (staff.staff.flag-down.*).
            // LILYPOND-REF: scm/music-functions.scm:636-650 general-grace-settings —
            //   (Voice Flag font-size -3); lily/flag.cc:183-196 Flag::internal_calc_y_offset;
            //   scm/define-grobs.scm:1633 Flag grob::always-vertical-skylines-from-stencil
            //   (its vertical-skylines entry), walked by
            //   lily/stencil-integral.cc:535-563 add_named_glyph_segments
            //   (TextOutlineSkylines.MusicGlyphProfile is that walk).
            // ⚠️ NO OBSERVER for this arm's half-blot Y nor its up-skyline merge (poisons,
            // session 812): an up flag's outline tops out at its origin, 0.05 under the stem's
            // own tip, so every reader that sees the flag also sees the stem binding above it.
            // The down arm's twin terms are held by staff.staff.flag-down.eighth.
            if (noteValue >= 8)
            {
                double flagOriginX = stemCentre + size.Span(EngravingDefaults.StemThickness / 2);
                double flagOriginUp = stemTipUp - size.Span(EngravingDefaults.BlotDiameter / 2);
                MergeFlagInk(graceItem, noteValue, stemUp, flagOriginX,
                    ToSystemUp(flagOriginUp), size, upSkyline, downSkyline, flagFont, _pureFlagBoxes);
            }
        }
        else
        {
            // Stem extends DOWNWARD from the head: tip = noteUp - stemLength.
            double stemTipUp = noteUp - stemLength;
            double stemBaseUp = noteUp;
            downSkyline.MergeBox(stemCentre - stemHalfWidth, stemCentre + stemHalfWidth,
                ToSystemUp(stemTipUp), ToSystemUp(stemBaseUp));

            // The flag's own outline, as in the up arm — it rises off the stem's lower end as
            // it runs right, so it does not reach where a box flat at the tip would
            // (staff.staff.flag-down.*: the next staff's up stem at the head's right).
            if (noteValue >= 8)
            {
                double flagOriginX = stemCentre + size.Span(EngravingDefaults.StemThickness / 2);
                double flagOriginUp = stemTipUp + size.Span(EngravingDefaults.BlotDiameter / 2);
                MergeFlagInk(graceItem, noteValue, stemUp, flagOriginX,
                    ToSystemUp(flagOriginUp), size, upSkyline, downSkyline, flagFont, _pureFlagBoxes);
            }
        }
    }
}
