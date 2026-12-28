// Lily# - Music notation compiler
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// Parts of this file are ported from LilyPond, the GNU music typesetter.
// The C# is a modified translation of the following, not a copy of it:
//   lily/beam-quanting.cc
//     Copyright (C) 1997--2026 Han-Wen Nienhuys <hanwen@xs4all.nl>;
//     Jan Nieuwenhuizen <janneke@gnu.org>
// LilyPond is free software under the GNU General Public License version 3 or
// later; its notices are kept here as that licence requires. The full list is in
// LILYPOND-ATTRIBUTION.md. Lily# is an independent project, not affiliated with
// or endorsed by the LilyPond project.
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
using LilySharp.Core.Svg.Model;

namespace LilySharp.Core.Svg.Layout;

/// <summary>
/// Solves the beam positioning problem by finding optimal quantized positions.
/// Faithful port of LilyPond's Beam_scoring_problem.
/// </summary>
/// <remarks>
/// LILYPOND-REF: lily/beam-quanting.cc (full file)
/// LILYPOND-REF: lily/include/beam-scoring-problem.hh
///
/// The algorithm:
/// 1. Calculate initial (unquanted) position via least-squares fit
/// 2. Apply slope damping based on concaveness
/// 3. Shift region to valid range (avoid large collisions)
/// 4. Generate quantized candidates at straddle/sit/inter/hang positions
/// 5. Score candidates using priority queue (lazy evaluation)
/// 6. Return best candidate
/// </remarks>
internal sealed class BeamScoringProblem
{
    /// <summary>
    /// One booked collision: the x it sits at, the covered grob's y extent, and the
    /// beam's OWN y extent at that x (relative to the quanted line — add the
    /// configuration's y to get real offsets). All staff spaces.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/include/beam-scoring-problem.hh:101-109 Beam_collision —
    ///   <c>x_</c>, <c>y_</c>, <c>base_penalty_</c> and <c>beam_y_</c>, whose comment
    ///   reads "Need to add beam_config->y to get actual offsets".
    /// This is NOT <see cref="BeamCollision"/>: that one is the covered grob the caller
    /// supplies (LilyPond passes the Grob itself), this one is what add_collision makes
    /// of it.
    /// </remarks>
    private readonly record struct BeamCollisionPoint(
        double X, double MinY, double MaxY,
        double BeamYMin, double BeamYMax, double BasePenalty);

    private BeamGroup _group;
    private BeamQuantParameters _parameters;

    // The members this problem is bound to — THE bound of every per-member table below. The
    // tables may be LONGER than the group (the lent problem grows them to the widest beam it
    // has seen, see SolveLent), so no reader walks a table's Length; Bind writes every cell
    // in [0, n).
    private int _memberCount;

    // Computed values
    private double _xSpan;
    private double _leftX;
    private double _rightX;
    private double[] _stemXPositions;

    /// <summary>
    /// The x of the first and last MEMBER's stem (staff spaces, absolute) — the frame
    /// <see cref="Solve"/>'s answer is given in: its two Y are the quanted line AT these two
    /// stems (<c>AtOuterStems</c>), not at the beam's drawn ends and not at a bracketed rest
    /// the scored span may reach past them. <see cref="BeamLayout.LeftStemX"/> /
    /// <see cref="BeamLayout.RightStemX"/> carry them to every reader of the beam face.
    /// </summary>
    public (double Left, double Right) OuterMemberStemXs { get; private set; }
    private int[] _headMin;
    private int[] _headMax;
    private int _maxBeamCount;
    private IReadOnlyList<BeamCollision> _collisions;

    // LILYPOND-REF: lily/beam-quanting.cc:362 segments_ = Beam::get_beam_segments (beams[i]) —
    //   the quanter holds the beam's DRAWN segments, so it knows how many beam lines lie
    //   over a given x and where a beamlet stub stops. Sorted by left edge (:363
    //   beam_segment_less), which is what lets add_collision leave the walk early.
    //   ⚠️ NOT A FIELD HERE: add_collision is its only reader and runs inside the constructor,
    //   so the constructor holds a LENT list and hands it to AddCollision (session 460).

    // LILYPOND-REF: lily/include/beam-scoring-problem.hh:170 std::vector<Beam_collision>
    //   collisions_ — filled once by add_collision; each entry already carries the beam's
    //   own y extent at its x.
    private readonly List<BeamCollisionPoint> _collisionPoints = new();

    // LILYPOND-REF: lily/beam-quanting.cc:232-234 beam_thickness_, line_thickness_
    // All calculations are in staff-space units (not staff positions)
    private double _beamThickness;
    private double _lineThickness;
    private double _beamTranslation;

    // This beam's length-fraction, which buys every stem's ideal and floor lengths.
    // LILYPOND-REF: lily/stem.cc:1164-1259 calc_stem_info — beamed-lengths,
    //   beamed-minimum-free-lengths and beamed-extreme-minimum-free-lengths are each
    //   multiplied by staff_space AND length_fraction. 1.0 for an ordinary beam.
    private double _lengthFraction;

    // The BEAM's own length-fraction, which is a different grob's property from the one
    // above — see the note where it is assigned. Buys the beam translation and the
    // forbidden-quant weighting.
    private double _beamLengthFraction;
    // The collision padding this beam scores with — the detail scaled by its own
    // length-fraction squared (see Bind).
    private double _collisionPadding;

    // …carried as the details record the three calc_stem_info readers share. THREE, counted
    // by grep: CalculateInitialPosition, ScoreStemLengths and the knee seed. The maximum-count
    // port of 2026-08-01 missed one of exactly these and the miss had no failing point,
    // because it only bites when the floor binds (HANDOFF 5.0).
    private StemDetails _stemDetails;

    // Per-member: is this a NORMAL stem (drawn ink, feeds stem scoring)? False for a
    // whole-note display pair's invisible stems. LILYPOND-REF: beam-quanting.cc:299 is_normal_.
    private bool[] _isNormal;
    private int _normalStemCount;

    // Direction
    private int _beamDir; // +1 for stem up, -1 for stem down

    // LILYPOND-REF: beam-quanting.cc:333 is_knee_
    private bool _isKnee;

    // Per-member stem directions (needed for kneed beams)
    private int[] _memberBeamDirs;

    // Per-member BASE LENGTH: how far past the primary line this stem's end lies — its beam
    // stack's extreme rank toward the stem's direction, in beam translations. 0 for every stem
    // whose stack hangs toward its own head (every stem off a knee); a knee's stem on the far
    // side of the stack reaches through it (session 935).
    // LILYPOND-REF: lily/beam-quanting.cc:307-312 base_lengths_ — Beam::calc_stem_y with pos = 0.
    // LILYPOND-REF: lily/beam.cc:1145 Beam::calc_stem_y — beam_translation * beam_multiplicity[stem_dir].
    private double[] _baseLengths;

    // Where each member's stem stands in the beaming walk (rests interleave) — the index the
    // base length reads its ranks at. Scratch, as the per-member tables are.
    private int[] _memberBeaming;

    // Per-member beam count (1 = eighth, 2 = sixteenth, ...). This is the stem's OWN
    // multiplicity, and it is what the beam ENDS are checked with (_edgeBeamCounts).
    private int[] _memberBeamCounts;

    // …and the count a stem's ideal LENGTH is bought with, which is a different number.
    // LILYPOND-REF: lily/stem.cc:1158 beam_count = Beam::get_direction_beam_count (beam, my_dir)
    //   → lily/beam.cc:1517-1532 get_direction_beam_count: the MAXIMUM multiplicity over every
    //   stem pointing that way, not the stem's own. LilyPond says why at stem.cc:1196-1202 —
    //   "\score { \relative c'' { a8[ a32] } } must be horizontal".
    // Indexed [0] = stems down, [1] = stems up, because a knee has both. Two cells for the
    // problem's life, zeroed by Bind (a fresh array's zero is what the max below starts from).
    private readonly int[] _directionBeamCounts = new int[2];

    // Beam-level stem shortening applied to every stem's IDEAL beam Y (not its
    // shortest_y_). LilyPond shortens stems forced into their unnatural direction;
    // the amount is a single beam property. See <see cref="ComputeBeamShorten"/>.
    // LILYPOND-REF: lily/beam.cc:1059-1090 Beam::calc_stem_shorten (the beam 'shorten);
    //               lily/stem.cc:1245 ideal_y -= shorten (applied to the ideal only).
    private double _beamShorten;

    // Per-member Stem_info (ideal and shortest beam Y), computed ONCE in the constructor —
    // LilyPond fills stem_infos_ once (lily/beam-quanting.cc:301-303) and its header says why:
    // "Precomputed to save time in scoring individual configurations"
    // (lily/include/beam-scoring-problem.hh:111-114). Until session 395 the three readers
    // (the seed, shift_region_to_valid and score_stem_lengths) each called
    // StemCalculator.CalculateBeamedStemInfo afresh — the last one per CANDIDATE per stem,
    // 256–2304 candidates a beam. The arguments were identical at all three sites, so this
    // is the same value read three times, not a third spelling.
    private StemInfo[] _stemInfos;

    // Edge (first/last member) beam counts and stem directions — two cells each for the
    // problem's life, both written by Bind.
    // LILYPOND-REF: beam-quanting.cc edge_beam_counts_, edge_dirs_
    private readonly int[] _edgeBeamCounts = new int[2]; // [0]=left, [1]=right
    private readonly int[] _edgeDirs = new int[2];       // [0]=left, [1]=right

    // The two head tables CalculateConcaveness reads, grown like the member tables.
    private int[] _closeHeads = [];
    private int[] _farHeads = [];

    // How far the outermost staff line lies from the middle, in this staff's own SPACES:
    // (line-count − 1)/2, so 2.0 for a five-line staff and 1.5 for a four-string tab. Two
    // scorers walk the lines with it and a third asks whether the beam is still inside the
    // staff, so it is the staff's LINE COUNT reaching the quanter — not a tuning constant.
    // LILYPOND-REF: lily/beam-quanting.cc:1248 (score_horizontal_inter_quants),
    //   :1300 (score_forbidden_quants' line walk), :1349 — all staff_radius_, which
    //   lily/staff-symbol-referencer.cc reads off the staff symbol.
    private double _staffRadius;

    // The staff's space on the page, in the score's staff spaces: 1 for every notation staff,
    // EngravingDefaults.TabStringSpace for a tab. The quanter works "relative to a unit-scaled
    // staff" (lily/beam-quanting.cc:227-234 divides the thicknesses, :302 the stem infos), and
    // this is the size for the few places LilyPond leaves UNDIVIDED — see the remarks of the
    // staffSpace parameter (SolveLent).
    private double _staffSpace = 1.0;

    // Staff-line gap scoring tuning. LILYPOND-REF: lily/beam-quanting.cc:1280-1322
    /// score_forbidden_quants — the fudge_factor leniency for borderline gap cases.
    private const double BeamGapFudgeFactor = 2.2;   // beam-edge inset when testing gaps
    private const double BeamGapFixedDemerit = 0.39; // baseline demerit for a line in the gap

    // Max-slope damping factor. LILYPOND-REF: lily/beam-quanting.cc:766 slope_damping.
    private const double BeamSlopeDampingFactor = 0.6;

    // Musical dy (least-squares slope * xSpan, used by scorers). Staff-spaces.
    private double _musicalDy;

    // Unquanted Y positions (modified by damping and shift). Staff-spaces —
    // matching LilyPond's beam-quanting.cc frame. The Solve() return converts to
    // staff positions for the caller; the collision scorer (a half-space island)
    // converts locally. Everything else stays in staff-spaces.
    private double _unquantedLeftY;
    private double _unquantedRightY;

    /// <param name="stemPositions">
    /// When set, replaces each member's pitch-based staff position (and its
    /// concaveness head positions) — used to quant a TAB beam from the notes'
    /// STRING lines instead of their pitch. One value per member, in staff
    /// positions (half-spaces). Null keeps the notation-staff behaviour.
    /// ⚠️ THIS DOC SAID "NO CALLER PASSES IT" UNTIL 2026-09-18, AND THAT WAS FALSE:
    /// <c>TabStaffGeometry.SolveTabBeam</c> passes it on every tab beam. The claim dated
    /// from <c>d06686ee</c> (2026-07-12), which took tab beams off this quanter; they came
    /// back, and the remark did not. It was live enough that HANDOFF §2 R15 listed the
    /// parameter as dead code on this comment's word — read the callers, not the remark.
    /// </param>
    /// <param name="lengthFraction">
    /// The beam's (and its stems') <c>length-fraction</c>. 1.0 for an ordinary beam;
    /// <see cref="EngravingDefaults.GraceBeamLengthFraction"/> for a grace one.
    /// </param>
    /// <param name="beamThickness">
    /// The beam's declared thickness. LilyPond STATES this per context rather than deriving
    /// it from the fraction (scm/music-functions.scm:635-648 declares 0.384 for a grace beam,
    /// ly/engraver-init.ly's CueVoice 0.35 for a cue one), so it is a
    /// separate argument and not <c>BeamThickness × lengthFraction</c>.
    /// </param>
    /// <param name="headFont">
    /// The FONT the note heads are read from, which is where an UP stem attaches — null for
    /// the score's own size. Distinct from <paramref name="lengthFraction"/> again: LilyPond's
    /// grace heads come out of the 14 design at <c>magstep(-3)</c> while its grace beam's
    /// fraction is 0.8.
    /// </param>
    /// <param name="noStemExtend">
    /// Whether these stems refuse to be lengthened toward the middle staff line —
    /// <c>general-grace-settings</c>' <c>(Voice Stem no-stem-extend #t)</c>, which is a
    /// SEPARATE property from <paramref name="lengthFraction"/> and which a cue does not
    /// state. See <see cref="StemDetails.NoStemExtend"/>.
    /// </param>
    /// <param name="uniformBeamedLength">
    /// False for every staff LilyPond draws. A TAB beam passes true, and a one-beam group's
    /// stems take the TWO-beam group's ideal length (<c>beamed-lengths</c> 3.5 for 3.26), so
    /// an eighth pair and a sixteenth group over the same strings share one height.
    /// </param>
    /// <param name="staffSpace">
    /// The staff's space in the score's staff spaces: 1 for a notation staff, the string gap
    /// for a tab. Everything else this problem reads is already in the staff's OWN spaces;
    /// this is for the three places LilyPond multiplies by its <c>staff_space_</c> without
    /// having divided the rest — the edge range (lily/beam-quanting.cc:352-359), the
    /// horizontal-inter scorer (:1247-1253) and the seed of a beam without visible stems
    /// (:506). They mix the two units, and on a tab that mix is what LilyPond draws.
    /// </param>
    /// <remarks>
    /// LILYSHARP-OWN, owner's decision 2026-09-24 (session 569, The Final Countdown's tab). On
    /// a notation staff the eighth pair and the sixteenth group over the same LOW notes line
    /// up because calc_stem_info extends both to the middle line (lily/stem.cc:1235-1239), and
    /// that clamp, not the lengths, is what the eye reads as "the beams line up". A tab's
    /// digits never stand far from the middle — a stem from any string already reaches past
    /// it — so the clamp never binds and the lengths' own difference shows: in LilyPond's
    /// <c>\tabFullNotation</c> the two groups of one bar on one string stand a quant apart.
    /// Only the length is evened: the stems keep their own heads, so a beam still slopes
    /// across the strings and its stems keep their natural length. (A first attempt raised
    /// every beam of a direction to one floor measured from the string nearest the middle;
    /// the owner found its stems too long and its beams all flat.)
    /// </remarks>
    public BeamScoringProblem(
        BeamGroup group,
        IReadOnlyList<double> itemXPositions,
        BeamQuantParameters? parameters = null,
        IReadOnlyList<BeamCollision>? collisions = null,
        IReadOnlyList<int>? stemPositions = null,
        double lengthFraction = 1.0,
        double? beamThickness = null,
        MusicFontDesign? headFont = null,
        double? lineThickness = null,
        double staffRadius = 2.0,
        double? beamLengthFraction = null,
        IReadOnlyList<double>? restXPositions = null,
        bool noStemExtend = false,
        bool uniformBeamedLength = false,
        double staffSpace = 1.0)
        : this()
    {
        // The defaults are the running style's (EngravingStyle — lysc --set Beam.beamThickness=…).
        Bind(group, itemXPositions, parameters, collisions, stemPositions, lengthFraction,
            beamThickness ?? EngravingDefaults.BeamThickness, headFont,
            lineThickness ?? EngravingDefaults.StaffLineThickness, staffRadius, beamLengthFraction,
            restXPositions, noStemExtend, uniformBeamedLength, staffSpace);
    }

    private BeamScoringProblem()
    {
        _group = null!;                     // Bind runs before any read (both constructors call it)
        _parameters = BeamQuantParameters.Default;
        _collisions = Array.Empty<BeamCollision>();
        _stemDetails = StemDetails.Default;
        _stemXPositions = [];
        _headMin = [];
        _headMax = [];
        _isNormal = [];
        _memberBeamDirs = [];
        _baseLengths = [];
        _memberBeaming = [];
        _memberBeamCounts = [];
        _stemInfos = [];
    }

    /// <summary>
    /// The thread's one problem, taken out of this drawer while <see cref="SolveLent"/> runs
    /// (session 421's idiom) and put back released. WHAT IT RETAINS: the per-member tables at
    /// the widest beam's length, the collision list at its largest capacity — numbers, and
    /// one BeamGroup reference until the next beam (Release drops the collisions).
    /// </summary>
    /// <remarks>
    /// MEASURED (session 530: session 527's array census and the p526 type map, Release, the
    /// reader's corpus, 232 books × eight forward keystrokes): 18.94 beams a keystroke, each a
    /// fresh problem — the object 5,261 B, the seven per-member tables ~5,900 B, the two-cell
    /// edge and direction arrays ~1,800 B, the beaming walk's table 1,766 B, the concaveness
    /// heads 770 B: 1.4% of the render, dropped as soon as Solve's two numbers were read. The
    /// public constructor stays fresh (BeamScoringTests holds two problems at once); only
    /// this entry lends.
    /// </remarks>
    [ThreadStatic]
    private static BeamScoringProblem? t_problem;

    /// <summary>The default stem details with the one-beam length raised to the two-beam one —
    /// every tab beam's, built once (the constructor's <c>uniformBeamedLength</c>).</summary>
    private static readonly StemDetails s_uniformBeamedDetails =
        EngravingStyle.DefaultStemDetails with { BeamedLengths = OneBeamAtTwoBeams(EngravingStyle.DefaultStemDetails.BeamedLengths) };

    /// <summary><c>beamed-lengths</c> with its first entry (one beam) replaced by its second
    /// (two beams).</summary>
    private static double[] OneBeamAtTwoBeams(double[] lengths)
    {
        var copy = (double[])lengths.Clone();
        if (copy.Length > 1)
            copy[0] = copy[1];
        return copy;
    }

    /// <summary>
    /// <c>new BeamScoringProblem(…).Solve()</c> on the thread's lent problem — the production
    /// entry: the quanted line at the outer member stems and those stems' x
    /// (<see cref="OuterMemberStemXs"/>). Same arithmetic in the same order.
    /// </summary>
    internal static (double LeftY, double RightY, (double Left, double Right) OuterMemberStemXs) SolveLent(
        BeamGroup group,
        IReadOnlyList<double> itemXPositions,
        BeamQuantParameters? parameters = null,
        IReadOnlyList<BeamCollision>? collisions = null,
        IReadOnlyList<int>? stemPositions = null,
        double lengthFraction = 1.0,
        double? beamThickness = null,
        MusicFontDesign? headFont = null,
        double? lineThickness = null,
        // Staff_symbol_referencer::staff_radius of the beam's staff (EngravingDefaults.StaffRadius):
        // 2.0 for five lines, 0 for one. Until 2026-10-10 the notation callers never passed it
        // and the quanter walked a one-line staff's beam as if five lines stood around it.
        double staffRadius = 2.0,
        double? beamLengthFraction = null,
        IReadOnlyList<double>? restXPositions = null,
        bool noStemExtend = false,
        bool uniformBeamedLength = false,
        double staffSpace = 1.0)
    {
        // Every stem on one other staff (@cross moved them all): the beam is that staff's, and is
        // quanted against its lines — solved in its frame, the answer moved back into this one.
        // LILYPOND-REF: lily/beam-quanting.cc:332 Beam_scoring_problem::init_instance_variables —
        //   the beam's y is about the stems' common refpoint, their staff when they share one.
        if (CommonStaffOffset(group) is { } common)
        {
            BeamCollision[]? moved = null;
            if (collisions != null)
            {
                moved = new BeamCollision[collisions.Count];
                for (int i = 0; i < moved.Length; i++)
                    moved[i] = collisions[i] with { MinY = collisions[i].MinY - common / 2.0, MaxY = collisions[i].MaxY - common / 2.0 };
            }
            var own = SolveLent(s_ownFrame.GetValue(group, static g => g.WithoutStaffOffsets()), itemXPositions,
                parameters, moved, stemPositions, lengthFraction, beamThickness, headFont, lineThickness,
                staffRadius, beamLengthFraction, restXPositions, noStemExtend, uniformBeamedLength, staffSpace);
            return (own.LeftY + common, own.RightY + common, own.OuterMemberStemXs);
        }
        double beamThick = beamThickness ?? EngravingDefaults.BeamThickness;
        double lineThick = lineThickness ?? EngravingDefaults.StaffLineThickness;
        // Resolved before the memo is asked: the style's damping lives in the parameters, which
        // the memo keys by reference — a null would match a null solved under another style.
        parameters ??= EngravingStyle.CurrentBeamParameters;
        s_solved.TryGetValue(group, out var solved);
        if (solved != null)
        {
            foreach (var entry in solved)
            {
                if (entry.Matches(group, itemXPositions, parameters, collisions, stemPositions,
                        lengthFraction, beamThick, headFont, lineThick, staffRadius,
                        beamLengthFraction, restXPositions, noStemExtend, uniformBeamedLength, staffSpace))
                {
                    t_solvedHits++;
                    return entry.Answer;
                }
            }
        }

        var problem = t_problem ?? new BeamScoringProblem();
        t_problem = null;
        problem.Bind(group, itemXPositions, parameters, collisions, stemPositions, lengthFraction,
            beamThick, headFont, lineThick, staffRadius, beamLengthFraction,
            restXPositions, noStemExtend, uniformBeamedLength, staffSpace);
        var (leftY, rightY) = problem.Solve();
        var outer = problem.OuterMemberStemXs;
        problem.Release();
        t_problem = problem;

        var answer = (leftY, rightY, outer);
        var solvedEntry = new SolvedBeam(group, itemXPositions, parameters, collisions, stemPositions,
            lengthFraction, beamThick, headFont, lineThick, staffRadius,
            beamLengthFraction, restXPositions, noStemExtend, uniformBeamedLength, staffSpace, answer);
        // The newest two inputs of this group: the prelim pass and the staff skylines ask
        // the same one, and a third input evicts the oldest. A new array each time, so a
        // reader on another thread only ever sees a whole one.
        s_solved.AddOrUpdate(group, solved switch
        {
            null => [solvedEntry],
            [var only] => [only, solvedEntry],
            _ => [solved[^1], solvedEntry],
        });
        return answer;
    }

    /// <summary>
    /// The answers <see cref="SolveLent"/> has given, per beam group, with the inputs they
    /// were given for — so a second caller asking the SAME question of the same group reads
    /// the answer instead of quanting the beam again.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 589, Release, the reader's corpus, 235 books × eight forward
    /// keystrokes, 3,760 keystrokes): 18.9 solves a keystroke, 2,155 ms of the 14,419 ms of
    /// render (15%), and 35,298 of the 70,980 solves (49.7%) repeated a solve of the SAME
    /// render with the same inputs. Every repeat was one pair: the staff skylines
    /// (<c>MultiStaffLayouter.StaffBeamLayouts</c>, in LayoutSystems) solve a system's beams,
    /// and the preliminary annotation pass (<c>LayoutEngine.LayoutPreliminaryStaffBeams</c>)
    /// solves them again. The two keep separate per-system memos because their
    /// <see cref="BeamLayout"/>s are stamped differently (staff 0 of a one-staff system
    /// against the real staff); the quanting under the stamps is the same, so it is shared
    /// here, below both.
    /// <para>
    /// SOUNDNESS: <see cref="Solve"/> is a function of what <see cref="Bind"/> is handed and
    /// nothing else — no configuration, no cache, no thread state reaches it (the lent
    /// tables are written in full before they are read). The key is therefore the whole of
    /// that input: the group by REFERENCE (a <see cref="BeamGroup"/> and the items it holds
    /// are immutable records, and a table keyed on it dies with it), and every other argument
    /// by value — the item X of each MEMBER (the only cells Bind reads of that list), the rest
    /// Xs, the collisions and the stem positions element by element, the doubles by their
    /// bits (so a −0 is not taken for a 0), the parameters and the head font by reference.
    /// A question that differs anywhere is a miss, never a wrong answer.
    /// <c>BeamSolveMemoTests</c> holds both halves: an equal question is served (liveness),
    /// and a question differing in one collision is solved afresh.
    /// </para>
    /// </remarks>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BeamGroup, SolvedBeam[]> s_solved = new();

    /// <summary>A group's own-frame twin (<see cref="BeamGroup.WithoutStaffOffsets"/>), one per
    /// group, so <see cref="s_solved"/> keys the same object on every ask.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BeamGroup, BeamGroup> s_ownFrame = new();

    /// <summary>The staff offset every member shares, when it is not 0 — the members all stand
    /// on one staff other than the beam's; null otherwise.</summary>
    private static double? CommonStaffOffset(BeamGroup group)
    {
        if (group.Members.Length == 0 || group.Members[0].StaffOffset == 0)
            return null;
        double first = group.Members[0].StaffOffset;
        for (int i = 1; i < group.Members.Length; i++)
            if (group.Members[i].StaffOffset != first)
                return null;
        return first;
    }

    /// <summary>How many <see cref="SolveLent"/> calls on this thread were answered from
    /// <see cref="s_solved"/> — the memo's liveness counter (tests).</summary>
    [ThreadStatic]
    internal static long t_solvedHits;

    /// <summary>One answered question of <see cref="s_solved"/>: <see cref="SolveLent"/>'s
    /// arguments as Bind reads them, copied, and the answer.</summary>
    private sealed class SolvedBeam
    {
        private readonly double[] _memberXs;
        private readonly double[]? _restXs;
        private readonly BeamCollision[] _collisions;
        private readonly int[]? _stemPositions;
        private readonly BeamQuantParameters? _parameters;
        private readonly MusicFontDesign? _headFont;
        private readonly double _lengthFraction;
        private readonly double _beamThickness;
        private readonly double _lineThickness;
        private readonly double _staffRadius;
        private readonly double? _beamLengthFraction;
        private readonly bool _noStemExtend;
        private readonly bool _uniformBeamedLength;
        private readonly double _staffSpace;

        public (double LeftY, double RightY, (double Left, double Right) OuterMemberStemXs) Answer { get; }

        public SolvedBeam(
            BeamGroup group, IReadOnlyList<double> itemXPositions, BeamQuantParameters? parameters,
            IReadOnlyList<BeamCollision>? collisions, IReadOnlyList<int>? stemPositions,
            double lengthFraction, double beamThickness, MusicFontDesign? headFont,
            double lineThickness, double staffRadius, double? beamLengthFraction,
            IReadOnlyList<double>? restXPositions, bool noStemExtend, bool uniformBeamedLength,
            double staffSpace, (double, double, (double, double)) answer)
        {
            _memberXs = new double[group.Members.Length];
            for (int i = 0; i < _memberXs.Length; i++)
                _memberXs[i] = itemXPositions[group.Members[i].ItemIndex];
            _restXs = restXPositions?.ToArray();
            _collisions = collisions?.ToArray() ?? [];
            _stemPositions = stemPositions?.ToArray();
            _parameters = parameters;
            _headFont = headFont;
            _lengthFraction = lengthFraction;
            _beamThickness = beamThickness;
            _lineThickness = lineThickness;
            _staffRadius = staffRadius;
            _beamLengthFraction = beamLengthFraction;
            _noStemExtend = noStemExtend;
            _uniformBeamedLength = uniformBeamedLength;
            _staffSpace = staffSpace;
            Answer = answer;
        }

        public bool Matches(
            BeamGroup group, IReadOnlyList<double> itemXPositions, BeamQuantParameters? parameters,
            IReadOnlyList<BeamCollision>? collisions, IReadOnlyList<int>? stemPositions,
            double lengthFraction, double beamThickness, MusicFontDesign? headFont,
            double lineThickness, double staffRadius, double? beamLengthFraction,
            IReadOnlyList<double>? restXPositions, bool noStemExtend, bool uniformBeamedLength,
            double staffSpace)
        {
            if (!ReferenceEquals(parameters, _parameters) || !ReferenceEquals(headFont, _headFont)
                || !Same(lengthFraction, _lengthFraction) || !Same(beamThickness, _beamThickness)
                || !Same(lineThickness, _lineThickness) || !Same(staffRadius, _staffRadius)
                || beamLengthFraction.HasValue != _beamLengthFraction.HasValue
                || (beamLengthFraction.HasValue && !Same(beamLengthFraction.Value, _beamLengthFraction!.Value))
                || noStemExtend != _noStemExtend || uniformBeamedLength != _uniformBeamedLength
                || !Same(staffSpace, _staffSpace))
                return false;

            for (int i = 0; i < _memberXs.Length; i++)
                if (!Same(itemXPositions[group.Members[i].ItemIndex], _memberXs[i]))
                    return false;

            if ((restXPositions == null) != (_restXs == null))
                return false;
            if (restXPositions != null)
            {
                if (restXPositions.Count != _restXs!.Length)
                    return false;
                for (int i = 0; i < _restXs.Length; i++)
                    if (!Same(restXPositions[i], _restXs[i]))
                        return false;
            }

            // Bind reads a null collision list as an empty one.
            int collisionCount = collisions?.Count ?? 0;
            if (collisionCount != _collisions.Length)
                return false;
            for (int i = 0; i < collisionCount; i++)
            {
                var a = collisions![i];
                var b = _collisions[i];
                if (!Same(a.X, b.X) || !Same(a.MinY, b.MinY) || !Same(a.MaxY, b.MaxY)
                    || !Same(a.BasePenalty, b.BasePenalty))
                    return false;
            }

            if ((stemPositions == null) != (_stemPositions == null))
                return false;
            if (stemPositions != null)
            {
                if (stemPositions.Count != _stemPositions!.Length)
                    return false;
                for (int i = 0; i < _stemPositions.Length; i++)
                    if (stemPositions[i] != _stemPositions[i])
                        return false;
            }
            return true;
        }

        private static bool Same(double a, double b) =>
            BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);
    }

    /// <summary>Forgets the beam: the references dropped, the numbers left to be overwritten
    /// by the next Bind, which writes every cell it reads.</summary>
    private void Release()
    {
        _collisions = Array.Empty<BeamCollision>();
        _collisionPoints.Clear();
    }

    /// <summary>The constructor's body: binds the problem to one beam. Every per-member table
    /// is grown to the group (ScratchArray) and written in full; the two-cell arrays and the
    /// collision list are reused.</summary>
    private void Bind(
        BeamGroup group,
        IReadOnlyList<double> itemXPositions,
        BeamQuantParameters? parameters,
        IReadOnlyList<BeamCollision>? collisions,
        IReadOnlyList<int>? stemPositions,
        double lengthFraction,
        double beamThickness,
        MusicFontDesign? headFont,
        double lineThickness,
        double staffRadius,
        double? beamLengthFraction,
        IReadOnlyList<double>? restXPositions,
        bool noStemExtend,
        bool uniformBeamedLength,
        double staffSpace)
    {
        _group = group;
        _staffSpace = staffSpace;
        _memberCount = group.Members.Length;
        _parameters = parameters ?? EngravingStyle.CurrentBeamParameters;
        var suppliedCollisions = collisions ?? Array.Empty<BeamCollision>();

        // Compute basic values. LILYPOND-REF: lily/beam-quanting.cc:419 x_span_ =
        // beams[i]->spanner_length() — the quanter's x-span is the beam's whole drawn
        // length (edge to edge), NOT the stem-to-stem span. The beam extends half a
        // stem thickness past each outer stem (lily/beam.cc:631 horizontal_[dir] +=
        // dir*stem_width/2), so the endpoints sit beyond the notes and the least-squares
        // seed dy = slope * x_span is a touch larger than the stem-to-stem dy. That
        // small difference is what lets LP land on a slightly steeper quant for gentle
        // beams; measuring stem-to-stem instead flattened them by ~one quant step.
        //
        // LILYPOND-REF: lily/beam-quanting.cc:313-315, where Beam_scoring_problem fills
        // stem_xpositions_ — it reads s->relative_coordinate (common[X_AXIS], X_AXIS), and a
        // Stem DOES declare an X-offset: scm/define-grobs.scm:3471 declares
        // (X-offset . ly:stem::offset-callback), whose body is lily/stem.cc:1090-1114
        // Stem::offset_callback ("move the stem to right of the notehead if it is up").
        // ⚠️ MEASURED, not read (audit/lp-geometry/probes/beam-stem-x.ly): the X-offset is
        // 1.2392 for an up stem and 0.065 for a down one, and the Beam's own X-positions run
        // from the first stem's left EDGE to the last stem's right edge. So LilyPond's frame
        // is [stem(0) - w/2 … stem(n-1) + w/2] and this one is [column(0) - w/2 …].
        // ⚠️ An earlier handoff recorded "a Stem declares no X-offset at all
        // (scm/define-grobs.scm:3429-3470)" and told the next hand not to fix this. That
        // range ends ONE LINE above the X-offset. The claim is FALSE; do not restore it.
        //
        // With every member pointing the same way the offset is a constant: it translates the
        // whole frame and cancels out of the span, the slope, the least squares AND the drawn
        // positions alike, so only a KNEE can see it.
        // ⚠️ IT COULD NOT LAND ALONE, AND DID NOT. The frame was tried by itself twice and
        // each time it moved beam.quant.knee.left from -0.000586 to +0.19 and took the kneed
        // bar of showcase/05-special-techniques off LilyPond's exact (0.19 . 0.81). The cause
        // was never the frame: it was the SPACING underneath it. LilyPond widens the column
        // gap where a beam's stems change direction (knee_correction, ported in
        // SpacingRules.KneeCorrection), and without it `c'8 c' c' c'''` had its last gap at
        // 2.58 against LilyPond's 3.6784, so the least squares fitted a different slope in
        // EITHER frame. The two are ONE claim and are committed together; splitting them
        // regresses both readings, which is how it is known that they are one claim.
        _leftX = StemXOf(0);
        _rightX = StemXOf(group.Members.Length - 1);
        // The outer MEMBER stems — the frame Solve answers in (AtOuterStems), before a
        // bracketed rest widens the scored span below. BeamLayout carries them as
        // LeftStemX/RightStemX so every reader of the beam face interpolates in this frame.
        OuterMemberStemXs = (_leftX, _rightX);
        // …and a bracketed REST at either end is one of the beam's stems, so the span the
        // beam is scored over is the span it is drawn over. LilyPond scores in exactly that
        // frame: x_span_ is the beam's own extent (lily/beam-quanting.cc:419), which
        // lily/beam.cc:631 built from the outer STEMS, invisible ones included. Scoring a
        // shorter span than the renderer draws puts the quanted line at the wrong Y once the
        // renderer interpolates it across the real ends.
        if (restXPositions != null && restXPositions.Count == group.RestStems.Length)
        {
            for (int r = 0; r < group.RestStems.Length; r++)
            {
                if (!group.RestStems[r].BracketBound) continue;
                if (group.RestStems[r].BeforeMember == 0)
                    _leftX = Math.Min(_leftX, restXPositions[r]);
                else if (group.RestStems[r].BeforeMember == group.Members.Length)
                    _rightX = Math.Max(_rightX, restXPositions[r]);
            }
        }
        // The stem's own x, not its column's — LayoutUtilities.BeamMemberStemX is the single
        // house the renderer and the collision collector already read, so the beam is scored
        // in the frame it is drawn in (BeamStemFrameTests asserts the two agree).
        // Per MEMBER head shape: a two-note tremolo pair beams HALF notes
        // (BeamDetector.IsBeamable), whose attachment is 0.073200 further out than a black
        // head's — so this cannot be lifted out of the loop as one offset for the group.
        // A WHOLE-note display pair's stem is invisible and stands at the head's CENTRE,
        // not at an attachment edge (LayoutUtilities.InvisibleStemX).
        double StemXOf(int i) =>
            LayoutUtilities.BeamMemberStemX(group, i, itemXPositions[group.Members[i].ItemIndex], headFont);
        double halfBeamOverhang = EngravingDefaults.StemThickness / 2.0;
        _xSpan = (_rightX - _leftX) + 2 * halfBeamOverhang; // spanner length

        // Extract stem positions (in staff positions), inset half the overhang from each
        // beam edge so the outer stems sit at [halfOverhang, _xSpan - halfOverhang].
        _stemXPositions = ScratchArray.Grow(_stemXPositions, _memberCount);
        _headMin = ScratchArray.Grow(_headMin, _memberCount);
        _headMax = ScratchArray.Grow(_headMax, _memberCount);
        _memberBeamCounts = ScratchArray.Grow(_memberBeamCounts, _memberCount);
        _maxBeamCount = 0;

        for (int i = 0; i < group.Members.Length; i++)
        {
            var member = group.Members[i];
            _stemXPositions[i] = (StemXOf(i) - _leftX) + halfBeamOverhang;
            if (stemPositions != null)
            {
                // Tab: the note's STRING line is its stem position; a single digit
                // has close == far, so both concaveness heads use the same value.
                _headMin[i] = _headMax[i] = stemPositions[i];
            }
            else
            {
                _headMin[i] = member.HeadPositionMin;
                _headMax[i] = member.HeadPositionMax;
            }
            _memberBeamCounts[i] = Math.Max(1, member.BeamCount);
            _maxBeamCount = Math.Max(_maxBeamCount, member.BeamCount);
        }

        // Which members are NORMAL stems — heads with duration-log ≥ 1 (half or shorter).
        // A whole-note (or breve) display pair — the only way a whole head ever beams
        // (BeamDetector.IsBeamable) — has an INVISIBLE stem: it feeds neither the
        // least-squares seed, the damping, the region shift, the edge quant range nor
        // the stem-length scoring. The pair machinery makes this all-or-nothing (both
        // notes carry the pair's one display value).
        // LILYPOND-REF: lily/stem.cc:370-377 is_normal_stem — head_count () &&
        //   duration-log >= 1; lily/beam-quanting.cc:299 is_normal_.push_back.
        _isNormal = ScratchArray.Grow(_isNormal, _memberCount);
        _normalStemCount = 0;
        for (int i = 0; i < group.Members.Length; i++)
        {
            _isNormal[i] = GlyphMetrics.NoteValueOf(group.ItemOf(i)) >= 2;
            if (_isNormal[i])
                _normalStemCount++;
        }

        // A beam with no normal stems sees NO covered grobs at all: LilyPond's
        // collision engraver spans the beam vertically from its NORMAL stems, and an
        // empty span admits nothing — the accidental of a whole-note pair's right
        // chord never becomes a quanting collision (the beam instead SHORTENS past
        // it, via the accidental branch of the gap — see the renderer's clamp).
        // LILYPOND-REF: lily/beam-collision-engraver.cc:128-135 vertical_span —
        //   finalize builds it from the "normal-stems" set alone.
        _collisions = _normalStemCount == 0
            ? Array.Empty<BeamCollision>()
            : suppliedCollisions;

        _beamDir = group.StemUp ? 1 : -1;

        // LILYPOND-REF: beam-quanting.cc:333 is_knee_
        _isKnee = group.IsKnee;

        // Per-member beam directions for kneed beams
        _memberBeamDirs = ScratchArray.Grow(_memberBeamDirs, _memberCount);
        for (int i = 0; i < group.Members.Length; i++)
        {
            _memberBeamDirs[i] = group.Members[i].MemberStemUp ? 1 : -1;
        }

        // LILYPOND-REF: lily/beam.cc:1517-1532 Beam::get_direction_beam_count — one pass over
        //   the stems, taking the maximum multiplicity within each direction. Held rather than
        //   recomputed per call: both readers below already walk the members once.
        _directionBeamCounts[0] = 0;
        _directionBeamCounts[1] = 0;
        for (int i = 0; i < group.Members.Length; i++)
        {
            int stemDir = StemDirOf(i);
            int slot = stemDir > 0 ? 1 : 0;
            _directionBeamCounts[slot] = Math.Max(_directionBeamCounts[slot], _memberBeamCounts[i]);
        }

        // Beam-level forced-direction shortening applied to every stem's ideal beam Y.
        _beamShorten = ComputeBeamShorten();

        // LILYPOND-REF: beam-quanting.cc edge_beam_counts_ / edge_dirs_ —
        // forbidden-quant checks run per beam END with that end's own beam
        // count and stem direction (they differ for e.g. c16 d8 and knees).
        // With NO normal stems the edge dirs stay CENTER (0) — LilyPond only fills
        // edge_dirs_ when normal_stem_count_ is nonzero (beam-quanting.cc:327-330),
        // and the forbidden-quant gap then degenerates to a point: only a candidate
        // whose y sits EXACTLY on a staff line is charged.
        // LILYSHARP-OWN: LilyPond's charge there is 0/0 = NaN (dist/gap.length()
        // both zero — probe-whole-quants3 prints "Fl nan"), and NaN demerits poison
        // its heap ordering; Lily#'s existing max(gapLength, eps) guard makes the
        // same charge FINITE (0.39×extra). Same losers on every measured case, but
        // the NaN pathway itself is deliberately not reproduced.
        _edgeBeamCounts[0] = _memberBeamCounts[0];
        _edgeBeamCounts[1] = _memberBeamCounts[_memberCount - 1];
        if (_normalStemCount == 0)
        {
            _edgeDirs[0] = 0;
            _edgeDirs[1] = 0;
        }
        else if (_isKnee)
        {
            _edgeDirs[0] = _memberBeamDirs[0];
            _edgeDirs[1] = _memberBeamDirs[_memberCount - 1];
        }
        else
        {
            _edgeDirs[0] = _beamDir;
            _edgeDirs[1] = _beamDir;
        }

        // LILYPOND-REF: lily/beam-quanting.cc:232-234
        // Calculations are in staff-space units
        _beamThickness = beamThickness;                         // 0.48 staff spaces full size
        _lineThickness = lineThickness;                         // 0.1 staff spaces full size
        // The staff's own (EngravingDefaults.StaffRadius: the outer lines' span over four):
        // 2.0 for five lines, 1.0 for the timbales pair, 0 for one line.
        // LILYPOND-REF: lily/beam-quanting.cc:335 staff_radius_ = Staff_symbol_referencer::staff_radius.
        _staffRadius = staffRadius;
        // Derived from THIS beam's thickness, fraction and count, not the full-size constant:
        // lily/beam.cc:130-145 Beam::get_beam_translation reads all three off the grob.
        // ⚠️ TWO length-fractions, because LilyPond reads two grobs. The BEAM's is read by
        // lily/beam.cc:136 get_beam_translation and by lily/beam-quanting.cc:80-87
        // Beam_quant_parameters::fill; the STEM's by lily/stem.cc:1159-1160 calc_stem_info.
        // They agree for a grace,
        // where scm/music-functions.scm:635-648 sets both — and they do NOT for a TAB staff, where
        // ly/engraver-init.ly:1238 overrides the Beam's alone (0.62) and \tabFullNotation
        // hands the Stem its ordinary details back.
        _beamLengthFraction = beamLengthFraction ?? lengthFraction;
        // LILYPOND-REF: lily/beam-quanting.cc:110-117 Beam_quant_parameters::fill —
        //   COLLISION_PADDING = the collision-padding detail × sqr (the BEAM's length-fraction):
        //   "for grace notes, beams get scaled down to 80%, but glyphs go down to 63% … we take
        //   the square of the length fraction". It reads the beam grob's property, so a TAB
        //   beam (0.62, ly/engraver-init.ly) is scaled too, not only a grace one. Until
        //   2026-09-24 Lily# scored every beam at the bare 0.35 (HANDOFF §2 R9⒝).
        _collisionPadding = _parameters.CollisionPadding * _beamLengthFraction * _beamLengthFraction;
        _beamTranslation = EngravingDefaults.BeamTranslationOf(
            beamThickness, _beamLengthFraction, _maxBeamCount, lineThickness);
        _lengthFraction = lengthFraction;
        // ⚠️ no-stem-extend TRAVELS WITH THE FRACTION BUT IS NOT THE FRACTION. LilyPond guards
        // calc_stem_info's two staff-boundary clamps with it exactly as it guards the unbeamed
        // rule (lily/stem.cc:1233-1235 against :591-593), and general-grace-settings states it
        // for a grace where \name CueVoice does not — so a grace BEAM is not dragged toward
        // the staff either. See StemDetails.NoStemExtend.
        _stemDetails = lengthFraction == 1.0 && !noStemExtend
            ? StemDetails.Default
            : StemDetails.Default with
              {
                  LengthFraction = lengthFraction,
                  NoStemExtend = noStemExtend,
              };
        // A tab beam's one-beam stems take the two-beam length (see the parameter's remark).
        if (uniformBeamedLength)
            _stemDetails = ReferenceEquals(_stemDetails, EngravingStyle.DefaultStemDetails)
                ? s_uniformBeamedDetails
                : _stemDetails with { BeamedLengths = OneBeamAtTwoBeams(_stemDetails.BeamedLengths) };
        // LILYPOND-REF: lily/beam-quanting.cc:301-303 stem_infos_.push_back — one
        //   Stem::get_stem_info per stem, before any configuration is scored; every
        //   input (head, direction, direction beam count, thickness, translation, the
        //   stem details, knee, shorten) is settled above.
        _stemInfos = ScratchArray.Grow(_stemInfos, _memberCount);
        for (int i = 0; i < _memberCount; i++)
        {
            int dir = StemDirOf(i);
            _stemInfos[i] = StemCalculator.CalculateBeamedStemInfo(
                BeamSideHead(i), dir > 0, DirectionBeamCount(dir),
                _beamThickness, _beamTranslation, _stemDetails,
                isKnee: _isKnee, beamShorten: _beamShorten,
                // LILYPOND-REF: lily/stem.cc:1187-1194 height_of_my_trem (HANDOFF §2 R9⒢).
                tremoloFlags: StemCalculator.TremoloFlagCount(group.ItemOf(i)));
            // A member on another staff (@cross): its stem info is about THAT staff, and the
            // beam is read about its own — LilyPond's base_lengths_ carry the same difference.
            // LILYPOND-REF: lily/beam.cc:1146-1147 calc_stem_y — id = beam's y − stem's y.
            double staffOffset = group.Members[i].StaffOffset / 2.0;
            if (staffOffset != 0)
                _stemInfos[i] = _stemInfos[i] with
                {
                    IdealY = _stemInfos[i].IdealY + staffOffset,
                    ShortestY = _stemInfos[i].ShortestY + staffOffset,
                };
        }

        // The beam's own segments — the SAME maths the renderer draws with, so the ink a
        // collision is measured against is the ink that gets drawn. Their x is the
        // quanter's: _stemXPositions is already measured from the beam's drawn LEFT EDGE.
        // LILYPOND-REF: lily/beam-quanting.cc:362-365 segments_ — get_beam_segments, sorted,
        //   then shifted by (x_span_ − x_pos[LEFT]) into that same left-edge frame.
        // The walk interleaves the group's invisible rest stems between the members, as the
        // renderer's does — their clamped counts are what break a higher beam into beamlets
        // over the rest, and the segments scored must be the segments drawn. A rest never
        // reaches the stem scoring itself: LilyPond gates that on Stem::is_normal_stem
        // (lily/beam-quanting.cc:299, :1122), and the member arrays above hold only the
        // normal stems here too.
        var quantRests = group.RestStems;
        if (restXPositions == null || restXPositions.Count != quantRests.Length)
            quantRests = ImmutableArray<BeamRestStem>.Empty; // a caller without rest x
        // Lent (ListPool), and given back after the segments are built: CalcBeaming and
        // CalcBeamSegments read it as an IReadOnlyList, whose Count is the walk's own.
        var beaming = ListPool<BeamSubdivision.StemBeaming>.Rent();
        _memberBeaming = ScratchArray.Grow(_memberBeaming, group.Members.Length);
        {
            int r = 0;
            for (int i = 0; i <= group.Members.Length; i++)
            {
                while (r < quantRests.Length && quantRests[r].BeforeMember == i)
                {
                    beaming.Add(new BeamSubdivision.StemBeaming(
                        quantRests[r].CountLeft, quantRests[r].CountRight, _beamDir,
                        (restXPositions![r] - _leftX) + halfBeamOverhang));
                    r++;
                }
                if (i < group.Members.Length)
                    _memberBeaming[i] = beaming.Count;
                if (i < group.Members.Length)
                    beaming.Add(new BeamSubdivision.StemBeaming(
                        group.Members[i].BeamCountLeft, group.Members[i].BeamCountRight,
                        // The direction SharedRenderer.DrawBeams feeds the same call with. LilyPond
                        // asks every stem for its own (lily/beam.cc:524 get_grob_direction), which is
                        // the same answer off a knee; taking the renderer's spelling is what keeps
                        // the segments scored identical to the segments drawn.
                        _isKnee ? _memberBeamDirs[i] : _beamDir, _stemXPositions[i]));
            }
        }
        // Lent, and given back at the end of this constructor: the collision booking below is
        // its only reader (see BeamSubdivision.RentSegments).
        var segments = BeamSubdivision.RentSegments();
        var ranks = BeamSubdivision.CalcBeaming(beaming);
        _baseLengths = ScratchArray.Grow(_baseLengths, _memberCount);
        for (int i = 0; i < _memberCount; i++)
            _baseLengths[i] = _beamTranslation * ranks[_memberBeaming[i]].Multiplicity(StemDirOf(i));
        BeamSubdivision.CalcBeamSegments(
            beaming, ranks,
            EngravingDefaults.BeamletLength, EngravingDefaults.BeamletMaxLengthProportion,
            halfBeamOverhang, segments);
        segments.Sort(static (a, b) => a.XLeft.CompareTo(b.XLeft));

        // LILYPOND-REF: lily/beam-quanting.cc:386 init_instance_variables — the shift
        //   b[X_AXIS] += (x_span_ - x_pos[LEFT]):
        //   a covered grob's x is booked from the beam's drawn left edge, half a stem width
        //   left of the first stem (lily/beam.cc:631 horizontal_[dir] += dir*stem_width/2).
        //   The supply hands it over relative to that first STEM, so shift it here — the
        //   one place both frames are in view.
        _collisionPoints.Clear();
        // Indexed, not foreach: _collisions is an interface, so foreach would box an
        // enumerator on every beam — usually to walk an empty list (RULES §5.3).
        for (int i = 0; i < _collisions.Count; i++)
        {
            var c = _collisions[i];
            AddCollision(segments, c.X + halfBeamOverhang, c.MinY, c.MaxY, c.BasePenalty);
        }
        BeamSubdivision.GiveSegments(segments);
        ListPool<BeamSubdivision.StemBeaming>.Give(beaming);
    }

    /// <summary>
    /// Books one covered-grob edge as a collision, together with the y extent the beam
    /// itself occupies at that x.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:186-209 Beam_scoring_problem::add_collision —
    ///   walks the beam's segments, adds <c>vertical_count_ * beam_translation_</c> for
    ///   every segment whose horizontal extent contains x, and widens the result by half
    ///   the beam thickness. A rank is signed: it counts beam translations from the
    ///   primary line TOWARD that stem's noteheads (lily/beam.cc:477-478), so the stack
    ///   hangs on the correct side of a knee without asking for the beam's direction.
    /// <para>
    /// ⚠️ x may fall over NO segment (past the end of a beamlet stub, or outside the
    /// beam): the interval stays empty and the collision scores nothing, exactly as in
    /// LilyPond. There is no screen against the beam's span here — LilyPond dropped it
    /// (":189 We used to screen for quant range, but no more") and rejects a covered grob
    /// at collect time instead, by X BOX overlap (:381).
    /// </para>
    /// </remarks>
    private void AddCollision(
        List<BeamSubdivision.Segment> segments, double x, double yMin, double yMax, double scoreFactor)
    {
        // LILYPOND-REF: lily/beam-quanting.cc:192 c.beam_y_.set_empty () —
        //   flower/include/interval.hh:173-177 set_empty is [+∞, −∞].
        double beamYMin = double.PositiveInfinity;
        double beamYMax = double.NegativeInfinity;

        // LILYPOND-REF: lily/beam-quanting.cc:194-200 add_collision — segments_ is sorted
        //   by left edge, so the walk stops at the first segment starting right of x.
        for (int j = 0; j < segments.Count; j++)
        {
            var seg = segments[j];
            // Inclusive at both ends (flower Interval::contains), with a hair of tolerance:
            // the edge of a covered grob built from another stem of the same column — the box
            // of a beam ending where this one ends (AppendCoveredBeams) — reaches this segment's
            // end by a different sum and may miss it by an ulp, which LilyPond's one grob
            // coordinate never does. Lab sessions/p1113/c1 dropped the right edge that way.
            if (seg.XLeft - 1e-9 <= x && x <= seg.XRight + 1e-9)
            {
                double y = seg.Rank * _beamTranslation;
                beamYMin = Math.Min(beamYMin, y);
                beamYMax = Math.Max(beamYMax, y);
            }
            if (seg.XLeft > x)
                break;
        }

        // LILYPOND-REF: lily/beam-quanting.cc:201 c.beam_y_.widen (0.5 * beam_thickness_) —
        //   on an empty interval this widens [+∞, −∞] and leaves it empty.
        beamYMin -= 0.5 * _beamThickness;
        beamYMax += 0.5 * _beamThickness;

        // LILYPOND-REF: lily/beam-quanting.cc:205-207 y *= 1 / staff_space_; c.y_ = y —
        //   staff_space_ is 1 in this frame and the supply already speaks staff spaces.
        _collisionPoints.Add(new BeamCollisionPoint(x, yMin, yMax, beamYMin, beamYMax, scoreFactor));
    }

    /// <summary>
    /// The beam's forced-direction stem shortening: the ideal beam Y of every stem is
    /// pulled toward the staff by this amount (the shortest_y_ floor is NOT). LilyPond
    /// shortens stems forced away from their natural direction; the amount is a single
    /// beam property scaled by the fraction of stems that are forced.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc:1059-1090 Beam::calc_stem_shorten —
    ///   shorten = beamed-stem-shorten[beam_count-1] * staff_space * (forced/normal),
    ///   0 for knees. staff_space = 1 here.
    /// LILYPOND-REF: lily/beam.cc:1277-1293 Beam::forced_stem_count — a stem is forced
    ///   when its head is off the middle line (|chord_start_y| > 0.1) and its direction
    ///   differs from the note's default (natural) direction.
    /// </remarks>
    private double ComputeBeamShorten()
    {
        // LILYPOND-REF: lily/beam.cc:1068 — shortening looks silly for knee/x-staff beams.
        // ⚠️ A TAB beam is NOT exempt, and until 2026-09-05 it was here: "string lines have no
        // pitch default-direction". They have LilyPond's — a TabVoice stem's default-direction
        // is calc_default_direction over its fret digits' staff positions (which are the
        // string positions fed in as stemPositions above), and forced_stem_count reads exactly
        // that (beam.cc:1286-1291). MEASURED on 2.26.0 (scratch/p337/sugar3, Sugar.ly): the
        // pair E string (−2) + D string (+2) beams DOWN, the E stem is forced, the fraction is
        // 0.5 and the beam sits 0.75 ss (0.5 tab spaces) nearer the digits than the unshortened
        // ideal — the 0.94 of the 1.45 ss a tab system stood too tall (HANDOFF §1 第337 ⑺).
        if (_isKnee)
            return 0.0;

        double[] beamedStemShorten = StemDetails.Default.BeamedStemShorten; // (1.0 0.5 0.25)
        // LILYPOND-REF: lily/beam.cc:1082 robust_list_ref (beam_count - 1, shorten_list).
        int idx = Math.Clamp(_maxBeamCount - 1, 0, beamedStemShorten.Length - 1);

        int forced = 0;
        for (int i = 0; i < _memberCount; i++)
        {
            // |chord_start_y| > 0.1 excludes a head ON the middle line; chord_start_y is
            // the beam-side head in half-spaces, so that is exactly != 0.
            int headPos = BeamSideHead(i);
            int dir = StemDirOf(i);
            // LILYPOND-REF: lily/stem.cc:793-809 Stem::calc_default_direction —
            //   sign (ddistance - udistance) with udistance = hp[UP] and
            //   ddistance = -hp[DOWN]. A single note reduces to "below the line stems up";
            //   a chord asks which of its two extremes is FARTHER from the middle line,
            //   and a symmetric one (⑥'s <a c g'>) answers CENTER = no natural direction,
            //   which beam.cc:1289 then refuses to count as forced (`&& defdir`).
            int naturalDir = Math.Sign(-_headMin[i] - _headMax[i]);
            if (headPos != 0 && naturalDir != 0 && dir != naturalDir)
                forced++;
        }

        double forcedFraction = forced / (double)_memberCount;
        return beamedStemShorten[idx] * forcedFraction;
    }

    /// <summary>
    /// One member's stem direction: its own off a knee, the beam's otherwise.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc:524 get_grob_direction (stem) — LilyPond always asks the
    /// stem, and off a knee every stem answers the beam's own direction.
    /// </remarks>
    private int StemDirOf(int i) => _isKnee ? _memberBeamDirs[i] : _beamDir;

    /// <summary>
    /// The one head of a member that the quanter ever asks about: the EXTREME head in the
    /// stem's own direction — the top head of an up stem, the bottom head of a down one.
    /// A single note is its own extreme, so this is that note's staff position.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/stem.cc:1214-1215 calc_stem_info takes
    ///   <c>head_positions (me)[my_dir]</c> for note_start, and lily/stem.cc:114-122
    ///   chord_start_y takes <c>last_head</c>, which is
    ///   <c>extremal_heads (me)[direction]</c> (:225-231) — the SAME head. LilyPond has
    ///   exactly one "the chord's position" and this is it.
    /// <para>
    /// ⚠️ This replaced the arithmetic MEAN of the chord's heads, which is not a head at
    /// all and no LilyPond expression computes. It is the whole of divergence ⑥: for
    /// <c>&lt;a c g'&gt;</c> (heads -3, -1, +3) the mean is 0 and the beam-side head is +3,
    /// so the stem's floor came out at 0 + 2.24 instead of 1.5 + 2.24 = 3.74 and a quant a
    /// full staff space too low became legal. LilyPond charges 942.03 for it
    /// (<c>debug-beam-scoring</c> forced with <c>inspect-quants</c>); its own answer costs
    /// 5.91. Two comments in this file already ASSERTED this was the beam-side head while
    /// the mean was flowing through — see the quant_range_ note in GenerateQuants.
    /// </para>
    /// </remarks>
    private int BeamSideHead(int i) => StemDirOf(i) > 0 ? _headMax[i] : _headMin[i];

    /// <summary>
    /// The beam count a stem's IDEAL LENGTH is bought with — the maximum multiplicity among
    /// the stems pointing the same way, not the stem's own.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/stem.cc:1158 Beam::get_direction_beam_count (beam, my_dir), whose
    /// body is lily/beam.cc:1517-1532. It feeds three places in calc_stem_info — beamed-lengths
    /// (:1169), beamed-minimum-free-lengths (:1183) and height_of_my_beams (:1204) — and
    /// LilyPond's own comment at :1196-1202 says why it is a maximum: with the stem's own count
    /// the eighth of <c>a8[ a32]</c> would be shorter than the thirty-second and the beam would
    /// tilt, where it must be horizontal.
    /// <para>
    /// ⚠️ NOT the same number as <c>_edgeBeamCounts</c>, which is per-END and stays the stem's
    /// own (lily/beam-quanting.cc edge_beam_counts_): the forbidden-quant checks ask how many
    /// beam lines actually reach that end, and the ideal length asks how long the group's
    /// stems have to be. Two questions, two counts.
    /// </para>
    /// </remarks>
    private int DirectionBeamCount(int dir) => _directionBeamCounts[dir > 0 ? 1 : 0];

    /// <summary>
    /// Solves for the optimal beam position.
    /// Internally all Y are stored in staff-spaces (LilyPond's frame); the return
    /// value is converted to staff positions (half staff-spaces) for the caller.
    /// </summary>
    // LILYPOND-REF: lily/beam-quanting.cc:1018-1111 Beam_scoring_problem::solve()
    public (double leftY, double rightY) Solve()
    {
        // Phase 1: Calculate initial position via least-squares
        var (initialLeftY, initialRightY) = CalculateInitialPosition();
        _unquantedLeftY = initialLeftY;
        _unquantedRightY = initialRightY;
        _musicalDy = _unquantedRightY - _unquantedLeftY;

        // Phase 2: Apply slope damping based on concaveness
        // LILYPOND-REF: lily/beam-quanting.cc:744-775 slope_damping()
        ApplySlopeDamping();

        // Phase 3: Shift region to valid (avoid large collision objects)
        // LILYPOND-REF: lily/beam-quanting.cc:777-890 shift_region_to_valid()
        ShiftRegionToValid();

        // Phase 4: Generate quantized candidates
        // LILYPOND-REF: lily/beam-quanting.cc:892-954 generate_quants()
        var candidates = GenerateQuantCandidates();
        try
        {
            if (candidates.Count == 0)
                return AtOuterStems(_unquantedLeftY, _unquantedRightY);

            // The first scorer, applied to every candidate before the queue sees them: the
            // seeds' demerits are the start score / 1000, below any scored candidate, so the
            // lazy search pulled every one of them for this stage anyway — MEASURED (session
            // 608, the reader's corpus, 3,760 pitch keystrokes): 251 of 254 candidates a beam,
            // two thirds of the search's 376 steps each a dequeue and a re-enqueue. The winner
            // is the same: every scorer ADDS demerits (none is negative), so the first done
            // candidate the queue hands back has the least total either way; only candidates
            // tied at that total could come out in another order.
            for (int i = 0; i < candidates.Count; i++)
                OneScorer(candidates[i]);

            // Phase 5: Score using priority queue (lazy evaluation)
            // LILYPOND-REF: lily/beam-quanting.cc:1050-1083 — the best-first queue inside
            //   Beam_scoring_problem::solve: configurations are scored lazily, cheapest first.
            var best = BestFirstScorer.Solve(candidates, this, static (p, c) => p.OneScorer(c));

            return AtOuterStems(best.LeftY, best.RightY);
        }
        finally
        {
            // The winner is read above; the list is not (see t_candidates) — and neither are
            // the configurations, which become the next beam's spares (see t_spareConfigs).
            (t_spareConfigs ??= new List<BeamConfiguration>()).AddRange(candidates);
            candidates.Clear();
            t_candidates = candidates;
        }
    }

    /// <summary>
    /// The candidate configurations of finished beams, handed to the next beam's
    /// <see cref="GenerateQuantCandidates"/> instead of new ones.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 493, the runtime's allocation ticks by type over the reader's corpus):
    /// <see cref="BeamConfiguration"/> was 218,022 B a keystroke, 8.4% of the render — 237.66
    /// candidates a beam, 19 beams a keystroke, each a 48 B object dead as soon as
    /// <see cref="Solve"/> had read the winner's two numbers. Nothing outlives Solve: it returns
    /// doubles, the queue is cleared in BestFirstScorer's finally, and the list here. A reused
    /// configuration has every field set where it is taken (LeftY, RightY, Demerits,
    /// NextScorerTodo — all four), and the queue orders by demerits alone, so the search runs
    /// exactly as on new objects. WHAT IT RETAINS is the thread's largest candidate count
    /// (1,024 measured) at 48 B.
    /// </remarks>
    [ThreadStatic]
    private static List<BeamConfiguration>? t_spareConfigs;

    /// <summary>
    /// The candidate list <see cref="GenerateQuantCandidates"/> fills and
    /// <see cref="BestFirstScorer.Solve"/> reads, and the quant grid it is built from — lent
    /// from one pair the thread keeps between beams.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 463's census of the containers a constructor was told the size of,
    /// which session 457's skipped): 19.12 beams a keystroke over the reader's corpus, 237.66
    /// candidates each (max 1,024) and 17.57 quants — 41,181 B a keystroke, every list
    /// unreachable by the time the render returned. The configurations themselves are the
    /// winner's and the queue's, not the list's.
    /// <para>
    /// Renting takes the list out of the drawer (session 421's idiom), the clearing is on
    /// give, and the candidate list's give is in <see cref="Solve"/>'s finally, after the
    /// winner has been read. A nested or concurrent beam finds the drawer empty and builds.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static List<BeamConfiguration>? t_candidates;

    [ThreadStatic]
    private static List<double>? t_unshiftedQuants;

    /// <summary>
    /// Maps a beam line, given by its Y at the two beam EDGES (x = 0 and x = _xSpan),
    /// to the Y at the outer STEMS (first and last members, inset by half the beam
    /// overhang), then to staff positions for the caller. The internal quanter works
    /// in the beam-edge (spanner) frame; the renderer draws from the outer stems and
    /// re-adds the overhang, so it wants the Y at those stems, not at the edges.
    /// </summary>
    private (double leftY, double rightY) AtOuterStems(double leftEdgeY, double rightEdgeY)
    {
        double dy = rightEdgeY - leftEdgeY;
        double leftY = leftEdgeY + _stemXPositions[0] / _xSpan * dy;
        // By the member count, not [^1]: the table is the lent problem's and may be longer.
        double rightY = leftEdgeY + _stemXPositions[_memberCount - 1] / _xSpan * dy;
        // Staff-spaces (internal) → staff positions (caller contract: renderer beam.LeftY/2).
        return (leftY * 2.0, rightY * 2.0);
    }

    // ========================================
    // Initial Position (Least-Squares)
    // ========================================

    /// <summary>
    /// Calculates initial beam position based on stem ideal lengths.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:536-602 least_squares_positions()
    ///
    /// In staff-space units (LilyPond's native frame). The per-stem ideal beam Y
    /// comes straight from Stem_info (staff-spaces), then a least-squares fit runs
    /// through all ideal endpoints.
    /// </remarks>
    private (double leftY, double rightY) CalculateInitialPosition()
    {
        if (_memberCount < 1)
            return (0, 0);

        // A beam with NO normal stems — a whole-note tremolo pair — has no stem
        // lengths to fit: it seeds flat, one beam-stack past the extreme head on the
        // beam's own side, and the quanter's scorers (minus the stem ones) place it.
        // LILYPOND-REF: lily/beam-quanting.cc:539-543 least_squares_positions.
        // LILYPOND-REF: lily/beam-quanting.cc:485-510 no_visible_stem_positions.
        if (_normalStemCount == 0)
            return NoVisibleStemPositions();

        // Least-squares: find best fit line through ideal positions
        // LILYPOND-REF: lily/beam-quanting.cc:588-603
        // For kneed beams, use per-member stem direction so the ideal positions
        // naturally cluster in the gap between the two pitch groups.
        // The per-stem ideal beam Y comes from LilyPond's Stem_info (calc_stem_info),
        // NOT a flat 3.5-space length: it shortens stems near the staff and extends
        // far-from-staff stems toward the centre line, so the seed already matches
        // what ScoreStemLengths optimises against.
        // LILYPOND-REF: lily/stem.cc:1137-1266 calc_stem_info.
        // The ideal points are (_stemXPositions[i], _stemInfos[i].IdealY) — staff-spaces, the
        // native quanter frame — and are READ where they are, not copied into a list first.
        // MEASURED (session 457's census): that list was 19.12 a keystroke at 2.88 points each,
        // 2,296 B a keystroke, and nothing read it but this method and MinimiseLeastSquares.
        int idealCount = _memberCount;
        double firstIdealY = _stemInfos[0].IdealY;
        double lastIdealY = _stemInfos[idealCount - 1].IdealY;

        double leftY, rightY;

        // LILYPOND-REF: lily/beam-quanting.cc:551-580 least_squares_positions — the branch
        // BEFORE the least squares: when the ideal Y of the first and last stems agree there
        // is no least squares at all. The beam is flat at that ideal and least-squares-dy
        // (musical_dy_) is ZERO, which is what makes score_slope_direction demand a flat
        // beam and score_slope_musical charge every sloped candidate.
        // ⚠️ MEASURED, not read (audit/lp-geometry/probes/beam-least-squares.ly):
        // `c'8 d' e' c'` answers (0.81 . 0.81) with least-squares-dy 0 while the same
        // book ending on g' answers (0.81 . 2.0) with 1.997; and the three-stem knee
        // `c'8 c''' c'`, whose outer stems are the SAME note, is flat for this reason —
        // not because anything looked at the knee.
        // The equality is LilyPond's exact float compare: both sides come from the same
        // calc_stem_info expression, so equal inputs give a bit-identical answer.
        if (firstIdealY == lastIdealY)
        {
            // LILYPOND-REF: :562-575 — two stems that both reach the middle line have
            // equal ideals for a second reason, and a flat beam there reads as squashed;
            // LilyPond gives those an artificial half-thickness slope in the direction the
            // chord moves. chord_start_y is the head at the stem's own end
            // (lily/stem.cc:114-122 last_head).
            double chordLeft = ChordStartY(0);
            double chordRight = ChordStartY(idealCount - 1);
            if (firstIdealY == 0.0 && chordRight != chordLeft && idealCount == 2)
            {
                double half = _beamThickness / 2;
                bool rising = chordRight > chordLeft;
                leftY = rising ? -half : half;
                rightY = rising ? half : -half;
            }
            else
            {
                leftY = rightY = firstIdealY;
            }

            _musicalDy = rightY - leftY;
        }
        else
        {
            double slope, intercept;
            if (idealCount == 1 || _xSpan < 0.001)
            {
                slope = 0;
                intercept = firstIdealY;
            }
            else
            {
                // Least-squares linear regression
                MinimiseLeastSquares(_stemXPositions, _stemInfos, idealCount, out slope, out intercept);
            }

            // LILYPOND-REF: lily/beam-quanting.cc:590-597 least_squares_positions —
            //   minimise_least_squares (&slope, &y, ideals); dy = slope * x_span_;
            //   set_minimum_dy (beam_, &dy); unquanted_y_ = {y, (y + dy)}. The LEFT end is
            //   the least-squares intercept and the min-dy floor lengthens dy RIGHTWARD.
            //   Until session 395 this recentred the pair about its midpoint, half the bump
            //   off LilyPond whenever the floor bit, and gated the floor on |dy| > 0.001 where
            //   set_minimum_dy (:463-482) gates on dy != 0.0.
            leftY = intercept;
            double dy = slope * _xSpan;
            if (dy != 0.0)
                dy = MinimumDy(dy);
            rightY = leftY + dy;

            _musicalDy = dy;
        }

        // (No uniform "minimum stem length" shift here: LilyPond's least_squares_positions
        // ends at unquanted_y_, and the only stem floor it applies is shift_region_to_valid's
        // per-stem shortest_y_ (ShiftRegionToValid). A flat 2.5 ss floor stood here until
        // session 395 with no LilyPond counterpart.)

        return (leftY, rightY);
    }

    /// <summary>
    /// The flat seed for a beam whose every stem is invisible (a whole-note tremolo
    /// pair): the extreme head position in the beam's direction, pushed one beam
    /// translation per beam line (multiplicity + 1 = the beam count) further that way.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:485-510 no_visible_stem_positions —
    ///   <c>head_positions.linear_combination (dir)</c> is the united head interval's
    ///   extreme in the beam's direction (×0.5 half-spaces → spaces), and
    ///   <c>multiplicity.length () + 1</c> is the stems' beam count (their beaming
    ///   ranks run 0..count−1). The measured whole book: heads 5/6, dir down, 4 beams
    ///   → 2.5 − 0.8733×4 = −0.9933, which the quanter then lands on hang-from-middle
    ///   (−0.19), matching LilyPond's printed page exactly.
    /// </remarks>
    private (double leftY, double rightY) NoVisibleStemPositions()
    {
        int minPos = int.MaxValue, maxPos = int.MinValue;
        int multiplicity = 0;
        for (int i = 0; i < _memberCount; i++)
        {
            minPos = Math.Min(minPos, _headMin[i]);
            maxPos = Math.Max(maxPos, _headMax[i]);
            multiplicity = Math.Max(multiplicity, _memberBeamCounts[i]);
        }

        // ⚠️ × staff_space_ (:506), against a translation already divided by it — the quant
        //   range's mix (GenerateQuants); 1 on a notation staff.
        double y = (_beamDir > 0 ? maxPos : minPos) * 0.5 * _staffSpace
            + _beamDir * _beamTranslation * multiplicity;
        return (y, y);
    }

    /// <summary>
    /// Where a member's chord STARTS — the head at the far end of its own stem, in
    /// staff-spaces up from the middle line.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/stem.cc:114-122 Stem::chord_start_y — the position of
    ///   <c>last_head</c> (the head the stem's tip runs away from) times half a staff
    ///   space. Our head positions are half-spaces, so ×0.5 is the same conversion.
    /// </remarks>
    private double ChordStartY(int i)
    {
        int dir = _isKnee ? _memberBeamDirs[i] : _beamDir;
        return (dir > 0 ? _headMax[i] : _headMin[i]) * 0.5 + _group.Members[i].StaffOffset / 2.0;
    }

    /// <summary>
    /// Clamps |dy| up to the smallest quant step (the min of the sit/inter/hang
    /// beam positions), preserving sign, so damping never flattens a beam below
    /// it. Callers guard the near-zero case (a flat beam stays flat).
    /// </summary>
    // LILYPOND-REF: lily/beam-quanting.cc:462-482 set_minimum_dy()
    private double MinimumDy(double dy)
    {
        // Staff-spaces — identical to the QuantSit/Inter/Hang base positions.
        double sit = (_beamThickness - _lineThickness) / 2;
        double inter = 0.5;
        double hang = 1.0 - (_beamThickness - _lineThickness) / 2;
        double minDy = Math.Min(Math.Min(sit, inter), hang);
        return Math.Sign(dy) * Math.Max(Math.Abs(dy), minDy);
    }

    /// <summary>
    /// Least-squares linear regression through the first <paramref name="n"/> points
    /// (<paramref name="xs"/>[i], <paramref name="stemInfos"/>[i].IdealY).
    /// </summary>
    // LILYPOND-REF: lily/least-squares.cc minimise_least_squares()
    private static void MinimiseLeastSquares(
        double[] xs, StemInfo[] stemInfos, int n, out double slope, out double intercept)
    {
        double sumX = 0, sumY = 0, sumXY = 0, sumX2 = 0;
        for (int i = 0; i < n; i++)
        {
            double x = xs[i], y = stemInfos[i].IdealY;
            sumX += x;
            sumY += y;
            sumXY += x * y;
            sumX2 += x * x;
        }

        double denom = n * sumX2 - sumX * sumX;
        if (Math.Abs(denom) < 1e-10)
        {
            slope = 0;
            intercept = sumY / n;
        }
        else
        {
            slope = (n * sumXY - sumX * sumY) / denom;
            intercept = (sumY - slope * sumX) / n;
        }
    }

    // ========================================
    // Slope Damping
    // ========================================

    /// <summary>
    /// Applies slope damping based on concaveness.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:744-775 slope_damping()
    /// </remarks>
    private void ApplySlopeDamping()
    {
        // LILYPOND-REF: lily/beam-quanting.cc:747-748 slope_damping — fewer than two
        // NORMAL stems (a whole-note pair has zero) means no slope to damp.
        if (_memberCount <= 1 || _normalStemCount <= 1)
            return;

        double damping = _parameters.Damping;
        double concaveness = CalculateConcaveness();

        if (concaveness >= 10000 || damping >= 10000)
        {
            // Make beam horizontal
            // LILYPOND-REF: lily/beam-quanting.cc:755-757 slope_damping — unquanted_y_[LEFT]
            //   takes the RIGHT value and musical_dy_ goes to 0.
            _unquantedRightY = _unquantedLeftY;
            _musicalDy = 0;
            return;
        }

        if (damping > 0 && (damping + concaveness) > 0)
        {
            // LILYPOND-REF: lily/beam-quanting.cc:762-773 slope_damping — all staff-spaces.
            double dy = _unquantedRightY - _unquantedLeftY;

            // The geometric beam slope (ss/ss). Feeding tanh the true slope is
            // the whole point of the unit unification: pre-unification this saw
            // twice the slope (half-space dy over ss x_span) and over-damped.
            double slope = (_xSpan > 0.001) ? dy / _xSpan : 0;

            // LILYPOND-REF: lily/beam-quanting.cc:766 slope_damping — the tanh line itself.
            slope = BeamSlopeDampingFactor * Math.Tanh(slope) / (damping + concaveness);

            double dampedDy = slope * _xSpan;

            // Don't let damping flatten the beam below the smallest quant step.
            // LILYPOND-REF: lily/beam-quanting.cc:770 (set_minimum_dy).
            if (Math.Abs(dampedDy) > 0.001)
                dampedDy = MinimumDy(dampedDy);

            // LILYPOND-REF: lily/beam-quanting.cc:772-773 slope_damping — the damped dy is
            //   split evenly onto unquanted_y_'s two ends.
            _unquantedLeftY += (dy - dampedDy) / 2;
            _unquantedRightY -= (dy - dampedDy) / 2;
        }
    }

    /// <summary>
    /// Calculates beam concaveness.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:689-742 calc_concaveness()
    /// LILYPOND-REF: lily/beam-quanting.cc:618-663 is_concave_single_notes()
    /// LILYPOND-REF: lily/beam-quanting.cc:665-687 calc_positions_concaveness()
    /// </remarks>
    private double CalculateConcaveness()
    {
        // LILYPOND-REF: lily/beam-quanting.cc:696-697 — knees and cross-staff
        // beams are exempt from concaveness flattening (is_knee_ || is_xstaff_).
        if (_isKnee || _group.SpansStaves)
            return 0;

        if (_memberCount <= 2)
            return 0;

        // LILYPOND-REF: lily/beam-quanting.cc:709-725 calc_concaveness — for chords the close
        // head (beam side) and far head feed separate measures; single notes
        // have close == far.
        // ⚠️ Deliberately NOT BeamSideHead: LilyPond indexes these with the ONE
        // beam_dir it derives at :700-702, not with each stem's own direction, so
        // a knee's members do not each pick their own side here.
        // The two tables are the problem's own (grown, not fresh); the walks below read the
        // exact length as spans.
        _closeHeads = ScratchArray.Grow(_closeHeads, _memberCount);
        _farHeads = ScratchArray.Grow(_farHeads, _memberCount);
        var close = _closeHeads.AsSpan(0, _memberCount);
        var far = _farHeads.AsSpan(0, _memberCount);
        for (int i = 0; i < _memberCount; i++)
        {
            close[i] = _beamDir > 0 ? _headMax[i] : _headMin[i];
            far[i] = _beamDir > 0 ? _headMin[i] : _headMax[i];
        }

        // LILYPOND-REF: lily/beam-quanting.cc:729-739 is_concave_single_notes — the bowl check runs on
        // the close heads for UP beams, the far heads for DOWN beams.
        if (IsConcaveSingleNotes(_beamDir > 0 ? close : far, _beamDir))
            return 10000;

        // LILYPOND-REF: lily/beam-quanting.cc:736-738 calc_positions_concaveness — average of far and
        // close concaveness.
        return (CalcPositionsConcaveness(far, _beamDir)
                + CalcPositionsConcaveness(close, _beamDir)) / 2;
    }

    /// <summary>
    /// Determines whether notes form a concave pattern (bowl shape).
    /// </summary>
    // LILYPOND-REF: lily/beam-quanting.cc:618-663
    private static bool IsConcaveSingleNotes(ReadOnlySpan<int> positions, int beamDir)
    {
        int first = positions[0];
        int last = positions[^1];
        int coveringUp = Math.Max(first, last);
        int coveringDown = Math.Min(first, last);

        bool above = false;
        bool below = false;

        // Check if interior notes go above and below the covering interval
        for (int i = 1; i < positions.Length - 1; i++)
        {
            above = above || (positions[i] > coveringUp);
            below = below || (positions[i] < coveringDown);
        }

        // Both above and below = concave
        if (above && below)
            return true;

        // Check for direction reversal near extremes
        int dy = last - first;
        int closest = Math.Max(beamDir * last, beamDir * first);
        for (int i = 2; i < positions.Length - 1; i++)
        {
            int innerDy = positions[i] - positions[i - 1];
            if (Math.Sign(innerDy) != Math.Sign(dy)
                && (beamDir * positions[i] >= closest
                    || beamDir * positions[i - 1] >= closest))
                return true;
        }

        // Check if all interior notes are closer to beam than endpoints
        bool allCloser = true;
        for (int i = 1; i < positions.Length - 1; i++)
        {
            if (beamDir * positions[i] <= closest)
            {
                allCloser = false;
                break;
            }
        }

        return allCloser;
    }

    /// <summary>
    /// Calculates numerical concaveness for a set of positions.
    /// </summary>
    // LILYPOND-REF: lily/beam-quanting.cc:665-687
    private static double CalcPositionsConcaveness(ReadOnlySpan<int> positions, int beamDir)
    {
        double dy = positions[^1] - positions[0];
        double slope = dy / (positions.Length - 1);
        double concaveness = 0.0;

        for (int i = 1; i < positions.Length - 1; i++)
        {
            double lineY = slope * i + positions[0];
            concaveness += Math.Max(beamDir * (positions[i] - lineY), 0.0);
        }

        concaveness /= positions.Length;

        if (Math.Abs(dy) > 0.001)
            concaveness /= Math.Abs(dy);

        return concaveness;
    }

    // ========================================
    // Shift Region to Valid
    // ========================================

    /// <summary>
    /// Moves the unquanted beam so that the quants generated around it have a chance of
    /// satisfying every stem's length floor, and of clearing large collision objects.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:777-890 shift_region_to_valid(), line for line:
    /// <list type="number">
    /// <item>the FEASIBLE LEFT POINT — every stem's <c>shortest_y_</c> brought to the left end
    ///   along the beam's slope bounds the left Y from the stem's side (:790-808);</item>
    /// <item>the FORBIDDEN INTERVALS — a collision inside the beam's span that is at least 2.0
    ///   tall takes its Y extent, brought to the left end the same way, out of play
    ///   (:821-844); <c>Interval_minefield</c> pushes the seed point just past each one it
    ///   touches, downward and upward separately, until nothing moves (lily/interval-minefield.cc
    ///   :52-86, bulk 0);</item>
    /// <item>a side whose placement leaves the feasible left point goes to infinity (:859-863);
    ///   if both did, the beam takes <c>point_in_interval (feasible, 2.0)</c> — two spaces
    ///   inside a one-sided interval, the centre of a two-sided one (:440-450, :865-872);
    ///   otherwise the nearer of the two placements, down on a tie (:873-881).</item>
    /// </list>
    /// ✔ PORTED IN SESSION 572 (HANDOFF R9(a)). Until then this CLAMPED the seed onto the
    /// floor of the beam's own direction and never read the collisions: a seed under the floor
    /// sat ON it where LilyPond puts it 2.0 past it, a knee's two-sided interval was read from
    /// one side only, and a tall collision (a clef, a key or a time signature under the beam)
    /// never moved the region.
    /// </remarks>
    private void ShiftRegionToValid()
    {
        // LILYPOND-REF: lily/beam-quanting.cc:780-781 shift_region_to_valid — no
        // normal stems, nothing to keep reachable.
        if (_memberCount == 0 || _normalStemCount == 0)
            return;

        double beamDy = _unquantedRightY - _unquantedLeftY;
        double slope = _xSpan > 0.001 ? beamDy / _xSpan : 0;

        // LILYPOND-REF: lily/beam-quanting.cc:790-808 — feasible_left_point, full then
        // intersected with each stem's half-line flp[-dir] = left_y.
        double feasibleMin = double.NegativeInfinity;
        double feasibleMax = double.PositiveInfinity;
        for (int i = 0; i < _memberCount; i++)
        {
            // The per-stem shortest_y of calc_stem_info — NOT a flat 2.5-space length.
            // LILYPOND-REF: lily/beam-quanting.cc:796 (stem_infos_[i].shortest_y_).
            double leftY = _stemInfos[i].ShortestY - slope * _stemXPositions[i];
            if (StemDirOf(i) > 0)
                feasibleMin = Math.Max(feasibleMin, leftY);
            else
                feasibleMax = Math.Min(feasibleMax, leftY);
        }

        // LILYPOND-REF: lily/beam-quanting.cc:821-854 — the forbidden intervals of the tall
        // collisions within the span, sorted by lower edge, fed to a bulk-0 minefield that
        // starts as the seed point.
        const double minYSize = 2.0;
        double beamLeftY = _unquantedLeftY;
        double placeDown = beamLeftY, placeUp = beamLeftY;
        var forbidden = ListPool<(double Lo, double Hi)>.Rent();
        foreach (var c in _collisionPoints)
        {
            if (c.X < 0 || c.X > _xSpan)
                continue;
            if (c.MaxY - c.MinY < minYSize)
                continue;
            double dy = slope * c.X;
            forbidden.Add((c.MinY - dy, c.MaxY - dy));
        }
        if (forbidden.Count > 0)
        {
            forbidden.Sort(static (a, b) => a.Lo.CompareTo(b.Lo));
            // LILYPOND-REF: lily/interval-minefield.cc:52-86 Interval_minefield::solve — with
            // bulk 0 the widened placement is the point itself, so "touches" is containment.
            const double epsilon = 1.0e-10;
            bool dirty;
            do
            {
                dirty = false;
                for (int i = 0; i < forbidden.Count; i++)
                {
                    var (lo, hi) = forbidden[i];
                    // :68-69 — an edge at infinity sends that side's placement there, and
                    // does NOT mark the loop dirty (without this branch a -inf edge keeps
                    // "containing" the placement it just sent to -inf, and the loop never ends).
                    if (double.IsNegativeInfinity(lo))
                        placeDown = double.NegativeInfinity;
                    else if (lo <= placeDown && placeDown <= hi)
                    {
                        placeDown = lo - epsilon;
                        dirty = true;
                    }
                    if (double.IsPositiveInfinity(hi))
                        placeUp = double.PositiveInfinity;
                    else if (lo <= placeUp && placeUp <= hi)
                    {
                        placeUp = hi + epsilon;
                        dirty = true;
                    }
                }
            }
            while (dirty);
        }
        ListPool<(double Lo, double Hi)>.Give(forbidden);

        // LILYPOND-REF: lily/beam-quanting.cc:859-863 — a placement outside the feasible left
        // point can never be a candidate.
        if (!(feasibleMin <= placeDown && placeDown <= feasibleMax))
            placeDown = double.NegativeInfinity;
        if (!(feasibleMin <= placeUp && placeUp <= feasibleMax))
            placeUp = double.PositiveInfinity;

        bool feasibleEmpty = feasibleMin > feasibleMax;
        if (double.IsPositiveInfinity(placeUp) && double.IsNegativeInfinity(placeDown) && !feasibleEmpty)
        {
            // LILYPOND-REF: lily/beam-quanting.cc:865-872 + :440-450 point_in_interval (v, 2.0).
            beamLeftY = double.IsNegativeInfinity(feasibleMin) ? feasibleMax - 2.0
                : double.IsPositiveInfinity(feasibleMax) ? feasibleMin + 2.0
                : (feasibleMin + feasibleMax) / 2;
        }
        else if (!feasibleEmpty)
        {
            // LILYPOND-REF: lily/beam-quanting.cc:873-881 — the nearer one, DOWN on a tie.
            beamLeftY = Math.Abs(beamLeftY - placeDown) > Math.Abs(beamLeftY - placeUp)
                ? placeUp : placeDown;
        }
        // else: LilyPond warns "no viable initial configuration" and keeps the seed (:882-887).

        _unquantedLeftY = beamLeftY;
        _unquantedRightY = beamLeftY + beamDy;
    }

    // ========================================
    // Quant Generation
    // ========================================

    // The 4 base beam quant positions (staff spaces, relative to a staff line), single-homed
    // so the candidate generator and the forbidden-quant check derive them identically.
    // LILYPOND-REF: lily/beam-quanting.cc:908-912
    //   straddle: beam center on the staff line;  sit: beam edge touches the line from above;
    //   inter: beam center between lines;          hang: beam edge touches the line from below.
    private double QuantStraddle => 0.0;
    private double QuantSit => (_beamThickness - _lineThickness) / 2;
    private double QuantInter => 0.5;
    private double QuantHang => 1.0 - (_beamThickness - _lineThickness) / 2;

    /// <summary>
    /// Generates quantized beam position candidates.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:892-954 generate_quants()
    ///
    /// Uses the 4 base quant positions (<see cref="QuantStraddle"/>, <see cref="QuantSit"/>,
    /// <see cref="QuantInter"/>, <see cref="QuantHang"/>) so beams relate properly to staff lines.
    /// </remarks>
    private List<BeamConfiguration> GenerateQuantCandidates()
    {
        var regionSize = (int)_parameters.RegionSize;

        // LILYPOND-REF: lily/beam-quanting.cc:901-906
        // Knees and collisions are harder, try more possibilities
        if (_isKnee)
            regionSize += 2;
        if (_collisions.Count > 0)
            regionSize += 2;

        // LILYPOND-REF: lily/beam-quanting.cc:908-912 — the 4 base quant positions
        double[] baseQuants = { QuantStraddle, QuantSit, QuantInter, QuantHang };

        // LILYPOND-REF: lily/beam-quanting.cc:911-918 — with more than 4 beams
        // the outer beam (used for quanting) never meets the staff lines, but
        // pins the inner beams awkwardly; shift the quant grid to compensate.
        // LILYPOND-REF: :917 also requires length_fraction_ == 1.0 — a non-standard beam's
        //   grid is left where it is.
        double gridShift = 0.0;
        if (!_isKnee && _maxBeamCount > 4 && _beamLengthFraction == 1.0)
            gridShift = (_maxBeamCount - 4) * (1.0 - _beamTranslation);

        // LILYPOND-REF: lily/beam-quanting.cc:343-360 quant_range_ — at each
        // edge the beam may not come closer to the edge notehead than half a
        // staff space plus the stacked inner beams plus half the beam
        // thickness. The edge head is the beam-side one, as everywhere else
        // here; this note used to say the mean was flowing through and that the
        // bound was "merely looser, never tighter" — it is now LilyPond's.
        double[] quantMin = { double.NegativeInfinity, double.NegativeInfinity };
        double[] quantMax = { double.PositiveInfinity, double.PositiveInfinity };
        // LILYPOND-REF: lily/beam-quanting.cc:346-347 edge_stems — the range comes off
        // each edge's NORMAL stem (first_normal_stem/last_normal_stem); a beam of invisible stems
        // has none and keeps the full range, which is what lets a whole-note pair's
        // beam stack sit BETWEEN its heads. (The pair machinery makes invisibility
        // all-or-nothing, so per-edge first/last-normal never diverges from this.)
        for (int e = 0; e < 2 && _normalStemCount > 0; e++)
        {
            // LILYPOND-REF: lily/beam-quanting.cc:349-359 quant_range_ — heads[ed] + stem_offset.
            // ⚠️ THE HEAD AND THE HALF SPACE ARE TIMES THE STAFF'S SPACE, the stack and the
            //   thickness are not: :353 and :356 multiply by staff_space_ while :341 and :232
            //   have already divided the translation and the thickness by it ("TODO - why are we
            //   dividing by staff_space_?", :340). On a notation staff that is ×1 and nothing; on
            //   a tab (1.5) the range is wider than the beam's own frame. MEASURED (Lab
            //   sessions/p1449/q s5, LilyPond's inspect-quants card): a cue sixteenth from the
            //   A string forbids LilyPond every left end above −3.651, so it takes −3.917 where
            //   Lily#, ranging at ×1, took −3.083.
            int edgeMember = e == 0 ? 0 : _memberCount - 1;
            double headSS = (BeamSideHead(edgeMember) + _group.Members[edgeMember].StaffOffset) / 2.0 * _staffSpace;
            double widen = 0.5 * _staffSpace
                + (_edgeBeamCounts[e] - 1) * _beamTranslation
                + _beamThickness * 0.5;
            if (_edgeDirs[e] > 0)
                quantMin[e] = headSS + widen;
            else
                quantMax[e] = headSS - widen;
        }

        // Unquanted Y is already in staff-spaces (the quanting frame).
        double unquantedLeftSS = _unquantedLeftY;
        double unquantedRightSS = _unquantedRightY;

        // LILYPOND-REF: lily/beam-quanting.cc:927-932
        // SIZED: the loop below is a plain product with no filter — 2 * regionSize rows of
        // baseQuants — so the count is known before the first Add.
        var unshiftedQuants = t_unshiftedQuants ?? new List<double>();
        t_unshiftedQuants = null;
        unshiftedQuants.EnsureCapacity(2 * regionSize * baseQuants.Length);
        for (int i = -regionSize; i < regionSize; i++)
        {
            foreach (double bq in baseQuants)
                unshiftedQuants.Add(i + bq);
        }

        // One candidate edge Y, in staff-spaces: the truncated seed plus the quant, less the
        // grid shift where the quant leaves the 5-line staff. Both edges read the SAME shape
        // and each reads only its OWN quant — which is the whole reason the count below is a
        // product (a local function, never a delegate, so it carries no closure object).
        // LILYPOND-REF: lily/beam-quanting.cc:933-938 (the shift), :157-158 (the truncation).
        double EdgeY(int edge, double quant)
        {
            double unquanted = edge == 0 ? unquantedLeftSS : unquantedRightSS;
            double corr = gridShift != 0.0 && (unquanted + quant) * _edgeDirs[edge] > 2.5
                ? gridShift * _edgeDirs[edge]
                : 0.0;
            return (int)unquanted + quant - corr;
        }

        // LILYPOND-REF: lily/beam-quanting.cc:943-952 — drop candidates whose edge falls
        // outside the feasible quant range.
        bool OutOfRange(int edge, double y) => y < quantMin[edge] || y > quantMax[edge];

        // SIZED, and this is the finding: the i test reads only unshiftedQuants[i] and the j
        // test only unshiftedQuants[j], so the survivors of the i x j loop are exactly
        // (i that pass) x (j that pass) — the COUNT, not a bound. Counting them first walks
        // the quants once more and allocates nothing; hoisting the i test out of the inner
        // loop then saves work too, because it used to be re-evaluated once per j.
        // MEASURED (session 440, the owner's 231 books × 8 forward keystrokes): 237.66
        // configs a call, max 1,024, and 58,639 B a keystroke — 0.878% of one — spent
        // growing 4, 8, 16 ... to them.
        int leftPasses = 0, rightPasses = 0;
        for (int q = 0; q < unshiftedQuants.Count; q++)
        {
            if (!OutOfRange(0, EdgeY(0, unshiftedQuants[q])))
                leftPasses++;
            if (!OutOfRange(1, EdgeY(1, unshiftedQuants[q])))
                rightPasses++;
        }

        // LILYPOND-REF: lily/beam-quanting.cc:930-953 — the i x j loop over
        //   unshifted_quants that builds every candidate configuration.
        var candidates = t_candidates ?? new List<BeamConfiguration>();
        t_candidates = null;
        candidates.EnsureCapacity(leftPasses * rightPasses);
        var spares = t_spareConfigs ??= new List<BeamConfiguration>();
        for (int i = 0; i < unshiftedQuants.Count; i++)
        {
            double leftYSS = EdgeY(0, unshiftedQuants[i]);
            if (OutOfRange(0, leftYSS))
                continue;

            for (int j = 0; j < unshiftedQuants.Count; j++)
            {
                double rightYSS = EdgeY(1, unshiftedQuants[j]);
                if (OutOfRange(1, rightYSS))
                    continue;

                // Config is stored in staff-spaces (the quanting frame).
                double leftY = leftYSS;
                double rightY = rightYSS;

                // LILYPOND-REF: lily/beam-quanting.cc:162-163
                // Initial demerit based on distance from ideal (closer = better)
                double startScore = Math.Abs(unshiftedQuants[j]) + Math.Abs(unshiftedQuants[i]);
                // LILYSHARP-OWN: with no normal stems every flat off-line candidate
                // scores exactly zero beyond the start score, so ±0.19 around the
                // truncated seed tie to the last bit. LilyPond's winner there is
                // whatever its C++ heap pops first over equal keys — MEASURED twice
                // (chord-tremolo-whole's down beam and chord-tremolo m.1's up beam,
                // both print hang −0.19, the EARLIER-generated = lower-y config).
                // An infinitesimal lower-y preference reproduces that pick without
                // touching any distinguishable score.
                double tieBreak = _normalStemCount == 0
                    ? (leftYSS + rightYSS) * 1e-9
                    : 0.0;
                // A spare from an earlier beam (see t_spareConfigs), every field set here.
                BeamConfiguration config;
                if (spares.Count > 0)
                {
                    config = spares[^1];
                    spares.RemoveAt(spares.Count - 1);
                    config.LeftY = leftY;
                    config.RightY = rightY;
                }
                else
                {
                    config = new BeamConfiguration(leftY, rightY);
                }
                config.Demerits = startScore / 1000.0 + tieBreak;
                config.NextScorerTodo = (int)BeamScorer.SlopeIdeal;

                candidates.Add(config);
            }
        }

        unshiftedQuants.Clear();
        t_unshiftedQuants = unshiftedQuants;
        return candidates;
    }

    // ========================================
    // Scoring
    // ========================================

    /// <summary>
    /// Applies the next scorer to a configuration.
    /// </summary>
    // LILYPOND-REF: lily/beam-quanting.cc:956-989 one_scorer()
    private void OneScorer(BeamConfiguration config)
    {
        switch ((BeamScorer)config.NextScorerTodo)
        {
            case BeamScorer.SlopeIdeal:
                ScoreSlopeIdeal(config);
                break;
            case BeamScorer.SlopeDirection:
                ScoreSlopeDirection(config);
                break;
            case BeamScorer.SlopeMusical:
                ScoreSlopeMusical(config);
                break;
            case BeamScorer.HorizontalInter:
                ScoreHorizontalInter(config);
                break;
            case BeamScorer.Forbidden:
                ScoreForbiddenQuants(config);
                break;
            case BeamScorer.StemLengths:
                ScoreStemLengths(config);
                break;
            case BeamScorer.Collisions:
                ScoreCollisions(config);
                break;
        }
        config.NextScorerTodo++;
    }

    /// <summary>
    /// Penalizes deviation from ideal slope.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:1213-1232 score_slope_ideal()
    ///
    /// Uses shrink_extra_weight: |x| * (x &lt; 0 ? 1.5 : 1.0), where x is
    /// |damped slope| − |candidate slope|, so a too-steep candidate (x &lt; 0)
    /// takes the 1.5× weight: too-steep is penalized more than too-flat.
    /// </remarks>
    private void ScoreSlopeIdeal(BeamConfiguration config)
    {
        // LILYPOND-REF: lily/beam-quanting.cc:1216-1229 — staff-spaces.
        double dy = config.RightY - config.LeftY;
        double dampedDy = _unquantedRightY - _unquantedLeftY;

        double slopePenalty = _parameters.IdealSlopeFactor;

        // LILYPOND-REF: lily/beam-quanting.cc:1224-1226 — cross-staff beams tend
        // to use extreme slopes to get short stems; penalise the slope 10×.
        if (_group.SpansStaves)
            slopePenalty *= 10;

        // LILYPOND-REF: lily/beam-quanting.cc:1228-1230
        double diff = Math.Abs(dampedDy) - Math.Abs(dy);
        double dem = ShrinkExtraWeight(diff, 1.5) * slopePenalty;

        config.AddDemerit(dem, "Si");
    }

    /// <summary>
    /// Penalizes slope direction opposing damped direction.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:1173-1200 score_slope_direction()
    /// </remarks>
    private void ScoreSlopeDirection(BeamConfiguration config)
    {
        // LILYPOND-REF: lily/beam-quanting.cc:1176-1197 — staff-spaces. The
        // damped_dy/x_span slope below is now the true (ss/ss) slope compared
        // against ROUND_TO_ZERO_SLOPE; the sign tests are frame-invariant.
        double dy = config.RightY - config.LeftY;
        double dampedDy = _unquantedRightY - _unquantedLeftY;
        double dem = 0.0;

        // LILYPOND-REF: lily/beam-quanting.cc:1189-1200
        if (Math.Sign(dampedDy) != Math.Sign(dy))
        {
            if (Math.Abs(dy) < 0.001) // dy == 0 (horizontal candidate)
            {
                if (Math.Abs(dampedDy / Math.Max(_xSpan, 0.001)) > _parameters.RoundToZeroSlope)
                    dem += _parameters.DampingDirectionPenalty;
                else
                    dem += _parameters.HintDirectionPenalty;
            }
            else
            {
                dem += _parameters.DampingDirectionPenalty;
            }
        }

        config.AddDemerit(dem, "Sd");
    }

    /// <summary>
    /// Penalizes slope exceeding musical direction.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:1203-1210 score_slope_musical()
    /// </remarks>
    private void ScoreSlopeMusical(BeamConfiguration config)
    {
        // LILYPOND-REF: lily/beam-quanting.cc:1206-1209 — staff-spaces.
        double dy = config.RightY - config.LeftY;

        double dem = _parameters.MusicalDirectionFactor
                     * Math.Max(0.0, Math.Abs(dy) - Math.Abs(_musicalDy));

        config.AddDemerit(dem, "Sm");
    }

    /// <summary>
    /// Penalizes horizontal beams landing between staff lines.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:1247-1257 score_horizontal_inter_quants()
    ///
    /// Only applies to horizontal beams (dy == 0) within the staff.
    /// Penalizes beams positioned exactly between two staff lines.
    /// </remarks>
    private void ScoreHorizontalInter(BeamConfiguration config)
    {
        // LILYPOND-REF: lily/beam-quanting.cc:1247-1252 — staff-spaces
        // (staff_space_ = 1). Only penalize horizontal beams within the staff.
        double dy = config.RightY - config.LeftY;

        // ⚠️ The radius, the half space and the tolerance are times staff_space_ there too
        //   (:1248, :1250, :1251) — 1 on a notation staff; see the quant range in GenerateQuants.
        if (Math.Abs(dy) < 0.001 && Math.Abs(config.LeftY) < _staffRadius * _staffSpace)
        {
            // config.LeftY is in staff-spaces; staff lines at integer positions.
            // Penalize a beam sitting exactly between two lines (half-integer).
            double yShifted = config.LeftY - 0.5 * _staffSpace;
            double rounded = Math.Round(yShifted);
            if (Math.Abs(rounded - yShifted) < 0.01 * _staffSpace)
            {
                config.AddDemerit(_parameters.HorizontalInterQuantPenalty, "H");
            }
        }
    }

    /// <summary>
    /// Penalizes beams where secondary beams (16th+) sit on staff lines.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:1261-1367 score_forbidden_quants()
    ///
    /// For each beam end, checks whether the gap between adjacent beams
    /// contains a staff line. If so, adds a demerit.
    /// </remarks>
    private void ScoreForbiddenQuants(BeamConfiguration config)
    {
        // LILYPOND-REF: lily/beam-quanting.cc:1266-1268 — divided by the larger
        // EDGE beam count (not the global maximum over all members).
        // LILYPOND-REF: lily/beam-quanting.cc:80-87 Beam_quant_parameters::fill — and scaled
        //   DOWN by exp(-8·|1 − length-fraction|) first, with LilyPond's reason in its own
        //   words: "For stems that are non-standard, the forbidden beam quanting doesn't
        //   really work, so decrease their importance." A grace (fraction 0.8) therefore pays
        //   e^-1.6 = 0.2019 of the full charge, i.e. an extra_demerit of 1.0095 where a
        //   full-size beam of the same count pays 5.0.
        // ⚠️ MEASURED, not assumed: LilyPond's own score card for a flat grace quant shows
        //   Fs 2.02, and the Fs block below adds extra_demerit exactly twice
        //   (audit/lp-geometry/probes/beam-grace.ly score J through inspect-quants).
        double extraDemerit = _parameters.SecondaryBeamDemerit
            * Math.Exp(-8.0 * Math.Abs(1.0 - _beamLengthFraction))
            / Math.Max(Math.Max(_edgeBeamCounts[0], _edgeBeamCounts[1]), 1);

        double dem = 0.0;
        double eps = _parameters.BeamEps;

        // Check each beam end with that end's own beam count and direction.
        // LILYPOND-REF: lily/beam-quanting.cc:1273-1325
        for (int e = 0; e < 2; e++)
        {
            double endYSS = e == 0 ? config.LeftY : config.RightY; // already staff-spaces
            int stemDir = _edgeDirs[e];

            for (int j = 1; j <= _edgeBeamCounts[e]; j++)
            {
                // LILYPOND-REF: lily/beam-quanting.cc:1280-1294
                double gap1 = endYSS
                    - stemDir * ((j - 1) * _beamTranslation + _beamThickness / 2
                                  - _lineThickness / BeamGapFudgeFactor);
                double gap2 = endYSS
                    - stemDir * (j * _beamTranslation - _beamThickness / 2
                                  + _lineThickness / BeamGapFudgeFactor);

                double gapMin = Math.Min(gap1, gap2);
                double gapMax = Math.Max(gap1, gap2);
                double gapLength = gapMax - gapMin;

                // LILYPOND-REF: lily/beam-quanting.cc:1300-1322
                // Check if any staff line falls within the gap
                for (double k = -_staffRadius; k <= _staffRadius + eps; k += 1.0)
                {
                    if (k >= gapMin && k <= gapMax)
                    {
                        double dist = Math.Min(Math.Abs(gapMax - k), Math.Abs(gapMin - k));
                        dem += extraDemerit
                               * (BeamGapFixedDemerit + (1 - BeamGapFixedDemerit) * (dist / Math.Max(gapLength, eps)) * 2);
                    }
                }
            }
        }

        config.AddDemerit(dem, "Fl");

        // LILYPOND-REF: lily/beam-quanting.cc:1327-1366
        // Additional forbidden quants for 2+ beam counts
        dem = 0.0;
        if (Math.Max(_edgeBeamCounts[0], _edgeBeamCounts[1]) >= 2)
        {
            double straddle = QuantStraddle;
            double sit = QuantSit;
            double hang = QuantHang;
            // Staff-spaces; only sign/eps-tested against slope. LILYPOND-REF:
            // lily/beam-quanting.cc:1327-1366.
            double dy = config.RightY - config.LeftY;

            for (int e = 0; e < 2; e++)
            {
                double endYSS = e == 0 ? config.LeftY : config.RightY; // already staff-spaces
                int edgeDir = _edgeDirs[e];
                double frac = endYSS - Math.Floor(endYSS); // my_modf

                if (_edgeBeamCounts[e] >= 2
                    && Math.Abs(endYSS - edgeDir * _beamTranslation) < _staffRadius + 0.5)
                {
                    if (edgeDir > 0 && dy <= eps && Math.Abs(frac - sit) < eps)
                        dem += extraDemerit;
                    if (edgeDir < 0 && dy >= eps && Math.Abs(frac - hang) < eps)
                        dem += extraDemerit;
                }

                // LILYPOND-REF: lily/beam-quanting.cc:1352-1365 — the straddle
                // check is also gated by edge direction and slope sign.
                if (_edgeBeamCounts[e] >= 3
                    && Math.Abs(endYSS - 2 * edgeDir * _beamTranslation) < _staffRadius + 0.5)
                {
                    if (edgeDir > 0 && dy <= eps && Math.Abs(frac - straddle) < eps)
                        dem += extraDemerit;
                    if (edgeDir < 0 && dy >= eps && Math.Abs(frac - straddle) < eps)
                        dem += extraDemerit;
                }
            }
        }

        config.AddDemerit(dem, "Fs");
    }

    /// <summary>
    /// Penalizes stems that are too short or deviate from ideal length.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:1113-1171 score_stem_lengths()
    ///
    /// Uses asymmetric penalty (shrink_extra_weight) and divides by
    /// stem count for scale-free measurement.
    /// </remarks>
    private void ScoreStemLengths(BeamConfiguration config)
    {
        double limitPenalty = _parameters.StemLengthLimitPenalty;
        double lengthPen = _parameters.StemLengthDemeritFactor;

        // LILYPOND-REF: lily/beam-quanting.cc:1120-1121
        double[] score = { 0, 0 }; // [DOWN=0, UP=1]
        int[] count = { 0, 0 };

        for (int i = 0; i < _memberCount; i++)
        {
            // LILYPOND-REF: lily/beam-quanting.cc:1122-1123 score_stem_lengths — an
            // invisible stem (whole-note pair) has no length to score.
            if (!_isNormal[i])
                continue;

            double x = _stemXPositions[i];
            // LILYPOND-REF: lily/beam-quanting.cc:1127-1129 — all staff-spaces.
            double beamY = _xSpan > 0.001
                ? config.RightY * x / _xSpan + config.LeftY * (_xSpan - x) / _xSpan
                : (config.RightY + config.LeftY) / 2;

            // LILYPOND-REF: lily/beam-quanting.cc:1130 current_y = beam_y + base_lengths_[i] — the
            // stem's END, one stack past the primary for a knee's stem on the stack's far side.
            double currentY = beamY + _baseLengths[i];

            // For kneed beams, use per-member stem direction
            int memberDir = StemDirOf(i);
            int d = memberDir > 0 ? 1 : 0; // index into score array

            // Per-stem ideal/shortest beam Y — LilyPond's Stem_info, not a flat constant.
            // CalculateBeamedStemInfo returns staff-space Y, matching the ss
            // config frame directly (no conversion).
            // LILYPOND-REF: lily/stem.cc:1137 calc_stem_info;
            //               lily/beam-quanting.cc:1133-1137 score_stem_lengths — this
            //   reads the SAME stem_infos_ the seed does (they are built once, at
            //   beam-quanting.cc:303 stem_infos_.push_back), so the count here is the
            //   direction maximum for the same reason it is there. ⚠️ This site was
            //   MISSED when the maximum was ported: the seed moved and the scorer went
            //   on grading it against a floor built from each stem's own count, which
            //   is how an 8-32-8 beam kept a quant LilyPond charges 5000 × 0.11 for.
            double idealY = _stemInfos[i].IdealY;
            double shortestY = _stemInfos[i].ShortestY;

            // LILYPOND-REF: lily/beam-quanting.cc:1139-1140
            // Penalty for stems shorter than minimum
            double shortage = memberDir * (shortestY - currentY);
            score[d] += limitPenalty * Math.Max(0.0, shortage);

            // LILYPOND-REF: lily/beam-quanting.cc:1142-1143
            // Penalty for deviation from ideal
            double idealDiff = memberDir * (currentY - idealY);
            double idealScore = ShrinkExtraWeight(idealDiff, 1.5);

            // LILYPOND-REF: lily/beam-quanting.cc:1145-1149
            // Power function for knees: makes scoring strictly convex so that
            // symmetric knee beams have a unique optimum in the gap center.
            if (_isKnee)
                idealScore = Math.Pow(idealScore, 1.1);

            score[d] += lengthPen * idealScore;

            count[d]++;
        }

        // LILYPOND-REF: lily/beam-quanting.cc:1152-1155
        // Divide by number of stems, to make the measure scale-free.
        for (int d = 0; d < 2; d++)
            score[d] /= Math.Max(count[d], 1);

        // LILYPOND-REF: lily/beam-quanting.cc:1157-1169 — symmetric 2-stem knees
        // can tie; nudge the quanting toward the slope direction so the first
        // stem reads as the longer one.
        if (_isKnee && count[0] == count[1] && count[0] == 1)
        {
            int d = Math.Sign(_unquantedRightY - _unquantedLeftY);
            if (d != 0)
            {
                int idx = d > 0 ? 1 : 0;
                if (score[idx] < 1.0)
                    score[idx] += 0.01;
            }
        }

        config.AddDemerit(score[0] + score[1], "L");
    }

    /// <summary>
    /// Penalizes beam collisions with other objects.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-quanting.cc:1369-1401 Beam_scoring_problem::score_collisions —
    ///   the beam's own y extent at the collision's x is <c>center_beam_y + beam_y_</c>,
    ///   the distance is 0 when the two intervals meet, and the falloff is cubic in
    ///   <c>(COLLISION_PADDING − dist) / COLLISION_PADDING</c>.
    /// Everything here is in staff spaces, the frame the rest of the quanter speaks.
    /// </remarks>
    private void ScoreCollisions(BeamConfiguration config)
    {
        double demerits = 0.0;

        foreach (var collision in _collisionPoints)
        {
            // LILYPOND-REF: lily/beam-quanting.cc:1378-1379 center_beam_y = y_at (x, config);
            //   Interval beam_y = center_beam_y + collisions_[i].beam_y_
            double centerBeamY = config.GetYAt(collision.X + _leftX, _leftX, _xSpan);
            double beamYMin = centerBeamY + collision.BeamYMin;
            double beamYMax = centerBeamY + collision.BeamYMax;

            // LILYPOND-REF: lily/beam-quanting.cc:1381-1386 score_collisions — dist is 0
            //   while the intervals intersect (flower/include/interval.hh:212 is_empty is a
            //   STRICT >, so touching still counts), else the nearer of the two edges.
            double dist;
            if (beamYMin <= collision.MaxY && collision.MinY <= beamYMax)
                dist = 0.0;
            else
                dist = Math.Min(
                    IntervalDistance(beamYMin, beamYMax, collision.MinY),
                    IntervalDistance(beamYMin, beamYMax, collision.MaxY));

            // LILYPOND-REF: lily/beam-quanting.cc:1388-1397 scale_free, collision_demerit
            double scaleFree =
                Math.Max(_collisionPadding - dist, 0.0) / _collisionPadding;
            double collisionDemerit = collision.BasePenalty
                                     * Math.Pow(scaleFree, 3)
                                     * _parameters.CollisionPenalty;

            if (collisionDemerit > 0)
                demerits += collisionDemerit;
        }

        if (demerits > _parameters.BeamEps)
            config.AddDemerit(demerits, "C");
    }

    /// <summary>
    /// Distance from the interval [<paramref name="left"/>, <paramref name="right"/>] to
    /// the point <paramref name="t"/>; 0 when the point is inside.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: flower/include/interval.hh:130-138 Interval_t::distance.
    /// ⚠️ An EMPTY interval is [+∞, −∞] there, and this returns +∞ for it — which is
    /// what makes a collision the beam has no ink over score nothing (scale_free 0).
    /// </remarks>
    private static double IntervalDistance(double left, double right, double t)
    {
        if (t > right)
            return t - right;
        if (t < left)
            return left - t;
        return 0.0;
    }

    // ========================================
    // Utility
    // ========================================

    /// <summary>
    /// Asymmetric weight function: |x| if x >= 0, |x| * fac if x &lt; 0.
    /// </summary>
    // LILYPOND-REF: lily/beam-quanting.cc:123-127 shrink_extra_weight()
    private static double ShrinkExtraWeight(double x, double fac)
    {
        return Math.Abs(x) * (x < 0 ? fac : 1.0);
    }
}
