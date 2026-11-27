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
using System.Linq;
using LilySharp.Core.Rendering;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using LilySharp.Core.Tablature;

namespace LilySharp.Core.Svg.Layout;

/// <summary>
/// Layout information for an articulation mark.
/// All coordinates are in staff spaces.
/// </summary>
/// <remarks>
/// LILYPOND-REF: define-grobs.scm:2992-3024 Script grob
/// LILYPOND-REF: script-interface.cc positioning logic
/// </remarks>
internal readonly record struct ArticulationLayout(
    int MeasureIndex,       // Measure containing this articulation
    int ItemIndex,          // Item index within measure (for X alignment)
    double X,               // Absolute X position (staff spaces from score start)
    double YUp,             // Y in the LilyPond-native Y-up frame: staff-spaces ABOVE
                            // this script's staff middle line, up-positive (frame B).
                            // The renderer/skyline reflect it to device (middle − Y-up)
                            // against the staff middle they resolve.
    string Glyph,           // SMuFL glyph to render
    bool IsAbove,           // Whether placed above the note
    int SourcePosition,     // For click-to-source mapping
    // The font-size this grob STATES, in LilyPond's sixths of an octave (0 = the score's
    // own, an editorial accidental −2). It decides BOTH the magnification and WHICH
    // Emmentaler design is read and drawn — see EmmentalerDesignSize / GlyphMetrics.
    // AtFontSize. It replaced a bare Scale on 2026-08-02: a scale cannot say which design.
    double FontSizeStep = 0.0,
    GlyphMetrics.BBox Ink = default, // Ink box relative to the anchor (for skyline seeding)
    int SourceIndex = -1,   // F3/B: index into score.Articulations (data-pos resolved at render)
    int StaffIndex = 0,     // Which staff this script sits on (per-staff below-staff seeding)
    // The script's DECLARED skyline-horizontal-padding (staccato/staccatissimo 0.10,
    // downbow 0.20, everything else 0) — baked from the type exactly as the priority below
    // is. It is not decoration: LilyPond's Script profile IS its stencil skyline PADDED by
    // this number (lily/stencil-integral.cc:881-893), so every consumer of the profile sees
    // a shape up to 2× the glyph's own width. See ArticulationSpacing.SkylineHorizontalPadding.
    double SkylineHorizontalPadding = 0.0,
    double? OutsideStaffPriority = null, // The script's outside-staff-priority (the
                            // fermata family's DECLARED 75), or null for the scripts that
                            // declare none — LilyPond's #f, which is not a zero (a grob
                            // declaring 0 would be the first MOVER placed). Baked from the
                            // type by the engraver the way LilyPond resolves a Script's
                            // properties out of scm/script.scm — EXCEPT that a priority-less
                            // script sorted after a mover on the same note & side is bumped
                            // to mover_priority + 0.1 by the script-column walk (Calculate),
                            // which is why this is a double: 75.1 is a real LilyPond value.
                            // A script WITH a priority is a mover in the outside-staff
                            // collision pass, one without seeds the occupancy the movers
                            // clear. See ArticulationSpacing.OutsideStaffPriority.
    // True for a script written on an R — LilyPond's MultiMeasureRestScript, a grob of its own:
    // centred on the rest spanner, sided off it and its count, priority 40, outside-staff-padding
    // 0. Set by the engraver, read by PlaceOnMultiMeasureRests (which re-places it once the rest
    // is laid out) and by the outside-staff stacker (its own padding).
    // LILYPOND-REF: scm/define-grobs.scm:2450-2463 MultiMeasureRestScript — outside-staff-priority 40, outside-staff-padding 0, parent-alignment-X CENTER
    bool OnMultiMeasureRest = false
);

/// <summary>
/// An <c>avoid-slur = #'inside</c> mark placed for a slur's scorer, carrying the VOICE it was
/// written in: LilyPond's Slur_engraver is consisted into the <c>Voice</c> context, so a bow is
/// only scored around the marks of its own voice — the same key the opposite direction
/// (<c>outside_slur_callback</c>) looks scripts up by.
/// </summary>
/// <remarks>LILYPOND-REF: ly/engraver-init.ly:359-423 — Slur_engraver (:423) and
/// Script_engraver (:415) are both consisted into the <c>\name Voice</c> context declared at
/// :359, so a script and a slur meet only inside one voice.</remarks>
internal readonly record struct InsideSlurScript(ArticulationLayout Layout, int VoiceIndex);

/// <summary>
/// Calculates positions for articulation marks.
/// Implements LilyPond's articulation positioning algorithm.
/// </summary>
/// <remarks>
/// LILYPOND-REF: script-engraver.cc:235-250 Script_engraver::acknowledge_rhythmic_head
/// LILYPOND-REF: side-position-interface.cc:92-111 axis_aligned_side_helper
///
/// LilyPond places articulations with:
/// - avoid-slur: around
/// - direction: automatically chosen based on stem direction
/// - padding: 0.2 staff spaces
/// - staff-padding: 0.25 staff spaces
/// </remarks>
internal static class ArticulationEngraver
{
    /// <summary>A script's vertical padding to its support — the shared LP table
    /// (fermata 0.40, portato 0.45, else 0.20). See <see cref="ArticulationSpacing"/>.</summary>
    private static double PaddingFor(ArticulationType type) =>
        ArticulationSpacing.VerticalPadding(type);

    // staff-padding (Script's 0.25, a diagram's TextScript 0.5) is ArticulationSpacing.StaffPadding.

    /// <summary>The Script grob's horizon-padding — the horizontal widening its
    /// engraver-level side-position pays in every skyline distance ("to avoid
    /// interleaving with accidentals"). The outside-staff PASS does not pay it
    /// (that pass's horizon padding is outside-staff-horizontal-padding, which
    /// Script leaves at 0 — see OutsideStaffStacker.PlaceAboveArticulations).</summary>
    // LILYPOND-REF: lily/side-position-interface.cc:354-357 aligned_side — spends the
    //   grob's horizon-padding in dim.distance(my_dim, hpad); the 0.1 is the Script
    //   grob's own declaration (scm/define-grobs.scm:2999, "to avoid interleaving
    //   with accidentals").
    private const double ScriptHorizonPadding = 0.1;

    // The guitar bend-up's and the scoop's / plop's X placement (staff spaces). The fall and
    // the doit are NOT here: they are LilyPond's BendAfter, placed by bend::print's rule
    // (BendAfterGeometry) in the fall branch below.
    // LILYSHARP-OWN: the bend-up is Lily#'s own arrow-and-label device — LilyPond's guitar
    //   bend is the BendSpanner of scm/output-lib.scm:2844 bend-spanner::print, unported —
    //   and LilyPond has no scoop or plop at all (no grob and no event spells either).
    //   departs from: bend-spanner::print's bend::calc-bend-x-begin (the bend-up); nothing (scoop/plop).
    //   goes away when: the bend spanner is ported; never for the scoop and plop.
    //   observed by: OwnGestureGeometryTests (an identity net on the drawn values; none against LilyPond).
    /// <summary>X offset of a bend-up's curve from the fret digit on a TAB staff. LILYSHARP-OWN (above).</summary>
    private const double BendTabXOffset = 0.5;
    /// <summary>X gap between a bend-up's curve and the notehead's right edge. LILYSHARP-OWN (above).</summary>
    internal const double BendHeadPadding = 0.15;
    /// <summary>X offset for a curve that arrives FROM THE LEFT (scoop/plop). LILYSHARP-OWN (above).</summary>
    internal const double BendApproachXOffset = 1.55;
    /// <summary>How long the scoop's / plop's curve is, left of where it arrives. LILYSHARP-OWN (above).</summary>
    internal const double BendApproachLength = 1.25;
    /// <summary>How far below (a scoop) or above (a plop) the head's row the curve starts. LILYSHARP-OWN (above).</summary>
    internal const double BendApproachDepth = 1.7;
    /// <summary>The curve's line thickness. LILYSHARP-OWN (above).</summary>
    internal const double BendApproachThickness = 0.13;

    /// <summary>
    /// How far LEFT of its column a scooped or plopped note's curve reaches: the gap it
    /// arrives at, its length and half its line. The room the column keeps for it
    /// (<c>SpacingRules.CalculateLeftExtent</c>, <c>ItemSkylineFactory.AddApproachGesture</c>).
    /// </summary>
    /// <remarks>
    /// Until grammar evaluation 4 (2026-11-13) the curve was drawn and never spaced for: a
    /// rest before a scooped quarter stood entirely inside it, and on a line's first note it
    /// ran 0.92 into the time signature (bigband/r-10: "C looks like cut time").
    /// LILYSHARP-OWN: LilyPond has no scoop or plop, so there is no grob whose room this is.
    ///   departs from: nothing — there is no LilyPond counterpart to depart from.
    ///   goes away when: LilyPond grows one.
    ///   observed by: EngravingCollisions4Tests (the curve clears the rest, the head and the time signature before it).
    /// </remarks>
    internal const double BendApproachLeftReach = BendApproachXOffset + BendApproachLength + BendApproachThickness / 2;

    /// <summary>The row a scoop's or plop's curve arrives at, in staff positions — the one the
    /// placement below hangs it at.</summary>
    internal static int ApproachRow(MusicItem item) => GetStaffPosition(item);

    // Notehead half-extent and stem length: the canonical values live in
    // EngravingDefaults (single source of truth, LILYPOND-REF there).
    private const double NoteheadHalfHeight = EngravingDefaults.NoteheadHalfHeight;
    private const double DefaultStemLength = EngravingDefaults.DefaultStemLength;

    // Editorial (suggestion) accidentals print at font-size -2.
    // LILYPOND-REF: scm/define-grobs.scm:101 AccidentalSuggestion (font-size . -2)
    private const double EditorialFontSizeStep = -2.0;

    /// <summary>What that font-size multiplies a length by — <c>magstep(-2)</c>.</summary>
    /// <remarks>
    /// It was written down as 0.7937 until 2026-08-02, four digits of magstep(-2) =
    /// 0.79370053. A rounded scale inside a placement law is the same defect the grace's
    /// 0.65 was (see EmmentalerDesignSize.Magstep).
    /// </remarks>
    private static readonly double EditorialScale =
        EmmentalerDesignSize.Magstep(EditorialFontSizeStep);

    /// <summary>
    /// The FONT an editorial accidental reads: the design font-size −2 selects (the 16),
    /// already magnified. Nothing read out of it is multiplied again.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/font-select.cc:115-186 select_font — Emmentaler is optically
    ///   sized, so this is NOT the 20's box scaled: the 16 design's own sharp is drawn
    ///   wider in its own staff spaces. See GlyphMetrics.AtFontSize.
    /// </remarks>
    private static MusicFontDesign EditorialFont
        => MusicFont.Current.SizedAt(EditorialFontSizeStep);

    // Staff middle line position (see EngravingDefaults.StaffMiddle).
    private const double StaffMiddle = EngravingDefaults.StaffMiddle;

    // Breathing-sign placement on the bar's LAST note (a sign between two notes is placed at
    // its own column instead — BreathingSignItem): gap to the RIGHT of the note's right edge.
    private const double BreathGap = 0.55;
    // The glyph's origin on the staff's TOP line, as LilyPond's offset callback puts it — it
    // was 0.5 above it until 2026-10-07 (MEASURED, Lab sessions/p851/breath: LilyPond's comma
    // and caesura paths are translated to the top line itself).
    // LILYPOND-REF: lily/breathing-sign.cc:262-277 offset_callback — the line span's UP end.
    private const double BreathStaffY = 0.0;

    /// <summary>
    /// Iteration order that stacks multiple scripts on one note in LilyPond's
    /// script-priority order (staccato innermost, then tenuto, then default
    /// scripts, then fermata), independent of the written order. Groups by note
    /// (first-occurrence index keeps notes in their original order) and sorts by
    /// priority within each note; the sort is stable so equal priorities keep the
    /// written order. Reorders the ITERATION (not the array): SourceIndex must
    /// stay the articulation's original index for click-to-source mapping.
    /// </summary>
    /// <remarks>LILYPOND-REF: scm/script.scm script-priority.
    /// <para>
    /// The sort is an insertion sort over the two keys read once into stack buffers, and it is
    /// STABLE as the <c>OrderBy</c>/<c>ThenBy</c> chain it replaced was — the arrival order is
    /// already note order nearly everywhere, so the walk is close to linear. MEASURED (session
    /// 508's census of every copy in Core, Release, the reader's corpus, eight forward
    /// keystrokes a book): the chain's key arrays, maps and result were 2,296 B a keystroke,
    /// 1.74 sorts of 41 scripts.
    /// </para>
    /// </remarks>
    private static int[] OrderByScriptPriority(ImmutableArray<ArticulationItem> articulations)
    {
        int n = articulations.Length;
        int[] order = new int[n];
        for (int i = 0; i < n; i++)
            order[i] = i;
        if (n > 1)
        {
            // One entry per distinct note, so the articulation count is the BOUND
            // (several scripts on one note share an entry) — and it is the tightest
            // one available here without walking the array twice.
            // Lent, and given back cleared once the sort has read it (see t_firstSeen).
            var firstSeen = t_firstSeen ?? new Dictionary<(int, int, int), int>(articulations.Length);
            t_firstSeen = null;
            firstSeen.EnsureCapacity(articulations.Length);
            for (int k = 0; k < articulations.Length; k++)
            {
                var a = articulations[k];
                var nk = (a.StaffIndex, a.MeasureIndex, a.ItemIndex);
                if (!firstSeen.ContainsKey(nk)) firstSeen[nk] = k;
            }
            Span<int> note = n <= 256 ? stackalloc int[n] : new int[n];
            Span<int> priority = n <= 256 ? stackalloc int[n] : new int[n];
            for (int k = 0; k < n; k++)
            {
                var a = articulations[k];
                note[k] = firstSeen[(a.StaffIndex, a.MeasureIndex, a.ItemIndex)];
                priority[k] = ScriptPriority(a);
            }
            firstSeen.Clear();
            t_firstSeen = firstSeen;
            for (int k = 1; k < n; k++)
            {
                int x = order[k];
                int j = k;
                while (j > 0 && (note[order[j - 1]] > note[x]
                                 || (note[order[j - 1]] == note[x] && priority[order[j - 1]] > priority[x])))
                {
                    order[j] = order[j - 1];
                    j--;
                }
                order[j] = x;
            }
        }
        return order;
    }

    /// <summary>
    /// The three scratch containers of one <see cref="CalculateWithFingerings"/> call whose type
    /// arguments are tuples — the first index of each note in the priority sort, the beam keys
    /// the scripts can ask for, and the beamed-stem map narrowed to them — lent from ones the
    /// thread keeps between calls.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 465's census of the containers whose type arguments hold a tuple —
    /// neither earlier census walked past the paren): 3,171 + 2,517 + 6,164 B a keystroke, and
    /// every one unreachable when the render returned. All three are read only inside the call
    /// that fills them (the sort's key selector runs to completion at <c>ToArray</c>; the map
    /// and the key set are asked by the script walk and by the tab branch's
    /// <see cref="BuildBeamGroupMap"/>, which keeps neither), and what leaves is the layout
    /// array. RENTING TAKES THEM OUT OF THE DRAWER (session 421's idiom); THE CLEARING IS ON
    /// GIVE (session 456) — a stale beam key would narrow the next page's map to a note that
    /// is not there, a stale tip would put a script on another page's beam. The tips map
    /// holds <see cref="BeamLayout"/> references until it is cleared, which is why the give
    /// clears it and does not merely forget it.
    /// </remarks>
    [ThreadStatic]
    private static Dictionary<(int, int, int), int>? t_firstSeen;

    /// <inheritdoc cref="t_firstSeen"/>
    [ThreadStatic]
    private static HashSet<(int, int, int, int)>? t_wantedBeamKeys;

    /// <inheritdoc cref="t_firstSeen"/>
    [ThreadStatic]
    private static Dictionary<(int Staff, int Voice, int Measure, int Item), (BeamLayout Beam, double StemX, bool StemUp)>? t_beamedTips;

    /// <summary>
    /// Calculates layout for all articulations in a score.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: side-position-interface.cc:193-400 aligned_side()
    /// Articulations are positioned relative to the note's staff position:
    /// - For notes above middle line: articulations go below (unless overridden)
    /// - For notes below middle line: articulations go above (unless overridden)
    /// - Fermata and ornaments always go above
    /// </remarks>
    /// <param name="fonts">The SCORE's text metrics — the fingering digits' plan. Passed
    /// beside <paramref name="score"/> because callers hand this engraver a one-voice
    /// <see cref="Score"/> built for the walk, which carries no <c>fonts</c> plan of its own.</param>
    public static ImmutableArray<ArticulationLayout> Calculate(
        ScoreTextMetrics fonts,
        Score score,
        ImmutableArray<ArticulationItem> articulations,
        ImmutableArray<MeasureLayout> measureLayouts,
        Dictionary<int, ImmutableArray<Measure>>? measuresByStaff = null,
        Func<int, int, double>? staffYAt = null,
        Dictionary<int, Staff>? staffByIndex = null,
        ImmutableArray<BeamLayout> beamLayouts = default,
        ImmutableArray<TieLayout> tieLayouts = default,
        ImmutableArray<SlurLayout> slurLayouts = default,
        Func<Staff, ImmutableDictionary<RestShiftKey, double>>? restShiftsOf = null)
        => CalculateWithFingerings(fonts, score, articulations, measureLayouts, measuresByStaff,
            staffYAt, staffByIndex, beamLayouts, tieLayouts, slurLayouts, default, out _,
            restShiftsOf: restShiftsOf);

    /// <summary>Whether a mark is one the SLUR has to be scored around rather than one the
    /// slur pushes aside — <c>avoid-slur = #'inside</c>.</summary>
    internal static bool IsInsideSlurScript(ArticulationType type) =>
        SlurAvoidanceOf(type) == SlurAvoid.Inside;

    /// <summary>
    /// One staff's marks that go through the side-position walk — the input every per-staff
    /// caller of this engraver wants, spelled once. <paramref name="measures"/> narrows it
    /// further to a system's own bars when the caller runs per system.
    /// </summary>
    internal static ImmutableArray<ArticulationItem> SidePositionedScriptsOf(
        ImmutableArray<ArticulationItem> articulations, int staffIndex,
        HashSet<int>? measures = null)
    {
        if (articulations.IsDefaultOrEmpty)
            return ImmutableArray<ArticulationItem>.Empty;
        // Lent (see t_sideScripts); ToImmutable copies, so the builder is finished with here.
        var b = t_sideScripts ?? ImmutableArray.CreateBuilder<ArticulationItem>();
        t_sideScripts = null;
        foreach (var a in articulations)
            if (a.StaffIndex == staffIndex && IsSidePositionedScript(a.Type)
                && (measures == null || measures.Contains(a.MeasureIndex)))
                b.Add(a);
        var scripts = b.ToImmutable();
        b.Clear();
        t_sideScripts = b;
        return scripts;
    }

    /// <summary>
    /// The builder <see cref="SidePositionedScriptsOf"/> filters one staff's scripts into, lent
    /// from one the thread keeps between calls.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 475's census at HEAD, Release, the reader's corpus, eight forward
    /// keystrokes a book): 2.46 builds a keystroke at 14.21 scripts (max 359), 1,077 B a
    /// keystroke, none reachable once the render returned — <c>ToImmutable</c> copies (session
    /// 459's probe), and the method's one exit after the rent is its last line. RENTING TAKES IT
    /// OUT OF THE DRAWER (session 421's idiom), THE CLEARING IS ON GIVE (session 456): a builder
    /// given back dirty would hand the next staff this staff's scripts. WHAT IT RETAINS is one
    /// emptied builder a thread at that thread's most-scripted staff.
    /// </remarks>
    [ThreadStatic]
    private static ImmutableArray<ArticulationItem>.Builder? t_sideScripts;

    /// <summary>
    /// The <c>avoid-slur = #'inside</c> marks of one staff, placed with NO slur — the boxes a
    /// slur's scorer needs in its extra-encompass set (<c>ElementCoordinator.LayoutSlurs</c>).
    /// Empty when the staff carries no such mark, which is the gate: the walk is not run for a
    /// staff whose scripts all ride OFF the bow instead.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS IS AN ORDERING CLAIM, NOT A SHORTCUT. An <c>'inside</c> script's own placement
    /// does not depend on the slur — that is precisely what <c>'inside</c> means in
    /// scm/script.scm, and why LilyPond can hand the scorer the script's extent while the bow
    /// is still being chosen (lily/slur-scoring.cc:850-884 asks each encompass-object for
    /// <c>extent</c>, which triggers that grob's own side-position callback). So the walk is
    /// run here WITHOUT slurs and its <c>'inside</c> answers are final; the drawn pass runs it
    /// again WITH them, and only the <c>'around</c>/<c>'outside</c> marks move between the two.
    /// <para>
    /// ⚠️ THE SAME ENGRAVER, NOT A SECOND SPELLING — the argument
    /// <see cref="MultiStaffLayouter.StaffArticulationLayouts"/> makes for the skyline's copy.
    /// The whole script list is walked, not just the <c>'inside</c> marks, because a note's
    /// column stacks them together (a marcato sits on the staccato below it); only the RESULT
    /// is filtered.
    /// </para>
    /// <para>
    /// ⚠️ Fingerings are not in this walk (the fingering-less overload, as the per-staff
    /// skyline pass uses), so an <c>'inside</c> mark stacked ABOVE a fingering on the same note
    /// hands the scorer the band it would have had without the digit. No book reaches that
    /// pairing; the ledger's <c>slur.script.*</c> pair does not.
    /// </para>
    /// </remarks>
    internal static ImmutableArray<InsideSlurScript> InsideSlurScriptLayouts(
        ScoreTextMetrics fonts,
        Score score,
        ImmutableArray<ArticulationItem> articulations,
        ImmutableArray<MeasureLayout> measureLayouts,
        Dictionary<int, ImmutableArray<Measure>>? measuresByStaff = null,
        Func<int, int, double>? staffYAt = null,
        Dictionary<int, Staff>? staffByIndex = null,
        ImmutableArray<BeamLayout> beamLayouts = default,
        ImmutableArray<TieLayout> tieLayouts = default)
    {
        if (articulations.IsDefaultOrEmpty)
            return ImmutableArray<InsideSlurScript>.Empty;
        bool anyInside = false;
        foreach (var a in articulations)
            if (IsInsideSlurScript(a.Type)) { anyInside = true; break; }
        if (!anyInside)
            return ImmutableArray<InsideSlurScript>.Empty;

        var placed = Calculate(fonts, score, articulations, measureLayouts, measuresByStaff,
            staffYAt, staffByIndex, beamLayouts, tieLayouts, slurLayouts: default);
        var inside = ImmutableArray.CreateBuilder<InsideSlurScript>();
        foreach (var l in placed)
            if (l.SourceIndex >= 0 && l.SourceIndex < articulations.Length
                && IsInsideSlurScript(articulations[l.SourceIndex].Type))
                inside.Add(new InsideSlurScript(l, articulations[l.SourceIndex].VoiceIndex));
        return inside.ToImmutable();
    }

    // The Fingering grob's own side-position padding (its vertical float off whatever
    // supports it in the column) — the Script table does not carry it because Fingering
    // is its own grob, not a script.scm entry. ONE HOME: the island pass spends the same
    // 0.5 off the staff, the heads and the digit below (FingeringEngraver.Padding), and
    // the two used to be two literals with two citations of the same property.
    private const double FingeringPadding = FingeringEngraver.Padding;

    /// <summary>
    /// <see cref="Calculate"/>, with the note-attached FINGERINGS entering each note's
    /// script column: a vertically-oriented fingering is a script at priority
    /// 100 + direction × head position (<see cref="FingeringLayout.ColumnPriority"/>),
    /// so it is stacked INTO the walk — it clears the scripts below its slot and the
    /// scripts above its slot clear it. <paramref name="fingerings"/> come in at their
    /// island answer (staff/head clearance) and leave in <paramref name="adjustedFingerings"/>
    /// at their column answer; entries that do not enter a column (chord fingerings)
    /// pass through unchanged.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/new-fingering-engraver.cc:314-340 position_scripts — an
    ///   up/down-oriented fingering gets Side_position_interface Y-axis and
    ///   script-priority 100 + d·position, which is what makes Script_column sort it
    ///   between a tenuto (−50) and a bow (180);
    ///   lily/script-column.cc:160-186 order_grobs — the shared walk.
    /// ⚠️ The per-staff SKYLINE pass (MultiStaffLayouter.StaffArticulationLayouts) still
    /// calls the fingering-less overload, so a mover's occupancy seed over a
    /// fingering-bearing stack carries the scripts' chain answers without the fingering's
    /// ink — no corpus book or fixture reaches that pairing yet (a fermata directly over
    /// a fingered note); when one does, that call site needs the same fingerings.
    /// </remarks>
    internal static ImmutableArray<ArticulationLayout> CalculateWithFingerings(
        ScoreTextMetrics fonts,
        Score score,
        ImmutableArray<ArticulationItem> articulations,
        ImmutableArray<MeasureLayout> measureLayouts,
        Dictionary<int, ImmutableArray<Measure>>? measuresByStaff,
        Func<int, int, double>? staffYAt,
        Dictionary<int, Staff>? staffByIndex,
        ImmutableArray<BeamLayout> beamLayouts,
        ImmutableArray<TieLayout> tieLayouts,
        ImmutableArray<SlurLayout> slurLayouts,
        ImmutableArray<FingeringLayout> fingerings,
        out ImmutableArray<FingeringLayout> adjustedFingerings,
        IReadOnlyDictionary<int, (SystemLayout System, MeasureLayout Measure)>? prebuiltMeasureMap = null,
        ImmutableArray<GraceNoteItem> graceNotes = default,
        Func<Staff, ImmutableDictionary<RestShiftKey, double>>? restShiftsOf = null)
    {
        adjustedFingerings = fingerings;
        // ⚠️ THE FINGERINGS ARE A SECOND REASON TO BE HERE, and until 2026-08-11 they were
        // not: a score with digits and NO scripts returned on this line, so the fingering
        // flush below — which is where a digit takes its column supports and, since the same
        // date, rides off a slur's bow — never ran for the commonest fingered book of all.
        // The ledger pair fingering.slur.{bound,interior}-note is exactly such a book (one
        // note, one digit, one slur, no script), and it read its control until this guard
        // learned to count both lists.
        if (articulations.IsDefaultOrEmpty && fingerings.IsDefaultOrEmpty)
            return ImmutableArray<ArticulationLayout>.Empty;

        int[] order = OrderByScriptPriority(articulations);

        // The drawn ties whose START or END moment a script sits on: each becomes a
        // side-position SUPPORT of that moment's scripts, which is the whole of
        // LilyPond's "scripts avoid ties" — the accent on a tied note rides up over
        // the bow's shoulder. Keyed by the script's own note; a chord's per-member
        // ties all land on the one item and all support all of its scripts, exactly
        // as every one of them is acknowledged in LilyPond. A tie broken at a system
        // break supports through the piece that KEEPS the relevant bound (the start
        // moment reads the un-broken-left piece, the end moment the un-broken-right
        // one — break substitution hands LilyPond the same piece).
        // LILYPOND-REF: lily/script-engraver.cc:204-222 acknowledge_tie /
        //   acknowledge_end_tie — Side_position_interface::add_support (script, tie)
        //   at the tie's start and end timesteps respectively.
        Dictionary<(int Staff, int Voice, int Measure, int Item), List<TieLayout>>?
            tiesAtBound = null;
        if (!tieLayouts.IsDefaultOrEmpty)
        {
            foreach (var t in tieLayouts)
            {
                int tieStaff = Math.Max(t.StaffIndex, 0);
                if (!t.IsBrokenLeft)
                    AddTieBound((tieStaff, t.Tie.VoiceIndex,
                        t.Tie.StartMeasureIndex, t.Tie.StartItemIndex), t);
                if (!t.IsBrokenRight)
                    AddTieBound((tieStaff, t.Tie.VoiceIndex,
                        t.Tie.EndMeasureIndex, t.Tie.EndItemIndex), t);
            }
            void AddTieBound((int, int, int, int) key, TieLayout t)
            {
                tiesAtBound ??= RentTieBounds();
                if (!tiesAtBound.TryGetValue(key, out var list))
                    // Capacity 1, from OBSERVATION and not from an argument: a chord's
                    // members can all land on the one item, but the price instrument read
                    // 1.01 ties a bound (max 2) over the reader's corpus, so the default four
                    // slots were three wasted. The poison run tests it. Pooled since session
                    // 464 (see RentTieList).
                    tiesAtBound[key] = list = RentTieList();
                list.Add(t);
            }
        }

        // The drawn slurs by (staff, voice, measure) — every measure a slur's span
        // touches carries its pieces, so a script's lookup is one dictionary hit
        // and a scan of that measure's few slurs, not the voice's whole list. A
        // script on any note a slur COVERS (start note through end note —
        // Slur_engraver acknowledges every Script grob made while its slur runs)
        // gets outside_slur_callback chained onto its side-position answer, keyed
        // by its avoid-slur declaration. Unlike the ties above there is NO
        // chord-member gate: a member's Script grob is acknowledged like any other
        // (ADD_ACKNOWLEDGER (script) matches the grob, not its maker).
        // LILYPOND-REF: lily/slur-engraver.cc:162-167 acknowledge_script;
        //   lily/slur.cc:388-402 auxiliary_acknowledge_extra_object — 'outside /
        //   'around chain outside_slur_callback, 'inside becomes extra encompass
        //   (the SLUR bends, the script stays), 'ignore does nothing.
        Dictionary<(int Staff, int Voice, int Measure), OneOrMany<SlurLayout>>? slursAtMeasure = null;
        if (!slurLayouts.IsDefaultOrEmpty)
        {
            // Lent, and given back cleared at the end (see t_slursAtMeasure).
            slursAtMeasure = t_slursAtMeasure ?? new Dictionary<(int, int, int), OneOrMany<SlurLayout>>();
            t_slursAtMeasure = null;
            foreach (var s in slurLayouts)
            {
                int slurStaff = Math.Max(s.StaffIndex, 0);
                var sl = s.Slur;
                for (int m = sl.StartMeasureIndex; m <= sl.EndMeasureIndex; m++)
                {
                    var key = (slurStaff, sl.VoiceIndex, m);
                    // ⚠️ BY REFERENCE. OneOrMany.Add mutates the struct, so TryGetValue's
                    // copy would keep only the first slur of a bucket (OneOrMany's remarks).
                    System.Runtime.InteropServices.CollectionsMarshal
                        .GetValueRefOrAddDefault(slursAtMeasure, key, out _).Add(s);
                }
            }
        }

        // WHICH entry of the list a measure index names. The annotation pass hands the whole
        // score's layouts, where the two coincide; the per-staff skyline pass hands ONE
        // system's, where they do not — system 2's first entry is MeasureIndex 4. Indexing
        // positionally read a neighbour's measure there (or fell off the end and dropped the
        // script), which is the same positional/by-index trap MultiStaffLayouter.LyricRowInk
        // names on its own overload.
        // The whole-score caller (the annotation pass) hands its own map over — it walked the
        // same layouts for its staff-Y resolver and its tail, and both keep the LAST entry for
        // a repeated MeasureIndex. The per-system callers arrive without one and build theirs,
        // which is a fill the size of ONE system.
        Dictionary<int, MeasureLayout>? layoutAtOwn = null;
        if (prebuiltMeasureMap == null)
        {
            layoutAtOwn = new Dictionary<int, MeasureLayout>(measureLayouts.Length);
            foreach (var m in measureLayouts)
                layoutAtOwn[m.MeasureIndex] = m;
        }
        bool TryLayoutAt(int measureIndex,
            [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out MeasureLayout layout)
        {
            if (layoutAtOwn != null)
                return layoutAtOwn.TryGetValue(measureIndex, out layout);
            if (prebuiltMeasureMap!.TryGetValue(measureIndex, out var e))
            {
                layout = e.Measure;
                return true;
            }
            layout = null;
            return false;
        }

        // THE KEYS THE TWO BEAM MAPS CAN BE ASKED FOR, WHICH IS ONE PER SCRIPT. Both are
        // looked up at the articulation's OWN (staff, voice, measure, item) — the only lookup
        // either map has in this method — so the set of questions is known before the folds
        // run, and a whole-score fold is a map ~23x larger than the questions put to it
        // (COUNTED, session 419, the user's 231-book corpus, per call: 561 entries built,
        // 24.7 asked; 1.47% of a keystroke across the two passes). Narrowed here rather than
        // in the builders' other callers: FingeringEngraver hands its own unit's beams and
        // wants all of them.
        // ⚠️ THE OBSERVER WAS CHECKED, NOT ASSUMED (session 419, RULES §5.3): a poison that
        // lets the narrowed map answer NOTHING reddens the snapshots test/fermata-down,
        // test/scripts-stem-support and test/drum-groove.
        // Both lent, and given back cleared at the end (see t_firstSeen).
        var wantedBeamKeys = t_wantedBeamKeys ?? new HashSet<(int, int, int, int)>(
            articulations.IsDefaultOrEmpty ? 0 : articulations.Length);
        t_wantedBeamKeys = null;
        if (!articulations.IsDefaultOrEmpty)
        {
            wantedBeamKeys.EnsureCapacity(articulations.Length);
            foreach (var a in articulations)
                wantedBeamKeys.Add((a.StaffIndex, a.VoiceIndex, a.MeasureIndex, a.ItemIndex));
        }
        var beamedTips = t_beamedTips ?? new Dictionary<(int, int, int, int), (BeamLayout, double, bool)>();
        t_beamedTips = null;
        FillBeamedStemTips(beamLayouts.AsSpan(), wantedBeamKeys, beamedTips);
        // …AND THE TAB MAP IS BUILT ON THE FIRST TAB ASK, not on every call. Only the tab
        // branch below reads it, and a script on a NUMBERS-ONLY tab staff is dropped before
        // that branch (TabStaffStencils.BlanksScript), so the ask can be zero on a book full
        // of tab staves: COUNTED over the same sweep, the map was asked for 0 times in
        // 1,848 keystrokes while costing 1.02% of every one of them.
        // ⚠️ ITS observers are a different three, and they were checked the same way: a poison
        // that answers the tab branch with an empty map reddens test/tab-beam-script,
        // test/tab-staccato-beam-side and test/tab-beam-slope. The corpus sweep says NOTHING
        // about this half — 0 asks — so the snapshots are the whole of its evidence.
        Dictionary<(int Staff, int Voice, int Measure, int Item), BeamLayout>? beamGroups = null;
        // Lent, and given back cleared after the copy at the end (see t_layouts).
        var layouts = t_layouts ?? ImmutableArray.CreateBuilder<ArticulationLayout>();
        t_layouts = null;
        if (layouts.Capacity < articulations.Length)
            layouts.Capacity = articulations.Length;
        // Per-note, per-side SUPPORT CHAIN so stacked scripts don't overprint: every
        // priority-less script already placed on the same (staff, measure, item, side)
        // becomes a side-position support of the scripts after it.
        // LILYPOND-REF: lily/script-column.cc:160-186 order_grobs — each script without
        //   an outside-staff-priority is added to the side-support-elements of the
        //   scripts ordered after it (:168-171); the ones WITH a priority are movers
        //   and are left to the outside-staff machinery.
        var supportScripts = RentSupportScripts();
        // The previous script of each (note, side) in the priority-ordered walk: its
        // DECLARED priority and its CURRENT one (they differ once a script is bumped).
        // LILYPOND-REF: lily/script-column.cc:147-156 order_grobs — last /
        //   last_initial_outside_staff carried across the sorted loop.
        // Built on the first write, which only a mover-carrying page makes (session 534: 1.88
        // a keystroke, 99.5% empty at drain, 152 B each keystroke).
        Dictionary<(int, int, int, bool), (double? InitialOsp, double? CurrentOsp)>? lastOnKey = null;
        // How many scripts each note carries: built on the first ask, which only a staccato
        // on its stem's side makes (IsTheOnlyScriptOfItsNote).
        Dictionary<(int, int, int, int), int>? scriptsOfNotes = null;
        // The bump can only ever fire when SOME script declares a priority (a mover is
        // what converts its followers), so a mover-less page — the common one — skips
        // the last-script bookkeeping entirely: one flag test per script instead of
        // two dictionary operations, and the walk is the pre-bump walk.
        bool anyMover = false;
        foreach (var a in articulations)
            if (ArticulationSpacing.OutsideStaffPriority(a) is not null)
            {
                anyMover = true;
                break;
            }

        // Column-participating fingerings by note, each queue sorted by priority; a
        // fingering is FLUSHED into the chain when the walk reaches its slot — before
        // the first same-side script whose priority exceeds its own — or after the
        // loop when nothing outranks it.
        // BOTH SIDES since session 1265: until then only an ABOVE digit entered a column, and a
        // DOWN digit — a chord's lower half, and now the lone digit of a voice whose props
        // point down — printed on whatever script stood under its note. The column is one per
        // (voice, note, side): Script_column_engraver lives in the Voice.
        // LILYPOND-REF: lily/script-column.cc:131-187 order_grobs — each direction's scripts
        //   are sorted by script-priority and each becomes a support of the next, UP and DOWN
        //   alike.
        // MEASURED (LilyPond 2.26.0, Lab sessions/p1265/fg g2): the lower voice's
        //   `c''2-\staccato-2` has the dot at −3.4 and the 2's ink top at −4.042.
        ImmutableArray<FingeringLayout>.Builder? adjFingerings = null;
        Dictionary<(int, int, int, int, bool), List<int>>? pendingFingerings = null;
        if (!fingerings.IsDefaultOrEmpty)
        {
            for (int fi = 0; fi < fingerings.Length; fi++)
            {
                var fg = fingerings[fi];
                if (fg.ColumnPriority == int.MinValue)
                    continue;
                adjFingerings ??= fingerings.ToBuilder();
                pendingFingerings ??= new Dictionary<(int, int, int, int, bool), List<int>>();
                var nk = (Math.Max(fg.StaffIndex, 0), fg.VoiceIndex, fg.MeasureIndex, fg.ItemIndex, fg.IsAbove);
                if (!pendingFingerings.TryGetValue(nk, out var queue))
                    pendingFingerings[nk] = queue = new List<int>();
                queue.Add(fi);
            }
            if (pendingFingerings != null)
                foreach (var queue in pendingFingerings.Values)
                    SortByColumnPriority(queue, fingerings);
        }

        // Sit the note's queued fingerings below priority <paramref>upTo</paramref>
        // into the chain of (note, side): each takes max(its island answer, pointwise
        // distance over the placed profiles + its own padding 0.5), then becomes a
        // support itself. The reader-side horizon padding is the FINGERING's — it
        // declares none, so 0 (the Script's 0.1 is not borrowed).
        // ⚠️ upTo is STRICTLY-LESS: a fingering whose priority ties a script's exact
        // number flushes AFTER that script, where LilyPond's stable sort keeps
        // acknowledgment order — no spelling reaches the tie (Fingering is 100 +
        // position, scripts declare −100/−50/0/50/150/175/180).
        // LILYPOND-REF: lily/side-position-interface.cc:354-378 aligned_side — the
        //   distance call spends the placed-grob's horizon-padding and the padding is
        //   the moving grob's own.
        void FlushFingerings((int, int, int, bool) key, int kVoice, int upTo)
        {
            var (kStaff, kMeasure, kItem, kAbove) = key;
            if (pendingFingerings == null
                || !pendingFingerings.TryGetValue(
                    (Math.Max(kStaff, 0), kVoice, kMeasure, kItem, kAbove), out var queue))
                return;
            while (queue.Count > 0 && adjFingerings![queue[0]].ColumnPriority < upTo)
            {
                int fi = queue[0];
                queue.RemoveAt(0);
                var fg = adjFingerings[fi];
                var synth = FingeringScriptLayout(fonts, fg);
                if (supportScripts.TryGetValue(key, out var sup) && sup.Count > 0)
                {
                    // The digit's face toward the note against each placed script's face away
                    // from it — the pair the scripts' own chain below reads, on either side.
                    var mine = ScriptSkyline(synth, fg.YUp,
                        kAbove ? VerticalDirection.Down : VerticalDirection.Up);
                    double closest = double.NegativeInfinity;
                    foreach (var s in sup)
                    {
                        var theirs = ScriptSkyline(s, s.YUp,
                            kAbove ? VerticalDirection.Up : VerticalDirection.Down);
                        closest = Math.Max(closest,
                            kAbove ? mine.Distance(theirs, 0.0) : theirs.Distance(mine, 0.0));
                    }
                    double move = Math.Max(0.0, closest + FingeringPadding);
                    if (move > 0)
                    {
                        fg = fg with { YUp = fg.YUp + (kAbove ? move : -move) };
                        synth = synth with { YUp = fg.YUp };
                        adjFingerings[fi] = fg;
                    }
                }

                // A slur covering this note pushes the DIGIT off its bow. Fingering is
                // avoid-slur #'around, so LilyPond chains outside_slur_callback onto the
                // digit itself and the bow does not move — the exact mirror of the 'inside
                // rule, where the mark stays and the bow is scored around it
                // (ElementCoordinator.BuildSlurExtraObjects). Chained HERE, on top of the
                // side-position answer and BEFORE the digit becomes a support, which is the
                // same place and the same order the scripts' own block below uses: a script
                // stacked over a lifted digit rides up with it, as LP's chain makes it.
                // LILYPOND-REF: lily/slur-engraver.cc:74 acknowledge_extra_object — the
                //   ADD_ACKNOWLEDGER_FOR line that makes a Fingering one of them.
                // LILYPOND-REF: lily/slur.cc:364-387 auxiliary_acknowledge_extra_object —
                //   its 'around branch chains the callback onto the grob.
                // LILYPOND-REF: lily/slur.cc:262-359 outside_slur_callback — the callback,
                //   which takes the curve's extremum over the script's own x-extent and
                //   subtracts the near edge of the box widened by slur-padding.
                // MEASURED: ledger fingering.slur.{bound,interior}-note.staff-to-ink-bottom,
                //   whose two controls are the halves that say nothing else moved.
                // BOTH SIDES since session 1265 (a DOWN digit enters its column now), by the
                //   same callback: the shift is signed by the digit's side.
                // ⚠️ THE PER-STAFF SKYLINE PASS DOES NOT GET THIS EITHER:
                //   MultiStaffLayouter.StaffFingeringLayouts calls the ISLAND directly, so a
                //   lifted digit reserves the band it would have had without the bow — the
                //   same approximation that file already records for the script movers.
                // The bow is the digit's own VOICE's (FingeringLayout.VoiceIndex), as a
                //   script's is its voice's below.
                if (slursAtMeasure != null
                    && slursAtMeasure.TryGetValue((Math.Max(kStaff, 0), kVoice, kMeasure),
                        out var fgVoiceSlurs)
                    && CoveringSlurPiece(fgVoiceSlurs, kMeasure, kItem) is { } fgSlurPiece)
                {
                    double fgStaffOffset =
                        staffYAt?.Invoke(kMeasure, Math.Max(kStaff, 0)) ?? 0;
                    double slurShift = SlurAvoidanceShift(
                        fgSlurPiece, synth, fg.YUp, fgStaffOffset, around: true);
                    if (slurShift != 0.0)
                    {
                        fg = fg with { YUp = fg.YUp + slurShift };
                        synth = synth with { YUp = fg.YUp };
                        adjFingerings[fi] = fg;
                    }
                }

                if (!supportScripts.TryGetValue(key, out var placedList))
                    supportScripts[key] = placedList = RentScriptList();
                placedList.Add(synth);
                if (anyMover)
                    (lastOnKey ??= new())[key] = (null, null);
            }
        }

        foreach (int arti in order)
        {
            var articulation = articulations[arti];

            // An ordinary Script prints nothing on a NUMBERS-ONLY tab, and so takes no room
            // on one either. LILYPOND-REF: ly/engraver-init.ly:1284 Tab_staff_symbol_engraver
            // — that context's \override Script.stencil = ##f. Lily# narrows it to the
            // numbers-only style and keeps the TAB TECHNIQUE LETTERS: see TabStaffStencils
            // for the three-way partition and for why the criterion is TabNumbersOnly.
            // Dropped HERE rather than at either caller because both arrive through this
            // engraver: the drawn pass (LayoutEngine.ComputeFingeringsAndScripts) and the
            // staff skyline's reservation of the same boxes
            // (MultiStaffLayouter.StaffArticulationLayouts). THE SAME ENGRAVER, NOT A SECOND
            // SPELLING — the argument that method makes.
            if (staffByIndex != null
                && staffByIndex.TryGetValue(articulation.StaffIndex, out var artScriptStaff)
                && TabStaffStencils.BlanksScript(artScriptStaff, articulation))
                continue;

            // Find the measure layout
            if (!TryLayoutAt(articulation.MeasureIndex, out var measureLayout))
                continue;

            // Bounds guard (single-staff layouts only; multi-staff layouts
            // resolve through timing-aligned columns).
            if (measureLayout.Columns.IsDefaultOrEmpty
                && articulation.ItemIndex >= measureLayout.Items.Length)
                continue;

            // Resolve this articulation's OWN staff (multi-staff) and, within it, its OWN
            // VOICE: ItemIndex counts the items of the voice the script was written in, so
            // the staff's primary-voice list answers with whatever note shares the index —
            // in a two-voice staff, the upper voice's, at its pitch and (once the rhythms
            // differ) at its column. The \f on the same note has resolved through its voice
            // since the dynamics island; this is the same lookup, one house.
            // LILYPOND-REF: lily/script-engraver.cc:234-250 acknowledge_rhythmic_head — the
            //   heads it takes are its own Voice context's (ly/engraver-init.ly:414-416
            //   Script_engraver).
            // Measured: audit/lp-geometry script.{staccato,marcato}-below.staff-to-ink-top —
            //   LilyPond reads ONE number for both glyphs; the primary-voice anchor spread
            //   them by 0.9 and parked both inside the staff.
            var artVoices = staffByIndex != null
                && staffByIndex.TryGetValue(articulation.StaffIndex, out var voiceStaff)
                && !voiceStaff.Voices.IsDefaultOrEmpty
                    ? voiceStaff.Voices : score.Voices;
            var staffMeasures = LayoutUtilities.ResolveStaffMeasures(measuresByStaff, articulation.StaffIndex, score.Voice.Measures);
            var artMeasures = LayoutUtilities.ResolveVoiceMeasures(
                artVoices, articulation.VoiceIndex, staffMeasures);
            double staffOffset = staffYAt?.Invoke(articulation.MeasureIndex, articulation.StaffIndex) ?? 0;

            if (articulation.MeasureIndex >= artMeasures.Length)
                continue;

            // Get the music item to determine staff position
            // LILYPOND-REF: script-engraver.cc:235-250 acknowledge_rhythmic_head
            var measure = artMeasures[articulation.MeasureIndex];
            // A FERMATA ON THE END OF A PIECE'S LAST BAR — written on an empty chord after the
            // last note (`f'4 <>@fermata |`; Collector.TrailingMarks gives it this address: one
            // past the bar's last item). It has no note: it stands over the closing bar line,
            // centred on the bar's end, at the height a fermata takes off the bare staff.
            // LILYSHARP-OWN (owner's decision 2026-11-19, session 1315): LilyPond prints nothing
            //   for `<>\fermata` at the final moment (MEASURED 2.26.0, Lab sessions/p1314/lp/end.ly 5
            //   — no note column to carry the Script).
            //   departs from: lily/script-engraver.cc:235-250 acknowledge_rhythmic_head (a script needs a head).
            //   goes away when: never — the decision is to draw what the writer wrote.
            //   observed by: TrailingEmptyChordTests (the fermata over the closing bar line).
            // The side machinery it shares is AlignedSideUp's, with no support but the staff.
            if (articulation.ItemIndex == measure.Items.Length && measure.Items.Length > 0
                && IsFermata(articulation.Type))
            {
                bool endAbove = !articulation.DirectionForced || articulation.IsAbove;
                var endArt = endAbove == articulation.IsAbove ? articulation : articulation with { IsAbove = endAbove };
                int endLines = staffByIndex != null && staffByIndex.TryGetValue(articulation.StaffIndex, out var endStaff)
                    ? endStaff.Lines : EngravingDefaults.DefaultStaffLines;
                var barLength = Semantics.Fraction.Zero;
                foreach (var endItem in measure.Items)
                    barLength += endItem.Duration;
                // Centred on the bar line AS DRAWN: from the bar's end column to the measure's
                // right edge, which is the bar line's ink — a thin line, or the whole `:|.` with
                // its dots (on the end column's x alone it stood over the dots, 0.92 left of the
                // group's centre; Lab sessions/p1316/probe f2).
                double endX = measureLayout.X + (measureLayout.Columns.IsDefaultOrEmpty
                    ? measureLayout.Width
                    : (measureLayout.GetXForTiming(barLength) + measureLayout.Width) / 2.0);
                string endGlyph = endArt.GetGlyph();
                layouts.Add(new ArticulationLayout(
                    endArt.MeasureIndex, endArt.ItemIndex, endX + OriginFromCentre(endGlyph, 0.0),
                    AlignedSideUp(endArt, endAbove, supportReach: 0.0, staffSpace: 1.0, endLines,
                        onNoteHead: false, fonts, drawnLines: true),
                    endGlyph, endAbove, endArt.SourcePosition, 0, GetSeedBBoxFor(endArt, fonts),
                    SourceIndex: arti, StaffIndex: endArt.StaffIndex,
                    SkylineHorizontalPadding: ArticulationSpacing.SkylineHorizontalPadding(endArt.Type),
                    OutsideStaffPriority: ArticulationSpacing.OutsideStaffPriority(endArt)));
                continue;
            }
            if (articulation.ItemIndex >= measure.Items.Length)
                continue;
            var item = measure.Items[articulation.ItemIndex];

            // A SCRIPT ON A GRACE NOTE (session 916, HANDOFF §2 U8 ⒟): its X is the grace
            // column's, read off the run as a grace tie's or slur's bound is
            // (ElementCoordinator.GraceColumnHeadLeftX); it is set at the grace's Script
            // font-size and clears the grace head and stem (below). A caller that was not handed
            // the grace groups (the per-staff skyline pass) places no grace script rather than
            // place one on the main grid.
            double? graceHeadLeft = null;
            if (item.GraceTime)
            {
                if (graceNotes.IsDefaultOrEmpty || articulation.VoiceIndex >= artVoices.Length)
                    continue;
                graceHeadLeft = ElementCoordinator.GraceColumnHeadLeftX(
                    artVoices[articulation.VoiceIndex], graceNotes, articulation.StaffIndex,
                    articulation.VoiceIndex, articulation.MeasureIndex, articulation.ItemIndex,
                    measureLayout, SpacingRules.VoiceCollisionShiftsOf(artVoices));
                if (graceHeadLeft is null)
                    continue;
            }

            // Fall / doit — LilyPond's BendAfter spanner, printed by bend::print: the curve
            // leaves the note head's ink right (or its dots', when the dots sit on the head's
            // own row) by BendAfterGeometry.Padding, ends Padding short of the next column's
            // ink but at least MinimumLength on, and drops or rises DeltaY. Positioned
            // independently of the Script side machinery, at the note's own height; on a tab
            // staff off the fret digit's string row. The Ink stored is the stencil's own box
            // (0 … dx, 0 … ±Δ about the anchor, Y-up), which is what the paging skyline reads.
            // LILYPOND-REF: scm/output-lib.scm:1343-1397 bend::print — left-x, right-x against each bound's generic-bound-extent, delta-y
            // LILYPOND-REF: scm/scheme-engravers.scm:2147-2159 Bend_engraver — the LEFT bound is
            //   the note head (the spanner's Y parent), the RIGHT the next musical column, or
            //   the command column when a bar line stands there (currentBarLine).
            if (articulation.Type is ArticulationType.Fall or ArticulationType.Doit)
            {
                // On a GRACE note (session 947) the left bound is the grace column's own head at
                // the grace's size, read off the run; the curve itself keeps its size
                // (general-grace-settings names no BendAfter).
                double bendItemX = graceHeadLeft ?? measureLayout.X + LayoutUtilities.GetItemXOffset(
                    artMeasures, articulation.MeasureIndex, articulation.ItemIndex, measureLayout);
                var graceBendColumn = graceHeadLeft is null ? null
                    : ElementCoordinator.GraceColumnAt(artVoices[articulation.VoiceIndex], graceNotes,
                        articulation.StaffIndex, articulation.VoiceIndex, articulation.MeasureIndex,
                        articulation.ItemIndex, measureLayout, SpacingRules.VoiceCollisionShiftsOf(artVoices));
                Staff? bendTab = null;
                if (staffByIndex != null
                    && staffByIndex.TryGetValue(articulation.StaffIndex, out var bts)
                    && bts.IsTab && bts.Tuning.HasValue)
                    bendTab = bts;
                double leftInk, bendYUp;
                if (bendTab is { Tuning: { } btt })
                {
                    // The TabNoteHead's ink: the digit centred TabHeadCenterOffset right of the
                    // column, its advance wide — the width the tab reservation reads
                    // (SkylineBuilder.AddTabStaffToSkylines).
                    int[] tuning = Tunings.GetTuning(btt);
                    var (strNum, fret) = TabFretOf(bendTab, tuning, item);
                    leftInk = bendItemX + EngravingDefaults.TabHeadCenterOffset
                        + TabFretHalfWidth(fonts, tuning.Length, fret);
                    // Y-up: the string row sits (strNum−1)·space below the (notation)
                    // staff middle. No staff offset — resolved at draw time.
                    bendYUp = StaffMiddle
                        - (strNum - 1) * EngravingDefaults.TabStringSpace(tuning.Length);
                }
                else if (graceBendColumn is { Column: var gc })
                {
                    // The grace head's ink right, or its dot's when the dot sits on the head's own
                    // row — the same reading as below, out of the grace's dot column
                    // (DotColumn.ReservedForGrace) at the grace font (Lab sessions/p947/bend.ly GFD).
                    // A grace CHORD's gesture leaves its top head (the main-note rule below).
                    int top = 0;
                    for (int k = 1; k < gc.Heads.Length; k++)
                        if (gc.Heads[k].StaffPosition > gc.Heads[top].StaffPosition)
                            top = k;
                    var graceOffsets = GraceColumnHeads.HeadOffsets(gc);
                    leftInk = bendItemX + (graceOffsets.IsDefaultOrEmpty ? 0.0 : graceOffsets[top])
                        + gc.HeadBox.Right;
                    if (gc.Dots > 0 && !gc.IsRest && gc.Heads.Length > 0)
                    {
                        var (dotOffset, rows) = DotColumn.ReservedForGrace(gc,
                            ElementCoordinator.GraceColumnIsBeamed(graceNotes, articulation.StaffIndex,
                                articulation.VoiceIndex, articulation.MeasureIndex, articulation.ItemIndex));
                        if (Array.IndexOf(rows, gc.Heads[top].StaffPosition) >= 0)
                            leftInk = Math.Max(leftInk, bendItemX + dotOffset
                                + (2 * gc.Dots - 1) * gc.Font.Box(MusicGlyph.AugmentationDot).Width);
                    }
                    bendYUp = gc.Heads.Length > 0 ? gc.Heads[top].StaffPosition * 0.5 : 0.0;
                }
                else
                {
                    int noteValue = GlyphMetrics.NoteValueOf(item);
                    double headRight = GlyphMetrics.GetNoteheadBBox(noteValue).Right;
                    // A CHORD's gesture is ONE curve off its TOP head — the way a section's
                    // fall-off or a keyboard chord's fall is written — leaving that head's ink
                    // right (a reversed second may have pushed it) and hanging at its row. A
                    // member's `<g c@fall>` reads the same: the chord has one gesture. Until
                    // session 955 the curve left the chord's MIDDLE (the mean of its outer
                    // positions), a height no head stands at.
                    // LILYSHARP-OWN: LilyPond draws NO fall or doit on a chord at all — its
                    //   Bend_engraver stops the spanner when it acknowledges the chord's second
                    //   head (Lab sessions/p947/bendch.ly CHA–CHE). Owner's decision (2026-10-22,
                    //   session 955): the gesture is musical, so Lily# draws it, from the top head.
                    //   departs from: scm/scheme-engravers.scm:2147-2159 Bend_engraver (stop-fall on the next note-head).
                    //   goes away when: never — the decision is to draw what LilyPond cannot.
                    //   observed by: BendAfterTests (a chord's fall leaves its top head; its own value).
                    int topPosition = GetStaffPosition(item);
                    double topOffset = 0.0;
                    if (item is ChordItem chord && chord.Notes.Length > 0)
                    {
                        int top = 0;
                        for (int k = 1; k < chord.Notes.Length; k++)
                            if (chord.Notes[k].StaffPosition > chord.Notes[top].StaffPosition)
                                top = k;
                        topPosition = chord.Notes[top].StaffPosition;
                        topOffset = ChordHeadPositioning.CalculateOffsets(
                            chord.Notes, chord.StemUp, noteValue)[top];
                    }
                    leftInk = bendItemX + topOffset + headRight;
                    // The dots join the left bound only when they sit at the spanner's own Y,
                    // the head's — a note in a space; a line note's dot lifts a row and is not
                    // read. The dot column stands where DotColumn.Reserved puts it, the
                    // reservation's house (the renderer's DotColumn.OffsetX is the same rule).
                    // LILYPOND-REF: scm/output-lib.scm:1365-1376 bend::print — left-x takes the
                    //   dot's grob-robust-relative-extent end when (close dots-y spanner-y)
                    int dots = item switch { NoteItem n => n.Dots, ChordItem c => c.Dots, _ => 0 };
                    if (dots > 0)
                    {
                        var (dotOffset, rows) = DotColumn.Reserved(item, noteValue, headRight);
                        if (Array.IndexOf(rows, topPosition) >= 0)
                            leftInk = Math.Max(leftInk, bendItemX + dotOffset
                                + (2 * dots - 1) * MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot).Width);
                    }
                    // Y-up: the gesture hangs at the (top) head's own staff position (pos/2).
                    bendYUp = topPosition * 0.5;
                }
                double leftX = leftInk + BendAfterGeometry.Padding;
                // The RIGHT bound's ink left: the next column's — LilyPond unites the note
                // columns of every staff at that paper column, so a notation staff's head
                // stands AT the column and only a tab-only score's next digit stands
                // TabHeadCenterOffset − w/2 right of it — or, past the measure's last item,
                // the end bar line's ink left as SharedRenderer.Barlines draws it (a thin
                // bar; a heavier end bar stands its extra width further left, unread here).
                double nextInkLeft;
                // The next column a GRACE one (session 947): its head left, read off the run;
                // its accidentals are not read, as LilyPond's bound does not read the main
                // note's (Lab sessions/p947/bend.ly GFE).
                if (articulation.ItemIndex + 1 < measure.Items.Length
                    && measure.Items[articulation.ItemIndex + 1].GraceTime
                    && articulation.VoiceIndex < artVoices.Length
                    && ElementCoordinator.GraceColumnHeadLeftX(artVoices[articulation.VoiceIndex], graceNotes,
                        articulation.StaffIndex, articulation.VoiceIndex, articulation.MeasureIndex,
                        articulation.ItemIndex + 1, measureLayout, SpacingRules.VoiceCollisionShiftsOf(artVoices))
                    is { } nextGraceLeft)
                {
                    nextInkLeft = nextGraceLeft;
                }
                else if (articulation.ItemIndex + 1 < measure.Items.Length)
                {
                    nextInkLeft = measureLayout.X + LayoutUtilities.GetItemXOffset(
                        artMeasures, articulation.MeasureIndex, articulation.ItemIndex + 1, measureLayout);
                    // The next note's scoop or plop is ink of its column, standing left of the
                    // head: the curve ends short of it, not of the head behind it (it ran
                    // through the scoop until grammar evaluation 4, 2026-11-13).
                    // LILYSHARP-OWN: the scoop and plop are (BendApproachLeftReach).
                    if (measure.Items[articulation.ItemIndex + 1].ApproachGesture != 0)
                        nextInkLeft -= BendApproachLeftReach;
                    if (bendTab is { Tuning: { } ntt } && !AnyNotationStaff(staffByIndex))
                    {
                        int[] nextTuning = Tunings.GetTuning(ntt);
                        var (_, nextFret) = TabFretOf(bendTab, nextTuning,
                            measure.Items[articulation.ItemIndex + 1]);
                        nextInkLeft += EngravingDefaults.TabHeadCenterOffset
                            - TabFretHalfWidth(fonts, nextTuning.Length, nextFret);
                    }
                }
                else
                {
                    nextInkLeft = measureLayout.X + measureLayout.Width
                        - EngravingDefaults.ThinBarlineThickness;
                }
                double rightX = Math.Max(nextInkLeft - BendAfterGeometry.Padding,
                    leftX + BendAfterGeometry.MinimumLength);
                bool doit = articulation.Type == ArticulationType.Doit;
                double delta = doit ? BendAfterGeometry.DeltaY : -BendAfterGeometry.DeltaY;
                layouts.Add(new ArticulationLayout(
                    articulation.MeasureIndex, articulation.ItemIndex, leftX, bendYUp,
                    doit ? "bendDoit" : "bendFall", true, articulation.SourcePosition,
                    FontSizeStep: 0.0,
                    new GlyphMetrics.BBox(0, Math.Min(0, delta), rightX - leftX, Math.Max(0, delta)),
                    SourceIndex: arti, StaffIndex: articulation.StaffIndex));
                continue;
            }

            // Guitar bend-up, scoop and plop: Lily#'s own devices (the constants above say
            // what LilyPond has instead), positioned independently of the Script side
            // machinery — off the note's right at the note's own height (a bend-up; on a tab
            // staff off the fret digit's string row), or arriving from its left.
            if (articulation.Type is ArticulationType.Bend or ArticulationType.Scoop or ArticulationType.Plop)
            {
                // On a GRACE note (session 957) the gesture hangs off the grace column's own
                // head at the grace's size, read off the run as the fall's is; the gesture itself
                // keeps its size, as the BendAfter does (GraceBodySupport.IsCarriedGesture).
                double itemX = graceHeadLeft ?? measureLayout.X + LayoutUtilities.GetItemXOffset(
                    artMeasures, articulation.MeasureIndex, articulation.ItemIndex, measureLayout);
                var graceGestureColumn = graceHeadLeft is null ? null
                    : ElementCoordinator.GraceColumnAt(artVoices[articulation.VoiceIndex], graceNotes,
                        articulation.StaffIndex, articulation.VoiceIndex, articulation.MeasureIndex,
                        articulation.ItemIndex, measureLayout, SpacingRules.VoiceCollisionShiftsOf(artVoices));
                double fx, fyUp;
                Staff? tabBendStaff = null;
                if (staffByIndex != null
                    && staffByIndex.TryGetValue(articulation.StaffIndex, out var ts)
                    && ts.IsTab && ts.Tuning.HasValue)
                    tabBendStaff = ts;
                // The fret digit sits a TabHeadCenterOffset right of the note column
                // (see EngravingDefaults) — the gesture hangs off the digit, not the column.
                // A GRACE digit sits a TabGraceHeadCenterOffset right of its own
                // (SharedRenderer.TabGraceDigits).
                double noteX = tabBendStaff == null ? itemX
                    : itemX + (graceHeadLeft is null
                        ? EngravingDefaults.TabHeadCenterOffset : EngravingDefaults.TabGraceHeadCenterOffset);
                if (tabBendStaff is { Tuning: { } tt })
                {
                    int strings = Tunings.GetStringCount(tt);
                    double space = EngravingDefaults.TabStringSpace(strings);
                    int midi;
                    int? sn;
                    if (graceGestureColumn is { Column: { Heads.Length: > 0 } tgc })
                    {
                        // The grace's first head — the digit the renderer draws first; the main
                        // path below reads a chord's first note the same way.
                        midi = tgc.Heads[0].Midi;
                        sn = tgc.Heads[0].StringNumber;
                    }
                    else
                    {
                        midi = item switch { NoteItem n => n.Midi,
                            ChordItem c when c.Notes.Length > 0 => c.Notes[0].Midi, _ => 0 };
                        sn = item is NoteItem ni ? ni.StringNumber : null;
                    }
                    var (strNum, _) = Tunings.CalculateFret(
                        midi + Tunings.SoundingShift(tabBendStaff.TabSourceClef, tabBendStaff.Transposition),
                        Tunings.GetTuning(tt), sn ?? 0);
                    fx = noteX + BendTabXOffset;
                    // Y-up: the string row sits (strNum−1)·space below the (notation)
                    // staff middle. No staff offset — resolved at draw time.
                    fyUp = StaffMiddle - (strNum - 1) * space;
                }
                else if (graceGestureColumn is { Column: var gc })
                {
                    // The grace head's own box at the grace font; a grace chord's top head's
                    // row (the fall's rule, session 955).
                    fx = noteX + gc.HeadBox.Width + BendHeadPadding;
                    int top = 0;
                    for (int k = 1; k < gc.Heads.Length; k++)
                        if (gc.Heads[k].StaffPosition > gc.Heads[top].StaffPosition)
                            top = k;
                    fyUp = gc.Heads.Length > 0 ? gc.Heads[top].StaffPosition * 0.5 : 0.0;
                }
                else
                {
                    fx = noteX + 2.0 * NoteheadHalfWidth(item) + BendHeadPadding;
                    // Y-up: the gesture hangs at the note's own staff position (pos/2).
                    fyUp = GetStaffPosition(item) * 0.5;
                }
                bool approach = articulation.Type
                    is ArticulationType.Scoop or ArticulationType.Plop;
                if (approach)
                    fx = noteX - BendApproachXOffset; // the curve arrives FROM THE LEFT
                if (articulation.BendRelease == BendRelease.ToTheNote)
                {
                    // '@release' on the note after a bent one (owner-approved 2026-11-13,
                    // grammar evaluation 3): the arrow down TO this note, from the top of that
                    // bend's arrow when it stands before this note in the same system (its
                    // layout is the one made just before), else from a bend's reach and rise
                    // to this note's left. LILYSHARP-OWN, as the bend-up is.
                    fx = noteX - BendApproachXOffset;
                    double fromDx = -GuitarBendReach, fromDy = GuitarBendRise;
                    for (int k = layouts.Count - 1; k >= 0 && k >= layouts.Count - 4; k--)
                    {
                        var prior = layouts[k];
                        if (prior.StaffIndex != articulation.StaffIndex || !prior.Glyph.StartsWith("bendUp:", StringComparison.Ordinal))
                            continue;
                        double topX = prior.X + GuitarBendReach, topY = prior.YUp + GuitarBendRise;
                        // (At least a head's width of run, so the curve is a curve where the
                        // bar line or a tight bar left the two notes close.)
                        if (fx - topX < GuitarBendReleaseMaxSpan && topY > fyUp)
                            (fromDx, fromDy) = (Math.Min(topX - fx, -2 * GuitarBendHeadHalfWidth), topY - fyUp);
                        break;
                    }
                    layouts.Add(new ArticulationLayout(
                        articulation.MeasureIndex, articulation.ItemIndex, fx, fyUp,
                        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"bendRelease:{fromDx:R}:{fromDy:R}"),
                        true, articulation.SourcePosition, FontSizeStep: 0.0,
                        Ink: new GlyphMetrics.BBox(fromDx, -0.08, GuitarBendHeadHalfWidth + 0.08, Math.Max(fromDy, 0) + 0.08),
                        SourceIndex: arti, StaffIndex: articulation.StaffIndex));
                    continue;
                }
                string bendGlyph = articulation.Type switch
                {
                    ArticulationType.Scoop => "bendScoop",
                    ArticulationType.Plop => "bendPlop",
                    // Guitar bend-up: the renderer parses the amount off the
                    // sentinel and draws arrow + label; ":release" after it is the bend let
                    // back within the note (a second arrow, down).
                    _ => articulation.BendRelease == BendRelease.WithinTheNote
                        ? $"bendUp:{articulation.BendSemitones}:release"
                        : $"bendUp:{articulation.BendSemitones}",
                };
                // The bend-up's arrow and amount are ink the marks above must clear (owner's
                // report 2026-10-30: a section name was drawn over the "full" of the solo's last
                // note): its box seeds the staff's profile as any script's does.
                layouts.Add(new ArticulationLayout(
                    articulation.MeasureIndex, articulation.ItemIndex, fx, fyUp,
                    bendGlyph, true, articulation.SourcePosition, FontSizeStep: 0.0,
                    Ink: approach ? default : GuitarBendInkBox(fonts, articulation.BendSemitones, articulation.BendRelease),
                    SourceIndex: arti, StaffIndex: articulation.StaffIndex));
                continue;
            }

            // Breathing signs are not Scripts: place them at the TOP of the staff,
            // just to the right of the note (in the gap before the next note),
            // independent of the note's pitch and stem — so they skip the whole
            // Script side-positioning machinery below.
            // LILYPOND-REF: lily/breathing-sign.cc — BreathingSign Y at staff top;
            // the engraver emits the sign after the note it follows.
            if (articulation.Type is ArticulationType.Breath or ArticulationType.Caesura)
            {
                // A sign between two notes of a bar is a COLUMN of its own (the collector put a
                // BreathingSignItem right after the note): its glyph stands at that column's
                // origin — the ink left — where the springs priced it, read the way the
                // renderer reads a mid-measure clef's (the musical column hung back by the
                // solved hang, then the offset within the column).
                // LILYPOND-REF: scm/define-grobs.scm:697-731 BreathingSign (break-align-symbol breathing-sign,
                //   non-musical); lily/staff-spacing.cc:166-215 Staff_spacing::get_spacing, the column → next note spring.
                // A sign on the bar's LAST note keeps the old offset below (no column here).
                double bx;
                int signIndex = articulation.ItemIndex + 1;
                // A sign on an INNER grace column (session 936) stands in the run, between that
                // column and the next (SpacingRules.InnerBreathSprings).
                if (graceHeadLeft != null
                    && ElementCoordinator.GraceInnerBreathX(
                        artVoices[articulation.VoiceIndex], graceNotes, articulation.StaffIndex,
                        articulation.VoiceIndex, articulation.MeasureIndex, articulation.ItemIndex,
                        measureLayout, SpacingRules.VoiceCollisionShiftsOf(artVoices)) is { } innerX)
                    bx = innerX;
                else if (signIndex < measure.Items.Length && measure.Items[signIndex] is BreathingSignItem sign)
                {
                    double columnX = LayoutUtilities.GetItemXOffset(
                        artMeasures, articulation.MeasureIndex, signIndex, measureLayout);
                    if (!measureLayout.Columns.IsDefaultOrEmpty)
                    {
                        var columnItems = Rendering.SharedRenderer.ChangeColumnItems(measure, signIndex);
                        var signTiming = LayoutUtilities.ItemOnset(measure, signIndex);
                        columnX += SpacingRules.MidMeasureChangeOffsetWithin(fonts, columnItems, sign)
                            - (measureLayout.ChangeColumnHangs != null
                               && measureLayout.ChangeColumnHangs.TryGetValue(signTiming, out var signHang)
                                ? signHang
                                : SpacingRules.MidMeasureChangeRightGap(fonts, columnItems));
                    }
                    bx = measureLayout.X + columnX;
                }
                else
                    bx = measureLayout.X
                    + LayoutUtilities.GetItemXOffset(artMeasures,
                        articulation.MeasureIndex, articulation.ItemIndex, measureLayout)
                    + 2.0 * NoteheadHalfWidth(item)  // twice the half-extent → the head's right edge
                    + BreathGap;
                // Y-up: BreathStaffY is a device staff-top offset; reflect to Y-up
                // about the staff middle. No staff offset — resolved at draw time.
                double byUp = StaffMiddle - BreathStaffY;
                layouts.Add(new ArticulationLayout(
                    articulation.MeasureIndex,
                    articulation.ItemIndex,
                    bx,
                    byUp,
                    articulation.GetGlyph(),
                    true,
                    articulation.SourcePosition,
                    FontSizeStep: 0.0,
                    GetSeedBBox(articulation.Type), SourceIndex: arti, StaffIndex: articulation.StaffIndex));
                continue;
            }

            // Get staff position of the note
            int staffPosition = GetStaffPosition(item);
            bool stemUp = GetStemUp(item, staffPosition);
            // A grace column's stem is UP whatever its pitch, DOWN in a lower voice — the
            // renderer's direction, not the model's ungraced default.
            if (item.GraceTime)
                stemUp = !item.GraceStemDown;

            // In LilyPond the actual Stem grob — carrying the voice's forced
            // direction (\voiceOne up, \voiceTwo down) — is added as a side-position
            // SUPPORT of the script, so the fermata clears the real stem.
            // LILYPOND-REF: lily/script-engraver.cc:181-191 acknowledge_stem —
            //   Side_position_interface::add_support (script, stem).
            // Here the note's pitch-natural StemUp is the WRONG direction for a
            // multi-voice staff (a high voice-1 note is drawn stem-UP), so the up-stem
            // would pierce the glyph. The direction that governs is the one of the script's
            // OWN voice — \voiceOne up, \voiceTwo down — the same voice its anchor note came
            // from just above. (Beamed members refine this from the beam just below.)
            // Only inside the voice { } span, though — outside it voice 1 is the
            // only voice and keeps its pitch-natural direction.
            // LILYPOND-REF: scm/music-functions.scm:1042-1057 voicify-sublist / make-voice-props-set
            // ⚠️ THE SAME SETTING DECIDES THE SCRIPT'S SIDE. make-voice-props-set sets
            // `direction` on every grob of direction-polyphonic-grobs, Script among them
            // (scm/music-functions.scm:617-634, :666-674), so inside a voice span EVERY script
            // follows its voice — voice 1 above, voice 2 below — whatever its own default
            // (the fermata's and the stopped '+''s UP, a staccato's opposite-the-stem). Only
            // an explicit .up/.down beats it. Until 2026-09-26 Lily# applied only the stem
            // half: voice 1's staccato sat between the voices, voice 2's fermata and a drum
            // kit's closed hi-hat '+' stood over voice 1 (found writing a big-band probe;
            // measured against LilyPond 2.26, Lab sessions/p641/issues/i9-*).
            bool? voiceScriptUp = null;
            if (staffByIndex != null
                && staffByIndex.TryGetValue(articulation.StaffIndex, out var ownStaff)
                && VoiceDefaults.GetDefaultStemUpAt(
                    ownStaff.Voices, articulation.VoiceIndex, articulation.MeasureIndex,
                    articulation.ItemIndex) is { } voiceStemUp)
            {
                stemUp = voiceStemUp;
                voiceScriptUp = voiceStemUp;
            }

            // A beamed member's stem ends on the BEAM, not at the unbeamed
            // formula's tip, and the beam also resolves its direction.
            BeamLayout? memberBeam = null;
            double memberStemX = 0.0;
            if (beamedTips.TryGetValue(
                (articulation.StaffIndex, articulation.VoiceIndex,
                 articulation.MeasureIndex, articulation.ItemIndex),
                out var beamTip))
            {
                memberBeam = beamTip.Beam;
                memberStemX = beamTip.StemX;
                stemUp = beamTip.StemUp;
            }

            // On a TAB staff the fret number is centred on the note column (the
            // stem's x), with no notehead. So put the script at that column x — not
            // a notehead-edge offset, which makes a staccato dot look like an
            // augmentation dot beside the number — and just outside the staff on the
            // side away from the stem.
            if (staffByIndex != null
                && staffByIndex.TryGetValue(articulation.StaffIndex, out var tabStaff)
                && tabStaff.IsTab && tabStaff.Tuning.HasValue)
            {
                int strings = Tunings.GetStringCount(tabStaff.Tuning.Value);
                double space = EngravingDefaults.TabStringSpace(strings);
                // Centre on the fret digit, which sits a TabHeadCenterOffset right
                // of the note column (see EngravingDefaults).
                // A GRACE digit (session 958) sits a TabGraceHeadCenterOffset right of its own
                // column, read off the run as the notation staff's grace script is
                // (SharedRenderer.TabGraceDigits draws it there), and is drawn at
                // TabConstants.GraceFretScale with no stem — so the digit is read at the grace
                // scale, and the stem support below is skipped. Until session 958 a script on a
                // tab grace stood over the MAIN note's digit (the grace item's offset is its main's).
                bool tabGrace = graceHeadLeft is { } tabGraceX;
                double colX = tabGrace
                    ? graceHeadLeft!.Value + EngravingDefaults.TabGraceHeadCenterOffset
                    : measureLayout.X
                      + LayoutUtilities.GetItemXOffset(artMeasures,
                          articulation.MeasureIndex, articulation.ItemIndex, measureLayout)
                      + EngravingDefaults.TabHeadCenterOffset;
                double digitScale = tabGrace ? TabConstants.GraceFretScale : 1.0;
                // …and the script itself is set at general-grace-settings' Script size, as on
                // the notation staff (the block below the tab's); a tab technique letter keeps
                // its size (the renderer draws it at TabTechniqueEm whatever the step).
                double tabStep = tabGrace && TabTechniqueLetterOf(articulation) is null
                    ? GrobFontSize.StepOf(item, SizedGrob.Script) : 0.0;
                var geom = new TabStaffGeometry(fonts,
                    tabStaff.Tuning.Value, staffOffset, tabStaff.TabSourceClef, tabStaff.Transposition);
                beamGroups ??= BuildBeamGroupMap(beamLayouts, wantedBeamKeys);
                bool isTabBeamed = beamGroups.TryGetValue(
                    (articulation.StaffIndex, articulation.VoiceIndex,
                     articulation.MeasureIndex, articulation.ItemIndex),
                    out var tabBeam);
                bool tabBeamUp = tabBeam is not null
                    && geom.GroupStemUp(tabBeam.Group.MemberItems());
                // A tab stem's direction is string-based (the tab head), not the notated
                // pitch — so a bass note on the bottom strings has an UP stem, and a
                // stem-coupled mark sits on the opposite (DOWN) side. A BEAMED note takes
                // its whole beam's direction, not its own string: an inner note on a high
                // string still points up with the group, so its staccato dot sits below.
                // A GRACE's stem is UP whatever its string (score-grace-settings; DOWN in a lower
                // voice — the notation branch's rule), so its accent goes BELOW. MEASURED
                // (2.26.0, Lab sessions/p959/probe/tabgrace.ly, \tabFullNotation): the grace
                // accent's origin 0.646985 under the bottom string, the main note's 1.289309
                // over the top one.
                bool tabStemUp = isTabBeamed ? tabBeamUp
                    : tabGrace ? !item.GraceStemDown
                    : geom.TabStemUp(item);
                // Fermata, ornaments and bow marks keep direction = UP on a tab
                // staff too — LilyPond's TabVoice keeps the Script_engraver and
                // the script side-positions above the staff symbol; only
                // stem-coupled articulations (staccato, accent, …) sit opposite
                // the stem. Blindly following the stem parked the final chord's
                // fermata INSIDE the staff under the bottom digit.
                // LILYPOND-REF: ly/engraver-init.ly:1170-1188 TabVoice;
                // LILYPOND-REF: scm/define-grobs.scm:1365 fermata direction = UP.
                bool tabForceAbove = IsForcedAbove(articulation);
                // …and inside a voice span the voice decides (voiceScriptUp's remark above).
                bool tabAbove = articulation.DirectionForced
                    ? articulation.IsAbove : voiceScriptUp ?? (tabForceAbove || !tabStemUp);
                // LilyPond places a Script on a TabStaff with the same aligned_side as on any
                // staff — the TabStaff only changes the staff it reads: its staff-space is the
                // string gap (StaffSymbol.staff-space 1.5), so `padding` and `staff-padding`
                // are multiplied by it, the staff's extent is its outer strings, and a
                // quantized script rounds to the tab's own half-spaces.
                // LILYPOND-REF: lily/side-position-interface.cc:188-456 Side_position_interface::aligned_side
                // LILYPOND-REF: lily/staff-symbol-referencer.cc:47-53 Staff_symbol_referencer::staff_space — the TabStaff's StaffSymbol.staff-space 1.5 (ly/engraver-init.ly TabStaff)
                // MEASURED (2.26.0, Lab sessions/p694/ts3, the lysc-ly twins through
                // sessions/p694/scriptdump.ily): LilyPond's Script origins on a bass tab, a turn /
                // fermata / staccato / accent over each string, beamed and not, all agree now;
                // the invented placement this replaces (the glyph centre a flat 1.0 from the
                // digit, the stem tip or the staff edge) stood up to 1.0 off them.
                // Y-up about the TAB staff's middle line, in staff spaces of the page.
                double ss = space;
                double tabMiddle = staffOffset + (strings - 1) * ss / 2;
                int dir = tabAbove ? 1 : -1;
                // The SUPPORT (Script_engraver): every head of the column — a fret digit, the
                // one on the script's side reaching furthest — and the stem, unless it points
                // away from the script.
                // LILYPOND-REF: lily/script-engraver.cc:234-250 Script_engraver::acknowledge_rhythmic_head
                // LILYPOND-REF: lily/script-engraver.cc:180-192 Script_engraver::acknowledge_stem
                // LILYPOND-REF: lily/side-position-interface.cc:273-281 aligned_side — `if (dir == -get_grob_direction (e)) continue;`
                // The digit's box is the DRAWN digit's, Lily#'s larger one (TabConstants.FretFontSize):
                // user decision 2026-09-30 — a script clears the digit it would otherwise touch.
                double fretHalf = TabConstants.FretDigitHeight(fonts, geom.StringCount) / 2.0 * digitScale;
                int edgeString = geom.StemHeadString(item, stemUp: tabAbove);
                // The script's outline meets the digit over the digit's own width (LP's TabNoteHead
                // X extent is its text's), and the stem and the staff across the whole width
                // (add-stem-support; include_staff) — see SupportReach for the notation staff's.
                double nearAll = NearReachOver(articulation, tabAbove, fonts, scriptStep: tabStep);
                var (_, edgeFret) = geom.StemRootDigit(item, stemUp: !tabAbove);
                double digitHalf = TabConstants.FretGlyphWidth(fonts, geom.StringCount,
                    edgeFret.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    TabConstants.FretEm(fonts, geom.StringCount) * digitScale) / 2.0;
                double support = dir * (tabMiddle - geom.StringY(edgeString)) + fretHalf
                                 + NearReachOver(articulation, tabAbove, fonts, -digitHalf, digitHalf, tabStep);
                // ⚠️ Only on a FULL tab. A numbers-only tab's stems have no length — LilyPond's
                // TabStaff makes them "as short as possible to minimize their influence" — so
                // the stem ends at its digit, which the support above already holds. Until
                // 2026-11-22 the full stem was reached for there too: inside a voice span, where
                // the voice turns the stem toward the script, a @pluck letter on the tab stood a
                // whole stem off its digit, up under the notation staff (evaluation 5, guitar
                // r-01, r-08).
                // LILYPOND-REF: ly/engraver-init.ly:1248-1258 TabStaff — Stem.no-stem-extend,
                //   Stem.details lengths 0, Stem.stencil ##f (reverted by \tabFullNotation)
                if (tabStemUp == tabAbove && !tabGrace && !tabStaff.TabNumbersOnly)
                {
                    // A beamed stem ends at its beam's outer edge; an unbeamed one at its tip.
                    double? tip = tabBeam is not null
                        ? TabBeamOuterEdgeY(tabBeam, geom, colX)
                        : geom.UnbeamedStemTipY(item, stemUp: tabStemUp, edgeString);
                    if (tip is { } stemEnd)
                        support = Math.Max(support, dir * (tabMiddle - stemEnd) + nearAll);
                }
                // From here on the notation staff's aligned_side, read in the tab's own staff space
                // (the string gap), line count (the strings) — AlignedSideUp. The script's X
                // parent is the stem's first head, a TabNoteHead (a note head).
                double scriptUp = AlignedSideUp(articulation, tabAbove, support, ss, strings,
                    onNoteHead: item is NoteItem or ChordItem, fonts, scriptStep: tabStep);
                double tabY = tabMiddle - scriptUp;
                // The glyph must match the side chosen HERE (the item's own
                // IsAbove was resolved with notation-staff logic).
                string tabGlyph = articulation.Type is ArticulationType.Fermata
                        or ArticulationType.FermataShort or ArticulationType.FermataLong
                    ? MusicFont.Current.Codepoint(ArticulationItem.GlyphOf(articulation.Type, tabAbove)!.Value).ToString()
                    : articulation.GetGlyph();
                // tabY is device with the staff offset baked in (topLine/bottomLine/
                // geom all carry it); reflect to Y-up about that staff's middle so the
                // stored value is offset-free (StaffMiddle + staffOffset as the mirror).
                double tabYUp = (StaffMiddle + staffOffset) - tabY;
                var tabSeed = GetSeedBBox(articulation.Type);
                if (tabStep != 0.0)
                {
                    double s = EmmentalerDesignSize.Magstep(tabStep);
                    tabSeed = new GlyphMetrics.BBox(tabSeed.Left * s, tabSeed.Bottom * s,
                        tabSeed.Right * s, tabSeed.Top * s);
                }
                layouts.Add(new ArticulationLayout(
                    articulation.MeasureIndex, articulation.ItemIndex, colX + OriginFromCentre(tabGlyph, tabStep), tabYUp,
                    tabGlyph, tabAbove, articulation.SourcePosition, FontSizeStep: tabStep,
                    tabSeed, SourceIndex: arti,
                    StaffIndex: articulation.StaffIndex,
                    SkylineHorizontalPadding:
                        ArticulationSpacing.SkylineHorizontalPadding(articulation.Type)));
                continue;
            }

            // Calculate X position (centered on the note).
            // The item X is the notehead's LEFT edge, so add the notehead's half-width to
            // land the glyph centre on the notehead centre rather than its left edge; the
            // glyph's own centre is taken off below (OriginFromCentre).
            // LILYPOND-REF: define-grobs.scm:3001 self-alignment-X = CENTER
            // …of the column where the note collision put its voice (HairpinEngraver.CollisionShift:
            // until session 1263 the script of a voice shifted beside another's was centred on
            // the unshifted column, under the other voice's note).
            double x = (graceHeadLeft ?? measureLayout.X
                + LayoutUtilities.GetItemXOffset(artMeasures,
                    articulation.MeasureIndex, articulation.ItemIndex, measureLayout)
                + HairpinEngraver.CollisionShift(artVoices, articulation.VoiceIndex,
                    articulation.MeasureIndex, articulation.ItemIndex))
                + NoteheadHalfWidth(item);

            // A grace note's script is set at general-grace-settings' size (GrobFontSize:
            // Script −3). MEASURED (2.26.0, Lab sessions/p916/u8/script.ly): the staccato on
            // `\grace { d16-. }` is font-size −3, centred on the grace head, its padding 0.2 the
            // full-size one's.
            double fontSizeStep = item.GraceTime ? GrobFontSize.StepOf(item, SizedGrob.Script) : 0.0;
            double scriptStep = fontSizeStep;
            // A tab technique letter keeps its size on a grace (session 958): the renderer draws
            // it at TabTechniqueEm whatever the step, so the box it reserves must be that size too.
            // So does a chord diagram (session 964): LilyPond's \fret-diagram is a TextScript,
            // which general-grace-settings does not size (ledger diagram.grace.*).
            if (TabTechniqueLetterOf(articulation) is not null || articulation.Type == ArticulationType.FretFrame)
            {
                fontSizeStep = 0.0;
                scriptStep = 0.0;
            }
            if (articulation.IsEditorialAccidental)
            {
                fontSizeStep = EditorialFontSizeStep;
                // On a grace note too: general-grace-settings names no AccidentalSuggestion,
                // so it keeps its own size and its full-size padding (ledger editorial.grace.*).
                scriptStep = 0.0;
                // Accidental glyphs are anchored at the left baseline, not
                // origin-centred like script glyphs — shift so the INK centre
                // lands on the notehead centre.
                // LILYPOND-REF: define-grobs.scm:104-106 AccidentalSuggestion
                //   parent-alignment-X / self-alignment-X = CENTER
                // The box comes from the font this grob's font-size selected, already at
                // that size — so there is no scale factor on this line any more.
                var accBBox = GlyphMetrics.GetAccidentalBBox(
                    EditorialFont, ArticulationItem.AccidentalKindFor(articulation.Type));
                x -= accBBox.Left + accBBox.Width / 2.0;
            }

            // Resolve the side against the BEAM-resolved stem: a stem-coupled script
            // (staccato/accent/tenuto/…) sits opposite the stem, and a beamed note's
            // stem follows the BEAM, not its own pitch — so a high note under a
            // stem-up beam takes its dot BELOW like its neighbours, not above the
            // beam. Fermata/ornament/bow keep their forced-UP side; an explicit
            // .up/.down still wins. Same rule the tab branch above already applies.
            // Inside a voice span the VOICE decides (voiceScriptUp's remark above); an
            // explicit .up/.down still wins.
            bool forceAbove = IsForcedAbove(articulation);
            // The THUMB is a fingering in LilyPond (\thumb = \finger \markup scripts.thumb), and
            // a lone fingering goes UP whatever the stem (fingeringOrientations '(up down)); see
            // ThumbYUp. ⚠️ Inside a voice span the voice's side still decides — unmeasured.
            bool thumb = articulation.Type == ArticulationType.Thumb;
            bool effectiveAbove = articulation.DirectionForced
                ? articulation.IsAbove : voiceScriptUp ?? (thumb || forceAbove || !stemUp);
            // A voice-decided side travels as a FORCED one, so CalculateYPosition (which
            // re-reads the side and would put a forced-UP script back on top) keeps it.
            bool sideForced = articulation.DirectionForced || voiceScriptUp.HasValue;
            var effArt = effectiveAbove == articulation.IsAbove && sideForced == articulation.DirectionForced
                ? articulation
                : articulation with { IsAbove = effectiveAbove, DirectionForced = sideForced };

            // Y-up placement (staff-spaces above the staff middle). No staff offset:
            // the renderer/skyline resolve the staff middle at their own boundary.
            // LILYPOND-REF: side-position-interface.cc:229-264 skyline calculation
            double yUp = thumb
                ? ThumbYUp(effArt.IsAbove, item, memberBeam is null ? (NoteColumnLayout?)null
                    : NoteColumnLayout.Of(item, stemUp, memberBeam, memberStemX), scriptStep)
                : CalculateYPosition(effArt, staffPosition, stemUp, item,
                NoteColumnLayout.Of(item, stemUp, memberBeam, memberStemX), fonts,
                staffByIndex != null && staffByIndex.TryGetValue(effArt.StaffIndex, out var scriptStaff)
                    ? scriptStaff.Lines : EngravingDefaults.DefaultStaffLines,
                scriptStep);

            // `fonts`, not score.TextMetrics: the score here is the one-voice walk Score, which
            // carries no plan — a stepped diagram / tabTechnique was measured at the default
            // size and drawn at the stepped one (Lab sessions/p646 fr3, 2026-09-26).
            var seedBBox = GetSeedBBoxFor(effArt, fonts);
            if (scriptStep != 0.0)
            {
                double s = EmmentalerDesignSize.Magstep(scriptStep);
                seedBBox = new GlyphMetrics.BBox(seedBBox.Left * s, seedBBox.Bottom * s,
                    seedBBox.Right * s, seedBBox.Top * s);
            }
            // The thumb's box is a fingering's, read out of the design LilyPond reads it from.
            if (thumb)
                seedBBox = ThumbInkBox(scriptStep);
            // A chord diagram is a TextScript markup, not a centred script: its grid centre
            // stands where LilyPond's fret-diagram alignment puts it off the column's origin.
            // A staccato or staccatissimo on its STEM's side stands on the stem, not on the
            // head — unless another script shares its note, which keeps it on the head.
            // LILYPOND-REF: scm/output-lib.scm:1883-1927 script-interface::calc-x-offset —
            //   head + shift × (stem − head) when the script's direction is the stem's; the
            //   shift is toward-stem-shift, or toward-stem-shift-in-column when the note's
            //   ScriptColumn holds another script (on either side)
            // LILYPOND-REF: scm/script.scm:386-408 staccatissimo, staccato — toward-stem-shift
            //   1.0, toward-stem-shift-in-column 0.0 (no other script declares either)
            // A whole note's invisible stem stands at its head's centre (InvisibleStemX's
            // citation), so there the shift moves nothing.
            // MEASURED (2.26.0, Lab sessions/p1303/st k1-k8): the lower voice's `c''2-.` has
            // its dot at 21.261..21.661 about the stem's 21.396..21.526; with a tenuto, an
            // accent or a fermata on the note it stays about the head's centre. Until session
            // 1303 Lily# centred every one on the head (22.08).
            if (effArt.Type is ArticulationType.Staccato or ArticulationType.Staccatissimo
                && effArt.IsAbove == stemUp
                && NoteColumnLayout.Of(item, stemUp) is { HasStem: true } stemColumn
                && IsTheOnlyScriptOfItsNote(articulations, articulation, ref scriptsOfNotes))
            {
                x += LayoutUtilities.StemAttachX(stemUp, stemColumn.NoteValue, stemColumn.Notehead,
                        item.GraceTime ? GrobFontSize.FontOf(item, SizedGrob.NoteHead) : null)
                    - NoteheadHalfWidth(item);
            }
            if (effArt.Type == ArticulationType.FretFrame)
                x += FretFrameGeometry.GridCentreFromColumnOrigin(seedBBox) - NoteheadHalfWidth(item);
            else if (!effArt.IsEditorialAccidental)
                x += OriginFromCentre(effArt.GetGlyph(), scriptStep);
            var layout = new ArticulationLayout(
                effArt.MeasureIndex,
                effArt.ItemIndex,
                x,
                yUp,
                effArt.GetGlyph(),
                effArt.IsAbove,
                effArt.SourcePosition,
                fontSizeStep,
                seedBBox,
                SourceIndex: arti,
                StaffIndex: effArt.StaffIndex,
                SkylineHorizontalPadding:
                    ArticulationSpacing.SkylineHorizontalPadding(effArt.Type),
                OutsideStaffPriority: ArticulationSpacing.OutsideStaffPriority(effArt),
                // A script on an R is a MultiMeasureRestScript: PlaceOnMultiMeasureRests moves it
                // onto the rest once the rest's span is known. The column answer made here stands
                // until then (and for a book whose rests are never laid out).
                OnMultiMeasureRest: item is RestItem { IsMultiMeasure: true }
            );

            // A tie starting or ending on this note supports this script: pointwise
            // distance over the bow's outline, the script's own horizon-padding spent
            // in the distance call ON THE BOW (see the chain below for which side, and
            // why it matters) and its own padding on top — the same aligned_side
            // reading the chain makes, folded into the note answer BEFORE the
            // chain so the scripts stacked above ride up with it. The push is a push,
            // not a re-quantize (the chain's rule). Only the bow on the script's own
            // side can bind: the far-side bow hugs the head's other edge and tops out
            // below the head, so its skyline never reaches the script — LilyPond gets
            // the same no-op out of the full stencil skyline's distance.
            // ⚠️ That skip is an EQUIVALENCE, not LilyPond's letter: aligned_side's
            // direction filter is for STEM supports only (a support whose direction
            // opposes the script's is skipped at side-position-interface.cc:273-281
            // — the branch is gated on has_interface<Stem>), so LP does measure the
            // far-side tie and gets a never-binding distance where this skips it.
            // LILYPOND-REF: lily/script-engraver.cc:204-222 acknowledge_tie /
            //   acknowledge_end_tie; lily/side-position-interface.cc:354-378
            //   aligned_side — Tie declares vertical-skylines from its stencil
            //   (scm/define-grobs.scm Tie), so the support profile IS the drawn bow.
            if (tiesAtBound != null && TakesTieSupport(effArt)
                && tiesAtBound.TryGetValue((effArt.StaffIndex, effArt.VoiceIndex,
                    effArt.MeasureIndex, effArt.ItemIndex), out var boundTies))
            {
                var mine = ScriptSkyline(
                    layout, yUp, effArt.IsAbove ? VerticalDirection.Down : VerticalDirection.Up);
                double closestTie = double.NegativeInfinity;
                foreach (var t in boundTies)
                {
                    if (t.CurveUp != effArt.IsAbove)
                        continue;
                    var bowSky = TieSupportSkyline(t, staffOffset, effArt.IsAbove);
                    closestTie = Math.Max(closestTie, bowSky.Distance(mine, ScriptHorizonPadding));
                }
                double tieMove = Math.Max(0.0, closestTie + PaddingFor(effArt.Type));
                if (tieMove > 0)
                {
                    yUp += effArt.IsAbove ? tieMove : -tieMove;
                    layout = layout with { YUp = yUp };
                }
            }

            // ANOTHER VOICE'S REST sounding at this note's moment supports this script too:
            // the rest's drawn outline (where Rest_collision put it) is a side-position support
            // the script clears at its own padding, the same reading as the tie fold above and
            // the chain below. Session 962, OMR REQUESTS #3: a lower voice's `a8@portato.up`
            // under the upper voice's r4 printed its dash through the rest and its dot inside
            // the rest's ink — unreadable to a person and to the reader.
            // LILYSHARP-OWN: LilyPond prints the collision. Its Script_engraver acknowledges
            //   only its own Voice's heads and stems (ly/engraver-init.ly:414-416, the
            //   REF at the voice lookup above), and Rest_collision moves a rest off another
            //   voice's NOTES, never off its scripts (lily/rest-collision.cc:211-290, the
            //   port in ElementCoordinator.CalculateRestNoteCollisions) — so no grob of
            //   either voice ever sees the other's. MEASURED (LilyPond 2.26.0 at 600 dpi, the
            //   OMR's report of 2026-10-21): the same picture. Owner's decision (RULES §5.2:
            //   LilyPond rules drawing and placement; a mark nobody can read is not a
            //   placement to keep).
            //   departs from: lily/script-engraver.cc:234-250 acknowledge_rhythmic_head — the
            //     support set is the script's own voice's; this adds the other voices' rests.
            //   goes away when: never — a deliberate improvement over LilyPond's picture; the
            //     twin (lysc ly) keeps LilyPond's.
            //   observed by: ScriptOverOtherVoiceRestTests (the OMR's bar and its mirror).
            // ⚠️ THE REST'S OWN VOICE IS ANY OTHER VOICE OF THE STAFF, found by MUSIC (the rest
            //   whose span covers this note's onset), not by item index — the voices need not
            //   share a rhythm. Its position is the renderer's: the staff's neutral letter plus
            //   the collision memo's shift (SkylineBuilder's rest seed reads the same pair), so
            //   the support is the glyph that prints. A grace script and a tab script take no
            //   rest support (the grace's moment is not an onset; the tab branch is above).
            // ⚠️ NOT in the slur scorer's slur-free run of this walk (InsideSlurScriptLayouts'
            //   three callers hand no memo): an 'inside mark lifted over a rest hands the bow
            //   the band it would have had without the rest — the same approximation that
            //   method's remark records for the fingerings. No book reaches the pairing.
            if (restShiftsOf != null && !item.GraceTime && staffByIndex != null
                && staffByIndex.TryGetValue(effArt.StaffIndex, out var restStaff)
                && restStaff.Voices.Length > 1
                && OtherVoiceRestSupport(restStaff, effArt, measure, measureLayout, restShiftsOf)
                    is { IsEmpty: false } restSupport)
            {
                var mine = ScriptSkyline(
                    layout, yUp, effArt.IsAbove ? VerticalDirection.Down : VerticalDirection.Up);
                double closestRest = restSupport.Distance(mine, ScriptHorizonPadding);
                double restMove = Math.Max(0.0, closestRest + PaddingFor(effArt.Type));
                if (restMove > 0)
                {
                    yUp += effArt.IsAbove ? restMove : -restMove;
                    layout = layout with { YUp = yUp };
                }
            }

            // THE SCRIPT'S OWN REST, where Rest_collision left it, is its support: the column
            // answer above anchors a rest on the middle line, which is where it stands unless
            // another voice's notes pushed it off.
            // LILYPOND-REF: lily/script-engraver.cc:234-250 acknowledge_rhythmic_head — a Rest
            //   carries rhythmic-head-interface (scm/define-grobs.scm Rest), so it is a support,
            //   and it declares its skylines from its stencil.
            // MEASURED (LilyPond 2.26.0, Lab sessions/p1352/marks k4): `voice { e''2 e''2 }
            //   { s4 r8@accent.down s8 s2 } |` — the eighth rest pushed to -2.0, the accent at
            //   -3.5452, its padding 0.2 under the rest's stem foot (the outlines; the rest as the
            //   staff profile seeds it, SkylineBuilder.MergeRestSupport). A fermata, a mover, gets
            //   there through the outside-staff pass as well (k1, k3).
            // ⚠️ Not for a rest @cross moved: its shift is the other staff's
            //   (Staff.CrossedRestShifts), not in this staff's memo.
            if (restShiftsOf != null && item is RestItem { IsSpacer: false, IsMultiMeasure: false, GraceTime: false, CrossStaffIndex: < 0 } ownRest
                && staffByIndex != null && staffByIndex.TryGetValue(effArt.StaffIndex, out var ownRestStaff)
                && restShiftsOf(ownRestStaff).TryGetValue(
                    new RestShiftKey(effArt.MeasureIndex, effArt.VoiceIndex, effArt.ItemIndex), out var ownShift)
                && ownShift != 0.0)
            {
                var restUp = new VerticalSkyline(VerticalDirection.Up);
                var restDown = new VerticalSkyline(VerticalDirection.Down);
                SkylineBuilder.MergeRestSupport(ownRest,
                    measureLayout.X + LayoutUtilities.GetItemXOffset(artMeasures, effArt.MeasureIndex, effArt.ItemIndex, measureLayout),
                    ownShift * 0.5, ownRestStaff.Lines, restUp, restDown);
                var mine = ScriptSkyline(
                    layout, yUp, effArt.IsAbove ? VerticalDirection.Down : VerticalDirection.Up);
                double ownMove = Math.Max(0.0, (effArt.IsAbove ? restUp : restDown).Distance(mine, ScriptHorizonPadding)
                    + PaddingFor(effArt.Type));
                if (ownMove > 0)
                {
                    yUp += effArt.IsAbove ? ownMove : -ownMove;
                    layout = layout with { YUp = yUp };
                }
            }

            // Stack multiple scripts on one note & side by the support chain, not by
            // box arithmetic: the next script sits at pointwise distance + its OWN
            // padding over the placed profiles, maxed with its own note answer (one
            // that already clears them stays put). A quantized script keeps its
            // quantized answer unless the chain pushes it (no re-quantize — the box
            // stack didn't either). A mover (fermata family) reads the chain — the
            // engraver floor script-column gives it — and the outside-staff pass
            // finishes it over the same profiles at its own outside-staff-padding.
            // LILYPOND-REF: lily/script-column.cc:168-171 Side_position_interface::add_support
            //   — every script so far supports the current one; side-position then answers
            //   pointwise distance with the Script's own horizon-padding spent in the
            //   distance call (lily/side-position-interface.cc:354-357 aligned_side), plus
            //   this script's `padding` (lily/side-position-interface.cc:360-378 aligned_side).
            var stackKey = (effArt.StaffIndex, effArt.MeasureIndex,
                effArt.ItemIndex, effArt.IsAbove);
            // The note's fingerings whose priority is below this script's enter the
            // column FIRST — they support this script, and this script's own walk
            // slot stays after them (the priority sort is the shared order).
            FlushFingerings(stackKey, effArt.VoiceIndex, ScriptPriority(effArt));
            double? declaredOsp = layout.OutsideStaffPriority;
            if (anyMover && lastOnKey is not null && lastOnKey.TryGetValue(stackKey, out var lastScript)
                && lastScript.CurrentOsp is { } moverOsp)
            {
                // The previous script of this note & side (in priority order) is a
                // MOVER: a follower that declares no priority — or the same one —
                // becomes a mover itself, one notch above, and gets NO chain supports;
                // the outside-staff pass stacks it right after the one before it.
                // That is how a bow ends up ABOVE a fermata (175 vs 180 in script
                // priority, yet the fermata's 75 makes it a mover first).
                // LILYPOND-REF: lily/script-column.cc:178-185 set_property — the
                //   follower's outside-staff-priority := previous + 0.1 "in order to
                //   preserve ordering"; the unset previous INITIAL priority (:181,
                //   last_initial_outside_staff) compares as 0.
                if (declaredOsp is null
                    || Math.Abs(declaredOsp.Value - (lastScript.InitialOsp ?? 0.0)) < 0.001)
                    layout = layout with
                    {
                        OutsideStaffPriority = moverOsp + 0.1
                    };
            }
            else if (supportScripts.TryGetValue(stackKey, out var supports))
            {
                // ⚠️ THE SIDE THE HORIZON-PADDING GOES ON IS LOAD-BEARING. LilyPond pads the
                // SUPPORT (`dim.distance (my_dim, horizon_padding)` pads `dim`, the supports
                // merged), and Skyline::padded is NOT a Minkowski sum: each building gets a
                // flat shelf at its own END height and a 45° fall, so a rising edge of the
                // other skyline is never reached by the shelf. Padding the script instead —
                // LP's own distance(other, hpad) comment calls that "the same effect" — gives
                // another number wherever the support slopes under a sloped outline:
                // MEASURED (session 954, audit/lpreg/sctchord): the accent over a tie's END
                // 5.772008 with the script padded, 5.758705 with the bow padded = LilyPond
                // exactly; the portato over a chord accent 7.337006 vs LP 7.312805. So the
                // script is read bare and the supports, merged, carry the padding — through
                // Distance(other, hpad), which pads THIS once into a lent buffer.
                // The THUMB clears what is under it as the fingering it is (session 949): its
                // own padding 0.5 and no horizon-padding, as FlushFingerings spends them
                // (LilyPond 2.26.0: `d'16\thumb\flageolet` stands 0.5 over the circle).
                // LILYPOND-REF: lily/side-position-interface.cc:316-320 aligned_side — the supports merged into ONE `dim`;
                // LILYPOND-REF: lily/side-position-interface.cc:353-357 aligned_side — dim.distance (my_dim, horizon-padding);
                // LILYPOND-REF: lily/skyline.cc:545-555 Skyline::internal_distance — `padded_this = padded (horizon_padding)`;
                // LILYPOND-REF: lily/skyline.cc:558-615 Skyline::padded (horizon_padding) — pad_buildings: a shelf at each building's end height, then the 45° fall.
                var mine = ScriptSkyline(
                    layout, yUp,
                    effArt.IsAbove ? VerticalDirection.Down : VerticalDirection.Up);
                double hpad = thumb ? 0.0 : ScriptHorizonPadding;
                double closest;
                if (supports.Count == 1)
                {
                    closest = ScriptSkyline(supports[0], supports[0].YUp,
                        effArt.IsAbove ? VerticalDirection.Up : VerticalDirection.Down)
                        .Distance(mine, hpad);
                }
                else
                {
                    // Two or more stacked scripts overlap in X: the shelf of a lower one's
                    // building that ends under the higher is NOT in the padded merge, so
                    // merge first, then pad once — LP's order.
                    var merged = new VerticalSkyline(
                        effArt.IsAbove ? VerticalDirection.Up : VerticalDirection.Down);
                    foreach (var s in supports)
                        merged.Merge(ScriptSkyline(s, s.YUp,
                            effArt.IsAbove ? VerticalDirection.Up : VerticalDirection.Down));
                    closest = merged.Distance(mine, hpad);
                }
                double move = Math.Max(0.0, closest + (thumb ? FingeringPadding : PaddingFor(effArt.Type)));
                if (move > 0)
                {
                    yUp += effArt.IsAbove ? move : -move;
                    layout = layout with { YUp = yUp };
                }
            }

            // A slur covering this note pushes an 'around/'outside script off its
            // bow — CHAINED ON TOP of the side-position answer, the way LilyPond
            // chains outside_slur_callback after aligned_side, and BEFORE this
            // script becomes a support: the scripts stacked above ride up with it
            // through the chain, which is why LP's slurred stack moves as one rigid
            // body. An 'inside script (staccato/tenuto/…) stays put — LP makes it
            // extra encompass instead, i.e. the SLUR is the one that moves. That half
            // IS ported, and it lives on the slur's side of the seam: the bow's scorer
            // reads these marks' boxes out of a slur-free run of this very walk
            // (InsideSlurScriptLayouts → ElementCoordinator.BuildSlurExtraObjects).
            // LILYPOND-REF: lily/slur.cc:262-359 outside_slur_callback.
            if (slursAtMeasure != null
                && slursAtMeasure.TryGetValue((effArt.StaffIndex, effArt.VoiceIndex,
                    effArt.MeasureIndex), out var voiceSlurs))
            {
                var policy = SlurAvoidanceOf(effArt.Type);
                if (policy is SlurAvoid.Around or SlurAvoid.Outside
                    && CoveringSlurPiece(voiceSlurs, effArt.MeasureIndex,
                        effArt.ItemIndex) is { } slurPiece)
                {
                    double shift = SlurAvoidanceShift(slurPiece, layout, yUp,
                        staffOffset, around: policy == SlurAvoid.Around);
                    if (shift != 0.0)
                    {
                        yUp += shift;
                        layout = layout with { YUp = yUp };
                    }
                }
            }

            if (anyMover)
                (lastOnKey ??= new())[stackKey] = (declaredOsp, layout.OutsideStaffPriority);
            if (layout.OutsideStaffPriority is null)
            {
                // ONE. Not a bound read off the shape of the loop — a measurement:
                // over the reader's 231 books × 8 keystrokes, every list this line
                // builds finished holding exactly one script (session 441, max 1 of
                // 64,000-odd). A second same-side priority-less script on one note
                // would regrow it, and a regrow from 1 is still cheaper than the
                // empty list's first step to 4 — ArticulationLayout is 112 bytes, so
                // the default builds four slots for the one that is used. Pooled since
                // session 464 (see RentTieList).
                if (!supportScripts.TryGetValue(stackKey, out var placed))
                    supportScripts[stackKey] = placed = RentScriptList();
                placed.Add(layout);
            }

            layouts.Add(layout);
        }

        // Fingerings nothing outranked (no same-side script above their slot): they
        // still take the chain answer over whatever the walk placed below them.
        if (pendingFingerings != null)
        {
            foreach (var nk in pendingFingerings.Keys.ToArray())
                FlushFingerings((nk.Item1, nk.Item3, nk.Item4, nk.Item5), nk.Item2, int.MaxValue);
            adjustedFingerings = adjFingerings!.ToImmutable();
        }

        // Both scratch maps are finished with here — the fingering flush above is the last
        // read of either — and the builder's ToImmutable copies.
        var engraved = layouts.ToImmutable();
        layouts.Clear();
        t_layouts = layouts;
        if (tiesAtBound != null)
            GiveTieBounds(tiesAtBound);
        if (slursAtMeasure != null)
        {
            slursAtMeasure.Clear();
            t_slursAtMeasure = slursAtMeasure;
        }
        GiveSupportScripts(supportScripts);
        wantedBeamKeys.Clear();
        t_wantedBeamKeys = wantedBeamKeys;
        beamedTips.Clear();
        t_beamedTips = beamedTips;
        return engraved;
    }

    /// <summary>
    /// The two scratch maps <see cref="CalculateWithFingerings"/> reads its supports out of —
    /// the ties standing at each note's bound, and the scripts already placed on each
    /// (note, side) — lent from two dictionaries the thread keeps between calls.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): the tie map was built 1.29 times a keystroke at 47.74 bounds (max 284) and the
    /// support map 1.89 times at 18.45 keys (max 359), and all 5,863 dictionaries built were
    /// unreachable by the time the render that built them returned. The two and their growth
    /// ladders were 6,564 + 3,604 = 10,168 B a keystroke, 0.25% of it.
    /// <para>
    /// WHY IT IS SAFE TO PARK: both are locals of one call, read only by it (the tie map by
    /// the support lookup, the support map by the stacking walk and the fingering flush), and
    /// what leaves the method is the layout array. The ONE early return in the method stands
    /// before either is built.
    /// </para>
    /// <para>
    /// RENTING TAKES THE MAP OUT OF THE DRAWER (session 421's idiom): a re-entrant call builds
    /// its own, a second thread has its own drawer, and a call that throws loses the map
    /// rather than mixing it. THE CLEARING IS ON GIVE, not on rent (session 456).
    /// </para>
    /// <para>
    /// ⚠️ THE TWO MAPS ARE WATCHED BY DIFFERENT POPULATIONS (session 458, measured by poison).
    /// Parking the SUPPORT map dirty reddens 104 nets — a stale chain stacks this page's
    /// scripts on the previous page's. Parking the TIE-BOUND map dirty leaves all 8,783 nets
    /// GREEN, and the reader's corpus disagrees with them: the same poison moves 2,760 of its
    /// 5,824 page hashes and changes the page COUNT (5,824 → 5,832) — a stale bound hands a script
    /// the tie support of a note nothing tied. Since session 473 it is watched: under that poison the
    /// only reds are ArticulationPlacementTests.ALentTieBoundMap_… and ALentTieList_…. Leaving
    /// only the map uncleared, its lists still pooled, stays green there: the aliased bow is elsewhere.
    /// </para>
    /// <para>
    /// The per-key <c>List</c> each map holds is recovered separately: clearing a map used to
    /// drop them, and since session 464 each give empties them into a pool instead (see
    /// <see cref="RentTieList"/>).
    /// </para>
    /// <para>
    /// WHAT IT RETAINS is two dictionaries a thread at that thread's densest page, emptied,
    /// so they pin no tie and no layout.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static Dictionary<(int Staff, int Voice, int Measure, int Item), List<TieLayout>>? t_tieBounds;

    /// <inheritdoc cref="t_tieBounds"/>
    [ThreadStatic]
    private static Dictionary<(int, int, int, bool), List<ArticulationLayout>>? t_supportScripts;

    /// <summary>
    /// The drawn slurs by (staff, voice, measure) of one <see cref="CalculateWithFingerings"/>
    /// call, lent from one dictionary the thread keeps between calls.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): 0.91 maps a keystroke at 12 keys (max 88), 1,407 B with the growth ladder, and
    /// every one unreachable when the render returned. It is a local of the call, read by the
    /// script walk and the fingering flush and by nothing that leaves (what leaves is the
    /// layout array), and it is built after the method's one early return — the same argument
    /// as <see cref="t_tieBounds"/>, whose give it stands beside. RENTING TAKES IT OUT OF THE
    /// DRAWER; THE CLEARING IS ON GIVE, and it matters twice here: a stale bucket would offer
    /// this page's scripts another page's slurs, and a bucket holding two or more keeps its
    /// slurs in a list (<see cref="OneOrMany{T}"/>) that only the clearing lets go of.
    /// ⚠️ PARKING IT DIRTY REDDENS 2 NETS (session 467, by poison: test/percent-covered-bows and
    /// fingering.slur.interior-note) — they see a foreign bucket's FIRST slur. The overflow (a SECOND
    /// slur) is watched by TwoSlursInOneMeasure_LiftTheirScriptsAlike (473); a stale one is untried.
    /// </remarks>
    [ThreadStatic]
    private static Dictionary<(int, int, int), OneOrMany<SlurLayout>>? t_slursAtMeasure;

    /// <summary>Takes the thread's tie-bound map, or makes the thread's first.</summary>
    private static Dictionary<(int Staff, int Voice, int Measure, int Item), List<TieLayout>> RentTieBounds()
    {
        var map = t_tieBounds;
        if (map is null)
            return new Dictionary<(int Staff, int Voice, int Measure, int Item), List<TieLayout>>();
        t_tieBounds = null;
        return map;
    }

    /// <summary>Puts a finished call's tie-bound map back, emptied, with its capacity — and
    /// its per-bound lists into the pool, emptied.</summary>
    private static void GiveTieBounds(
        Dictionary<(int Staff, int Voice, int Measure, int Item), List<TieLayout>> map)
    {
        var pool = t_tieLists ??= new Stack<List<TieLayout>>();
        foreach (var list in map.Values)
        {
            list.Clear();
            pool.Push(list);
        }
        map.Clear();
        t_tieBounds = map;
    }

    /// <summary>
    /// A per-key list for one of the two scratch maps, out of the pool their gives fill.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 464's census): the two maps were parked by session 457, but clearing
    /// a map dropped its lists, so every call still built one list a bound and one a
    /// (note, side) — 61.46 and 34.77 a keystroke at one entry each, 3,959 + 5,842 B a
    /// keystroke and all unreachable when the render returned. Each give now empties its
    /// lists into a pool the thread keeps.
    /// <para>
    /// A list is exclusively its taker's from the pop to the give that pushes it back, so a
    /// re-entrant call is safe without taking the pool out of the drawer: it pops lists
    /// nobody holds. ⚠️ THE CLEARING IS ON GIVE, as for the maps: a list handed out dirty
    /// would give a script the supports of a note it does not sit on (the tie half is watched by
    /// ALentTieList_CarriesNoTieIntoTheNextBook since session 473). WHAT IT RETAINS is one
    /// emptied list per key at the thread's densest page (359 at most, measured), pinning no layout.
    /// </para>
    /// </remarks>
    private static List<TieLayout> RentTieList()
        => t_tieLists is { Count: > 0 } pool ? pool.Pop() : new List<TieLayout>(1);

    /// <inheritdoc cref="RentTieList"/>
    private static List<ArticulationLayout> RentScriptList()
        => t_scriptLists is { Count: > 0 } pool ? pool.Pop() : new List<ArticulationLayout>(1);

    [ThreadStatic]
    private static Stack<List<TieLayout>>? t_tieLists;

    [ThreadStatic]
    private static Stack<List<ArticulationLayout>>? t_scriptLists;

    /// <summary>
    /// The builder <see cref="CalculateWithFingerings"/> collects its layouts into, lent from
    /// one the thread keeps between calls.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 464's census): 1.89 calls a keystroke at 21.73 layouts (max 365),
    /// told the articulation count and ending at it only 51% of the time, then copied by
    /// <c>ToImmutable</c> — 8,254 B a keystroke, every builder unreachable when the render
    /// returned. <c>ToImmutable</c> copies (session 459's probe), so the builder is finished
    /// with at the copy; the one exit after the rent is the method's last line. WHAT IT
    /// RETAINS is one emptied builder at the thread's busiest page.
    /// </remarks>
    [ThreadStatic]
    private static ImmutableArray<ArticulationLayout>.Builder? t_layouts;

    /// <summary>Takes the thread's support-chain map, or makes the thread's first.</summary>
    private static Dictionary<(int, int, int, bool), List<ArticulationLayout>> RentSupportScripts()
    {
        var map = t_supportScripts;
        if (map is null)
            return new Dictionary<(int, int, int, bool), List<ArticulationLayout>>();
        t_supportScripts = null;
        return map;
    }

    /// <summary>Puts a finished call's support-chain map back, emptied, with its capacity.</summary>
    private static void GiveSupportScripts(Dictionary<(int, int, int, bool), List<ArticulationLayout>> map)
    {
        var pool = t_scriptLists ??= new Stack<List<ArticulationLayout>>();
        foreach (var list in map.Values)
        {
            list.Clear();
            pool.Push(list);
        }
        map.Clear();
        t_supportScripts = map;
    }

    /// <summary>
    /// Sorts one note's queue of fingering indices by the fingerings' column priority.
    /// </summary>
    /// <remarks>
    /// Its own method so the comparison's closure is built only where a queue is sorted: in
    /// <see cref="CalculateWithFingerings"/> the lambda captured the <c>fingerings</c>
    /// parameter, which made the whole body's environment (the one its local functions share)
    /// a class built on every call — 219 B a keystroke over the reader's corpus, plus the
    /// delegate (session 470's allocation-tick price by type).
    /// </remarks>
    private static void SortByColumnPriority(List<int> queue, ImmutableArray<FingeringLayout> fingerings)
    {
        // Keyed, not compared (session 535): the comparison's delegate and environment were
        // still built on every queue. Same introspective sort on the same keys, so the order
        // is unchanged (see Tunings.SortHighestFirst).
        int n = queue.Count;
        Span<int> keys = n <= 16 ? stackalloc int[16] : new int[n];
        keys = keys[..n];
        var items = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(queue);
        for (int i = 0; i < n; i++)
            keys[i] = fingerings[items[i]].ColumnPriority;
        keys.Sort(items);
    }

    /// <summary>
    /// The fingering as a script-column PARTICIPANT: its digit run's ink BOX at
    /// font-size −5, origin at the run's left baseline (X centres the run on the head
    /// the way the pen does). The Glyph is left EMPTY on purpose: Fingering declares no
    /// <c>vertical-skylines</c>, so LilyPond gives it the EXTENT-BOX profile, not the
    /// walked outline — the same rule the Dots seed follows. Walking the digit's real
    /// outline let a bow sink 0.21 into the round shoulder of a "0" (measured on
    /// script-stack-order1, LP −4.40 vs walked −4.19).
    /// LILYPOND-REF: lily/grob.cc:81-85 simple_vertical_skylines_from_extents_proc —
    ///   a grob without a vertical-skylines declaration answers with its extent box;
    ///   scm/define-grobs.scm:1540-1571 Fingering declares Y-extent but no
    ///   vertical-skylines.
    /// Never added to the returned layouts: the drawn pass is SharedRenderer.DrawFingerings.
    /// </summary>
    private static ArticulationLayout FingeringScriptLayout(ScoreTextMetrics fonts, in FingeringLayout fg)
    {
        var (_, ink, width) = FingeringEngraver.DigitRun(fonts, fg.Number, fg.FontSizeStep);
        return new ArticulationLayout(
            fg.MeasureIndex, fg.ItemIndex,
            X: fg.X - width / 2.0,
            YUp: fg.YUp,
            Glyph: string.Empty,
            IsAbove: fg.IsAbove,
            SourcePosition: fg.SourcePosition,
            FontSizeStep: fg.FontSizeStep,
            Ink: ink,
            StaffIndex: Math.Max(fg.StaffIndex, 0));
    }

    /// <summary>
    /// Which marks take a tie as side-position support — the ones Script_engraver
    /// makes, because it is the ONLY engraver with a tie acknowledger. A chord
    /// MEMBER's script is New_fingering_engraver's (supports: head, stem/flag, chord
    /// heads — no ties), an editorial accidental is Accidental_engraver's
    /// AccidentalSuggestion, and pluck/fret-frame are markup-family marks with no LP
    /// Script grob at all.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/script-engraver.cc:204-222 acknowledge_tie /
    ///   acknowledge_end_tie; lily/new-fingering-engraver.cc:144-157 add_script.
    /// Measured (audit/lpreg/sctten.ly + sctten2.ly): a member tenuto on EITHER
    /// head of a tied chord stays at the island answer (−4.83) at both tie bounds —
    /// its own head's tie included — while the chord-level tenuto on the same music
    /// lifts to −5.35. The split is per-engraver, not per-tie-direction.
    /// </remarks>
    private static bool TakesTieSupport(in ArticulationItem a) =>
        !a.IsChordMember
        && !a.IsEditorialAccidental
        && a.Type is not (ArticulationType.Pluck or ArticulationType.FretFrame);

    /// <summary>How a script relates to a slur that covers its note.</summary>
    private enum SlurAvoid { Ignore, Inside, Around, Outside }

    // The Script grob's slur-padding — the widening of the script's box before the
    // slur avoidance is measured (Fingering declares the same 0.2). The property
    // name is a two-section hyphen word, which the citation ratchet rightly
    // refuses as a symbol — so the address stays line-less on purpose.
    // LILYPOND-REF: scm/define-grobs.scm Script, the slur-padding declaration (0.2).
    private const double ScriptSlurPadding = 0.2;

    /// <summary>
    /// The avoid-slur declaration of each mark Lily# spells — one arm per
    /// scm/script.scm entry. 'inside means the SLUR goes around the script (extra
    /// encompass — the slur scorer's half, see <see cref="InsideSlurScriptLayouts"/>);
    /// 'around/'outside
    /// mean the script is pushed off the bow; the marks with no LP Script grob
    /// (editorial, pluck, frame, tab letters, bends, breaths) fall to Ignore —
    /// no Slur_engraver ever acknowledges them.
    /// </summary>
    /// <remarks>LILYPOND-REF: scm/script.scm avoid-slur declarations.</remarks>
    private static SlurAvoid SlurAvoidanceOf(ArticulationType t) => t switch
    {
        ArticulationType.Staccato or ArticulationType.Staccatissimo
            or ArticulationType.Tenuto or ArticulationType.Marcato
            or ArticulationType.Stopped or ArticulationType.Turn
            or ArticulationType.InvertedTurn => SlurAvoid.Inside,
        ArticulationType.Trill or ArticulationType.SnapPizz => SlurAvoid.Outside,
        ArticulationType.Accent or ArticulationType.Portato
            or ArticulationType.Fermata or ArticulationType.FermataShort
            or ArticulationType.FermataLong or ArticulationType.Flageolet
            or ArticulationType.UpBow or ArticulationType.DownBow
            or ArticulationType.Mordent or ArticulationType.Prall
            or ArticulationType.PrallTriller or ArticulationType.Thumb
            or ArticulationType.Heel or ArticulationType.Toe => SlurAvoid.Around,
        _ => SlurAvoid.Ignore,
    };

    /// <summary>
    /// The slur piece whose span covers the note at (<paramref name="m"/>,
    /// <paramref name="i"/>), or null. The span test is the SLUR's (start note
    /// through end note inclusive — the timesteps Slur_engraver acknowledges
    /// scripts in); among a broken slur's pieces the one on the script's own
    /// system answers, picked as the piece with the greatest start measure not
    /// past the note (a piece that lost its left bound starts at its own system's
    /// first measure = RenderMeasureIndex).
    /// A note that ENDS one slur and STARTS another picks the starting one: a slur
    /// still RUNNING past the note outranks one that ends on it, before the start
    /// measure is read — LilyPond's own preference, which the greatest-start rule
    /// alone gave only when the two slurs started in different measures.
    /// LILYPOND-REF: lily/slur.cc:374-377 auxiliary_acknowledge_extra_object — slurs[0] unless only end_slurs.
    /// MEASURED (session 474, audit/lp-geometry/probes/slur-shared-note-script.ly): the
    /// accent on `c'4( d c@accent)( d)` reads 2.8160 in LP, as with the starting slur
    /// alone; a slur does not lift a script on its last note (LP 2.6700 with the ended slur
    /// alone and with no slur). Both slurs start in measure 0 there, so without the running
    /// rank the ended one — paired first (SlurDetector) — won and the accent read 2.67.
    /// ⚠️ Two slurs both running past the note still pick the greater start, where LP's
    /// slurs[0] is the one started first; no book here has nested slurs in one voice.
    /// </summary>
    private static SlurLayout? CoveringSlurPiece(in OneOrMany<SlurLayout> voiceSlurs, int m, int i)
    {
        SlurLayout? best = null;
        int bestStart = int.MinValue;
        bool bestRunning = false;
        for (int k = 0; k < voiceSlurs.Count; k++)
        {
            var s = voiceSlurs[k];
            var sl = s.Slur;
            bool onOrAfterStart = sl.StartMeasureIndex < m
                || (sl.StartMeasureIndex == m && sl.StartItemIndex <= i);
            bool onOrBeforeEnd = m < sl.EndMeasureIndex
                || (m == sl.EndMeasureIndex && i <= sl.EndItemIndex);
            if (!onOrAfterStart || !onOrBeforeEnd)
                continue;
            int pieceStart = s.IsBrokenLeft ? s.RenderMeasureIndex : sl.StartMeasureIndex;
            if (pieceStart > m)
                continue;
            bool running = m < sl.EndMeasureIndex
                || (m == sl.EndMeasureIndex && i < sl.EndItemIndex);
            if (best == null || (running && !bestRunning)
                || (running == bestRunning && pieceStart > bestStart))
            {
                best = s;
                bestStart = pieceStart;
                bestRunning = running;
            }
        }
        return best;
    }

    /// <summary>
    /// LilyPond's outside_slur_callback: the rigid Y shift that puts this script
    /// off the slur's bow, or 0. The script's padded ink box is tested against the
    /// curve — 'around shifts only when the curve actually enters the box,
    /// 'outside when the curve pokes past the box's near edge at the script's x
    /// edges — and the shift is the curve's extremum over the box's x-overlap
    /// minus the box's near edge, signed by the script's direction. The curve is
    /// the CENTRELINE control polygon (no sandwich, no pen: LP reads
    /// Slur::get_curve), flattened by sampling where LP solves exactly.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/slur.cc:262-359 outside_slur_callback — the contains
    ///   test (:298-303), the padded-box widen (:309-311), the 'outside edge test
    ///   (:316-327), the 'around box-crossing test (:328-348) and the
    ///   curve.minmax − yext[-dir] shift (:350-356).
    /// </remarks>
    private static double SlurAvoidanceShift(
        SlurLayout piece, in ArticulationLayout layout, double yUp,
        double staffOffset, bool around)
    {
        var ink = layout.Ink;
        double xL = layout.X + ink.Left, xR = layout.X + ink.Right;
        // LP's guard is on extent length, not emptiness (0-extent tab scripts).
        if (xR - xL <= 0 || ink.Top - ink.Bottom <= 0)
            return 0.0;
        // The bow's Y is about its staff's TOP line (BowLayout's frame remark); the script's is
        // about the staff's MIDDLE — the half staff between them, and no within-system offset.
        // (staffOffset is the script's own door to the system, which the bow no longer carries.)
        _ = staffOffset;
        double dy = StaffMiddle;
        double p0x = piece.StartX, p0y = piece.StartYUp + dy;
        double p3x = piece.EndX, p3y = piece.EndYUp + dy;
        double p1x = piece.Control1.X, p1y = piece.Control1.Y + dy;
        double p2x = piece.Control2.X, p2y = piece.Control2.Y + dy;
        // contains: either x edge of the script inside the curve's x span.
        if (!((xL >= p0x && xL <= p3x) || (xR >= p0x && xR <= p3x)))
            return 0.0;
        double dir = layout.IsAbove ? 1.0 : -1.0;
        double yBottom = yUp + ink.Bottom - ScriptSlurPadding;
        double yTop = yUp + ink.Top + ScriptSlurPadding;
        const double Eps = 1e-5;
        double lo = Math.Max(xL, p0x + Eps), hi = Math.Min(xR, p3x - Eps);
        if (lo > hi)
            return 0.0;
        const int Samples = 64;
        bool doShift = false;
        double extreme = dir > 0 ? double.NegativeInfinity : double.PositiveInfinity;
        double prevX = 0.0, prevY = 0.0;
        for (int i = 0; i <= Samples; i++)
        {
            double t = (double)i / Samples;
            double mt = 1 - t;
            double b0 = mt * mt * mt, b1 = 3 * mt * mt * t, b2 = 3 * mt * t * t, b3 = t * t * t;
            double x = b0 * p0x + b1 * p1x + b2 * p2x + b3 * p3x;
            double y = b0 * p0y + b1 * p1y + b2 * p2y + b3 * p3y;
            if (!doShift)
            {
                if (around)
                {
                    doShift = x >= xL && x <= xR && y >= yBottom && y <= yTop;
                }
                else if (i > 0 && x > prevX)
                {
                    // 'outside: the curve's y AT the script's clamped x edges,
                    // past the box's near edge.
                    foreach (double xe in stackalloc[] { lo, hi })
                        if (prevX <= xe && x >= xe)
                        {
                            double ye = prevY + (y - prevY) * (xe - prevX) / (x - prevX);
                            if (dir > 0 ? ye >= yBottom : ye <= yTop)
                            {
                                doShift = true;
                                break;
                            }
                        }
                }
            }
            if (x >= lo && x <= hi)
                extreme = dir > 0 ? Math.Max(extreme, y) : Math.Min(extreme, y);
            prevX = x;
            prevY = y;
        }
        if (!doShift || double.IsInfinity(extreme))
            return 0.0;
        return extreme - (dir > 0 ? yBottom : yTop);
    }

    /// <summary>
    /// The rests of the OTHER voices of <paramref name="staff"/> that sound at the script's
    /// note's onset, as one support profile on the script's side, in the script frame
    /// (staff-spaces about the staff's middle line, up-positive, no staff offset) — null when
    /// no such rest sounds there. The glyph is the one the renderer draws at the position it
    /// draws it (the neutral letter plus the collision memo's shift, ledgered when pushed off
    /// the lines), walked as the staff skyline's rest seed walks it
    /// (<c>SkylineBuilder.AddMusicItemToSkylines</c>); its box when the font cannot be walked.
    /// The rule and its LILYSHARP-OWN declaration are at the one call site in
    /// <see cref="CalculateWithFingerings"/>.
    /// </summary>
    private static VerticalSkyline? OtherVoiceRestSupport(
        Staff staff, ArticulationItem script, Measure ownMeasure, MeasureLayout measureLayout,
        Func<Staff, ImmutableDictionary<RestShiftKey, double>> restShiftsOf)
    {
        var onset = LayoutUtilities.ItemOnset(ownMeasure, script.ItemIndex);
        var direction = script.IsAbove ? VerticalDirection.Up : VerticalDirection.Down;
        VerticalSkyline? support = null;
        ImmutableDictionary<RestShiftKey, double>? shifts = null;
        var zero = Semantics.Fraction.Zero;
        for (int o = 0; o < staff.Voices.Length; o++)
        {
            if (o == script.VoiceIndex)
                continue;
            var otherMeasures = staff.Voices[o].Measures;
            if (script.MeasureIndex >= otherMeasures.Length)
                continue;
            var others = otherMeasures[script.MeasureIndex].Items;
            var t = zero;
            for (int oi = 0; oi < others.Length; oi++)
            {
                var other = others[oi];
                var d = other.Duration;
                if (other is RestItem { IsSpacer: false, IsMultiMeasure: false, GraceTime: false } rest
                    && t <= onset && onset < t + d)
                {
                    shifts ??= restShiftsOf(staff);
                    double shift = shifts.TryGetValue(
                        new RestShiftKey(script.MeasureIndex, o, oi), out var s) ? s : 0.0;
                    int restValue = GlyphMetrics.NoteValueOf(rest.BaseDuration);
                    double restPosition =
                        ElementCoordinator.NeutralRestPosition(staff.Lines, restValue) + shift;
                    double restX = measureLayout.X + LayoutUtilities.GetItemXOffset(
                        otherMeasures, script.MeasureIndex, oi, measureLayout);
                    double restOriginUp = restPosition / 2.0;
                    var restGlyph = MusicGlyphs.Rest(restValue, restPosition, staff.Lines);
                    support ??= new VerticalSkyline(direction);
                    var (restUp, restDown) = TextOutlineSkylines.MusicGlyphProfile(
                        restGlyph, Rendering.SharedRenderer.FontSize * GrobFontSize.ScaleOf(rest, SizedGrob.Rest),
                        GrobFontSize.ProfileDesignOf(rest, SizedGrob.Rest));
                    var side = direction == VerticalDirection.Up ? restUp : restDown;
                    if (restUp.Count > 0 || restDown.Count > 0)
                        support.Merge(side, restX, restOriginUp);
                    else
                    {
                        var box = GlyphMetrics.GetRestSkylineBBox(rest, restValue,
                            ledgered: restGlyph is MusicGlyph.RestWholeLegerLine
                                or MusicGlyph.RestHalfLegerLine or MusicGlyph.RestDoubleWholeLegerLine);
                        support.MergeBox(restX + box.Left, restX + box.Right,
                            restOriginUp + box.Bottom, restOriginUp + box.Top);
                    }
                }
                t += d;
            }
        }
        return support;
    }

    /// <summary>
    /// One tie's drawn bow as a side-position support profile, in the script frame
    /// (staff-spaces about this staff's middle line, up-positive). The tie scorer hands
    /// its Y about the staff's TOP line (BowLayout's frame, <c>yUp = −yDevice</c>, no
    /// within-system offset since session 1116), so the door conversion is the half staff
    /// to the middle line and nothing else. The
    /// outline model is <see cref="SkylineBuilder.MergeBowOuterEdge"/>, the SAME core the
    /// staff skyline's bow reservation flattens (SkylineBuilder.SeedBowInk) — the support
    /// a script clears and the band the staff reserves come from one sandwich, not two.
    /// </summary>
    private static VerticalSkyline TieSupportSkyline(
        TieLayout t, double staffOffset, bool above)
    {
        var direction = above ? VerticalDirection.Up : VerticalDirection.Down;
        var sky = new VerticalSkyline(direction);
        _ = staffOffset;
        double dy = StaffMiddle;
        SkylineBuilder.MergeBowOuterEdge(
            sky, direction,
            t.StartX, t.StartYUp + dy,
            (t.Control1.X, t.Control1.Y + dy),
            (t.Control2.X, t.Control2.Y + dy),
            t.EndX, t.EndYUp + dy,
            0.5 * EngravingDefaults.SlurMidThickness,
            0.5 * EngravingDefaults.BowEndRounding);
        return sky;
    }

    /// <summary>
    /// Whether this mark is engraved as an above/below <c>Script</c> — the ones
    /// <see cref="Calculate"/> side-positions OUT of the staff, and so the ones a staff's
    /// own skyline has to reserve a band for.
    /// </summary>
    /// <remarks>
    /// The bend family and the breathing signs are placed by the early branches of
    /// <see cref="Calculate"/> — at the note's own height, and at the staff's line span — so
    /// none of them is side-positioned OUT of the staff the way a Script is. Stated once, here,
    /// because the per-staff skyline pass (<c>MultiStaffLayouter</c>) and the drawn pass must
    /// agree about WHICH marks are Scripts; the previous spelling of this list lived in a
    /// tab-only copy of the placement.
    /// LILYPOND-REF: lily/breathing-sign.cc:259-277 <c>offset_callback</c> — a BreathingSign's
    /// Y-offset is <c>inter * iv[d]</c> off the staff symbol's own <c>line_span</c>, not a
    /// side-position walk over supports.
    /// <para>
    /// ⚠️ A BREATH'S OWN INK ABOVE THAT LINE IS THEREFORE STILL RESERVED NOWHERE, and LilyPond
    /// does put it in the merged skyline — BreathingSign declares
    /// <c>outside-staff-interface</c> (scm/define-grobs.scm:725-731). A caesura is in the same
    /// branch here, and there the two engines group differently: LilyPond gives it a grob of
    /// its own that stacks the way a Script does (scm/define-grobs.scm:734-738
    /// <c>caesura-script-interface::before-line-breaking</c>). This list is the one the
    /// tab-only helper carried before 2026-08-04 and is kept as it was; whether either mark
    /// protrudes far enough to bind a gap is UNMEASURED, not argued.
    /// </para>
    /// </remarks>
    internal static bool IsSidePositionedScript(ArticulationType type) =>
        type is not (ArticulationType.Fall or ArticulationType.Doit
            or ArticulationType.Bend or ArticulationType.Scoop or ArticulationType.Plop
            or ArticulationType.Breath or ArticulationType.Caesura);

    /// <summary>
    /// True when <paramref name="script"/> is the only Script grob of its note — LilyPond's
    /// "no ScriptColumn, or one that holds no other script": the column is one per voice and
    /// moment (Script_column_engraver lives in the Voice) and holds both sides' scripts.
    /// </summary>
    /// <remarks>
    /// What counts is a grob with the script-interface: every mark <see cref="SlurAvoidanceOf"/>
    /// knows as a Script, less the thumb (a Fingering) and an editorial accidental (an
    /// AccidentalSuggestion, which the callback names and skips). A digit, a text, a chord
    /// diagram are in the column and are not scripts.
    /// LILYPOND-REF: scm/output-lib.scm:1893-1904 script-interface::calc-x-offset — any other
    ///   member of the script-column's scripts that has the script-interface and not the
    ///   accidental-suggestion-interface
    /// LILYPOND-REF: lily/script-column-engraver.cc:68-83 acknowledge_side_position,
    ///   process_acknowledged — a ScriptColumn is made of two side-positioned items or more
    /// </remarks>
    private static bool IsTheOnlyScriptOfItsNote(
        ImmutableArray<ArticulationItem> all, ArticulationItem script,
        ref Dictionary<(int, int, int, int), int>? scriptsOfNotes)
    {
        if (scriptsOfNotes is null)
        {
            scriptsOfNotes = new Dictionary<(int, int, int, int), int>();
            foreach (var a in all)
            {
                if (!IsScriptGrob(a))
                    continue;
                var key = (a.StaffIndex, a.VoiceIndex, a.MeasureIndex, a.ItemIndex);
                scriptsOfNotes[key] = scriptsOfNotes.GetValueOrDefault(key) + 1;
            }
        }
        return scriptsOfNotes.GetValueOrDefault(
            (script.StaffIndex, script.VoiceIndex, script.MeasureIndex, script.ItemIndex)) <= 1;
    }

    private static bool IsScriptGrob(ArticulationItem a) =>
        a.Type != ArticulationType.Thumb && !a.IsEditorialAccidental
        && SlurAvoidanceOf(a.Type) != SlurAvoid.Ignore;

    // LilyPond script-priority: lower = closer to the note. Only some scripts set
    // it explicitly; the rest use the Script grob default (0). These five arms are
    // ALL the declarations in scm/script.scm for types Lily# has a spelling for —
    // staccatissimo, portato, marcato and accent declare none and stay 0.
    // LILYPOND-REF: scm/script.scm; scm/define-grobs.scm Script.script-priority = 0.
    internal static int ScriptPriority(in ArticulationItem a)
        => ScriptPriority(a.AccidentalOfOrnament ?? a.Type);

    // The order of the types alone; ScriptPriority(in ArticulationItem) above is what the
    // column's walk asks, so an ornament's accidental stands with its ornament.
    internal static int ScriptPriority(ArticulationType type) => type switch
    {
        ArticulationType.Staccato => -100,
        ArticulationType.Tenuto => -50,
        ArticulationType.Flageolet => 50,
        ArticulationType.Trill => 150,
        ArticulationType.Fermata or ArticulationType.FermataShort
            or ArticulationType.FermataLong => 175,
        ArticulationType.UpBow or ArticulationType.DownBow => 180,
        // The THUMB is a fingering (session 949): New_fingering_engraver gives it 100 + d ×
        // its head's position, which for any head a staff carries lies between the flageolet's
        // 50 and the trill's 150 — so its slot in the walk is 100's. ⚠️ A thumb and a DIGIT on one
        // note tie at 100 + position, where LilyPond keeps acknowledgment order; unmeasured.
        // (lily/new-fingering-engraver.cc position_scripts, the "script-priority" it sets — the
        // same citation FingeringLayout.ColumnPriority carries.)
        ArticulationType.Thumb => 100,
        _ => 0,
    };

    /// <summary>
    /// Gets the staff position of a music item.
    /// </summary>
    private static int GetStaffPosition(MusicItem item) => item switch
    {
        NoteItem note => note.StaffPosition,
        ChordItem chord => chord.Notes.Length > 0
            ? (chord.Notes.Max(n => n.StaffPosition) + chord.Notes.Min(n => n.StaffPosition)) / 2
            : 4,
        _ => 0 // Default to middle line (StaffPosition 0 = B4 in treble clef)
    };

    /// <summary>The string and fret a tab staff draws <paramref name="item"/> on — the same
    /// call the renderer makes, with the same sounding shift (a chord's first note).</summary>
    internal static (int StringNumber, int Fret) TabFretOf(Staff tab, int[] tuning, MusicItem item)
    {
        int midi = item switch
        {
            NoteItem n => n.Midi,
            ChordItem c when c.Notes.Length > 0 => c.Notes[0].Midi,
            _ => 0,
        };
        int? preferred = item is NoteItem ni ? ni.StringNumber : null;
        return Tunings.CalculateFret(
            midi + Tunings.SoundingShift(tab.TabSourceClef, tab.Transposition), tuning, preferred ?? 0);
    }

    /// <summary>Half the advance of a fret digit at the score's fret em — half the box the tab
    /// reservation gives it (SkylineBuilder.AddTabStaffToSkylines).</summary>
    internal static double TabFretHalfWidth(ScoreTextMetrics fonts, int stringCount, int fret)
        => TabConstants.FretGlyphWidth(fonts, stringCount,
            fret.ToString(System.Globalization.CultureInfo.InvariantCulture),
            TabConstants.FretEm(fonts, stringCount)) / 2;

    /// <summary>Whether any staff of the score is a notation staff — one whose note heads
    /// stand AT the column, so the column's united ink left is the column itself.</summary>
    private static bool AnyNotationStaff(Dictionary<int, Staff>? staffByIndex)
    {
        if (staffByIndex == null)
            return false;
        foreach (var s in staffByIndex.Values)
            if (!s.IsTab)
                return true;
        return false;
    }

    /// <summary>
    /// The offset from the notehead's left edge (the item X) to its horizontal CENTRE —
    /// half its EXTENT. Picks the head glyph by note value (whole / half / black) so the
    /// script centres on the actual head.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/output-lib.scm:1906-1907 script-interface::calc-x-offset takes its
    ///   note-head-location from ly:self-alignment-interface::aligned-on-x-parent — the same
    ///   callback scm/define-grobs.scm:110 gives an AccidentalSuggestion outright.
    /// LILYPOND-REF: lily/self-alignment-interface.cc:116-160 aligned_on_parent — it reads the
    ///   X parent's EXTENT (the note column's, i.e. the head's box) and takes a
    ///   linear_combination of it, so what a script centres on is the head's extent centre
    ///   and never its advance.
    /// ⚠️ IT WAS THE ADVANCE (1.304000/2) UNTIL 2026-08-02, which put every script 0.000100
    /// left of LilyPond's — MEASURED by all three editorial.accidental.* ledger points at
    /// once, the same residual on three different glyphs, which is what said it was not the
    /// accidental's own box but this one.
    /// <para>
    /// A REST's column is the rest: a script on it centres on the rest glyph's extent.
    /// MEASURED (LilyPond 2.26.0, Lab sessions/p1352/marks k1, k4, k5): a fermata on a quarter
    /// rest centres 0.475 right of the column (the rest's 0.95 box), an accent on an eighth 0.5,
    /// a fermata on a half rest 0.75. Until session 1352 every one centred on a black head's
    /// 0.65 — and a fermata under a rest pushed off the staff, 0.175 right, let the rest's hook
    /// sink between its dot and its arc.
    /// </para>
    /// </remarks>
    private static double NoteheadHalfWidth(MusicItem item)
        => item is RestItem { IsMultiMeasure: false } rest
            ? GlyphMetrics.GetRestBBox(rest, GlyphMetrics.NoteValueOf(rest.BaseDuration)).CenterX
            : ScriptHeadBox(item).CenterX;

    /// <summary>
    /// The head a script centres on and clears: its OWN glyph's box, in the style it is drawn —
    /// LilyPond's support is the head's stencil (note-head.cc), and a slash head is ±1.05 tall
    /// and 1.72 wide where a plain one is ±0.545 and 1.18. Read as the plain head, an accent on
    /// a slash stood inside the slash's ink (owner's report 2026-10-12: <c>/4@accent</c>).
    /// </summary>
    private static GlyphMetrics.BBox ScriptHeadBox(MusicItem item)
        => GlyphMetrics.GetNoteheadBBox(
            // A grace head is set at the grace's NoteHead size (GrobFontSize), and its script
            // centres on and clears THAT head (session 916).
            item.GraceTime ? GrobFontSize.FontOf(item, SizedGrob.NoteHead) : GlyphMetrics.StaffHeadFont,
            ScriptHeadStyle(item), ScriptHeadNoteValue(item));

    /// <summary>
    /// Where the THUMB position sign's origin stands, Y-up about the staff middle: LilyPond's
    /// <c>\thumb</c> is <c>\finger \markup \scale (magstep 5) scripts.thumb</c>, a FINGERING, so it
    /// is placed by the fingering's rule (<see cref="FingeringEngraver"/>'s BuildLayouts) and not
    /// by a Script's: its ink clears the staff's ink, the heads' ink and a beamed stem by the
    /// Fingering's padding 0.5. The magstep 5 undoes the Fingering's font-size −5, so the sign is
    /// full size on a note and at the grace's −3 (Fingering −8) on a grace — the script step.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/script-init.ly thumb = \finger \markup \scale (magstep 5) \musicglyph "scripts.thumb".
    /// LILYPOND-REF: scm/define-grobs.scm Fingering — font-size −5, padding 0.5, add-stem-support only-if-beamed.
    /// MEASURED (2.26.0, Lab sessions/p948/thumb.ly; ledger thumb.*): `d16\thumb` stands above
    /// with its ink 0.5 over the staff's 2.05, though its stem is up; until session 948 it was a
    /// Script, below opposite the stem.
    /// ⚠️ A chord's thumb reads all the chord's heads, and a thumb does not stack with another
    /// script on its side (a fingering stands in the script column by its priority 100 + position;
    /// the walk here does not) — neither is measured.
    /// </remarks>
    private static double ThumbYUp(bool above, MusicItem item, NoteColumnLayout? beamedColumn,
        double scriptStep)
    {
        var ink = ThumbInkBox(scriptStep);
        double inkBottom = ink.Bottom, inkTop = ink.Top;
        double headInk = ScriptHeadBox(item).Top;
        double headsTop = double.NegativeInfinity, headsBottom = double.PositiveInfinity;
        foreach (int p in DotColumn.HeadPositions(item))
        {
            headsTop = Math.Max(headsTop, p * 0.5 + headInk);
            headsBottom = Math.Min(headsBottom, p * 0.5 - headInk);
        }
        double stemUpReach = double.NegativeInfinity, stemDownReach = double.PositiveInfinity;
        if (beamedColumn is { } col)
        {
            stemUpReach = EngravingDefaults.StaffMiddle - col.OutwardTipDeviceY(towardUp: true);
            stemDownReach = EngravingDefaults.StaffMiddle - col.OutwardTipDeviceY(towardUp: false);
        }
        return above
            ? Math.Max(Math.Max(FingeringEngraver.StaffInk, headsTop), stemUpReach)
                + FingeringEngraver.Padding - inkBottom
            : Math.Min(Math.Min(-FingeringEngraver.StaffInk, headsBottom), stemDownReach)
                - FingeringEngraver.Padding - inkTop;
    }

    /// <summary>
    /// The thumb sign's box about its origin at <paramref name="scriptStep"/> (0 on a note, a
    /// grace's −3) — read where LilyPond reads it: out of the design the Fingering's own
    /// font-size picks (−5, a grace's −8), scaled by the markup's magstep 5. The smaller
    /// design's top is 0.500176, the 20 design's 0.5 (ledger thumb.main.below,
    /// thumb.stack.upbow-over).
    /// </summary>
    /// <remarks>
    /// THE BOX IS THE THUMB'S PROFILE TOO, not its outline: Fingering declares no
    /// vertical-skylines, so LilyPond gives it the extent box (see FingeringScriptLayout) —
    /// `c''4\thumb\accent` stands 0.5 over the accent's stroke under the WHOLE box, 0.10
    /// higher than the circle's narrow stem would put it (ledger thumb.stack.over-accent).
    /// </remarks>
    private static GlyphMetrics.BBox ThumbInkBox(double scriptStep)
    {
        const double markupScale = 5.0;
        var box = MusicFont.Current.SizedAt(scriptStep - markupScale).Box(MusicGlyph.StringsThumbPosition);
        double scale = EmmentalerDesignSize.Magstep(markupScale);
        return new GlyphMetrics.BBox(box.Left * scale, box.Bottom * scale,
            box.Right * scale, box.Top * scale);
    }

    private static NoteheadStyle ScriptHeadStyle(MusicItem item) => item switch
    {
        NoteItem n => n.Notehead,
        ChordItem c => c.Notehead,
        _ => NoteheadStyle.Default,
    };

    /// <summary>
    /// Where a script glyph's ORIGIN stands relative to the point its box is centred on —
    /// minus the box's own X centre; 0 for a glyph the font gives no box, and for a string
    /// that is no single music glyph (a bend, a fret frame, a tab letter).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:3001-3007 Script — script-interface::calc-x-offset
    ///   with self-alignment-X CENTER, which centre the grob's X-EXTENT (its stencil's box) on
    ///   the parent, wherever the glyph's origin lies.
    /// Emmentaler draws every script about its origin (each box is −w … +w, so this is 0 and
    /// the page does not move); a SMuFL font draws them from the left (<c>bBoxSW</c> x = 0), and
    /// placed by the origin they stood half a width right of the head (Lab sessions/p869).
    /// </remarks>
    private static double OriginFromCentre(MusicGlyph? glyph, double fontSizeStep = 0.0)
        => glyph is { } g
           && (fontSizeStep == 0.0 ? MusicFont.Current.FullSize : MusicFont.Current.SizedAt(fontSizeStep))
               .Metrics(g).DesignBox is { } box ? -box.CenterX : 0.0;

    /// <inheritdoc cref="OriginFromCentre(MusicGlyph?, double)"/>
    private static double OriginFromCentre(string glyph, double fontSizeStep = 0.0)
        => glyph.Length == 1 ? OriginFromCentre(MusicFont.Current.GlyphOf(glyph[0]), fontSizeStep) : 0.0;

    /// <summary>The note value whose head a script centres on — one home for its X and
    /// for the head's range in <see cref="HeadRangeAboutScript"/>.</summary>
    private static int ScriptHeadNoteValue(MusicItem item) => item switch
    {
        NoteItem n => n.BaseDuration.Numerator == 1 ? n.BaseDuration.Denominator : 1,
        ChordItem c => c.BaseDuration.Numerator == 1 ? c.BaseDuration.Denominator : 1,
        _ => 4
    };

    /// <summary>
    /// Determines stem direction from the item.
    /// </summary>
    private static bool GetStemUp(MusicItem item, int staffPosition) => item switch
    {
        NoteItem note => note.StemUp,
        ChordItem chord => chord.StemUp,
        _ => staffPosition < 0 // Default: stem up for notes below middle line
    };


    // ---- TAB technique letters (H / P / T, and the pluck letters) --------------------
    //
    // ⚠️ THESE ARE TEXT, AND A TEXT BASELINE IS NOT A BOX CENTRE. Until 2026-08-28 the
    // letters fell to the generic half-space fallback below — a symmetric
    // (-0.5, -0.5, 0.5, 0.5) box around the anchor — while SharedRenderer.DrawOverlays
    // anchors the letter's BASELINE at that same anchor and its ink rises 1.083 ss above
    // it (TeX Gyre Schola's cap height 0.7220 em at the drawn size 1.5). A symmetric box
    // mirrors to itself, so the mistake was invisible for the ABOVE side, where the ink
    // grows AWAY from the note; on the BELOW side it grew straight INTO the notehead —
    // reported 2026-08-28 as "the T of @tap overlaps the note". Measured on `c4@tap`:
    // the letter's baseline sat 0.70 under the head's ink bottom, so its top landed
    // 1.083 - 0.70 = 0.383 ss INSIDE the head, and the reserved band was half a space
    // BELOW where anything was drawn.
    //
    // ⚠️ AND THE BOX MUST NOT BE MIRRORED BY DIRECTION. Every other script in this file
    // has an above form and a below form because the GLYPH is mirrored; a letter is
    // drawn the same way up on both sides, so its ink is 0 .. +cap in both. That is why
    // GetGlyphBBox's (type, isAbove) shape cannot express it and this is asked per item.
    //
    // ⚠️ NO LILYPOND-REF, ON PURPOSE. LilyPond has no grob for these — a player writes
    // them as markup — so there is no LP geometry to port and no ledger point can observe
    // them. What replaces the ledger here is an IDENTITY: the box the layout reserves IS
    // the ink the renderer draws, because both come from this one home. The nets in
    // TabTechniqueLetterTests assert exactly that, and would have caught the defect.

    /// <summary>The size the TAB technique letters are SET IN — one home for the layout
    /// and the draw, which must measure and draw at the same size or the reservation is
    /// not the ink.</summary>
    internal const double TabTechniqueFontSize = 1.5;

    /// <summary>…and the style, for the same reason.</summary>
    internal const FontStyle TabTechniqueFontStyle = FontStyle.Italic;

    /// <summary>The letters' em for THIS score: <see cref="TabTechniqueFontSize"/> unless the
    /// score's <c>fonts { }</c> wrote a <c>step</c> or <c>size</c> for <c>tabTechnique</c> (or
    /// <c>numbers</c>). The ink box below and the draw both read it.</summary>
    internal static double TabTechniqueEm(ScoreTextMetrics fonts)
        => fonts.Size(TextRole.TabTechnique, TabTechniqueFontSize);

    /// <summary>The letters' weight and slant: <see cref="TabTechniqueFontStyle"/> unless the
    /// score wrote a style.</summary>
    internal static FontStyle TabTechniqueStyle(ScoreTextMetrics fonts)
        => fonts.Style(TextRole.TabTechnique, TabTechniqueFontStyle);

    /// <summary>The letter this script prints, or null when it is not one of the TAB
    /// technique marks.</summary>
    internal static string? TabTechniqueLetterOf(ArticulationItem a)
        => a.Type == ArticulationType.Pluck ? a.PluckLetter : TabTechniqueLetterOf(a.Type);

    /// <summary>The letter a technique TYPE prints — H, P, T — or null for any other type
    /// (a pluck's letter is on the item, not the type). ONE home for the letters: the page
    /// draws them from here and the LilyPond twin writes them from here
    /// (<c>LilyPondExporter.MapArticulation</c>).</summary>
    internal static string? TabTechniqueLetterOf(ArticulationType type) => type switch
    {
        ArticulationType.HammerOn => "H",
        ArticulationType.PullOff => "P",
        ArticulationType.Tap => "T",
        _ => null
    };

    /// <summary>The guitar bend-up's curve: its reach right and its rise from the note, and the
    /// arrowhead's half width — the one home the draw (SharedRenderer.DrawGuitarBend) and the
    /// ink box below read. LILYSHARP-OWN, as the device is.</summary>
    internal const double GuitarBendReach = 1.6, GuitarBendRise = 2.6, GuitarBendHeadHalfWidth = 0.32,
        GuitarBendLabelGap = 0.35;

    /// <summary>A bend-up's amount as a guitarist reads it: ½, full, 1½, 2, …</summary>
    internal static string GuitarBendLabel(int semitones) => semitones switch
    {
        1 => "½",
        2 => "full",
        _ => (semitones % 2 == 0) ? (semitones / 2).ToString() : $"{semitones / 2}½",
    };

    /// <summary>
    /// The bend-up's ink about its anchor (the curve's start, Y-up): the curve and arrowhead
    /// up to the rise, and the amount centred over the arrowhead's tip — so that what stands
    /// above the staff (a section name, a tempo) clears it.
    /// </summary>
    /// <remarks>Let back within the note (<see cref="BendRelease.WithinTheNote"/>), the box runs
    /// on by a second reach: the curve down and its arrow head.</remarks>
    internal static GlyphMetrics.BBox GuitarBendInkBox(ScoreTextMetrics fonts, int semitones, BendRelease release)
    {
        var up = GuitarBendInkBox(fonts, semitones);
        return release == BendRelease.WithinTheNote
            ? new GlyphMetrics.BBox(up.Left, up.Bottom,
                System.Math.Max(up.Right, 2 * GuitarBendReach + GuitarBendHeadHalfWidth + 0.08), up.Top)
            : up;
    }

    /// <summary>How far before its note a release may reach back to the bend it lets go: past
    /// this the bend is not this system's neighbour and the arrow is drawn on its own.</summary>
    internal const double GuitarBendReleaseMaxSpan = 30.0;

    /// <summary>
    /// The bend-up's ink about its anchor (the curve's start, Y-up): the curve and arrowhead
    /// up to the rise, and the amount centred over the arrowhead's tip — so that what stands
    /// above the staff (a section name, a tempo) clears it.
    /// </summary>
    internal static GlyphMetrics.BBox GuitarBendInkBox(ScoreTextMetrics fonts, int semitones)
    {
        string label = GuitarBendLabel(semitones);
        double em = fonts.Size(TextRole.Bend, Rendering.SharedRenderer.BendLabelEm);
        var style = fonts.Style(TextRole.Bend, FontStyle.Italic);
        var ink = fonts.Ink(label, em, TextRole.Bend, style);
        double half = fonts.Advance(label, em, TextRole.Bend, style) / 2.0;
        const double stroke = 0.08;
        return new GlyphMetrics.BBox(-stroke,
            -stroke,
            GuitarBendReach + System.Math.Max(GuitarBendHeadHalfWidth + stroke, half),
            GuitarBendRise + GuitarBendLabelGap + ink.Top);
    }

    /// <summary>
    /// The drawn letter's own ink box about its BASELINE, Y-up — the anchor the renderer
    /// uses. Centred in X because the draw anchors the text at its middle.
    /// </summary>
    internal static GlyphMetrics.BBox TabTechniqueInkBox(ScoreTextMetrics fonts, string letter)
    {
        var ink = fonts.Ink(letter, TabTechniqueEm(fonts), TextRole.TabTechnique,
                            TabTechniqueStyle(fonts));
        double halfWidth = fonts.Advance(letter, TabTechniqueEm(fonts), TextRole.TabTechnique,
                                         TabTechniqueStyle(fonts)) / 2.0;
        return new GlyphMetrics.BBox(-halfWidth, ink.Bottom, halfWidth, ink.Top);
    }

    /// <summary>
    /// Gets the glyph bounding box for an articulation type.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: mf/feta-scripts.mf set_char_box() for each script glyph
    /// </remarks>
    private static GlyphMetrics.BBox GetGlyphBBox(ArticulationType type, bool isAbove = true)
    {
        if (IsEditorialType(type))
        {
            // The accidental's ink box (anchored at the left baseline) AT ITS OWN SIZE:
            // read from the font font-size −2 selects, so nothing is scaled here.
            return GlyphMetrics.GetAccidentalBBox(
                EditorialFont, ArticulationItem.AccidentalKindFor(type));
        }

        return type switch
        {
            ArticulationType.Staccato => MusicFont.Current.FullSize.Box(MusicGlyph.ArticStaccatoAbove),
            ArticulationType.Accent => MusicFont.Current.FullSize.Box(MusicGlyph.ArticAccentAbove),
            ArticulationType.Tenuto => MusicFont.Current.FullSize.Box(MusicGlyph.ArticTenutoAbove),
            // Portato (tenuto line + staccato dot): the glyph's box is a hand row of the font
            // (EmmentalerMusicFont.HandMeasured.Portato — its near edge toward the note is the
            // line's half-thickness, not the generic fallback's 0.5); the short and long
            // fermatas read the fermata's row (both stand-ins are the font's, no longer a rule
            // here).
            ArticulationType.Portato
                or ArticulationType.Fermata or ArticulationType.FermataShort or ArticulationType.FermataLong
                => MusicFont.Current.FullSize.Box(ArticulationItem.GlyphOf(type, isAbove)!.Value),
            ArticulationType.Marcato => isAbove
                ? MusicFont.Current.FullSize.Box(MusicGlyph.ArticMarcatoAbove) : MusicFont.Current.FullSize.Box(MusicGlyph.ArticMarcatoBelow),
            ArticulationType.Staccatissimo => isAbove
                ? MusicFont.Current.FullSize.Box(MusicGlyph.ArticStaccatissimoAbove) : MusicFont.Current.FullSize.Box(MusicGlyph.ArticStaccatissimoBelow),
            ArticulationType.UpBow => isAbove
                ? MusicFont.Current.FullSize.Box(MusicGlyph.StringsUpBow) : MusicFont.Current.FullSize.Box(MusicGlyph.StringsUpBowTurned),
            ArticulationType.DownBow => isAbove
                ? MusicFont.Current.FullSize.Box(MusicGlyph.StringsDownBow) : MusicFont.Current.FullSize.Box(MusicGlyph.StringsDownBowTurned),
            ArticulationType.Flageolet => MusicFont.Current.FullSize.Box(MusicGlyph.StringsHarmonic),
            // The thumb's own box (−0.8 … 0.5, LilyPond's Fingering extent; session 948).
            ArticulationType.Thumb => MusicFont.Current.FullSize.Box(MusicGlyph.StringsThumbPosition),
            // Chord diagram: anchored at the grid bottom; a six-string one at the default size
            // (the instance's own box, spec and score size, is FrameBox).
            ArticulationType.FretFrame => FretFrameGeometry.Box(null, ScoreTextMetrics.Bundled),
            // The font's box, Y-extent (−0.5334 . 0.8000) = LilyPond's own grob extent
            // (after-line-breaking dump, articulation-snappizzicato book). It used to
            // fall to the half-space fallback below while the renderer drew primitives
            // reaching 1.85 ss — three different answers for one glyph.
            ArticulationType.SnapPizz => MusicFont.Current.FullSize.Box(MusicGlyph.PluckedSnapPizzicatoAbove),
            // The trill's REAL font box: its origin is the ink BOTTOM (Bottom 0.000),
            // not the centre the ornament fallback assumes. The near extent this feeds
            // is what seats the trill: with the fallback's −0.5 the ①-clamp parked it
            // at 2.75; the real box lands 2.25 → the ②-refpoint floor lifts it to
            // 2.30, LilyPond's page exactly (probe-script-y: LP origin 2.30 = Δ0.45
            // of the articulations book closed).
            ArticulationType.Trill => MusicFont.Current.FullSize.Box(MusicGlyph.OrnamentTrill),
            _ => new GlyphMetrics.BBox(-0.5, -0.5, 0.5, 0.5) // fallback for the ornament family
        };
    }

    /// <summary>
    /// True for the glyph of an editorial (suggestion) accidental — the only accidental a
    /// script layout carries. Its profile is its BOX, not its outline: the AccidentalSuggestion
    /// declares no vertical-skylines, so it takes the grob default, skylines from its extents.
    /// MEASURED (2.26.0, Lab sessions/p928/ed y2.ly): the sharp, the natural and the flat all
    /// stand with their box bottom exactly outside-staff-padding 0.46 over the staff's ink.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/grob.cc Grob::Grob — an unset vertical-skylines becomes
    ///   simple_vertical_skylines_from_extents.
    /// </remarks>
    private static bool IsSuggestionGlyph(MusicGlyph glyph) => glyph
        is MusicGlyph.AccidentalSharp or MusicGlyph.AccidentalFlat or MusicGlyph.AccidentalNatural
        or MusicGlyph.AccidentalDoubleSharp or MusicGlyph.AccidentalDoubleFlat;

    /// <summary>
    /// True for the THUMB sign: LilyPond's \thumb is a Fingering, which declares no
    /// vertical-skylines, so its profile is its EXTENT BOX (ThumbInkBox) and not the glyph's
    /// outline — the rule <see cref="FingeringScriptLayout"/> applies to a digit. Measured
    /// (2.26.0, ledger thumb.stack.over-accent / fermata-over): the circle's narrow stem would
    /// let it sink 0.10 into an accent's slope, and a fermata reads its box's top.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/grob.cc simple_vertical_skylines_from_extents_proc.
    /// </remarks>
    private static bool IsBoxProfileGlyph(MusicGlyph glyph) => glyph == MusicGlyph.StringsThumbPosition;

    /// <summary>Editorial (suggestion) accidental types.</summary>
    private static bool IsEditorialType(ArticulationType type) => type
        is ArticulationType.EditorialSharp or ArticulationType.EditorialFlat
        or ArticulationType.EditorialNatural or ArticulationType.EditorialDoubleSharp
        or ArticulationType.EditorialDoubleFlat;

    /// <summary>
    /// THE Script grob's vertical-skyline pair: the drawn glyph's real OUTLINE, anchored at
    /// the layout's own (X, <paramref name="anchorY"/>) in the caller's Y-up frame. ONE home
    /// for every consumer — the occupancy a script seeds, and the profile a script that
    /// declares a priority is placed with — because LilyPond hands the SAME
    /// <c>vertical-skylines</c> to <c>avoid_outside_staff_collisions</c> and to
    /// <c>all_v_skylines</c> (HANDOFF §5.2.1②; the trill paid for two spellings of one
    /// grob's profile in session 39).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/define-grobs.scm:3006 Script
    ///   <c>vertical-skylines = grob::always-vertical-skylines-from-stencil</c> — so the
    ///   profile is the glyph's outline, not its designed box. It MATTERS pointwise: the
    ///   ufermata's underside is -0.076 at the centre where the dot hangs but rises past
    ///   +1.0 under the arch, so a thin stem tucks INTO the arch where a flat box would be
    ///   pushed clear of it (ledger script.stem-support.staff-to-ink-bottom = the drawn tip
    ///   + the script's own 0.40, with no collision move at all).
    /// LILYPOND-REF: lily/stencil-integral.cc:535-563 add_named_glyph_segments — the walk
    ///   TextOutlineSkylines.PlaceMusicGlyph reproduces.
    /// <para>
    /// Falls back to the designed ink box when there is no single music glyph to walk: the
    /// sentinel "glyphs" (bends, fret frames, TAB technique letters, snap pizzicato) and the
    /// staff-local tab array, which carries no glyph string at all.
    /// </para>
    /// </remarks>
    /// <param name="a">The script whose profile this is.</param>
    /// <param name="anchorY">The glyph origin's Y in the caller's Y-up frame.</param>
    /// <param name="magnification">The size the STAFF is engraved at (an ossia's
    /// magstep(-3), 1.0 otherwise). LilyPond scales a glyph's whole metric by the context
    /// magnification — LILYPOND-REF: lily/modified-font-metric.cc:62-68 get_indexed_char_dimensions,
    /// which takes the original font's box and does <c>b.scale (magnification_)</c> — so it
    /// rides the font size the OUTLINE is walked at. It does NOT ride the horizon padding:
    /// that is a declared property LilyPond pads with as it stands (see ScriptSkylines).
    /// ⚠️ Only <c>SkylineBuilder</c> passes a magnification today; the below stacker's seed
    /// and the system skyline read a script full-size, exactly as the box spellings they
    /// replaced did. An ossia staff carrying a script UNDER a mover is the regime that would
    /// see the difference, and no fixture and no ledger point reaches it.
    /// ⚠️ The optical DESIGN is still the one this grob's own font-size step selects: an
    /// ossia is <c>fontSize = #-3</c> in LilyPond and would select the 14, which is a
    /// separate island — the box spelling this replaced scaled the 20 the same way.</param>
    /// <summary>
    /// ONE side of <see cref="ScriptSkylines"/>'s pair — the side the caller is about to
    /// measure with.
    /// </summary>
    /// <remarks>
    /// ⚠️ MEASURED, and it is why this exists: every consumer of the pair uses exactly one of
    /// its two skylines (a script is measured against what is on its own side), so half of
    /// every placement was allocated and dropped. Placing one side is the same skyline as
    /// placing both and taking one — the two directions are resolved independently, from
    /// separate cached profiles, and neither reads the other.
    /// <para>
    /// ⚠️ THE PROFILE CARRIES THE GROB'S OWN skyline-horizontal-padding AND NOTHING ELSE. Until
    /// session 954 a consumer could ask for its horizon-padding to be folded in here too
    /// (an `extraPad`, cached per glyph), on the reading that padding the moving grob is the
    /// same distance as padding its supports; it is not — Skyline::padded is a shelf at each
    /// building's end height, not a Minkowski sum — and LilyPond pads the SUPPORTS. The
    /// consumer now spends its horizon-padding on the support side, through
    /// <see cref="VerticalSkyline.Distance(VerticalSkyline, double)"/> (the chain in
    /// <see cref="Calculate"/> has the measurement).
    /// </para>
    /// </remarks>
    internal static VerticalSkyline ScriptSkyline(
        in ArticulationLayout a, double anchorY, VerticalDirection direction,
        double magnification = 1.0)
    {
        bool up = direction == VerticalDirection.Up;
        // The layout carries the font's CHARACTER (ArticulationItem.GetGlyph); the font gives
        // the glyph back, and the outline is asked by the glyph.
        if (a.Glyph.Length == 1 && MusicFont.Current.GlyphOf(a.Glyph[0]) is { } glyph
            && !IsSuggestionGlyph(glyph) && !IsBoxProfileGlyph(glyph))
        {
            var placed = TextOutlineSkylines.PlaceMusicGlyphSide(
                glyph, WalkSize(a, magnification), a.X, anchorY, direction,
                MusicFont.Current.DesignAt(a.FontSizeStep).Rounded,
                a.SkylineHorizontalPadding);
            if (placed != null)
                return placed;
        }
        var (bUp, bDown) = FallbackBoxSkylines(a, anchorY, magnification);
        return up ? bUp : bDown;
    }

    internal static (VerticalSkyline Up, VerticalSkyline Down) ScriptSkylines(
        in ArticulationLayout a, double anchorY, double magnification = 1.0)
    {
        if (a.Glyph.Length == 1 && MusicFont.Current.GlyphOf(a.Glyph[0]) is { } glyph
            && !IsSuggestionGlyph(glyph) && !IsBoxProfileGlyph(glyph))
        {
            var (up, down) = TextOutlineSkylines.PlaceMusicGlyph(
                glyph, WalkSize(a, magnification), a.X, anchorY,
                MusicFont.Current.DesignAt(a.FontSizeStep).Rounded,
                a.SkylineHorizontalPadding);
            if (!up.IsEmpty || !down.IsEmpty)
                return (up, down);
        }
        return FallbackBoxSkylines(a, anchorY, magnification);
    }

    /// <summary>
    /// Places the scripts written on an <c>R</c> — LilyPond's MultiMeasureRestScript, a grob of
    /// its own — once the rests are laid out: X centred on the rest spanner (the symbol stands at
    /// the bar's centre, so the fermata stands over the rest, not over the bar's column), Y sided
    /// off the rest and its count number with the script's own padding, floored by its
    /// staff-padding, and the outside-staff clearance of the number at the grob's own padding, 0.
    /// The same chain as <see cref="DynamicEngraver.PlaceOnMultiMeasureRests"/>'s for the text.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/multi-measure-rest-engraver.cc:133-147 initialize_grobs — one
    ///   MultiMeasureRestScript per articulation event, its properties from script.scm
    ///   (make_script_from_event: the fermata's padding 0.40); :169-189 Side_position_interface::add_support —
    ///   the UP grobs are stacked, each a side support of the next (the count number, text_[0],
    ///   first), and every one has the rest as support and as X and Y parent.
    /// LILYPOND-REF: scm/define-grobs.scm:2450-2463 MultiMeasureRestScript — X-offset aligned-on-x-parent
    ///   with parent-alignment-X and self-alignment-X CENTER (centred on the rest's stencil),
    ///   Y-offset side-position-interface::y-aligned-side, staff-padding 0.25.
    /// LILYPOND-REF: lily/multi-measure-rest.cc:66-85 print — the symbol is centred in bar_width,
    ///   so the spanner's X centre is the bar's (SharedRenderer.DrawChurchRest's cx).
    /// LILYPOND-REF: lily/side-position-interface.cc:217-220,323-330 include_staff — the staff
    ///   symbol is a support when staff-padding is a number; :433-452 Side_position_interface::aligned_side
    ///   — the staff-padding floor from the refpoint.
    /// LILYPOND-REF: lily/axis-group-interface.cc:745-750,798-800 avoid_outside_staff_collisions — the
    ///   outside-staff pass clears the number's ink by the grob's own outside-staff-padding (0 here).
    /// MEASURED (LilyPond 2.26.0, scratch/R-fermata.ly, 2026-10-03): <c>R1-\fermata</c> puts the
    ///   fermata's origin on the whole rest's centre to four decimals (27.8567 both) and 2.526
    ///   over the staff middle — the staff ink 2.05 + padding 0.40 + the glyph's 0.076 below its
    ///   origin. Until 2026-10-03 the fermata stood at the bar's column, 1.5 left of the rest
    ///   (owner's report, scratch/R-fermata.lys).
    /// </remarks>
    internal static ImmutableArray<ArticulationLayout> PlaceOnMultiMeasureRests(
        ImmutableArray<ArticulationLayout> layouts, ImmutableArray<MultiMeasureRestLayout> rests,
        ImmutableArray<ArticulationItem> articulations)
    {
        if (layouts.IsDefaultOrEmpty || rests.IsDefaultOrEmpty)
            return layouts;
        ImmutableArray<ArticulationLayout>.Builder? placed = null;
        for (int i = 0; i < layouts.Length; i++)
        {
            var a = layouts[i];
            if (!a.OnMultiMeasureRest)
                continue;
            // The staff's rest that opens at the script's bar — the counted one when voices share it.
            MultiMeasureRestLayout? found = null;
            foreach (var r in rests)
                if (r.StartMeasureIndex == a.MeasureIndex && (r.StaffIndex == a.StaffIndex || r.StaffIndex < 0)
                    && (found is null || (r.DrawsCount && !found.Value.DrawsCount)))
                    found = r;
            if (found is not { } rest)
                continue;
            var type = a.SourceIndex >= 0 && a.SourceIndex < articulations.Length
                ? articulations[a.SourceIndex].Type : ArticulationType.Fermata;

            double cx = (rest.StartX + rest.EndX) / 2.0;
            double dir = a.IsAbove ? 1.0 : -1.0;
            var centred = a with { X = cx + OriginFromCentre(a.Glyph) };
            // The side facing the supports: the script's outline placed with its origin at 0.
            var mine = ScriptSkyline(centred, 0.0, a.IsAbove ? VerticalDirection.Down : VerticalDirection.Up);
            // The staff floor and the staff-padding floor are the rest's own staff's extent.
            var (floorUp, floorDown) = DynamicEngraver.StaffFloorSupport(rest.StaffLines);
            // The count number is the first UP grob of the stack, so an UP script's support.
            VerticalSkyline? numberSky = null;
            if (rest.MeasureCount > 1 && rest.DrawsCount && dir > 0)
            {
                var nb = MultiMeasureRestEngraver.NumberInkBox(rest.MeasureCount, cx,
                    DynamicEngraver.StaffExtentToward(1.0, rest.StaffLines));
                numberSky = VerticalSkyline.FromBox(nb.Left, nb.Right, nb.Bottom, nb.Top, VerticalDirection.Up);
                floorUp.Merge(numberSky);
            }
            // aligned_side: the supports' distance, the padding, then the staff-padding floor.
            double off = dir * (dir > 0 ? mine.Distance(floorUp) : mine.Distance(floorDown));
            off += dir * ArticulationSpacing.VerticalPadding(type);
            off += dir * Math.Max(DynamicEngraver.StaffExtentToward(dir, rest.StaffLines)
                + ArticulationSpacing.StaffPadding(type) - dir * off, 0.0);
            // The outside-staff pass: clear the number's INK by the grob's own padding (0).
            if (numberSky != null)
                off = Math.Max(off, mine.Distance(numberSky, OutsideStaffStacker.OutsideStaffHorizontalPadding)
                                    + MmrScriptOutsideStaffPadding);
            (placed ??= layouts.ToBuilder())[i] = centred with
            {
                YUp = off,
                OutsideStaffPriority = MmrScriptOutsideStaffPriority,
            };
        }
        return placed?.MoveToImmutable() ?? layouts;
    }

    /// <summary>The MultiMeasureRestScript's declared outside-staff-priority (a Script's fermata
    /// declares 75) and outside-staff-padding (a Script takes the 0.46 default).</summary>
    /// <remarks>LILYPOND-REF: scm/define-grobs.scm:2453-2454 MultiMeasureRestScript outside-staff-padding 0, outside-staff-priority 40.</remarks>
    internal const double MmrScriptOutsideStaffPriority = 40.0;
    internal const double MmrScriptOutsideStaffPadding = 0.0;

    /// <summary>
    /// The same profile merged straight into <paramref name="target"/> at this script's
    /// (X, <paramref name="anchorY"/>), with no placed copy of its own — for the skyline
    /// BUILDERS, which merge and discard.
    /// </summary>
    /// <remarks>
    /// ⚠️ MEASURED, and it is why this overload exists rather than the caller taking
    /// <see cref="ScriptSkylines"/>'s pair: on a 512-script page a full layout allocated
    /// 295 MB against the box spelling's 139 MB when every consumer placed, padded and
    /// re-resolved its own copy. With the padded profile cached per (glyph, size, design,
    /// pad) and merged through <see cref="VerticalSkyline.Merge(IReadOnlyList{SkylineBuilding},
    /// double, double)"/>, the same page allocates within a per-cent of the box. The
    /// accidental island paid this exact tax first — see that Merge overload's remark.
    /// </remarks>
    // ⚠️ THE READS HERE ARE A MEMO KEY: PagingAugmentProgram stores a script step's key as
    // exactly the fields this method (and its FallbackBoxSkylines path) reads — Glyph,
    // FontSizeStep, SkylineHorizontalPadding, X, Ink, plus anchorY. Reading a new field of
    // <paramref name="a"/> here without adding it to that key makes the paging memo stale.
    internal static void MergeScriptProfile(
        VerticalSkyline target, in ArticulationLayout a, double anchorY,
        double magnification = 1.0)
    {
        bool up = target.Direction == VerticalDirection.Up;
        if (a.Glyph.Length == 1 && MusicFont.Current.GlyphOf(a.Glyph[0]) is { } glyph)
        {
            var profile = TextOutlineSkylines.MusicGlyphProfile(
                glyph, WalkSize(a, magnification),
                MusicFont.Current.DesignAt(a.FontSizeStep).Rounded,
                a.SkylineHorizontalPadding);
            var resolved = up ? profile.Up : profile.Down;
            if (resolved.Count > 0)
            {
                target.Merge(resolved, a.X, anchorY);
                return;
            }
        }
        var (boxUp, boxDown) = FallbackBoxSkylines(a, anchorY, magnification);
        target.Merge(up ? boxUp : boxDown);
    }

    /// <summary>The size the glyph's outline is walked at: what the renderer draws with
    /// (<c>SharedRenderer.FontSize</c> × this grob's magstep), times the staff's own
    /// magnification. The flattening happens at the transformed size, which is why the size
    /// is in the profile cache key.</summary>
    private static double WalkSize(in ArticulationLayout a, double magnification)
        => SharedRenderer.FontSize * EmmentalerDesignSize.Magstep(a.FontSizeStep) * magnification;

    /// <summary>
    /// The designed ink box, padded like any other profile — the fallback for the sentinel
    /// "glyphs" that have no single music character to walk (bends, fret frames, TAB
    /// technique letters, snap pizzicato) and the staff-local tab array.
    /// </summary>
    private static (VerticalSkyline Up, VerticalSkyline Down) FallbackBoxSkylines(
        in ArticulationLayout a, double anchorY, double magnification)
    {
        var (rawUp, rawDown) = RawScriptSkylines(a, anchorY, magnification);
        // THE PROFILE IS THE PADDED ONE. LilyPond does not hand anybody the bare outline: the
        // `vertical-skylines` property every consumer reads is the stencil's skyline PADDED
        // along the horizon by this script's own declaration.
        // LILYPOND-REF: lily/stencil-integral.cc:881-893 Grob::vertical_skylines_from_stencil
        //   — skylines_from_stencil(...) then p.pad (skyline-horizontal-padding).
        // ⚠️ MEASURED, and it is the difference between a right and a wrong obstacle: dumped
        // out of LilyPond for a staccato (audit/lp-geometry probes/dynamic-support.ly, DSK),
        // the stencil skyline is a polygon (±0.2 . 0) reaching 0.2 deep at ONE point, while
        // the property reads 0.2 flat across ±0.1 and runs out to ±0.4 — Skyline::padded's
        // flat-then-45°-sloped extension, corner for corner. Reading the bare outline put a
        // dynamic under a dot 0.12 too close; the marcato, which declares no padding, was
        // right either way.
        // ⚠️ The DECLARED number, not scaled by the staff's magnification: LilyPond hands
        // `p.pad` the property value as it stands, so a magnified staff pads its (smaller)
        // script by the same 0.10 a full-size one does. Scaling it here was this port's own
        // invention for one revision — the source says otherwise and so does the behaviour.
        // ⚠️ Padded AFTER placement where LilyPond pads the grob-local skyline: horizon
        // padding is a horizontal operation on buildings and commutes with the translation,
        // so the two orders agree.
        double pad = a.SkylineHorizontalPadding;
        return pad > 0.0 ? (rawUp.Padded(pad), rawDown.Padded(pad)) : (rawUp, rawDown);
    }

    /// <summary>The unpadded designed box. Nothing outside
    /// <see cref="FallbackBoxSkylines"/> should read this: LilyPond has no consumer of an
    /// unpadded profile.</summary>
    private static (VerticalSkyline Up, VerticalSkyline Down) RawScriptSkylines(
        in ArticulationLayout a, double anchorY, double magnification)
    {
        var box = a.Ink;
        double l = a.X + box.Left * magnification, r = a.X + box.Right * magnification;
        double b = anchorY + box.Bottom * magnification, t = anchorY + box.Top * magnification;
        return (VerticalSkyline.FromBox(l, r, b, t, VerticalDirection.Up),
                VerticalSkyline.FromBox(l, r, b, t, VerticalDirection.Down));
    }

    // The portato over a tremolo's strokes (ArticulationItem.TremoloStrokes; owner's decision
    // 2026-11-20, Calamo request 33): one dot a stroke in a row, an arc over them. LILYSHARP-OWN —
    // LilyPond has no such script; the proportions are the print's (Kücken Op.47-3 bar 73, Fr.
    // Kistner 1711) and the hand-drawn markup of Calamo's repro: dots a little more than a dot
    // apart, the arc's ends just past the outer dots, its crown about half a space over them.
    /// <summary>Centre to centre of two dots of the row.</summary>
    internal const double StrokeDotPitch = 0.6;
    /// <summary>How far the arc's ends reach past the outer dots' centres.</summary>
    internal const double StrokeArcOverhang = 0.35;
    /// <summary>From the dots' tops to the arc's ends.</summary>
    internal const double StrokeArcGap = 0.25;
    /// <summary>The arc's control points over its ends (the crown is ¾ of it).</summary>
    internal const double StrokeArcRise = 0.6;
    /// <summary>The arc's thickness at its crown (a slur's middle, about).</summary>
    internal const double StrokeArcThickness = 0.11;

    /// <summary>The augmentation dot's half height, the row's dots' radius.</summary>
    internal static double StrokeDotRadius
        => (MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot).Top
            - MusicFont.Current.FullSize.Box(MusicGlyph.AugmentationDot).Bottom) / 2.0;

    /// <summary>
    /// The box of a portato over <paramref name="strokes"/> strokes about its anchor — the
    /// dots' centre line, the row's middle — Y-up: the dots at the near side, the arc beyond
    /// them (over them above the note, under them below it).
    /// </summary>
    internal static GlyphMetrics.BBox PortatoStrokesBox(int strokes, bool isAbove)
    {
        double r = StrokeDotRadius;
        double half = (strokes - 1) * StrokeDotPitch / 2.0 + StrokeArcOverhang;
        double far = r + StrokeArcGap + 0.75 * StrokeArcRise + StrokeArcThickness;
        return isAbove
            ? new GlyphMetrics.BBox(-half, -r, half, far)
            : new GlyphMetrics.BBox(-half, -far, half, r);
    }

    /// <summary>Real ink box of a chord diagram, anchored at the GRID BOTTOM centre, at the
    /// score's size — the drawing's own dimensions (<see cref="FretFrameGeometry.Box"/>).</summary>
    private static GlyphMetrics.BBox FrameBox(string? spec, ScoreTextMetrics fonts)
        => FretFrameGeometry.Box(spec, fonts);

    /// <summary>
    /// Whether this placed script is the chord diagram an <c>@chord</c> chose — the frame that
    /// declares no outside-staff priority (<see cref="ArticulationSpacing.OutsideStaffPriority(ArticulationItem)"/>)
    /// and stands under its name. An <c>@diagram</c>'s frame is a 450 mover and is not one.
    /// </summary>
    internal static bool IsDiagramUnderName(in ArticulationLayout a)
        => a.OutsideStaffPriority is null && a.IsAbove
           && a.Glyph.StartsWith("frame:", StringComparison.Ordinal);

    /// <summary>
    /// The Y-up (about the staff middle) at which a chord diagram under its name clears the
    /// staff's ink below it — <paramref name="up"/>, the staff's inside-staff up-skyline in its
    /// own frame (origin the middle line, <paramref name="magnification"/> applied) — by
    /// TextScript's padding, or its script placement when that already clears.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN (2026-09-28, defect seen on the owner's "Shape chords" book: the Cm diagram's
    /// grid bottom stood 0.4 into the ♭ of its top note). The diagram declares no priority so the
    /// chord-name line, which is placed over the staff's skyline, stands above it (the owner's
    /// picture: LilyPond's ChordNames over a FretBoards line). But declaring none also made its
    /// placement a Script's side-position (<see cref="CalculateYPosition"/>), whose support is the
    /// note's own heads and stem: the ACCIDENTAL of the top note, a neighbouring column the wide
    /// grid overhangs, a slur, a beam, another script — none of it was below the grid. In LilyPond
    /// the FretBoards line is a VerticalAxisGroup of its own, stacked over the staff's WHOLE
    /// skyline (lily/align-interface.cc get_skylines); a markup diagram is a TextScript mover at
    /// 450 placed over the whole skyline too (lily/axis-group-interface.cc:952-972). Either way the
    /// grid clears every inside-staff grob, which is what this gives it: the side-position stays
    /// the floor (a quiet note keeps the diagram where it was), and the skyline under the grid's
    /// width raises it.
    /// LILYPOND-REF: scm/define-grobs.scm TextScript padding 0.3 (<see cref="ArticulationSpacing.VerticalPadding"/>).
    /// </remarks>
    internal static double DiagramYUpOverInk(in ArticulationLayout a, VerticalSkyline up,
        double magnification)
    {
        double l = a.X + a.Ink.Left * magnification, r = a.X + a.Ink.Right * magnification;
        double peak = up.MaxHeightInRange(l, r);
        if (double.IsNegativeInfinity(peak))
            return a.YUp;
        double clear = peak / magnification
            + ArticulationSpacing.VerticalPadding(ArticulationType.FretFrame) - a.Ink.Bottom;
        return Math.Max(a.YUp, clear);
    }

    /// <summary>Seed box for THIS articulation instance — frame boxes depend
    /// on the spec and the score's size, everything else on the type alone.</summary>
    private static GlyphMetrics.BBox GetSeedBBoxFor(
        ArticulationItem articulation, ScoreTextMetrics fonts) =>
        articulation.Type == ArticulationType.FretFrame
            ? FrameBox(articulation.FrameSpec, fonts)
            : articulation.TremoloStrokes >= 2
                ? PortatoStrokesBox(articulation.TremoloStrokes, articulation.IsAbove)
            : TabTechniqueLetterOf(articulation) is { } letter
                ? TabTechniqueInkBox(fonts, letter)
                : GetSeedBBox(articulation.Type, articulation.IsAbove);

    /// <summary>
    /// Ink box used to seed the outside-staff occupancy (so movable grobs —
    /// rehearsal/section marks etc. — clear the scripts). Uses the real font
    /// metrics for the ornament glyphs (extracted from Emmentaler via
    /// audit/scripts/Extract-EmmentalerMetrics.py), which are much wider/taller
    /// than the 0.5×0.5 positioning fallback — e.g. prall-prall spans ~2.85sp
    /// wide. The ornaments' own POSITIONING still uses the simplified extents
    /// (GetGlyphBBox), exactly as the trill does; only
    /// the occupancy a mark must clear changes. Other types fall back.
    /// LILYPOND-REF: mf/feta-scripts.mf set_char_box() for each script glyph.
    /// </summary>
    private static GlyphMetrics.BBox GetSeedBBox(ArticulationType type, bool isAbove = true) => type switch
    {
        ArticulationType.Trill => MusicFont.Current.FullSize.Box(MusicGlyph.OrnamentTrill),
        ArticulationType.Turn => MusicFont.Current.FullSize.Box(MusicGlyph.OrnamentTurn),
        ArticulationType.InvertedTurn => MusicFont.Current.FullSize.Box(MusicGlyph.OrnamentTurnInverted),
        ArticulationType.Prall => MusicFont.Current.FullSize.Box(MusicGlyph.OrnamentShortTrill),
        ArticulationType.Mordent => MusicFont.Current.FullSize.Box(MusicGlyph.OrnamentMordent),
        ArticulationType.PrallTriller => MusicFont.Current.FullSize.Box(MusicGlyph.OrnamentTremblement),
        _ => GetGlyphBBox(type, isAbove)
    };

    /// <summary>All fermata shapes (normal / short-angled / long-square)
    /// share direction-UP and placement behaviour.</summary>
    private static bool IsFermata(ArticulationType t) =>
        t is ArticulationType.Fermata or ArticulationType.FermataShort or ArticulationType.FermataLong;

    /// <summary>Scripts LilyPond gives direction UP regardless of the stem, so they
    /// sit ABOVE the note (or above the beam) rather than opposite the stem: fermatas,
    /// ornaments, editorial accidentals, bows, flageolet, and the technique marks
    /// stopped (+) / heel / toe / snap-pizzicato. Everything else is stem-coupled and
    /// takes the side opposite the (beam-resolved) stem.
    /// LILYPOND-REF: scm/script.scm — these entries carry (direction . UP).
    /// ⚠️ The fret diagram (<c>@diagram</c>) is here by DECISION, not by a script.scm entry: it
    /// is LilyPond's <c>\markup \fret-diagram</c>, a TextScript, whose default direction is DOWN
    /// (scm/define-grobs.scm:3804); a guitar chart puts the diagram over the chord, the twin
    /// writes it with <c>^</c>, and <c>@diagram(…).down</c> still puts it below. Until
    /// 2026-09-26 it took the side opposite the stem like a staccato — neither the
    /// collector's "above the note" nor LilyPond's default (Lab probes/complex-lys/06).
    /// Owner's decision, session 646.</summary>
    private static bool IsForcedAbove(ArticulationItem a) =>
        IsFermata(a.Type) || a.IsOrnament || a.IsEditorialAccidental
        || a.Type is ArticulationType.UpBow or ArticulationType.DownBow
            or ArticulationType.Flageolet or ArticulationType.Stopped
            or ArticulationType.Heel or ArticulationType.Toe or ArticulationType.SnapPizz
            or ArticulationType.FretFrame
        // The portato over a tremolo's strokes stands over the stem's tip whatever the stem
        // (ArticulationItem.TremoloStrokes; Calamo request 33).
        || a.TremoloStrokes >= 2;

    /// <summary>
    /// <see cref="GetNearExtent"/> for one script, which is where the TAB technique
    /// letters differ: their reach toward the note is their own INK about the baseline,
    /// and it is not mirrored by side (see the block above GetGlyphBBox).
    /// </summary>
    /// <remarks>
    /// ⚠️ <paramref name="fonts"/> IS NULL FROM EXACTLY ONE CALLER — <see cref="SpacingInkBox"/>,
    /// which has already returned for every type that is not a fermata or an ornament, so a
    /// tab letter cannot arrive here without them. Anywhere else the metrics are the score's.
    /// </remarks>
    private static double NearExtentOf(ArticulationItem a, bool isAbove, ScoreTextMetrics? fonts)
    {
        if (a.TremoloStrokes >= 2)
        {
            var strokes = PortatoStrokesBox(a.TremoloStrokes, isAbove);
            return isAbove ? -strokes.Bottom : strokes.Top;
        }
        if (fonts is { } f && TabTechniqueLetterOf(a) is { } letter)
        {
            var ink = TabTechniqueInkBox(f, letter);
            return isAbove ? -ink.Bottom : ink.Top;
        }
        return GetNearExtent(a.Type, isAbove);
    }

    /// <summary>
    /// Gets the vertical extent of the glyph in the direction toward the note
    /// (the "near side" extent used in skyline distance calculation).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: side-position-interface.cc:229-264 my_dim skyline is the articulation's
    /// extent in the -dir direction (toward the support/note).
    ///
    /// For symmetric glyphs (staccato, tenuto): near extent = half height.
    /// For asymmetric glyphs (marcato): near extent = 0 (tip points toward note).
    /// </remarks>
    private static double GetNearExtent(ArticulationType type, bool isAbove)
    {
        var bbox = GetGlyphBBox(type, isAbove);
        // "Near extent" = how far the glyph extends toward the note from its reference point.
        // For above placement: the glyph's bottom extent (positive = extends downward toward note)
        // For below placement: the glyph's top extent (positive = extends upward toward note)
        return isAbove ? -bbox.Bottom : bbox.Top;
    }

    /// <summary>
    /// How far THIS script's outline reaches toward its support over the support's X range
    /// (relative to the script's own X, the head's centre) — the script's side of
    /// aligned_side's skyline distance, its horizon-padding spent. The whole width when the
    /// support spans it (the staff line; a stem, see <see cref="SupportReach"/>); −∞ when the
    /// outline does not reach over the range at all.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/side-position-interface.cc:225-260 aligned_side — my_dim is the Script's own vertical-skylines;
    /// LILYPOND-REF: scm/define-grobs.scm:3006 Script — grob::always-vertical-skylines-from-stencil: the glyph's OUTLINE, not its box;
    /// LILYPOND-REF: lily/side-position-interface.cc:353-358 aligned_side — dim.distance (my_dim, horizon-padding).
    /// Until session 695 a script's reach was one number for every support — its box's
    /// bottom, and for the ornament family a ±0.5 stand-in box — so a mordent (whose stroke
    /// hangs below its origin) sat 0.173 low on every note and a turn 0.033 low (Lab
    /// sessions/p695/ns). An editorial accidental and a tab technique letter keep their
    /// own boxes (NearExtentOf).
    /// </remarks>
    private static double NearReachOver(ArticulationItem a, bool isAbove, ScoreTextMetrics? fonts,
        double xFrom = double.NegativeInfinity, double xTo = double.PositiveInfinity,
        double scriptStep = 0.0)
    {
        if (IsEditorialType(a.Type) || TabTechniqueLetterOf(a) is not null)
            return NearExtentOf(a, isAbove, fonts);
        string glyph = a.GetGlyph();
        // A script set at another size (a grace note's) is read at that size: the outline the
        // drawer and the skyline use (ScriptSkyline reads the layout's FontSizeStep).
        var probe = new ArticulationLayout(a.MeasureIndex, a.ItemIndex, OriginFromCentre(glyph, scriptStep), 0.0, glyph,
            isAbove, a.SourcePosition, scriptStep, GetSeedBBox(a.Type, isAbove),
            SkylineHorizontalPadding: ArticulationSpacing.SkylineHorizontalPadding(a.Type));
        var sky = ScriptSkyline(probe, 0.0,
            isAbove ? VerticalDirection.Down : VerticalDirection.Up);
        // The support is a flat shelf over [xFrom, xTo] at height 0 (the caller adds the
        // support's own height): LP pads the SUPPORT, not the script (the chain's remark on
        // which side, in Calculate), so the shelf is padded and the bare outline measured
        // against it — in the skyline's own internal frame that distance IS the reach
        // toward the support (up-positive for an above script, down-positive below).
        // ⚠️ NO OBSERVER TELLS THIS FROM THE OLD READING (the script padded, its extreme over
        // [xFrom, xTo]): a flat shelf's padding IS a Minkowski tent, so the two differ only
        // for a script whose nearest point lies OUTSIDE the head's range + 0.1, and every
        // script's nearest point is near its own centre, over the head. Poisoned back in
        // session 954: 1,965 tests green. Kept as LP's letter, like the chain's.
        var shelf = VerticalSkyline.FromBox(xFrom, xTo, 0.0, 0.0,
            isAbove ? VerticalDirection.Up : VerticalDirection.Down);
        return shelf.Distance(sky, ScriptHorizonPadding);
    }

    /// <summary>
    /// aligned_side's distance from the anchor head to this script's origin, before padding:
    /// the largest of the supports', each measured over its own X range.
    /// </summary>
    /// <remarks>
    /// The HEAD (Script_engraver::acknowledge_rhythmic_head) meets the outline over the head's
    /// own width, centred where the script is. The STEM, when it travels the script's way
    /// (acknowledge_stem; a stem pointing away is skipped), meets it across the WHOLE width:
    /// Script declares add-stem-support, so the stem's skyline on the script's side is raised
    /// to its own maximum everywhere (set_minimum_height) — a thin stem off the head's centre
    /// still holds the script's lowest point clear of its tip.
    /// LILYPOND-REF: lily/script-engraver.cc:234-250 Script_engraver::acknowledge_rhythmic_head
    /// LILYPOND-REF: lily/script-engraver.cc:180-192 Script_engraver::acknowledge_stem
    /// LILYPOND-REF: lily/side-position-interface.cc:273-308 aligned_side — the stem filter and `skyp[dir].set_minimum_height (skyp[dir].max_height ())` under add-stem-support
    /// LILYPOND-REF: scm/define-grobs.scm:2994 Script — (add-stem-support . #t)
    /// </remarks>
    private static double SupportReach(ArticulationItem articulation, bool isAbove, bool stemUp,
        MusicItem? item, NoteColumnLayout? column, ScoreTextMetrics? fonts, double scriptStep = 0.0)
    {
        var (headFrom, headTo) = item is null
            ? (double.NegativeInfinity, double.PositiveInfinity)
            : HeadRangeAboutScript(item);
        // A GRACE head is the grace's own (ScriptHeadBox), and so is its stem: the grace rule
        // the renderer draws it by (GraceStemDetails), from the head on the script's side.
        double head = item is { GraceTime: true } ? ScriptHeadBox(item).Top : HeadSupportExtent(column);
        double reach = head + NearReachOver(articulation, isAbove, fonts, headFrom, headTo, scriptStep);
        if (isAbove == stemUp)
        {
            double stem = item is { GraceTime: true } && column is { } gc
                ? GraceStemReach(item, gc, stemUp)
                : StemSupportExtent(item, column);
            reach = Math.Max(reach, stem + NearReachOver(articulation, isAbove, fonts, scriptStep: scriptStep));
        }
        return reach;
    }

    /// <summary>A grace stem's reach past the head it leaves, in staff spaces — the grace rule
    /// (length-fraction 0.8, no-stem-extend) the renderer draws it by.</summary>
    private static double GraceStemReach(MusicItem item, NoteColumnLayout column, bool stemUp)
    {
        int lo = column.HeadPositionToward(false), hi = column.HeadPositionToward(true);
        int from = stemUp ? hi : lo;
        double tip = StemCalculator.CalculateStemEndPosition(
            stemUp, StemCalculator.GetDurationLog(column.NoteValue), from, GrobFontSize.GraceStemDetails);
        return Math.Abs(tip - from) * 0.5;
    }

    /// <summary>The head's X range about the script's X (the head's centre,
    /// <see cref="NoteheadHalfWidth"/>).</summary>
    private static (double From, double To) HeadRangeAboutScript(MusicItem item)
    {
        var box = ScriptHeadBox(item);
        return (box.Left - box.CenterX, box.Right - box.CenterX);
    }

    /// <summary>
    /// Maps each beamed item to its beam group by (staff, voice, measure, item), so the tab
    /// branch can find the group's outer beam edge (the tab beam Y lives only in the
    /// renderer's geometry, recomputed here from the group's members via TabStaffGeometry).
    /// </summary>
    /// <param name="wanted">The keys the caller can ask for, or null for every member. A
    /// caller that knows its questions in advance (one per script) passes them: the map is a
    /// pure lookup table, so an entry no one asks for is only storage.</param>
    private static Dictionary<(int Staff, int Voice, int Measure, int Item), BeamLayout>
        BuildBeamGroupMap(ImmutableArray<BeamLayout> beamLayouts,
            HashSet<(int, int, int, int)>? wanted = null)
    {
        var map = new Dictionary<(int, int, int, int), BeamLayout>();
        if (beamLayouts.IsDefaultOrEmpty)
            return map;
        foreach (var beam in beamLayouts)
        {
            var group = beam.Group;
            for (int i = 0; i < group.Members.Length; i++)
            {
                var member = group.Members[i];
                int staff = !beam.MemberStaffIndices.IsDefaultOrEmpty && i < beam.MemberStaffIndices.Length
                    ? beam.MemberStaffIndices[i]
                    : Math.Max(0, beam.StaffIndex);
                var key = (staff, group.VoiceIndex,
                    member.ResolveMeasureIndex(group.MeasureIndex), member.ItemIndex);
                if (wanted != null && !wanted.Contains(key))
                    continue;
                map[key] = beam;
            }
        }
        return map;
    }

    /// <summary>
    /// Device-Y of a tab beam's OUTER edge at <paramref name="noteX"/> — the top edge
    /// for a stem-up beam (above the digits), the bottom edge for a stem-down beam
    /// (below them) — i.e. the value a script on the beam's side must clear.
    /// Recomputes the SAME quanted beam line the renderer draws
    /// (<see cref="TabBeamQuant"/>), so the two agree.
    /// </summary>
    internal static double TabBeamOuterEdgeY(BeamLayout beam, TabStaffGeometry geom, double noteX)
    {
        // A tab beam's direction is string-based, not the notation pitch direction.
        bool up = geom.GroupStemUp(beam.Group.MemberItems());
        int n = beam.Group.Members.Length;
        var xs = new double[n];
        // Per MEMBER head shape, as the renderer's own DrawBeams does — a tremolo pair beams
        // HALF heads, whose attachment is 0.073200 further out, so one `attach` for the group
        // would quant this line against stems the renderer does not draw.
        for (int i = 0; i < n; i++)
            xs[i] = (i < beam.MemberXPositions.Length ? beam.MemberXPositions[i] : 0)
                  + LayoutUtilities.StemAttachX(
                        up, GlyphMetrics.NoteValueOf(beam.Group.ItemOf(i)),
                        beam.Group.ItemOf(i) switch
                        {
                            NoteItem note => note.Notehead,
                            ChordItem chord => ChordHeadPositioning.StemStyle(chord, up, GlyphMetrics.NoteValueOf(chord)),
                            _ => NoteheadStyle.Default,
                        });
        var line = TabBeamQuant.Compute(beam.Group, xs, geom, up);
        double half = EngravingDefaults.BeamThickness / 2;
        return TabBeamMath.At(line, noteX) + (up ? -half : half);
    }

    /// <summary>Which beam a (staff, voice, measure, item) is a member of, with the x its
    /// STEM is drawn at and the beam's stem direction — <see cref="FingeringEngraver"/> asks
    /// the same question for the same reason (a beamed stem ends on the beam), so the map is
    /// spelled here once rather than twice.</summary>
    /// <remarks>
    /// ⚠️ The x is the DRAWN STEM's (<see cref="BeamLayout.MemberStemX"/>), not the column
    /// anchor <c>MemberXPositions[i]</c> it carried until 2026-09-07: the beam face is read at
    /// it (<see cref="NoteColumnLayout.OutwardTipDeviceY"/> →
    /// <see cref="BeamLayout.OuterEdgeStaffSpaceAtX"/>), and that face is in the stems' frame.
    /// <para>
    /// ⚠️ INTO A MAP THE CALLER HOLDS, and <paramref name="tips"/> arrives empty: every caller
    /// reads the map inside its own body and keeps none of it, so each lends it from a drawer —
    /// the script walk's (see <see cref="t_firstSeen"/>) and the fingering engraver's. A SPAN,
    /// so a caller holding a list of its unit's beams hands it over without first copying it
    /// into an array (the fingering island's miss did, once per unit).
    /// </para>
    /// <para>
    /// Beam-quanted stem tips by (staff, measure, item) in staff-local device Y,
    /// plus the beam-resolved stem direction. A beamed stem ends on the beam
    /// line — the unbeamed length formula under- or over-clears it — so the
    /// script support must read the quanted end.
    /// ⚠️ Keyed by VOICE as well, and every voice's beams are in it: the key used to drop
    /// sub-voice groups because an articulation carried no voice and a sub-voice key could
    /// collide with a primary-voice item. It carries one now
    /// (<see cref="ArticulationItem.VoiceIndex"/>), so the exclusion would only hide a
    /// lower voice's beam from its own script.
    /// LILYPOND-REF: lily/stem.cc — a beamed stem's end comes from the beam;
    /// side-position then sees that real extent via the stem support.
    /// </para>
    /// </remarks>
    /// <param name="wanted">The keys the caller can ask for, or null for every member — see
    /// <see cref="BuildBeamGroupMap"/>'s same parameter. The script walk knows its questions
    /// before the fold runs (one per script); the fingering island hands its own unit's beams
    /// and wants all of them, so it passes null.</param>
    internal static void FillBeamedStemTips(ReadOnlySpan<BeamLayout> beamLayouts,
        HashSet<(int, int, int, int)>? wanted,
        Dictionary<(int Staff, int Voice, int Measure, int Item), (BeamLayout Beam, double StemX, bool StemUp)> tips)
    {
        if (beamLayouts.IsEmpty)
            return;

        // The bound the loop below cannot exceed: one entry per member it reaches,
        // and never more than the keys the caller asked for. It is a bound and not
        // the Count because two members can resolve to one key (the last write wins)
        // and because `wanted` may name keys no beam carries.
        int bound = 0;
        foreach (var beam in beamLayouts)
            bound += Math.Min(beam.Group.Members.Length, beam.MemberXPositions.Length);
        if (wanted != null && wanted.Count < bound)
            bound = wanted.Count;

        tips.EnsureCapacity(bound);
        foreach (var beam in beamLayouts)
        {
            var group = beam.Group;
            for (int i = 0; i < group.Members.Length && i < beam.MemberXPositions.Length; i++)
            {
                var member = group.Members[i];
                // A script on the beam's side must clear the beam stack's OUTER edge (the
                // outermost beam's far face, not the single-beam centre) — the same canonical
                // line the slur/tuplet use. The face itself is read by the single house of a
                // column's reach (NoteColumnLayout, at the member's drawn stem x); this map
                // only resolves WHICH beam a (staff, measure, item) belongs to.
                int staff = !beam.MemberStaffIndices.IsDefaultOrEmpty
                    ? beam.MemberStaffIndices[i]
                    : Math.Max(0, beam.StaffIndex);
                var key = (staff, group.VoiceIndex,
                    member.ResolveMeasureIndex(group.MeasureIndex), member.ItemIndex);
                if (wanted != null && !wanted.Contains(key))
                    continue;
                tips[key] = (beam, beam.MemberStemX(i), member.MemberStemUp);
            }
        }
    }

    /// <summary>
    /// The ink box a wide, always-outside script (fermata family / ornament)
    /// reserves in the note-SPACING skyline, or null for every other script.
    /// The frame matches <see cref="ItemSkylineFactory"/>: the note column sits
    /// at X = 0, <paramref name="staffY"/> is the middle line and Y increases
    /// DOWNWARD. A fermata is ~1.33 sp wide — ~0.68 past the head — so its glyph
    /// crowds a neighbouring column the note head alone never reaches; LilyPond
    /// reserves that because the Script grob joins the note column's horizontal
    /// skyline. Narrow scripts (staccato/accent/tenuto/marcato), bends and
    /// breaths never protrude far enough to matter, so they are left out (null)
    /// to keep the reservation — and the fixtures it moves — to the real cases.
    /// The Y is the PURE placement: at spacing time the beam-quanted stem tip is not
    /// visible (nor does LilyPond's separation box read it), so a beamed stem on the
    /// script's side reaches its group's pure tip (below); a stem pointing AWAY from
    /// the script leaves the head support, which is already exact.
    /// LILYPOND-REF: lily/separation-item.cc — every grob in a note column
    ///   (Script included) contributes to the column's horizontal skyline.
    /// <paramref name="voiceUp"/> is the direction the script's voice forces inside a voice
    /// span (\voiceOne up, \voiceTwo down), null outside one: it decides the stem and — below
    /// an explicit .up/.down — the side, as it does for the drawn script (the engraver's
    /// voiceScriptUp). Until 2026-09-26 the box assumed UP, so a lower voice's fermata
    /// reserved room above the staff while it was drawn below.
    /// </summary>
    internal static (double YBottom, double YTop, double XLeft, double XRight)? SpacingInkBox(
        ArticulationItem articulation, MusicItem item, double staffY, bool? voiceUp = null)
    {
        if (!(IsFermata(articulation.Type) || articulation.IsOrnament))
            return null;

        int staffPosition = GetStaffPosition(item);
        bool stemUp = voiceUp ?? GetStemUp(item, staffPosition);

        // The side CalculateYPosition will resolve to (fermata/ornament force UP
        // unless an explicit .down overrides — or the voice decides), so the glyph box
        // matches the side. A voice-decided side travels as a FORCED one, as it does in
        // the engraver, so CalculateYPosition does not put a forced-UP script back on top.
        bool isAbove = articulation.DirectionForced ? articulation.IsAbove : voiceUp ?? true;
        var sided = articulation.DirectionForced || voiceUp is null
            ? articulation
            : articulation with { IsAbove = isAbove, DirectionForced = true };

        double anchorUp = CalculateYPosition(sided, staffPosition, stemUp, item,
            NoteColumnLayout.Of(item, stemUp));
        // A BEAMED stem on the script's side reaches as far as its beam group's PURE tip —
        // the extreme of the same-direction members' unbeamed tips, which is what LilyPond's
        // separation box reads (pure_y_extent, never the quanted beam). The unbeamed own tip
        // above parked a lower voice's fermata inside the band of a neighbour's accidental
        // that the beam, running down to a low note, keeps it clear of (LilyPond 2.26 does
        // not widen; Lab sessions/p642).
        // LILYPOND-REF: lily/separation-item.cc:163 boxes — il->pure_y_extent;
        // LILYPOND-REF: lily/stem.cc:387-447 Stem::internal_pure_height (the calc_beam branch).
        double? pureTip = item switch
        {
            NoteItem n => n.PureBeamedStemTip,
            ChordItem c => c.PureBeamedStemTip,
            _ => null,
        };
        if (pureTip is { } tip && stemUp == isAbove)
        {
            // A stem supports a Script across the whole width (add-stem-support; see SupportReach).
            double clear = NearReachOver(sided, isAbove, fonts: null) + PaddingFor(sided.Type);
            anchorUp = isAbove
                ? Math.Max(anchorUp, tip * 0.5 + clear)
                : Math.Min(anchorUp, tip * 0.5 - clear);
        }
        // CalculateYPosition now returns Y-up (staff-spaces above the middle line).
        // This spacing skyline has its middle line at staffY with Y increasing DOWN,
        // so the device value there is staffY − up. (ArticulationLayout is not built
        // here — this box stays device for its GraceNote/SpacingRules consumers.)
        double anchorSky = staffY - anchorUp;

        // Glyph ink box (font frame, Y up); map about the anchor into Y-down.
        var bbox = GetSeedBBox(articulation.Type, isAbove);
        double yBottom = anchorSky - bbox.Top;
        double yTop = anchorSky - bbox.Bottom;
        double origin = OriginFromCentre(ArticulationItem.GlyphOf(articulation.Type, isAbove));
        return (yBottom, yTop, bbox.Left + origin, bbox.Right + origin);
    }

    /// <param name="scriptStep">The script's own font-size (a grace note's −3): its outline is
    /// read at that size. Padding and staff-padding stay in the staff's own spaces — measured on
    /// a grace staccato, 0.2 as at full size (Lab sessions/p916/u8/script.ly).</param>
    private static double CalculateYPosition(ArticulationItem articulation, int staffPosition, bool stemUp,
        MusicItem? item = null, NoteColumnLayout? column = null, ScoreTextMetrics? fonts = null,
        int staffLines = EngravingDefaults.DefaultStaffLines, double scriptStep = 0.0)
    {
        // LILYPOND-REF: define-grobs.scm:1365 fermata: direction = UP
        // LILYPOND-REF: define-grobs.scm:4075 TrillSpanner: direction = UP
        // LILYPOND-REF: define-grobs.scm:100 AccidentalSuggestion: direction = UP
        // LILYPOND-REF: scm/script.scm — upbow/downbow/flageolet: direction = UP
        bool forceAbove = IsForcedAbove(articulation);
        // An explicit .up/.down wins over the default UP direction (e.g. \fermata.down).
        bool isAbove = articulation.DirectionForced
            ? articulation.IsAbove : (forceAbove || articulation.IsAbove);

        // Anchor on the chord's extreme head on the SCRIPT's side: the TOP
        // head when above, the BOTTOM head when below. The chord-midpoint
        // anchor parked a fermata straight on a tall chord's top notehead —
        // the staff-padding clamp below only guards against the staff, not
        // against heads on ledger lines above it.
        // LILYPOND-REF: lily/script-engraver.cc:234-250
        //   acknowledge_rhythmic_head — EVERY head of the chord becomes a
        //   side-position support, so the UP side clears the highest head
        //   (the note column at :253-268 only becomes the X-parent);
        //   :181-192 acknowledge_stem — the stem is a support too, which the
        //   supportExtent stem-length term below approximates.
        int anchorPosition = item is ChordItem anchorChord && anchorChord.Notes.Length > 0
            ? (isAbove
                ? anchorChord.Notes.Max(n => n.StaffPosition)
                : anchorChord.Notes.Min(n => n.StaffPosition))
            : staffPosition;

        // Convert staff position to the LilyPond-native Y-up frame: staff-spaces
        // ABOVE the staff middle line, up-positive. StaffPosition 0 = middle,
        // positive = up, so noteUp = pos/2. (The stem-length support term is a
        // frame-invariant DISTANCE computed by NoteColumnLayout in the device frame.)
        // LILYPOND-REF: staff-symbol-referencer.cc:76-89 staff_symbol_referencer::get_position
        double noteUp = anchorPosition * 0.5;

        // From the supports' reach on, aligned_side is ONE house for every staff — AlignedSideUp,
        // which a tab reads in its own staff space. The reach as a height on the script's side
        // (dir-relative): the anchor head plus the distance to the script's outline.
        int dir = isAbove ? 1 : -1;
        double supportReach = dir * noteUp + SupportReach(articulation, isAbove, stemUp, item, column, fonts, scriptStep);
        return AlignedSideUp(articulation, isAbove, supportReach, staffSpace: 1.0, staffLines,
            onNoteHead: item is NoteItem or ChordItem, fonts, drawnLines: true, scriptStep);
    }

    /// <summary>
    /// Returns true for articulation types that use LilyPond's quantize-position algorithm.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: scm/script.scm — these scripts have (quantize-position . #t)
    /// (and the ancient accentus, circulus, comma family, ictus and semicirculus, which Lily#
    /// does not write).
    /// ⚠️ Staccatissimo was missing until session 1381, so inside the staff it stood where its
    /// support put it and was floored by the staff-padding instead of being moved into a space.
    /// MEASURED (2.26.0, Lab sessions/p1381/m s1–s3): a grace `e'16`'s staccatissimo above
    /// sits at 1.460 (Lily# 2.255), a grace `g'16`'s at 2.460 (2.255), a full-size `g'16`'s at
    /// 2.460 (2.440).
    /// </remarks>
    private static bool ShouldQuantize(ArticulationType type) => type switch
    {
        ArticulationType.Staccato => true,
        ArticulationType.Staccatissimo => true,
        ArticulationType.Marcato => true,
        ArticulationType.Tenuto => true,
        _ => false
    };

    /// <summary>
    /// The stem's contribution to the side-position support: the distance from
    /// the anchor head (the stem-tip-side head) to the REAL stem tip — the
    /// beam-quanted face for a beamed column, the drawn stem end for an unbeamed
    /// one. The body lives in <see cref="NoteColumnLayout.StemSupportDistanceDeviceY"/>,
    /// the single house of a column's reach (HANDOFF §5.2.1②).
    /// </summary>
    private static double StemSupportExtent(MusicItem? item, NoteColumnLayout? column)
    {
        if (item == null)
            return DefaultStemLength;   // legacy callers without an item: old behaviour
        // A rest (no column) has no stem to clear — see HeadSupportExtent for what
        // LilyPond puts there instead, and why the nominal half still stands.
        return column?.StemSupportDistanceDeviceY() ?? HeadSupportExtent(column);
    }

    /// <summary>
    /// The SUPPORT's own reach on the script's side when the stem is not in it: the head's
    /// own extent, asked per head, rather than a nominal half space.
    /// </summary>
    /// <remarks>
    /// A NoteHead declares no <c>vertical-skylines</c> anywhere in its block, so the skyline
    /// each support contributes — <c>side-position-interface.cc</c> reads that property off
    /// every one of them and merges — falls back to the head's extent, and the head's extent
    /// is its STENCIL's (the block does declare <c>Y-extent</c> from the stencil), which for a
    /// glyph is the designed LILC box. The citation lives in <see cref="GlyphMetrics"/>'s
    /// skyline block, beside <see cref="GlyphMetrics.GetNoteheadBBox(int)"/>, where the same
    /// question was settled by LilyPond's own dump: the notehead reads 0.545 for extent AND
    /// skyline while its outline stops at 0.544, so this is the metric box and not the
    /// traced one. It is the same read <see cref="NoteColumnLayout.OutwardTipDeviceY"/>
    /// already takes. <c>bbox.Top</c> serves
    /// BOTH sides: MEASURED over the whole extraction, all 24 head entries (8 designs x whole,
    /// half, black) have <c>Bottom == -Top</c> exactly.
    /// <para>
    /// ⚠️ ASKING PER HEAD BUYS NOTHING TODAY, AND SAYING SO IS THE POINT. In the same
    /// measurement the three shapes share one extent inside each design (0.545000 at design
    /// 20), so what actually varies is the DESIGN, not the shape — and this read takes design
    /// 20 for a cue or grace head as the sibling read does, which is that house's recorded
    /// debt rather than a new one. The lookup is per head because LilyPond's is; a book where
    /// the shapes diverge would then be right for free instead of silently wrong.
    /// </para>
    /// <para>
    /// ⚠️ A REST KEEPS THE NOMINAL HALF, AND IT IS NOT THE SAME QUANTITY. LilyPond's
    /// <c>Script_engraver</c> takes a Rest as a support too, and a Rest DOES declare
    /// from-stencil skylines, so the extent there is the rest glyph's OUTLINE — a different
    /// box per duration, which Lily# does not read for this purpose. No ledger point observes
    /// a script on a rest today, so the nominal
    /// <see cref="EngravingDefaults.NoteheadHalfHeight"/> stays: replacing it with a head's
    /// ink would be a number with no support behind it, which is worse than a named nominal.
    /// </para>
    /// </remarks>
    private static double HeadSupportExtent(NoteColumnLayout? column)
        => column is { } c
            ? GlyphMetrics.GetNoteheadBBox(GlyphMetrics.StaffHeadFont, c.Notehead, c.NoteValue).Top   // the head's own style (ScriptHeadBox)
            : NoteheadHalfHeight;

    /// <summary>
    /// aligned_side from the supports' reach on, on the staff the script sits on: the staff as a
    /// support floor (include_staff), the script's padding, then quantize-position or the
    /// staff-padding floor. Y-up about the staff's middle line, in page staff spaces.
    /// </summary>
    /// <param name="supportReach">The heads' and the stem's reach on the script's side as a
    /// height (dir-relative: up for an above script, down for a below one), the script's own
    /// outline included (<see cref="SupportReach"/>).</param>
    /// <param name="staffSpace">The staff's own staff space — 1 on a notation staff, the string
    /// gap on a tab (StaffSymbol.staff-space 1.5): <c>padding</c>, <c>staff-padding</c> and the
    /// half-spaces a script quantizes to are all in it.</param>
    /// <param name="staffLines">The staff's line count; its lines stand one staff space apart,
    /// centred on the middle (line-positions lineCount-1, lineCount-3, …).</param>
    /// <param name="onNoteHead">Whether the script's X parent is a note head
    /// (calc_positioning_done moves it to the stem's first head) — what lets a script between
    /// its head and the staff quantize for ledger lines. A rest's is its column.</param>
    /// <remarks>
    /// LILYPOND-REF: lily/side-position-interface.cc:188-456 Side_position_interface::aligned_side
    /// LILYPOND-REF: lily/side-position-interface.cc:217-223 aligned_side — include_staff when staff-padding is set and quantize-position is not
    /// LILYPOND-REF: lily/side-position-interface.cc:323-330 aligned_side — dim.set_minimum_height (staff_extents[dir])
    /// LILYPOND-REF: lily/side-position-interface.cc:353-370 aligned_side — `total_off += dir * ss * padding`
    /// LILYPOND-REF: lily/side-position-interface.cc:409-432 aligned_side — quantize_position: directed_round, staff_span.widen (1), on_line
    /// LILYPOND-REF: lily/side-position-interface.cc:433-453 aligned_side — staff_padding
    /// LILYPOND-REF: lily/staff-symbol.cc Staff_symbol::on_line — the line positions, then the ledger positions (allow_ledger)
    /// LILYPOND-REF: lily/script-interface.cc:33-46 Script_interface::calc_positioning_done
    /// ⚠️ Until session 696 the notation staff had a copy of this written for five lines and
    /// one staff space (the lines ±4, the span ±5, `on_line` without ledgers) and the tab branch
    /// its own; a quantized script BETWEEN a high up-stemmed head and the staff that rounded
    /// onto a ledger position was not pushed off it (LilyPond: `a'''` with a staccato.down in
    /// the upper voice at 8.5, Lily# 9.0 — Lab sessions/p696/led2).
    /// </remarks>
    private static double AlignedSideUp(ArticulationItem articulation, bool isAbove,
        double supportReach, double staffSpace, int staffLines, bool onNoteHead,
        ScoreTextMetrics? fonts, bool drawnLines = false, double scriptStep = 0.0)
    {
        int dir = isAbove ? 1 : -1;
        bool quantize = ShouldQuantize(articulation.Type);
        // The outer lines, in line positions (half spaces). A notation staff's are the lines it
        // DRAWS (drawnLines: EngravingDefaults.StaffLinePositions, the five-line frame — a
        // two-line staff at ±2, a four-line one at −2…4); a tab's strings are symmetric. Read as
        // LilyPond's ±(N−1), an accent on a two- or four-line staff stood on the top line
        // (owner's report 2026-10-12).
        double low = -(staffLines - 1), high = staffLines - 1;
        if (drawnLines)
        {
            var drawn = EngravingDefaults.StaffLinePositions(staffLines);
            low = drawn[0];
            high = drawn[^1];
        }
        double staffExtent = (isAbove ? high : -low) * staffSpace / 2
                             + EngravingDefaults.StaffLineThickness / 2;
        double reach = supportReach;
        if (!quantize)
            reach = Math.Max(reach, staffExtent + NearReachOver(articulation, isAbove, fonts, scriptStep: scriptStep));
        double up = dir * (reach + staffSpace * PaddingFor(articulation.Type));
        if (quantize)
        {
            double position = 2 * up / staffSpace;
            double rounded = isAbove ? Math.Ceiling(position) : Math.Floor(position);
            int outerLine = staffLines - 1;
            if ((position >= low - 1 && position <= high + 1)
                || (onNoteHead && dir * position < 0))
            {
                up += (rounded - position) * 0.5 * staffSpace;
                // On a line (or a ledger's place): on the drawn frame its lines and ledgers,
                // else every position of the outer line's parity.
                bool onLine = drawnLines
                    ? EngravingDefaults.OnLineOrLedger((int)rounded, staffLines)
                    : ((int)rounded - outerLine) % 2 == 0;
                if (onLine)
                    up += dir * 0.5 * staffSpace;
            }
        }
        else
        {
            double diff = staffExtent + staffSpace * ArticulationSpacing.StaffPadding(articulation.Type)
                          - dir * up;
            up += dir * Math.Max(diff, 0.0);
        }
        return up;
    }
}
