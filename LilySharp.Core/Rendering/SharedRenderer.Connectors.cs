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
    // ---------- System-start delimiters (group brackets / bar lines) ----------

    /// <summary>
    /// The instrument name's ENGRAVING em — the paper's text size, 2.2 staff spaces, as
    /// LilyPond sets it: InstrumentName declares no font-size.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:1851-1858 InstrumentName, system-start-text::print — no font-size in the block,
    ///   so the paper's text-font-size, EngravingDefaults.TextScriptFontSize.
    /// LILYPOND-REF: scm/paper.scm:68-88 layout-set-absolute-staff-size-in-module — text-font-size.
    /// ⚠️ IT WAS 0.75 OF THE MUSIC EM, 3.0, until session 733 (owner's decision, 2026-10-01):
    /// with LilyPond's fixed 15mm indent (LayoutOptions.Indent) a name that fits LilyPond's
    /// first line ran off the page's left edge — "Clarinet in B♭" in a chamber score (Lab
    /// sessions/p733/iname n1). The indent stays LilyPond's; the name now does too.
    /// </remarks>
    internal static readonly double InstrumentNameEngravingEm = LilySharp.Core.Svg.EngravingDefaults.TextScriptFontSize;

    /// <summary>The name's em for THIS score: <see cref="InstrumentNameEngravingEm"/> unless
    /// the score's <c>fonts { }</c> wrote a <c>step</c> or <c>size</c> for <c>instrument</c>.
    /// The name is measured (for its right edge) and drawn in this one method, both through
    /// this call.</summary>
    internal static double InstrumentNameEm(ScoreTextMetrics fonts)
        => fonts.Size(TextRole.Instrument, InstrumentNameEngravingEm);

    /// <summary>The name's weight and slant: upright unless the score wrote a style.</summary>
    internal static FontStyle InstrumentNameStyle(ScoreTextMetrics fonts)
        => fonts.Style(TextRole.Instrument, FontStyle.Regular);

    /// <summary>
    /// The short name that heads staff <paramref name="staffIndex"/> on a later system opening
    /// at bar <paramref name="systemStart"/>: the short name of the last instrument change
    /// (<c>instrument piccolo "Piccolo" "Picc."</c>, docs/eval4-features-design.md §1) at or
    /// before that bar in the same play of its section — none when the change wrote none — else
    /// the staff's own.
    /// </summary>
    /// <remarks>A short name is printed only where it is written, the rule a part's own follows:
    /// a change that writes none leaves the later systems unnamed rather than under the
    /// instrument the player has put down (InstrumentSwitchValidator says so) — save a change
    /// back to the part's own instrument, which takes the staff's own name again.</remarks>
    internal static string? ShortNameAt(MultiStaffScore score, int staffIndex, Staff staff, int systemStart)
    {
        string? own = staff.ShortInstrumentName;
        DynamicItem? last = null;
        foreach (var d in score.Dynamics)
            if (d.IsInstrumentChange && d.StaffIndex == staffIndex && d.MeasureIndex <= systemStart
                && (last is null || d.MeasureIndex > last.MeasureIndex
                    || d.MeasureIndex == last.MeasureIndex && d.SourcePosition > last.SourcePosition))
                last = d;
        if (last is null || last.InstrumentReturnsHome)
            return own;
        // A change ends with its section, as a `key` or a `clef` in the music does: a play of a
        // section begun on the staff after it, by this system's first bar, is headed by its own.
        foreach (var voice in staff.Voices)
            for (int m = last.MeasureIndex + 1; m <= systemStart && m < voice.Measures.Length; m++)
                foreach (var item in voice.Measures[m].Items)
                    if (item.BeginsSectionPlay != SectionPlayEdge.None)
                        return own;
        return last.InstrumentShortName;
    }

    /// <summary>Every short name staff <paramref name="staffIndex"/> can be headed by on a later
    /// system — its own and its instrument changes' — for the indent that keeps them on the paper.</summary>
    internal static IEnumerable<string?> ShortNamesOf(MultiStaffScore score, int staffIndex, string? own)
    {
        yield return own;
        foreach (var d in score.Dynamics)
            if (d.IsInstrumentChange && d.StaffIndex == staffIndex)
                yield return d.InstrumentShortName;
    }

    /// <summary>
    /// Draws the instrument name text for each staff group. When a grand-staff
    /// group has only one named staff, the name is centered vertically across
    /// the brace span; otherwise each named staff gets its own centered name.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/instrument-name-engraver.cc — InstrumentName grob
    /// LILYPOND-REF: scm/define-grobs.scm:1851-1858 self-alignment-X system-start-text::print
    ///   — the InstrumentName entry: serif, <c>(padding . 0.3)</c>, self-alignment-X CENTER,
    ///   and <c>X-offset</c> the callback below.
    /// LILYPOND-REF: scm/output-lib.scm:2108-2142 system-start-text::calc-x-offset — the
    ///   placement ported in <see cref="InstrumentNameRightEdge"/>.
    /// <para>
    /// ⚠️ UNTIL 2026-08-04 THIS CENTRED EVERY NAME AT <c>Indent / 2</c> and never looked at
    /// the delimiter, while the indent was sized from a flat half-em-per-character ESTIMATE of
    /// the name's width and the name was DRAWN from real metrics — two spellings of one
    /// quantity, erring both ways (WWWWWWW estimated 10.5 against 20.55 real, iiiiiii 10.5
    /// against 6.69). With the brace ink 1.3734 wide, ordinary names overlapped it: measured
    /// gaps from the name's right edge to the brace's right edge were Alto 1.048, Bass 0.638,
    /// Piano 0.205, Tenor 0.154, Soprano -0.019, Contrabassoon -0.128 — the last two past the
    /// brace's right edge entirely.
    /// </para>
    /// </remarks>
    private static void DrawInstrumentNames(
        MultiStaffScore score, SystemLayout system, double systemStartX, IDrawingContext gc)
    {
        // The FIRST system prints the long name in its indent; every later one the part's SHORT
        // name (LilyPond's shortInstrumentName, grammar feedback B6 2026-10-13), or nothing.
        // A later system's indent is short-indent, 0 by default, and LilyPond still prints the
        // short name there — hanging into the margin (MEASURED, 2.26.0, Lab sessions/p903/b6).
        // Until now only `Indent <= 0` kept the long name off later systems, so a score that
        // set `shortIndent` printed the LONG name on every system.
        bool first = system.SystemIndex == 0;
        // ⚠️ UNTIL 2026-11-12 `indent 0` PRINTED NO LONG NAME (`if (first && system.Indent <= 0)
        // return`), Lily#'s own reading — while `shortIndent 0`, the default, printed the short
        // names on every later system: a video's score (`indent 0`) named its parts from the
        // second system on and not on the first (owner's report). LilyPond prints the name at
        // indent 0 too; the indent grows to keep it on the paper (LayoutEngine.EffectiveIndent).
        Dictionary<int, string?>? shortNames = null;
        if (!first)
        {
            shortNames = new Dictionary<int, string?>();
            int systemStart = system.Measures.IsDefaultOrEmpty ? 0 : system.Measures[0].MeasureIndex;
            foreach (var (_, st, idx) in score.EnumerateStaves())
                shortNames[idx] = ShortNameAt(score, idx, st, systemStart);
            if (shortNames.Values.All(string.IsNullOrEmpty)) return;
        }
        string? NameOf(int staffIndex, string? longName)
            => first ? longName : shortNames!.GetValueOrDefault(staffIndex);

        double actualFontSize = InstrumentNameEm(score.TextMetrics);
        var nameStyle = InstrumentNameStyle(score.TextMetrics);
        double systemYUp = LayoutUtilities.SystemTopYUp(system);

        // The leftmost delimiter's ink, which is what every name on this system is placed
        // against. Taken from the SAME numbers DrawSystemStartDelimiters draws from, so a
        // name cannot be placed against a delimiter that is not where it is drawn.
        double? totalLeft = null;
        void Take(double left) { if (totalLeft is null || left < totalLeft) totalLeft = left; }

        // ⚠️ THE SYSTEM-START BAR IS A DELIMITER TOO, and it does not live in any group's
        // GrandStaffLayout: DrawStaffConnectors draws it across the whole system from
        // systemStartX whenever two or more staves are connected. Reading only the groups
        // missed it, and on a plain multi-staff score the name was then placed against the
        // indent instead of against the bar.
        if (SystemStartBarStaves(score, system).Count >= 2)
            Take(MultiStaffLayouter.SystemStartBarLeftEdge(systemStartX));

        // Every delimiter at the X it is drawn at — a nested group's is further out than any
        // leaf's, and is where a name has to stop.
        var placed = PlacedDelimiters(system, out var outers);
        foreach (var d in placed)
            if (SystemStartDelimiterInkLeft(d, d.BraceTop - d.BraceBottom) is { } left)
                Take(left);
        foreach (var o in outers)
            if (SystemStartDelimiterInkLeft(o.Delimiter, o.Delimiter.BraceTop - o.Delimiter.BraceBottom) is { } outerLeft)
                Take(outerLeft);

        // ⚠️ THE WIDTH COMES FROM THE METRICS THE TEXT IS DRAWN WITH, which is the whole
        // point of the change: the pair this replaced sized the indent from an estimate and
        // drew from these.
        double NameX(string name) => InstrumentNameRightEdge(
            score.TextMetrics.Advance(name, actualFontSize, TextRole.Instrument, nameStyle),
            system.Indent, totalLeft);

        // Single-staff scores carry no StaffGroup layouts — the one staff sits
        // at the system Y with the standard staff height.
        if (system.StaffGroups.IsDefaultOrEmpty)
        {
            foreach (var (_, st, stIdx) in score.EnumerateStaves())
            {
                string? name = NameOf(stIdx, st.InstrumentName);
                if (string.IsNullOrEmpty(name) || st.IsTab)
                    continue;
                gc.DrawText(name, NameX(name),
                    systemYUp - StaffHeight / 2.0,
                    actualFontSize, TextRole.Instrument, nameStyle,
                    TextAnchor.End, fill: null,
                    verticalAnchor: VerticalAnchor.Middle);
                break;
            }
            return;
        }

        foreach (var staffGroup in system.StaffGroups)
        {
            bool anyNamed = false;
            foreach (var sl in staffGroup.Staves)
            {
                if (!string.IsNullOrEmpty(NameOf(sl.StaffIndex, sl.InstrumentName))) { anyNamed = true; break; }
            }
            if (!anyNamed) continue;

            // A group with no staff on this system has no name on it: the brace's one name was
            // drawn regardless (at a brace of no height), on top of the neighbouring staff's —
            // "Marimba" over "Flute" (grammar evaluation 4, 2026-11-13, chamber/r-09).
            // LILYPOND-REF: lily/hara-kiri-group-spanner.cc — a GrandStaff whose staves are all
            //   removed takes its InstrumentName with it (the name's Y-parent is the dead group).
            bool anyShown = false;
            foreach (var sl in staffGroup.Staves)
            {
                if (!sl.IsHidden) { anyShown = true; break; }
            }
            if (!anyShown) continue;

            // Single name spanning a delimited group: center vertically across the brace.
            if (staffGroup.HasDelimiter && staffGroup.GrandStaffLayout is { } gs)
            {
                int namedCount = 0;
                StaffLayout? onlyNamed = null;
                foreach (var sl in staffGroup.Staves)
                {
                    if (string.IsNullOrEmpty(NameOf(sl.StaffIndex, sl.InstrumentName))) continue;
                    namedCount++;
                    onlyNamed = sl;
                    if (namedCount > 1) break;
                }
                if (namedCount == 1 && onlyNamed is { })
                {
                    double centerY = systemYUp + (gs.BraceTop + gs.BraceBottom) / 2.0;
                    string onlyName = NameOf(onlyNamed.StaffIndex, onlyNamed.InstrumentName)!;
                    gc.DrawText(onlyName, NameX(onlyName),
                        centerY,
                        actualFontSize, TextRole.Instrument, nameStyle,
                        TextAnchor.End, fill: null,
                        verticalAnchor: VerticalAnchor.Middle);
                    continue;
                }
                // Multiple named staves fall through to per-staff rendering.
            }

            foreach (var staffLayout in staffGroup.Staves)
            {
                string? name = NameOf(staffLayout.StaffIndex, staffLayout.InstrumentName);
                if (string.IsNullOrEmpty(name) || staffLayout.IsHidden)
                    continue;
                double staffY = systemYUp + staffLayout.Y;
                double centerY = staffY - staffLayout.Height / 2.0;
                gc.DrawText(name, NameX(name),
                    centerY,
                    actualFontSize, TextRole.Instrument, nameStyle,
                    TextAnchor.End, fill: null,
                    verticalAnchor: VerticalAnchor.Middle);
            }
        }
    }

    /// <summary>
    /// Where a placed staff's bar lines end, Y-up in the system frame: its band's top and bottom
    /// on a five-line staff, a tab or a text row; LilyPond's bar extent about the middle on a
    /// notation staff of other lines (<see cref="MultiStaffLayouter.BarExtentOf"/>, in the
    /// placed band's own scale) joined with the lines' own ink — a three-line staff's lines
    /// (±1.05) reach past its bar (±1.0). A span bar between two staves runs from one to the
    /// other.
    /// LILYPOND-REF: scm/bar-line.scm:1045-1080 ly:span-bar::print, bar-line::bar-y-extent — each
    /// staff's extent is the union of its bar line's and its StaffSymbol's, and the span
    /// bar reaches from the lower end of the upper one to the upper end of the lower.
    /// </summary>
    private static (double Top, double Bottom) BarEdgesOf(MultiStaffScore score, StaffLayout placed)
    {
        double middle = placed.Y - placed.Height / 2.0;
        double top = placed.Height / 2.0, bottom = -placed.Height / 2.0;
        foreach (var (_, st, idx) in score.EnumerateStaves())
        {
            if (idx != placed.StaffIndex)
                continue;
            if (!st.IsTab && !st.IsTextRow && st.Lines != 5)
            {
                double scale = placed.Height / MultiStaffLayouter.StaffHeightOf(st, StaffHeight);
                double halfLine = EngravingDefaults.StaffLineThickness / 2.0;
                var (barLow, barHigh) = MultiStaffLayouter.BarExtentOf(st, StaffHeight);
                var (lineLow, lineHigh) = MultiStaffLayouter.LineExtentOf(st, StaffHeight);
                top = Math.Max(barHigh, lineHigh + halfLine) * scale;
                bottom = Math.Min(barLow, lineLow - halfLine) * scale;
            }
            break;
        }
        return (middle + top, middle + bottom);
    }

    /// <summary>
    /// Joins the staves of a multi-staff system: a SystemStartBar at the left
    /// edge (always, for 2+ staves), and — within delimited groups (grand
    /// staff etc.) — every barline extended through the inter-staff gap
    /// (Span_bar), with repeat dots omitted in the gap.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/system-start-delimiter-engraver.cc — Score-level
    ///   SystemStartBar joins all staves of any multi-staff system.
    /// LILYPOND-REF: lily/span-bar-engraver.cc + ly/engraver-init.ly —
    ///   Span_bar_engraver lives in GrandStaff/PianoStaff/StaffGroup, so
    ///   ungrouped staves do NOT span their barlines.
    /// LILYPOND-REF: lily/span-bar-engraver.cc — the spanned segment redraws
    ///   the bar glyph without the dots.
    /// </remarks>
    private static void DrawStaffConnectors(
        MultiStaffScore score, ScoreLayout layout, SystemLayout system,
        double systemStartX, IDrawingContext gc)
    {
        if (system.StaffGroups.IsDefaultOrEmpty)
            return;
        double systemYUp = LayoutUtilities.SystemTopYUp(system);

        // The lines drawn here cross the GAPS between staves, which is where a lower staff's
        // @todo memo stands (owner's request 2026-10-12). They are not recorded as ink a memo
        // must clear (InkRecorder, the preview and `--todo` only): a memo wider than a bar
        // always meets a grand staff's bar line in the gap, found no place there, and climbed
        // over the whole system (Lesson 9). The layout's reservation (TodoMemoBand) reads the
        // staves' skylines, which never held these lines, so the two now agree; the words stay
        // legible over a thin line. TodoStaffMarginTests.AMemoWiderThanABar_….
        using var unrecorded = InkRecorder.Unrecorded(gc);

        var allStaves = SystemStartBarStaves(score, system);
        if (allStaves.Count >= 2)
        {
            double top = systemYUp + allStaves[0].Y;
            double bottom = systemYUp + allStaves[^1].Y - allStaves[^1].Height;
            // LilyPond's bar sits LEFT of the staff start, indent - 0.06 .. indent + 0.10, not
            // centred on it; the stroke is drawn on its centre. Its height is LilyPond's `len`,
            // half a line thickness past the outer lines (DrawSystemStartDelimiters says why).
            double edge = EngravingDefaults.StaffLineThickness / 2.0;
            DrawSystemStartBarLine(
                MultiStaffLayouter.SystemStartBarLeftEdge(systemStartX) + SystemStartBarThickness / 2.0,
                top + edge, bottom - edge, gc);
        }

        // Span bars inside delimited groups. Barline types come from a content
        // voice — they are score-synchronized at collection time.
        var voice = score.PrimaryContentStaff.PrimaryVoice;

        // The bar-line segments drawn through each listed gap, measure by measure.
        void DrawSpanGaps(List<(StaffLayout Upper, StaffLayout Lower)> gaps)
        {
            // The line-start bar line's column gap — the same derivation the staff's own
            // DrawBarlines reads, so the span bar stands on the staff bar it extends.
            double lineStartBarGap = MultiStaffLayouter.LineStartBarGap(score, system);
            bool lineStart = true;
            foreach (var ml in system.Measures)
            {
                if (ml.MeasureIndex >= voice.Measures.Length)
                    continue;
                var measure = voice.Measures[ml.MeasureIndex];
                bool atLineStart = lineStart;
                lineStart = false;

                var startType = StartBarWithBreakPieces(measure, voice, ml.MeasureIndex, atLineStart);
                var endType = EndBarWithBreakPieces(measure, system, ml.MeasureIndex);
                bool suppressEnd = endType == BarlineType.Single
                    && (IsMmrInnerEndBarline(layout, ml.MeasureIndex)
                        // ...or the bar yields to a same-system repeat-start, as on
                        // the staff itself (EndBarYieldsToRepeatStart).
                        || EndBarYieldsToRepeatStart(voice, system, ml.MeasureIndex));
                double endWidth = GetVisualBarlineWidth(endType);
                // Keep the inter-staff connector aligned with the staff barlines,
                // which stand in the line-start staff-bar column past the prefix.
                double startX = atLineStart ? ml.X + lineStartBarGap : ml.X;

                foreach (var (upper, lower) in gaps)
                {
                    // From bar line to bar line (BarEdgesOf): a staff of fewer lines than five
                    // stops its bar short of its band, and the span bar reaches down to it.
                    double gapTop = systemYUp + BarEdgesOf(score, upper).Bottom;
                    double gapBottom = systemYUp + BarEdgesOf(score, lower).Top;
                    double gapHeight = gapTop - gapBottom;
                    if (gapHeight <= 0)
                        continue;

                    // A span bar's dashes step by the LAYOUT's staff space (is-span in
                    // scm/bar-line.scm:519-522 make-dashed-bar-line), not a staff's own.
                    if (startType != BarlineType.None)
                        DrawBarline(startType, startX, gapTop, gapHeight,
                            gc, withDots: false, dashSpace: 1.0);
                    if (!suppressEnd)
                        DrawBarline(endType, ml.X + ml.Width - endWidth,
                            gapTop, gapHeight, gc, withDots: false, dashSpace: 1.0);
                }
            }
        }

        foreach (var group in system.StaffGroups)
        {
            // A ChoirStaff is bracketed but its barlines are NOT spanned across the
            // gap — each staff keeps its own. LILYPOND-REF: ly/engraver-init.ly —
            // ChoirStaff has no Span_bar_engraver (unlike GrandStaff/StaffGroup).
            // …unless a group AROUND it has one: the outer engraver acknowledges every bar line
            // below it, so a choirStaff inside a grandStaff has its gaps spanned
            // (MEASURED, scratch/p377/nest/sd6.ly).
            if (!group.HasDelimiter
                || (group.Type == StaffGroupType.ChoirStaff && !SpansThrough(group.Outer)))
                continue;
            var staves = group.Staves
                .Where(s => !s.IsHidden && !s.IsOssia)
                // staff.Y is Y-up, so top-to-bottom order is DESCENDING.
                .OrderByDescending(s => s.Y)
                .ToList();
            if (staves.Count < 2)
                continue;
            var gaps = new List<(StaffLayout Upper, StaffLayout Lower)>(staves.Count - 1);
            for (int i = 0; i + 1 < staves.Count; i++)
                gaps.Add((staves[i], staves[i + 1]));
            DrawSpanGaps(gaps);
        }

        // A gap between two leaves is drawn ONCE, by the innermost group holding both — when
        // that group or any group around it draws bar lines through. A gap inside one
        // delimited leaf was drawn by the leaf loop above.
        // LILYPOND-REF: lily/span-bar-engraver.cc:61-66 Span_bar_engraver::acknowledge_bar_line
        // — an engraver acknowledges the bar lines of every context below it, so an outer
        // group's span bar crosses its descendants' gaps too, a choirStaff's included.
        // LILYPOND-REF: ly/engraver-init.ly:546-549 ChoirStaff removes Span_bar_engraver
        // MEASURED (scratch/p377/nest, LilyPond 2.26.0 -dbackend=svg): StaffGroup > (Staff,
        // GrandStaff) draws span bars through both gaps; ChoirStaff > (Staff, GrandStaff)
        // through the grand staff's own gap only; StaffGroup > ChoirStaff > (GrandStaff, Staff)
        // through every gap, the choir's included (sd7.ly); ChoirStaff > (Staff,
        // GrandStaff > (StaffGroup, Staff), Staff) through the grand staff's gaps only (sd9.ly).
        PlacedDelimiters(system, out var outers);
        foreach (var o in outers)
        {
            if (!SpansThrough(o.Group))
                continue;
            var gaps = new List<(StaffLayout Upper, StaffLayout Lower)>();
            for (int i = 0; i + 1 < o.Staves.Count; i++)
            {
                var upper = o.Staves[i];
                var lower = o.Staves[i + 1];
                var upperLeaf = LeafHolding(o.Leaves, upper.StaffIndex);
                var lowerLeaf = LeafHolding(o.Leaves, lower.StaffIndex);
                if (ReferenceEquals(upperLeaf, lowerLeaf) && upperLeaf.HasDelimiter)
                    continue;
                var lowerChain = lowerLeaf.Outer!.SelfAndOuters().ToHashSet();
                var innermost = upperLeaf.Outer!.SelfAndOuters().First(lowerChain.Contains);
                if (ReferenceEquals(innermost, o.Group))
                    gaps.Add((upper, lower));
            }
            if (gaps.Count > 0)
                DrawSpanGaps(gaps);
        }
    }

    /// <summary>The first leaf group that holds the staff.</summary>
    /// <remarks>
    /// Loops where <c>First(l =&gt; l.Staves.Any(s =&gt; …))</c> built two environments and two
    /// delegates per gap and one more of each per leaf it tried — 44 B a keystroke over the
    /// reader's corpus (session 470, leave-one-file-out): nested groups are rare there, and
    /// the <c>Func&lt;StaffLayout, bool&gt;</c> row's head is at other sites.
    /// </remarks>
    private static StaffGroupLayout LeafHolding(List<StaffGroupLayout> leaves, int staffIndex)
    {
        foreach (var leaf in leaves)
            foreach (var s in leaf.Staves)
                if (s.StaffIndex == staffIndex)
                    return leaf;
        throw new InvalidOperationException("Sequence contains no matching element");
    }

    /// <summary>Whether a group, or any group around it, draws bar lines through its gaps —
    /// a grandStaff or staffGroup does, a choirStaff does not. Null (no group) does not.</summary>
    private static bool SpansThrough(LilySharp.Core.Svg.Model.OuterStaffGroup? group)
        => group is not null && group.SelfAndOuters().Any(g => g.Type != StaffGroupType.ChoirStaff);

    /// <summary>A group that holds another group, as the delimiter it draws over the visible
    /// staves of its leaves.</summary>
    private sealed record OuterDelimiter(
        LilySharp.Core.Svg.Model.OuterStaffGroup Group, GrandStaffLayout Delimiter,
        List<StaffLayout> Staves, List<StaffGroupLayout> Leaves);

    /// <summary>
    /// Every system-start delimiter at the X it is drawn at: each leaf group's (returned) and
    /// each group's that holds another group (<paramref name="outers"/>, outermost first).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/system-start-delimiter-engraver.cc:108-114 Bracket_nesting_group::set_nesting_support
    /// ONE HOME for the delimiter chain: each delimiter stands against its PARENT's ink — a
    /// bracket 0.8 left of it, a brace 0.3 — and a top-level one against the SystemStartBar
    /// (<see cref="MultiStaffLayouter.SystemStartBracketCentreAgainst"/>). A top-level leaf keeps
    /// the X the layouter gave it, which is the same chain with the bar as parent.
    /// <para>
    /// Derived from the PLACED staves at draw time rather than stored by the layouter, so a
    /// page respacing (PageLayouter.RespaceStaves) or a row move cannot leave it stale — which
    /// matters here more than anywhere: a parent BRACE's width steps with its height
    /// (BraceLadder), and its children stand against that width. A parent whose delimiter
    /// collapses draws no ink, and its children stand against what is around it, as LilyPond's
    /// side-positioning skips an empty extent.
    /// </para>
    /// </remarks>
    private static List<GrandStaffLayout> PlacedDelimiters(SystemLayout system, out List<OuterDelimiter> outers)
    {
        outers = new List<OuterDelimiter>();
        var placed = new List<GrandStaffLayout>();
        if (system.StaffGroups.IsDefaultOrEmpty)
            return placed;

        double bar = MultiStaffLayouter.SystemStartBarLeftEdge(system.Indent);
        var inkLeft = new Dictionary<LilySharp.Core.Svg.Model.OuterStaffGroup, double>();
        double AnchorFor(LilySharp.Core.Svg.Model.OuterStaffGroup? around)
        {
            for (var g = around; g != null; g = g.Outer)
                if (inkLeft.TryGetValue(g, out double left))
                    return left;
            return bar;
        }
        GrandStaffLayout AgainstAnchor(GrandStaffLayout d, double anchor) => d.DelimiterType switch
        {
            SystemStartDelimiterType.Bracket
                => d with { BraceX = MultiStaffLayouter.SystemStartBracketCentreAgainst(anchor) },
            SystemStartDelimiterType.Brace
                => d with { BraceX = MultiStaffLayouter.SystemStartBraceRightEdgeAgainst(anchor) },
            _ => d,
        };

        foreach (var (group, leaves) in MultiStaffLayouter.OuterRuns(system))
        {
            // A lyrics row standing in the group is no staff: the delimiter and the span bars
            // run from staff to staff, through its band (MEASURED, LilySharp-Lab p1218/t3).
            var staves = leaves.SelectMany(l => l.Staves)
                .Where(s => !s.IsHidden && !s.IsOssia && !s.IsTextRow)
                .OrderByDescending(s => s.Y)
                .ToList();
            if (staves.Count == 0)
                continue;
            double top = staves[0].Y;
            double bottom = staves[^1].Y - staves[^1].Height;
            double anchor = AnchorFor(group.Outer);
            var delimiter = AgainstAnchor(new GrandStaffLayout(
                Staves: [.. staves],
                BraceX: 0,
                BraceTop: top,
                BraceBottom: bottom,
                DelimiterType: group.Type == StaffGroupType.GrandStaff
                    ? SystemStartDelimiterType.Brace
                    : SystemStartDelimiterType.Bracket), anchor);
            if (SystemStartDelimiterInkLeft(delimiter, top - bottom) is { } left)
                inkLeft[group] = left;
            outers.Add(new OuterDelimiter(group, delimiter, staves, leaves));
        }

        foreach (var g in system.StaffGroups)
        {
            if (g.GrandStaffLayout is not { } d)
                continue;
            placed.Add(g.Outer is null ? d : AgainstAnchor(d, AnchorFor(g.Outer)));
        }
        return placed;
    }

    /// <summary>LILYPOND-REF: scm/define-grobs.scm:1853-1858 system-start-text::calc-x-offset
    /// — the InstrumentName entry, whose <c>(padding . 0.3)</c> is :1854.
    /// ⚠️ <c>self-alignment-X</c> is the natural name for these lines and the citation ratchet
    /// cannot claim it: LooksLikeLilyPondSymbol rejects any token whose later hyphen segment
    /// starts with a capital, so the trailing <c>X</c> disqualifies it. Cite a neighbour on
    /// the same lines rather than dropping the range.</summary>
    internal const double InstrumentNamePadding = 0.3;

    /// <summary>
    /// Where an instrument name's RIGHT edge goes: LilyPond's
    /// <c>system-start-text::calc-x-offset</c>.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/output-lib.scm:2108-2142 system-start-text::calc-x-offset — the three
    /// terms below are that function's three terms, in its order.
    /// <para>
    /// While the name is NARROWER than the indent it ends up centred in an indent-wide box
    /// whose right edge clears the delimiter; once it is wider, <c>padding</c> goes to zero,
    /// its right edge pins to the delimiter and it overflows LEFT into the margin. LilyPond
    /// really does that: measured, "Contrabassoon" sits 6.54 staff spaces left of the system
    /// origin.
    /// </para>
    /// <para>
    /// ⚠️ THE FIRST TERM IS DERIVED, NOT READ. Calling
    /// <c>ly:side-position-interface::x-aligned-side</c> from <c>after-line-breaking</c>
    /// returns <c>-(w + padding)</c>, and no combination of THAT with the other two terms
    /// reproduces any of the measured offsets — a grob callback invoked after the fact is not
    /// the value that was used. Solving the other two terms out of the seven measured
    /// X-offsets leaves <c>indent - padding - w</c>, i.e. side-position LEFT of the staff,
    /// whose left edge IS the indent. That is what a side-position with this padding means,
    /// so the term is written as the rule rather than as the residue it was recovered from.
    /// </para>
    /// <para>
    /// ⚠️ <c>interval-length</c> OF AN EMPTY INTERVAL IS 0, which is the whole of the
    /// no-delimiter case: <c>calc-x-offset</c> seeds <c>total-left</c> with <c>+inf.0</c>, so
    /// <c>(cons total-left indent)</c> is empty and the correction vanishes. Passing null here
    /// is that <c>+inf.0</c>. MEASURED, book 3 of instrument-name-x.ly.
    /// </para>
    /// <para>
    /// ⚠️ <paramref name="width"/> IS ASKED OF THE SAME METRICS THE TEXT IS DRAWN WITH. The
    /// defect this replaced kept the name's width in two spellings — an estimate that sized
    /// the indent and real metrics that drew the glyphs — so anything that re-derives it here
    /// puts the pair straight back.
    /// </para>
    /// </remarks>
    internal static double InstrumentNameRightEdge(
        double width, double indent, double? delimiterInkLeft)
    {
        // (ly:side-position-interface::x-aligned-side grob) — LEFT of the staff, which starts
        // at the indent, so the name's right edge would sit one padding short of it.
        double xAlignedSide = indent - InstrumentNamePadding - width;

        // (padding (min 0 (- (interval-length my-extent) indent))) and
        // (right-padding (- padding (/ (* padding (1+ align-x)) 2))), align-x = CENTER = 0.
        double padding = Math.Min(0, width - indent);
        double rightPadding = padding - padding * (1 + InstrumentNameSelfAlignmentX) / 2.0;

        // (- (interval-length (cons total-left indent))) — 0 when the interval is empty,
        // which covers both "no delimiter at all" and a delimiter right of the indent.
        double totalLeft = delimiterInkLeft ?? double.PositiveInfinity;
        double correction = -Math.Max(0, indent - totalLeft);

        return xAlignedSide + rightPadding + correction + width;
    }

    /// <summary>LILYPOND-REF: scm/define-grobs.scm:1853-1858 system-start-text::calc-x-offset
    /// — InstrumentName declares <c>(self-alignment-X . CENTER)</c> at :1855, and CENTER is 0
    /// in the arithmetic that callback does with it.</summary>
    private const double InstrumentNameSelfAlignmentX = 0;

    /// <summary>
    /// The staves the system-start BAR joins — all visible ones EXCLUDING independent text
    /// rows (chords / lyrics), which LilyPond's ChordNames / Lyrics contexts do not connect.
    /// Top-to-bottom (staff.Y is Y-up, so descending).
    /// </summary>
    /// <remarks>
    /// ⚠️ ONE SPELLING BECAUSE TWO THINGS ASK. It decides whether the bar is DRAWN
    /// (<see cref="DrawStaffConnectors"/>) and whether an instrument name has a delimiter to
    /// be placed against (<see cref="DrawInstrumentNames"/>); a name placed against a bar
    /// that is not drawn, or clearing nothing while one is, is the shape HANDOFF 7.7 keeps
    /// naming. StaffLayout carries no kind, so a text row is resolved back through
    /// <c>EnumerateStaves</c>.
    /// </remarks>
    private static List<StaffLayout> SystemStartBarStaves(
        MultiStaffScore score, SystemLayout system)
    {
        if (system.StaffGroups.IsDefaultOrEmpty)
            return [];
        var textRowIndices = new HashSet<int>(
            score.EnumerateStaves().Where(t => t.Staff.IsTextRow)
                .Select(t => t.GlobalStaffIndex));
        // The filter by loops: its predicate captured textRowIndices, a delegate and an
        // environment per system (session 535). The stable OrderByDescending stays.
        var kept = new List<StaffLayout>();
        foreach (var g in system.StaffGroups)
            foreach (var s in g.Staves)
                if (!s.IsHidden && !s.IsOssia && !textRowIndices.Contains(s.StaffIndex))
                    kept.Add(s);
        return kept.OrderByDescending(s => s.Y).ToList();
    }

    /// <summary>Below this span a system-start delimiter is not drawn at all.</summary>
    /// <remarks>LILYPOND-REF: scm/define-grobs.scm:3671 collapse-height — the SystemStartBrace
    /// entry's, declared the same at scm/define-grobs.scm:3687 collapse-height on
    /// SystemStartBracket.</remarks>
    private const double SystemStartCollapseHeight = 5.0;

    /// <summary>
    /// LilyPond's <c>len</c> for a system-start delimiter whose outer staff lines are
    /// <paramref name="span"/> apart: the union of the spanned staves'
    /// StaffSymbol extents, which reach half a line thickness past the outer lines — so the
    /// span plus one line thickness.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/system-start-delimiter.cc:106-124 System_start_delimiter::print —
    /// <c>ext.unite (sp-&gt;extent (common, Y_AXIS))</c> over the StaffSymbol elements, and
    /// <c>len = ext.length ()</c> is what the brace's rung is searched for and the collapse
    /// is tested on (:127-133).
    /// LILYPOND-REF: lily/staff-symbol.cc:346-369 Staff_symbol::height —
    /// <c>y_ext.widen (t / 2)</c> with <c>t</c> the line thickness.
    /// Lily# passed the bare line-to-line span until 2026-10-06, and with the search's
    /// nearest-rung reading it drew the grand-staff brace one rung short (13.0116 where
    /// LilyPond 2.26.0 draws 13.0924; Lab sessions/p849/brace).
    /// </remarks>
    private static double SystemStartDelimiterLength(double span)
        => span + EngravingDefaults.StaffLineThickness;

    /// <summary>A delimiter is drawn only when its <see cref="SystemStartDelimiterLength"/>
    /// exceeds the collapse height — LilyPond suicides it at <c>collapse-height &gt;= len</c>
    /// (lily/system-start-delimiter.cc:127-133 System_start_delimiter::print), so equal is collapsed.</summary>
    private static bool SystemStartDelimiterShown(double span)
        => SystemStartDelimiterLength(span) > SystemStartCollapseHeight;

    /// <summary>How thick Lily# draws a system-start bracket's vertical stroke.</summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:3685-3693 ly:system-start-delimiter::print — the
    /// SystemStartBracket entry, whose <c>(thickness . 0.45)</c> is :3692.
    /// <para>
    /// ⚠️ THE 0.25 IN <c>staff_bracket</c> IS A FALLBACK AND IS NEVER TAKEN. That literal is
    /// <c>from_scm&lt;double&gt; (get_property (me, "thickness"), 0.25)</c> at
    /// lily/system-start-delimiter.cc:43 staff_bracket — the default for an ABSENT property, and
    /// SystemStartBracket always declares one. This constant carried the fallback for a
    /// while, and a comment claiming 0.45 was multiplied by the line thickness to reach it
    /// stood here for one commit and was an invention (0.45 × 0.1 is 0.045, and
    /// <c>staff_bracket</c> multiplies the thickness by nothing).
    /// </para>
    /// <para>
    /// The stroke and the tip glyph are ONE number: mf/feta-brackettips.mf draws the tip with
    /// <c>thick_sharp = 0.45 staff_space#</c>, which is why its bbox reaches ±0.225 across the
    /// join. A 0.25 stroke under a 0.45 tip steps visibly at the seam, so <see
    /// cref="DrawSystemStartBracket"/> cannot use the real glyph and keep the old width.
    /// </para>
    /// <para>
    /// ⚠️ LilyPond's bracket box is <c>Interval (0, thickness)</c> — the stroke runs RIGHT from
    /// the grob's origin, where Lily#'s <see cref="DrawSystemStartBracket"/> centres it on
    /// BraceX. <see cref="SystemStartDelimiterInkLeft"/> follows LILY#'s drawing, because what
    /// an instrument name has to clear is the ink this renderer puts on the page.
    /// </para>
    /// </remarks>
    private const double SystemStartBracketThickness = EngravingDefaults.SystemStartBracketThickness;

    /// <summary>LILYPOND-REF: lily/system-start-delimiter.cc:89-95 simple_bar — a single
    /// vertical line of <c>line-thickness x thickness</c>, and the 1.6 is the SystemStartBar
    /// entry's own declared <c>(thickness . 1.6)</c> —
    /// scm/define-grobs.scm:3653-3662 ly:system-start-delimiter::print — read 2026-08-04, and
    /// unlike the bracket's this one is LilyPond's declared value, not a fallback.</summary>
    private static double SystemStartBarThickness => EngravingDefaults.StaffLineThickness * 1.6;

    /// <summary>
    /// The LEFT edge of the ink a system-start delimiter draws, or null when it draws none.
    /// </summary>
    /// <remarks>
    /// This is what the instrument name is placed against — LILYPOND-REF:
    /// scm/output-lib.scm:2108-2142 system-start-text::calc-x-offset walks the system's
    /// elements for everything carrying <c>system-start-delimiter-interface</c> and takes the
    /// MINIMUM of their left edges.
    /// <para>
    /// ⚠️ THE FOUR STYLES ARE ANCHORED DIFFERENTLY ON <c>BraceX</c>, which is why this cannot
    /// be "BraceX minus a constant": the brace is drawn right-anchored so its ink runs LEFT of
    /// BraceX by its glyph's width, while the bracket, line-bracket and bar are drawn as a
    /// stroke ON BraceX whose serifs and hooks run RIGHT. Each arm reads the same constant its
    /// own <c>Draw…</c> method does, so a change to either moves both.
    /// </para>
    /// <para>
    /// ⚠️ NULL IS LILYPOND'S EMPTY EXTENT, not an error. A collapsed delimiter contributes
    /// nothing to the minimum, and with no delimiter at all <c>calc-x-offset</c>'s
    /// <c>total-left</c> stays at the <c>+inf.0</c> it was seeded with, whose interval with
    /// the indent is EMPTY and so has length 0 — the correction term vanishes and the answer
    /// is the same as if the left edge were the indent. MEASURED, book 3 of
    /// audit/lp-geometry/probes/instrument-name-x.ly.
    /// </para>
    /// </remarks>
    private static double? SystemStartDelimiterInkLeft(GrandStaffLayout delim, double height)
    {
        bool shown = SystemStartDelimiterShown(height);
        return delim.DelimiterType switch
        {
            SystemStartDelimiterType.Bracket when shown
                => delim.BraceX - SystemStartBracketThickness / 2.0,
            SystemStartDelimiterType.LineBracket when shown
                => delim.BraceX - EngravingDefaults.StaffLineThickness / 2.0,
            // ⚠️ NO COLLAPSE GUARD, AND LILYPOND HAS ONE. SystemStartBar declares
            // (collapse-height . 5.0) exactly as the brace and bracket do
            // at scm/define-grobs.scm:3653-3662 ly:system-start-delimiter::print — but Lily#'s
            // DrawStaffConnectors draws the bar for any two connected staves without testing
            // the span, so the ink-left has to answer for the same books the drawing does.
            // Recorded rather than corrected: two connected staves are taller than 5.0 in
            // every ordinary book, so the guard would change nothing visible and everything
            // to re-approve. ⚠️ A comment claiming LilyPond declares no collapse-height stood
            // here for one commit and was wrong.
            SystemStartDelimiterType.BarLine
                => delim.BraceX - SystemStartBarThickness / 2.0,
            SystemStartDelimiterType.Brace when shown
                => delim.BraceX - MusicFont.Current.Brace(SystemStartDelimiterLength(height)).Width,
            _ => null,
        };
    }

    /// <summary>
    /// Draws the system-start delimiter (brace / bracket / line-bracket /
    /// bar-line) on the left edge of each multi-staff group.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/system-start-delimiter.cc:127-129 collapse_height check
    /// LILYPOND-REF: scm/define-grobs.scm SystemStartBrace/Bracket/Square/Bar
    /// </remarks>
    private static void DrawSystemStartDelimiters(SystemLayout system, IDrawingContext gc)
    {
        if (system.StaffGroups.IsDefaultOrEmpty) return;
        double systemYUp = LayoutUtilities.SystemTopYUp(system);
        var placed = PlacedDelimiters(system, out var outers);
        // The bracket, line bracket and bar are drawn over LilyPond's `len`, not the
        // line-to-line span: the staves' StaffSymbol extents, half a line thickness past the
        // outer lines (SystemStartDelimiterLength — staff_bracket, line_bracket and simple_bar
        // all take that height, lily/system-start-delimiter.cc:36-95). MEASURED, LilyPond
        // 2.26.0: a three-staff StaffGroup's bracket and test/choir-staff's take len 22.1 and
        // 13.1 over spans of 22.0 and 13.0 (Lab sessions/p850/br); Lily# drew them 0.05 short
        // at each end until 2026-10-06. The brace asks for that length itself.
        double edge = EngravingDefaults.StaffLineThickness / 2.0;
        foreach (var delim in placed)
        {
            double top = systemYUp + delim.BraceTop;
            double bottom = systemYUp + delim.BraceBottom;
            bool shown = SystemStartDelimiterShown(top - bottom);
            switch (delim.DelimiterType)
            {
                case SystemStartDelimiterType.Bracket:
                    if (shown)
                        DrawSystemStartBracket(delim.BraceX, top + edge, bottom - edge, gc);
                    break;
                case SystemStartDelimiterType.LineBracket:
                    if (shown)
                        DrawSystemStartLineBracket(delim.BraceX, top + edge, bottom - edge, gc);
                    break;
                case SystemStartDelimiterType.BarLine:
                    DrawSystemStartBarLine(delim.BraceX, top + edge, bottom - edge, gc);
                    break;
                case SystemStartDelimiterType.Brace:
                    if (shown)
                        DrawSystemStartBrace(delim.BraceX, top, bottom, gc);
                    break;
            }
        }
        foreach (var o in outers)
        {
            double top = systemYUp + o.Delimiter.BraceTop;
            double bottom = systemYUp + o.Delimiter.BraceBottom;
            if (!SystemStartDelimiterShown(top - bottom))
                continue;
            if (o.Delimiter.DelimiterType == SystemStartDelimiterType.Brace)
                DrawSystemStartBrace(o.Delimiter.BraceX, top, bottom, gc);
            else
                DrawSystemStartBracket(o.Delimiter.BraceX, top + edge, bottom - edge, gc);
        }
    }

    /// <summary>
    /// A system-start bracket: a vertical stroke with an Emmentaler tip glyph hung
    /// off each end.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/system-start-delimiter.cc:36-66 staff_bracket — a filled box
    ///   <c>Interval (0, thickness) x Interval (-1, 1) * (height / 2 + overlap)</c> with
    ///   <c>overlap = 0.1 * thickness</c>, capped by <c>brackettips.down</c> and
    ///   <c>brackettips.up</c> attached with <c>add_at_edge (Y_AXIS, d, tips[d], -overlap)</c>.
    /// <para>
    /// THE TIP IS A GLYPH, NOT A SERIF WE DRAW. A pair of hand-built triangles stood here and
    /// did not look like LilyPond's at any size: the real tip is a long tapering curve that
    /// sweeps out and away from the staff, and no two constants reproduce it. Asking the font
    /// for it is also what makes the tip track the stroke — mf/feta-brackettips.mf draws it
    /// with <c>thick_sharp = 0.45 staff_space#</c>, exactly the stroke it is meant to cap.
    /// </para>
    /// <para>
    /// <c>add_at_edge</c> places by EXTENT, so the arithmetic is the tips' bboxes: the UP tip
    /// goes where its own bottom edge lands on the stroke's top, i.e. its origin sits at
    /// <c>top - BracketTipUp.Bottom</c> (the bbox bottom is negative), and the DOWN tip
    /// mirrors it. The stroke itself is the one drawn OVER-LONG by <c>overlap</c> at each
    /// end, so the join has no seam.
    /// </para>
    /// </remarks>
    private static void DrawSystemStartBracket(double x, double top, double bottom, IDrawingContext gc)
    {
        double thickness = SystemStartBracketThickness;
        double overlap = 0.1 * thickness;
        gc.DrawLine(x, top + overlap, x, bottom - overlap, Color.Black, thickness);

        // LilyPond's stroke runs RIGHT from the grob origin (Interval (0, thickness)) and the
        // tips share that origin; Lily# centres the stroke on x, so the tips go half a
        // thickness to its left. SystemStartDelimiterInkLeft reports the same edge.
        double glyphX = x - thickness / 2.0;
        gc.DrawGlyph(Music(MusicGlyph.BracketTop), glyphX,
            top - MusicFont.Current.FullSize.Box(MusicGlyph.BracketTop).Bottom, FontSize);
        gc.DrawGlyph(Music(MusicGlyph.BracketBottom), glyphX,
            bottom - MusicFont.Current.FullSize.Box(MusicGlyph.BracketBottom).Top, FontSize);
    }

    // LILYPOND-REF: lily/system-start-delimiter.cc System_start_delimiter::line_bracket —
    // vertical line with a horizontal hook of width w=0.8 at each end.
    private static void DrawSystemStartLineBracket(double x, double top, double bottom, IDrawingContext gc)
    {
        double thickness = EngravingDefaults.StaffLineThickness;
        const double hookWidth = 0.8;
        gc.DrawLine(x, top, x, bottom, Color.Black, thickness);
        gc.DrawLine(x, top, x + hookWidth, top, Color.Black, thickness);
        gc.DrawLine(x, bottom, x + hookWidth, bottom, Color.Black, thickness);
    }

    // LILYPOND-REF: lily/system-start-delimiter.cc System_start_delimiter::simple_bar —
    // a single vertical line of width = line-thickness x thickness.
    private static void DrawSystemStartBarLine(double x, double top, double bottom, IDrawingContext gc)
    {
        gc.DrawLine(x, top, x, bottom, Color.Black, SystemStartBarThickness);
    }

    // ---------- Mid-measure clef change ----------

    /// <summary>
    /// Draws a mid-measure clef change at reduced size (LP _change variant glyphs).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/clef.cc:29-52 — calc_glyph_name appends "_change" suffix
    /// </remarks>
    private static void DrawClefChange(ScoreTextMetrics fonts, ClefChangeItem clefChange, double x, double staffY, IDrawingContext gc,
        int staffLines = 5)
    {
        // A CUE clef is the PLAIN glyph shrunk, not the "_change" variant: MEASURED
        // (audit/lp-geometry/probes/cue-span.ly D-WITH) LilyPond's CueClef reads
        // `glyph=clefs.F fontsize=-4` and its CueEndClef `glyph=clefs.G fontsize=-4`,
        // where an ordinary mid-measure change would read clefs.F_change at full size.
        char glyph = clefChange.IsCue
            ? Music(MusicGlyphs.Clef(clefChange.NewClef))
            : clefChange.NewClef switch
            {
                ClefType.Bass or ClefType.Bass8Below => Music(MusicGlyphs.StyledClef(MusicGlyph.FClefChange)),
                ClefType.Alto or ClefType.Tenor or ClefType.Soprano
                    or ClefType.MezzoSoprano or ClefType.Baritone => Music(MusicGlyph.CClefChange),
                ClefType.Percussion => Music(MusicGlyph.FetaClefsPercussionChange),
                _ => Music(MusicGlyphs.StyledClef(MusicGlyph.GClefChange)),
            };
        // The glyph anchors on the line it names (ClefLineBelowTopLine, one home with the
        // line-start clef and the change column's spacing box).
        double clefY = staffY - ClefLineBelowTopLine(clefChange.NewClef);
        using (gc.Source(clefChange.SourcePosition))
        {
            gc.DrawGlyph(glyph, x, clefY,
                clefChange.IsCue ? FontSize * EngravingDefaults.CueScale : FontSize);
            if (clefChange.NewClef is ClefType.Treble8Below or ClefType.Bass8Below or ClefType.Treble8Above)
                DrawClefModifier8(fonts, clefChange.NewClef, x, clefY, staffY,
                    clefChange.IsCue ? ClefModifierKind.Cue : ClefModifierKind.Change, gc, staffLines);
        }
    }

    // ---------- Mid-measure key signature change ----------

    /// <summary>
    /// Draws a mid-measure key signature change. Cancellation naturals are
    /// shown for accidentals removed from the previous key, followed by the
    /// new key's accidentals.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/key-engraver.cc — process_music()
    /// </remarks>
    /// <returns>
    /// The x AFTER the signature it drew. The end-of-line courtesy needs it so the meter that
    /// follows can stand on the key's real right edge — computing that edge a second time from
    /// the widths would be the same quantity spelled twice, and the two spellings drift.
    /// </returns>
    private static double DrawKeySignatureChange(KeySignatureChangeItem change, double x, double staffY,
        IDrawingContext gc)
    {
        var (glyphs, width) = KeyChangeGeometry(change);
        foreach (var (kind, dx, staffPosition) in glyphs)
        {
            double y = (staffY - StaffHeight / 2) + staffPosition / 2.0;
            using (gc.Source(change.SourcePosition))
                gc.DrawGlyph(Music(MusicGlyphs.Accidental(kind)), x + dx, y, FontSize);
        }
        return x + width;
    }

    /// <summary>
    /// Draws an END-of-line courtesy key change split across the group's two columns: its
    /// cancellation naturals from <paramref name="cancellationX"/>, its new signature from
    /// <paramref name="keyX"/> (SpacingRules.LineEndCourtesy) — each part keeps its own walk.
    /// </summary>
    private static void DrawKeySignatureChangeInColumns(KeySignatureChangeItem change,
        double cancellationX, double keyX, double staffY, IDrawingContext gc)
    {
        var (glyphs, _) = KeyChangeGeometry(change);
        double keyStart = SpacingRules.KeyChangeParts(change).KeyStart;
        int naturals = 0;
        while (naturals < glyphs.Count && glyphs[naturals].Kind == "natural")
            naturals++;
        for (int i = 0; i < glyphs.Count; i++)
        {
            var (kind, dx, staffPosition) = glyphs[i];
            double y = (staffY - StaffHeight / 2) + staffPosition / 2.0;
            double x = i < naturals ? cancellationX + dx : keyX + dx - keyStart;
            using (gc.Source(change.SourcePosition))
                gc.DrawGlyph(Music(MusicGlyphs.Accidental(kind)), x, y, FontSize);
        }
    }

    /// <summary>
    /// The glyphs a mid-measure key change engraves — cancellation naturals, then the
    /// new signature — as (glyph kind, dx from the change's left edge, staff position
    /// about the middle line — <see cref="KeySignatureGlyphs"/>' frame). Width is the
    /// change's ink extent — the last glyph's right edge, nothing after it — and the x the
    /// drawer returns. ONE home for the walk: the drawer
    /// consumes it glyph by glyph, and SkylineBuilder seeds the same ink into the
    /// inside-staff profile — a KeySignature declares no outside-staff-priority, so the
    /// outside-staff movers (the section label that sat ON the sharps it could not see,
    /// reported 2026-08-13) must find it in the profile they clear.
    /// LILYPOND-REF: lily/axis-group-interface.cc:914-935 skyline_spacing — KeySignature
    ///   and KeyCancellation are inside-staff grobs, in the profile like Clef and
    ///   Accidental.
    /// </summary>
    internal static (List<(string Kind, double Dx, int StaffPosition)> Glyphs, double Width)
        KeyChangeGeometry(KeySignatureChangeItem change)
    {
        // The clef the change carries — the one in effect at its moment, stamped by the
        // collector — so the draw, the reservation and the skyline read one clef.
        var clef = change.Clef;
        var glyphs = new List<(string Kind, double Dx, int StaffPosition)>();
        int prev = change.PreviousKey.Sharps;
        int next = change.NewKey.Sharps;
        double dx = 0;

        // A CUSTOM key on either side: cancel every step of the previous
        // signature that the new one no longer alters, then the new
        // signature (custom or standard) — the simple form of LilyPond's
        // per-step cancellation.
        if (change.PreviousKey.Custom != null || change.NewKey.Custom != null)
        {
            var prevSteps = change.PreviousKey.Custom is { } pc
                ? KeySignature.DecodeCustom(pc).ToList()
                : StandardKeySteps(prev);
            var newAltered = (change.NewKey.Custom is { } nc
                ? KeySignature.DecodeCustom(nc).Select(p => p.Step)
                : StandardKeySteps(next).Select(p => p.Step)).ToHashSet();
            int prevNaturalPos = int.MinValue;
            bool anyNatural = false;
            foreach (var (step, alter) in prevSteps)
            {
                if (newAltered.Contains(step)) continue;
                int staffPosition = KeySigStaffPositionForStep(clef, alter >= 0, step);
                if (anyNatural)
                    dx += MusicFont.Current.FullSize.Box(MusicGlyph.AccidentalNatural).Width
                        + NaturalKernPadding(prevNaturalPos, staffPosition);
                glyphs.Add(("natural", dx, staffPosition));
                prevNaturalPos = staffPosition;
                anyNatural = true;
            }
            var customNewSig = KeySignatureGlyphs(change.NewKey, clef, out double customKeyWidth);
            if (anyNatural)
            {
                dx += MusicFont.Current.FullSize.Box(MusicGlyph.AccidentalNatural).Width;
                // The same cancellation→key entry the standard branch reads — it was the same
                // 0.4 written a THIRD time (draw, reserve, and here), so it moves with them —
                // and, as there, only when a signature stands after the cancellation.
                if (customNewSig.Count > 0)
                    dx += SpacingRules.BreakAlignGap(
                        BreakAlignSymbol.KeyCancellation, BreakAlignSymbol.KeySignature);
            }
            foreach (var (kind, gdx, pos) in customNewSig)
                glyphs.Add((kind, dx + gdx, pos));
            return (glyphs, dx + customKeyWidth);
        }

        // Cancellation naturals when the sign flips or count shrinks. Their
        // positions are the PREVIOUS key's accidental positions, resolved for
        // THIS staff's clef — the old treble-only table drew bass-staff
        // naturals a third off.
        // LILYPOND-REF: lily/key-engraver.cc — cancellation from key_signature;
        // scm/output-lib.scm key-signature-interface::alteration-positions.
        bool needNaturals = (prev != 0 && next == 0) ||
                            (prev > 0 && next < 0) || (prev < 0 && next > 0) ||
                            (Math.Sign(prev) == Math.Sign(next) && Math.Abs(next) < Math.Abs(prev));
        if (needNaturals)
        {
            int natCount = Math.Abs(prev) - (Math.Sign(prev) == Math.Sign(next) ? Math.Abs(next) : 0);
            int startAt = Math.Sign(prev) == Math.Sign(next) ? Math.Abs(next) : 0;
            // Naturals kern by their vertical-edge intervals, like LilyPond:
            // a natural has vertical edges on BOTH sides, so neighbours whose
            // edges overlap need 0.3 clearance, corner-touching pairs 0.15,
            // vertically clear pairs none. The old flat 0.7 advance was
            // narrower than the glyph itself (0.724) and the pair overlapped.
            // LILYPOND-REF: lily/key-signature-interface.cc — ht interval
            //   [2p−6, 2p+3], left side shifted +3; padding 0.3 / 0.15.
            int prevNatPos = 0;
            for (int i = 0; i < natCount; i++)
            {
                int staffPosition = KeySigStaffPosition(clef, prev > 0, startAt + i);
                if (i > 0)
                    dx += MusicFont.Current.FullSize.Box(MusicGlyph.AccidentalNatural).Width
                        + NaturalKernPadding(prevNatPos, staffPosition);
                glyphs.Add(("natural", dx, staffPosition));
                prevNatPos = staffPosition;
            }
            dx += MusicFont.Current.FullSize.Box(MusicGlyph.AccidentalNatural).Width;
            // Gap before the new signature. LilyPond keeps the KeyCancellation and the
            // following KeySignature as SEPARATE break-aligned grobs, so this is one
            // space-alist entry read like every other in the group.
            // LILYPOND-REF: scm/define-grobs.scm:1930-1964 key-cancellation-interface — its
            //   space-alist carries (key-signature . (extra-space . 0.5)) at :1944.
            // ⚠️ WAS A BARE 0.4 UNTIL 2026-08-03, on the reasoning that LilyPond's 0.5 is
            //   "trimmed by their (extra-spacing-width . (0.0 . 1.0)) overlap -- a spring, not
            //   a fixed pad, whose net in this inline model is ~0.4". That is the same
            //   measured-net claim that was false for the group's other three gaps:
            // LILYPOND-REF: lily/break-alignment-interface.cc:241-243 Break_alignment_interface::calc_positioning_done
            //   places the next group at
            //   extents[l][RIGHT] + distance - extents[r][LEFT], so both extents cancel, the
            //   ink-to-ink gap IS the entry, and extra-spacing-width never enters that walk.
            //   LilyPond measured 0.500000 on probe courtesy-meter.ly (score CMK: the
            //   cancellation's ink ends 26.993307, the key starts 27.493307). Ledger
            //   courtesy.key.cancellation-to-key opened at -0.100000 and closes here.
            // ⚠️ THE RESERVATION READS THE SAME ENTRY (SpacingRules.LineEndCourtesy),
            //   so the room widens by exactly what this moves. It was the same 0.4 spelled
            //   twice, which is why both had to change in one commit.
            // ⚠️ ONLY WHEN A SIGNATURE FOLLOWS. A change into C major / A minor prints no
            //   signature: LilyPond's KeySignature is there with an EMPTY extent, and
            // LILYPOND-REF: lily/break-alignment-interface.cc:144-156 Break_alignment_interface::calc_positioning_done
            //   steps over every member whose extent is empty, so this entry is paid to nobody
            //   and the cancellation's neighbour is whatever prints next. Until session 804
            //   the gap was written unconditionally and the advance of a naturals-only change
            //   ended 0.5 past its ink — the end-of-line courtesy reserved and chained off that
            //   (ledger courtesy.key.cancellation-to-line-end opened at +0.500000).
            if (next != 0)
                dx += SpacingRules.BreakAlignGap(
                    BreakAlignSymbol.KeyCancellation, BreakAlignSymbol.KeySignature);
        }

        if (next == 0)
            return (glyphs, dx);
        var newSig = KeySignatureGlyphs(change.NewKey, clef, out double keyWidth);
        foreach (var (kind, gdx, pos) in newSig)
            glyphs.Add((kind, dx + gdx, pos));
        return (glyphs, dx + keyWidth);
    }

    /// <summary>
    /// Draws a mid-piece time signature change at the change point, full size
    /// (unlike clef changes, which use reduced _change glyphs).
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/time-signature-engraver.cc</remarks>
    private static void DrawTimeSignatureChange(ScoreTextMetrics fonts, TimeSignatureChangeItem timeChange, double x, double staffY, IDrawingContext gc)
    {
        using (gc.Source(timeChange.SourcePosition))
            DrawTimeSignature(fonts, timeChange.NewTime, x, staffY, gc);
    }

    /// <summary>
    /// The curly brace of a grand staff, as the last Emmentaler-Brace glyph whose OWN height
    /// is not above the delimiter's length — drawn at the font's natural size, never fitted
    /// to the span.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/system-start-delimiter.cc:150-160 <c>staff_brace</c> and
    /// scm/define-markup-commands.scm:5072-5099 <c>get-y-from-brace</c>, the comparator the
    /// <c>left-brace</c> command searches the ladder on. The two conversions
    /// there cancel (<c>y * output_scale / point_constant</c> then
    /// <c>(ly:pt size) / scale</c>), so the size asked for is the delimiter's length in staff
    /// spaces — the staves' StaffSymbol extents, i.e. the span plus a line thickness
    /// (<see cref="SystemStartDelimiterLength"/>); <c>left-brace</c> binary searches the
    /// ladder for the last glyph not taller than that (<see cref="BraceLadder.LastAtOrBelow"/>)
    /// and returns it UNSCALED. The ladder's granularity IS the error LilyPond accepts —
    /// 0.0464 staff spaces at the bottom of the ladder, 0.2800 at the top.
    /// <para>
    /// ⚠️ NOTHING IS FITTED TO <paramref name="top"/>/<paramref name="bottom"/> BUT THE
    /// CENTRE, and that is the whole shape of this grob. What stood here before fitted a
    /// font size to the span and then multiplied by a correction factor, over a glyph index
    /// guessed by a power law from two invented endpoints (263 and 11493) — none of which
    /// LilyPond has. It also read the em as one staff space where Emmentaler's is FOUR, so
    /// the target was 4x too large, the search clamped to the largest brace on any ordinary
    /// grand staff, and the factor pulled it back part of the way. MEASURED on a four-staff
    /// group spanning 31.0: it drew glyph 575 (76.9748 tall) at font size 2.05, i.e.
    /// 76.9748 x 2.05/4 = 39.45 staff spaces, and the overhang crossed the instrument names.
    /// The ladder's nearest to 31.0 is glyph 345 at 30.9588.
    /// </para>
    /// <para>
    /// THE EM IS FOUR STAFF SPACES — <c>unitsPerEm / 4</c> is one staff space, the
    /// convention <c>audit/scripts/Extract-EmmentalerMetrics.py</c> asserts per font — so the
    /// glyph draws at its natural size at <see cref="SharedRenderer.FontSize"/>, the same
    /// constant every other music glyph is drawn at. ⚠️ ASK FOR THAT CONSTANT, do not write
    /// 4.0 again: its own remark says it is internal "instead of a second literal", and this
    /// method carried one for a day.
    /// ⚠️ THIS ONE IS ASSUMED, NOT MEASURED HERE. Nothing in the test suite rasterises a
    /// glyph, so no test can catch the em being wrong — which is exactly how the previous
    /// spelling survived. What IS checked (<c>BraceLadderTests</c>) is the selection and the
    /// emitted size; the em itself was confirmed against LilyPond by hand, on the probe
    /// <c>audit/lp-geometry/probes/brace-name-clear.ly</c>: LilyPond draws a four-staff
    /// group's brace 1.3734 wide, and the glyph this selection picks for that span is
    /// 1.37 wide in the same dump. It goes on being an assumption until a point measures it.
    /// </para>
    /// </remarks>
    private static void DrawSystemStartBrace(double x, double top, double bottom, IDrawingContext gc)
    {
        double yMid = (top + bottom) / 2;

        // The brace is the music font's answer (MusicFont.Brace, §3 #10).
        var font = MusicFont.Current;
        var brace = font.Brace(SystemStartDelimiterLength(top - bottom));
        if (font is EmmentalerMusicFont)
        {
            // Emmentaler's rung, in the brace face, at its natural size (the remarks above).
            gc.DrawText(brace.Codepoint.ToString(), x, yMid, brace.FontSize, TextRole.SystemBrace,
                FontStyle.Regular, TextAnchor.End, Color.Black);
            return;
        }
        // A SMuFL font's one brace glyph, scaled to the span: its box's centre on the
        // delimiter's middle and its right edge at x, in the music face.
        gc.DrawGlyph(brace.Codepoint, x - brace.Width, yMid + brace.BaselineAboveMiddle, brace.FontSize, Color.Black);
    }
}
