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
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Layout;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;

namespace LilySharp.Core.Rendering;

/// <summary>
/// Prefix engraving for <see cref="SharedRenderer"/>: the clef, time signature,
/// and key signature drawn at the head of a staff/system (plus their resolution
/// helpers). Split out of the main SharedRenderer file as a partial class; no
/// behavior change.
/// </summary>
internal static partial class SharedRenderer
{
    // ---------- Clef ----------

    /// <summary>
    /// Resolves the active clef at the start of a system by walking previous
    /// measures' ClefChangeItems.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/clef-engraver.cc — clef at system start reflects last clef change.
    /// </remarks>
    private static ClefType ResolveClef(Staff staff, SystemLayout system)
        => ResolveClef(staff, system, out _);

    /// <inheritdoc cref="ResolveClef(Staff, SystemLayout)"/>
    /// <param name="sourcePosition">Where the clef this system prints was WRITTEN: the staff's
    /// own <c>clef</c> declaration, or the last mid-piece change before this system if there
    /// is one. 0 when the staff inherited a default and nothing declared it.</param>
    /// <remarks>
    /// ⚠️ THE POSITION IS NOT "THE DECLARATION, ON LINE ONE". The clef repeats at the head of
    /// EVERY system, and until 2026-08-28 only the first system's carried a source offset — so
    /// clicking the clef, or the key signature beside it, on the second and third systems of a
    /// preview did nothing at all (reported against a three-system lead sheet). The stated
    /// reason for tagging only line one was that a later line may be showing a mid-piece
    /// CHANGE rather than the declaration; that is true, and it is exactly what this walk
    /// answers — whatever put this clef in force HERE is what the click should reach.
    /// </remarks>
    private static ClefType ResolveClef(Staff staff, SystemLayout system, out int sourcePosition)
    {
        if (system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
        {
            sourcePosition = staff.ClefPosition;
            return staff.Clef;
        }
        return ResolveClefAt(staff, system.Measures[0].MeasureIndex, out sourcePosition);
    }

    /// <summary>
    /// The clef in effect at the head of a system whose first measure is
    /// <paramref name="firstMeasureIndex"/> — the index form of
    /// <see cref="ResolveClef(Staff, SystemLayout)"/>, for
    /// the layouter, which has no <c>SystemLayout</c> yet while it is computing one. ONE walk:
    /// the end-of-line courtesy key reservation (SpacingRules.EndOfLineKeyChange)
    /// must read the SAME clef the draw passes to KeyChangeGeometry, or the reserved and drawn
    /// cancellation kerns diverge by clef.
    /// </summary>
    internal static ClefType ResolveClefAt(Staff staff, int firstMeasureIndex)
        => ResolveClefAt(staff, firstMeasureIndex, out _);

    /// <inheritdoc cref="ResolveClefAt(Staff, int)"/>
    /// <param name="sourcePosition">Where the resolved clef was WRITTEN — see
    /// <see cref="ResolveClef(Staff, SystemLayout, out int)"/> for why every system gets one
    /// and not just the first.</param>
    internal static ClefType ResolveClefAt(Staff staff, int firstMeasureIndex, out int sourcePosition)
    {
        var activeClef = staff.Clef;
        // The staff's own `clef` declaration until a change overrides it; 0 when the staff
        // inherited a default, which leaves the drawn clef untagged exactly as before.
        sourcePosition = staff.ClefPosition;

        // A clef is the staff's, whichever voice wrote it (MeasureCollector.ShareClefWithSpanBranches):
        // the latest of them in time. A later voice's stands after the first's at one moment,
        // the order the walk heard them.
        int latestMeasure = -1;
        var latestAt = Fraction.Zero;
        foreach (var voice in staff.Voices)
        {
            // Changes accumulated in earlier measures, and the leading ones of this system's
            // first measure, which surface as system-start clefs (LP groups them with the prefix).
            for (int m = 0; m <= firstMeasureIndex && m < voice.Measures.Length; m++)
            {
                var items = voice.Measures[m].Items;
                for (int i = 0; i < items.Length; i++)
                {
                    var item = items[i];
                    if (m == firstMeasureIndex && item.Duration > Fraction.Zero)
                        break;
                    if (item is not ClefChangeItem cc || m < latestMeasure)
                        continue;
                    // The moment is summed only where a clef stands: this runs for every line of
                    // the book, and nearly every bar of nearly every book holds none.
                    var at = Fraction.Zero;
                    for (int k = 0; k < i; k++)
                        at += items[k].Duration;
                    if (m > latestMeasure || at >= latestAt)
                    {
                        activeClef = cc.NewClef;
                        sourcePosition = cc.SourcePosition;
                        (latestMeasure, latestAt) = (m, at);
                    }
                }
            }
        }

        return activeClef;
    }

    /// <summary>
    /// Resolves the active key signature at the start of a system by walking
    /// previous measures' KeySignatureChangeItems. Mirrors ResolveClef so the
    /// key signature repeated at each system head reflects any mid-piece change,
    /// not the initial key.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/key-engraver.cc — the key signature is reprinted at
    /// every line start, showing the meter in force at that point.
    /// </remarks>
    private static KeySignature ResolveKeySignature(Staff staff, SystemLayout system, MultiStaffScore score)
        => ResolveKeySignature(staff, system, score, out _);

    /// <inheritdoc cref="ResolveKeySignature(Staff, SystemLayout, MultiStaffScore)"/>
    /// <param name="sourcePosition">Where the key this system prints was WRITTEN: the score's
    /// <c>key</c> declaration, or the last mid-piece change before this system if there is one
    /// — the same question <see cref="ResolveClef(Staff, SystemLayout, out int)"/> answers for
    /// the clef, and for the same reason.</param>
    private static KeySignature ResolveKeySignature(
        Staff staff, SystemLayout system, MultiStaffScore score, out int sourcePosition)
    {
        // A transposed part in a multi-staff score carries its own key; concert
        // staves fall back to the score key.
        var initialKey = staff.PerStaffKeySignature ?? score.KeySignature;
        // ⚠️ The SCORE-LEVEL declaration even for a per-staff key: a transposed part's own key
        // carries no offset of its own (Staff has no counterpart to ClefPosition), so a click
        // there reaches the `key` the score wrote. That is the offset the first system has
        // always used, and using it on every system does not make it worse.
        sourcePosition = score.Header.Key;

        if (system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
            return initialKey;

        var voice = staff.PrimaryVoice;
        int firstMeasureIndex = system.Measures[0].MeasureIndex;
        var activeKey = initialKey;

        // Apply key changes accumulated in measures BEFORE this system. A change
        // that lands inside this system is drawn in place as a measure item, so
        // it is not folded into the system-start prefix here.
        for (int m = 0; m < firstMeasureIndex && m < voice.Measures.Length; m++)
        {
            foreach (var item in voice.Measures[m].Items)
            {
                if (item is KeySignatureChangeItem kc)
                {
                    activeKey = kc.NewKey;
                    sourcePosition = kc.SourcePosition;
                }
            }
        }

        return activeKey;
    }

    /// <summary>
    /// Returns the time-signature change that OPENS the first measure of a
    /// (non-first) system, or null. Such a change lands exactly at the line
    /// break and is drawn in the system-start prefix (clef, key, THEN time),
    /// like LilyPond — not as a measure item hanging left of the first note.
    /// </summary>
    private static TimeSignatureChangeItem? GetSystemStartTimeChange(Staff staff, SystemLayout system)
    {
        if (system.SystemIndex == 0 || system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
            return null;

        var voice = staff.PrimaryVoice;
        int firstMeasureIndex = system.Measures[0].MeasureIndex;
        if (firstMeasureIndex >= voice.Measures.Length)
            return null;

        foreach (var item in voice.Measures[firstMeasureIndex].Items)
        {
            if (item is TimeSignatureChangeItem tc)
                return tc;
            if (item.Duration > Fraction.Zero)
                break; // a note/rest before any change → not a measure-opening meter change
        }
        return null;
    }

    /// <summary>
    /// The key signature a system opening at <paramref name="measures"/>' first measure prints
    /// at its head, and the clef it is positioned by — what <c>DrawSystem</c> draws there
    /// (<see cref="ResolveKeySignature(Staff, SystemLayout, MultiStaffScore)"/>, then a key
    /// change opening the line), for the skyline seed of that signature
    /// (<c>SkylineBuilder.SeedLineStartKey</c>), which has the measures but no SystemLayout.
    /// </summary>
    internal static (KeySignature Key, ClefType Clef) LineStartKey(
        Staff staff, ImmutableArray<MeasureLayout> measures, bool isFirstSystem, MultiStaffScore score)
    {
        var probe = new SystemLayout(isFirstSystem ? 0 : 1, 0, 0, 0, measures);
        var key = ResolveKeySignature(staff, probe, score);
        if (GetSystemStartKeyChange(staff, probe) is { } startKeyChange)
            key = startKeyChange.NewKey;
        return (key, ResolveClef(staff, probe));
    }

    /// <summary>
    /// The system's shared KEY and TIME columns: every staff's key signature starts at the
    /// widest clef's right + the Clef→Key gap, and every staff's meter at the max of each staff's
    /// own would-be meter X — what <c>DrawSystem</c> draws at, and what the skylines seed the
    /// line-start meter at (<see cref="LineStartMeterX"/>). See DrawSystem's remark for why the
    /// columns are shared.
    /// LILYPOND-REF: lily/break-alignment-interface.cc:141-142 Break_alignment_interface::calc_positioning_done
    /// — each group's extent is the union across
    /// staves, and the next column offsets from the union's RIGHT.
    /// </summary>
    internal static (double KeyX, double TimeX) SharedPrefixColumns(
        MultiStaffScore score, SystemLayout system, double systemStartX)
    {
        double maxClefWidth = SpacingRules.MaxClefWidth(score);
        double sharedKeyX;
        double sharedTimeX;
        double clefRightX = systemStartX + EngravingDefaults.ClefGlyphXOffset + maxClefWidth;
        // ⚠️ WITH NO CLEF IN THE SYSTEM (a one-line rhythm staff alone — SpacingRules.EngravesClef)
        // the clef group is EMPTY and LilyPond skips it: the key and the meter are spaced in from
        // the LEFT EDGE by its own entries (key 0.8, meter 1.0), as the reservation already reads
        // them (BreakAlignSpacing.SolvePrefixColumns). This drew the meter off a clef column that
        // has no clef until session 871: 2.27 in where LilyPond's is 1.0, so the meter stood 1.3
        // too close to the first note and a chord row over it rose on its ink (Lab sessions/p871,
        // a one-line staff under `chords`: the row 1.553 over the line, LilyPond's 1.0).
        // LILYPOND-REF: scm/define-grobs.scm:2080-2104 LeftEdge, break-align-symbol left-edge —
        //   (key-signature . (extra-space . 0.8)), (time-signature . (extra-space . 1.0)).
        bool noClef = maxClefWidth <= 0.0;
        double clefToTime = noClef
            ? systemStartX + BreakAlignSpacing.LeftEdgeToTimeSignature
            : clefRightX + BreakAlignSpacing.GetSpacing(
                BreakAlignSymbol.Clef, BreakAlignSymbol.TimeSignature).Value;
        sharedKeyX = noClef
            ? systemStartX + EngravingDefaults.ClefGlyphXOffset
            : clefRightX + BreakAlignSpacing.GetSpacing(
                BreakAlignSymbol.Clef, BreakAlignSymbol.KeySignature).Value;
        double keyToTime = BreakAlignSpacing.GetSpacing(
            BreakAlignSymbol.KeySignature, BreakAlignSymbol.TimeSignature).Value;
        sharedTimeX = clefToTime;
        foreach (var (_, st, _) in score.EnumerateStaves())
        {
            // The SAME staff set the reservation's WidestActiveKeyInk walks — one
            // predicate, so the column that is drawn and the column that is booked
            // cannot be built from different staves (ledger
            // line-start.time-to-first-note.tab-*).
            if (!SpacingRules.ContributesToKeyColumnWidth(st))
                continue;
            var k = ResolveKeySignature(st, system, score);
            if (GetSystemStartKeyChange(st, system) is { } kc)
                k = kc.NewKey;
            // "Keyed" is ink > 0 — the SAME predicate the reservation's key column
            // uses (SolveColumns skips zero-width items), so a degenerate signature
            // with glyphless Custom (e.g. `key custom` naming no pitches) neither
            // draws nor spaces a key column on either side. The width is the ENGRAVED
            // stencil's, so an ossia contributes its reduced-size signature — the same
            // union LilyPond takes (break-alignment-interface.cc:141-142).
            double keyInk = SpacingRules.EngravedKeyInkWidth(st, k);
            double tx = keyInk > 0.0
                ? sharedKeyX + keyInk + keyToTime
                : clefToTime;
            sharedTimeX = Math.Max(sharedTimeX, tx);
        }
        return (sharedKeyX, sharedTimeX);
    }

    /// <summary>
    /// The meter a system opening at <paramref name="measures"/>' first measure prints at its
    /// head on <paramref name="staff"/> — the score's opening meter on the first system, a meter
    /// change opening the line on a later one, null for none or senza misura — as
    /// <c>DrawSystem</c> chooses it, for the skyline seed (<c>SkylineBuilder.SeedLineStartMeter</c>),
    /// which has the measures but no SystemLayout (the probe <see cref="LineStartKey"/> takes).
    /// </summary>
    internal static TimeSignature? LineStartMeter(
        Staff staff, ImmutableArray<MeasureLayout> measures, bool isFirstSystem, MultiStaffScore score)
    {
        var ts = isFirstSystem
            ? score.TimeSignature
            : GetSystemStartTimeChange(staff, new SystemLayout(1, 0, 0, 0, measures))?.NewTime;
        return ts is { SenzaMisura: false } ? ts : null;
    }

    /// <summary>
    /// The x an end-of-line courtesy meter is drawn at: off the final bar line's right edge,
    /// in the line-end group's TIME column where the staff stands in that group
    /// (<paramref name="columnX"/>, <c>LineEndCourtesyOf(…).TimeX</c>), else at the bar line's
    /// own space-alist entry — a tab and a rows-only grid, which have no key in front of it.
    /// One home for the drawing (notation, tab, row grid) and the skyline seed.
    /// </summary>
    internal static double LineEndMeterX(double barlineRight, double? columnX)
        => barlineRight + (columnX ?? SpacingRules.BreakAlignGap(
            BreakAlignSymbol.StaffBar, BreakAlignSymbol.TimeSignature));

    /// <summary>
    /// The courtesy meter a system ending at <paramref name="measures"/>' last measure prints
    /// at its end on <paramref name="staff"/>, and where — null when the next line opens with
    /// no meter change (<see cref="GetSystemEndTimeChange"/>) or a senza misura one. For the
    /// skyline seed (<c>SkylineBuilder.SeedLineEndMeter</c>), which has no SystemLayout.
    /// </summary>
    internal static (TimeSignature Meter, double X)? LineEndMeter(
        MultiStaffScore score, Staff staff, ImmutableArray<MeasureLayout> measures)
    {
        if (measures.IsDefaultOrEmpty)
            return null;
        var probe = new SystemLayout(1, 0, 0, 0, measures);
        if (GetSystemEndTimeChange(staff, probe) is not { NewTime: { SenzaMisura: false } ts })
            return null;
        var last = measures[^1];
        double? column = staff.IsTab || staff.IsTextRow ? null : LineEndCourtesyOf(score, probe).TimeX;
        return (ts, LineEndMeterX(last.X + last.Width, column));
    }

    /// <summary>The x the line-start meter is drawn at (<see cref="SharedPrefixColumns"/>).</summary>
    internal static double LineStartMeterX(
        MultiStaffScore score, ImmutableArray<MeasureLayout> measures, bool isFirstSystem, double systemStartX)
        => SharedPrefixColumns(score, new SystemLayout(isFirstSystem ? 0 : 1, 0, 0, 0, measures), systemStartX).TimeX;

    /// <summary>
    /// Returns the key-signature change that OPENS the first measure of a
    /// (non-first) system, or null. Such a change lands exactly at the line
    /// break and prints as the NEW key in the system prefix; the cancellation
    /// belongs to the previous line, not to bar one of the new line.
    /// LILYPOND-REF: lily/break-align-engraver.cc — KeySignature is
    /// break-aligned at every line start.
    /// </summary>
    private static KeySignatureChangeItem? GetSystemStartKeyChange(Staff staff, SystemLayout system)
    {
        if (system.SystemIndex == 0 || system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
            return null;

        var voice = staff.PrimaryVoice;
        int firstMeasureIndex = system.Measures[0].MeasureIndex;
        if (firstMeasureIndex >= voice.Measures.Length)
            return null;

        foreach (var item in voice.Measures[firstMeasureIndex].Items)
        {
            if (item is KeySignatureChangeItem kc)
                return kc;
            if (item.Duration > Fraction.Zero)
                break; // a note/rest before any change → not measure-opening
        }
        return null;
    }

    /// <summary>
    /// Returns the key change that opens the measure AFTER this system's last
    /// one (i.e. the first measure of the next line), or null — the trigger
    /// for the end-of-line courtesy cancellation + signature.
    /// </summary>
    private static KeySignatureChangeItem? GetSystemEndKeyChange(Staff staff, SystemLayout system)
    {
        if (system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
            return null;
        var voice = staff.PrimaryVoice;
        int nextMeasureIndex = system.Measures[^1].MeasureIndex + 1;
        if (nextMeasureIndex >= voice.Measures.Length)
            return null;
        foreach (var item in voice.Measures[nextMeasureIndex].Items)
        {
            if (item is KeySignatureChangeItem kc)
                return kc;
            if (item.Duration > Fraction.Zero)
                break;
        }
        return null;
    }

    /// <summary>
    /// Returns the TIME change that opens the measure after this system's last one — the
    /// trigger for the end-of-line courtesy meter, the twin of
    /// <see cref="GetSystemEndKeyChange"/>.
    /// </summary>
    /// <remarks>
    /// ⚠️ A CHANGED METER PRINTS ON BOTH SIDES OF THE BREAK, AND ONLY A CHANGED ONE DOES.
    /// The TimeSignature grob's own <c>break-visibility</c> is <c>all-visible</c>
    /// (scm/define-grobs.scm:3922-3953 break-visibility), so a meter change at a break shows a courtesy
    /// at the end of the previous line as well as in the new line's prefix. What never shows
    /// there is the INITIAL meter: Time_signature_engraver stamps
    /// <c>initialTimeSignatureVisibility</c> — <c>end-of-line-invisible</c> — on the FIRST
    /// signature only, so every later one keeps the all-visible default. That is why this
    /// asks for a change rather than for the meter in force.
    /// LILYPOND-REF: lily/time-signature-engraver.cc:114-118 Time_signature_engraver::process_music
    ///   — the override is guarded by <c>scm_is_null (last_spec_)</c>, i.e. applied to the
    ///   first signature alone.
    /// LILYPOND-REF: ly/engraver-init.ly:867 initialTimeSignatureVisibility = end-of-line-invisible,
    ///   against <c>explicitKeySignatureVisibility</c> = <c>all-visible</c> one line above it.
    /// MEASURED (LilyPond 2.26.0, bass staff, one line break):
    ///   key AND meter change → line end carries cancellation, new key, then the meter;
    ///   meter only            → line end carries the meter alone;
    ///   neither               → line end stays bare.
    /// </remarks>
    private static TimeSignatureChangeItem? GetSystemEndTimeChange(Staff staff, SystemLayout system)
    {
        if (system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
            return null;
        var voice = staff.PrimaryVoice;
        int nextMeasureIndex = system.Measures[^1].MeasureIndex + 1;
        if (nextMeasureIndex >= voice.Measures.Length)
            return null;
        foreach (var item in voice.Measures[nextMeasureIndex].Items)
        {
            if (item is TimeSignatureChangeItem tc)
                return tc;
            if (item.Duration > Fraction.Zero)
                break;
        }
        return null;
    }

    /// <summary>True when this key change is the one folded into its system's
    /// start prefix (see GetSystemStartKeyChange) — the per-measure pass must
    /// not draw it again.</summary>
    private static bool IsSystemStartKeyChange(
        Voice voice, SystemLayout system, int measureIndex, KeySignatureChangeItem kc)
    {
        if (system.SystemIndex == 0 || system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
            return false;
        if (measureIndex != system.Measures[0].MeasureIndex || measureIndex >= voice.Measures.Length)
            return false;
        foreach (var item in voice.Measures[measureIndex].Items)
        {
            if (ReferenceEquals(item, kc))
                return true;
            if (item.Duration > Fraction.Zero)
                return false;
        }
        return false;
    }

    /// <summary>True when a clef change is a LEADING change (before the first sounding
    /// item) in a system's first measure. <c>ResolveClef</c> folds such a change
    /// into the system-start clef, so drawing it again as a mid-measure change would
    /// double-print it. Unlike the key-signature analog this also applies to the first
    /// system, because a moment-0 clef IS the opening clef there.</summary>
    private static bool IsSystemStartClefChange(
        Voice voice, SystemLayout system, int measureIndex, ClefChangeItem cc)
    {
        if (system.Measures.IsDefaultOrEmpty || system.Measures.Length == 0)
            return false;
        if (measureIndex != system.Measures[0].MeasureIndex || measureIndex >= voice.Measures.Length)
            return false;
        foreach (var item in voice.Measures[measureIndex].Items)
        {
            if (ReferenceEquals(item, cc))
                return true;
            if (item.Duration > Fraction.Zero)
                return false;
        }
        return false;
    }

    /// <summary>
    /// How far below the staff's TOP line the line a clef names lies, in staff spaces — the
    /// line its glyph anchors on (G / F / C; percussion centres on the middle line). ONE home:
    /// the line-start clef, the mid-measure change and the change column's spacing box
    /// (SpacingRules.ChangeColumnLeftSkyline) all stand the glyph here.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/parser-clef.scm supported-clefs — each clef's middle integer is the
    /// staff position of the named line (treble G=-2, bass F=2, alto C=0), i.e. 2 − pos/2
    /// staff spaces below the top line.
    /// </remarks>
    internal static double ClefLineBelowTopLine(ClefType clef) => clef switch
    {
        ClefType.Bass or ClefType.Bass8Below => 1,
        ClefType.Alto or ClefType.Percussion => 2,
        ClefType.Tenor => 1,
        ClefType.Soprano => 4,       // C4 on the bottom line
        ClefType.MezzoSoprano => 3,  // C4 on line 2
        ClefType.Baritone => 0,      // C4 on the top line
        _ => 3,
    };

    private static double DrawClef(ScoreTextMetrics fonts, ClefType clef, double x, double staffY,
        double clefColumnWidth, double clefGroupInkLeft, IDrawingContext gc, int staffLines = 5)
    {
        char glyph = Music(MusicGlyphs.Clef(clef));
        double clefY = staffY - ClefLineBelowTopLine(clef);
        // Anchor the clef GROUP's ink-left on the shared LeftEdge->clef column
        // (ClefGlyphXOffset), not each clef's own: break-alignment offsets by
        // `- extents[group][LEFT]` (LILYPOND-REF break-alignment-interface.cc:242) and that
        // extent is the union across staves (:141-142), so every clef in the system sits at
        // ONE grob X and keeps its own stencil offset inside it.
        // This was `- ClefInkLeft(clef)`, per clef. The two agree whenever a system's clefs
        // share a stencil left edge -- which every all-pitched score does (all 0) and a
        // percussion-ONLY score does too (group left 0.67, grob at 0.13, ink on 0.8, the
        // dump an earlier session took). They disagree on a system that MIXES them: with a
        // treble staff present the group's left is 0, so LilyPond leaves the percussion
        // clef's ink at 1.470 (probe CGP) where the per-clef rule dragged it to 0.8.
        double glyphX = x + EngravingDefaults.ClefGlyphXOffset - clefGroupInkLeft;
        gc.DrawGlyph(glyph, glyphX, clefY, FontSize);
        if (clef is ClefType.Treble8Below or ClefType.Bass8Below or ClefType.Treble8Above)
            DrawClefModifier8(fonts, clef, glyphX, clefY, staffY, ClefModifierKind.Full, gc, staffLines);
        // Where the NEXT prefix item (key/time) starts: the LeftEdge->Clef offset plus the
        // SHARED clef-column width (the widest clef in the system, GlyphMetrics.MaxClefWidth),
        // so every staff's key/time break-aligns to one column and a grand staff's signatures
        // stay vertically aligned even when the bass F clef is wider than the treble G. The
        // clef GLYPH above still draws at its own ink; only this flow-anchor uses the shared
        // width. This is the same width CalculatePrefixWidth reserved, so the drawn prefatory
        // items land exactly where the spacing placed the first note. Was a fixed GClefWidth
        // for every clef, which mis-spaced the bass/alto/C line-start meter (ledger defect-3);
        // earlier still a hardcoded 0.3 + 3.0 that tracked neither ClefGlyphXOffset nor the gap.
        return x + EngravingDefaults.ClefGlyphXOffset + clefColumnWidth;
    }

    /// <summary>Which clef the octavation digit hangs from: the line-start (or first) clef at
    /// full size, a mid-music <c>_change</c> clef, or a cue clef.</summary>
    internal enum ClefModifierKind { Full, Change, Cue }

    /// <summary>
    /// Draws the octavation digit "8" of a <c>treble_8</c> / <c>bass_8</c> / <c>treble^8</c>
    /// clef — LilyPond's ClefModifier: italic text at font-size −4, its centre on the clef's
    /// <c>clef-alignments</c> point, its near edge on the clef's ink (or 0.7 outside the
    /// staff, whichever is further).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:944-975 ClefModifier clef-modifier-interface —
    ///   <c>font-size −4</c>, <c>font-shape italic</c>, <c>self-alignment-X CENTER</c>,
    ///   <c>parent-alignment-X ly:clef-modifier::calc-parent-alignment</c>,
    ///   <c>clef-alignments ((G . (-0.2 . 0.1)) (F . (-0.3 . -0.2)) (C . (0 . 0)))</c>,
    ///   <c>staff-padding 0.7</c>, <c>Y-offset side-position-interface::y-aligned-side</c>.
    /// LILYPOND-REF: lily/clef-modifier.cc:27-57 Clef_modifier::calc_parent_alignment — the
    ///   pair's car for a modifier BELOW, its cdr ABOVE: the digit's centre goes to the clef's
    ///   centre plus that fraction of its half-width.
    /// LILYPOND-REF: lily/clef-engraver.cc:93-110 Clef_engraver::create_clef — the modifier's
    ///   support is the Clef itself (<c>Side_position_interface::add_support</c>), and with no
    ///   <c>padding</c> declared its near edge sits ON the clef's ink; <c>staff-padding</c>
    ///   keeps it at least 0.7 outside the staff.
    /// LILYPOND-REF: scm/output-lib.scm:3983-4000 clef-modifier::print — make-fontsize-markup at
    ///   0.6 × the clef's font-size, 1.7 taken off first for a <c>_change</c> clef, on top of
    ///   the grob's own −4.
    /// MEASURED (2.26.0, Lab sessions/p563/treble8-lp.log, the fixture's twin): the "8" at
    ///   fs −4 spans 0.683 × 0.953 (em 2.2 × magstep(−4) = 1.386); its centre stands 1.026
    ///   from the G clef's left = 1.2825 − 0.2 × 1.2825; its top 3.526 below the staff's
    ///   middle against the clef's box bottom at −3.55 (the 0.024 is the clef's skyline
    ///   against its box). Until session 563 the page drew the digit at em 3.2 — 2.3 times
    ///   LilyPond's — with its centre at fixed offsets (1.1 right, 5.6 below the top line).
    /// </remarks>
    private static void DrawClefModifier8(ScoreTextMetrics fonts, ClefType clef, double clefGlyphX,
        double clefY, double staffY, ClefModifierKind kind, IDrawingContext gc, int staffLines = 5)
    {
        bool above = clef == ClefType.Treble8Above;
        bool fClef = clef == ClefType.Bass8Below;
        // The clef's ink box, the glyph that was drawn (change clefs have their own; a cue
        // clef is the full glyph at the cue scale).
        var box = MusicFont.Current.FullSize.Box(MusicGlyphs.StyledClef((fClef, kind) switch
        {
            (true, ClefModifierKind.Change) => MusicGlyph.FClefChange,
            (false, ClefModifierKind.Change) => MusicGlyph.GClefChange,
            (true, _) => MusicGlyph.FClef,
            (false, _) => MusicGlyph.GClef,
        }));
        double glyphScale = kind == ClefModifierKind.Cue ? EngravingDefaults.CueScale : 1.0;
        // clef-alignments: the fraction of the clef's half-width the digit's centre sits
        // from the clef's centre — the car below, the cdr above.
        double align = (fClef, above) switch
        {
            (false, false) => -0.2, (false, true) => 0.1,
            (true, false) => -0.3, (true, true) => -0.2,
        };
        double halfWidth = box.Width / 2 * glyphScale;
        double centreX = clefGlyphX + box.Left * glyphScale + halfWidth + align * halfWidth;

        double em = ClefModifierEm(fonts, kind);
        var style = ClefModifierStyle(fonts);
        var ink = fonts.Ink("8", em, TextRole.ClefOctave, style);   // about the baseline, up-positive
        // The staff's DRAWN extent: a reduced staff draws inside the five-line frame
        // (EngravingDefaults.StaffLinePositions — one line at the middle, two at ±2), and
        // staff-padding keeps the digit 0.7 outside the drawn lines, not the frame. Until
        // 2026-10-17 the bottom was the frame's, staffY − (staffLines − 1): right for five
        // and four lines (−2…4), one to two spaces too high for one to three.
        var lines = EngravingDefaults.StaffLinePositions(staffLines);
        double staffTop = staffY - (StaffHeight - lines[^1]) / 2.0;
        double staffBottom = staffY - (StaffHeight - lines[0]) / 2.0;
        const double staffPadding = 0.7;
        double baseline = above
            ? Math.Max(clefY + box.Top * glyphScale, staffTop + staffPadding) - ink.Bottom
            : Math.Min(clefY + box.Bottom * glyphScale, staffBottom - staffPadding) - ink.Top;
        gc.DrawText("8", centreX, baseline, em, TextRole.ClefOctave, style,
            TextAnchor.Middle, Color.Black);
    }

    /// <summary>The em the octavation digit is drawn at: the paper's text size stepped by
    /// the ClefModifier's −4, then by <c>clef-modifier::print</c>'s 0.6 × the clef's own
    /// font-size (−1.7 for a change clef, the cue clef's step for a cue clef) — and by what
    /// the score's <c>fonts { }</c> wrote for <c>clefOctave</c>.</summary>
    /// <remarks>
    /// The one reader of this size is the pen: the digit is reserved nowhere (its column is
    /// the clef's, and the clef seeds the skyline — <c>SkylineBuilder.SeedClef</c>), so
    /// following the plan here is the whole reach. USER DECISION 2026-09-09: the notation
    /// roles follow a written size and style when named (<c>clefOctave</c> / <c>notation</c>).
    /// LILYPOND-REF: scm/define-grobs.scm:944-975 ClefModifier clef-modifier-interface — a
    ///   text grob with its own <c>font-size −4</c> and <c>font-shape italic</c>, so a step on
    ///   it is what a <c>\override ClefModifier.font-size</c> is in the twin (TwinGrobsOf);
    ///   scm/paper.scm:69-77 text-font-size — the 2.2 (EngravingDefaults.TextScriptFontSize).
    /// LILYPOND-REF: scm/output-lib.scm:3983-4000 clef-modifier::print — make-fontsize-markup at
    ///   <c>size-factor 0.6</c> times the clef's font-size, less 1.7 for a <c>_change</c> glyph.
    /// </remarks>
    internal static double ClefModifierEm(ScoreTextMetrics fonts, ClefModifierKind kind)
    {
        const double grobStep = -4.0;
        double clefStep = kind switch
        {
            ClefModifierKind.Change => -1.7,
            ClefModifierKind.Cue => EngravingDefaults.CueFontSizeStep,
            _ => 0.0,
        };
        double em = EngravingDefaults.TextScriptFontSize * EmmentalerDesignSize.Magstep(grobStep);
        return fonts.Size(TextRole.ClefOctave, em) * EmmentalerDesignSize.Magstep(0.6 * clefStep);
    }

    /// <summary>The style of the octavation digit — italic, as LilyPond's, unless the plan
    /// wrote one.</summary>
    internal static FontStyle ClefModifierStyle(ScoreTextMetrics fonts)
        => fonts.Style(TextRole.ClefOctave, FontStyle.Italic);

    // ---------- Time signature ----------

    /// <summary>
    /// How far below a staff's TOP line its MIDDLE line sits — the frame
    /// <see cref="DrawTimeSignature"/> hangs the meter from, given a top-line
    /// <c>staffY</c>.
    /// </summary>
    /// <remarks>
    /// Derived, not measured: half the five-line staff's own height. It is named because a
    /// TAB staff has no middle line of its own, so <c>DrawTabStaff</c> INVERTS this to hand
    /// the meter a synthetic <c>staffY</c> whose middle line is the tab's vertical centre.
    /// One expression read in both directions beats a 2 spelled twice — and the two spellings
    /// would have to move together if the staff ever stopped being four spaces tall.
    /// </remarks>
    internal const double StaffMiddleLineDrop = StaffHeight / 2;

    // Draws only. The meter's WIDTH is the reservation's (GlyphMetrics.GetTimeSigWidth, read by
    // the prefix and column spacing); until session 566 this returned a right edge too — the
    // glyph's ink for C / cut-C, the rows' advance plus an invented 0.4 for the digits — and
    // no caller ever read it (HANDOFF R11⒡).
    private static void DrawTimeSignature(ScoreTextMetrics fonts, TimeSignature ts, double x, double staffY, IDrawingContext gc)
    {
        // Senza misura: unmeasured music prints NO signature.
        if (ts.SenzaMisura)
            return;
        // 4/4 and 2/2 print the C / cut-C GLYPH — LilyPond's default style takes the
        // glyph (LILC) path for exactly these two fractions and the numbered markup
        // path for everything else.
        // LILYPOND-REF: scm/time-signature-settings.scm:954-964,981-982.
        if (MeterSymbol(ts) is { } symbol)
        {
            gc.DrawGlyph(Music(symbol), x, staffY - StaffMiddleLineDrop, FontSize);
            return;
        }
        // Stack numerator over denominator, each centered on the staff like
        // LilyPond: numerator centered at staff position +2 (device staffY+1),
        // denominator at -2 (device staffY+3), so the pair is symmetric about
        // the middle line. Unlike the common/cut-common glyphs (vertically
        // centred on their origin), the feta number glyphs are anchored at their
        // BASELINE (= the digit's bottom) and stand ~2 staff-spaces tall, so the
        // DrawGlyph y must be lowered by half the digit height to bring the
        // digit's CENTER onto the target line.
        // LILYPOND-REF: mf/feta-numbers.mf — time-signature numbers sit on the baseline.
        // A row's digits' box centre above the baseline: LilyPond's own model ("Assume that the
        // normal time-signature digit occupies two staff spaces", scm/time-signature-settings.scm:755-799
        // format-small-fraction-vert) is Emmentaler's numerals, which stand on the baseline 2 tall
        // and carry no box here — so 1.0; a SMuFL timeSig* digit is centred on its baseline and
        // says so in its box. Until Lab sessions/p869 every font took the 1.0, which stood a SMuFL
        // signature a staff space low (its denominator under the staff).
        // The rows' baselines about the middle line — MeterRows, the one home the skylines read
        // too (SkylineBuilder.SeedMeter).
        var rows = MeterRows(ts);
        double middle = staffY - 2;
        double numBaseline = middle + rows.NumBaseline;
        double denBaseline = middle + rows.DenBaseline;
        // Additive meters print the numerator AS WRITTEN ("3+2" over 8), the
        // rows centered on each other. LILYPOND-REF: \compoundMeter numerator.
        // ⚠️ THE PEN READS THE RESERVATION'S OWN RUN. Until session 164 this loop stepped a
        // flat 1.4 per digit while GlyphMetrics.GetTimeSigWidth booked the column from the
        // glyph advances — a third spelling of one quantity on top of the two the metrics
        // already had (HANDOFF §2 A). MeterGlyphRun is now the single home: it applies each
        // digit's own advance, the GPOS kern to its neighbour, and Pango's per-glyph pixel
        // snap, and GetTimeSigWidth is the max of the two rows it produces.
        var num = ts.BeatsText ?? ts.Beats.ToString();
        var den = ts.BeatType.ToString();
        var numPieces = MeterGlyphRun.Pieces(fonts, num);
        var denPieces = MeterGlyphRun.Pieces(fonts, den);
        double numWidth = 0, denWidth = 0;
        foreach (var p in numPieces) numWidth += p.Advance;
        foreach (var p in denPieces) denWidth += p.Advance;
        double total = Math.Max(numWidth, denWidth);
        double nx = x + (total - numWidth) / 2;
        foreach (var p in numPieces)
        {
            if (p.IsGlyph)
            {
                gc.DrawGlyph(p.Ch, nx + p.X, numBaseline, FontSize);
            }
            else
            {
                // LILYSHARP-OWN: the '+' of a compound meter's numerator, which LilyPond
                // spells with its own markup rather than a feta glyph. Drawn centred on its
                // own advance, which is the serif face's at the run's em. Its em and style
                // are the plan's (fonts { time … }, MeterGlyphRun.PlusEm) — the same plan
                // the advance above was measured with — and the lift that centres the glyph
                // on the numerator row scales with the em (0.55 at the engraving's 2.4).
                double plusEm = MeterGlyphRun.PlusEm(fonts);
                gc.DrawText(p.Ch.ToString(), nx + p.X + p.Advance / 2,
                    numBaseline + 0.55 * plusEm / MeterGlyphRun.PlusEngravingEm,
                    plusEm, TextRole.Meter, MeterGlyphRun.PlusStyle(fonts), TextAnchor.Middle, Color.Black);
            }
        }
        double dnx = x + (total - denWidth) / 2;
        foreach (var p in denPieces)
        {
            if (p.IsGlyph)
                gc.DrawGlyph(p.Ch, dnx + p.X, denBaseline, FontSize);
        }
    }

    /// <summary>The C / cut-C glyph a meter prints instead of digits — 4/4 and 2/2, LilyPond's
    /// default style (scm/time-signature-settings.scm:954-964,981-982) — or null.</summary>
    internal static MusicGlyph? MeterSymbol(TimeSignature ts)
        => ts.Beats == 4 && ts.BeatType == 4 ? MusicGlyph.TimeSigCommon
            : ts.Beats == 2 && ts.BeatType == 2 ? MusicGlyph.TimeSigCutCommon
            : null;

    /// <summary>
    /// The ink a meter stands in about the staff's MIDDLE line (Y up): the C / cut-C glyph's box
    /// (centred on its origin, drawn on the middle line) or the digit rows'
    /// (<see cref="MeterRows"/>) — what <c>SkylineBuilder.SeedMeter</c> seeds. ⚠️ The glyph arm
    /// is session 871's: the seed read the DIGITS' rows for a 4/4 drawn as a C, ±2 against the
    /// glyph's ±1.05, and on a one-line staff the chord row above stood on ink nothing drew.
    /// </summary>
    internal static (double Bottom, double Top) MeterInk(TimeSignature ts)
    {
        if (MeterSymbol(ts) is { } symbol)
        {
            var box = LilySharp.Core.Svg.Layout.MusicFont.Current.FullSize.Box(symbol);
            return (box.Bottom, box.Top);
        }
        var rows = MeterRows(ts);
        return (rows.InkBottom, rows.InkTop);
    }

    /// <summary>
    /// A meter's two rows about the staff's MIDDLE line (Y up): each row's baseline, and the
    /// ink the pair spans — what <see cref="DrawTimeSignature"/> draws and what
    /// <c>SkylineBuilder.SeedMeter</c> puts in the skylines, from this one home.
    /// </summary>
    /// <remarks>
    /// Each row's centre stands a staff space from the middle line — LilyPond's 2-space slot
    /// (the denominator translated -2 under the numerator, scm/time-signature-settings.scm
    /// format-time-fraction) — unless its digits are TALLER than the slot: then the row's ink
    /// starts at the middle line and grows outward. LILYSHARP-OWN for that arm: LilyPond's rule
    /// is written for Emmentaler's 2-space numerals and has none for a taller face. Petaluma's
    /// timeSig digits stand 3.1–3.9 spaces tall (±1.57 / ±1.96 about their baseline), so the
    /// fixed ±1 overlapped the two rows by two staff spaces (owner report 2026-10-09); the rule
    /// is MuseScore's for the same font (the numerator's bottom and the denominator's top on the
    /// middle line). A row within the slot (Emmentaler, Leland) keeps the ±1 exactly; Bravura's
    /// 4 is 2.004 tall, 0.002 out.
    /// </remarks>
    internal static (double NumBaseline, double DenBaseline, double InkBottom, double InkTop) MeterRows(
        TimeSignature ts)
    {
        var (numCentre, numHalf) = MeterRowBox(ts.BeatsText ?? ts.Beats.ToString());
        var (denCentre, denHalf) = MeterRowBox(ts.BeatType.ToString());
        double numMid = Math.Max(1.0, numHalf);
        double denMid = -Math.Max(1.0, denHalf);
        return (numMid - numCentre, denMid - denCentre, denMid - denHalf, numMid + numHalf);
    }

    /// <summary>A meter row's digits: the vertical centre of their box above the baseline, and
    /// half its height — the union of the drawn digits' boxes where the font gives them,
    /// Emmentaler's 2-space numeral (centre 1.0, half 1.0) otherwise
    /// (<see cref="DrawTimeSignature"/>).</summary>
    private static (double Centre, double Half) MeterRowBox(string row)
    {
        double bottom = double.PositiveInfinity, top = double.NegativeInfinity;
        foreach (char ch in row)
            if (MusicGlyphs.TimeSigDigit(ch) is { } g
                && LilySharp.Core.Svg.Layout.MusicFont.Current.FullSize.Metrics(g).DesignBox is { } box)
            {
                bottom = Math.Min(bottom, box.Bottom);
                top = Math.Max(top, box.Top);
            }
        return bottom <= top ? ((bottom + top) / 2, (top - bottom) / 2) : (1.0, 1.0);
    }

    // ---------- Key signature ----------

    // LilyPond key-signature placement tables (indexed by (c0-position mod 7)).
    // LILYPOND-REF: scm/output-lib.scm:1056 key-signature-interface::alteration-positions;
    // scm/define-grobs.scm sharp-positions / flat-positions.
    private static readonly int[] KeySigSharpPositions = [4, 5, 4, 2, 3, 2, 3];
    private static readonly int[] KeySigFlatPositions = [2, 3, 4, 2, 1, 2, 1];
    // The order of the accidentals themselves (sharps F C G D A E B; flats B E A D G C F)
    // is KeySpelling.PrintOrder — it was spelled here too until 2026-08-24, byte-identical
    // to KeySpelling.SharpOrder / FlatOrder.

    /// <param name="scale">The staff's notation scale — <c>EngravingDefaults.OssiaScale</c>
    /// on an ossia, 1.0 elsewhere. The signature's INTERNAL glyph advances are stencil
    /// composition, so they live in the staff's scaled frame and shrink with it, while the
    /// signature's START <paramref name="x"/> is a shared break-align column in unscaled
    /// line space. Mixing the two frames (unscaled advances inside a scaled ossia) is
    /// exactly the units error the coordinate-frame rule forbids: LilyPond's ossia key
    /// stencil measures its full ink scaled (OKN dump: ext 1.5558 ≈ 2.2 × magstep(-3)).</param>
    private static double DrawKeySignature(
        KeySignature key, ClefType clef, double x, double staffY, IDrawingContext gc,
        double scale = 1.0)
    {
        var glyphs = KeySignatureGlyphs(key, clef, out double width);
        foreach (var (kind, dx, staffPosition) in glyphs)
        {
            double y = (staffY - StaffHeight / 2) + staffPosition / 2.0;
            gc.DrawGlyph(Music(MusicGlyphs.Accidental(kind)), x + dx * scale, y, FontSize);
        }
        return x + width * scale;
    }

    /// <summary>
    /// The glyphs of an engraved key signature — (glyph kind, dx from the signature's
    /// left edge, staff position). The position is LilyPond's alteration-positions
    /// value: half-steps from the MIDDLE line, up-positive — the same frame
    /// <c>NoteItem.StaffPosition</c> speaks (treble a-major: f♯=4, c♯=1, g♯=5).
    /// ONE walk, consumed by the drawer and, through <see cref="KeyChangeGeometry"/>,
    /// by the skyline seed — a second spelling of the positions is the drift §5.2.1②
    /// names. Advances are unscaled; an ossia consumer multiplies each dx by its
    /// scale, which commutes with the accumulation (the advances are per-glyph
    /// constants).
    /// </summary>
    /// <remarks>
    /// Non-traditional signatures draw the written (step, alter) pairs in print
    /// order, each on the position the standard tables would give that step for its
    /// sign. LILYPOND-REF: keyAlterations; MusicXML non-traditional
    /// &lt;key-step&gt;/&lt;key-alter&gt; pairs.
    /// </remarks>
    internal static List<(string Kind, double Dx, int StaffPosition)> KeySignatureGlyphs(
        KeySignature key, ClefType clef, out double width)
    {
        var glyphs = new List<(string, double, int)>();
        double dx = 0;

        if (key.Custom is { } custom)
        {
            foreach (var (step, alter) in KeySignature.DecodeCustom(custom))
            {
                string kind = KeySignatureGlyphKind(alter);
                glyphs.Add((kind, dx, KeySigStaffPositionForStep(clef, alter >= 0, step)));
                // ⚠️ BY THE ALTERATION, not by its sign. This branch drew a double flat and
                // then advanced by a flat's 0.80, and drew a natural and advanced by a
                // sharp's 1.10. Byte-safe to correct: the one book on disk that writes a
                // custom key writes `key custom fis cis` — two single sharps, where the two
                // spellings agree — measured 2026-08-24 over all 1335 .lys.
                dx += GlyphMetrics.GetKeySignatureAccidentalWidth(alter);
            }
            width = dx;
            return InkFromTheLeftEdge(glyphs);
        }

        if (key.Sharps == 0) { width = 0; return glyphs; }

        // ⚠️ NOT `min(|sharps|, 7)` COPIES OF ONE GLYPH. A signature past seven fifths has
        // seven SYMBOLS still — there are seven letters — and the leading ones DOUBLE:
        // C-sharp lydian is F double-sharp then six sharps. Until 2026-08-24 this loop drew
        // seven single sharps for it, the right count and the wrong first glyph, silently
        // (ledger key.signature.doubles.eight-sharps). KeySpelling.SignatureSteps IS
        // LilyPond's alteration-alist minus its zero entries, and it is the same list the
        // reservation walks.
        bool isSharps = key.Sharps > 0;
        foreach (var (step, alter) in KeySpelling.SignatureSteps(key.Sharps))
        {
            glyphs.Add((KeySignatureGlyphKind(alter), dx,
                KeySigStaffPositionForStep(clef, isSharps, step)));
            dx += GlyphMetrics.GetKeySignatureAccidentalWidth(alter);
        }
        width = dx;
        return InkFromTheLeftEdge(glyphs);
    }

    /// <summary>
    /// Moves a signature's glyphs right by however far their ink reaches LEFT of the walk's
    /// origin, so the signature's INK starts at its left edge — the edge its break-align
    /// column is placed by. A flat's box starts 0.12 left of its origin
    /// (GlyphMetrics.AccidentalFlat), a sharp's and a natural's at it, so a flat key moves 0.12
    /// and every other key not at all. The width does not move: each advance is a glyph's ink
    /// width, so the walk's sum already ends at the last glyph's ink right once its first
    /// starts at 0.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/break-alignment-interface.cc:241-243 Break_alignment_interface::calc_positioning_done
    ///   — offsets[r] = extents[l][RIGHT] + distance − extents[r][LEFT]: the KeySignature is
    ///   placed by its stencil's extent, whose LEFT is the first flat's ink, not its origin.
    /// MEASURED, 2.26.0 (Lab sessions/p830/ck dflat / dbes, one staff after a treble clef): the
    /// flats of F and B♭ major stood 0.117 right of where Lily# drew them, a G major's sharp
    /// where Lily# drew it, and the meter after either key where Lily# drew it — the column was
    /// right, the glyphs in it were not. Until session 831 every flat signature was drawn so.
    /// </remarks>
    private static List<(string Kind, double Dx, int StaffPosition)> InkFromTheLeftEdge(
        List<(string Kind, double Dx, int StaffPosition)> glyphs)
    {
        double inkLeft = 0;
        foreach (var (kind, dx, _) in glyphs)
            inkLeft = Math.Min(inkLeft, dx + GlyphMetrics.GetAccidentalBBox(kind).Left);
        if (inkLeft < 0)
            for (int i = 0; i < glyphs.Count; i++)
                glyphs[i] = (glyphs[i].Kind, glyphs[i].Dx - inkLeft, glyphs[i].StaffPosition);
        return glyphs;
    }

    /// <summary>The glyph a key-signature alteration is drawn with. Shared by the standard
    /// and non-traditional branches so a double sharp is one glyph name in one place.</summary>
    /// <remarks>
    /// LILYPOND-REF: scm/output-lib.scm:1136-1148 standard-alteration-glyph-name-alist — the
    /// alist keyed by alteration in WHOLE TONES: 0 natural, -1/2 flat, 1/2 sharp,
    /// 1 doublesharp, -1 flatflat. Lily# counts alterations in accidental STEPS, so its ±1 is
    /// LilyPond's ±1/2 and its ±2 is LilyPond's ±1 — the same five rows, one unit apart. The
    /// quarter-tone rows (±1/4, ±3/4) have no Lily# spelling and are deliberately absent.
    /// </remarks>
    private static string KeySignatureGlyphKind(int alter) => alter switch
    {
        >= 2 => "doubleSharp",
        1 => "sharp",
        -1 => "flat",
        <= -2 => "doubleFlat",
        _ => "natural",
    };

    /// <summary>
    /// Kerning between two adjacent cancellation naturals. The naturals are
    /// laid out left→right; the gap depends on whether the LEFT glyph's right
    /// edge and the RIGHT glyph's left edge overlap vertically: overlap → 0.3,
    /// corners just touch → 0.15, clear → 0.
    /// LILYPOND-REF: lily/key-signature-interface.cc — the left glyph contributes
    /// its ht_right [2p−6, 2p+3]; the right (already-placed) glyph contributes its
    /// last_ht_left = ht_right shifted +3 = [2p−3, 2p+6].
    /// </summary>
    private static double NaturalKernPadding(int prevPos, int curPos)
    {
        double lo1 = 2 * prevPos - 6, hi1 = 2 * prevPos + 3; // left glyph, right edge (ht_right)
        double lo2 = 2 * curPos - 3, hi2 = 2 * curPos + 6;   // right glyph, left edge (last_ht_left)
        double lo = Math.Max(lo1, lo2), hi = Math.Min(hi1, hi2);
        if (lo > hi) return 0;
        return hi > lo ? 0.3 : 0.15;
    }

    /// <summary>The (step, alter) pairs of a STANDARD key signature in print
    /// order (sharps F C G D A E B / flats B E A D G C F).</summary>
    /// <remarks>
    /// ⚠️ NOW A FORWARDER. It held a second spelling of the walk — <c>min(|sharps|, 7)</c>
    /// copies of <c>sign(sharps)</c> — which is the same list <see cref="KeySignatureGlyphs"/>
    /// and <c>SpacingRules.KeySignatureInkWidth</c> each built for themselves, and all three
    /// would have had to learn the wrap past seven separately (HANDOFF §5.2.1②).
    /// </remarks>
    private static List<(int Step, int Alter)> StandardKeySteps(int sharps) =>
        [.. KeySpelling.SignatureSteps(sharps)];

    /// <summary>Key-signature staff position for an ARBITRARY step (custom
    /// signatures) — same octave-choice tables, indexed by step instead of the
    /// standard order.
    /// LILYPOND-REF: scm/output-lib.scm:1056 key-signature-interface::alteration-positions —
    /// staffPosition = hi − modulo(hi − (c0 + step), 7).</summary>
    private static int KeySigStaffPositionForStep(ClefType clef, bool sharpish, int step)
    {
        int c0Position = clef switch
        {
            ClefType.Bass or ClefType.Bass8Below => 6,
            ClefType.Alto or ClefType.Percussion => 0,
            ClefType.Tenor => 2,
            ClefType.Soprano => -4,
            ClefType.MezzoSoprano => -2,
            ClefType.Baritone => 4,
            _ => -6,
        };
        int cPos = ((c0Position % 7) + 7) % 7;
        int[] positions = sharpish ? KeySigSharpPositions : KeySigFlatPositions;
        int hi = positions[cPos];
        int diff = hi - (cPos + step);
        return hi - (((diff % 7) + 7) % 7);
    }

    /// <summary>Staff position of the <paramref name="index"/>-th accidental in print
    /// order — the by-INDEX face of <see cref="KeySigStaffPositionForStep"/>, kept for the
    /// cancellation walk, which counts naturals rather than reading a signature.</summary>
    /// <remarks>
    /// ⚠️ It used to hold its own copy of the print order (<c>KeySigSharpSteps</c> /
    /// <c>KeySigFlatSteps</c>, byte-identical to <c>KeySpelling.SharpOrder</c> /
    /// <c>FlatOrder</c>) and its own copy of the modulo. Both are gone: the order comes from
    /// <see cref="KeySpelling.PrintOrder"/> and the arithmetic from the by-step function, so
    /// there is one home for each (HANDOFF §5.2.1②).
    /// </remarks>
    private static int KeySigStaffPosition(ClefType clef, bool isSharps, int index) =>
        KeySigStaffPositionForStep(clef, isSharps, KeySpelling.PrintOrder(isSharps ? 1 : -1)[index]);
}
