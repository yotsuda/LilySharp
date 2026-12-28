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
using StaffItemPlacement = (LilySharp.Core.Svg.Model.MusicItem Item, LilySharp.Core.Svg.Layout.MeasureLayout Ml,
    int ItemIdx, double ItemX, double VoiceX);

namespace LilySharp.Core.Rendering;

/// <summary>
/// Tablature engraving for <see cref="SharedRenderer"/>: tab staff lines, fret
/// numbers drawn as note heads, and chord fret-column offsets. Split out of the
/// main SharedRenderer file as a partial class; no behavior change.
/// </summary>
internal static partial class SharedRenderer
{
    // ---------- Tablature ----------

    /// <summary>
    /// Draws a tablature staff: one line per string, the TAB clef, and fret
    /// numbers (on a page-coloured background occluding the string line) instead
    /// of noteheads. Rests draw nothing on a tab staff.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/tab-note-heads-engraver.cc — fret numbers as note heads
    /// LILYPOND-REF: scm/translation-functions.scm determine-frets
    /// </remarks>
    private static void DrawTabStaff(MultiStaffScore score, Staff staff, ScoreLayout layout,
        SystemLayout system, int staffIndex,
        double staffY, double staffRight, double courtesyStaffRight,
        double systemStartX, double sharedTimeX, bool isFirstSystem, double clefGroupInkLeft,
        HashSet<(int Staff, int Voice, int Measure, int Item)> beamedItems,
        HashSet<int> percentCovered, IDrawingContext gc, double pageHeight)
    {
        var tuningType = staff.Tuning ?? TuningType.Guitar;
        int stringCount = Tunings.GetStringCount(tuningType);
        int[] tuning = Tunings.GetTuning(tuningType);
        double stringSpace = EngravingDefaults.TabStringSpace(stringCount);
        // Written→sounding recovery: the clef octave (treble_8) plus the part's
        // resolved transposition (bass = −12) — one value shared with MIDI.
        int octaveShift = Tunings.SoundingShift(staff.TabSourceClef, staff.Transposition);
        // The fret digits' em and style are the score's (fonts { tab … }) — the same
        // accessor the layout's reservations read (TabConstants.FretEm / FretStyle).
        var fonts = score.TextMetrics;

        // ⚠️ THE STRING LINES ARE DRAWN AT THE END OF THIS METHOD, not here, because each
        // fret digit takes a BITE out of the line it sits on rather than being painted over.
        // Every digit this staff draws appends its span to `digitGaps`; the lines are then
        // emitted as the segments between them. Deferring is what lets the gap be the drawn
        // digit's own span instead of a second computation of it — the "one house" rule that
        // the two spellings of the stem clearance had just broken.
        // Lent, and given back once the string lines are drawn (see RentDigitGaps).
        var digitGaps = RentDigitGaps();

        // Per-measure barlines at the tab staff height.
        var primaryVoice = staff.PrimaryVoice;
        double tabHeight = (stringCount - 1) * stringSpace;

        // Repeat dots straddle the staff centre, each centred in a string space:
        // ±1 line off centre when the centre falls in a space (even line gap), ±½
        // when it falls on a line — matching LilyPond's tab repeat dots.
        double dotCenter = (stringCount - 1) / 2.0;
        double dotOff = ((stringCount - 1) % 2 == 0) ? 0.5 : 1.0;
        (double, double) tabDots = ((dotCenter - dotOff) * stringSpace, (dotCenter + dotOff) * stringSpace);

        // TAB clef (clefs.tab). LilyPond's is an ORDINARY Clef grob -- TabStaff only sets
        // clefGlyph to "clefs.tab" and clefPosition to 0 (LILYPOND-REF
        // ly/engraver-init.ly) -- so it is drawn at the staff's own size, NOT scaled with
        // the staff-space, and centred on the middle line. Dumped on 2.26.0
        // (audit/lp-geometry/probes/line-start-mindist.ly, score CGT): the tab staff spans
        // 7.600000 while the clef spans only 5.760000, the bare LILC height. Lily# scaled
        // it by tabHeight/5.78 so it nearly FILLED the staff, and drew it at systemStartX
        // with no LeftEdge->clef gap at all.
        // The X is the Clef break-align GROUP's anchor, the same one DrawClef uses, which
        // is what lets the TAB clef join the group in SpacingRules.ClefGroupExtent: the
        // width booked there is now the width drawn here.
        double tabCenterY = staffY - tabHeight / 2.0;
        gc.DrawGlyph(Music(MusicGlyph.SixStringTabClef),
            systemStartX + EngravingDefaults.ClefGlyphXOffset - clefGroupInkLeft,
            tabCenterY, FontSize);

        // The METER, at the SHARED break-align column (sharedTimeX) like every other staff's.
        // LilyPond's TabStaff keeps the Time_signature_engraver and only BLANKS its grob:
        // ly/engraver-init.ly:1219-1220 sits five lines under that block's \remove Key_engraver
        // and reads `\override TimeSignature.stencil = ##f`, and the matching revert is at
        // ly/property-init.ly:825-826, three lines above tabFullNotation's no-stem-extend one.
        // Lily#'s default `tab` IS full notation — it draws
        // stems, beams, flags, dots and rests, and LilyPondExporter writes \tabFullNotation
        // into the twin for it — so it prints the meter, and only `tab … as numbers` (the
        // bare TabStaff) does not. SpacingRules.ContributesToTimeColumnWidth is the ONE house
        // for that question: the reservation reads it too, so the column booked and the glyph
        // drawn cannot come apart.
        //
        // ⚠️ THE STENCIL IS NOT SCALED BY THE TAB'S staff-space, and it hangs off the tab's
        // OWN vertical centre. MEASURED on LilyPond (the same two bars as a 4-string bass tab
        // and as a notation staff): the digit pair stands 2.000000 apart on BOTH, though the
        // tab's staff-space is 1.5; the numerator's baseline sits ON the staff centre and the
        // denominator's 2.000000 below it; the 4/4 C glyph sits on the centre. Those are
        // DrawTimeSignature's own offsets with "middle line" read as the tab centre, so it is
        // handed a SYNTHETIC staffY that puts its middle line there — the device the tab rests
        // already use, rather than a second copy of the placement rule.
        bool engravesMeter = SpacingRules.ContributesToTimeColumnWidth(staff);
        double meterStaffY = tabCenterY + StaffMiddleLineDrop;
        if (engravesMeter)
        {
            if (isFirstSystem)
            {
                if (!score.TimeSignature.SenzaMisura)
                    using (SourceScope(gc, score.Header.Time))
                        DrawTimeSignature(fonts, score.TimeSignature, sharedTimeX, meterStaffY, gc);
            }
            else if (GetSystemStartTimeChange(staff, system) is { } startTimeChange
                     && !startTimeChange.NewTime.SenzaMisura)
            {
                // A meter change at the line break is part of the prefix, exactly as on a
                // notation staff (SharedRenderer.DrawSystem) — no source scope there either,
                // the change owns its own position through the measure item it also has.
                DrawTimeSignature(fonts, startTimeChange.NewTime, sharedTimeX, meterStaffY, gc);
            }
        }

        // The line-start bar line's column gap — the SAME derivation the notation staff's
        // DrawBarlines reads, since the staff-bar column spans the system.
        double lineStartBarGap = MultiStaffLayouter.LineStartBarGap(score, system);
        bool lineStart = true;
        foreach (var ml in system.Measures)
        {
            if (ml.MeasureIndex >= primaryVoice.Measures.Length)
                continue;
            var measure = primaryVoice.Measures[ml.MeasureIndex];
            bool atLineStart = lineStart;
            lineStart = false;
            // Line-start start barline stands in its break-align column, past the redrawn
            // tab clef / meter (see DrawBarlines).
            // Both ends are clickable/highlightable, like the notation staff's.
            var startType = StartBarWithBreakPieces(measure, primaryVoice, ml.MeasureIndex, atLineStart);
            if (startType != BarlineType.None)
            {
                double sx = atLineStart ? ml.X + lineStartBarGap : ml.X;
                using (gc.Source(measure.SourceStart))
                {
                    DrawBarline(startType, sx, staffY, tabHeight, gc, tabDots: tabDots,
                        dashSpace: stringSpace);
                    gc.DrawHitRect(sx - BarlineHitPad, staffY,
                        GetVisualBarlineWidth(startType) + 2 * BarlineHitPad, tabHeight);
                }
            }
            var endType = EndBarWithBreakPieces(measure, system, ml.MeasureIndex);
            double endX = ml.X + ml.Width;
            double width = GetVisualBarlineWidth(endType);
            // A plain Single immediately before a repeat-start in the SAME system
            // yields to it -- the boundary is ONE bar line (EndBarYieldsToRepeatStart).
            bool endYields = endType == BarlineType.Single
                && EndBarYieldsToRepeatStart(primaryVoice, system, ml.MeasureIndex);
            if (endType != BarlineType.None && !endYields)
            {
                using (gc.Source(measure.SourceEnd))
                {
                    DrawBarline(endType, endX - width, staffY, tabHeight, gc, tabDots: tabDots,
                        dashSpace: stringSpace);
                    gc.DrawHitRect(endX - width - BarlineHitPad, staffY,
                        width + 2 * BarlineHitPad, tabHeight);
                }
            }
        }

        bool measuresLineStart = true;
        foreach (var ml in system.Measures)
        {
            bool atMeasuresLineStart = measuresLineStart;
            measuresLineStart = false;
            // A percent-repeat iteration prints ONLY the % sign — the notation staff
            // hides its notes (SharedRenderer.Noteheads), and the tab must hide its fret
            // digits the same way. Their stems/beams are already suppressed, so without
            // this the tab left bare, stemless digits UNDER the % sign.
            if (percentCovered.Contains(ml.MeasureIndex))
                continue;
            for (int vi = 0; vi < staff.Voices.Length; vi++)
            {
                var voice = staff.Voices[vi];
                if (ml.MeasureIndex < voice.Measures.Length)
                    DrawTabMeasure(fonts, voice.Measures[ml.MeasureIndex], ml, staffY,
                        tuning, stringCount, octaveShift, staff, staffIndex, vi + 1, beamedItems,
                        gc, digitGaps, pageHeight, layout, atMeasuresLineStart);
            }
        }

        // Mid-piece meter changes. Read off the SAME item walk the notation staff uses
        // (CollectStaffItems) rather than the fret loop above: a change's X is a break
        // alignment inside the boundary column — after the bar line by the bar line's own
        // space-alist entry, or hung back from the musical column by the gap the layouter
        // reserved — and none of that is the note column the digits sit on. That walk also
        // owns the skip for the copy the system-start prefix has already drawn, so the tab
        // cannot double-print a meter change that opens a continuation line.
        // The PRIMARY voice alone: the meter belongs to the staff, and a change stored in
        // every voice would otherwise be overprinted once per voice.
        if (engravesMeter)
        {
            var staffItems = ListPool<StaffItemPlacement>.Rent();
            CollectStaffItems(fonts, primaryVoice, 1, system, layout, staffIndex, staffItems);
            foreach (var (item, _, _, itemX, _) in staffItems)
                if (item is TimeSignatureChangeItem timeChange
                    && !timeChange.NewTime.SenzaMisura)
                    DrawTimeSignatureChange(fonts, timeChange, itemX, meterStaffY, gc);
            ListPool<StaffItemPlacement>.Give(staffItems);
        }

        // ⚠️ GRACE DIGITS ARE DRAWN IN A LATER PASS (SharedRenderer.cs, DrawGraceNotes), so
        // their bites have to be booked here or the line would run straight through them.
        // The spans come from TabGraceDigits — the same producer that pass draws from — so
        // the hole and the glyph cannot drift apart.
        foreach (var g in layout.GraceNoteLayouts)
        {
            if (g.Tuning is not { } graceTuning || g.StaffIndex != staffIndex)
                continue;
            if (!system.Measures.Any(m => m.MeasureIndex == g.MeasureIndex))
                continue;
            foreach (var d in TabGraceDigits(fonts, g, graceTuning, g.TabClef, g.TabTransposition))
                digitGaps.Add((d.StringNum - 1, d.CenterX - d.Width / 2, d.CenterX + d.Width / 2));
        }

        // End-of-line courtesy meter: when the NEXT line opens with a meter change, the
        // TimeSignature's break-visibility is all-visible, so the changed meter prints on
        // BOTH sides of the break (scm/define-grobs.scm:3922-3953 break-align-anchor-alignment
        // … break-visibility, the TimeSignature grob's own block) — on a full-notation tab
        // exactly as on a notation staff. It stands off the final BAR LINE's own space-alist
        // entry rather than a courtesy key's: a tab staff has no Key_engraver in either mode,
        // so nothing is ever in front of it here.
        // The string lines run to the SYSTEM's end (StaffRightEdges' TabRight) whether or not
        // this tab draws the meter: a numbers-only tab under a notation staff's courtesy suffix
        // prints nothing there, and its lines still end with the other staves', as in LilyPond.
        double lineRight = courtesyStaffRight;
        if (engravesMeter && system.Measures.Length > 0
            && GetSystemEndTimeChange(staff, system) is { } eolTimeChange)
        {
            var lastMl = system.Measures[^1];
            using (gc.Source(eolTimeChange.SourcePosition))
                DrawTimeSignature(fonts, eolTimeChange.NewTime,
                    LineEndMeterX(lastMl.X + lastMl.Width, columnX: null), meterStaffY, gc);
        }

        // LAST, so every digit above has booked its bite out of the line it sits on.
        // One line per string, spaced stringSpace apart, starting at the system indent
        // (systemStartX) like the notation staff — not the page margin, or on the first
        // (indented) system they overrun to the left.
        // ONE SORT FOR EVERY STRING, by (string, left): each line then walks its own run of
        // the list (see DrawTabStringLine for why the sort need not be stable).
        digitGaps.Sort(static (a, b) => a.StringIndex != b.StringIndex
            ? a.StringIndex.CompareTo(b.StringIndex)
            : a.Left.CompareTo(b.Left));
        int run = 0;
        for (int i = 0; i < stringCount; i++)
            DrawTabStringLine(StaffLineInkLeft(systemStartX, EngravingDefaults.StaffLineThickness),
                StaffLineInkRight(lineRight, EngravingDefaults.StaffLineThickness),
                staffY - i * stringSpace, i, digitGaps, ref run, gc);
        GiveDigitGaps(digitGaps);
    }

    /// <summary>
    /// The fret digits' bites <see cref="DrawTabStaff"/> books before it draws the string
    /// lines, lent from one list the thread keeps between tab staves.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): 1.3 tab staves a keystroke at 21.06 bites each (max 42), and all 2,395 lists
    /// built were unreachable by the time the render that built them returned. The lists and
    /// their growth ladders were 1,830 B a keystroke, 0.05% of it.
    /// <para>
    /// RENTING TAKES IT OUT OF THE DRAWER (session 421's idiom), THE CLEARING IS ON GIVE
    /// (session 456) — a list given back dirty would bite the next tab staff's string lines
    /// wherever this staff's digits stood. The drawing has no exit before the give; a drawing
    /// that threw would lose the list instead of mixing it. The bites are value tuples, so the
    /// drawer pins nothing but its capacity.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static List<(int StringIndex, double Left, double Right)>? t_digitGaps;

    /// <summary>Takes the thread's bite list, or makes the thread's first.</summary>
    private static List<(int StringIndex, double Left, double Right)> RentDigitGaps()
    {
        var list = t_digitGaps;
        if (list is null)
            return new List<(int StringIndex, double Left, double Right)>();
        t_digitGaps = null;
        return list;
    }

    /// <summary>Puts a drawn staff's bite list back, emptied, with its capacity.</summary>
    private static void GiveDigitGaps(List<(int StringIndex, double Left, double Right)> list)
    {
        list.Clear();
        t_digitGaps = list;
    }

    /// <summary>
    /// One tab string line, drawn as the segments BETWEEN the fret digits sitting on it.
    /// </summary>
    /// <remarks>
    /// The gaps arrive as x spans already booked by the digits that were drawn, so the hole
    /// is the drawn glyph's own extent and not a second computation of it.
    /// <para>
    /// Overlapping spans (a chord's zigzag can put two digits close on one string) merge
    /// naturally: the cursor only ever moves right, so an overlap collapses into one hole
    /// instead of emitting a negative-width segment.
    /// </para>
    /// <para>
    /// The gaps arrive SORTED by (string, left), and <paramref name="run"/> is where this
    /// string's run starts; the line leaves it at the next string's. Until session 462 each
    /// line filtered and ordered the whole list itself (<c>Where</c> then <c>OrderBy</c>: a
    /// closure, a delegate, two iterators and three buffers per string line). ⚠️ THE ONE SORT
    /// IS NOT STABLE AND NEED NOT BE: of two gaps with the same left on one string, only the
    /// first can draw (the second's left is no longer past the cursor), and the cursor leaves
    /// them at the larger right in either order — so the segments drawn are the ones the
    /// stable <c>OrderBy</c> drew.
    /// </para>
    /// </remarks>
    private static void DrawTabStringLine(double left, double right, double y, int stringIndex,
        List<(int StringIndex, double Left, double Right)> digitGaps, ref int run,
        IDrawingContext gc)
    {
        while (run < digitGaps.Count && digitGaps[run].StringIndex < stringIndex)
            run++;
        int end = run;
        while (end < digitGaps.Count && digitGaps[end].StringIndex == stringIndex)
            end++;
        int from = run;
        run = end;
        using var kind = gc.Kind("staffLine");

        double x = left;
        for (int k = from; k < end; k++)
        {
            var gap = digitGaps[k];
            if (gap.Right <= x) continue;              // already behind the cursor
            if (gap.Left > x)
                gc.DrawLine(x, y, Math.Min(gap.Left, right), y,
                    Color.Black, EngravingDefaults.StaffLineThickness);
            x = gap.Right;
            if (x >= right) return;
        }
        if (x < right)
            gc.DrawLine(x, y, right, y, Color.Black, EngravingDefaults.StaffLineThickness);
    }

    private static void DrawTabMeasure(ScoreTextMetrics fonts, Measure measure, MeasureLayout ml,
        double staffY, int[] tuning, int stringCount, int octaveShift,
        Staff staff, int staffIndex, int voiceNumber,
        HashSet<(int Staff, int Voice, int Measure, int Item)> beamedItems, IDrawingContext gc,
        List<(int StringIndex, double Left, double Right)> digitGaps,
        double pageHeight, ScoreLayout layout, bool atLineStart = false)
    {
        // The first sounding item of a line-starting measure is where a tie can have
        // been split by the line break (a tie's two ends are always adjacent, so a
        // target any later in the line has its source on the same line).
        int firstSoundingIndex = -1;
        if (atLineStart)
            for (int j = 0; j < measure.Items.Length; j++)
                if (measure.Items[j] is (NoteItem or ChordItem) and not { GraceTime: true })
                {
                    firstSoundingIndex = j;
                    break;
                }
        bool useColumnTiming = !ml.Columns.IsDefaultOrEmpty && ml.Columns.Length > 0;
        var currentTiming = Fraction.Zero;
        double stringSpace = EngravingDefaults.TabStringSpace(stringCount);
        // A tab stem's direction comes from the STRING (the tab head), not the notated
        // pitch, so a bass run on the bottom strings points up like LilyPond.
        var dirGeom = new TabStaffGeometry(fonts,
            staff.Tuning ?? TuningType.Guitar, staffY, staff.TabSourceClef, staff.Transposition);
        // `tab … as numbers`: fret digits only — no stems, dots or rests (beams and
        // tuplet brackets are suppressed at their own draw sites). Ties are suppressed in
        // ElementCoordinator.LayoutTies, so they are out of the skylines too.
        bool numbersOnly = staff.TabNumbersOnly;

        for (int i = 0; i < measure.Items.Length; i++)
        {
            var item = measure.Items[i];
            // Grace time is drawn by GraceNoteEngraver, which knows to draw a tab grace as a
            // SMALL fret number (GraceNoteLayout.Tuning) — see the notation staff's skip in
            // SharedRenderer.CollectStaffItems for why this one exists and when it goes.
            if (item.GraceTime)
                continue;
            double columnX = useColumnTiming
                ? ml.X + ml.GetXForTiming(currentTiming)
                : (i < ml.Items.Length ? ml.X + ml.Items[i].X : ml.X);
            currentTiming += item.Duration;
            // The fret digit sits under the notehead CENTRE; the stem shares the
            // companion notation staff's stem x (notehead edge). See TabHeadCenterOffset.
            double itemX = columnX + EngravingDefaults.TabHeadCenterOffset;

            // Match this position against the beamed set (offset-independent),
            // keyed by voice so each voice's beams suppress only its own flags.
            bool isBeamed = beamedItems.Contains((staffIndex, voiceNumber - 1, ml.MeasureIndex, i));

            switch (item)
            {
                case NoteItem note:
                    // A note below the tab's lowest string can't be fretted — show
                    // nothing (no digit, no stem) rather than a wrong open string.
                    if (note.TabHidden)
                        break;
                    // A slash note is rhythm with no string: its stem, no digit
                    // (NoteItem.IsPitchlessSlash; owner's decision 2026-10-01).
                    // LILYSHARP-OWN: LilyPond has no pitchless note — its slash is a style on
                    // a written pitch, which a TabStaff frets like any other.
                    if (note.IsPitchlessSlash)
                    {
                        if (!numbersOnly)
                            DrawUnbeamedTabStem(fonts, note, note.BaseDuration, dirGeom.TabStemUp(note),
                                columnX, staffY, staff, isBeamed, gc, pageHeight);
                        break;
                    }
                    // A tie's destination keeps its rhythm (stem/beam) but hides
                    // its fret number — the held string is not re-struck. When the
                    // tie was SPLIT by a line break (the target opens the line), or
                    // the note carries \repeatTie, the fret prints in PARENTHESES
                    // instead: the reader re-entering mid-hold needs the number.
                    // LILYPOND-REF: scm/tablature.scm:186-224 tab-note-head::handle-ties
                    //   — tied + at-line-begin? or repeat-tied? → 'parenthesized #t;
                    //   plain tied → 'transparent. (The span-start branch — a slur or
                    //   glissando starting at the tie's end — is not wired here.)
                    // ⚠️ LILYSHARP-OWN on a FULL tab, and deliberately so (USER DECISION,
                    //   HANDOFF §2 T and session 636): \tabFullNotation takes handle-ties off
                    //   (scm/scheme-engravers.scm:2196-2200 Tab_tie_follow_engraver), so
                    //   LilyPond prints a full tab's tied-to digit. Lily# hides it on every
                    //   tab. Not a defect to file.
                    if (!note.IsTieTarget && !note.HasRepeatTie)
                        DrawTabNote(fonts, note.Midi, itemX, staffY,
                            tuning, note.StringNumber, octaveShift, stringSpace, note.SourcePosition,
                            numbersOnly ? 0 : note.Dots, gc, digitGaps, note.IsDead,
                            harmonic: note.HarmonicFret > 0, scale: TabCueScale(note));
                    else if (note.HasRepeatTie || (note.IsTieTarget && i == firstSoundingIndex))
                        DrawTabNote(fonts, note.Midi, itemX, staffY,
                            tuning, note.StringNumber, octaveShift, stringSpace, note.SourcePosition,
                            numbersOnly ? 0 : note.Dots, gc, digitGaps, note.IsDead,
                            parenthesized: true, scale: TabCueScale(note));
                    if (!numbersOnly)
                        DrawUnbeamedTabStem(fonts, note, note.BaseDuration, dirGeom.TabStemUp(note),
                            columnX, staffY, staff, isBeamed, gc, pageHeight);
                    break;
                case ChordItem chord:
                    // The dots are gated exactly as a single note's are one arm up: `as
                    // numbers` draws fret digits and nothing of the rhythm. ⚠️ THIS ARM PASSED
                    // NO GATE until 2026-09-02 and a dotted chord drew its dots on a numbers
                    // tab (owner report, tab-dot.lys — `<c e g>4.` printed "0·").
                    DrawTabChord(fonts, chord, itemX, staffY, tuning, octaveShift, stringSpace,
                        numbersOnly ? 0 : chord.Dots, gc, digitGaps, opensLine: i == firstSoundingIndex,
                        // ⚠️ On a NUMBERS tab only. A full tab draws the chord's tie bows from digit
                        // to digit and keeps the held digits they end on (TabChordTieTests, the
                        // test/tab-chord-tie fixture; LilyPond's \tabFullNotation prints them too).
                        hideTied: numbersOnly);
                    if (!numbersOnly)
                        DrawUnbeamedTabStem(fonts, chord, chord.BaseDuration, dirGeom.TabStemUp(chord),
                            columnX, staffY, staff, isBeamed, gc, pageHeight);
                    break;
                // A SPACER draws nothing here either: the notation arm has read
                // `!rest.IsSpacer` since it first drew rests (SharedRenderer.Noteheads), and
                // this arm did not — so the blank measures a 3+-bar percent repeat body
                // leaves after its single slash (MeasureCollector.ProcessRepeatExpression
                // fills them with spacer rests) printed a WHOLE REST on the tab, under
                // nothing, while the notation staff of the same book stayed blank. LilyPond
                // prints nothing there on either staff (measured 2026-09-02, the owner's
                // Billie Jean bassTab book, bars 8-10 / 12-14). Same shape as the dotted
                // chord gate the day before: one rule, two arms, one of them not asking.
                // ⚠️ AND THE SAME ARM DID NOT ASK THE MULTI-MEASURE-REST QUESTION EITHER
                // (user report 2026-09-29, a bass tab's five `R1` bars): a whole-bar R gets its
                // symbol from DrawMultiMeasureRests, so drawing the bar's own rest too printed
                // two whole rests a hair apart — the symbol then sat half a space high (its
                // middle and positions read in notation spaces, MultiMeasureRestLayout.LineSpacing)
                // and the pair read as a whole rest beside a half rest. The notation arm has
                // asked IsMmrCovered since the symbol pass existed (SharedRenderer.Noteheads).
                case RestItem rest when !numbersOnly && !rest.IsSpacer
                    && !IsMmrCovered(layout, staffIndex, voiceNumber - 1, ml.MeasureIndex):
                    // In \tabFullNotation whole and half rests ATTACH to a staff line, just
                    // like on the notation staff — a bar floating in a gap looks wrong. The
                    // central inter-line space holds both: the HALF rest SITS ON the lower
                    // central line (body above), the WHOLE rest HANGS FROM the upper one
                    // (body below). Shorter rests (glyphs that span a line) stay centred on
                    // the tab's vertical middle. `staffY + k*stringSpace` is the k-th line.
                    int restValue = LilySharp.Core.Svg.Layout.GlyphMetrics.NoteValueOf(rest.BaseDuration);
                    // staffY is Y-up; lines below it are at smaller Y-up, and DrawRest's
                    // own +1/+2 origin offsets are now −1/−2, so the synthetic origins
                    // passed here flip sign to match.
                    double lowerCentralLineY = staffY - (stringCount / 2) * stringSpace;
                    // dotOffset null: a tab rest keeps the solo default — the dot column
                    // is a notation-staff device and no tab book has bound one.
                    // Position 0 is what these three calls pass for the ledger question,
                    // and it is the true answer rather than a stand-in: the ledgered cut
                    // of a rest glyph is for one that lands OFF a staff line, and the two
                    // that could take it are seated ON a tab line right here by
                    // construction (the half on the lower central line, the whole hanging
                    // from the upper). Shorter rests never carry a ledger at any position.
                    // LILYPOND-REF: lily/rest.cc:170-185 Rest::glyph_name is_ledgered.
                    const double onATabLine = 0.0;
                    // The synthetic origins below are built for DrawRest's FIVE-LINE letter
                    // (−1 / −2 off the frame's top), so that is the line count handed in —
                    // the tab's own lines are the strings, seated here by construction.
                    const int fiveLineFrame = 5;
                    if (restValue == 2)      // half: DrawRest origin (its bottom) at staffY−2
                        DrawRest(rest, itemX, lowerCentralLineY + 2.0, fiveLineFrame, null, gc, onATabLine);
                    else if (restValue == 1) // whole: DrawRest origin (its top) at staffY−1
                        DrawRest(rest, itemX, lowerCentralLineY + stringSpace + 1.0, fiveLineFrame, null, gc, onATabLine);
                    else
                    {
                        var restBBox = LilySharp.Core.Svg.Layout.GlyphMetrics.GetRestBBox(rest, restValue);
                        double tabMiddle = staffY - (stringCount - 1) * stringSpace / 2.0;
                        double restOriginY = tabMiddle - (restBBox.Top + restBBox.Bottom) / 2.0;
                        DrawRest(rest, itemX, restOriginY + 2.0, fiveLineFrame, null, gc, onATabLine);
                    }
                    break;
            }
        }
    }

    /// <summary>
    /// Stem (and flag for eighths and shorter) for a tab note that is NOT part of
    /// a beam group — beamed notes get their stem from <see cref="DrawBeams"/>.
    /// The stem sits at the companion notation staff's stem x (its notehead edge,
    /// via StemUpAttachX/StemDownAttachX from the note column) so the two staves'
    /// stems line up on one vertical; the fret digit, centred a
    /// <see cref="EngravingDefaults.TabHeadCenterOffset"/> to the right of the
    /// column, still catches the stem. Whole notes carry no stem.
    /// </summary>
    private static void DrawUnbeamedTabStem(ScoreTextMetrics fonts, MusicItem item, Fraction baseDuration,
        bool stemUp, double columnX, double staffY, Staff staff,
        bool isBeamed, IDrawingContext gc, double pageHeight)
    {
        int noteValue = baseDuration.Denominator;
        if (baseDuration.Numerator != 1) noteValue = 1;
        if (noteValue < 2 || isBeamed)
            return; // whole notes have no stem; beamed notes are drawn elsewhere.

        // Both ends are TabStaffGeometry's, not this method's — the articulation engraver
        // has to place scripts clear of this stem and the skyline has to reserve it, and a
        // second spelling here is exactly what let the engraver's non-beamed branch have no
        // stem term at all. The NEAR end is where LilyPond draws the stem from (the digit's
        // far edge, TabConstants.StemBeginOffset); the FAR end is LilyPond's stem end, a
        // function of the head's string and the duration alone (UnbeamedStemTipY) — so the
        // visible stem is shorter than a notation stem of the same value by the digit it
        // starts behind, and its tip is where that notation stem's would be.
        // The axis the digits are placed around — see TabStemX for why it is not the
        // companion notation stem's x any more.
        double stemX = TabStemX(columnX);
        // Device frame (Y down, top string at pageHeight − staffY) for both ends, then lift
        // to the page Y-up frame.
        var geom = new TabStaffGeometry(fonts, staff.Tuning ?? TuningType.Guitar, pageHeight - staffY,
            staff.TabSourceClef, staff.Transposition);
        int headString = geom.StemHeadString(item, stemUp);
        double stemBegin = TabConstants.StemBeginOffset(fonts, geom.StringCount, item);
        double nearYDev = geom.StringY(headString) + (stemUp ? -stemBegin : stemBegin);
        if (geom.UnbeamedStemTipY(item, stemUp, headString) is not { } farYDev)
            return;
        double nearY = pageHeight - nearYDev;
        double farY = pageHeight - farYDev;

        if (noteValue == 2)
        {
            // Half note: a DOUBLE stem distinguishes it from a quarter on a tab
            // staff, where the fret number carries no notehead shape to read the
            // duration from.
            // LILYPOND-REF: scm/tablature.scm:97-111
            // tabvoice::make-double-stem-width-for-half-notes — LilyPond widens the Stem's
            // X-extent to `single-stem-width + separation` and centres it, so the two lines'
            // centres end up `separation` apart; `double-stem-separation` defaults to 0.5
            // (the :107 fallback). Measured on 2.26.0: stem-line centres exactly 0.5 apart
            // (tablature-double-stem-tremolo twin, 17.44/17.94).
            const double halfGap = EngravingDefaults.TabDoubleStemSeparation / 2;
            using var kind = gc.Kind("stem");
            gc.DrawLine(stemX - halfGap, nearY, stemX - halfGap, farY, Color.Black, EngravingDefaults.StemThickness);
            gc.DrawLine(stemX + halfGap, nearY, stemX + halfGap, farY, Color.Black, EngravingDefaults.StemThickness);
        }
        else
        {
            using var kind = gc.Kind("stem");
            gc.DrawLine(stemX, nearY, stemX, farY, Color.Black, EngravingDefaults.StemThickness);
        }

        // The tremolo is the Stem's grob on a tab staff exactly as on a notation
        // staff — stem-tremolo.cc has no staff-kind branch, so the one DrawTremolo
        // serves both; the stack centres on the stem's X, which the double stem
        // straddles symmetrically (make-double-stem-width-for-half-notes widens
        // the extent about its centre). This call was MISSING outright: a tab
        // tremolo (`a2:32` under \tabFullNotation) drew its (double) stem with no
        // slashes — the tab twin of the chord path's once-missing call.
        // LILYPOND-REF: lily/stem-tremolo.cc — geometry reads only the stem/flag.
        int tremoloBeams = item switch
        {
            NoteItem n => n.TremoloBeams,
            ChordItem c => c.TremoloBeams,
            _ => 0,
        };
        if (tremoloBeams > 0)
            DrawTremolo(stemX, farY, stemUp, noteValue, tremoloBeams,
                hasFlag: noteValue >= 8, gc: gc);

        if (noteValue >= 8)
        {
            var flag = MusicGlyphs.Flag(noteValue, stemUp);
            if (flag.HasValue)
                // Same term as a notation staff's: the Flag grob and its rule do not change
                // with the staff kind (LayoutUtilities.FlagDrawX). A cue's flag is a cue's,
                // its face and size as the notation staff draws it (DrawNote's flag).
                using (GrobFontSize.IsReduced(item)
                       ? gc.MusicFace(GrobFontSize.DesignOf(item, SizedGrob.Flag))
                       : NullScope.Instance)
                    gc.DrawGlyph(Music(flag.Value), LayoutUtilities.FlagDrawX(stemX),
                        LayoutUtilities.FlagPlacementY(farY, stemUp),
                        FontSize * GrobFontSize.ScaleOf(item, SizedGrob.Flag), null);
        }
    }

    // Tab fret numbers are drawn a notch larger than the historical 1.6 so they
    // read clearly; the chord-collision shifts below keep the bigger digits from
    // overlapping. Background/clearance dimensions scale with this.
    // Single source: TabConstants (shared with the tie/grace layout so they can't desync),
    // read through the score's plan since 2026-09-09 (fonts { tab step … }).
    private static double TabFretEm(ScoreTextMetrics fonts, int stringCount) => TabConstants.FretEm(fonts, stringCount);

    /// <summary>Grace fret digits relative to the normal fret size — just slightly
    /// smaller, so the grace reads as a grace without becoming illegible.</summary>
    private const double TabGraceFretScale = TabConstants.GraceFretScale;

    /// <summary>
    /// Half-extents left and right of a tab note/chord's column X, spanning its
    /// fret digits INCLUDING the chord zigzag column offsets. The spacing engine
    /// prices this into the shared note columns so adjacent tab digits do not
    /// overprint. Tab fret numbers are a Lily# enlargement (LilyPond's are tiny
    /// and unspaced), so this width has no LilyPond analogue — it is designed on
    /// the "digits must not overlap" principle that also drives the zigzag itself.
    /// <para>
    /// ⚠️ THE GLYPH'S OWN REACH, WITH NO PADDING IN IT. Clear air between neighbouring
    /// columns belongs to the gap BETWEEN them
    /// (<see cref="LilySharp.Core.Svg.Layout.TabConstants.ColumnGap"/>, applied in
    /// SpacingRules), not to the column's extent: an extent is also what the FIRST note of a
    /// line is placed from, and padding folded in here pushed
    /// <c>line-start.time-to-first-note.tab-*</c> off LilyPond by 0.023550 — a measured point,
    /// moved by a quantity that has nothing to do with a neighbour that is not there.
    /// </para>
    /// </summary>
    internal static (double Left, double Right) TabItemHalfExtent(
        ScoreTextMetrics fonts, MusicItem item, int[] tuning, int octaveShift)
    {
        switch (item)
        {
            case NoteItem n:
            {
                var (_, fret) = Tunings.CalculateFret(
                    n.Midi + octaveShift, tuning, n.StringNumber ?? 0);
                double half = TabChordColumns.FretWidth(fonts, tuning.Length, fret) / 2;
                // A harmonic's angle brackets are its glyph's reach too (DrawTabFret), or two
                // neighbouring harmonics print bracket on bracket (owner-approved 2026-11-13,
                // grammar evaluation 3).
                if (n.HarmonicFret > 0)
                    half += TabTieParenClearance;
                return (half, half);
            }
            case ChordItem c when c.Notes.Length > 0:
                return TabChordHalfExtent(fonts, c, tuning, octaveShift);
            default:
                return (0, 0);
        }
    }

    // ⚠️ A METHOD OF ITS OWN because its lambda captures `octaveShift`, a PARAMETER — so the
    // closure's environment was built at the entry of TabItemHalfExtent, and paid by every
    // single note and rest that never reaches a chord: 737 B a keystroke over the tab corpus
    // (session 469, A/B of this file alone).
    private static (double Left, double Right) TabChordHalfExtent(
        ScoreTextMetrics fonts, ChordItem c, int[] tuning, int octaveShift)
    {
        var alloc = Tunings.CalculateChordFrets(
                c.Notes.Select(cn => (cn.Midi + octaveShift, cn.StringNumber)).ToList(), tuning);
        var notes = alloc
            .Select(p => (str: p.stringNum, fret: p.fret))
            .OrderBy(p => p.str)
            .ToList();
        double[] dx = TabChordColumns.Offsets(fonts, tuning.Length, notes);
        double left = 0, right = 0;
        for (int i = 0; i < notes.Count; i++)
        {
            double half = TabChordColumns.FretWidth(fonts, tuning.Length, notes[i].fret) / 2;
            // The touched member of an artificial harmonic: its angle brackets (DrawTabChord).
            for (int k = 0; k < alloc.Length; k++)
                if (alloc[k].stringNum == notes[i].str && c.Notes[k].Notehead == NoteheadStyle.Harmonic)
                {
                    half += TabTieParenClearance;
                    break;
                }
            left = Math.Max(left, -dx[i] + half);
            right = Math.Max(right, dx[i] + half);
        }
        return (left, right);
    }

    private static void DrawTabNote(ScoreTextMetrics fonts, int midi,
        double x, double staffY, int[] tuning, int? stringNumber, int octaveShift,
        double stringSpace, int sourcePosition, int dots, IDrawingContext gc,
        List<(int StringIndex, double Left, double Right)> digitGaps, bool isDead = false,
        bool parenthesized = false, bool harmonic = false, double scale = 1)
    {
        int midiPitch = midi + octaveShift;
        var (stringNum, fret) = Tunings.CalculateFret(midiPitch, tuning, stringNumber ?? 0);
        DrawTabFret(fonts, tuning.Length, fret, stringNum, x, staffY, stringSpace, sourcePosition, gc, digitGaps, isDead,
            parenthesized, harmonic, scale: scale);
        double noteY = staffY - (stringNum - 1) * stringSpace;
        double digitWidth = isDead
            ? TabDeadHeadWidth * scale
            : LilySharp.Core.Svg.Layout.TabConstants.FretGlyphWidth(fonts, tuning.Length,
                fret.ToString(System.Globalization.CultureInfo.InvariantCulture), TabFretEm(fonts, tuning.Length) * scale);
        // A harmonic's dots stand past its right angle bracket, not in it.
        if (harmonic)
            digitWidth += 2 * TabTieParenClearance;
        DrawTabAugmentationDots(dots, x, digitWidth, noteY, stringSpace, sourcePosition, gc);
    }

    /// <summary>
    /// The tab's dead note is the coda of the notation staff's: LilyPond's TabNoteHead with
    /// style <c>cross</c> prints the <c>noteheads.s2cross</c> glyph (whatever the duration)
    /// at the grob's own font-size, −2, whited out of the string. Session 562; the page drew
    /// a bold "×" of the fret face until then.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/tablature.scm:22-28 tab-note-head::calc-glyph-name — <c>cross</c>
    ///   → "2cross"; :32-38 tab-note-head::whiteout-if-style-set — the glyph is printed by
    ///   ly:note-head::print inside a whiteout box.
    /// LILYPOND-REF: scm/define-grobs.scm:3717-3746 TabNoteHead tab-note-head-interface —
    ///   <c>(font-size . -2)</c> (:3739), <c>(whiteout . #t)</c> (:3743).
    /// MEASURED (2.26.0, Lab sessions/p562/dead-lp.log, the fixture's twin): the tab's
    ///   cross head extends 0 … 1.0325 in X and ±0.4387 in Y — the s2cross box (0 … 1.3042,
    ///   ±0.545, the same as the black head's) at magstep(−2) = 0.7937.
    /// </remarks>
    private const int TabDeadHeadFontSizeStep = -2;

    /// <summary>
    /// A fret number written inside <c>cue { }</c> against an ordinary one's: the cue's magstep
    /// (<see cref="EngravingDefaults.CueScale"/>, <c>layout { cueSize }</c>), 1 outside a cue.
    /// </summary>
    /// <remarks>
    /// MEASURED (2.26.0, Lab sessions/p1447/cue/lp/qa-fixed — the cue in a TabVoice of
    ///   <c>fontSize = #-4</c>): the cue's "0" at 1.1000 against the full numbers' 1.7459 =
    ///   magstep(−4); the cue's grace "3" at 0.8729 against an ordinary grace's 1.3862, the same
    ///   magstep (TabGraceDigits). The TabNoteHead takes the context's fontSize on top of its own.
    /// LILYSHARP-OWN: only the SIZE follows the cue — the number keeps an ordinary one's centre
    ///   (<see cref="EngravingDefaults.TabHeadCenterOffset"/>), the axis the tab's stem, beam,
    ///   slurs and spacing read — so the room it takes is an ordinary number's. Until session
    ///   1447 a cue's number was an ordinary one's size outright.
    /// </remarks>
    private static double TabCueScale(MusicItem item) => TabConstants.CueScaleOf(item);

    /// <summary>
    /// A STRUCK chord member's fret number (<c>&lt;c' e' g'@struck&gt;</c>,
    /// <see cref="ChordNoteInfo.IsStruck"/>) against a full one's: the twin's
    /// <c>\tweak font-size</c> (the cue's step) replaces the TabNoteHead's own −2, so the number
    /// is magstep(cue − (−2)) of a full one — magstep(−2) at the default cue size.
    /// </summary>
    /// <remarks>
    /// MEASURED (2.26.0, Lab sessions/p1332/beam/tab1.ly, lp-tab1.svg): the struck g' as "3" at
    ///   1.3862 against the full numbers' 1.7459 (0.794), its left 0.0205 left of where a full
    ///   "3" would begin, its baseline 0.119 higher (centred on the string as a full one).
    /// </remarks>
    private static double TabStruckScale =>
        LilySharp.Core.Svg.Layout.EmmentalerDesignSize.Magstep(EngravingDefaults.CueFontSizeStep - TabDeadHeadFontSizeStep);

    /// <summary>Where a TabNoteHead centres its number: <c>head-offset</c> (3/5) of the width of
    /// an "8" at its own size.</summary>
    /// <remarks>LILYPOND-REF: scm/tablature.scm:249-271 tab-note-head::print — ref-grob "8",
    /// column-offset = offset-factor × its X extent, the stencil centred and moved by it;
    /// scm/define-grobs.scm:3731 <c>(head-offset . 3/5)</c>.</remarks>
    private const double TabHeadOffsetFactor = 3.0 / 5.0;
    private static readonly double TabDeadHeadScale =
        LilySharp.Core.Svg.Layout.EmmentalerDesignSize.Magstep(TabDeadHeadFontSizeStep);
    // The twenty's, named: a TabNoteHead is not a NoteHead, so NoteHead.scale (the font-less
    // overload's StaffHeadFont) must not reach it. Read each time, NOT a static: the head is drawn
    // in the render's music font (MusicFont.Current, per thread), and a static took the font of
    // whichever render touched this class first — after a Bravura score, every later Emmentaler
    // dead tab head stood 0.05 off (CI 2026-11-27, test/dead-note: 20.73 vs 20.78; reproduced with
    // `lysc svg --batch`, a Bravura book first).
    private static double TabDeadHeadWidth =>
        LilySharp.Core.Svg.Layout.GlyphMetrics.GetNoteheadBBox(MusicFont.Current.DesignAt(0), 4).Width * TabDeadHeadScale;

    /// <summary>
    /// Draws a note/chord-row's augmentation dots to the RIGHT of its fret digit,
    /// nudged into the space ABOVE the string line (never centred on the line, where
    /// they overprint it). The fret number sits on a line, so — exactly like a
    /// notehead on a staff line — its dot moves off the line by one position (half a
    /// staff space); LilyPond's Dot_configuration prefers the UP direction for that
    /// move, so the dot lands above the digit. The tab fret number carries no
    /// notehead, so the dot is the only dotted-value cue; the stem/flag show the base
    /// duration.
    /// LILYPOND-REF: lily/dot-configuration.cc Dot_configuration::badness — on-line
    ///   dots displaced by one position, UP preferred.
    /// </summary>
    private static void DrawTabAugmentationDots(int dots, double digitCenterX,
        double digitWidth, double noteY, double stringSpace, int sourcePosition, IDrawingContext gc)
    {
        if (dots <= 0) return;
        double dotWidth = MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot).Width;
        double dotStartX = digitCenterX + digitWidth / 2 + EngravingDefaults.DotPadding(dotWidth);
        // One position off the line = half a staff space; on a tab the staff space is
        // the string gap. UP is larger Y-up.
        double dotY = noteY + stringSpace / 2;
        using (gc.Source(sourcePosition))
            for (int d = 0; d < dots; d++)
                gc.DrawGlyph(Music(MusicGlyph.AugmentationDot),
                    dotStartX + d * 2 * dotWidth, dotY, FontSize, null);
    }

    /// <summary>
    /// A tab item's ring box for a <c>@todo</c> (DrawTodoMarks): its fret digits — each as
    /// <see cref="DrawTabFret"/> sets it, on its string, at its width, a chord's at their zigzag
    /// columns — in the ring's frame (X on the page, Y over the staff middle the ring reads,
    /// the notation staff's StaffHeight/2 below the top line). Null for anything that draws no
    /// digit (a rest goes round its glyph as on any staff).
    /// </summary>
    internal static (double Left, double Right, double Bottom, double Top)? TabTodoInkBox(
        ScoreTextMetrics fonts, Staff staff, MusicItem item, double xColumn)
    {
        int[] tuning = Tunings.GetTuning(staff.Tuning ?? TuningType.Guitar);
        int n = tuning.Length;
        double space = EngravingDefaults.TabStringSpace(n);
        int shift = Tunings.SoundingShift(staff.TabSourceClef, staff.Transposition);
        double em = TabFretEm(fonts, n);
        double digitHeight = LilySharp.Core.Svg.Layout.TabConstants.FretDigitHeight(fonts, n);
        double axis = xColumn + EngravingDefaults.TabHeadCenterOffset;
        double YOf(int str) => StaffHeight / 2 - (str - 1) * space;
        double WidthOf(int fret) => LilySharp.Core.Svg.Layout.TabConstants.FretGlyphWidth(fonts, n,
            fret.ToString(System.Globalization.CultureInfo.InvariantCulture), em);

        double left = double.PositiveInfinity, right = double.NegativeInfinity;
        double bottom = double.PositiveInfinity, top = double.NegativeInfinity;
        void Add(double cx, int str, double width, double height)
        {
            left = Math.Min(left, cx - width / 2);
            right = Math.Max(right, cx + width / 2);
            bottom = Math.Min(bottom, YOf(str) - height / 2);
            top = Math.Max(top, YOf(str) + height / 2);
        }
        switch (item)
        {
            case NoteItem { TabHidden: false, IsPitchlessSlash: false } note:
            {
                var (str, fret) = Tunings.CalculateFret(note.Midi + shift, tuning, note.StringNumber ?? 0);
                if (note.IsDead)
                    Add(axis, str, TabDeadHeadWidth, TabDeadHeadHeight);
                else
                    Add(axis, str, WidthOf(fret), digitHeight);
                break;
            }
            case ChordItem { Notes.Length: > 0 } chord:
            {
                var notes = Tunings.CalculateChordFrets(
                        chord.Notes.Select(cn => (cn.Midi + shift, cn.StringNumber)).ToList(), tuning)
                    .Select(p => (str: p.stringNum, fret: p.fret)).OrderBy(p => p.str).ToList();
                double[] dx = TabChordColumns.Offsets(fonts, n, notes);
                for (int i = 0; i < notes.Count; i++)
                    Add(axis + dx[i], notes[i].str, WidthOf(notes[i].fret), digitHeight);
                break;
            }
            default:
                return null;
        }
        return left <= right ? (left, right, bottom, top) : null;
    }

    /// <summary>The tab's dead-note head's height — its box (TabDeadHeadWidth's remarks)
    /// at magstep(−2).</summary>
    private static double TabDeadHeadHeight =>
        LilySharp.Core.Svg.Layout.GlyphMetrics.GetNoteheadBBox(MusicFont.Current.DesignAt(0), 4).Height * TabDeadHeadScale;

    /// <summary>
    /// Draws one fret number (with its string-line-occluding background) at the
    /// given string line and x. Chord notes share this after their x is shifted.
    /// </summary>
    private static void DrawTabFret(ScoreTextMetrics fonts, int stringCount, int fret, int stringNum, double x, double staffY,
        double stringSpace, int sourcePosition, IDrawingContext gc,
        List<(int StringIndex, double Left, double Right)> digitGaps, bool isDead = false,
        bool parenthesized = false, bool harmonic = false, bool struck = false, double scale = 1)
    {
        // String 1 (highest pitch) is the TOP tab line; string N the bottom
        // (device down = smaller Y-up).
        double noteY = staffY - (stringNum - 1) * stringSpace;
        // A dead (muted) note shows the cross head in place of the fret number
        // (TabDeadHeadWidth's remarks); its string gap is the glyph's own box.
        string fretText = fret.ToString();
        // A cue's number is a cue's size (TabCueScale); a struck member's shrinks from there.
        double fretEm = TabFretEm(fonts, stringCount) * scale;
        if (struck && !isDead)
        {
            // A STRUCK member's number (TabStruckScale) is smaller, and stands left of a full one's
            // centre by what its smaller reference '8' takes off the head offset.
            x -= TabHeadOffsetFactor * LilySharp.Core.Svg.Layout.TabConstants.FretGlyphWidth(fonts, stringCount, "8", fretEm)
                * (1 - TabStruckScale);
            fretEm *= TabStruckScale;
        }
        // The parentheses (or a harmonic's brackets) stand the digit's own height: a cue's and a
        // struck member's are smaller with the number, their bows' bulge and stroke are not.
        double parenScale = fretEm / TabFretEm(fonts, stringCount);
        double bgWidth = isDead
            ? TabDeadHeadWidth * scale
            : LilySharp.Core.Svg.Layout.TabConstants.FretGlyphWidth(fonts, stringCount,
                fret.ToString(System.Globalization.CultureInfo.InvariantCulture), fretEm);

        // The string line is BROKEN around the digit rather than painted over: the span is
        // booked here and DrawTabStringLines emits the segments either side of it.
        // ⚠️ THE OLD FORM WAS AN OPAQUE BOX, and it had two faults an occluder always has.
        // It depended on a COLOUR — it was the only opaque light element in the document, so
        // a viewer that themes a page by inverting it turned the box black and every fret
        // number sat in a hole (fixed once by giving the page a background to match, but only
        // ever as a match). And it was as tall as the DIGIT, which at any size past about
        // 2.08 is taller than the 1.5 string gap, so it blanked pieces of the NEIGHBOURING
        // lines too — the ceiling that stopped the digits growing. A gap has neither
        // problem: it spends no colour, and it is confined to the digit's own line.
        double gapPad = parenthesized || harmonic ? TabTieParenClearance : 0;
        digitGaps.Add((stringNum - 1, x - bgWidth / 2 - gapPad, x + bgWidth / 2 + gapPad));

        using (gc.Source(sourcePosition))
        {
            if (isDead)
            {
                // The s2cross glyph, its box centred on the column like the digit is: the
                // glyph's origin is its left edge and its Y extent is symmetric about the
                // string (the box measured in TabDeadHeadWidth's remarks).
                gc.DrawGlyph(Music(MusicGlyph.NoteheadXBlack), x - bgWidth / 2, noteY,
                    FontSize * TabDeadHeadScale * scale, Color.Black);
                if (harmonic)
                    DrawTabFretParens(fonts, stringCount, x, noteY, bgWidth, parenScale, gc, TabHarmonicAngularity);
                else if (parenthesized)
                    DrawTabFretParens(fonts, stringCount, x, noteY, bgWidth, parenScale, gc);
                return;
            }
            // Bold so the fret numbers read clearly over the string lines. The baseline is
            // asked of the FACE so the glyph's ink lands centred on the line.
            double baseY = noteY - LilySharp.Core.Svg.Layout.TabConstants.FretBaselineDrop(
                fonts, stringCount, fretText, fretEm);
            var fretStyle = LilySharp.Core.Svg.Layout.TabConstants.FretStyle(fonts, stringCount);
            // A leading 1 drawn closer to its second digit (TabConstants.LeadingOneTighten): the
            // two digits go down as two runs from the number's left edge, which bgWidth — the
            // same narrowed width — already put at x − bgWidth/2.
            double tighten = LilySharp.Core.Svg.Layout.TabConstants.LeadingOneTighten(
                stringCount, fretText, fretEm);
            if (tighten > 0)
            {
                double left = x - bgWidth / 2;
                double firstAdvance = TextFontMetrics.Advance(fretText[..1], fretEm, sans: false, style: fretStyle);
                gc.DrawText(fretText[..1], left, baseY, fretEm, TextRole.TabFret, fretStyle,
                    TextAnchor.Start, Color.Black);
                gc.DrawText(fretText[1..], left + firstAdvance - tighten, baseY, fretEm,
                    TextRole.TabFret, fretStyle, TextAnchor.Start, Color.Black);
            }
            else
            {
                gc.DrawText(fretText, x, baseY, fretEm, TextRole.TabFret, fretStyle,
                    TextAnchor.Middle, Color.Black);
            }
            // A harmonic's fret stands in angle brackets (and a tied harmonic's keeps them:
            // one pair is drawn, the harmonic's).
            if (harmonic)
                DrawTabFretParens(fonts, stringCount, x, noteY, bgWidth, parenScale, gc, TabHarmonicAngularity);
            else if (parenthesized)
                DrawTabFretParens(fonts, stringCount, x, noteY, bgWidth, parenScale, gc);
        }
    }

    /// <summary>
    /// The angularity of the brackets a HARMONIC's fret stands in — a natural harmonic at a
    /// fret (<c>@harmonic(12)</c>) and the touched member of an artificial one
    /// (<c>&lt;c' f'@harmonic&gt;</c>), owner-approved 2026-11-13 (grammar evaluation 3). The
    /// same bow pair as a tied fret's parentheses with the control points drawn past one
    /// another (0.1 + 0.3 × 2 = 0.7 of the way along, against 0.22), which is what turns the
    /// round bow into the pointed ⟨ ⟩.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:3726-3730 TabNoteHead (tab-note-head-interface) details harmonic-properties —
    ///   (angularity . 2) (half-thickness . 0.075) (padding . 0) (width . 0.25), the
    ///   cautionary-properties' numbers but for the angularity;
    /// LILYPOND-REF: scm/tablature.scm:225-271 tab-note-head::print — is-harmonic? (a
    ///   harmonic-event among the note's articulations, or style harmonic) wraps the digit with
    ///   parenthesize-stencil at those numbers, inside the cautionary pair.
    /// MEASURED by eye against LilyPond 2.26.0 (Lab sessions/p1226/md/eval3/featH/lp2.ly).
    /// </remarks>
    private const double TabHarmonicAngularity = 2;

    // A split/repeat-tied fret's parentheses, sized to the digit box. LilyPond builds
    // them as two filled bow stencils; the bow's page-frame geometry reduces to: the
    // outer edge bulges 4/3 × width from the spine, the inner edge one half-thickness
    // less, and the control points sit 0.1 + 0.3 × angularity of the way along the
    // span — with the TabNoteHead's declared width 0.25 / half-thickness 0.075 /
    // angularity 0.4 that is a 0.3333 outer, 0.2583 inner bulge and 0.22/0.78 stops
    // (all three measured intact on the tabtie-probe twin). Each bow is stroked 0.1
    // with round caps.
    // ⚠️ MEASURED, NOT DERIVED: the spine stands one full line-width (0.1) outside
    //   the digit ink — LP's between-parens span is 1.0877 for a 0.8877 digit, a
    //   0.1000 seam per side (tabtie-probe twin). Deriving it from combine-at-edge
    //   padding 0 + the widened bow extent predicts 0.05; the digit stencil LP
    //   attaches to is evidently wider than its ink by the other half. The
    //   measurement wins; the seam rides Lily#'s own (larger) digit metrics.
    // LILYPOND-REF: scm/stencil.scm:33-114 make-bow-stencil — outer-control =
    //   4/3 · bow-height / length; inner-control = |outer| − thickness/length;
    //   left-control = 0.1 + 0.3 · angularity.
    // LILYPOND-REF: scm/stencil.scm:182-213 make-parenthesis-stencil — the bow pair
    //   over the stencil's Y extent, line-width 0.1.
    // LILYPOND-REF: scm/define-grobs.scm:3721-3735 tab-note-head::print — details
    //   cautionary-properties: (angularity . 0.4) (half-thickness . 0.075)
    //   (padding . 0) (width . 0.25).
    private const double TabTieParenWidth = 0.25;
    private const double TabTieParenHalfThickness = 0.075;
    private const double TabTieParenAngularity = 0.4;
    private const double TabTieParenLineWidth = 0.1;
    /// <summary>How far a paren's ink can reach past the digit ink on each side —
    /// the string-line gap widens by this much: the measured spine seam, the outer
    /// bulge, and the stroke's outward half.</summary>
    private const double TabTieParenClearance =
        TabTieParenLineWidth + 4.0 / 3 * TabTieParenWidth + TabTieParenLineWidth / 2;

    /// <param name="heightScale">The digit's size against an ordinary number's: the bows span
    /// the digit's height, so a cue's (magstep(−4)) and a struck member's are shorter. Their
    /// bulge, thickness and stroke are LilyPond's fixed staff-space numbers at every size.</param>
    /// <remarks>MEASURED (2.26.0, Lab sessions/p1450/paren h1, <c>\harmonicByFret #12</c> on the
    /// first string, ordinary and in the cue's TabVoice of fontSize −4): each bow's half-height
    /// 0.5900 against the cue's 0.3716 (magstep(−4)); the bulge 0.3333/0.2583 in both.</remarks>
    private static void DrawTabFretParens(ScoreTextMetrics fonts, int stringCount, double x, double noteY, double digitWidth,
        double heightScale, IDrawingContext gc, double angularity = TabTieParenAngularity)
    {
        double h = LilySharp.Core.Svg.Layout.TabConstants.FretDigitHeight(fonts, stringCount) / 2 * heightScale;
        double control = 0.1 + 0.3 * angularity;                 // 0.22; a harmonic's 0.7
        double outer = 4.0 / 3 * TabTieParenWidth;               // 0.3333
        double inner = outer - TabTieParenHalfThickness;         // 0.2583
        double c1Y = noteY + h - control * 2 * h;
        double c2Y = noteY - h + control * 2 * h;
        foreach (int dir in stackalloc int[] { -1, 1 })
        {
            double spineX = x + dir * (digitWidth / 2 + TabTieParenLineWidth);
            gc.DrawClosedBezier(
                (spineX, noteY + h),
                (spineX + dir * outer, c1Y),
                (spineX + dir * outer, c2Y),
                (spineX, noteY - h),
                (spineX + dir * inner, c2Y),
                (spineX + dir * inner, c1Y),
                Color.Black, TabTieParenLineWidth);
        }
    }

    /// <summary>
    /// Draws a chord's fret numbers, shifting their x so the (now larger) digits on
    /// neighbouring strings do not overlap — the tab analogue of notehead-collision
    /// resolution. Two-note chords put the SMALLER fret on the left; three-or-more
    /// zigzag between two columns (rather than slanting) so the stack stays compact.
    /// </summary>
    /// <param name="dots">The augmentation dots to draw — the chord's own, or 0 on an
    /// <c>as numbers</c> tab, decided by the caller the way <see cref="DrawTabNote"/>'s
    /// caller decides it (one gate, two item kinds).</param>
    private static void DrawTabChord(ScoreTextMetrics fonts, ChordItem chord, double itemX, double staffY,
        int[] tuning, int octaveShift, double stringSpace, int dots, IDrawingContext gc,
        List<(int StringIndex, double Left, double Right)> digitGaps, bool opensLine = false, bool hideTied = false)
    {
        double scale = TabCueScale(chord);
        // LP-style exclusive allocation: each chord note gets its OWN string
        // (assigned strings first, then highest pitch → highest free string),
        // ordered top string (1) → bottom for the offset pass.
        // LILYPOND-REF: scm/translation-functions.scm determine-frets-and-strings.
        var alloc = Tunings.CalculateChordFrets(
                chord.Notes.Select(cn => (cn.Midi + octaveShift, cn.StringNumber)).ToList(),
                tuning);
        var notes = alloc
            .Select(p => (str: p.stringNum, fret: p.fret))
            .OrderBy(p => p.str)
            .ToList();

        // A dead member shows the cross in place of its fret number, as a single dead note
        // does (found 2026-11-13, grammar evaluation 3: a chord's @dead drew the numbers).
        // The allocation answers in member order, so the strings of the dead ones are read
        // off it before the sort. Each TabNoteHead answers for its own style.
        // LILYPOND-REF: scm/tablature.scm:22-28 tab-note-head::calc-glyph-name
        bool IsDeadString(int str)
        {
            for (int k = 0; k < alloc.Length; k++)
                if (alloc[k].stringNum == str && chord.Notes[k].IsDead)
                    return true;
            return false;
        }

        // …and the touched member of an artificial harmonic shows its fret in angle brackets.
        // LILYPOND-REF: scm/tablature.scm:227-232 is-harmonic? of tab-note-head::print
        bool IsHarmonicString(int str)
        {
            for (int k = 0; k < alloc.Length; k++)
                if (alloc[k].stringNum == str && chord.Notes[k].Notehead == NoteheadStyle.Harmonic)
                    return true;
            return false;
        }

        // …and a member a tie holds prints nothing on a numbers tab (hideTied) — in parentheses
        // where the tie was split by the line break, as a single tied note does
        // (ChordNoteInfo.IsTieTarget; grammar evaluation 4, 2026-11-13).
        bool IsTiedString(int str)
        {
            for (int k = 0; k < alloc.Length; k++)
                if (alloc[k].stringNum == str && chord.Notes[k].IsTieTarget)
                    return true;
            return false;
        }

        // …and a struck member's number is smaller (TabStruckScale).
        bool IsStruckString(int str)
        {
            for (int k = 0; k < alloc.Length; k++)
                if (alloc[k].stringNum == str && chord.Notes[k].IsStruck)
                    return true;
            return false;
        }

        double[] dx = TabChordColumns.Offsets(fonts, tuning.Length, notes);
        for (int i = 0; i < notes.Count; i++)
        {
            bool tied = hideTied && IsTiedString(notes[i].str);
            if (tied && !opensLine)
                continue;
            DrawTabFret(fonts, tuning.Length, notes[i].fret, notes[i].str, itemX + dx[i], staffY, stringSpace,
                chord.SourcePosition, gc, digitGaps, IsDeadString(notes[i].str),
                parenthesized: tied, harmonic: IsHarmonicString(notes[i].str), struck: IsStruckString(notes[i].str),
                scale: scale);
        }

        // Augmentation dots sit to the right of the whole chord (its rightmost digit
        // edge), one per string row — the tab analogue of the notation dot column.
        // The helper puts dots a dot-width past digitCenterX + digitWidth/2, so pass
        // itemX as the centre and 2*(rightEdge - itemX) as the width to land them
        // just past the chord's rightmost digit.
        if (dots > 0)
        {
            double rightEdge = itemX;
            for (int i = 0; i < notes.Count; i++)
                rightEdge = Math.Max(rightEdge, itemX + dx[i] + TabChordColumns.FretWidth(fonts, tuning.Length, notes[i].fret) / 2);
            double alignWidth = 2 * (rightEdge - itemX);
            foreach (var (str, _) in notes)
                DrawTabAugmentationDots(dots, itemX, alignWidth,
                    staffY - (str - 1) * stringSpace, stringSpace, chord.SourcePosition, gc);
        }
    }

    /// <summary>
    /// The x a tab stem stands at: the AXIS the fret digits are placed around — the note
    /// column's digit centre. A chord's zigzag straddles it, exactly as a notation
    /// chord's staggered noteheads straddle their stem.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE STEM IS WHAT SAYS THE DIGITS ARE ONE EVENT. A chord's fret numbers are
    /// scattered over several string lines and, at this digit size, over two columns as
    /// well; the only mark tying them into a single sounding is the stem they share. A
    /// stem that leaves from the axis they are placed around is read as belonging to all
    /// of them. One that leaves from an edge, or from one column, is read as belonging to
    /// what it touches — and the chord stops looking simultaneous (user, 2026-08-16).
    /// <para>
    /// It used to be the companion NOTATION staff's stem x instead — the note column's
    /// notehead EDGE, half a black notehead from the digit centre, and on the left or the
    /// right according to the stem's direction. Two things were wrong with that.
    /// </para>
    /// <para>
    /// ⚠️ ⑴ IT DID NOT BUY WHAT IT WAS FOR. The reason written down for it was that the
    /// tab stem should stand on the same vertical as the notation stem in a two-staff
    /// score. That only holds when both staves choose the SAME stem direction, and a tab
    /// stem's direction comes from the strings while the notation stem's comes from the
    /// pitch. MEASURED where they differ (one voice, low note, guitar): notation stem
    /// 9.66, tab stem 8.48 — 1.18 apart, where centring would have left 0.59.
    /// USER DECISION (2026-08-16): give the alignment up. The large fret digits stay
    /// (they are what makes a tab readable on a stand), and so does the zigzag they force.
    /// </para>
    /// <para>
    /// ⚠️ ⑵ ON A CHORD IT CAME FROM A DIFFERENT DIGIT THAN THE Y DID. <c>TabStemHeadY</c>
    /// takes the y from the digit at the END of the stack in the stem's direction; the x
    /// took no digit at all. When the digits zigzag into two columns those can be
    /// different columns, and then the stem hangs off empty space. MEASURED on
    /// <c>&lt;e a d' g'&gt;</c> (guitar): digits at 5.50 / 7.41 / 5.50 / 7.41, stem x
    /// 5.87, y taken from the bottom digit — which is in the 7.41 column, 1.54 away.
    /// </para>
    /// <para>
    /// The axis is the answer to both, and it is the notation convention rather than a new
    /// idea: a second in a chord shifts one head to the other side of the stem, and the
    /// stem stays on the boundary the two columns share. MEASURED in Lily# itself
    /// (<c>&lt;c d&gt;</c>): heads at 8.59 and 9.82, stem at 9.82 — the shared edge, not
    /// either head's centre. The tab digits sit <c>±(widest digit/2 + 0.1)</c> from the
    /// axis, so the stem passes between them with that 0.1 to spare on each side.
    /// </para>
    /// <para>
    /// AND IT IS LILYPOND'S RULE, not a new idea — the attachment is written there as a
    /// literal zero: <c>Note_head::calc_tab_stem_attachment</c> answers
    /// <c>Offset (0.0, dir * 1.35)</c>, so a tab stem stands on its head's X CENTRE and
    /// only the Y depends on the direction. (Measured before that line was read, which is
    /// what sent me to it: 2.26.0 puts the stem at 9.214093543307087 = head origin 8.62 +
    /// ink centre 0.594, identical for <c>dir=1</c> and <c>dir=-1</c>.)
    /// LILYPOND-REF: lily/note-head.cc:221-234 Note_head::calc_tab_stem_attachment;
    /// LILYPOND-REF: scm/define-grobs.scm:3741 ly:note-head::calc-tab-stem-attachment
    /// — TabNoteHead reaches the callback above through that property, not a literal pair.
    /// </para>
    /// <para>
    /// ⚠️ LILYSHARP-OWN, the other half: which x IS the centre when the digits do not
    /// share one. LilyPond never faces the question — its digits are small enough to
    /// stack on a single x — while Lily# writes them large enough to read from a stand
    /// and must zigzag them into two columns (HANDOFF §3, 2026-07-24). The axis the
    /// zigzag is built around is this quantity, and it is the one LilyPond's zero means:
    /// the x the heads are placed about. It goes away if the digits ever stop needing
    /// two columns. Observed by TabStemAxisTests.
    /// </para>
    /// </remarks>
    internal static double TabStemX(double columnX) =>
        columnX + EngravingDefaults.TabHeadCenterOffset;

}
