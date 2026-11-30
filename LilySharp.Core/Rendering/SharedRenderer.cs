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
using LilySharp.Core.Rendering.Svg;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Layout;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;
using StaffItemPlacement = (LilySharp.Core.Svg.Model.MusicItem Item, LilySharp.Core.Svg.Layout.MeasureLayout Ml,
    int ItemIdx, double X, double DotAdjust);

namespace LilySharp.Core.Rendering;

/// <summary>
/// Backend-agnostic music renderer covering the basic engraving primitives:
/// staff lines, clefs, time/key signatures, noteheads, stems, beams, ledger
/// lines, augmentation dots, and rests. Drives any
/// <see cref="IDocumentContext"/> implementation; the same call produces
/// SVG via <see cref="Rendering.Svg.SvgDocumentContext"/> or PDF via
/// <see cref="Rendering.Pdf.PdfDocumentContext"/>.
/// </summary>
/// <remarks>
/// CANONICAL RENDERER. This is the live render path for SVG, PDF, and PNG
/// (<c>SvgGenerator</c>/<c>PdfGenerator</c>/<c>PngGenerator</c> all call
/// <see cref="RenderTo"/>). It already draws ties, slurs, dynamics,
/// articulations, lyrics, accidentals, hairpins, tuplets, ottava/volta
/// brackets, grace notes, multi-measure rests, and more (see
/// <see cref="RenderTo"/>).
///
/// Barline types (double / final / repeat / repeat-dots), SpanBars across
/// staff groups, multiple voices per staff (with stem-direction defaults and
/// collision offsets), tablature staves, grace slurs, ossia staves, and
/// measured serif text (TextFontMetrics) are implemented here as well.
///
/// Beam drawing is staff- and knee-aware; cross-staff beam PRODUCTION (the upstream layout emitting
/// MemberStaffIndices) is the remaining known gap.
/// </remarks>
internal static partial class SharedRenderer
{
    /// <summary>
    /// The set of a staff's percent-covered measures the page draw fills and its voices read,
    /// lent from one set the thread keeps between staves.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 475's census at HEAD, Release, the reader's corpus, eight forward
    /// keystrokes a book): 1.84 builds a keystroke at 6 measures (max 82), 652 B a keystroke,
    /// none reachable once the render returned — the voices only ask <c>Contains</c>. RENTING
    /// TAKES IT OUT OF THE DRAWER (session 421's idiom), THE CLEARING IS ON GIVE (session 456):
    /// a set given back dirty would hide another staff's measures. A throw between the rent and
    /// the give only costs the next staff a new set.
    /// </remarks>
    [ThreadStatic]
    private static HashSet<int>? t_percentCovered;

    private const double StaffHeight = 4.0;
    // (A `|:` that opens a line stands in the line-start break-align group's staff-bar
    // column, after the meter — MultiStaffLayouter.LineStartBarGap; the 1.15 nudge that
    // stood here until session 328 was not a LilyPond number.)
    // Mirror of LyricEngraver's VerseSpacing (baseline step between stacked verses).
    private const double LyricVerseSpacing = 3.2;
    // Internal so LP-fidelity readers can identify a text run by the SAME size expression
    // the draw calls use (e.g. custom text at FontSize * 0.6), instead of a second literal.
    internal const double FontSize = 4.0;
    private static readonly double OssiaScale = EngravingDefaults.OssiaScale; // magstep(-3), shared with the layouter

    /// <summary>The character the score's music font draws <paramref name="glyph"/> with — what
    /// a draw site hands <see cref="IDrawingContext.DrawGlyph"/> (docs/smufl-design.md §6 ①).</summary>
    private static char Music(MusicGlyph glyph) => MusicFont.Current.Codepoint(glyph);

    /// <summary>The ink recorder of the last page rendered with one on this thread — for a
    /// probe or a test that asks what stood in a memo's way. Null until a page with memos
    /// is drawn for a backend that shows the editor's marks.</summary>
    [ThreadStatic]
    internal static InkRecorder? LastInkRecorder;

    public static void RenderTo(
        MultiStaffScore score, ScoreLayout layout, IDocumentContext doc,
        bool resolveDataPos = false, SvgSystemFragmentCache? fragments = null)
    {
        // The score's line thicknesses and stem length (`lysc --set Stem.thickness=…`): the
        // renderer draws with the style the layout reserved with.
        using var style = LilySharp.Core.Svg.EngravingStyle.Use(score.Paper.Style);
        // …and the music font the layout reserved with: the renderer draws the same glyphs
        // from the same font (docs/smufl-design.md §6 ② ⒝).
        using var music = MusicFont.Use(MusicFonts.Of(score.Fonts));
        // F3/B: a layout built from THIS score by a caller with NO SESSION behind it
        // already bakes the correct data-pos, so resolution is a no-op there and the full
        // path (SvgGenerator.Generate) skips it. A session's layout is a different animal:
        // IncrementalCompiler passes true on EVERY render, because LayoutEngine builds
        // through the per-system memo and can splice in annotation layouts computed at an
        // earlier edit (the load-bearing remark is at IncrementalCompiler's call site).
        // ⚠️ THE OLD WORDING HERE — "only a REUSED (cached, whole-layout) layout carries
        // stale offsets" — was this defect's cover story, not a description of the code.
        if (resolveDataPos)
            layout = ResolveDataPos(layout, score);
        // ⒭ per-system SVG fragment memo (HANDOFF §1 ▶): SVG-document sessions only —
        // every other backend (PDF/PNG, the recording contexts) draws live, unchanged.
        // The memo short-circuits the per-system loop below; the loop body stays the
        // one implementation (§2A: a replay is a recorded PREVIOUS run of it).
        // The score's `font` directive, handed to the document BEFORE the first page: it is
        // what every DrawText's TextRole resolves against, and the backends build their
        // page contexts from it. One assignment, in the one place holding both the score
        // and the document. ⚠️ Before 2026-08-18 this was a DECORATOR that rewrote generic
        // families on their way out, which could not tell a title from a tab fret number
        // and restyled both; see IDrawingContext.DrawText.
        doc.Fonts = score.Fonts;
        var fragHost = fragments != null ? doc as SvgDocumentContext : null;
        if (fragHost != null)
            fragments!.PrepareRender(score, layout);
        var options = layout.Options;
        var resolver = layout.GrobPropertyResolver;
        // Items participating in a beam — DrawNote/DrawChord skip stem & flag for these,
        // because DrawBeams will draw the beam-aware stem instead (lily/stem.cc — a beamed
        // stem's end is computed by the beam layout).
        var beamedItems = BuildBeamedItemsSet(layout);
        // Ossia staves: their annotations (dynamics / scripts) shrink with the
        // notation, like every grob the magnified staff owns in LP
        // (ly/music-functions-init.ly magnifyStaff scales fontSize).
        var ossiaStaves = new HashSet<int>();
        foreach (var (_, st, gi) in score.EnumerateStaves())
            if (st.IsOssia)
                ossiaStaves.Add(gi);
        // ⒭ overlay fragment: bucket the fingerings per page ONCE — the old per-page
        // filter over the whole array was O(pages × fingerings) and measured as the
        // drawer's dominant term (session 160).
        var fingeringsByPage = GroupFingeringsByPage(layout);
        var barNumbers = PrintedBarNumbers(score);
        var sectionLabels = score.PrimaryContentStaff.PrimaryVoice.Measures.Select(m => m.SectionLabel).ToArray();
        var playedSections = PlayedSections(score, sectionLabels.Length);
        var barStarts = BarStartPositions(score);
        // The chords rows' symbols by bar, ONCE (the fingerings' reason above): each system's
        // box asked the whole array for its own.
        var rowChords = RowChordsByMeasure(layout.ChordNameLayouts);
        bool recordInk = HasTodoMemos(score);
        bool firstPage = true;
        int pageIndex = -1;
        foreach (var page in layout.Pages)
        {
            pageIndex++;
            // Internal layout/geometry is device Y-down; the single conversion to the
            // device output happens here, in the Y-flip decorator wrapping the page
            // context. Every primitive Y handed to `gc` below is page Y-up
            // (page-bottom origin) and the decorator maps it to device.
            var device = doc.BeginPage(page.Width, page.Height);
            // The editor's memos are set where nothing else is drawn, so a page that has one
            // records its ink as it goes (InkRecorder round the device) and draws every
            // system live — a replayed fragment writes text, not primitives. Only where the
            // backend shows the editor's marks: an export records nothing.
            InkRecorder? ink = null;
            if (device.DrawsEditorMarks && recordInk)
            {
                ink = new InkRecorder(device, score.TextMetrics, page.Width, page.Height, options.MarginLeft);
                device = ink;
                LastInkRecorder = ink;
            }
            var pageFragHost = ink == null ? fragHost : null;
            IDrawingContext gc = new YFlipDrawingContext(device, page.Height);
            // LILYPOND-REF: lily/page-layout-problem.cc:434 — header at MarginTop;
            // SystemLayout.Y already includes MarginTop, so apply MarginLeft only.
            // The title/composer header belongs to the FIRST page only (later
            // pages reserve no header height, so re-printing it overlapped the
            // top system).
            // The text after the last system stands on the page that HOLDS it — the last,
            // whichever that is. It was drawn inside DrawHeader, so only where the last page
            // was also the first: a score of two pages or more printed its closing text on no
            // page and said nothing (grammar evaluation 4, 2026-11-13; the layout had placed
            // it). Before the header, as it was drawn there: a one-page file is the same bytes.
            if (page.EndText is { } endText)
                DrawProse(score, endText, page.EndTextY, page, options, gc);
            if (firstPage)
                DrawHeader(score, page, options, gc);
            firstPage = false;
            DrawPageNumber(score, page, pageIndex, options, gc);
            // The copyright line, on the page that carries it (the first).
            DrawFooter(page, options, gc);
            var marginScope = options.MarginLeft != 0
                ? gc.BeginGroup(DrawingTransform.Translate(options.MarginLeft, 0))
                : null;
            try
            {
                // Each system in a labeled group of its own, and the page's overlays below
                // in one more (interactive SVG only — IDrawingContext.BeginLabeledGroup):
                // the preview swaps the one group an edit changed instead of the page.
                // The group sits OUTSIDE the fragment memo's capture, so a replayed system
                // and a drawn one are wrapped alike.
                //
                // And, where the document asks for it (IDocumentContext.SystemLocalFrames —
                // the interactive preview), each system is drawn in its OWN frame: a flip
                // context of its own whose base is 0 and a SystemLayout whose top is at
                // Y-up 0, so every device Y DrawSystem emits is exactly the distance below
                // the system's top (0 − (0 − d) = d, no page height in the arithmetic),
                // and a DEVICE-space translate group — also outside the capture — carries
                // it to where it sits. DrawSystem derives every Y it draws from system.Y
                // (StaffTopYUp / FindStaffYInSystem / SystemTopYUp) and the flip base it is
                // handed, and nothing else about the page, so the two spellings draw the
                // same picture; the ossia groups' own flip-conjugated transforms are
                // written against that same base and compose with this one the way they
                // compose with the margin's. What differs is the TEXT: a system that moved
                // down the page — or onto a page of another height — is the same bytes
                // under a new transform, so the fragment memo replays it (the geometry
                // fold sees Y = 0 and page height 0 on every system) and the preview
                // re-attributes the group instead of parsing it again.
                // ⚠️ The first spelling of this (2026-09-04, earlier the same day) drew
                // with Y = page.Height against the page's own flip base, which put the
                // page height into every emitted Y's arithmetic and into the fragment key:
                // a book whose page grows with its music (every test fixture) declined
                // every fragment the moment a system was added.
                bool localFrames = doc.SystemLocalFrames;
                foreach (var system in page.Systems)
                {
                    using var systemGroup = gc.BeginLabeledGroup("system");
                    IDrawingContext systemGc = gc;
                    var drawn = system;
                    double flipBase = page.Height;
                    IDisposable? localFrame = null;
                    if (localFrames)
                    {
                        // Device space: the frame's origin is the system's top, which sits
                        // page.Height − system.Y below the page's top (system.Y is Y-up).
                        localFrame = device.BeginGroup(DrawingTransform.Translate(0, page.Height - system.Y));
                        systemGc = new YFlipDrawingContext(device, 0);
                        drawn = system with { Y = 0 };
                        flipBase = 0;
                    }
                    try
                    {
                        if (pageFragHost == null || !fragments!.TryReplay(score, drawn, pageFragHost, flipBase))
                            using (pageFragHost != null
                                ? fragments!.BeginCapture(score, drawn, pageFragHost, flipBase)
                                : null)
                                DrawSystem(score, layout, drawn, resolver, beamedItems, systemGc, flipBase);
                        // OUTSIDE the capture: a replayed system stands at other bar numbers
                        // once a bar is added before it, and its boxes must say so.
                        DrawBarBoxes(drawn, barNumbers, sectionLabels, playedSections, barStarts, systemGc, score.TextMetrics, rowChords);
                    }
                    finally
                    {
                        localFrame?.Dispose();
                    }
                }
                using var overlayGroup = gc.BeginLabeledGroup("overlay");
                // Page-level overlays that span systems. The Y-anchor map is
                // built from THIS page's systems only: system Y is page-local
                // (each page restarts at MarginTop), so every overlay whose
                // measure lives on another page must be skipped on this one —
                // drawing it here would overprint this page's music at the
                // other page's local Y. Each drawer treats a missing measure
                // key as "not on this page".
                var measureToSystemTopYUp = BuildMeasureToSystemTopYUp(page);
                var measureToSystem = BuildMeasureToSystem(page);
                var os = new OssiaShrink(ossiaStaves, measureToSystem);
                // The overlays too are drawn live on a page with memos (pageFragHost): a replayed
                // fragment writes text past the ink recorder, so the memos' search saw no tempo,
                // no mark, no tie there and set a memo over them — on the SECOND render only, the
                // first having nothing to replay (owner's report 2026-10-27, tempo-todo.lys: "after
                // Ctrl+S the memo drops onto the tempo").
                DrawTies(layout, measureToSystemTopYUp, os, gc, pageFragHost, fragments, pageIndex, page);
                DrawSlurs(layout, measureToSystemTopYUp, os, gc, pageFragHost, fragments, pageIndex, page);
                DrawDynamics(score.TextMetrics, layout, measureToSystemTopYUp, os, gc);
                DrawArticulations(score.TextMetrics, layout, measureToSystemTopYUp, os, gc, pageFragHost, fragments, pageIndex, page);
                DrawLyrics(score.TextMetrics, layout, measureToSystemTopYUp, gc);
                DrawHairpins(layout, measureToSystemTopYUp, os, gc);
                DrawOttavaBrackets(score.TextMetrics, layout, measureToSystemTopYUp, os, gc);
                DrawVoltaBrackets(score.TextMetrics, layout, measureToSystemTopYUp, gc);
                DrawTupletBrackets(score.TextMetrics, layout, measureToSystemTopYUp, os, gc);
                DrawTrillSpanners(layout, measureToSystemTopYUp, os, gc);
                DrawGlissandos(layout, measureToSystemTopYUp, os, gc);
                DrawArpeggios(layout, measureToSystemTopYUp, os, gc);
                DrawGraceNotes(score.TextMetrics, layout, measureToSystemTopYUp, os, gc, page.Height);
                DrawChordNames(score.TextMetrics, layout, measureToSystemTopYUp, gc);
                DrawFiguredBass(score.TextMetrics, layout, measureToSystemTopYUp, os, gc);
                DrawPercentRepeats(layout, measureToSystemTopYUp, os, gc, pageFragHost, fragments, pageIndex, page, score.TextMetrics);
                DrawBarNumbers(score.TextMetrics, layout, measureToSystemTopYUp, gc, pageFragHost, fragments, pageIndex, page);
                DrawStanzaNumbers(score.TextMetrics, layout, measureToSystemTopYUp, gc);
                DrawFingerings(score.TextMetrics, fingeringsByPage?[pageIndex], os, gc,
                    pageFragHost, fragments, pageIndex, page);
                DrawMusicMarks(score.TextMetrics, layout, measureToSystemTopYUp, os, gc, pageFragHost, fragments, pageIndex, page);
                DrawCustomTexts(score.TextMetrics, layout, measureToSystemTopYUp, os, gc);
                DrawTextSpanners(score.TextMetrics, layout, measureToSystemTopYUp, os, gc);
                DrawPedalBrackets(layout, measureToSystemTopYUp, gc);
                DrawMultiMeasureRests(score, layout, measureToSystemTopYUp, gc);
                DrawTieVariants(layout, measureToSystemTopYUp, os, gc);
                DrawLyricHyphens(layout, measureToSystemTopYUp, gc);
                DrawPartCombine(score.TextMetrics, layout, measureToSystemTopYUp, gc);
                // LAST, over everything: the editor's red ink (the interactive SVG alone draws it).
                DrawTodoMarks(score, layout, measureToSystemTopYUp, measureToSystem, ink, os, gc);
            }
            finally
            {
                marginScope?.Dispose();
            }
            doc.EndPage();
        }
        GiveBeamedItems(beamedItems);
    }

    /// <summary>The number the page prints for each measure, by measure index — the bar
    /// number engraver's own count (<see cref="BarNumberEngraver.NumberMeasures"/>, a leading
    /// pickup being bar 0), so a box and the printed number never disagree.</summary>
    private static ImmutableArray<int> PrintedBarNumbers(MultiStaffScore score)
    {
        var measures = score.PrimaryContentStaff.PrimaryVoice.Measures;
        return measures.IsDefaultOrEmpty
            ? ImmutableArray<int>.Empty
            : BarNumberEngraver.NumberMeasures(measures, measures[0].IsPickup ? -1 : 0);
    }

    /// <summary>The section each measure is played in, by measure index — the plays the collector
    /// stamps (<see cref="LilySharp.Core.Svg.Collector.SectionPlays"/>: a play from its first timed item to the next
    /// play's), whether the form shows its label or not; null where the score plays fewer than two.
    /// The preview's Join Sections reads it off the bar boxes (data-sn).</summary>
    private static string?[]? PlayedSections(MultiStaffScore score, int measures)
    {
        if (LilySharp.Core.Svg.Collector.SectionPlays.For(score) is not { } plays)
            return null;
        var names = new string?[measures];
        for (int p = 0; p < plays.Count; p++)
        {
            int to = p + 1 < plays.Count ? plays.StartOf(p + 1) : measures;
            for (int m = Math.Max(0, plays.StartOf(p)); m < to && m < measures; m++)
                names[m] = plays.NameOf(p);
        }
        return names;
    }

    /// <summary>Where one staff's bar is written: <see cref="Start"/> its first note, rest or chord
    /// (a click on the bar goes there), <see cref="From"/>..<see cref="To"/> the stretch of text it
    /// is written in (the editor's caret in it lights the bar): from the first note any voice
    /// writes to the bar line that closes it (<see cref="Measure.SourceEnd"/>), or its last note.
    /// Not from <see cref="Measure.SourceStart"/>: a section's first bar has the section's start
    /// there (0 for the first), and the first bar after a section the bar line closing the one
    /// before it — across every other part's text in between.</summary>
    private readonly record struct BarSource(int Start, int From, int To);

    /// <summary>Per staff (the <c>EnumerateStaves</c> index), per measure index, where the bar's
    /// music is written (<see cref="BarSource"/>): the first note, rest or chord of its first voice
    /// that has one, a spacer only when nothing else is there; Start is
    /// <see cref="MusicItem.NoSourcePosition"/> where the bar holds none (a lyrics or chords row).
    /// Not <see cref="Measure.SourceStart"/> for the start: that is the barline BEFORE the bar, and
    /// a section's first bar has the section's own start.</summary>
    private static BarSource[][] BarStartPositions(MultiStaffScore score)
    {
        var starts = new List<BarSource[]>();
        foreach (var (_, staff, _) in score.EnumerateStaves())
        {
            int n = staff.Voices.IsDefaultOrEmpty ? 0 : staff.Voices.Max(v => v.Measures.Length);
            var row = new BarSource[n];
            for (int m = 0; m < n; m++)
            {
                int best = MusicItem.NoSourcePosition, spacer = MusicItem.NoSourcePosition;
                int first = int.MaxValue, last = -1;
                foreach (var voice in staff.Voices)
                    if (m < voice.Measures.Length)
                        foreach (var item in voice.Measures[m].Items)
                            if (item is NoteItem or RestItem or ChordItem && item.SourcePosition > 0)
                            {
                                first = Math.Min(first, item.SourcePosition);
                                last = Math.Max(last, item.SourcePosition);
                            }
                foreach (var voice in staff.Voices)
                {
                    if (m >= voice.Measures.Length)
                        continue;
                    foreach (var item in voice.Measures[m].Items)
                    {
                        if (item is not (NoteItem or RestItem or ChordItem) || item.SourcePosition <= 0)
                            continue;
                        if (item is RestItem { IsSpacer: true })
                        {
                            if (spacer < 0)
                                spacer = item.SourcePosition;
                            continue;
                        }
                        best = item.SourcePosition;
                        break;
                    }
                    if (best >= 0)
                        break;
                }
                var measures = staff.PrimaryVoice.Measures;
                int to = Math.Max(last, m < measures.Length ? measures[m].SourceEnd : 0);
                // A bar whose items are written elsewhere — a drum chart of phrase words, its hits
                // in the phrase bodies — is written where its chart is (Measure.WrittenStart): the
                // click goes there and the stretch is the chart's, not from the bodies at the top of
                // the file down to the bar line (owner's report 2026-11-01: every Dr bar lit).
                // A bar a part does not write yet — padded to the section's length — is written at
                // the end of the part's block there (owner's request 2026-11-20): the click goes
                // where its notes are to be typed, and its stretch is that one place.
                // A bar of a phrase called by name (`riff |`, `beatA |`) is written at the reference
                // (MeasureBuilder.CallSite): a bar of a longer phrase but its last closes inside the
                // body, so its stretch is the reference's first character — the caret on the name
                // lights every bar the phrase plays there. A bar not written yet keeps no stretch.
                if (last >= 0 && m < measures.Length && measures[m].WrittenStart is >= 0 and var written)
                {
                    bool sounds = best >= 0;
                    (best, first) = (written, written);
                    to = Math.Max(to, sounds ? written + 1 : written);
                }
                row[m] = last < 0
                    ? new BarSource(best >= 0 ? best : spacer, 0, 0)
                    : new BarSource(best >= 0 ? best : spacer, first, to);
            }
            starts.Add(row);
        }
        return starts.ToArray();
    }

    /// <summary>One <see cref="IDrawingContext.DrawBarBox"/> per bar of the system: the bar's
    /// own X range, from the top line of the system's highest shown staff to the bottom line
    /// of its lowest — and one <see cref="IDrawingContext.DrawBarStaffBox"/> per bar per shown
    /// staff, carrying where that staff's bar is written (a click on the bar goes there).</summary>
    /// <remarks>
    /// A chords ROW's box stands where its symbols are, not on the row's band: the band is the
    /// room the layout reserves (<c>ChordNameEngraver.ChordRowTextBaseline</c> — its top, the
    /// symbols' baseline below it), and on a chords-only sheet the baseline is 2.9 under a band
    /// 2.5 tall, so the box the preview lights on a hover stood above the names with their
    /// lower half outside it (owner's report 2026-11-16). The box spans the ink of the row's
    /// symbols in this system (<c>ChordNameEngraver.SymbolInk</c>, the raised run and the
    /// accidentals with it), one height for the whole row, with <see cref="RowBoxPad"/> round it.
    /// </remarks>
    private static void DrawBarBoxes(SystemLayout system, ImmutableArray<int> barNumbers, string?[] sectionLabels,
        string?[]? playedSections, BarSource[][] barStarts, IDrawingContext gc,
        ScoreTextMetrics fonts, Dictionary<int, List<ChordNameLayout>>? rowChords)
    {
        if (system.StaffGroups.IsDefaultOrEmpty)
            return;
        var rowInk = ChordRowInk(system, fonts, rowChords);
        double top = double.NegativeInfinity, bottom = double.PositiveInfinity;
        foreach (var group in system.StaffGroups)
            foreach (var staff in group.Staves)
                if (!staff.IsHidden)
                {
                    top = Math.Max(top, staff.Y);
                    bottom = Math.Min(bottom, staff.Y - staff.Height);
                }
        if (double.IsInfinity(top))
            return;
        foreach (var measure in system.Measures)
        {
            if (measure.MeasureIndex < 0 || measure.Width <= 0)
                continue;
            if (measure.MeasureIndex < barNumbers.Length)
                gc.DrawBarBox(barNumbers[measure.MeasureIndex], measure.X, system.Y + top,
                    measure.Width, top - bottom, measure.MeasureIndex,
                    measure.MeasureIndex < sectionLabels.Length ? sectionLabels[measure.MeasureIndex] : null,
                    playedSections != null && measure.MeasureIndex < playedSections.Length ? playedSections[measure.MeasureIndex] : null);
            foreach (var group in system.StaffGroups)
                foreach (var staff in group.Staves)
                {
                    if (staff.IsHidden || staff.StaffIndex < 0 || staff.StaffIndex >= barStarts.Length)
                        continue;
                    var row = barStarts[staff.StaffIndex];
                    if (measure.MeasureIndex >= row.Length || row[measure.MeasureIndex].Start < 0)
                        continue;
                    var at = row[measure.MeasureIndex];
                    if (staff.IsTextRow && rowInk.TryGetValue(staff.StaffIndex, out var ink))
                        gc.DrawBarStaffBox(at.Start, at.From, at.To, measure.X, system.Y + ink.Top + RowBoxPad,
                            measure.Width, ink.Top - ink.Bottom + 2 * RowBoxPad, row: true);
                    else
                        gc.DrawBarStaffBox(at.Start, at.From, at.To, measure.X, system.Y + staff.Y, measure.Width, staff.Height,
                            row: staff.IsTextRow);
                }
        }
    }

    /// <summary>The room a chords row's box leaves round its symbols' ink, in staff spaces.</summary>
    private const double RowBoxPad = 0.3;

    /// <summary>Each chords row's symbols' ink in this system, Y-up from the system top: the
    /// lowest bottom and the highest top of the symbols printed on the row's line.</summary>
    /// <remarks>
    /// Read off <paramref name="rowChords"/> (<see cref="RowChordsByMeasure"/>), the system's own
    /// bars' symbols. It used to walk every chord name of the score for each system — systems ×
    /// chord names on every keystroke, a book with no chords row included (review of session 1291).
    /// </remarks>
    private static Dictionary<int, (double Bottom, double Top)> ChordRowInk(SystemLayout system,
        ScoreTextMetrics fonts, Dictionary<int, List<ChordNameLayout>>? rowChords)
    {
        if (rowChords == null)
            return NoRowInk;
        var ink = new Dictionary<int, (double Bottom, double Top)>();
        foreach (var m in system.Measures)
        {
            // (a bar listed twice changes nothing: the ink is a lowest and a highest)
            if (!rowChords.TryGetValue(m.MeasureIndex, out var chords))
                continue;
            foreach (var c in chords)
            {
                var (bottom, top) = ChordNameEngraver.SymbolInk(fonts, c);
                (double b, double t) = (c.YUp + bottom, c.YUp + top);
                ink[c.RowStaffIndex] = ink.TryGetValue(c.RowStaffIndex, out var cur)
                    ? (Math.Min(cur.Bottom, b), Math.Max(cur.Top, t)) : (b, t);
            }
        }
        return ink;
    }

    /// <summary>The ink of a score with no chords row: none. Never written to.</summary>
    private static readonly Dictionary<int, (double Bottom, double Top)> NoRowInk = new();

    /// <summary>The chords rows' printed symbols by the bar each stands in, for
    /// <see cref="ChordRowInk"/>; null when the score has none (no chords row, or only chord
    /// names over a staff).</summary>
    internal static Dictionary<int, List<ChordNameLayout>>? RowChordsByMeasure(ImmutableArray<ChordNameLayout> chordNames)
    {
        if (chordNames.IsDefaultOrEmpty)
            return null;
        Dictionary<int, List<ChordNameLayout>>? byMeasure = null;
        foreach (var c in chordNames)
        {
            if (c.RowStaffIndex < 0 || string.IsNullOrEmpty(c.ChordText))
                continue;
            byMeasure ??= new();
            if (!byMeasure.TryGetValue(c.MeasureIndex, out var list))
                byMeasure[c.MeasureIndex] = list = new();
            list.Add(c);
        }
        return byMeasure;
    }

    // ---------- Header ----------

    // The book title, drawn where the page's chain put its column: the title's baseline
    // and the composer's are HeaderBand's, below the column's top (PageLayout.HeaderTop),
    // which top-markup-spacing solved with the rest of the page. Sizes and faces are
    // bookTitleMarkup's (ly/titling-init.ly:68-97): \huge \larger \larger \bold for the
    // title on its own \fill-line (centred), the composer at text size, upright, at the
    // right end of the poet/instrument/composer line.
    // ★ THE BASELINE WAS AT THE MARGIN until session 336 — the title's ascender stood in
    // the top margin and the composer sat TitleFontSize under it in italics; LilyPond's
    // column starts 4 ss below the margin and its composer is not italic
    // (audit/lp-geometry titled-page.ly, page.titled.first-staff-refpoint).
    /// <summary>
    /// Where a system's staff lines END, in the content frame (the margin translate is
    /// outside it): the final barline's right edge, and past it the end-of-line courtesy
    /// suffix — key and meter on a notation staff, the meter alone on a tab staff.
    /// </summary>
    /// <remarks>
    /// Staff lines end exactly at the final barline (the last measure's right edge), so
    /// the staff never overshoots a ragged system nor falls short of a justified one
    /// (<c>system.Width</c> is the target width, not the drawn content). An end-of-line
    /// courtesy key signature — and the courtesy meter after it — sit ON the staff after
    /// the final barline, so the staff lines extend over the reserved suffix. A tab staff
    /// prints no courtesy KEY (it has no Key_engraver in either mode) but does print the
    /// courtesy METER when it engraves one, so its string lines extend over that alone —
    /// measured off the bar line, not off a key that is not there.
    /// ONE HOME: the draw reads it for the lines, and the snippet page
    /// (<see cref="LilySharp.Core.Svg.Layout.LayoutOptions.CropWidth"/>) reads it for its width, so the
    /// paper cannot end short of the ink.
    /// </remarks>
    internal static (double BarlineRight, double NotationRight, double TabRight) StaffRightEdges(
        MultiStaffScore score, SystemLayout system)
    {
        double staffRight = system.Measures.Length > 0
            ? system.Measures[^1].X + system.Measures[^1].Width
            : system.Width;
        double notationStaffRight = staffRight;
        double tabStaffRight = staffRight;
        if (system.Measures.Length > 0)
        {
            // The whole group, every staff's columns (SpacingRules.LineEndCourtesy) — the width
            // the layout reserved, so the lines end where the room does.
            notationStaffRight += LineEndCourtesyOf(score, system).Width;
            // …and a tab's string lines run on to the SYSTEM's end, whether or not the tab
            // draws anything there: every staff's StaffSymbol spans the system to its last
            // (breakable) column, whose width is the widest staff's suffix. MEASURED, 2.26.0
            // (the twin of ABC.lys "both", bar 36): a numbers-only tab under a notation
            // staff's courtesy `C` prints no meter, and its lines still end with the notation
            // staff's; Lily# stopped them at the bar line.
            // LILYPOND-REF: lily/staff-symbol-engraver.cc — the StaffSymbol spanner ends at
            //   the system's last column (its right bound), not at the last bar line.
            tabStaffRight = Math.Max(tabStaffRight, notationStaffRight);
        }
        return (staffRight, notationStaffRight, tabStaffRight);
    }

    /// <summary>The end-of-line courtesy group of <paramref name="system"/> — the columns every
    /// staff's members stand in (SpacingRules.LineEndCourtesy), with the meter the primary staff's
    /// next line opens with.</summary>
    internal static SpacingRules.LineEndCourtesyColumns LineEndCourtesyOf(MultiStaffScore score, SystemLayout system)
        => system.Measures.Length == 0
            ? default
            : SpacingRules.LineEndCourtesy(score, system.Measures[^1].MeasureIndex + 1,
                GetSystemEndTimeChange(score.PrimaryContentStaff, system));

    /// <summary>
    /// A fenced text (docs/markdown-text-design.md): each line from the left margin — or
    /// from where its shape puts it (<c>xMargin</c>, <c>center</c>; ProseLine.Left) — its
    /// pieces in their own weight and slant, about the reference point the page solved —
    /// <paramref name="referenceY"/> below the page's top edge, the first line's baseline;
    /// a list item's marker before its first line; and a boxed text's frame around them.
    /// </summary>
    private static void DrawProse(
        MultiStaffScore score, ProseBand place, double referenceY, PageLayout page,
        LayoutOptions options, IDrawingContext gc)
    {
        // Each block of the place — a fence with a shape of its own (grammar evaluation 4,
        // 2026-11-13) — about its own reference point; a text of one block is itself.
        foreach (var (block, offset) in place.Blocks)
            DrawProseBlock(score, block, referenceY + offset, page, options, gc);
    }

    /// <summary>One block of a fenced text: its frame, its markers and its lines.</summary>
    private static void DrawProseBlock(
        MultiStaffScore score, ProseBand band, double referenceY, PageLayout page,
        LayoutOptions options, IDrawingContext gc)
    {
        var fonts = score.TextMetrics;
        double em = ProseBand.Em(fonts);
        using (SourceScope(gc, band.Position))
        {
            if (band.Frame is { } frame)
            {
                // Four filled rules inside the outer edge, as LilyPond's box-stencil lays them
                // (scm/stencil.scm): the two long ones the frame's whole width, the two
                // upright ones between them.
                double t = frame.Thickness;
                double x0 = options.MarginLeft + frame.Left, x1 = options.MarginLeft + frame.Right;
                // (The band reaches the text's margin — yMargin, or ProseBand.DefaultMargin —
                // past the rule above and below: the white the page keeps around a frame.)
                double top = page.Height - (referenceY - band.Up + band.MarginTop);
                double bottom = page.Height - (referenceY + band.Down - band.MarginBottom);
                gc.DrawRectangle(x0, top, x1 - x0, t, fill: Color.Black);
                gc.DrawRectangle(x0, bottom + t, x1 - x0, t, fill: Color.Black);
                gc.DrawRectangle(x0, top - t, t, top - bottom - 2 * t, fill: Color.Black);
                gc.DrawRectangle(x1 - t, top - t, t, top - bottom - 2 * t, fill: Color.Black);
            }
            foreach (var line in band.Lines)
            {
                double y = page.Height - (referenceY + line.Baseline);
                // A list item's marker hangs in the indent, at the text's own size.
                if (line.Marker is { } marker)
                    gc.DrawText(marker.Text, options.MarginLeft + line.Left + marker.X, y, em,
                        TextRole.Markdown, ProseBand.StyleOf(fonts, marker.Style), TextAnchor.Start);
                // (A heading's line is larger; its pieces are already bold.)
                foreach (var piece in line.Pieces)
                {
                    // The spaces between two pieces are a piece of their own (ProseBand.Break's
                    // Flush) and nothing to draw: the next piece stands where the layout put it.
                    if (string.IsNullOrWhiteSpace(piece.Text))
                        continue;
                    var style = ProseBand.StyleOf(fonts, piece.Style);
                    double size = em * line.Scale;
                    // A character the text's face lacks stands in a cell of one em
                    // (ProseBand.Break), drawn by whatever face the machine has for it. That
                    // face's own advance is not the cell's — a face with narrow kana left each
                    // glyph at its cell's left edge, so the white fell unevenly after it
                    // (seen 2026-11-13: "こ と ば を 大切に"). Set in the MIDDLE of its cell the
                    // characters stand at one pitch whatever the face.
                    // …and so does a character that is no wide one — a flat sign in a chord's
                    // name — in the room the face's own measure gives it (ProseBand.Break's Parts).
                    bool cell = piece.Text.Length is 1 or 2 && char.ConvertToUtf32(piece.Text, 0) is var cp
                        && char.ConvertFromUtf32(cp).Length == piece.Text.Length
                        && !fonts.Spells(piece.Text, size, TextRole.Markdown, style);
                    if (cell)
                    {
                        double room = LilySharp.Core.Rendering.Prose.IsWide(piece.Text[0])
                            ? size : fonts.Advance(piece.Text, size, TextRole.Markdown, style);
                        gc.DrawText(piece.Text, options.MarginLeft + line.Left + piece.X + room / 2, y, size,
                            TextRole.Markdown, style, TextAnchor.Middle);
                    }
                    else
                        gc.DrawText(piece.Text, options.MarginLeft + line.Left + piece.X, y, size,
                            TextRole.Markdown, style, TextAnchor.Start);
                }
            }
        }
    }

    private static void DrawHeader(
        MultiStaffScore score, PageLayout page, LayoutOptions options, IDrawingContext gc)
    {
        if (page.Header is not { } band)
            return;
        if (band.Text is { } headerText)
            DrawProse(score, headerText, page.HeaderTextY, page, options, gc);
        // Baselines accumulate DOWN the device; each is emitted in the page's Y-up frame
        // (page-bottom origin): the flipping context turns page.Height − y back into it.
        double top = page.HeaderTop;
        // Sizes and styles through the score's plan — the same calls HeaderBand.Build made
        // when it stacked the column, so a `fonts { title step +2 }` moves the reserved
        // band and the drawn string together.
        var fonts = score.TextMetrics;
        // A header line written as Markdown (owner's decision 2026-11-13) is drawn in its row
        // in place of the plain string, which then serves only what is not the page.
        if (band.TitleText is { } titleText && band.TitleBaseline is { } titleTextBaseline)
            DrawHeaderLine(titleText, page.Width / 2, top + titleTextBaseline, page, gc);
        else if (score.Title is { } title && band.TitleBaseline is { } titleBaseline)
        {
            double centerX = page.Width / 2;
            using (SourceScope(gc, score.Header.Title))
                gc.DrawText(title, centerX, page.Height - (top + titleBaseline),
                    HeaderBand.TitleEm(fonts), TextRole.Title, HeaderBand.TitleStyle(fonts), TextAnchor.Middle);
        }
        if (band.SubtitleText is { } subtitleText && band.SubtitleBaseline is { } subtitleTextBaseline)
            DrawHeaderLine(subtitleText, page.Width / 2, top + subtitleTextBaseline, page, gc);
        else if (score.Subtitle is { } subtitle && band.SubtitleBaseline is { } subtitleBaseline)
        {
            double centerX = page.Width / 2;
            using (SourceScope(gc, score.Header.Subtitle))
                gc.DrawText(subtitle, centerX, page.Height - (top + subtitleBaseline),
                    HeaderBand.SubtitleEm(fonts), TextRole.Subtitle, HeaderBand.SubtitleStyle(fonts), TextAnchor.Middle);
        }
        if (band.PoetText is { } poetText && band.ComposerBaseline is { } poetTextBaseline)
            DrawHeaderLine(poetText, options.MarginLeft, top + poetTextBaseline, page, gc);
        else if (score.Poet is { } poet && band.ComposerBaseline is { } poetBaseline)
        {
            // The left end of the poet / instrument / composer \fill-line: the left margin.
            double leftX = options.MarginLeft;
            using (SourceScope(gc, score.Header.Poet))
                gc.DrawText(poet, leftX, page.Height - (top + poetBaseline),
                    HeaderBand.PoetEm(fonts), TextRole.Poet, HeaderBand.PoetStyle(fonts), TextAnchor.Start);
        }
        if (band.ComposerText is { } composerText && band.ComposerBaseline is { } composerTextBaseline)
            DrawHeaderLine(composerText, page.Width - options.MarginLeft, top + composerTextBaseline, page, gc);
        else if (score.Composer is { } composer && band.ComposerBaseline is { } composerBaseline)
        {
            double rightX = page.Width - options.MarginLeft;
            using (SourceScope(gc, score.Header.Composer))
                gc.DrawText(composer, rightX, page.Height - (top + composerBaseline),
                    HeaderBand.ComposerEm(fonts), TextRole.Composer, HeaderBand.ComposerStyle(fonts), TextAnchor.End);
        }
        if (score.Instrument is { } instrument && band.ComposerBaseline is { } instrumentBaseline)
        {
            // The middle of the poet / instrument / composer \fill-line: "Capo 3" (2026-09-29).
            double centerX = page.Width / 2;
            gc.DrawText(instrument, centerX, page.Height - (top + instrumentBaseline),
                HeaderBand.ComposerEm(fonts), TextRole.Composer, HeaderBand.ComposerStyle(fonts), TextAnchor.Middle);
        }
        // The right end of the meter / arranger \fill-line (owner's decision 2026-11-13): the
        // right margin, as the composer's.
        if (band.Arranger is { } arranger && band.ArrangerBaseline is { } arrangerBaseline)
            DrawHeaderLine(arranger, page.Width - options.MarginLeft, top + arrangerBaseline, page, gc);
        if (band.ChordList is { } list)
        {
            // The chord list (chordList; 2026-09-29): each name in the chord symbol's own pieces
            // — the raised quality, the accidental glyphs — and its diagram by the one painter,
            // at the places HeaderBand.WithChordList reserved.
            FontStyle style = LilySharp.Core.Svg.Layout.ChordNameGlyphRun.Style(fonts);
            foreach (var cell in list.Cells)
            {
                double baseline = page.Height - (top + cell.NameBaseline);
                foreach (var piece in LilySharp.Core.Svg.Layout.ChordNameGlyphRun.Pieces(
                             fonts, cell.Entry.Text, cell.Entry.SuperFrom, cell.Entry.BracketSuperFrom))
                {
                    if (piece.IsTriangle)
                        DrawMajorSevenTriangle(gc, cell.NameX + piece.DrawX, baseline + piece.Raise,
                            LilySharp.Core.Svg.Layout.ChordNameGlyphRun.TriangleBaseOf(piece));
                    else if (piece.IsGlyph)
                        gc.DrawGlyph(piece.Glyph, cell.NameX + piece.DrawX, baseline + piece.Raise,
                            LilySharp.Core.Svg.Layout.ChordNameGlyphRun.AccidentalGlyphEm(FontSize, piece.FontSize));
                    else
                        gc.DrawText(piece.Text, cell.NameX + piece.X, baseline + piece.Raise,
                            LilySharp.Core.Svg.Layout.ChordNameGlyphRun.EmAt(piece.FontSize),
                            TextRole.ChordName, style, TextAnchor.Start, Color.Black);
                }
                if (cell.Entry.Spec is { } spec)
                    DrawFretFrame(fonts, cell.GridCentreX, page.Height - (top + cell.GridBottom), spec, gc);
            }
        }
    }

    /// <summary>
    /// One of the header lines of 2026-11-13 (HeaderLineSet) about <paramref name="anchorX"/>
    /// as it aligns — centred on it, ending at it or beginning at it — its (first) baseline
    /// <paramref name="baseline"/> below the page's top edge.
    /// </summary>
    /// <remarks>A line written as Markdown (owner's decision 2026-11-13) is drawn line by line,
    /// each aligned by its own width, a piece at a time from the line's left edge — the x the
    /// layout measured, as the page text's pieces are (ProseBand).</remarks>
    private static void DrawHeaderLine(
        HeaderLineSet line, double anchorX, double baseline, PageLayout page, IDrawingContext gc)
    {
        using (SourceScope(gc, line.Position))
        {
            if (!line.IsMarkdown)
            {
                gc.DrawText(line.Text, anchorX, page.Height - baseline, line.Em, line.Role, line.Style,
                    line.Align switch
                    {
                        HeaderAlign.Center => TextAnchor.Middle,
                        HeaderAlign.Left => TextAnchor.Start,
                        _ => TextAnchor.End,
                    });
                return;
            }
            foreach (var row in line.Lines)
            {
                double left = line.Align switch
                {
                    HeaderAlign.Center => anchorX - row.Width / 2,
                    HeaderAlign.Left => anchorX,
                    _ => anchorX - row.Width,
                };
                foreach (var piece in row.Pieces)
                    gc.DrawText(piece.Text, left + piece.X, page.Height - (baseline + row.Baseline), line.Em,
                        line.Role, piece.Style, TextAnchor.Start);
            }
        }
    }

    /// <summary>
    /// The first page's footer: the copyright line, centred, the lowest of its ink on the
    /// bottom margin (owner's decision 2026-11-13).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/titling-init.ly oddFooterMarkup, lines 124-135 — a \column of two
    ///   \fill-line rows, the first <c>\if \on-first-page-of-part \fromproperty
    ///   #'header:copyright</c> (one markup in a \fill-line is centred), the second the
    ///   tagline, which Lily# does not print;
    /// LILYPOND-REF: scm/page.scm:261-270 make-page-stencil — the foot stencil is translated
    ///   so that its BOTTOM stands on the bottom margin.
    /// MEASURED 2026-11-13, LilyPond 2.26.0 (LilySharp-Lab sessions/p1226/md/header; a4, 20 pt,
    ///   the paper 169.0094 tall, its 10 mm bottom margin's edge at 163.3188): "Copyright 2026
    ///   Somebody" at 2.2000, centred (46.5032 + 26.4951 / 2 = 59.7508, the page's middle),
    ///   its baseline at 162.8656 — 6.1438 over the paper's bottom edge, its descenders' 0.4532
    ///   on the margin; in capitals (p5.ly) the baseline at 163.2858, the round letters'
    ///   0.0330 overshoot on the margin. The ink's, not the font's.
    /// </remarks>
    private static void DrawFooter(PageLayout page, LayoutOptions options, IDrawingContext gc)
    {
        if (page.Footer is not { } footer)
            return;
        // (InkBottom is about the baseline, up-positive: 0 or below.)
        double baseline = page.Height - options.MarginBottom + footer.InkBottom;
        DrawHeaderLine(footer, page.Width / 2, baseline, page, gc);
    }

    /// <summary>
    /// The page's header: its number, on every page after the first — at the right margin on
    /// an odd page and the left on an even one, the top of its ink on the top margin.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/page.scm:221-228 make-page-stencil — the header is translated so "the
    ///   top of the header just touches the top margin";
    /// LILYPOND-REF: ly/titling-init.ly:108-121 page:page-number-string — its \fill-line (the
    ///   rules are <see cref="PageNumbers"/>'). The right end is the composer's
    ///   (<c>DrawHeader</c>), the \fill-line's own edge.
    /// MEASURED (2.26.0, Lab sessions/p851/ws, test/multi-page-vertical's twin): page 2's "2" at
    ///   the left margin, page 3's "3" ending 1.2292 short of the right one, both baselines
    ///   1.5488 under the top margin. ⚠️ Lily#'s right end is the digit's ADVANCE (1.2232 for a
    ///   "3"), LilyPond's 0.006 wider — a Pango measure not ported.
    /// </remarks>
    private static void DrawPageNumber(
        MultiStaffScore score, PageLayout page, int pageIndex, LayoutOptions options, IDrawingContext gc)
    {
        if (PageNumbers.Text(pageIndex) is not { } text)
            return;
        var fonts = score.TextMetrics;
        double baseline = options.MarginTop + PageNumbers.Ink(fonts, pageIndex).Top;
        bool right = PageNumbers.AtRight(pageIndex);
        gc.DrawText(text, right ? page.Width - options.MarginLeft : options.MarginLeft,
            page.Height - baseline, PageNumbers.Em(fonts), TextRole.PageNumber,
            PageNumbers.Style(fonts), right ? TextAnchor.End : TextAnchor.Start);
    }

    /// <summary>Opens a data-pos source scope for a header grob, or a no-op scope
    /// when the offset is unknown (0). Lets the title/composer/time/key carry a
    /// data-pos for click-to-jump without sprinkling null checks at each draw.</summary>
    private static IDisposable SourceScope(IDrawingContext gc, int sourcePosition)
        => sourcePosition > 0 ? gc.Source(sourcePosition) : NullScope.Instance;

    // ---------- System ----------

    // F3/B: identify beamed notes by their POSITION (staff, voice, measure, item), not by the
    // MusicItem value. A value key includes SourcePosition, so on whole-layout reuse the
    // cached layout's beam members (built from the pre-edit score) no longer value-equal the
    // live score's notes (offsets shifted) — every beamed note would then be re-stemmed AND
    // beamed = double stems. The position key is offset-independent. The voice component keeps
    // a polyphonic staff's beams matched to the RIGHT voice (voice 2's eighths beam under it;
    // DetectBeamGroups now runs per voice) — without it a voice-1 beamed item would suppress a
    // voice-2 flag at the same (staff,measure,item) and vice versa.
    private static HashSet<(int Staff, int Voice, int Measure, int Item)> BuildBeamedItemsSet(ScoreLayout layout)
    {
        // SIZED. Every key this set takes comes from an ImmutableArray whose Length is in
        // hand before the walk: each beam's Members, and each eligible grace's column
        // indices. Unlike the measure→system maps this is an UPPER bound, not the Count —
        // the grace arm keeps only a beamed prefix of 2 or more, and the set itself
        // collapses a duplicate — so it over-sizes a little rather than resizing through
        // 3, 7, 17 ... (MEASURED, session 440: 549 keys a call, 26,588 B a keystroke,
        // 0.398% of one, thrown away growing to them).
        int keys = 0;
        foreach (var beam in layout.BeamLayouts)
            keys += beam.Group.Members.Length;
        foreach (var g in layout.GraceNoteLayouts)
            if (g.Tuning is null && !g.ColumnItemIndices.IsDefaultOrEmpty)
                keys += g.ColumnItemIndices.Length;

        var set = t_beamedItems ?? new HashSet<(int, int, int, int)>(keys);
        t_beamedItems = null;
        set.EnsureCapacity(keys);
        foreach (var beam in layout.BeamLayouts)
        {
            int staff = beam.StaffIndex < 0 ? 0 : beam.StaffIndex;
            foreach (var member in beam.Group.Members)
            {
                int measure = member.MeasureIndex >= 0 ? member.MeasureIndex : beam.Group.MeasureIndex;
                set.Add((staff, beam.Group.VoiceIndex, measure, member.ItemIndex));
            }
        }
        // A GRACE RUN'S BEAM IS STILL THE GRACE HOUSE'S, and its stems come with it — the
        // beam's PREFIX and its quant are two of the four things HANDOFF §2 U8 ⒝2 leaves
        // grace-specific, because LilyPond states both on the grace's own Beam
        // (scm/music-functions.scm:636-650: beam-thickness 0.384, length-fraction 0.8) and
        // because the prefix is a measured rule of its own — the beam covers the LEADING run
        // of head columns and stops at the first rest (scratch/p308/lp2/measurements.md).
        // Listing those columns HERE, in the one set that already means "somebody else draws
        // this stem", is what keeps the ordinary pass from drawing a second, shorter stem
        // under the beam — exactly what the set does for an ordinary beam.
        foreach (var g in layout.GraceNoteLayouts)
        {
            // A TAB grace is a bare fret number: no stem and no beam on either side.
            if (g.Tuning is not null || g.ColumnItemIndices.IsDefaultOrEmpty)
                continue;
            int beamed = GraceNoteEngraver.BeamedPrefix(g.Columns);
            if (beamed < 2) continue;      // one column is a flag, not a beam
            int staff = g.StaffIndex < 0 ? 0 : g.StaffIndex;
            for (int i = 0; i < beamed && i < g.ColumnItemIndices.Length; i++)
                set.Add((staff, g.VoiceIndex, g.MeasureIndex, g.ColumnItemIndices[i]));
        }
        return set;
    }

    /// <summary>Puts a finished render's beamed-item set back, emptied, with its capacity.</summary>
    private static void GiveBeamedItems(HashSet<(int Staff, int Voice, int Measure, int Item)> set)
    {
        set.Clear();
        t_beamedItems = set;
    }

    /// <summary>
    /// The set <see cref="BuildBeamedItemsSet"/> fills, lent from one the thread keeps between
    /// renders.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 465's census of the containers whose type arguments hold a tuple —
    /// neither earlier census walked past the paren): one set a render at 549 keys (max 2,176),
    /// 16,974 B a keystroke, every one unreachable when the render returned. It is a local of
    /// <see cref="RenderTo"/>, handed down the draw only to be asked <c>Contains</c>, so the
    /// render is finished with it at its last line — where it is given back.
    /// <para>
    /// RENTING TAKES IT OUT OF THE DRAWER (session 421's idiom): a nested render builds its own,
    /// a render that throws loses the set rather than handing a stale one on. THE CLEARING IS
    /// ON GIVE (session 456): a set parked dirty would suppress the stems and flags of notes
    /// the next render does not beam. WHAT IT RETAINS is one emptied set of value tuples at the
    /// thread's most-beamed score, pinning nothing.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static HashSet<(int Staff, int Voice, int Measure, int Item)>? t_beamedItems;

    private static void DrawSystem(
        MultiStaffScore score, ScoreLayout layout,
        SystemLayout system, GrobPropertyResolver resolver,
        HashSet<(int Staff, int Voice, int Measure, int Item)> beamedItems, IDrawingContext gc,
        double pageHeight)
    {
        bool isFirstSystem = system.SystemIndex == 0;
        double systemStartX = system.Indent;
        // The widest clef in the system: every staff's key/time signature break-aligns
        // past this SHARED column (LP's Clef break-align spans the whole system), so a
        // grand staff's bass F clef keeps the treble staff's meter aligned with it. This
        // is the same width the layout reserved (SpacingRules.MaxClefWidth), so the drawn
        // prefatory items land exactly where the first note was spaced from (ledger defect-3).
        double maxClefWidth = SpacingRules.MaxClefWidth(score);
        // Where the Clef break-align GROUP's ink starts, relative to each clef's own origin:
        // one anchor for every staff, so a system mixing a percussion clef with a pitched one
        // places both from the group and not each from itself. See ClefGroupExtent.
        double clefGroupInkLeft = SpacingRules.ClefGroupInkLeft(score);

        // Shared time-signature column. LilyPond break-aligns the TimeSignature into ONE
        // column spanning all staves (break-alignment-interface.cc:141-142,242 — the
        // KeySignature group extent is the union across staves), so a transposed part with a
        // wider key pushes the concert staff's meter to the SAME X rather than each staff
        // spacing its meter off its own key. Computed as the MAX of each staff's own would-be
        // meter X: a score whose staves share a key is byte-identical (max == each), and only
        // genuinely differing keys re-align. Uses the KEY INK width (SpacingRules
        // .KeySignatureInkWidth — the ONE model the reservation reads too), the
        // same width the layout's break-align reservation uses, so the drawn meter and the
        // reserved column coincide — one model, not two — and both match LilyPond's key→time
        // (measured off the key's ink RIGHT edge, extra-space 1.15).
        // Shared KEY column: the KeySignature break-aligns into ONE column spanning the
        // system exactly like the clef and time columns — every staff's signature starts
        // at the widest clef's right + the Clef→Key gap, INCLUDING an ossia whose first
        // appearance draws no clef of its own (its key still sits in the system column,
        // not at some LeftEdge distance — the ledger pair line-start.ossia-key-alignment
        // measured LilyPond's OKEY anchor equal to the main staff's KEY anchor).
        // LILYPOND-REF: lily/break-alignment-interface.cc:141-142 — group extent = union
        // across staves; :242 — the next column offsets from the union RIGHT.
        var (sharedKeyX, sharedTimeX) = SharedPrefixColumns(score, system, systemStartX);

        // System-start delimiters (brackets / bar lines connecting staves in a group).
        DrawSystemStartDelimiters(system, gc);

        // Instrument names within the indent area (drawn before staves so glyphs
        // overlap correctly when names are wider than the indent).
        DrawInstrumentNames(score, system, systemStartX, gc);

        var (staffRight, notationStaffRight, tabStaffRight) = StaffRightEdges(score, system);

        // Left-edge system bar + span bars through grand-staff gaps.
        DrawStaffConnectors(score, layout, system, systemStartX, gc);

        // Lead-sheet score: every row is a text row (chords and/or lyrics, no
        // notation staff). Then there are no staff barlines, so draw the measure
        // barlines on the TOP text row — the chords/lyrics read as a measure grid
        // (chords sit between the barlines, lyrics hang below). A score with any
        // real staff keeps that staff's own barlines and leaves text rows bare.
        bool leadSheet = score.IsLeadSheet;
        // Which row carries the grid — the top row, or the first LYRIC row when the sheet
        // has both kinds — is asked of the model, because the bar-number anchor asks the
        // same question and a choice with two homes is HANDOFF 5.2.1②. See
        // MultiStaffScore.GridBarlineRowIndex for the rule and its LilyPond address.
        int barlineRowIdx = score.GridBarlineRowIndex;

        // Per-staff: staff lines + prefix glyphs + notes
        foreach (var (group, staff, globalIdx) in score.EnumerateStaves())
        {
            // Hara-kiri: a staff hidden in THIS system is absent from the
            // system's staff table, and FindStaffYInSystem would fall back to
            // the system top — drawing the hidden staff's clef/rests on top of
            // the first visible staff. Skip its content entirely.
            // LILYPOND-REF: lily/hara-kiri-group-spanner.cc — suicided staves
            // print nothing for the system.
            if (!StaffPresentInSystem(system, globalIdx))
                continue;
            // Everything this iteration draws belongs to this staff (lysc boxes).
            using var staffScope = gc.Staff(globalIdx);

            // Device staff-top Y for the ossia group transform below (an inherently
            // device-frame affine): FindStaffYInSystem is now page Y-up (W2-core), so
            // reflect it back to device here. The non-ossia content path uses the Y-up
            // StaffTopYUp (localStaffY) further down.
            double staffY = pageHeight - LayoutUtilities.FindStaffYInSystem(system, globalIdx);
            bool isOssia = staff.IsOssia;

            // Independent text rows (chords / lyrics) draw no staff lines / clef /
            // notes — only their text, emitted by DrawChordNames / DrawLyrics at the row Y.
            if (staff.IsTextRow)
            {
                // Lead-sheet measure grid: the grid row's measures carry the real
                // barline types (synced from the chord/lyric source). On a LYRIC
                // row the bars run at the full staff height, like ordinary
                // barlines around the words (maintainer feedback: the short
                // ticks read as stray marks); a chords-only grid keeps the
                // short ticks the chord symbols hang on.
                // ★ ONE GRID PER SYSTEM, drawn by the FIRST grid row: its bar lines run from
                // that row's cell top down to the LAST grid row's cell bottom — a chords-only
                // sheet's second chords row stands inside the same bars (MultiStaffScore
                // .IsGridBarlineRow; owner 2026-11-01: a line's bars must not break between
                // the rows), and the meter is centred in that whole span.
                if (leadSheet && globalIdx == barlineRowIdx)
                {
                    // The grid row is "a staff with the lines removed": its
                    // barlines run the ordinary staff height — extended by one
                    // verse-spacing per extra stacked verse on a lyric row —
                    // whether the grid carries words or chord symbols.
                    // ⚠️ ONE EXTENT WITH THE ROWS' SKYLINES (2026-10-31): a lyrics row's band
                    // is MultiStaffLayouter.LyricGridBand; a chords-only grid's cell is
                    // ChordNameEngraver.GridCellHeight, which grows to enclose the line's
                    // diagrams (owner's decision A) — the same items the skylines measured —
                    // and the span is every grid row's cell of this system (GridCellSpan).
                    var (rowTopY, gridBottomY) = GridCellSpan(score, layout, system, StaffHeight);
                    double h = rowTopY - gridBottomY;
                    // The meter is centred in the grid — a cell a diagram deepened included
                    // (owner's request 2026-11-01).
                    double meterH = h;
                    // The grid OPENS each line with a bar — the staff's left-edge
                    // system bar in the grid's own cloth (user request 2026-08-20:
                    // "a bar line right before the meter"). Same X a staff's system
                    // bar takes; on the first line it stands just left of the meter
                    // (TimeX = the LeftEdge gap), on a continuation just left of the
                    // first bar's content, whose line-start floor already clears it.
                    // ⚠️ Unless the first bar OPENS WITH ITS OWN bar line (a `|:`) and
                    // nothing prefatory stands between: then the opener IS the line's
                    // bar — it sits on the left edge (LeftEdge.space-alist
                    // (staff-bar . (extra-space . 0.0)), scm/define-grobs.scm:2094), and
                    // a thin stroke under its thick one would read as a double bar.
                    bool openerOnTheEdge = system.PrefixWidth <= 0.0
                        && system.Measures.Length > 0
                        && MultiStaffLayouter.DrawnLineStartBarline(
                            staff.PrimaryVoice, system.Measures[0].MeasureIndex)
                           != BarlineType.None;
                    if (!openerOnTheEdge)
                        DrawBarline(BarlineType.Single, systemStartX, rowTopY, h, gc);
                    DrawBarlines(score, system, staff, rowTopY, layout, gc, barHeight: h);

                    // The grid row ENGRAVES the score meter at the line-start
                    // prefix — LILYSHARP-OWN, a decided divergence (user decision
                    // 2026-08-20; see SpacingRules.AnyStaffEngravesTime, whose
                    // lead-sheet clause is what books this column's width). The X
                    // is the same SolvePrefixColumns table the layout reserved
                    // from — one derivation, so the drawn meter lands where the
                    // first bar was spaced from (a lead sheet has no clef and no
                    // key, so TimeX is the LeftEdge→prefix gap alone).
                    // ⚠️ AND IT IS CENTRED ON THE BAND, NOT HUNG FROM ITS TOP (user
                    // report 2026-08-24). This passed `rowTopY`, and DrawTimeSignature
                    // drops a NOMINAL half staff (StaffMiddleLineDrop = 2.0) from
                    // whatever top line it is handed — which IS the band's centre only
                    // while the band is four staff spaces tall. A grid row is
                    // `StaffHeight + (verses-1) * LyricVerseSpacing`, so a two-verse row
                    // is 7.2 and its centre is 3.6 down: the meter sat 1.600000 above the
                    // middle of the very bars it opens, while the repeat dots beside it
                    // were centred — those were folded the same way and unfolded in
                    // session 226 (EngravingDefaults.RepeatDotHalfSpan). Same fold, one
                    // grob later.
                    // ⇒ Hand it the synthetic top line whose MIDDLE is the band's centre.
                    // That is the inversion DrawTabStaff already makes for a tab staff
                    // with no middle line of its own — StaffMiddleLineDrop's remark names
                    // it as the reason that constant exists. ⚠️ A four-space band cancels
                    // to `rowTopY` EXACTLY, so an ordinary one-verse grid does not move.
                    // ⚠️ AND NOT THE OPENING METER ON THE FIRST SYSTEM ALONE (session 783): a
                    // rows-only sheet's section header `time` reaches its bars as a
                    // TimeSignatureChangeItem (MeasureCollector.FitRowsToMusicBars), and the
                    // grid engraves it where a staff would — hoisted into the prefix when it
                    // opens a continuation line (GetSystemStartTimeChange, the column the
                    // layout booked through SolveLineStartPrefix), after the bar line mid-line
                    // (the SAME item walk a staff and a tab read, CollectStaffItems, which also
                    // owns the skip of the hoisted copy), and as the end-of-line courtesy
                    // before a line that opens with one (GetSystemEndTimeChange, the width
                    // LineEndCourtesyWidth reserved). Until then the header's 3/2 widened the
                    // bars and showed nothing.
                    double meterY = rowTopY - meterH / 2 + StaffMiddleLineDrop;
                    var startTimeChange = GetSystemStartTimeChange(staff, system);
                    var prefixMeter = isFirstSystem ? score.TimeSignature : startTimeChange?.NewTime;
                    if (prefixMeter is { SenzaMisura: false } pm)
                    {
                        var pc = BreakAlignSpacing.SolvePrefixColumns(
                            score.TextMetrics, SpacingRules.MaxClefWidth(score),
                            SpacingRules.WidestActiveKeyInk(
                                score, system.Measures.Length > 0 ? system.Measures[0].MeasureIndex : 0),
                            includeTimeSignature: true,
                            pm.NumeratorText, pm.DenominatorText,
                            leadSheetGrid: score.IsLeadSheet);
                        using (SourceScope(gc, isFirstSystem ? score.Header.Time : startTimeChange!.SourcePosition))
                            DrawTimeSignature(score.TextMetrics, pm, systemStartX + pc.TimeX, meterY, gc);
                    }
                    var rowItems = ListPool<StaffItemPlacement>.Rent();
                    CollectStaffItems(score.TextMetrics, staff.PrimaryVoice, 1, system, layout, globalIdx, rowItems);
                    foreach (var (item, _, _, itemX, _) in rowItems)
                        if (item is TimeSignatureChangeItem { Blanked: false } timeChange
                            && !timeChange.NewTime.SenzaMisura)
                            DrawTimeSignatureChange(score.TextMetrics, timeChange, itemX, meterY, gc);
                    ListPool<StaffItemPlacement>.Give(rowItems);
                    if (system.Measures.Length > 0
                        && GetSystemEndTimeChange(staff, system) is { } eolTimeChange
                        && !eolTimeChange.NewTime.SenzaMisura)
                    {
                        var lastMl = system.Measures[^1];
                        using (gc.Source(eolTimeChange.SourcePosition))
                            DrawTimeSignature(score.TextMetrics, eolTimeChange.NewTime,
                                LineEndMeterX(lastMl.X + lastMl.Width, columnX: null), meterY, gc);
                    }
                }
                continue;
            }

            // Ossia: the group transform shrinks the notation uniformly, and the
            // X-compensating wrapper puts every horizontal position back on the
            // score-wide spacing columns — so the ossia's notes align vertically
            // with the full-size staff it sits above, exactly like a magnified
            // staff in LP (one paper column per moment spans every staff).
            // LILYPOND-REF: lily/paper-column.cc, lily/spacing-spanner.cc;
            // ly/music-functions-init.ly magnifyStaff.
            // The flip decorator conjugates this group transform AND re-flips the
            // group's content by the page height. To keep BOTH the emitted <g>
            // transform and the content's local coordinates byte-identical to the
            // former device output, the group translate absorbs the scaled page
            // height and the content's local refpoint is pageHeight (so localStaffY −
            // offset flips back to the original local device offset). Deriving from
            // the decorator's conjugation: emitted device translate =
            // H − ty − scale·H must equal the original device staffY, giving
            // ty = H(1 − scale) − staffY.
            IDisposable? groupScope = isOssia
                ? gc.BeginGroup(new DrawingTransform(0, pageHeight * (1 - OssiaScale) - staffY, OssiaScale, OssiaScale))
                : null;
            IDrawingContext sgc = isOssia ? new UnscaledXDrawingContext(gc, OssiaScale) : gc;

            // Ossia fragment extent: the ossia prints ONLY over the measures
            // where it has notes — LP instantiates the ossia context just for
            // the span, so staff lines and barlines exist nowhere else
            // (NR "Ossia staves"; lily/staff-symbol-engraver.cc — the
            // StaffSymbol spanner lives exactly as long as its context).
            int fragFrom = int.MinValue, fragTo = int.MaxValue;
            // Staff lines start at the system indent (instrument names sit
            // in the clean space left of it — LP: the StaffSymbol spans the
            // system, whose left edge IS the indent).
            double lineStartX = StaffLineInkLeft(systemStartX, EngravingDefaults.StaffLineThickness),
                lineEndX = StaffLineInkRight(notationStaffRight, EngravingDefaults.StaffLineThickness);
            if (isOssia)
            {
                (fragFrom, fragTo) = OssiaFragment(staff, system);
                if (fragFrom < 0)
                {
                    groupScope?.Dispose();
                    continue; // rest-only system (hara-kiri normally hides it upstream)
                }
                foreach (var ml in system.Measures)
                {
                    // Half the line's OWN thickness: an ossia draws its lines at OssiaScale, and
                    // sgc takes page-unit X, so the page offset is scaled with the line.
                    if (ml.MeasureIndex == fragFrom)
                        lineStartX = StaffLineInkLeft(ml.X, EngravingDefaults.StaffLineThickness * OssiaScale);
                    if (ml.MeasureIndex == fragTo)
                        lineEndX = StaffLineInkRight(ml.X + ml.Width, EngravingDefaults.StaffLineThickness * OssiaScale);
                }
            }

            try
            {
                // Non-ossia: the staff's top-line Y-up (page-bottom origin). Ossia:
                // pageHeight — the content is inside the flip-conjugated group, so its
                // local refpoint is the page height (localStaffY − offset then flips,
                // via the decorator, back to the original local device offset).
                double localStaffY = isOssia ? pageHeight : LayoutUtilities.StaffTopYUp(system, globalIdx);

                // Tablature staves: string lines + TAB clef + fret numbers.
                if (staff.IsTab)
                {
                    // Measures this staff repeats under a % sign: hide their fret digits
                    // (the % replaces them), exactly as the notation staff hides its notes.
                    var tabPercentCovered = new HashSet<int>();
                    foreach (var prItem in score.PercentRepeats)
                        if (prItem.StaffIndex == globalIdx)
                            for (int m = prItem.FirstCoveredMeasure; m <= prItem.LastCoveredMeasure; m++)
                                tabPercentCovered.Add(m);
                    DrawTabStaff(score, staff, layout, system, globalIdx, localStaffY,
                        staffRight, tabStaffRight, systemStartX, sharedTimeX, isFirstSystem,
                        clefGroupInkLeft, beamedItems, tabPercentCovered, sgc, pageHeight);
                    continue;
                }

                DrawStaffLines(localStaffY, lineEndX, sgc, lineStartX, staff.Lines);

                // System-start prefix. The clef and key signature repeat at the
                // head of EVERY system (standard notation); the key reflects any
                // mid-piece change in force at this point. The time signature is
                // printed only at the very start — a mid-piece meter change is
                // drawn as a measure item, not a system prefix.
                // LILYPOND-REF: lily/break-align-engraver.cc — Clef + KeySignature
                // are break-aligned at every line start; TimeSignature is not.
                double prefixEndX = systemStartX;
                var clef = ResolveClef(staff, system, out int clefPos);
                // Ossia prefix, per the LP ossia conventions (NR "Ossia staves"):
                // no time signature at all (\remove Time_signature_engraver), no
                // clef on the ossia's FIRST appearance (firstClef = ##f —
                // lily/clef-engraver.cc creates the clef only when a previous
                // clef exists or firstClef is true), and the key signature only
                // when the fragment starts at the system head (a mid-system
                // fragment opens bare).
                bool ossiaAtSystemStart = !isOssia
                    || (system.Measures.Length > 0 && fragFrom <= system.Measures[0].MeasureIndex);
                // A ONE-LINE staff carries no clef and no key signature. `as lines 1` is
                // how a rhythm staff is written, and a chart does not put a treble clef on
                // one — LilyPond's RhythmicStaff drops the Clef_engraver and the
                // Key_engraver for the same reason. Two to five lines are ordinary staves
                // and keep both.
                // LILYPOND-REF: ly/engraver-init.ly \context RhythmicStaff — \remove
                // Clef_engraver, \remove Key_engraver.
                bool prefatoryStaff = SpacingRules.EngravesClef(staff);
                bool drawClef = prefatoryStaff
                    && (!isOssia
                        || (ossiaAtSystemStart && OssiaAppearedBefore(layout, staff, system, globalIdx)));
                if (drawClef)
                {
                    // Tag the clef with the declaration that put it in force HERE, on every
                    // line — ResolveClef answers that: the staff's own `clef`, or the last
                    // mid-piece change before this system.
                    // Read from the STAFF, which carries the offset of the `clef` that set
                    // it. It used to be the score-level Header.Clef, and a multi-staff
                    // score had to be excluded outright — one offset cannot stand for
                    // several staves' own declarations — so every clef but a solo score's
                    // went untagged. A staff that inherited a default carries 0 and is
                    // still drawn untagged.
                    // ⚠️ IT USED TO BE `isFirstSystem ? … : 0`, which left the clef and key
                    // of every later system unclickable (reported 2026-08-28 against a
                    // three-system preview: only the top line jumped). The worry behind that
                    // guard — that a later line shows a CHANGE, not the declaration — is
                    // answered by resolving rather than by dropping the tag.
                    using (SourceScope(sgc, clefPos))
                        prefixEndX = DrawClef(score.TextMetrics, clef, systemStartX, localStaffY, maxClefWidth,
                            clefGroupInkLeft, sgc, staff.Lines);
                }
                // Break-align gaps between prefix items, from the SAME space-alists
                // CalculatePrefixWidth reserves by, so the drawn glyph lands where the spacing
                // reserved rather than tight against the clef. Each gap is measured off the
                // previous item's ink (extra-space). LILYPOND-REF Clef/KeySignature space-alist.
                bool keyDrawn = false;
                // A drum staff (like a tab staff) has no Key_engraver — the predicate the
                // reservation walks, so booked and drawn are the same staff set.
                if (ossiaAtSystemStart && prefatoryStaff && SpacingRules.ContributesToKeyColumnWidth(staff))
                {
                    // Tag the key sig with the declaration that put it in force HERE, on
                    // every line — the score's `key`, or the last mid-piece change before
                    // this system, whichever this line is actually printing. See the clef's
                    // remark above for the guard this replaces.
                    var activeKey = ResolveKeySignature(staff, system, score, out int keySigPos);
                    if (GetSystemStartKeyChange(staff, system) is { } startKeyChange)
                    {
                        // A key change at the line break: the new line opens
                        // with the NEW key (no crammed naturals in bar one).
                        activeKey = startKeyChange.NewKey;
                        keySigPos = startKeyChange.SourcePosition;
                    }
                    // Only a non-empty signature draws, at the SHARED key column
                    // (sharedKeyX): the KeySignature break-aligns into one column spanning
                    // the system, so an ossia whose first appearance has no clef of its own
                    // still prints its key at the main staves' key X — not at some gap off
                    // a clef that is not there (ledger line-start.ossia-key-alignment).
                    // C major draws nothing and leaves the meter spaced from the clef itself.
                    // For a staff with a clef this is byte-identical to the former
                    // prefixEndX + Clef→Key walk (the clef return IS the shared clef right).
                    // "Keyed" is ink > 0 — the reservation's predicate (SolveColumns skips
                    // zero-width items), so draw and reserve agree even for a degenerate
                    // glyphless Custom signature.
                    keyDrawn = SpacingRules.KeySignatureInkWidth(activeKey) > 0.0;
                    if (keyDrawn)
                        prefixEndX = sharedKeyX;
                    using (SourceScope(sgc, keySigPos))
                        prefixEndX = DrawKeySignature(activeKey, clef, prefixEndX, localStaffY, sgc,
                            isOssia ? OssiaScale : 1.0);
                }
                if (!isOssia)
                {
                    // The meter draws at the SHARED time column (sharedTimeX), so every staff's
                    // meter aligns even when a transposed part carries a wider key signature.
                    // keyDrawn/this staff's own key no longer pick the X — the system-wide max
                    // does (LP break-alignment shares the TimeSignature column across staves).
                    if (isFirstSystem)
                    {
                        if (!score.TimeSignature.SenzaMisura)
                            using (SourceScope(sgc, score.Header.Time))
                                DrawTimeSignature(score.TextMetrics, score.TimeSignature, sharedTimeX, localStaffY, sgc);
                    }
                    else if (GetSystemStartTimeChange(staff, system) is { } startTimeChange)
                    {
                        // A meter change at the line break is part of the prefix.
                        if (!startTimeChange.NewTime.SenzaMisura)
                            DrawTimeSignature(score.TextMetrics, startTimeChange.NewTime, sharedTimeX, localStaffY, sgc);
                    }
                }

                // Measures covered by a percent repeat print ONLY the sign:
                // LilyPond never typesets the repeated music (the % replaces
                // it); our unfold keeps the notes for playback, so the visual
                // pass must skip them on the repeat's own staff.
                // LILYPOND-REF: lily/percent-repeat-engraver.cc.
                // Lent (see t_percentCovered) and given back after the voices below, its only readers.
                var percentCovered = t_percentCovered ?? new HashSet<int>();
                t_percentCovered = null;
                foreach (var prItem in score.PercentRepeats)
                    if (prItem.StaffIndex == globalIdx)
                        for (int m = prItem.FirstCoveredMeasure; m <= prItem.LastCoveredMeasure; m++)
                            percentCovered.Add(m);

                // Notes per measure — render every voice (voice 1 = stems up,
                // voice 2 = stems down, with collision offsets / head wipes).
                var voices = staff.Voices;
                bool anyOverrides = !score.GrobOverrides.IsDefaultOrEmpty || !score.GrobReverts.IsDefaultOrEmpty;
                for (int vi = 0; vi < voices.Length; vi++)
                {
                    int voiceNumber = vi + 1;
                    // Scope the override resolver to THIS staff and voice: a global
                    // override (null staff) is seen by all, a staff-/voice-scoped one only
                    // where it was written. When the score has no overrides at all, reuse
                    // the shared (empty) resolver to avoid per-voice allocation.
                    var voiceResolver = anyOverrides
                        ? GrobPropertyResolver.ForStaffVoice(
                            score.GrobOverrides, score.GrobReverts, globalIdx, voiceNumber)
                        : resolver;
                    DrawStaffMeasures(score.TextMetrics, voices[vi], voiceNumber, voices,
                        system, layout, globalIdx, localStaffY, staff.Lines, clef, voiceResolver,
                        beamedItems, sgc, pageHeight, fragFrom, fragTo, percentCovered);
                }
                percentCovered.Clear();
                t_percentCovered = percentCovered;

                // Barlines (typed: single / double / final / repeat) per measure
                DrawBarlines(score, system, staff, localStaffY, layout, sgc,
                    fromMeasure: fragFrom, toMeasure: fragTo);

                // End-of-line courtesy group: the cancellation + new key signature when the
                // NEXT line opens with a key change, then the new METER when it opens with a
                // time change. The layouter reserved this room after the final barline.
                // LILYPOND-REF: lily/key-engraver.cc + explicitKeySignatureVisibility
                //   default all-visible — the changed signature prints on BOTH sides.
                // LILYPOND-REF: scm/define-grobs.scm:3922-3953 break-visibility — the
                //   TimeSignature grob's is all-visible, so a CHANGED meter does the same.
                //   Only a changed one: see GetSystemEndTimeChange.
                if (!isOssia && system.Measures.Length > 0)
                {
                    var lastMl = system.Measures[^1];
                    // lastMl.X + lastMl.Width is the final barline's RIGHT edge (measured:
                    // the barline rect ends there), which is what both courtesies hang off.
                    double barlineRight = lastMl.X + lastMl.Width;

                    // LilyPond's END-OF-LINE break-align order
                    // (LILYPOND-REF: scm/define-grobs.scm:632-648 BreakAlignment.break-align-orders)
                    // runs staff-bar → key-cancellation → key-signature → time-signature, and
                    // every gap in it is the LEFT grob's space-alist entry — the same table the
                    // line-START prefix walks. There is ONE break-align group at each end of a
                    // line; until 2026-08-03 this end read three hand-written constants instead.
                    //
                    // The members' places are SpacingRules.LineEndCourtesy's columns, each the
                    // previous column's right edge plus the left grob's entry —
                    // LILYPOND-REF: lily/break-alignment-interface.cc:241-243 Break_alignment_interface::calc_positioning_done
                    //   — offsets[r] = extents[l][RIGHT] + distance − extents[r][LEFT], with
                    //   both extents cancelling, so each gap is ink to ink.
                    // The columns' extents are the drawn walk's ink (KeyChangeGeometry, split by
                    // SpacingRules.KeyChangeParts), so reserved and drawn agree to the digit —
                    // ledger courtesy.key.key-to-line-end opened 0.150198 when they did not.
                    //   observed by: audit/lp-geometry courtesy.* — including the line-end
                    //     spans, which see the whole suffix from the bar line's ink to the
                    //     staff line's end.
                    // ⚠️ A CHANGE THAT PRINTS NOTHING IS NOT IN THE GROUP (C major → A minor: no
                    // cancellation, no signature). LilyPond steps over a member whose extent
                    // is empty, so the meter then stands off the bar line as if no key had
                    // changed; until session 804 this opened a group for it anyway and stood
                    // the meter 1.0 + 1.15 out, past the room reserved and past the staff's
                    // end (ledger courtesy.meter.barline-to-meter.silent-key, +1.400000).
                    // LILYPOND-REF: lily/break-alignment-interface.cc:144-156 Break_alignment_interface::calc_positioning_done
                    // ★ THE COLUMNS ARE EVERY STAFF'S (session 830): each member stands at the
                    // left edge of its break-align group, whose extent is the union of every
                    // staff's member — so a staff whose change is narrower than another's still
                    // starts its signature, and its meter, where the widest staff's do
                    // (SpacingRules.LineEndCourtesy, which the layout reserved from).
                    var eolColumns = LineEndCourtesyOf(score, system);
                    if (SpacingRules.EndOfLineKeyChange(staff, lastMl.MeasureIndex + 1) is { } eolKeyChange)
                        DrawKeySignatureChangeInColumns(eolKeyChange,
                            barlineRight + (eolColumns.CancellationX ?? 0),
                            barlineRight + (eolColumns.KeyX ?? 0), localStaffY, sgc);

                    if (GetSystemEndTimeChange(staff, system) is { } eolTimeChange)
                        using (sgc.Source(eolTimeChange.SourcePosition))
                            DrawTimeSignature(score.TextMetrics,
                                eolTimeChange.NewTime,
                                // Alone, the meter takes its OWN entry off the bar line — not the
                                // key's. LilyPond's two are 0.750000 and 1.150000, so one number
                                // for both would be wrong on one side by construction. A staff
                                // whose meter the primary staff does not share has no column.
                                LineEndMeterX(barlineRight, eolColumns.TimeX),
                                localStaffY, sgc);
                }
            }
            finally
            {
                groupScope?.Dispose();
            }
        }

        // Beams (use system-wide coordinates; ossia beams are rare and
        // outside the Phase 2-A scope so we draw at full scale)
        DrawBeams(score, layout, system, gc, pageHeight);

        // NOTE: span bars are NOT drawn here. DrawStaffConnectors (called above)
        // owns them: it fills the inter-staff GAPS, leaving each staff's own
        // barline to DrawBarlines. A second full-height pass used to run here and
        // was wrong twice over — it painted over ChoirStaff, which has no
        // Span_bar_engraver, and it ignored the hidden/ossia and MMR-inner
        // suppressions that the connector pass applies.
    }

    /// <summary>
    /// Where a staff line's ink begins, given the X its staff symbol spans from.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/staff-symbol.cc:84 Staff_symbol::print — <c>span_points[d] -= d * t / 2</c>
    /// pulls both ends of every line in by half its own thickness, so on the LEFT the ink starts
    /// <c>t / 2</c> after the span start. MEASURED, LilyPond 2.26.0 -dbackend=null
    /// (scratch/p377/staffline/staffline.ly): StaffSymbol X extent starts at 0.05 on a Staff and a
    /// TabStaff at indent 0, at 8.585827 at the default indent 8.535827, and at 0.10 with
    /// thickness doubled — so it is half the line's own thickness, not a constant. Until
    /// session 376 Lily# started the ink at the span start, 0.05 left.
    /// <para>
    /// The right end is <see cref="StaffLineInkRight"/>, the same line of LilyPond.
    /// </para>
    /// </remarks>
    internal static double StaffLineInkLeft(double spanStart, double thickness)
        => spanStart + thickness / 2.0;

    /// <summary>
    /// Where a staff line's ink ends, given the X its staff symbol spans to.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/staff-symbol.cc:84 Staff_symbol::print — <c>span_points[d] -= d * t / 2</c>
    /// on the RIGHT pulls the end in by half the line's own thickness. MEASURED, LilyPond 2.26.0
    /// -dbackend=null (scratch/p377/staffright, the lysc-ly twins of test/break,
    /// test/timesig-change-linebreak, test/dashed-barline and test/tab-string-pinned): on all six
    /// systems the StaffSymbol X extent ends exactly 0.05 before the last BarLine's right edge,
    /// which is where the span ends. Until session 376 Lily# drew the ink to the span's end. On
    /// an ordinary line end the 0.05 lies inside the bar line's own ink; it shows only where a
    /// courtesy signature ends the line.
    /// </remarks>
    internal static double StaffLineInkRight(double spanEnd, double thickness)
        => spanEnd - thickness / 2.0;

    private static void DrawStaffLines(double staffY, double width, IDrawingContext gc, double startX = 0,
        int lines = 5)
    {
        // Reduced staves draw centered on the 5-line frame: 1 line = the
        // middle, 2 lines = the timbales pair, 3-4 contiguous. Geometry (positions,
        // barlines, stems) stays 5-line. The positions are the ONE table every reader
        // of "where are the lines" consults (EngravingDefaults.StaffLinePositions —
        // the rest's hanging line, the ledgered rest cut), so the drawing and its
        // readers cannot disagree about a line.
        // LILYPOND-REF: StaffSymbol line-positions — percussion/timbales styles.
        var positions = EngravingDefaults.StaffLinePositions(lines);
        using var kind = gc.Kind("staffLine");
        // Top line first, as the rows were always emitted (the table ascends).
        for (int i = positions.Length - 1; i >= 0; i--)
        {
            // staffY is the top line's Y-up (position +4 of the frame); a line at
            // position p is (4 − p)/2 staff spaces below it (device down = smaller Y-up).
            double y = staffY - (StaffHeight - positions[i]) / 2.0;
            gc.DrawLine(startX, y, width, y, Color.Black, EngravingDefaults.StaffLineThickness);
        }
    }

}
