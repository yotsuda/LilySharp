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

using System;
using System.Collections.Immutable;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Layout;
using LilySharp.Core.Svg.Model;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// Detects beam groups from measures.
/// Based on Lilypond's beaming-pattern.cc and auto-beam-engraver.cc.
/// </summary>
/// <remarks>
/// LILYPOND-REF: lily/beaming-pattern.cc
/// LILYPOND-REF: lily/auto-beam-engraver.cc
///
/// A beam ends where <see cref="AutoBeamCheck"/> says it must — at the end of one of the
/// groups the meter's beamExceptions ask for, chosen by the SHORTEST duration in the beam so
/// far, and at the beats themselves when the meter offers no entry for that duration. So the
/// eighths of a 4/4 bar make two beams of four (the half-measure exception), its sixteenths
/// four of four (the beat), and the sixteenths of a 6/4 bar six of four (an exception FINER
/// than that meter's dotted-half beat).
/// </remarks>
internal sealed class BeamDetector
{
    /// <summary><see cref="CreateBeamGroup"/>'s stem candidates, lent from the thread between
    /// groups; see <see cref="ScratchArray"/> for the fill rule (only [0, stemCount) is
    /// written, and every reader takes that exact span).</summary>
    [ThreadStatic]
    private static StemCandidate[]? t_stemCandidates;

    /// <summary>
    /// Detects all beam groups in a score, across every voice.
    /// </summary>
    /// <remarks>
    /// Automatic beaming never crosses voices — each voice groups its own notes.
    /// Inside a <c>voice { }</c> span the stem direction is FORCED by voice (voice 1
    /// up, voice 2 down), mirroring the renderer's
    /// <see cref="VoiceDefaults.GetDefaultStemUpAt"/>, so a lower voice's beam sits
    /// below its notes. Measures the span does not reach keep the position-based
    /// direction — the forcing lives and dies with the span, so a monophonic section
    /// elsewhere in the part is untouched.
    /// LILYPOND-REF: lily/auto-beam-engraver.cc — one Beam per Voice context.
    /// LILYPOND-REF: scm/music-functions.scm:1042-1057 voicify-sublist / make-voice-props-set
    ///   — each <c>\\</c> sublist gets its own Voice context with the property set at its head.
    /// <para>
    /// With a <paramref name="memo"/> (the layout's per-measure memo,
    /// <c>SystemLayoutCache.BeamDetection</c>) the single-voice path replays the bars a
    /// previous keystroke detected; the multi-voice fan hands the memo down too, where the
    /// per-voice call's eligibility gate (a nonzero voice index, a direction callback)
    /// bypasses it — the same gate the collect probe's calls stand under.
    /// </para>
    /// </remarks>
    public ImmutableArray<BeamGroup> DetectBeamGroups(Score score, BeamDetectionMemo? memo = null)
    {
        if (score.Voices.Length <= 1)
            return DetectBeamGroups(score.Voice, score.TimeSignature, score.TupletBrackets, memo: memo);

        var all = ImmutableArray.CreateBuilder<BeamGroup>();
        for (int v = 0; v < score.Voices.Length; v++)
        {
            // A tuplet bounds beaming ONLY within its own voice — filtering by
            // VoiceIndex stops an upper voice's triplet from splitting a lower
            // voice's eighth run at the shared item index.
            var voiceTuplets = score.TupletBrackets.IsDefaultOrEmpty
                ? score.TupletBrackets
                : score.TupletBrackets.Where(t => t.VoiceIndex == v).ToImmutableArray();
            int voiceIndex = v;
            all.AddRange(DetectBeamGroups(
                score.Voices[v], score.TimeSignature, voiceTuplets,
                voiceIndex: v,
                forceStemUpAt: (mi, ii) => VoiceDefaults.GetDefaultStemUpAt(score.Voices, voiceIndex, mi, ii),
                memo: memo));
        }
        return all.ToImmutable();
    }

    /// <summary>
    /// Detects all beam groups in a voice.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc — beams may span barlines via manual <c>[</c>/<c>]</c>.
    /// Two passes:
    ///   1. Pre-pass: <see cref="DetectCrossMeasureManualBeams"/> scans the voice for
    ///      manual brackets that open in measure N and close in measure N+M, building
    ///      one cross-measure <see cref="BeamGroup"/> per matched pair.
    ///   2. Per-measure pass: <see cref="DetectBeamGroupsInMeasure"/> handles
    ///      single-measure manual + automatic beaming, skipping items already
    ///      consumed by the cross-measure pass.
    /// <para>
    /// ⑶ beamdirs (HANDOFF §1): with a <paramref name="memo"/>, the per-measure pass
    /// replays a previous detection of a content-identical measure instead of walking it
    /// again. SOUNDNESS — a single-measure detection is a pure function of exactly three
    /// inputs, all folded into the memo key: ⑴ the measure's position-independent
    /// detection inputs (<see cref="AddDetectionInputs"/> — the hand fold of everything
    /// <see cref="DetectBeamGroupsInMeasure"/>, <see cref="MeasureStartPosition"/> and
    /// <see cref="CreateBeamGroup"/> read off the measure; its remarks carry the field
    /// list, the cost argument and the Debug drift net), ⑵ the meter in EFFECT at the
    /// measure (the same effective-signature chain the live loop tracks — also what
    /// <see cref="BuildTupletSpans"/> prices the spans with), and ⑶ the tuplet brackets
    /// addressed to this measure index (content, in list order — the spans' other input).
    /// Auto beams never cross a bar line (<c>EndBeam()</c> runs at every measure end), so
    /// no other measure reaches into the result. The two NON-local regimes are gated out
    /// rather than keyed: a measure any cross-measure manual pair touches (the
    /// <c>consumed</c> set) detects live, and a caller supplying <paramref name="voiceIndex"/>
    /// ≠ 0 or a <paramref name="forceStemUpAt"/> (the Score entry's multi-voice fan — the
    /// direction forcing and the stored <c>VoiceIndex</c> would go stale) bypasses the memo
    /// entirely. Replayed groups are re-based to the live measure index; their members are
    /// index-addressed (<c>MeasureIndex</c> −1 = the group's), so nothing else in them is
    /// positional. The stale <c>BeamMember.DetectedItem</c> references a stored group carries
    /// are never read by the bake (<c>ResolveBeamStemDirections</c> addresses the LIVE measure
    /// by <c>ItemIndex</c>); the groups themselves are discarded after it. The LAYOUT's owner
    /// of a memo reads them, so it asks for a replayed group to answer
    /// <see cref="BeamGroup.ItemOf"/> from the live measure's items
    /// (<see cref="BeamDetectionMemo.ReplayWithLiveItems"/>, <see cref="BeamGroup.WithLiveItems"/>).
    /// </para>
    /// <para>
    /// ⚠️ BeamId stays OUT of the memo on purpose: identities are numbered by the bake, in
    /// group order, and the memo preserves that order exactly (cross-measure groups first,
    /// then per-measure groups measure by measure, manual before automatic within one) —
    /// which is what keeps a memo-served collect byte-identical to a from-scratch one.
    /// Guards: the incremental==full nets plus the beam-memo nets in
    /// <c>IncrementalCompilerTests</c> and the replay-vs-live equivalence net in
    /// <c>BeamDetectionMemoTests</c>.
    /// </para>
    /// </remarks>
    public ImmutableArray<BeamGroup> DetectBeamGroups(Voice voice, TimeSignature timeSignature,
        ImmutableArray<TupletBracketItem> tupletBrackets = default,
        int voiceIndex = 0, Func<int, int, bool?>? forceStemUpAt = null,
        BeamDetectionMemo? memo = null)
    {
        var beamGroups = RentGroupBuffer();
        // Lent from the thread (t_consumed) and given back cleared at the one exit below —
        // a set parked dirty would keep a previous voice's cross-measure items consumed.
        // MEASURED (session 534's tuple-container census at HEAD): 3.52 sets a keystroke,
        // every one empty at drain, 225 B of set objects each keystroke.
        var consumed = t_consumed ?? new HashSet<(int measureIndex, int itemIndex)>();
        t_consumed = null;

        // Every tuplet bracket resolved to its TIME SPAN — what LilyPond's beam engraver
        // hands the pattern as Tuplet_description. A beam that runs through one keeps the
        // boundary stems' flags CENTER and clamps their outward beamlets to the neighbour's
        // (lily/beaming-pattern.cc:524-540 at_span_start / at_span_stop), and ranks the
        // stems INSIDE one in WRITTEN proportions through the span stack
        // (BeamingPattern.SetRhythmicImportance).
        //
        // ⚠️ A TUPLET STILL NEVER BOUNDS A BEAM. Two sets used to live here — one that ended
        // a beam at every tuplet edge, one that suppressed the beat cut inside a tuplet —
        // and both were LILYSHARP-OWN inventions, falsified by measurement
        // (ledger beam.grouping.sixteenth-triplets.groups: LilyPond beams sixteenth triplets
        // in four groups of six, straight across the edge between two tuplets, where Lily#
        // drew eight of three; beam.grouping.offbeat-triplet.first-group: LilyPond runs one
        // beam of five through both edges of an off-beat triplet). What ends a beam between a
        // triplet and the plain eighths after it is the exception LOOKUP changing with the
        // run's shortest duration, which the one-pass check below now performs.
        var tupletSpans = BuildTupletSpans(voice, timeSignature, tupletBrackets);

        // Pass 1: cross-measure manual beams.
        DetectCrossMeasureManualBeams(voice, timeSignature, beamGroups, consumed,
            tupletSpans, voiceIndex, forceStemUpAt);

        // Pass 2: single-measure detection (skipping consumed items). The beam
        // grouping depends on the meter, which a mid-piece \time changes — track
        // the EFFECTIVE time signature per measure (a TimeSignatureChangeItem
        // carries the new meter from its measure onward) rather than beaming every
        // measure by the initial one (which beamed e.g. a 6/8 measure as 3/4).
        // LILYPOND-REF: lily/beaming-pattern.cc — beaming follows the current
        //   timeSignatureFraction / beatStructure.
        //
        // Memo eligibility (see the method remarks): the collect probe's shape only.
        bool memoEligible = memo != null && voiceIndex == 0 && forceStemUpAt == null;
        var bracketHashes = memoEligible ? BracketHashesByMeasure(tupletBrackets) : null;
        HashSet<int>? crossMeasureTouched = null;
        if (memoEligible && consumed.Count > 0)
        {
            crossMeasureTouched = new HashSet<int>();
            foreach (var (mi, _) in consumed)
                crossMeasureTouched.Add(mi);
        }

        // The meter the BEAT GRID is read from: the last METERED signature. `time none`
        // keeps the grid of the meter before it — LilyPond's \cadenzaOn sets only
        // Timing.timing, so timeSignature / beatStructure / beamExceptions stay the metered
        // ones and the FROZEN measurePosition is checked against them (the walk inside
        // DetectBeamGroupsInMeasure; a piece opening with `time none` checks against
        // LilyPond's default 4/4, which is the 4/4 the syntax falls back to).
        // LILYPOND-REF: scm/auto-beam.scm:82-90 default-auto-beam-check — beatBase,
        //   beatStructure and beamExceptions are read from the context, untouched by
        //   ly/property-init.ly cadenzaOn.
        var beamingMeter = MeteredMeter(timeSignature);
        for (int measureIndex = 0; measureIndex < voice.Measures.Length; measureIndex++)
        {
            var measure = voice.Measures[measureIndex];
            foreach (var item in measure.Items)
                if (item is TimeSignatureChangeItem { NewTime: { SenzaMisura: false } newTime })
                    beamingMeter = newTime;

            // The voice's last bar is asked one more question (DetectBeamGroupsInMeasure's
            // end-of-music arm) that the bar's content does not answer: a fourth key input.
            bool endsTheMusic = measureIndex == voice.Measures.Length - 1;
            if (memoEligible
                && (crossMeasureTouched == null || !crossMeasureTouched.Contains(measureIndex)))
            {
                long bracketsHash = 0;
                bracketHashes?.TryGetValue(measureIndex, out bracketsHash);
                long key = MeasureMemoKey(measure, beamingMeter, bracketsHash, endsTheMusic);
                if (memo!.TryGet(key, out var stored))
                {
#if DEBUG
                    // Every Debug hit re-detects live and compares — the drift net over
                    // AddDetectionInputs' hand-rolled read set (see its remarks).
                    VerifyReplayAgainstLiveDetection(stored, measure, measureIndex,
                        beamingMeter, consumed, tupletSpans, voiceIndex, forceStemUpAt, endsTheMusic);
#endif
                    // Re-base to the live measure index; everything else in a stored
                    // per-measure group is measure-local (members carry the −1 sentinel).
                    // The layout's owner also has the group answer ItemOf from the live items
                    // (its readers ask for them; the bake does not — see the memo).
                    foreach (var g in stored)
                        beamGroups.Add(memo.ReplayWithLiveItems
                            ? g.WithLiveItems(measure, measureIndex)
                            : g.MeasureIndex == measureIndex ? g : new BeamGroup(
                                g.Members, measureIndex, g.StartIndex, g.StemUp,
                                g.GrowDirection, g.VoiceIndex, g.RestStems));
                    continue;
                }
                int before = beamGroups.Count;
                DetectBeamGroupsInMeasure(measure, measureIndex, beamingMeter, beamGroups,
                    consumed, tupletSpans, voiceIndex, forceStemUpAt, endsTheMusic);
                var slice = ImmutableArray.CreateBuilder<BeamGroup>(beamGroups.Count - before);
                for (int g = before; g < beamGroups.Count; g++)
                    slice.Add(beamGroups[g]);
                memo.Store(key, slice.MoveToImmutable());
                continue;
            }

            DetectBeamGroupsInMeasure(measure, measureIndex, beamingMeter, beamGroups, consumed, tupletSpans, voiceIndex, forceStemUpAt,
                endsTheMusic);
        }

        // ToImmutableArray COPIES, so the accumulator is finished with here and not at the
        // caller's line.
        var detected = beamGroups.ToImmutableArray();
        GiveGroupBuffer(beamGroups);
        consumed.Clear();
        t_consumed = consumed;
        return detected;
    }

    /// <summary>The per-voice detection's consumed set, lent from the thread between voices;
    /// given back cleared (see the rent).</summary>
    [ThreadStatic]
    private static HashSet<(int measureIndex, int itemIndex)>? t_consumed;

    /// <summary>
    /// The accumulator
    /// <see cref="DetectBeamGroups(Model.Voice, Model.TimeSignature, ImmutableArray{Model.TupletBracketItem}, int, Func{int, int, bool?}, BeamDetectionMemo)"/>
    /// gathers a voice's beam groups into, lent from one list the thread keeps between
    /// detections.
    /// </summary>
    /// <remarks>
    /// MEASURED (session 457's census, Release, the reader's corpus, eight forward keystrokes
    /// a book): 3.53 detections a keystroke at 106.24 groups each (max 330), and all 6,528
    /// lists built were unreachable by the time the render that built them returned. The lists
    /// and their growth ladders were 9,345 B a keystroke, 0.23% of it.
    /// <para>
    /// WHY IT IS SAFE TO PARK: the return copies the list into an <see cref="ImmutableArray{T}"/>,
    /// and the per-measure slices the memo stores are their own arrays
    /// (<c>MoveToImmutable</c> on a builder sized to the slice) — nothing that outlives the
    /// detection points at the list. There is no early return between the rent and the give.
    /// </para>
    /// <para>
    /// RENTING TAKES THE LIST OUT OF THE DRAWER (session 421's idiom): a re-entrant detection
    /// would gather into its own list, a second thread has its own drawer, and a detection
    /// that throws loses the buffer instead of mixing it. THE CLEARING IS ON GIVE, not on rent
    /// (session 456), so a buffer parked dirty is observable — the next voice's detection
    /// would return the previous voice's beams ahead of its own.
    /// </para>
    /// <para>
    /// WHAT IT RETAINS is one list a thread at that thread's busiest voice — 330 groups,
    /// emptied, so it pins no measure.
    /// </para>
    /// </remarks>
    [ThreadStatic]
    private static List<BeamGroup>? t_groupBuffer;

    /// <summary>Takes the thread's group accumulator, or makes the thread's first.</summary>
    private static List<BeamGroup> RentGroupBuffer()
    {
        var groups = t_groupBuffer;
        if (groups is null)
            return new List<BeamGroup>();
        t_groupBuffer = null;
        return groups;
    }

    /// <summary>Puts a finished detection's accumulator back, emptied, with its capacity.</summary>
    private static void GiveGroupBuffer(List<BeamGroup> groups)
    {
        groups.Clear();
        t_groupBuffer = groups;
    }

    /// <summary>The metered signature a beat grid is read from: <paramref name="timeSig"/>
    /// itself, or for <c>time none</c> the 4/4 its syntax falls back to — LilyPond's default
    /// <c>timeSignature</c>, which \cadenzaOn leaves in place (see the remark at the
    /// per-measure walk in <see cref="DetectBeamGroups(Voice, TimeSignature, ImmutableArray{TupletBracketItem}, int, Func{int, int, bool?}?, BeamDetectionMemo?)"/>).</summary>
    private static TimeSignature MeteredMeter(TimeSignature timeSig)
        => timeSig.SenzaMisura ? new TimeSignature(timeSig.Beats, timeSig.BeatType, timeSig.BeatsText) : timeSig;

    /// <summary>Whether <paramref name="measure"/> holds the <c>time none</c> that froze the
    /// clock — then the walk freezes at that item; otherwise an unmetered measure is frozen
    /// from its first item, at <see cref="Measure.UnmeteredPosition"/>.</summary>
    private static bool HoldsTheFreeze(Measure measure)
    {
        foreach (var item in measure.Items)
            if (item is TimeSignatureChangeItem { NewTime.SenzaMisura: true })
                return true;
        return false;
    }

    /// <summary>The memo key of one measure's detection input (see the memo remarks on
    /// <see cref="DetectBeamGroups(Voice, TimeSignature, ImmutableArray{TupletBracketItem}, int, Func{int, int, bool?}?, BeamDetectionMemo?)"/>):
    /// the detection-input fold + the effective meter + the measure's tuplet brackets + whether the
    /// bar ends the voice's music (and then its end bar line: the end-of-music arm of
    /// <see cref="DetectBeamGroupsInMeasure"/> reads both, and no other bar reads either).</summary>
    private static long MeasureMemoKey(
        Measure measure, TimeSignature effectiveTimeSig, long bracketsHash, bool endsTheMusic)
    {
        var hc = new MeasureContentKey.Hash64();
        AddDetectionInputs(ref hc, measure);
        hc.Add(effectiveTimeSig);
        hc.Add(bracketsHash);
        hc.Add(endsTheMusic ? 1 + (int)measure.EndBarline : 0);
        return hc.ToHashCode();
    }

    /// <summary>
    /// Folds exactly the measure fields a single-measure detection reads — by hand, not
    /// through <see cref="MeasureContentKey.Of"/>'s reflection fold, because the key must
    /// cost far less than the walk it spares: the reflection fold (which boxes every
    /// property of every item) measured 10.5-11.6 ms per 1000 bars against a live
    /// detection of 7-17 ms (session 154, Release), cancelling the memo entirely.
    /// </summary>
    /// <remarks>
    /// The read set, field by field (each line names its reader in this class):
    /// <c>IsPickup</c> (<see cref="MeasureStartPosition"/>), <c>Unmetered</c> and
    /// <c>UnmeteredPosition</c> (the frozen clock of the walk); per item, in sequence: the
    /// item's KIND (a non-beamable item ends the beam and holds an index), sounding
    /// <c>Duration</c> (<see cref="GetDuration"/> — the position walk), <c>BaseDuration</c>
    /// (<see cref="IsBeamable"/>/<see cref="GetBeamCount"/>/<see cref="IsBeamedRest"/>),
    /// <c>HasBeamStart</c>/<c>HasBeamEnd</c> (manual ranges), <c>ForcedStemUp</c>
    /// (<see cref="ForcedStemUpOf"/>), <c>TremoloPairBeams</c>, head staff positions
    /// (<see cref="GetHeadRange"/> — direction, knees),
    /// <c>FeatherDirection</c> (grow direction), a rest's <c>IsSpacer</c>/
    /// <c>IsMultiMeasure</c>, a mid-measure \time item's <c>NewTime</c> (the
    /// effective-signature update), and every item's <c>BeamBreakBefore</c> (the walk: a
    /// syllable's first note ends the run), a stem's <c>IsCue</c> (<see cref="IsCueStem"/>),
    /// every item's <c>CrossStaffIndex</c> (the baked member's target staff), a breathing
    /// sign's <c>Type</c> (a caesura is skipped, a breath ends the beam) and whether a rest
    /// has a written <c>StaffPosition</c> (the rest stem's <c>PrePositioned</c>). Those four
    /// were missing until session 1433 (review 2026-12-21): two bars that differed only in a
    /// caesura against a breath took the first one's grouping in Release.
    /// <para>
    /// ⚠️ DRIFT GUARD: a hand-rolled read set can silently fall behind the readers
    /// (HANDOFF §2C's skip-list lesson), and a missing field here is a FALSE REUSE. Two
    /// nets stand on it: this list lives beside the readers it mirrors, and — the real
    /// teeth — every DEBUG-build memo hit re-detects the measure live and compares the
    /// whole bake-visible surface (<c>VerifyReplayAgainstLiveDetection</c>), so the
    /// entire Debug test suite doubles as an exhaustive replay-equivalence net. Release
    /// pays neither.
    /// ⚠️ That name is <c>&lt;c&gt;</c> and not a <c>cref</c> ON PURPOSE: the method is
    /// inside <c>#if DEBUG</c>, and the XML doc file is generated by the RELEASE build
    /// (LilySharp.Core.csproj) — where the symbol does not exist. A cref here resolves in
    /// the editor and fails only in the build that ships the docs.
    /// </para>
    /// </remarks>
    private static void AddDetectionInputs(ref MeasureContentKey.Hash64 hc, Measure measure)
    {
        hc.Add(measure.IsPickup);
        hc.Add(measure.Unmetered);
        AddFraction(ref hc, measure.UnmeteredPosition);
        hc.Add(measure.Items.Length);
        foreach (var item in measure.Items)
        {
            // The engraving voice ends an auto-beam run when it changes (see the walk).
            hc.Add((int)item.VoiceContext);
            // …and so does a note that starts a syllable in a `beaming syllabic` part.
            hc.Add(item.BeamBreakBefore);
            // The staff a head is drawn on (`@cross`): the baked member's target staff.
            hc.Add(item.CrossStaffIndex);
            switch (item)
            {
                case NoteItem n:
                    hc.Add(1);
                    // A cue stem and a full-size stem never share a beam (IsCueStem).
                    hc.Add(n.IsCue);
                    AddFraction(ref hc, n.Duration);
                    AddFraction(ref hc, n.BaseDuration);
                    hc.Add(n.HasBeamStart);
                    hc.Add(n.HasBeamEnd);
                    hc.Add(n.ForcedStemUp is { } nf ? (nf ? 2 : 1) : 0);
                    hc.Add(n.TremoloPairBeams);
                    hc.Add(n.StaffPosition);
                    hc.Add(n.FeatherDirection);
                    break;
                case ChordItem c:
                    hc.Add(2);
                    hc.Add(c.IsCue);
                    AddFraction(ref hc, c.Duration);
                    AddFraction(ref hc, c.BaseDuration);
                    hc.Add(c.HasBeamStart);
                    hc.Add(c.HasBeamEnd);
                    hc.Add(c.ForcedStemUp is { } cf ? (cf ? 2 : 1) : 0);
                    hc.Add(c.TremoloPairBeams);
                    hc.Add(c.Notes.Length);
                    foreach (var note in c.Notes)
                        hc.Add(note.StaffPosition);
                    break;
                case RestItem r:
                    hc.Add(3);
                    AddFraction(ref hc, r.Duration);
                    AddFraction(ref hc, r.BaseDuration);
                    hc.Add(r.IsSpacer);
                    hc.Add(r.IsMultiMeasure);
                    // A rest's bracket decides the group's bounds, so two measures that
                    // differ only in it are not the same measure to this memo.
                    hc.Add(r.HasBeamStart);
                    hc.Add(r.HasBeamEnd);
                    // A rest written at a place rides the beam as a pre-positioned stem.
                    hc.Add(r.StaffPosition is not null);
                    break;
                case TimeSignatureChangeItem tsc:
                    hc.Add(4);
                    hc.Add(tsc.NewTime);
                    break;
                case BreathingSignItem b:
                    // A caesura stands outside the Voice's beaming and is skipped; a breathing
                    // sign ends the beam — the same KIND, two different walks.
                    hc.Add(6);
                    hc.Add((int)b.Type);
                    break;
                default:
                    // Zero duration, not beamable — the KIND still matters: it ends a
                    // beam being built and occupies an item index the groups address.
                    hc.Add(5);
                    hc.Add(item.GetType());
                    break;
            }
        }
    }

    private static void AddFraction(ref MeasureContentKey.Hash64 hc, Fraction f)
    {
        hc.Add(f.Numerator);
        hc.Add(f.Denominator);
    }

#if DEBUG
    /// <summary>Debug-only teeth of the memo's drift guard: a hit re-runs the live
    /// per-measure detection and compares the whole bake-visible surface against the
    /// stored groups. A mismatch means <see cref="AddDetectionInputs"/> fell behind a
    /// reader (a false reuse) — fail loudly, right here, in whichever suite test drove
    /// the compile. Release builds never pay this.</summary>
    private void VerifyReplayAgainstLiveDetection(
        ImmutableArray<BeamGroup> stored, Measure measure, int measureIndex,
        TimeSignature effectiveTimeSig, HashSet<(int, int)>? consumed,
        IReadOnlyDictionary<int, List<TupletSpan>>? tupletSpans,
        int voiceIndex, Func<int, int, bool?>? forceStemUpAt, bool endsTheMusic)
    {
        var live = new List<BeamGroup>();
        DetectBeamGroupsInMeasure(measure, measureIndex, effectiveTimeSig, live, consumed,
            tupletSpans, voiceIndex, forceStemUpAt, endsTheMusic);
        bool Mismatch() // any difference on the surface the bake consumes
        {
            if (live.Count != stored.Length)
                return true;
            for (int i = 0; i < live.Count; i++)
            {
                var a = live[i];
                var b = stored[i];
                if (a.StartIndex != b.StartIndex || a.StemUp != b.StemUp
                    || a.GrowDirection != b.GrowDirection || a.VoiceIndex != b.VoiceIndex
                    || a.Members.Length != b.Members.Length
                    || !a.RestStems.SequenceEqual(b.RestStems))
                    return true;
                for (int m = 0; m < a.Members.Length; m++)
                {
                    var am = a.Members[m];
                    var bm = b.Members[m];
                    if (am.ItemIndex != bm.ItemIndex || am.MeasureIndex != bm.MeasureIndex
                        || am.MemberStemUp != bm.MemberStemUp || am.BeamCount != bm.BeamCount
                        || am.BeamCountLeft != bm.BeamCountLeft
                        || am.BeamCountRight != bm.BeamCountRight
                        || am.HeadPositionMin != bm.HeadPositionMin
                        || am.HeadPositionMax != bm.HeadPositionMax
                        || am.TargetStaffIndex != bm.TargetStaffIndex)
                        return true;
                }
            }
            return false;
        }
        if (Mismatch())
            throw new InvalidOperationException(
                $"BeamDetectionMemo replay diverged from live detection at measure {measureIndex}: "
                + "AddDetectionInputs' read set has fallen behind a detection reader (false reuse).");
    }
#endif

    /// <summary>Per-measure content fold of the voice's tuplet brackets, in list order —
    /// the whole bracket minus its positional fields (measure index, source offset), the
    /// same exclusion set the side-table content keys use. Over-sensitive on purpose: a
    /// bracket the span builder would drop as foreign still moves the key (a missed reuse,
    /// never a false one).</summary>
    private static Dictionary<int, long>? BracketHashesByMeasure(
        ImmutableArray<TupletBracketItem> brackets)
    {
        if (brackets.IsDefaultOrEmpty)
            return null;
        var accs = new Dictionary<int, MeasureContentKey.Hash64>();
        foreach (var b in brackets)
        {
            if (!accs.TryGetValue(b.MeasureIndex, out var h))
                h = new MeasureContentKey.Hash64();
            h.Add(MeasureContentKey.HashSideContent(b));
            accs[b.MeasureIndex] = h;
        }
        var result = new Dictionary<int, long>(accs.Count);
        foreach (var kv in accs)
            result[kv.Key] = kv.Value.ToHashCode();
        return result;
    }

    /// <summary>
    /// First pass: identifies <c>[ ... ]</c> ranges that span multiple measures
    /// and builds a single multi-measure <see cref="BeamGroup"/> for each.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc — multi-measure manual beams.
    /// Pairs are matched as <see cref="BeamPairing"/> steps: one beam open at a time, closed
    /// by the next <c>]</c>. When the pair lies entirely within one measure we leave it for
    /// the per-measure pass; only true cross-measure pairs are handled here.
    /// </remarks>
    private void DetectCrossMeasureManualBeams(
        Voice voice,
        TimeSignature timeSignature,
        List<BeamGroup> beamGroups,
        HashSet<(int, int)> consumed,
        IReadOnlyDictionary<int, List<TupletSpan>>? tupletSpans = null,
        int voiceIndex = 0,
        Func<int, int, bool?>? forceStemUpAt = null)
    {
        // Collect every (measureIndex, itemIndex, isStart) marker.
        var markers = new List<(int Measure, int Item, bool IsStart)>();
        for (int mi = 0; mi < voice.Measures.Length; mi++)
        {
            var measure = voice.Measures[mi];
            for (int ii = 0; ii < measure.Items.Length; ii++)
            {
                var item = measure.Items[ii];
                // Rests carry brackets too — see RestItem.HasBeamStart.
                bool hasStart = item switch
                {
                    NoteItem n => n.HasBeamStart,
                    ChordItem c => c.HasBeamStart,
                    RestItem { IsSpacer: false } r => r.HasBeamStart,
                    _ => false,
                };
                bool hasEnd = item switch
                {
                    NoteItem n => n.HasBeamEnd,
                    ChordItem c => c.HasBeamEnd,
                    RestItem { IsSpacer: false } r => r.HasBeamEnd,
                    _ => false,
                };
                if (hasStart) markers.Add((mi, ii, IsStart: true));
                if (hasEnd) markers.Add((mi, ii, IsStart: false));
            }
        }

        // One beam open at a time (BeamPairing): a '[' while one is open is dropped.
        (int Measure, int Item)? open = null;
        for (int k = 0; k < markers.Count; k++)
        {
            var (mi, ii, isStart) = markers[k];
            // An item's own '[' and ']' are two markers, start first: read them as one step.
            bool hasEnd = !isStart
                || (k + 1 < markers.Count && markers[k + 1] is { IsStart: false } next
                    && next.Measure == mi && next.Item == ii);
            bool hasStart = isStart;
            if (isStart && hasEnd)
                k++;
            switch (BeamPairing.Step(open != null, hasStart, hasEnd))
            {
                case BeamPairing.Action.Open:
                    open = (mi, ii);
                    break;
                case BeamPairing.Action.Close or BeamPairing.Action.NestedOpenAndClose:
                    var (startM, startI) = open.GetValueOrDefault();   // set: an Open came first
                    open = null;
                    if (startM == mi)
                        continue; // within-measure: per-measure pass handles it.
                    BuildCrossMeasureBeamGroup(voice, timeSignature, startM, startI, mi, ii, beamGroups,
                        consumed, tupletSpans, voiceIndex, forceStemUpAt);
                    break;
            }
        }
    }

    /// <summary>
    /// Constructs a single <see cref="BeamGroup"/> spanning <paramref name="startMeasure"/>
    /// to <paramref name="endMeasure"/> from a manual <c>[</c>...<c>]</c> pair.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc — cross-bar beam group.
    /// Each <see cref="BeamMember"/> carries its actual measure index so the
    /// engraver can resolve per-member X positions against the right MeasureLayout.
    /// </remarks>
    private void BuildCrossMeasureBeamGroup(
        Voice voice,
        TimeSignature timeSignature,
        int startMeasure, int startItem,
        int endMeasure, int endItem,
        List<BeamGroup> beamGroups,
        HashSet<(int, int)> consumed,
        IReadOnlyDictionary<int, List<TupletSpan>>? tupletSpans = null,
        int voiceIndex = 0,
        Func<int, int, bool?>? forceStemUpAt = null)
    {
        var allEntries = new List<(MusicItem Item, int Index, Fraction StartPos, int Measure)>();
        // Items this pair WOULD consume — committed to the shared `consumed` set
        // only once we know a beam group is actually built. A degenerate pair
        // (fewer than two beamable items) must not suppress the per-measure pass
        // from beaming the spanned items itself.
        var pendingConsumed = new List<(int, int)>();

        for (int mi = startMeasure; mi <= endMeasure; mi++)
        {
            var measure = voice.Measures[mi];
            int firstItem = (mi == startMeasure) ? startItem : 0;
            int lastItem = (mi == endMeasure) ? endItem : measure.Items.Length - 1;

            // Recompute running position from the start of the measure for accuracy.
            // A pickup measure starts mid-bar (see MeasureStartPosition) — seeding it at
            // zero here would also skew every following measure's moment, since the
            // cross-measure moments below add whole periods per measure.
            Fraction positionInMeasure = MeasureStartPosition(
                measure, BeamingPattern.Options.For(timeSignature));
            for (int j = 0; j < firstItem; j++)
                positionInMeasure += GetDuration(measure.Items[j]);

            for (int ii = firstItem; ii <= lastItem; ii++)
            {
                var item = measure.Items[ii];
                // Stepped over, as in the per-measure pass — and with no position advance,
                // a grace taking no measure time.
                if (item.GraceTime)
                {
                    pendingConsumed.Add((mi, ii));
                    continue;
                }
                if (IsBeamable(item))
                {
                    allEntries.Add((item, ii, positionInMeasure, mi));
                }
                // A rest inside the bracket rides the beam as an invisible stem — same as
                // the per-measure pass. The bracket's own notes are the range's ends.
                else if (IsBeamedRest(item)
                    && !(mi == startMeasure && ii == startItem)
                    && !(mi == endMeasure && ii == endItem))
                {
                    allEntries.Add((item, ii, positionInMeasure, mi));
                }
                positionInMeasure += GetDuration(item);
                pendingConsumed.Add((mi, ii));
            }
        }

        int visibleCount = allEntries.Count(e => e.Item is not RestItem);
        if (visibleCount < 2)
            return;

        foreach (var key in pendingConsumed)
            consumed.Add(key);

        // Build per-member metadata mirroring CreateBeamGroup but with explicit measure index.
        // The moments this beam is beamified in run ACROSS the bar lines it crosses: each
        // entry's position was recomputed from its own measure's start, so the measures
        // before it are added back on. Their length is the beat structure's period — the same
        // quantity LilyPond calls the period and measures beat walks in.
        var options = BeamingPattern.Options.For(timeSignature);
        var moments = new (MusicItem Item, Fraction Moment, int Measure, int Index)[allEntries.Count];
        for (int i = 0; i < allEntries.Count; i++)
        {
            var (item, itemIdx, pos, mi) = allEntries[i];
            moments[i] = (item, pos + new Fraction(mi - startMeasure) * options.Period, mi, itemIdx);
        }
        var beamlets = BeamletCounts(moments, options, tupletSpans);

        // The stems, gathered before any member exists — the same one-construction shape
        // CreateBeamGroup uses, and for the same reason (see <see cref="StemCandidate"/>).
        var stems = new StemCandidate[allEntries.Count];
        int stemCount = 0;
        List<BeamRestStem>? restStems = null;
        for (int i = 0; i < allEntries.Count; i++)
        {
            var (item, itemIdx, _, mi) = allEntries[i];

            if (item is RestItem restItem)
            {
                (restStems ??= new List<BeamRestStem>()).Add(new BeamRestStem(
                    itemIdx, BeforeMember: stemCount, beamlets[i].Left, beamlets[i].Right,
                    NoteValue: (int)restItem.BaseDuration.Denominator,
                    MeasureIndex: mi,
                    PrePositioned: restItem.StaffPosition is not null,
                    BracketBound: restItem.HasBeamStart || restItem.HasBeamEnd));
                continue;
            }

            var headRange = GetHeadRange(item);
            stems[stemCount++] = new StemCandidate(
                item, itemIdx, mi, GetBeamCount(item),
                beamlets[i].Left, beamlets[i].Right,
                headRange.Min, headRange.Max);
        }
        var visible = new ReadOnlySpan<StemCandidate>(stems, 0, stemCount);

        // A polyphonic voice forces its direction (unless the writer turned a member —
        // VoiceBeamStemUp); otherwise the farthest head decides.
        // The beam is asked where it STARTS — one beam has one direction.
        bool stemUp = forceStemUpAt?.Invoke(startMeasure, startItem) is { } voiceSide
            ? VoiceBeamStemUp(visible, voiceSide)
            : DefaultBeamStemUp(visible);

        bool boundRestLeft = HasBoundRest(restStems, 0);
        bool boundRestRight = HasBoundRest(restStems, stemCount);
        ClipOuterRests(restStems, stemCount);

        var members = ImmutableArray.CreateBuilder<BeamMember>(stemCount);
        for (int i = 0; i < stemCount; i++)
        {
            var c = visible[i];
            // clip-edges on the outer stems, as in CreateBeamGroup — and a bracketed rest
            // at an end IS the outer stem there.
            // LILYPOND-REF: lily/beam.cc:1264-1268 Beam::set_beaming.
            members.Add(new BeamMember(
                c.Item, c.BeamCount,
                i == 0 && !boundRestLeft ? 0 : c.BeamletLeft,
                i == stemCount - 1 && !boundRestRight ? 0 : c.BeamletRight,
                c.HeadMin, c.ItemIndex,
                // A stem the writer turned keeps its own side (beam.cc:946-956).
                memberStemUp: ForcedStemUpOf(c.Item) ?? stemUp,
                measureIndex: c.MeasureIndex,
                headPositionMin: c.HeadMin,
                headPositionMax: c.HeadMax));
        }

        beamGroups.Add(new BeamGroup(
            members.MoveToImmutable(),
            measureIndex: startMeasure,
            startIndex: allEntries[0].Index,
            stemUp,
            growDirection: 0,
            voiceIndex: voiceIndex,
            restStems: RestStemsStandingIn(restStems, stemCount)));
    }

    /// <summary>
    /// The beat position a measure's FIRST item stands on. Zero for an ordinary
    /// measure; a PICKUP starts mid-bar, at the meter's period minus the pickup's
    /// own length — so the beat structure its stems are checked against is the
    /// bar's TAIL, not its head (a 4/8 pickup in 6/8 beams 1+3, not 3+1 —
    /// LP regression auto-beam-partial.ly, the book that found this seeded at zero).
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: ly/music-functions-init.ly:1697-1705 — <c>\partial dur</c> is a
    ///   PartialSet on Timing;
    /// LILYPOND-REF: lily/timing-translator.cc:149-160 — the handler sets
    ///   <c>measurePosition = measureLength − dur</c> (the mid-piece branch spells it
    ///   <c>mp = mlen - Rational (*dur)</c> at :158; the at-start case in
    ///   listen_partial carries the same quantity), and the auto-beam engraver's
    ///   boundary checks read that position.
    /// ⚠️ Lily# derives the pickup's length from the measure's CONTENT sum where
    /// LilyPond reads the DECLARED <c>\partial</c> duration. MeasureBuilder.SetPartial
    /// sizes the pickup to the declaration, so the two coincide for a filled pickup;
    /// an underfilled one would seed from its real content instead.
    /// </remarks>
    private Fraction MeasureStartPosition(Measure measure, BeamingPattern.Options options)
    {
        if (!measure.IsPickup)
            return Fraction.Zero;
        var content = Fraction.Zero;
        foreach (var item in measure.Items)
            content += GetDuration(item);
        return content < options.Period ? options.Period - content : Fraction.Zero;
    }

    /// <summary>
    /// The automatic beams of one measure — LilyPond's auto-beam engraver, walked once.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/auto-beam-engraver.cc:336-407 Auto_beam_engraver::handle_current_stem
    /// — the shape of this loop, stem by stem: keep the SHORTEST duration seen so far; ask
    /// whether the beam must end here (with that shortest); ask whether one may begin here
    /// (with this note's own duration); add the stem; and if the shortest just got shorter,
    /// recheck the boundaries already passed.
    /// <para>
    /// ⚠️ THIS REPLACED TWO PASSES AND COULD NOT HAVE BEEN SPLIT OUT OF THEM. Lily# used to
    /// cut at every beat and then merge back the runs that were all eighths, which can only
    /// produce groups COARSER than the beat. Half of LilyPond's table asks for FINER ones —
    /// 6/4 and 4/2 beam sixteenths by the quarter against beats of a dotted half and a half
    /// (ledger beam.grouping.six-four-sixteenths, four-two-sixteenths), 2/2 and 3/2 do the
    /// same to thirty-seconds — so the merge, the eighth-only exception length it consulted,
    /// and the two tuplet guards that were papering over the difference all went together.
    /// </para>
    /// </remarks>
    private void DetectBeamGroupsInMeasure(
        Measure measure,
        int measureIndex,
        TimeSignature timeSig,
        List<BeamGroup> beamGroups,
        HashSet<(int, int)>? consumed = null,
        IReadOnlyDictionary<int, List<TupletSpan>>? tupletSpans = null,
        int voiceIndex = 0,
        Func<int, int, bool?>? forceStemUpAt = null,
        bool endsTheMusic = false)
    {
        // The beat grid and the meter's beamExceptions. Derived ONCE per measure rather than
        // per beam group: they depend only on the meter, and building them allocates.
        var beamOptions = BeamingPattern.Options.For(timeSig);

        // Phase 0: Detect manual beam groups (c8[ d e f])
        var manualRanges = DetectManualBeamGroups(measure, measureIndex, beamOptions, beamGroups,
            consumed, tupletSpans, voiceIndex, forceStemUpAt);

        // Lent (ListPool) and given back after the bar's last EndBeam: CreateBeamGroup reads
        // it by index and keeps nothing, and RecheckBeam's head / tail are lists of their own.
        // MEASURED (session 534's tuple-container census at HEAD): 2.12 lists a keystroke,
        // 306 B of list and ladder each keystroke.
        var stems = ListPool<(MusicItem item, int index, Fraction startPos)>.Rent();
        // LILYPOND-REF: lily/auto-beam-engraver.cc:241 junk_beam / :278 end_beam — shortest_dur_
        // is a quarter whenever no beam is being built, which is why the first stem of a beam
        // never sets it: nothing beamable is that long, so the SECOND stem is what makes the
        // lookup real, and recheck_beam is what goes back for the boundary the first one passed.
        var shortest = Fraction.Quarter;
        Fraction position = MeasureStartPosition(measure, beamOptions);

        // UNMETERED (`time none`): the clock is FROZEN, not stopped. Under \cadenzaOn
        // (Timing.timing = ##f) measurePosition keeps the reading it had when the cadenza
        // opened, and the auto-beam engraver asks THAT reading at every stem — so the beat
        // check gives one answer for the whole span: a span opened at a beat the meter ends
        // beams on (a bar line, 1/2 in 4/4) ends every beam at once and makes none; a span
        // opened elsewhere (1/4 in 4/4) never ends a beam, and one already building when
        // `time none` arrived runs on to the next rest, longer note or written bar line.
        // `position` keeps running for the pattern's own moments (BeamletCounts, the
        // recheck); `Clock()` is what the beat check reads.
        // LILYPOND-REF: scm/auto-beam.scm:82-90 default-auto-beam-check — the end rule is
        //   `(zero? pos)` / the exception endings on measurePosition modulo the beaming period;
        // LILYPOND-REF: lily/timing-translator.cc:478-507 Timing_translator::start_translation_timestep
        //   — measurePosition is not advanced while `timing` is off;
        // LILYPOND-REF: lily/auto-beam-engraver.cc:115-118 Auto_beam_engraver::start_translation_timestep
        //   — measure_position_at_start_of_timestep_ is the reading consider_end tests;
        // LILYPOND-REF: lily/auto-beam-engraver.cc:171-182 Auto_beam_engraver::consider_end.
        // MEASURED (2.26.0): scratch/p354/lp/senza-fixed.ly — eight eighths in a cadenza opened
        // at a bar line make no Beam grob (the same eighths in 4/4 make two, senza-control.ly);
        // scratch/p359/lp/midbar-8th.ly — `c'8 d \cadenzaOn e8 f g a b c d e f4 g` is ONE Beam
        // grob over the ten eighths (8.585–31.253); midbar-8th-2bars.ly — the frozen 1/4 carries
        // across the cadenza's `\bar "|"` (Beams 8.585–16.228 and 23.325–30.967);
        // midbar-4th-2bars.ly — opened at 1/2, neither bar beams.
        bool frozen = measure.Unmetered && !HoldsTheFreeze(measure);
        Fraction frozenPosition = frozen ? measure.UnmeteredPosition : Fraction.Zero;
        Fraction Clock() => frozen ? frozenPosition : position;
        // The reading the beam being built began at, and the running position then — the
        // pair LilyPond's recheck adds: `end_moment (i) - start_moment (0) + measure_offset_`
        // (lily/auto-beam-engraver.cc:421-425 recheck_beam), where measure_offset_ is the
        // (possibly frozen) reading at begin_beam.
        Fraction beamOrigin = Fraction.Zero;
        Fraction beamOriginReal = Fraction.Zero;

        // LILYPOND-REF: lily/auto-beam-engraver.cc:252-279 end_beam — a beam of fewer than two
        // stems is junked, not typeset. This is the ONLY place that decides a lone note is a
        // flagged note rather than a beam.
        void EndBeam()
        {
            if (stems.Count >= 2)
                beamGroups.Add(CreateBeamGroup(stems, measureIndex, beamOptions,
                    tupletSpans, voiceIndex, forceStemUpAt));
            stems.Clear();
            shortest = Fraction.Quarter;
        }

        // LILYPOND-REF: lily/auto-beam-engraver.cc:409-459 recheck_beam — the beam's own
        // boundaries are re-asked once a shorter note has changed which exception answers. A
        // split typesets the head and keeps the tail, then starts over from the beginning,
        // because the tail may break again. ⚠️ shortest_dur_ SURVIVES the split (LilyPond
        // saves and restores it around end_beam, :434-451): the tail still holds the short
        // note that caused the recheck.
        void RecheckBeam()
        {
            for (int i = 0; i + 1 < stems.Count; )
            {
                var endOfStem = beamOrigin
                    + (stems[i].startPos + GetDuration(stems[i].item) - beamOriginReal);
                if (!AutoBeamCheck.EndsBeam(endOfStem, shortest, beamOptions))
                {
                    i++;
                    continue;
                }

                var head = stems.GetRange(0, i + 1);
                var tail = stems.GetRange(i + 1, stems.Count - (i + 1));
                if (head.Count >= 2)
                    beamGroups.Add(CreateBeamGroup(head, measureIndex, beamOptions,
                        tupletSpans, voiceIndex, forceStemUpAt));
                stems.Clear();
                stems.AddRange(tail);
                // The tail's pattern starts at the split (lily/beaming-pattern.cc:546-550
                // split_pattern — its measure_offset_ is the reading there).
                if (stems.Count > 0)
                {
                    beamOrigin += stems[0].startPos - beamOriginReal;
                    beamOriginReal = stems[0].startPos;
                }
                i = 0;
            }
        }

        for (int i = 0; i < measure.Items.Length; i++)
        {
            var item = measure.Items[i];
            var duration = GetDuration(item);

            // ⚠️ GRACE TIME IS STEPPED OVER, NOT ENDED ON, and the difference is a whole
            // beam. `IsBeamable` answering false for a grace column would make it act like a
            // rest — the one thing that CLOSES the run being built — so a grace written in
            // the middle of a beamed run split the run in two: MEASURED on the reader's
            // `Something That I Want.lys`, one beam over four notes became two over two.
            // LilyPond never sees the question: a grace's stem is in the grace part of the
            // moment and its Beam_engraver is the grace group's, so the main run's
            // Auto_beam_engraver is not offered it at all. Stepping over is that.
            if (item.GraceTime)
                continue;

            // `time none` arriving mid-bar: \cadenzaOn is a property set, not a grob — nothing
            // the auto-beam engraver is offered — so the beam being built runs on; only the
            // clock freezes here (see Clock()). A metered `time` falls through to the
            // not-beamable arm below and ends the beam, as it always did.
            if (item is TimeSignatureChangeItem { NewTime.SenzaMisura: true })
            {
                if (!frozen)
                {
                    frozen = true;
                    frozenPosition = position;
                }
                continue;
            }

            // A clef or key change is stepped over too: the auto-beam engraver acknowledges
            // stems, beams, breathing signs and rests and nothing else, so a Clef or a
            // KeySignature standing between two eighths is not offered to it and the beam runs
            // on across the change. Until 2026-09-26 both fell into the not-beamable arm below
            // and split the beam there. MEASURED (2.26.0, Lab sessions/p642/kb.ly and
            // sessions/p643/cb.ly: `c''8 d'' \key e \major e'' a''` and `c''8 d'' \clef bass
            // e8 a`): one Beam grob over the four eighths in each; Lily# drew two.
            // LILYPOND-REF: lily/auto-beam-engraver.cc:519-523 Auto_beam_engraver — its
            //   ADD_ACKNOWLEDGER list: stem, beam, breathing_sign, rest.
            if (item is ClefChangeItem or KeySignatureChangeItem)
                continue;
            // …and so is a CAESURA's column (session 937), although its grob is a BreathingSign:
            // Caesura_engraver is a STAFF engraver, and an acknowledger hears only the grobs of
            // its own context and those below, so the Voice's Auto_beam_engraver never sees it.
            // A breathing sign's engraver is the Voice's own, and its column falls through to the
            // not-beamable arm below and ends the beam. MEASURED (2.26.0,
            // audit/lp-geometry/probes/breath-beam.ly, ledger caesura.beam.* / breath.beam.*):
            // `d16 \caesura e16 f8` one Beam over the three, `d16 \breathe e16 f8` d flagged and
            // e f beamed; Lily# split the caesura's beam too, and its flagged d stood the caesura 0.5382 too far off.
            // LILYPOND-REF: ly/engraver-init.ly:66 Staff — \consists Caesura_engraver.
            // LILYPOND-REF: ly/engraver-init.ly:384 Voice — \consists Breathing_sign_engraver.
            if (item is BreathingSignItem { Type: LilySharp.Core.Syntax.ArticulationType.Caesura })
                continue;

            // A rest, a note too long to be beamed, and a stem that already carries a beam of
            // its own (manual, or a cross-measure pair claimed by the first pass) all end the
            // beam being built.
            // LILYPOND-REF: lily/auto-beam-engraver.cc:324-328 acknowledge_rest (force_end_),
            //   :350-355 the head_count / get_beam test, :368-373 duration_log <= 2.
            if (IsInManualRange(i, manualRanges) ||
                (consumed != null && consumed.Contains((measureIndex, i))) ||
                !IsBeamable(item))
            {
                EndBeam();
                position = position + duration;
                continue;
            }

            // THE BEAM IS ASKED TO END TWICE AT A NEW NOTE, and the first time with the shortest
            // it held BEFORE this note joins. process_acknowledged's first pass of the timestep
            // runs before the note's stem is acknowledged, finds the beam's last stem ended
            // here (extend_mom_ == now) and calls consider_end (shortest_dur_) with the old
            // value; handle_current_stem's own consider_end, with the new one, comes after.
            // A dotted eighth that begins off the beat is where the two part: alone it is
            // 3/16, which 4/4's exceptions do not cover, so the beat ends the beam at 3/4 —
            // the eighth that follows would have looked the beam up as an eighth, found the
            // half-bar grouping, and kept it open.
            // MEASURED (2.26.0, LilySharp-Lab sessions/p577/beamprobe/r.ly, autoBeamCheck wrapped
            // to print its calls): `r2 r16 g,8. g,8 r8` asks STOP at 3/4 with 3/16 → #t before
            // it asks with 1/8, and both stems stay flagged; the reader's Universe bar 106 is
            // that rhythm (`r ges,,8.~ ges,,8`), which Lily# beamed.
            // LILYPOND-REF: lily/auto-beam-engraver.cc:487-502 process_acknowledged —
            //   handle_current_stem only once current_stem_ is set, then `consider_end (shortest_dur_)`
            //   on the timestep's first pass.
            if (stems.Count > 0 && AutoBeamCheck.EndsBeam(Clock(), shortest, beamOptions))
                EndBeam();

            // LILYPOND-REF: lily/auto-beam-engraver.cc:385-390 in handle_current_stem — a new
            // shortest duration is remembered in shortest_dur_ and marks the beam for rechecking.
            bool recheckNeeded = false;
            if (duration < shortest)
            {
                shortest = duration;
                recheckNeeded = true;
            }

            // A stem the part combiner routed to ANOTHER engraving voice than the run's ends the
            // run: LilyPond auto-beams in each Voice context on its own (Auto_beam_engraver is
            // consisted in Voice), and \partCombine moves a part between "one", "shared" and
            // "solo" with context changes, so a solo eighth and the apart eighth after it are
            // never offered to the same beam. Lily# keeps those three in one output stream
            // (PartCombiner's slot 0) and tells them apart by the stamp. Default everywhere
            // else, so an uncombined staff is untouched.
            // MEASURED (2.26.0, part-combine-text.ly PCV: `c8 d8` against `r8 g'8`): every
            // stem flagged, no Beam grob — Lily# drew one beam over the solo c and the apart d.
            // LILYPOND-REF: ly/music-functions-init.ly:1643-1651 make-directed-part-combine-music;
            // LILYPOND-REF: ly/engraver-init.ly:359,396 Voice — \consists Auto_beam_engraver.
            if (stems.Count > 0 && item.VoiceContext != stems[0].item.VoiceContext)
                EndBeam();

            // A cue stem and a full-size stem are never offered to the same beam either: `cue { }`
            // is written as `\new CueVoice { … }`, a Voice of its own with its own
            // Auto_beam_engraver, so the eighths before a cue and the cue's eighths are two beams.
            // MEASURED (2.26.0, Lab sessions/p1380/m/d3.ly: `d''8 e'' \new CueVoice { d''8 e'' } c''4`):
            // two Beam grobs (0–3.834 and 7.304–10.649); Lily# drew one flat beam over the four.
            // LILYPOND-REF: ly/engraver-init.ly:396 Voice — \consists Auto_beam_engraver; CueVoice
            //   (ly/engraver-init.ly, `\context { \Voice \name CueVoice … }`) is that Voice copied.
            if (stems.Count > 0 && IsCueStem(item) != IsCueStem(stems[0].item))
                EndBeam();

            // A note that starts a syllable in a `beaming syllabic` part (MusicItem.BeamBreakBefore,
            // owner-approved 2026-11-13): no automatic beam reaches it from the note before —
            // the vocal style, LilyPond's \autoBeamOff with the melismata beamed by hand.
            if (stems.Count > 0 && item.BeamBreakBefore)
                EndBeam();

            // LILYPOND-REF: lily/auto-beam-engraver.cc:392-395 consider_end / consider_begin —
            // "end should be based on shortest_dur_, begin should be based on current duration".
            if (stems.Count > 0 && AutoBeamCheck.EndsBeam(Clock(), shortest, beamOptions))
                EndBeam();

            if (stems.Count == 0 && !AutoBeamCheck.StartsBeam(Clock(), duration, beamOptions))
            {
                position = position + duration;
                continue;
            }

            if (stems.Count == 0)
            {
                beamOrigin = Clock();
                beamOriginReal = position;
            }
            stems.Add((item, i, position));
            if (recheckNeeded)
                RecheckBeam();

            position = position + duration;
        }

        // THE MUSIC ENDING IS NOT A BAR LINE. A last bar the meter does not fill, with no bar
        // line written after it (a plain `|` is exported as LilyPond's bar CHECK, which draws
        // nothing), gets no currentBarLine at the final moment, so the only question the beam
        // still being built is asked there is the beat check — consider_end with the run's
        // shortest, on the final timestep's first pass. A beam it does not end is still open
        // at finalize, which JUNKS it: the stems keep their flags.
        // MEASURED (2.26.0, Lab sessions/p658/endbeam/vis2.ly): `c'8 d'` flagged (1/4 ends no
        // eighth beam in 4/4), `c'16 d' e' f'` beamed (1/4 ends a sixteenth beam), six eighths
        // beamed 4 + flagged 2, `c'16. d'32` flagged (the reader's slur-dot-collision twin),
        // `\time 3/4 c'8 d'` flagged, `\time 6/8 c'8 d' e' f'` beamed 3 + one; a full last bar
        // (`c'2 c'8 d' e' f'`) and a written `\bar "|."` beam, the bar line ending them.
        // LILYPOND-REF: lily/auto-beam-engraver.cc:303-310 finalize — `if (busy ()) junk_beam ()`;
        // LILYPOND-REF: lily/auto-beam-engraver.cc:497-502 process_acknowledged — consider_end
        //   (shortest_dur_) on the timestep's first pass.
        if (endsTheMusic && stems.Count > 0 && !frozen && position < beamOptions.Period
            && measure.EndBarline is BarlineType.Single or BarlineType.None
            && !AutoBeamCheck.EndsBeam(Clock(), shortest, beamOptions))
            stems.Clear();

        // LILYPOND-REF: lily/auto-beam-engraver.cc:462-485 process_acknowledged — currentBarLine
        // forces the beam to end. Lily# builds one measure at a time, so the bar line is here.
        EndBeam();
        ListPool<(MusicItem item, int index, Fraction startPos)>.Give(stems);
    }

    private BeamGroup CreateBeamGroup(List<(MusicItem item, int index, Fraction startPos)> group, int measureIndex,
        BeamingPattern.Options beamOptions,
        IReadOnlyDictionary<int, List<TupletSpan>>? tupletSpans = null,
        int voiceIndex = 0, Func<int, int, bool?>? forceStemUpAt = null)
    {
        var moments = new (MusicItem Item, Fraction Moment, int Measure, int Index)[group.Count];
        for (int i = 0; i < group.Count; i++)
            moments[i] = (group[i].item, group[i].startPos, measureIndex, group[i].index);
        var beamlets = BeamletCounts(moments, beamOptions, tupletSpans);

        // A drawer array (ScratchArray): only [0, stemCount) is written, and every reader
        // takes the exact span `visible` below. MEASURED (session 533's array census at HEAD,
        // Release, the reader's corpus, eight forward keystrokes a book): 3.36 groups a
        // keystroke, 493 B of fresh arrays each keystroke.
        var stems = ScratchArray.Take(ref t_stemCandidates, group.Count);
        int stemCount = 0;
        List<BeamRestStem>? restStems = null;
        for (int i = 0; i < group.Count; i++)
        {
            var (item, itemIndex, _) = group[i];

            // A rest rides the beam as an INVISIBLE stem: no member, no head, no drawn
            // stem — just its clamped counts standing in the segment walk.
            if (item is RestItem restItem)
            {
                (restStems ??= new List<BeamRestStem>()).Add(new BeamRestStem(
                    itemIndex, BeforeMember: stemCount, beamlets[i].Left, beamlets[i].Right,
                    NoteValue: (int)restItem.BaseDuration.Denominator,
                    PrePositioned: restItem.StaffPosition is not null,
                    BracketBound: restItem.HasBeamStart || restItem.HasBeamEnd));
                continue;
            }

            var headRange = GetHeadRange(item);
            stems[stemCount++] = new StemCandidate(
                item, itemIndex, MeasureIndex: -1, GetBeamCount(item),
                beamlets[i].Left, beamlets[i].Right,
                headRange.Min, headRange.Max);
        }
        var visible = new ReadOnlySpan<StemCandidate>(stems, 0, stemCount);

        // A polyphonic voice forces its direction (voice 1 up / voice 2 down);
        // otherwise the head farthest from the middle line decides (LP get_default_dir).
        // Asked at the group's FIRST member: one beam has one direction (and a span that opens
        // or closes mid-bar forces only the part of the bar it covers).
        bool? forcedStemUp = forceStemUpAt?.Invoke(measureIndex, group[0].index);
        bool stemUp = forcedStemUp is { } voiceSide
            ? VoiceBeamStemUp(visible, voiceSide)
            : DefaultBeamStemUp(visible);

        // Check if first note has feathered beam direction
        // LILYPOND-REF: beam.cc:1039-1082 grow-direction
        int growDirection = group[0].item is NoteItem firstNote ? firstNote.FeatherDirection : 0;

        // Auto-knee detection: knee when the union of (widened) head extents
        // leaves an interior gap larger than auto-knee-gap + the beam stack.
        // LILYPOND-REF: beam.cc:968-1056 consider_auto_knees
        // LILYPOND-REF: define-grobs.scm:476 auto-knee-gap = 5.5
        // A forced-direction (polyphonic) voice never knees — every stem stays on
        // the voice's side, so auto-knee only runs in a neutral single voice.
        double? kneeGapCenter = forcedStemUp is null ? AutoKneeGapCenter(visible) : null;

        // Does the writer's bracket END on a rest? Then that rest is the beam's outer stem
        // and takes the clip; the note beside it is interior. Its own outward count goes to
        // zero for the same reason (ClipOuterRests below).
        bool boundRestLeft = HasBoundRest(restStems, 0);
        bool boundRestRight = HasBoundRest(restStems, stemCount);
        ClipOuterRests(restStems, stemCount);

        var members = ImmutableArray.CreateBuilder<BeamMember>(stemCount);
        for (int i = 0; i < stemCount; i++)
        {
            var c = visible[i];
            // Knee: each stem points INTO the gap — UP when its head sits
            // below the gap center, DOWN above (beam.cc:1047-1049). Without a
            // knee, every member takes the group direction — EXCEPT one the writer
            // turned, which keeps its own side: LilyPond stamps the group's direction
            // only onto stems that do not already carry one.
            // LILYPOND-REF: lily/beam.cc:946-956 Beam::set_stem_directions.
            bool memberUp = ForcedStemUpOf(c.Item) ?? (kneeGapCenter is { } gapCenter
                ? (c.HeadMin + c.HeadMax) / 2.0 < gapCenter
                : stemUp);
            // clip-edges (default #t): the OUTER side of an outer stem carries nothing, and
            // LilyPond zeroes it after the pattern has been beamified rather than in it. Its
            // INNER side keeps the stem's own count — the pattern only ever reduces interior
            // stems, so an outer one is never chipped down to its neighbour's count.
            // ⚠️ THE OUTER STEM MAY BE A REST'S. LilyPond clips the beam's END stems, and a
            // bracketed rest at the end IS one (RestItem.HasBeamStart); the note beside it is
            // then an interior stem and keeps both its counts. This used to index the visible
            // candidates unconditionally, on the belief that a rest never bounds a beam.
            // LILYPOND-REF: lily/beam.cc:1264-1268 Beam::set_beaming.
            members.Add(new BeamMember(
                c.Item, c.BeamCount,
                i == 0 && !boundRestLeft ? 0 : c.BeamletLeft,
                i == stemCount - 1 && !boundRestRight ? 0 : c.BeamletRight,
                c.HeadMin, c.ItemIndex,
                memberStemUp: memberUp,
                targetStaffIndex: c.Item.CrossStaffIndex,
                measureIndex: c.MeasureIndex,
                headPositionMin: c.HeadMin,
                headPositionMax: c.HeadMax));
        }

        return new BeamGroup(
            members.MoveToImmutable(),
            measureIndex,
            group[0].index,
            stemUp,
            growDirection,
            voiceIndex,
            // A rest can only STAND IN a beam, between two visible stems; one drifting outside
            // (a degenerate bracket whose edge note was not beamable) has nothing to hang from.
            RestStemsStandingIn(restStems, stemCount));
    }

    /// <summary>
    /// The direction of a beam over these members, each head read about the staff it stands on
    /// — the question detection's bake asked before <c>@cross</c> moved any of them.
    /// </summary>
    /// <remarks>LILYPOND-REF: lily/beam.cc:894-905 Beam::get_default_dir — Stem::head_positions,
    /// about the stem's own staff.</remarks>
    internal static bool DefaultStemUpOf(IReadOnlyList<MusicItem> items)
    {
        var stems = new StemCandidate[items.Count];
        for (int i = 0; i < stems.Length; i++)
        {
            var range = GetHeadRange(items[i]);
            stems[i] = new StemCandidate(items[i], i, -1, 1, 1, 1, range.Min, range.Max);
        }
        return DefaultBeamStemUp(stems);
    }

    /// <summary>
    /// The stems of a beam across the staves when the pure distance knees it, each pointing into
    /// the gap; null when it does not knee. Asked before the spacing, which reads the stems.
    /// </summary>
    /// <param name="items">The beam's members.</param>
    /// <param name="pureOffsets">Each member's staff from the beam's, in positions up-positive.</param>
    /// <remarks>LILYPOND-REF: lily/beam.cc:1047-1051 consider_auto_knees.</remarks>
    internal static bool[]? KneeStemsOf(IReadOnlyList<MusicItem> items, double[] pureOffsets)
    {
        var detector = new BeamDetector();
        var stems = new StemCandidate[items.Count];
        for (int i = 0; i < stems.Length; i++)
        {
            var range = GetHeadRange(items[i]);
            stems[i] = new StemCandidate(items[i], i, -1, detector.GetBeamCount(items[i]), 1, 1, range.Min, range.Max);
        }
        if (AutoKneeGapCenter(stems, pureOffsets) is not { } center)
            return null;
        var up = new bool[stems.Length];
        for (int i = 0; i < up.Length; i++)
            up[i] = (stems[i].HeadMin + stems[i].HeadMax) / 2.0 + pureOffsets[i] < center;
        return up;
    }

    /// <summary>
    /// A cross-staff beam once the staves are placed: every member learns how far its own staff
    /// stands from the beam's (<see cref="BeamMember.StaffOffset"/>) and the knee is judged in
    /// that one frame. Detection could not — it runs before there is a distance, and read each
    /// head about its own staff.
    /// </summary>
    /// <param name="group">The detected group.</param>
    /// <param name="staffOffsetOf">The distance in staff positions, up-positive, from the beam's
    /// staff to the given member's, as placed — what the quanter reads.</param>
    /// <param name="pureOffsetOf">The same distance as LilyPond estimates it — what the knee
    /// reads.</param>
    /// <param name="voiceForcesDirection">Whether the voice states the stems' side (a
    /// polyphonic voice never knees).</param>
    /// <remarks>
    /// LILYPOND-REF: lily/beam.cc:997-998 consider_auto_knees — head_extents +=
    ///   stem->pure_relative_y_coordinate (common, 0, INT_MAX).
    /// LILYPOND-REF: lily/beam.cc:1047-1051 consider_auto_knees — each stem points into the gap.
    /// </remarks>
    internal static BeamGroup AcrossStaves(BeamGroup group, Func<int, double> staffOffsetOf,
        Func<int, double> pureOffsetOf, bool voiceForcesDirection)
    {
        int n = group.Members.Length;
        var stems = new StemCandidate[n];
        var offsets = new double[n];
        var pure = new double[n];
        for (int i = 0; i < n; i++)
        {
            var m = group.Members[i];
            stems[i] = new StemCandidate(group.ItemOf(i), m.ItemIndex, m.MeasureIndex, m.BeamCount,
                m.BeamCountLeft, m.BeamCountRight, m.HeadPositionMin, m.HeadPositionMax);
            offsets[i] = staffOffsetOf(i);
            pure[i] = pureOffsetOf(i);
        }
        double? gapCenter = voiceForcesDirection ? null : AutoKneeGapCenter(stems, pure);

        var members = ImmutableArray.CreateBuilder<BeamMember>(n);
        for (int i = 0; i < n; i++)
        {
            var m = group.Members[i];
            bool up = ForcedStemUpOf(stems[i].Item) ?? (gapCenter is { } center
                ? (m.HeadPositionMin + m.HeadPositionMax) / 2.0 + pure[i] < center
                : group.StemUp);
            members.Add(new BeamMember(stems[i].Item, m.BeamCount, m.BeamCountLeft, m.BeamCountRight,
                m.HeadPositionMin, m.ItemIndex, up, m.TargetStaffIndex, m.MeasureIndex,
                m.HeadPositionMin, m.HeadPositionMax)
            { StaffOffset = offsets[i] });
        }
        return new BeamGroup(members.MoveToImmutable(), group.MeasureIndex, group.StartIndex,
            group.StemUp, group.GrowDirection, group.VoiceIndex, group.RestStems);
    }

    /// <summary>True when a bracketed rest stands at <paramref name="beforeMember"/> — i.e.
    /// at one of the beam's two ends.</summary>
    private static bool HasBoundRest(List<BeamRestStem>? restStems, int beforeMember)
    {
        if (restStems is null) return false;
        foreach (var r in restStems)
            if (r.BracketBound && r.BeforeMember == beforeMember) return true;
        return false;
    }

    /// <summary>clip-edges for a beam whose END is a rest: its OUTWARD count goes to zero,
    /// exactly as an outer stem's does (lily/beam.cc:1264-1268 Beam::set_beaming).</summary>
    private static void ClipOuterRests(List<BeamRestStem>? restStems, int stemCount)
    {
        if (restStems is null) return;
        for (int i = 0; i < restStems.Count; i++)
        {
            var r = restStems[i];
            if (!r.BracketBound) continue;
            if (r.BeforeMember == 0) restStems[i] = r with { CountLeft = 0 };
            else if (r.BeforeMember == stemCount) restStems[i] = r with { CountRight = 0 };
        }
    }

    /// <summary>The rest stems this beam actually carries: every one BETWEEN two visible
    /// stems, plus one at either END that the writer bracketed. A rest that merely drifts
    /// outside the visible stems hangs from nothing and is dropped. Empty (and
    /// allocation-free) for the overwhelmingly common beam that runs over no rest at all.
    /// </summary>
    /// <remarks>
    /// ⚠️ The two ends used to be dropped unconditionally, which is right for a DRIFTING rest
    /// and wrong for a bracketed one — see <see cref="BeamRestStem.BracketBound"/>.
    /// </remarks>
    private static ImmutableArray<BeamRestStem> RestStemsStandingIn(
        List<BeamRestStem>? restStems, int stemCount)
    {
        if (restStems is null) return ImmutableArray<BeamRestStem>.Empty;
        var kept = ImmutableArray.CreateBuilder<BeamRestStem>(restStems.Count);
        foreach (var r in restStems)
            if ((r.BeforeMember > 0 && r.BeforeMember < stemCount) || r.BracketBound)
                kept.Add(r);
        return kept.Count == kept.Capacity ? kept.MoveToImmutable() : kept.ToImmutable();
    }

    /// <summary>
    /// How many beam lines reach each member on each side, from the beam's rhythm.
    /// </summary>
    /// <remarks>
    /// The one door to <see cref="BeamingPattern"/> — both the per-measure and the
    /// cross-measure builder come through here, so the two cannot answer differently.
    /// Each member carries its INNERMOST tuplet span as a
    /// <see cref="BeamingPattern.TupletDescription"/>; the pattern itself derives the span
    /// boundaries and the written-proportion ranking from it. The spans' moments are
    /// measure-relative, and the beam's run from the measure holding its first stem with a
    /// whole period added per bar crossed — the same shift
    /// <see cref="BuildCrossMeasureBeamGroup"/> gives the stems — so a span's Start meets
    /// its first note's stem moment exactly. One description per span per GROUP, parents
    /// included, because the pattern's span stack compares them by identity.
    /// </remarks>
    private (int Left, int Right)[] BeamletCounts(
        IReadOnlyList<(MusicItem Item, Fraction Moment, int Measure, int Index)> members,
        BeamingPattern.Options options,
        IReadOnlyDictionary<int, List<TupletSpan>>? tupletSpans)
    {
        int firstMeasure = members.Count > 0 ? members[0].Measure : 0;
        Dictionary<TupletSpan, BeamingPattern.TupletDescription>? described = null;

        BeamingPattern.TupletDescription Describe(TupletSpan span)
        {
            described ??= new Dictionary<TupletSpan, BeamingPattern.TupletDescription>();
            if (!described.TryGetValue(span, out var d))
            {
                Fraction shift = new Fraction(span.MeasureIndex - firstMeasure) * options.Period;
                d = new BeamingPattern.TupletDescription(
                    span.Start + shift, span.Stop + shift, span.LpNumerator, span.LpDenominator,
                    span.Parent is null ? null : Describe(span.Parent));
                described[span] = d;
            }
            return d;
        }

        TupletSpan? InnermostSpan(int measure, int index)
        {
            // The measure index is the reason this is cheap — see BuildTupletSpans' remarks.
            if (tupletSpans is null || !tupletSpans.TryGetValue(measure, out var measureSpans))
                return null;
            TupletSpan? best = null;
            foreach (var s in measureSpans)
                if (s.StartIndex <= index && index <= s.EndIndex
                    && (best is null || s.NestingDepth > best.NestingDepth))
                    best = s;
            return best;
        }

        // Lent from the thread (Beamify and its helpers read an IReadOnlyList and keep
        // nothing), given back once the counts are out. MEASURED (session 533's array census
        // at HEAD): 3.36 patterns a keystroke, 410 B of fresh arrays each keystroke.
        var infos = ListPool<BeamingPattern.Element>.Rent();
        for (int i = 0; i < members.Count; i++)
        {
            var m = members[i];
            var span = InnermostSpan(m.Measure, m.Index);
            infos.Add(new BeamingPattern.Element(
                m.Moment, GetDuration(m.Item), GetBeamCount(m.Item),
                Tuplet: span is null ? null : Describe(span),
                Invisible: m.Item is RestItem));
        }
        var counts = BeamingPattern.Beamify(infos, options);
        ListPool<BeamingPattern.Element>.Give(infos);
        return counts;
    }

    /// <summary>
    /// A tuplet bracket resolved to its time span — the voice-level input from which
    /// <see cref="BeamletCounts"/> builds each group's
    /// <see cref="BeamingPattern.TupletDescription"/>s. Start and Stop are in the bracket's
    /// OWN measure's moments (a pickup's first item starts mid-bar, as everywhere else).
    /// LILYSHARP-OWN as a carrier: LilyPond has no such intermediate — its
    /// Tuplet_description objects arrive ready-made from the tuplet engraver's event stream,
    /// where Lily# reconstructs the same data from the brackets after the fact.
    /// </summary>
    private sealed class TupletSpan(
        int measureIndex, int startIndex, int endIndex, int nestingDepth,
        Fraction start, Fraction stop, int lpNumerator, int lpDenominator)
    {
        public int MeasureIndex { get; } = measureIndex;
        public int StartIndex { get; } = startIndex;
        public int EndIndex { get; } = endIndex;
        public int NestingDepth { get; } = nestingDepth;
        public Fraction Start { get; } = start;
        public Fraction Stop { get; } = stop;
        /// <summary>LilyPond's <c>numerator_</c> — see
        /// <see cref="BeamingPattern.TupletDescription"/> for the reversal warning.</summary>
        public int LpNumerator { get; } = lpNumerator;
        public int LpDenominator { get; } = lpDenominator;
        /// <summary>The enclosing span; linked after construction because siblings may
        /// precede their parent in the bracket list.</summary>
        public TupletSpan? Parent { get; set; }
    }

    /// <summary>
    /// Resolves every tuplet bracket of a voice to its time span, parents linked by
    /// containment, INDEXED BY MEASURE. Null when the voice has no tuplets, so the common
    /// path stays free.
    /// </summary>
    /// <remarks>
    /// <para>
    /// LILYSHARP-OWN wiring: LilyPond's beam engravers receive each stem's
    /// Tuplet_description directly from the tuplet engraver
    /// (lily/template-engraver-for-beams.cc add_stem); Lily# derives the same five fields
    /// from the recorded brackets, and the derivation rules below — the measure walk for the
    /// moments, deepest-shallower-containing for the parent — are this port's, argued
    /// equivalent rather than transcribed.
    /// </para>
    /// <para>
    /// The moments come from the same walk the beam builders use — running positions from
    /// <see cref="MeasureStartPosition"/> over <see cref="GetDuration"/>, under the meter in
    /// effect at that measure (tracked exactly as <see cref="DetectBeamGroupsInMeasure"/>'s
    /// caller tracks it) — so a span's Start IS its first note's stem moment.
    /// ⚠️ One corner can disagree: <see cref="BuildCrossMeasureBeamGroup"/> seeds ITS
    /// pickup positions from the score's INITIAL meter, this walk from the effective one, so
    /// a pickup measure after a mid-piece <c>\time</c> could shift a span against a
    /// cross-measure beam's stems. That inconsistency is the cross-measure builder's own,
    /// pre-existing approximation; fixing it belongs there.
    /// </para>
    /// <para>
    /// ⚠️ THE BRACKET'S RATIO IS HANDED OVER REVERSED: LilyPond's Tuplet_description stores
    /// <c>\tuplet 3/2</c> as numerator 2, denominator 3 (ly/music-functions-init.ly:2488-2494
    /// — <c>'numerator (cdr ratio)</c>), while <see cref="TupletBracketItem"/> keeps the
    /// printed 3 in Numerator. So LpNumerator takes the bracket's Denominator and
    /// LpDenominator its Numerator.
    /// </para>
    /// <para>
    /// A parent is the DEEPEST shallower bracket of the same measure whose index range
    /// contains the child's — <c>Tuplet_description::parent_</c>. Brackets never span a bar
    /// line in this model, so containment within the measure is the whole test.
    /// </para>
    /// <para>
    /// ⚠️ THE PER-MEASURE INDEX IS LOAD-BEARING, not a convenience: BeamletCounts asks for
    /// each member's innermost span, and the skyline pass re-runs beam detection over the
    /// whole voice once PER SYSTEM (MultiStaffLayouter.BuildAllStaffSkylines →
    /// StaffTupletBracketLayouts). As one flat list this walk was members × every span of
    /// the VOICE, and 120 bars of beamed triplets paid +17〜45% end-to-end for it —
    /// measured, both orders, before this index existed.
    /// </para>
    /// </remarks>
    private Dictionary<int, List<TupletSpan>>? BuildTupletSpans(
        Voice voice, TimeSignature timeSignature, ImmutableArray<TupletBracketItem> brackets)
    {
        if (brackets.IsDefaultOrEmpty)
            return null;

        // Brackets grouped by measure up front: every later step is per-measure, and the
        // whole builder re-runs once per system (see the remarks) — a flat scan per measure
        // was measurable at corpus scale.
        var bracketsByMeasure = new Dictionary<int, List<TupletBracketItem>>();
        foreach (var b in brackets)
        {
            if (!bracketsByMeasure.TryGetValue(b.MeasureIndex, out var list))
                bracketsByMeasure[b.MeasureIndex] = list = new List<TupletBracketItem>();
            list.Add(b);
        }

        var byMeasure = new Dictionary<int, List<TupletSpan>>();
        var effectiveTimeSig = timeSignature;
        for (int mi = 0; mi < voice.Measures.Length; mi++)
        {
            var measure = voice.Measures[mi];
            foreach (var item in measure.Items)
                if (item is TimeSignatureChangeItem tsc)
                    effectiveTimeSig = tsc.NewTime;

            if (!bracketsByMeasure.TryGetValue(mi, out var measureBrackets))
                continue;

            // positions[k] = moment of measure.Items[k]; one extra entry so a bracket
            // closing on the measure's last item still has its stop.
            var options = BeamingPattern.Options.For(effectiveTimeSig);
            var positions = new Fraction[measure.Items.Length + 1];
            Fraction position = MeasureStartPosition(measure, options);
            for (int k = 0; k < measure.Items.Length; k++)
            {
                positions[k] = position;
                position += GetDuration(measure.Items[k]);
            }
            positions[measure.Items.Length] = position;

            var spans = new List<TupletSpan>(measureBrackets.Count);
            foreach (var b in measureBrackets)
            {
                // LILYSHARP-OWN guard: a bracket whose indices do not address this voice's
                // items is another stream's, a situation LilyPond never sees. The index-set
                // representation this replaced was naturally tolerant of foreign keys —
                // out-of-range ones just never matched — so keep that tolerance rather than
                // crash on them.
                //
                // ⚠️ THE CALLERS NOW SCOPE, AND THIS GUARD IS STILL LIVE. Session 193 gave
                // every caller that hands over a single stream the same scoping rule
                // (TupletBracketItem.AddressedTo, by staff AND voice), which closed the case
                // this remark used to describe — the stem-direction probe handing over the
                // whole collector's list. MEASURED over the 899-book corpus, with the same
                // counter run against the tree on each side of session 285:
                // 10763 brackets kept and 4 dropped BEFORE, 10763 kept and 0 dropped AFTER.
                //
                // ⚠️⚠️ SO THE GUARD NOW HAS NO CUSTOMER IN THE CORPUS, and the four it used
                // to catch say what closed. Both a condensedStaff and a combinedStaff yield
                // ONE BINDING PER PART sharing ONE staff index, and each part used to be
                // collected at voice slot 0 as well, so the two were indistinguishable HERE
                // and each was probed with the other's brackets. Sessions 284 and 285 gave
                // the parts their own slots (RenderSpec.VoiceSlotting, consumed by
                // MeasureCollector's `_cursor.VoiceIndex = staffVoiceSlots`, and for a
                // combined staff translated afterwards by CombinedStaffAddressing), so
                // AddressedTo cuts them apart. The four were part ONE's two brackets in
                // audit/lpreg/pctend-probe.lys, seen twice each while part TWO was collected
                // — that part's bar 1 is a lone R1, one item long, which is the only reason
                // they were OUT of range and not silently in it.
                //
                // ⚠️ THE GUARD STAYS. A bracket's indices are its own stream's, and no book
                // needing it is a fact about today's corpus, not about the model — the
                // instrument that would notice is this one. SharedStaffVoiceSlotTests holds
                // the slots that make it unnecessary.
                if (b.StartNoteIndex < 0 || b.EndNoteIndex < b.StartNoteIndex
                    || b.EndNoteIndex >= measure.Items.Length)
                    continue;
                spans.Add(new TupletSpan(
                    mi, b.StartNoteIndex, b.EndNoteIndex, b.NestingDepth,
                    positions[b.StartNoteIndex], positions[b.EndNoteIndex + 1],
                    lpNumerator: b.Denominator, lpDenominator: b.Numerator));
            }
            if (spans.Count == 0)
                continue;

            // Parent linking stays within the measure — brackets never span a bar line, so
            // a parent can only live in its child's own measure.
            foreach (var s in spans)
            {
                TupletSpan? parent = null;
                foreach (var t in spans)
                    if (t.NestingDepth < s.NestingDepth
                        && t.StartIndex <= s.StartIndex && s.EndIndex <= t.EndIndex
                        && (parent is null || t.NestingDepth > parent.NestingDepth))
                        parent = t;
                s.Parent = parent;
            }

            byMeasure[mi] = spans;
        }

        return byMeasure.Count == 0 ? null : byMeasure;
    }

    /// <summary>auto-knee-gap, in staff spaces.</summary>
    /// <remarks>LILYPOND-REF: define-grobs.scm:476 (auto-knee-gap . 5.5)</remarks>
    private const double AutoKneeGap = 5.5;

    /// <summary>
    /// LilyPond's consider_auto_knees: take each member's head-position
    /// interval widened by ±1 position, union them, and find the largest
    /// INTERIOR gap. A knee triggers when that gap exceeds auto-knee-gap plus
    /// the height of the beam stack (thickness/2 + (count−1)·translation).
    /// Returns the gap center (staff positions) or null for no knee.
    /// </summary>
    /// <remarks>LILYPOND-REF: beam.cc:968-1056 consider_auto_knees</remarks>
    private static double? AutoKneeGapCenter(ReadOnlySpan<StemCandidate> members, ReadOnlySpan<double> staffOffsets = default)
    {
        if (members.Length < 2) return null;

        // Head extents in staff positions, widened by 1 like head_extents.widen(1), in
        // ascending Lo. ⚠️ ONE ARRAY AND A STABLE INSERTION SORT, not Select/OrderBy/ToList:
        // this runs once per beam group, and the LINQ chain's iterators, sort buffers and
        // List were 2.29 MB of a 60.2 MB perf-plain1k keystroke (session 192, measured) —
        // 600 bytes to order four intervals. Insertion sort keeps OrderBy's STABLE order, so
        // intervals sharing a Lo stay in member order and the walk below sees the same
        // sequence it always has.
        var intervals = new (double Lo, double Hi)[members.Length];
        for (int i = 0; i < members.Length; i++)
        {
            double offset = staffOffsets.IsEmpty ? 0.0 : staffOffsets[i];
            var iv = (Lo: members[i].HeadMin - 1.0 + offset, Hi: members[i].HeadMax + 1.0 + offset);
            int j = i - 1;
            while (j >= 0 && intervals[j].Lo > iv.Lo)
            {
                intervals[j + 1] = intervals[j];
                j--;
            }
            intervals[j + 1] = iv;
        }

        // Walk the sorted union; track the largest interior gap.
        double maxGapLen = 0, gapCenter = 0;
        double coveredHi = intervals[0].Hi;
        for (int i = 1; i < intervals.Length; i++)
        {
            if (intervals[i].Lo > coveredHi)
            {
                double len = intervals[i].Lo - coveredHi;
                if (len >= maxGapLen)
                {
                    maxGapLen = len;
                    gapCenter = (coveredHi + intervals[i].Lo) / 2.0;
                }
            }
            coveredHi = Math.Max(coveredHi, intervals[i].Hi);
        }

        // threshold = auto-knee-gap + height_of_beams (staff spaces → ×2 positions).
        // LILYPOND-REF: beam.cc:1033-1040 — height_of_beams reads get_beam_translation,
        // which narrows to (3·ss + line − thickness)/3 from FOUR beams up (:129-145).
        int beamCount = members[0].BeamCount;
        for (int i = 1; i < members.Length; i++)
            if (members[i].BeamCount > beamCount) beamCount = members[i].BeamCount;
        double heightOfBeams = EngravingDefaults.BeamThickness / 2.0
            + (beamCount - 1) * EngravingDefaults.BeamTranslationOf(
                EngravingDefaults.BeamThickness, 1.0, beamCount);
        double thresholdPositions = (AutoKneeGap + heightOfBeams) * 2.0;

        return maxGapLen > thresholdPositions ? gapCenter : null;
    }

    private Fraction GetDuration(MusicItem item)
    {
        return item switch
        {
            NoteItem note => note.Duration,
            ChordItem chord => chord.Duration,
            RestItem rest => rest.Duration,
            _ => Fraction.Zero
        };
    }

    /// <summary>
    /// A rest a MANUAL beam runs over — it earns an invisible stem in the pattern. A spacer
    /// (LilyPond <c>s</c>) produces no grobs at all, so no stem and no pattern entry; a
    /// multi-measure <c>R</c> cannot stand inside a beam. Automatic beams still END at every
    /// rest (<see cref="IsBeamable"/> is unchanged) — only a written bracket spans one.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/beam-engraver.cc:211-218 acknowledge_rest,
    /// lily/auto-beam-engraver.cc:324-328 acknowledge_rest (force_end_).
    /// </remarks>
    private static bool IsCueStem(MusicItem item)
        => item is NoteItem { IsCue: true } or ChordItem { IsCue: true };

    private static bool IsBeamedRest(MusicItem item)
        => item is RestItem { IsSpacer: false, IsMultiMeasure: false };

    private bool IsBeamable(MusicItem item)
    {
        // GRACE TIME IS BEAMED BY ITS OWN GROUP, NOT BY THIS ONE. A grace run's beam is
        // quanted inside GraceNoteEngraver (the BeamedPrefix rule session 308 measured
        // against LilyPond), and grace columns take no measure time — letting them into the
        // main voice's grouper would draw a second beam AND let a grace note join the run of
        // the notes around it, which LilyPond never does: its Beam_engraver sits in the
        // Voice, but a grace's beam is bounded by the grace group.
        // ⚠️ SCAFFOLDING, like the renderer's skip: HANDOFF §2 U8 ⒝2 folds the grace beam
        // INTO this grouper rather than keeping two of them.
        if (item.GraceTime)
            return false;

        // A two-note tremolo pair beams regardless of its written duration
        // (halves joined by the subdivision's beams).
        if (item is NoteItem { TremoloPairBeams: > 0 } or ChordItem { TremoloPairBeams: > 0 })
            return true;
        var baseDuration = item switch
        {
            NoteItem note => note.BaseDuration,
            ChordItem chord => chord.BaseDuration,
            _ => Fraction.Whole
        };

        return baseDuration.Denominator >= 8;
    }

    private int GetBeamCount(MusicItem item)
    {
        switch (item)
        {
            case NoteItem { TremoloPairBeams: > 0 } tn: return tn.TremoloPairBeams;
            case ChordItem { TremoloPairBeams: > 0 } tc: return tc.TremoloPairBeams;
        }
        var baseDuration = item switch
        {
            NoteItem note => note.BaseDuration,
            ChordItem chord => chord.BaseDuration,
            // A beamed rest's invisible stem carries the rest's own written count into the
            // pattern (the Duration the beam engraver hands add_stem is the rest event's) —
            // an r4's stem carries zero, exactly LilyPond's "[r4 c8] can just as well be
            // modern notation" case (lily/beam-engraver.cc:253-262).
            RestItem rest => rest.BaseDuration,
            _ => Fraction.Quarter
        };

        int log2 = 0;
        long denom = baseDuration.Denominator;
        while (denom > 1)
        {
            denom >>= 1;
            log2++;
        }

        return Math.Max(0, log2 - 2);
    }

    /// <summary>
    /// Notehead staff-position range: single value for notes, bottom/top
    /// chord notes for chords. Feeds concaveness's close/far heads, the direction rule
    /// and the knee rule — the only "staff position" a beam member has (a chord's mean of
    /// its heads, which once rode along as a third number, is not a quantity LilyPond
    /// computes; see <see cref="BeamMember.HeadPositionMin"/>'s remarks).
    /// LILYPOND-REF: beam-quanting.cc calc_concaveness head_positions_.
    /// </summary>
    private static (int Min, int Max) GetHeadRange(MusicItem item) => item switch
    {
        NoteItem note => (note.StaffPosition, note.StaffPosition),
        ChordItem { Notes.Length: > 0 } chord =>
            (chord.Notes.Min(n => n.StaffPosition), chord.Notes.Max(n => n.StaffPosition)),
        _ => (4, 4)
    };

    /// <summary>
    /// Default beam stem direction for a NEUTRAL (non-polyphonic) beam.
    /// LILYPOND-REF: lily/beam.cc:876-940 Beam::get_default_dir — the head FARTHEST
    /// from the middle line decides, exactly as for a single chord: a head far above
    /// the centre puts stems DOWN, far below puts them UP. Only when the two extremes
    /// tie does a per-stem majority vote (then total distance) break it. Positions are
    /// staff positions with 0 = middle line, positive = above (matching LP).
    /// (Was previously the arithmetic MEAN of positions, which flips whole beams that
    /// straddle the line with an outlier, e.g. [+1,+1,+1,-2]: LP=up, mean=down.)
    /// </summary>
    /// <remarks>⚠️ TAKES A SPAN OF <see cref="StemCandidate"/>, NOT the built members: the
    /// rule is asked BEFORE the members exist, which is what lets each one be built once
    /// (see <see cref="StemCandidate"/>). Walking a List through IReadOnlyList also boxed
    /// its struct enumerator once per loop — three loops per beam group, 0.31 MB of a
    /// perf-plain1k keystroke (session 192, measured).</remarks>
    private static bool DefaultBeamStemUp(ReadOnlySpan<StemCandidate> members)
    {
        int extremeUp = 0, extremeDown = 0;
        foreach (var m in members)
        {
            if (m.HeadMax > 0) extremeUp = Math.Max(extremeUp, m.HeadMax);
            if (m.HeadMin < 0) extremeDown = Math.Min(extremeDown, m.HeadMin);
        }

        // ⚠️ A STEM THE WRITER TURNED (@stemUp / @stemDown) TURNS THE RULE OFF. LilyPond
        // sets force_dir while tallying — a stem whose `direction` property is already a
        // Direction contributes THAT rather than its pitch-derived one — and then skips the
        // extremes check entirely, so the beam is decided by the VOTE below instead of by
        // the farthest head. This is what makes `\stemDown` turn a whole beam over.
        // LILYPOND-REF: lily/beam.cc:894-905 Beam::get_default_dir (force_dir), :918 (the gate).
        bool forceDir = false;
        foreach (var m in members)
        {
            if (ForcedStemUpOf(m.Item) is not null) { forceDir = true; break; }
        }

        // The farther extreme wins.
        // LILYPOND-REF: lily/beam.cc:918-924 Beam::get_default_dir (extremes check).
        if (!forceDir)
        {
            if (Math.Abs(extremeUp) > -extremeDown) return false; // DOWN
            if (extremeUp < -extremeDown) return true;            // UP
        }

        // Tie: the per-stem vote (StemVote), each stem by its own natural direction.
        return StemVote(members, unturnedSide: null);
    }

    /// <summary>
    /// The direction of a beam inside a <c>voice { } { }</c> span: the voice's side — unless the
    /// writer turned a member (<c>@stemUp</c> / <c>@stemDown</c>), when the per-stem vote decides,
    /// the unturned stems voting the voice's side.
    /// </summary>
    /// <remarks>
    /// In LilyPond the span's <c>\voiceTwo</c> puts <c>Stem.direction</c> on the Voice, so EVERY
    /// stem of the beam carries a direction — a <c>\once \override</c> on one note replaces it for
    /// that stem alone — and <c>get_default_dir</c> sees them all as forced: the farthest-head
    /// rule is off and the tally decides. With nothing turned, the tally is unanimous and the
    /// answer is the voice's side, as before.
    /// LILYPOND-REF: scm/music-functions.scm:1042-1057 voicify-sublist / make-voice-props-set —
    ///   each <c>\\</c> sublist sets Stem.direction at its head.
    /// LILYPOND-REF: lily/beam.cc:894-905 Beam::get_default_dir — a stem whose direction is set
    ///   tallies it and raises force_dir; :918 get_default_dir — force_dir skips the extremes check.
    /// MEASURED, LilyPond 2.26.0 (Lab sessions/p1113/c1): the second voice's
    ///   <c>r8 e'8@stemUp f'@stemUp g'@stemUp</c> is beamed stems UP, its beam 1.19..1.81 above
    ///   the middle line; Lily# took the voice's side and drew it 4.5 below, stems down — the
    ///   twin <c>lysc ly</c> writes carried the overrides and LilyPond read them.
    /// </remarks>
    private static bool VoiceBeamStemUp(ReadOnlySpan<StemCandidate> members, bool voiceSide)
    {
        foreach (var m in members)
            if (ForcedStemUpOf(m.Item) is not null)
                return StemVote(members, voiceSide);
        return voiceSide;
    }

    /// <summary>
    /// LilyPond's per-stem majority vote, then total distance, then the neutral direction.
    /// <paramref name="unturnedSide"/> is what a stem nobody turned votes: null for its own
    /// natural direction (a neutral voice), the voice's side inside a <c>voice { } { }</c> span
    /// (<see cref="VoiceBeamStemUp"/>).
    /// </summary>
    /// <remarks>
    /// A stem whose head is exactly on (or symmetric about) the middle line has no
    /// natural direction, so LP counts it with neutral-direction = DOWN: its
    /// Stem::calc_default_direction is CENTER, and get_default_dir falls back to
    /// neutral-direction before tallying. Counting it UP flipped whole beams centred
    /// on the line (e.g. g'..d'' straddling the middle equally: LP=down, us=up), so
    /// the test is <c>&gt;=</c>, not <c>&gt;</c>.
    /// LILYPOND-REF: lily/beam.cc:895-916 (per-stem default/neutral direction tally),
    /// LILYPOND-REF: lily/beam.cc:928 (count[UP] - count[DOWN] majority vote).
    /// Each stem also contributes HOW FAR it reaches on its own side, which is what
    /// breaks a tied vote: LilyPond accumulates
    /// <c>total[dir] += max (int (-dir * head_positions (s)[-dir]), 0)</c> — the position of
    /// the head the stem STARTS from, i.e. the far one, and never below zero.
    /// LILYPOND-REF: lily/beam.cc:913-914 in get_default_dir, over head_positions.
    /// ⚠️ A FORCED STEM VOTES ITS OWN WAY, not its pitch's. LilyPond reads
    /// <c>get_property_data (s, "direction")</c> first and only falls back to
    /// <c>default-direction</c> when nothing set it — the same branch that raises force_dir.
    /// The DISTANCE it contributes is still read off its heads, on the side its
    /// (forced) direction starts from.
    /// LILYPOND-REF: lily/beam.cc:895-916 Beam::get_default_dir (the per-stem tally).
    /// </remarks>
    private static bool StemVote(ReadOnlySpan<StemCandidate> members, bool? unturnedSide)
    {
        int upVotes = 0, downVotes = 0, totalUp = 0, totalDown = 0;
        foreach (var m in members)
        {
            int mUp = Math.Max(0, m.HeadMax);
            int mDown = Math.Min(0, m.HeadMin);
            bool voteUp = ForcedStemUpOf(m.Item) ?? unturnedSide ?? !(Math.Abs(mUp) >= -mDown);
            if (!voteUp)
            {
                downVotes++;
                totalDown += Math.Max(m.HeadMax, 0);
            }
            else
            {
                upVotes++;
                totalUp += Math.Max(-m.HeadMin, 0);
            }
        }
        if (upVotes != downVotes) return upVotes > downVotes;

        // Tied vote: compare how far the two sides reach ON AVERAGE, then in total, and
        // only then fall back to the neutral direction.
        // LILYPOND-REF: lily/beam.cc:930-937 get_default_dir's tail —
        //   `total[UP]/count[UP] - total[DOWN]/count[DOWN]`
        //   (both sides non-empty), else `total[UP] - total[DOWN]`, else neutral-direction.
        // ⚠️ INTEGER division, because LilyPond's total_ and count_ are Drul_array<int>:
        //   two sides reaching 5 and 4 average the same there and fall through to the sum.
        // ⚠️ This replaced the SUM OF THE MEMBERS' mean staff position (a chord's arithmetic
        //   mean of its heads, once `BeamMember.StaffPosition` — not a quantity LilyPond
        //   computes; the property left with its last reader). MEASURED on the pair
        //   `<d' f'>8 <c'' g''>`: extremes tie at ±5 and the vote ties 1-1, LilyPond answers
        //   DOWN (both averages 5, both totals 5, so neutral wins) and the mean sum said −1
        //   and answered UP.
        if (upVotes > 0 && downVotes > 0)
        {
            int avgDiff = totalUp / upVotes - totalDown / downVotes;
            if (avgDiff != 0) return avgDiff > 0;
        }
        if (totalUp != totalDown) return totalUp > totalDown;
        return false; // neutral-direction = DOWN
    }

    /// <summary>
    /// One stem's beaming inputs, gathered BEFORE any <see cref="BeamMember"/> exists.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS TYPE IS WHY THE MEMBERS ARE BUILT ONCE. The direction rules
    /// (<see cref="DefaultBeamStemUp"/> and <see cref="AutoKneeGapCenter"/>) read only these
    /// fields, but neither can answer until every stem of the beam is known — so both
    /// builders used to construct a <see cref="BeamMember"/> per stem, clip the two outer
    /// ones into two MORE, and then rewrite EVERY member again with the direction the rules
    /// had just returned: ten objects for a four-stem beam. MEASURED (session 192, one
    /// perf-plain1k keystroke): 1.40 MB in the rewrite and about as much again in the first
    /// construction and the clip, out of 60.2 MB. Gathering the inputs here first lets each
    /// member be constructed once, already clipped and already pointed.
    /// </remarks>
    private readonly record struct StemCandidate(
        MusicItem Item, int ItemIndex, int MeasureIndex, int BeamCount,
        int BeamletLeft, int BeamletRight, int HeadMin, int HeadMax);

    /// <summary>
    /// The stem direction the writer asked for on this member (<c>@stemUp</c> /
    /// <c>@stemDown</c>), or null when nothing did.
    /// </summary>
    /// <remarks>
    /// ⚠️ READS <c>ForcedStemUp</c> AND NOT <c>StemUp</c>, which is the whole point: by the
    /// time a beam has been resolved <c>StemUp</c> answers the GROUP's direction for every
    /// member, so asking it here would make the beam read its own output.
    /// LILYPOND-REF: lily/beam.cc:898-903 — <c>get_property_data (s, "direction")</c>, the
    /// property nothing has written yet, against the <c>default-direction</c> callback.
    /// </remarks>
    private static bool? ForcedStemUpOf(MusicItem item) => item switch
    {
        NoteItem n => n.ForcedStemUp,
        ChordItem c => c.ForcedStemUp,
        _ => null,
    };

    /// <summary>
    /// Detects manual beam groups from HasBeamStart/HasBeamEnd flags on notes/chords.
    /// Returns the list of (startIndex, endIndex) ranges that are manually beamed.
    /// </summary>
    /// <remarks>
    /// Beams do not nest: a <c>[</c> while one is open is ignored, and the first <c>]</c>
    /// closes the open beam (<see cref="BeamPairing"/>). A bracket on an item a cross-measure
    /// pair <paramref name="consumed"/> is that pair's and not this bar's.
    /// </remarks>
    private List<(int start, int end)> DetectManualBeamGroups(
        Measure measure,
        int measureIndex,
        BeamingPattern.Options beamOptions,
        List<BeamGroup> beamGroups,
        HashSet<(int, int)>? consumed = null,
        IReadOnlyDictionary<int, List<TupletSpan>>? tupletSpans = null,
        int voiceIndex = 0,
        Func<int, int, bool?>? forceStemUpAt = null)
    {
        var ranges = new List<(int start, int end)>();
        int? beamStart = null;

        for (int i = 0; i < measure.Items.Length; i++)
        {
            var item = measure.Items[i];
            // A rest is a legal bound: LilyPond stems and beams a rest's column like any
            // other (RestItem.HasBeamStart). A spacer holds no column and so no bracket.
            bool hasStart = item switch
            {
                NoteItem note => note.HasBeamStart,
                ChordItem chord => chord.HasBeamStart,
                RestItem { IsSpacer: false } rest => rest.HasBeamStart,
                _ => false
            };
            bool hasEnd = item switch
            {
                NoteItem note => note.HasBeamEnd,
                ChordItem chord => chord.HasBeamEnd,
                RestItem { IsSpacer: false } rest => rest.HasBeamEnd,
                _ => false
            };
            if (consumed != null && consumed.Contains((measureIndex, i)))
                continue;

            switch (BeamPairing.Step(beamStart != null, hasStart, hasEnd))
            {
                case BeamPairing.Action.Open:
                    beamStart = i;
                    continue;
                case BeamPairing.Action.OpenAndClose:
                    beamStart = i;
                    break;
                case BeamPairing.Action.Close or BeamPairing.Action.NestedOpenAndClose:
                    break;
                default:
                    continue;
            }

            {
                int start = beamStart.GetValueOrDefault();   // set: an Open came first
                int end = i;

                // Collect beamable items in this range. A pickup measure's positions
                // start mid-bar (MeasureStartPosition) — the manual group's boundaries
                // are the writer's, but its BEAMLET subdivision still reads the beat grid.
                var group = new List<(MusicItem item, int index, Fraction startPos)>();
                Fraction pos = MeasureStartPosition(measure, beamOptions);
                // Calculate starting position
                for (int j = 0; j < start; j++)
                    pos = pos + GetDuration(measure.Items[j]);

                int visibleCount = 0;
                for (int j = start; j <= end; j++)
                {
                    var groupItem = measure.Items[j];
                    if (IsBeamable(groupItem))
                    {
                        group.Add((groupItem, j, pos));
                        visibleCount++;
                    }
                    // A rest under the bracket rides the beam as an invisible stem —
                    // LilyPond's beam engraver takes the stem the rest's rhythmic-head
                    // interface earns it and finds it invisible
                    // (lily/template-engraver-for-beams.cc:75 Stem::is_invisible).
                    // ⚠️ AT THE BOUND TOO, since 2026-09-07: this arm read `j > start &&
                    // j < end' on the belief that "the bracket always opens and closes on a
                    // note". LilyPond has no such rule — MEASURED (scratch/p345/beambound.ly)
                    // `r8[ c c c]' beams the rest's stem and the beam reaches it.
                    else if (IsBeamedRest(groupItem))
                    {
                        group.Add((groupItem, j, pos));
                    }
                    pos = pos + GetDuration(groupItem);
                }

                if (visibleCount >= 2)
                {
                    beamGroups.Add(CreateBeamGroup(group, measureIndex, beamOptions,
                        tupletSpans, voiceIndex, forceStemUpAt));
                    ranges.Add((start, end));
                }

                beamStart = null;
            }
        }

        return ranges;
    }

    private static bool IsInManualRange(int index, List<(int start, int end)> ranges)
    {
        foreach (var (start, end) in ranges)
        {
            if (index >= start && index <= end)
                return true;
        }
        return false;
    }
}






