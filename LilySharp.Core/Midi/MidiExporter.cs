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

using LilySharp.Core.Music;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Midi;

/// <summary>
/// Exports a LilySharp syntax tree to MIDI format.
/// </summary>
public sealed class MidiExporter
{
    private readonly int _ticksPerQuarter;
    private int _currentTick;
    // Grace notes steal their time from the FOLLOWING note (LilyPond's MIDI
    // convention): the graces sound before the beat's note, and that note's
    // sounding+advance duration is shortened by this many ticks so every later
    // note stays on the metric grid. Accumulated by ProcessGrace, consumed once
    // by the next timed event (note/chord/rest) via ConsumeGraceSteal.
    private int _pendingGraceSteal;
    private int _currentOctave = LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave;
    private int _currentNoteName = RelativeOctave.FrameStartStep; // c=0, d=1, e=2, f=3, g=4, a=5, b=6
    // Octave mode (mirrors MeasureCollector): false = relative (default), true =
    // `octave absolute` ('/, are offsets from a fixed C4 anchor, no carry).
    private bool _octaveAbsolute;

    // The part's RELATIVE-frame seed: `octave N` > instrument preset > the clef's own
    // octave, exactly as the page resolves it (InstrumentDefaults.AnchorOctave).
    private int _partOctaveAnchor = LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave;

    // …and the part's ABSOLUTE-mode base, which is a DIFFERENT rule and must not be folded
    // into the one above: only an explicit `octave N` moves it (OctaveContext: "the clef
    // default is deliberately NOT used here"). One field served both until 2026-08-02, so
    // giving the relative seed its clef step immediately dragged `octave absolute` parts
    // down with it.
    private int _partAbsoluteBase = LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave;

    // Preview-synth timbre family of the part currently playing, resolved
    // from its `instrument` property (or the part name itself).
    private int _currentTimbre;

    // The part whose music is being played, stamped on every note (MidiNote.Part) so the
    // finished stream splits into a track and a channel per part (SplitIntoPartTracks).
    // Null for music no part claims. Set and cleared where _currentTimbre is.
    private string? _currentPart;

    // Phrase bodies by name; a reference expands in place (fresh default
    // frame), declarations are silent. _activePhrases guards recursion.
    private Dictionary<string, SyntaxNode>? _phraseBodies;
    private readonly HashSet<string> _activePhrases = new();

    // Structure-driven playback: sections play in `structure { … }` order
    // (with |: :| repeats and volta alternatives), not declaration order.
    // Sections keyed by name. A name maps to a LIST because by-part grouping
    // declares the same section name once per part (`part melody { section A … }`,
    // `part bass { section A … }`); a structure reference plays them all.
    private Dictionary<string, List<SectionDeclarationSyntax>>? _sections;
    // The section HEADER registry (Semantics.SectionHeaders, the one spelling): a section's
    // own key / time / partial when it carries the directive but no inline music (by-section,
    // or a standalone by-part header `section A { key g major }`). Applied up front to every
    // part of the section, since it is not walked with the part cell's music. The meter is
    // applied at the same boundary — see Semantics.ScoreHomeMeter: the page reverts the meter
    // at every section boundary and this walk did not, so a mid-section `time 3/4` stayed in
    // the conductor track for the rest of the piece (measured 2026-08-31). The pickup arms
    // every part's first bar, as the page's does (MeasureCollector.Form.cs).
    private Semantics.SectionHeaders _sectionHeaders = Semantics.SectionHeaders.Empty;
    private bool _formDriven;
    private bool _formPlayed;
    private readonly HashSet<string> _declaredPlayed = new(StringComparer.Ordinal);

    // Part declarations by name (first-wins), built once in Export so PartTimbre /
    // PartOctaveAnchor / part-transpose lookups are O(1) instead of a full-tree
    // scan per part per section per repeat pass.
    private Dictionary<string, PartDeclarationSyntax> _partDecls = new();
    // Whether the file is written at concert pitch (`pitch concert`), read once per export —
    // ConcertPitch.FileIsConcert.
    private bool _fileConcert;
    // The file's top-level `transpose` (FileTranspose), read once per export: the interval every
    // part's transpose composes with, and its semitones for the chord rows (sounding pitch).
    private (int step, int alt, int oct)? _fileShift;
    private int _fileShiftSemitones;
    // The played score's own `transpose`, in semitones: what it engraves is what it sounds.
    private int _scoreTransposeSemitones;

    // Per-PART relative-pitch state WITHIN one section, so a part whose music is split
    // over more than one block picks its own chain up again instead of inheriting the
    // block that ran before it.
    // ⚠️ IT DOES NOT CROSS A SECTION BOUNDARY. It used to, under a comment saying that
    // matched the collector; it did not. `test/section-octave-reset` states the rule the
    // page and the MusicXML both follow — "octave resets to default at section
    // boundaries" — and "default" is the PART's own anchor, so a bass part reopens at
    // octave 3 (measured 2026-08-17: page C3, MIDI C4). The note VALUE rides the same
    // lane and had the same defect: `section A { c2 d }` then four bare letters played
    // four HALF notes against the page's four quarters.
    private readonly Dictionary<string, (int NoteName, int Octave, Fraction Dur)> _partPitchLanes = new();

    // Printed-copy ordinal per source position: the k-th onset of a source
    // position corresponds to the k-th PRINTED copy (phrase expansions).
    // Repeat passes whose material is engraved only ONCE (|: :| second pass,
    // percent/tremolo iterations) restore a snapshot so the ordinal replays.
    private Dictionary<int, int> _sourceOrdinals = new();

    private int NextOrdinal(int pos)
    {
        _sourceOrdinals.TryGetValue(pos, out int k);
        _sourceOrdinals[pos] = k + 1;
        return k;
    }
    private Fraction _defaultDuration = Fraction.Quarter;
    private int _tempo = 120;
    // The last tempo stated where the walk stands: a section header that states the standing
    // one again sends nothing (SectionHeaders.RestatesTempo). Not reset at a section.
    private TempoValue? _tempoStanding;
    /// <summary>The velocity a note sounds at when it carries no dynamic of its own — the
    /// last dynamic written in the PART being played, else <see cref="DefaultVelocity"/>.</summary>
    private int _velocity = DefaultVelocity;
    /// <remarks>LILYPOND-REF: scm/midi.scm dynamic-default-volume 0.71 → 90 (owner's decision
    /// 2026-10-27, with LilyPond's levels in <see cref="DynamicLevel"/>; it was 80, the old mf).</remarks>
    internal const int DefaultVelocity = 90;

    // The running velocity PER PART — the lane twin of _partPitchLanes for dynamics. A part's
    // lane opens at the velocity its last lane closed with (a `@p` in section A still sounds
    // in that part's section B, as the page's mark stands until the next one) and a part
    // never heard before opens at the default. Not cleared at a section boundary: a dynamic
    // is not among the things a section reopens (the octave frame and the note value are).
    // LILYPOND-REF: ly/performer-init.ly:100-103 Dynamic_performer — the performer that turns
    //   dynamics into volume is consisted in the VOICE, so each voice carries its own, and
    //   a `\p` in one staff leaves every other staff's volume where it was.
    // ⚠️ Until 2026-10-02 there was ONE running velocity for the whole export, and the lanes
    // are played one after another: a `@p` in one part leaked into whichever lane played
    // next — the other part of the same section, or the first part of the next section
    // (owner's report; Lab sessions/p748/probes/dyn: both parts at 50 where one was marked).
    private readonly Dictionary<string, int> _partVelocity = new();

    private int LaneVelocity(string part)
        => _partVelocity.TryGetValue(part, out int v) ? v : DefaultVelocity;

    // Every level the walk sets, in the order it sets them: the part it sets it in, where, and
    // whether a dynamic was WRITTEN there (else a lane opening at its carried level, or a
    // repeat's turn reopening at its entry level). ShareGrandStaffDynamics reads it.
    private readonly List<(string? Part, int Tick, int Level, bool Written)> _levelLog = new();

    // Where each section play of the form begins, in the order they are played (PlaySectionByName):
    // the notes' MidiNote.SectionPlay, which a hairpin's reach does not leave (SwellInstruments).
    private readonly List<int> _sectionPlayStarts = new();

    // The scripts an empty chord wrote (<>@accent), by part, for that part's onset that begins at
    // its moment — the next block's first where it ends one (ProcessChord's empty arm;
    // ApplyRunMarks plays them).
    private readonly Dictionary<string, List<ArticulationType>> _heldScripts = new(StringComparer.Ordinal);

    /// <summary>The running level is now <paramref name="level"/> — a dynamic written here
    /// (<paramref name="written"/>) or a level a lane or a repeat's turn reopens at.</summary>
    private void SetLevel(int level, bool written, string? part = null)
    {
        _velocity = level;
        // A lane or a turn reopening: an accent written on an empty chord before it is not this note's.
        if (!written)
        {
            _accentPending = null;
            _struckByPending = 0;
        }
        _levelLog.Add((part ?? _currentPart, _currentTick, level, written));
    }

    // An accent dynamic sounds at least this far over the level it is written in: `@sfz` in a
    // passage at ff (102) is still an accent, where its own number (104) would be none.
    private const int AccentOverStanding = 12;

    // The velocity an accent dynamic written on an empty chord (`<>@sfz`) or on a `<< >>` group
    // gives the next note struck (Hold, Standing).
    private int? _accentPending;

    // The number of the accent dynamic the note now being struck carries (MidiNote.Sforzando),
    // 0 with none; and the one an empty chord wrote for the next note (_accentPending's).
    private int _struckBy, _struckByPending;

    /// <summary>What an accent dynamic of number <paramref name="own"/> is struck at where the
    /// level is <paramref name="level"/>: its own number, or <see cref="AccentOverStanding"/>
    /// over the level where that is louder.</summary>
    internal static double AccentAt(int own, double level) => Math.Min(127, Math.Max(own, level + AccentOverStanding));

    // Every accent dynamic the walk strikes a note with, in the order it meets them: the part,
    // where, the accent's number (0 for an `@fp` / `@sfp`) and, for those two, the velocity of
    // the attack. ShareGrandStaffStrikes reads it.
    private readonly List<(string? Part, int Tick, int Own, int Attack)> _strikeLog = new();

    // The beat each note led in by grace notes is written on, by its part and where it sounds:
    // the graces sound from the beat (they steal from the note), the note a little after it.
    // An accent dynamic is a stroke of its WRITTEN moment (ShareGrandStaffStrikes), and until
    // session 1440 it was logged where the note sounds: c'4@p grace { e'16 } d'4@sfz over the
    // left hand's c4 c struck no left-hand note (Lab sessions/p1440/grace g2).
    private readonly Dictionary<(string Part, int Tick), int> _graceLeadIns = new();

    /// <summary>The written moment of the note sounding now from <see cref="_currentTick"/>: its
    /// beat when grace notes lead it in, else where it sounds. A grace's own is its run's beat.</summary>
    private int WrittenTick(bool grace = false)
        => grace ? _currentTick - _pendingGraceSteal
           : _graceLeadIns.TryGetValue((_currentPart ?? "", _currentTick), out int beat) ? beat : _currentTick;

    /// <summary>
    /// The velocity of the note a dynamic is written on, with the level standing after it set: a
    /// level (<c>@p</c>, <c>@ff</c>) stands from here on; <c>@sf</c>, <c>@sfz</c>, <c>@fz</c>,
    /// <c>@sffz</c>, <c>@rf</c> and <c>@rfz</c> are an accent on this one note, and the level
    /// stands as it stood; <c>@fp</c> and <c>@sfp</c> strike this note loud and leave the level
    /// at piano.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN (2026-11-14, a leftover of session 1227; musical validity is the judge of
    /// what plays, RULES §5.2): LilyPond's Dynamic_performer reads every absolute dynamic as a
    /// level, so its notes after an <c>\sfz</c> stay at the sforzato's volume until the next
    /// mark, and its <c>\sf</c> (1.00) is louder than <c>\fffff</c>. Until this date Lily# did
    /// the same: the notes after an <c>@sfz</c> in a piano passage played at 104. A sforzando is
    /// one note's; <c>sf</c> is <c>sfz</c> written short and sounds as it does.
    /// </remarks>
    private int Strike(DynamicSyntax dynamic)
    {
        // A percent repeat's repetition sounds its bars' notes and none of their dynamics: the
        // page draws the sign there and prints none, and a hairpin runs on through it (owner's
        // decision 2026-11-15, the MusicXML's HandleDynamicText) — ReplayPercentBody.
        if (_percentRepeating > 0)
            return _velocity;
        switch (dynamic.Level)
        {
            case DynamicLevel.SF or DynamicLevel.SFZ or DynamicLevel.FZ or DynamicLevel.SFFZ or DynamicLevel.RF or DynamicLevel.RFZ:
                int own = dynamic.Level == DynamicLevel.SF ? (int)DynamicLevel.SFZ : dynamic.Velocity;
                _struckBy = own;
                _strikeLog.Add((_currentPart, WrittenTick(_inGraceScripts), own, 0));
                return (int)AccentAt(own, _velocity);
            case DynamicLevel.FP or DynamicLevel.SFP:
                // Struck no softer than the level it is written in (`@fp` in a forte passage).
                int attack = Math.Max(dynamic.Velocity, _velocity);
                _strikeLog.Add((_currentPart, WrittenTick(_inGraceScripts), 0, attack));
                SetLevel((int)DynamicLevel.P, written: true);
                _struckBy = 0;
                return attack;
            default:
                SetLevel(dynamic.Velocity, written: true);
                _struckBy = 0;
                return dynamic.Velocity;
        }
    }

    /// <summary>A dynamic written where no note is struck — on an empty chord, on a group: a level
    /// stands from here, and an accent's velocity waits for the next note (<see cref="Standing"/>).</summary>
    private void Hold(DynamicSyntax dynamic)
    {
        int struck = Strike(dynamic);
        if (struck != _velocity)
        {
            _accentPending = struck;
            _struckByPending = _struckBy;
        }
    }

    /// <summary>The velocity a note with no dynamic of its own is struck at: the standing level,
    /// or the accent an empty chord before it wrote (<see cref="Hold"/>), once.</summary>
    private int Standing()
    {
        int velocity = _accentPending ?? _velocity;
        _accentPending = null;
        (_struckBy, _struckByPending) = (_struckByPending, 0);
        return velocity;
    }

    /// <summary>
    /// The parts of a grand staff (<c>grandStaff { staff rh  staff lh }</c>, the brace — one
    /// instrument's hands) share their dynamics: a note sounds at the last dynamic written in
    /// ANY of them at or before its onset — its own part's when both hands write one at the same
    /// moment — and keeps what its own marks add to that level (an accent). Owner's decision,
    /// 2026-10-14 (samples/nocturne.lys: the right hand's closing `@pp` chord sounded at 35 under
    /// a left hand that writes no dynamic at all and played every bar at the default 80). A
    /// bracket (`staffGroup`, `choirStaff`) is several instruments and keeps one level per part
    /// (the p748 rule above).
    /// </summary>
    /// <remarks>LILYSHARP-OWN: LilyPond's Dynamic_performer is consisted per Voice
    /// (ly/performer-init.ly:100-103), so its MIDI plays a dynamic in the hand it is written in
    /// only; a piano score writes one dynamic between the staves for both hands.</remarks>
    private void ShareGrandStaffDynamics(MidiTrack track)
    {
        if (_playedSpec == null || _levelLog.Count == 0)
            return;
        foreach (var group in GrandStaffPartSets(_playedSpec.Items))
        {
            if (group.Count < 2)
                continue;
            var own = group.ToDictionary(p => p, p => _levelLog
                .Where(e => e.Part == p).OrderBy(e => e.Tick).ToList(), StringComparer.Ordinal);
            var written = _levelLog.Where(e => e.Written && e.Part is { } p && group.Contains(p))
                .OrderBy(e => e.Tick).ToList();
            if (written.Count == 0)
                continue;
            for (int i = 0; i < track.Notes.Count; i++)
            {
                var n = track.Notes[i];
                if (n.Part is not { } part || !own.TryGetValue(part, out var mine))
                    continue;
                int at = LastAtOrBefore(written, n.StartTick);
                int self = LastAtOrBefore(mine, n.StartTick);
                if (at < 0 || self < 0)
                    continue;
                // The level the note stands at: its hand's last — and where the hand's voices
                // wrote different dynamics at that one moment (`voice { c'1@p } { e'1@f }`, each
                // voice keeping its own, ShareSpanDynamics), the note's own voice's. Until
                // 2026-11-14 (session 1235) it was the last one logged, whichever voice wrote
                // it: under a dynamic the other hand wrote later, the piano voice was moved by
                // the forte voice's distance and sounded under the level shared.
                int stands = mine[self].Level, level = SungVoices.Level(n);
                for (int k = self; k >= 0 && mine[k].Tick == mine[self].Tick; k--)
                    if (mine[k].Level == level) { stands = level; break; }
                // At one moment, the note's own hand's dynamic wins over the other's — its own
                // voice's first.
                int tie = at, hand = -1;
                for (int k = tie; k >= 0 && written[k].Tick == written[tie].Tick; k--)
                {
                    if (written[k].Part != part)
                        continue;
                    if (hand < 0)
                        hand = k;
                    if (written[k].Level == stands) { hand = k; break; }
                }
                if (hand >= 0)
                    at = hand;
                int shift = written[at].Level - stands;
                if (shift != 0)
                    track.Notes[i] = Releveled(n, shift);
            }
        }

        static int LastAtOrBefore(List<(string? Part, int Tick, int Level, bool Written)> list, int tick)
        {
            int lo = 0, hi = list.Count - 1, found = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (list[mid].Tick <= tick) { found = mid; lo = mid + 1; }
                else hi = mid - 1;
            }
            return found;
        }
    }

    /// <summary>
    /// An accent dynamic — <c>@sf</c>, <c>@sfz</c>, <c>@fz</c>, <c>@sffz</c>, <c>@rf</c>,
    /// <c>@rfz</c>, and the attack of an <c>@fp</c> or <c>@sfp</c> — written in one hand of a
    /// grand staff strikes the other hands too: every note they START at that moment (owner's
    /// decision 2026-11-15). A hand that starts no note there plays on as it was — the accent is
    /// a stroke, not a level — and a hand that writes its own accent dynamic at that moment
    /// plays its own. Until then the hand it was written in struck alone: under the right
    /// hand's <c>@sfz</c> the left hand's chord sounded at the level standing.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN, as <see cref="ShareGrandStaffDynamics"/> is and for its reason: LilyPond's
    /// Dynamic_performer is per Voice (ly/performer-init.ly:100-103); a piano score writes one
    /// sfz between the staves for both hands. Run AFTER the levels are shared: the strike is
    /// read at the level the other hand's note stands at (<see cref="AccentAt"/>; an
    /// <c>@fp</c>'s attack as it was struck), with what that note's own marks add on top, and it
    /// is the note's own from here on (<see cref="MidiNote.Sforzando"/>, <see cref="MidiNote.Accent"/>)
    /// — a hairpin the hands share reads it again at the level it has come to.
    /// The voices of ONE hand are not struck by one another's (each voice keeps its own
    /// dynamics, <see cref="ShareSpanDynamics"/>); no net sees that either way.
    /// </remarks>
    private void ShareGrandStaffStrikes(MidiTrack track)
    {
        if (_playedSpec == null || _strikeLog.Count == 0)
            return;
        foreach (var group in GrandStaffPartSets(_playedSpec.Items))
        {
            if (group.Count < 2)
                continue;
            var strikes = _strikeLog.Where(s => s.Part is { } p && group.Contains(p)).ToLookup(s => s.Tick);
            if (strikes.Count == 0)
                continue;
            for (int i = 0; i < track.Notes.Count; i++)
            {
                var n = track.Notes[i];
                // A note is struck at its written moment (a note led in by graces, at its beat);
                // a grace note is the beat's ornament, and the stroke is its note's.
                if (n.Part is not { } part || !group.Contains(part) || n.IsGrace || n.IsAfterGrace)
                    continue;
                int written = _graceLeadIns.TryGetValue((part, n.StartTick), out int beat) ? beat : n.StartTick;
                if (!strikes.Contains(written))
                    continue;
                // Its own hand's accent dynamic at this moment is the one it plays.
                bool own = false;
                (string? Part, int Tick, int Own, int Attack) strike = default;
                foreach (var s in strikes[written])
                {
                    own |= s.Part == part;
                    // Two other hands' at one moment: the louder.
                    if (Math.Max(s.Own, s.Attack) > Math.Max(strike.Own, strike.Attack))
                        strike = s;
                }
                if (own)
                    continue;
                int level = SungVoices.Level(n);
                int struck = Math.Clamp(
                    (strike.Own > 0 ? (int)AccentAt(strike.Own, level) : Math.Max(strike.Attack, level)) + n.Accent, 1, 127);
                if (struck <= n.Velocity)
                    continue;
                track.Notes[i] = n with { Velocity = struck, Accent = struck - level, Sforzando = strike.Own };
            }
        }
    }

    /// <summary><paramref name="n"/> where the level it is written in moves by
    /// <paramref name="shift"/> (a dynamic shared from another hand or voice): it keeps what its
    /// own marks add to the level, and an accent dynamic is read again at the new level
    /// (<see cref="SungVoices.StruckAt"/>) — an <c>@sfz</c> under a shared <c>@pp</c> is still
    /// its own 104, where carrying the difference would have dropped it with the level.</summary>
    private static MidiNote Releveled(in MidiNote n, int shift)
    {
        if (n.Sforzando == 0)
            return n with { Velocity = Math.Clamp(n.Velocity + shift, 1, 127) };
        int level = SungVoices.Level(n) + shift;
        int struck = Math.Clamp((int)Math.Round(SungVoices.StruckAt(n, level)), 1, 127);
        return n with { Velocity = struck, Accent = struck - level };
    }

    /// <summary>
    /// A hairpin is played: each note of the part is struck at the level the hairpin has reached
    /// at its onset (owner's decision 2026-11-14; until then only a singer swelled, and an
    /// instrument played every note of a crescendo at the level written before it). The rule is
    /// the singer's (<see cref="SungVoices.Swells"/>): from the hairpin's first note to the first
    /// level written after it, or two dynamics on where none follows. A hairpin is its PART's —
    /// every voice of the part follows it, as every voice follows the part's levels — and a
    /// grand staff's hands share it as they share those (<see cref="ShareGrandStaffDynamics"/>);
    /// but where several voices write hairpins of their own, each plays its own (VoiceLines).
    /// The level written stays on the note (<see cref="MidiNote.WrittenVelocity"/>) for the
    /// singer, who swells inside a note too.
    /// </summary>
    /// <remarks>LILYSHARP-OWN in its reach: LilyPond's Dynamic_performer ramps a hairpin with no
    /// target by a quarter of the volume range (lily/dynamic-performer.cc:233-272
    /// calc_departure_volume); this follows the singer's rule so that a part sounds one way sung or played.
    /// A note is struck once, so a held note does not swell (no controller is written).</remarks>
    private void SwellInstruments(MidiTrack track)
    {
        bool any = false;
        foreach (var n in track.Notes)
            any |= n.Swell != 0;
        if (!any)
            return;
        var groupOf = new Dictionary<string, int>(StringComparer.Ordinal);
        int groups = 0;
        if (_playedSpec != null)
            foreach (var set in GrandStaffPartSets(_playedSpec.Items))
            {
                foreach (string p in set)
                    groupOf.TryAdd(p, groups);
                groups++;
            }
        var lines = new Dictionary<int, List<int>>();
        for (int i = 0; i < track.Notes.Count; i++)
        {
            if (track.Notes[i].Part is not { } part || track.Notes[i].DurationTicks < 0)
                continue;
            if (!groupOf.TryGetValue(part, out int g))
                groupOf[part] = g = groups++;
            if (!lines.TryGetValue(g, out var line))
                lines[g] = line = new List<int>();
            line.Add(i);
        }
        // Where a level was written, for the hairpins to land on or stop at (MidiNote.LevelWritten):
        // the walk compares numbers, and `@p … @cresc … @decresc … @p` writes the same one twice.
        // (No observer for `Written`: no book yet has a level a lane or a repeat's turn reopens
        // at standing where a hairpin runs — Lab sessions/p1326/poisons.ps1 S10.)
        var writtenAt = new HashSet<(int Group, int Tick)>();
        foreach (var e in _levelLog)
            if (e.Written && e.Part is { } p && groupOf.TryGetValue(p, out int g))
                writtenAt.Add((g, e.Tick));
        if (writtenAt.Count > 0)
            foreach (var (g, line) in lines)
                foreach (int i in line)
                    if (writtenAt.Contains((g, track.Notes[i].StartTick)))
                        track.Notes[i] = track.Notes[i] with { LevelWritten = true };
        // …and the section play each note sounds in: the last that began at or before it.
        if (_sectionPlayStarts.Count > 0)
            for (int i = 0; i < track.Notes.Count; i++)
            {
                int play = _sectionPlayStarts.BinarySearch(track.Notes[i].StartTick + 1);
                play = (play < 0 ? ~play : play) - 1;
                if (play >= 0)
                    track.Notes[i] = track.Notes[i] with { SectionPlay = play };
            }
        foreach (var line in lines.Values.SelectMany(VoiceLines))
        {
            if (!line.Exists(i => track.Notes[i].Swell != 0))
                continue;
            // In time order; the notes of one moment keep the order they were written in.
            var order = line.OrderBy(i => track.Notes[i].StartTick).ToList();
            var notes = order.ConvertAll(i => track.Notes[i]);
            var (at, _) = SungVoices.Swells(notes, k => notes[k].StartTick, k => notes[k].StartTick + notes[k].DurationTicks);
            for (int k = 0; k < order.Count; k++)
            {
                int level = SungVoices.Written(notes[k]);
                int struck = Math.Clamp((int)Math.Round(at[k]), 1, 127);
                if (struck != level)
                    track.Notes[order[k]] = notes[k] with { Velocity = struck, WrittenVelocity = level };
            }
        }

        // A part's (or a grand staff's) notes as the lines its hairpins are read on: one line when
        // one voice writes hairpins — every voice follows it, as every voice follows the levels —
        // and, where SEVERAL voices write their own, a line each, as a voice that writes its own
        // dynamic at a moment plays its own (ShareSpanDynamics); a voice that writes none follows
        // the first voice that does. MEASURED before (2026-11-17, Lab sessions/p1290/hpmidi/v2):
        // `voice { c''4@mf@cresc d'' e'' f'' | g''1@f } { c'4@mf@decresc b a g | c'1@p }` was read
        // as one line from the first swell of the moment, and the crescendo above sank with the
        // decrescendo below, 86 82 78 74.
        List<List<int>> VoiceLines(List<int> line)
        {
            var keys = new List<(string? Part, int Voice)>();
            var swelling = new HashSet<(string? Part, int Voice)>();
            foreach (int i in line)
            {
                var key = (track.Notes[i].Part, track.Notes[i].Voice);
                if (!keys.Contains(key))
                    keys.Add(key);
                if (track.Notes[i].Swell != 0)
                    swelling.Add(key);
            }
            if (swelling.Count < 2)
                return [line];
            var lead = keys.First(swelling.Contains);
            var byKey = keys.Where(swelling.Contains).ToDictionary(k => k, _ => new List<int>());
            foreach (int i in line)
            {
                var key = (track.Notes[i].Part, track.Notes[i].Voice);
                byKey[swelling.Contains(key) ? key : lead].Add(i);
            }
            return byKey.Values.ToList();
        }
    }

    /// <summary>
    /// The voices of a span (<c>voice { } { }</c>) are one part's and share its dynamics by the
    /// MOMENT they are written at: a note sounds at the last dynamic written in any voice of
    /// the span at or before its onset — its own voice's when several write one at that moment —
    /// and keeps what its own marks add to the level (an accent). The level standing after the
    /// span is the last one written in it.
    /// </summary>
    /// <remarks>
    /// The voices are walked one after another with one running level, so until 2026-11-14 the
    /// second voice opened at the level the first one ENDED on: under
    /// <c>voice { c''1@p | d''1@f | } { c'1 | d'1 | }</c> the lower voice played both bars forte.
    /// LILYSHARP-OWN, as <see cref="ShareGrandStaffDynamics"/> is and for its reason: LilyPond's
    /// Dynamic_performer is per Voice (ly/performer-init.ly:100-103) and plays the lower voice at
    /// its default; a staff's dynamic is written once for the voices on it.
    /// </remarks>
    private void ShareSpanDynamics(MidiTrack track, List<(int LogFrom, int LogTo, int NotesFrom, int NotesTo)> lanes,
        int startTick, int levelAtStart)
    {
        if (lanes.Count < 2)
            return;
        // Every dynamic written in the span, by moment; at one moment in lane order.
        var written = new List<(int Tick, int Level, int Lane)>();
        for (int l = 0; l < lanes.Count; l++)
            for (int k = lanes[l].LogFrom; k < lanes[l].LogTo; k++)
                if (_levelLog[k].Written)
                    written.Add((_levelLog[k].Tick, _levelLog[k].Level, l));
        if (written.Count == 0)
            return;
        written.Sort(static (a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Lane.CompareTo(b.Lane));

        for (int l = 0; l < lanes.Count; l++)
        {
            for (int i = lanes[l].NotesFrom; i < lanes[l].NotesTo; i++)
            {
                var n = track.Notes[i];
                // The level this lane stood at when the note was struck: what it last set, written
                // or not (a repeat's turn reopening), else the level the span opened at.
                int own = levelAtStart;
                for (int k = lanes[l].LogFrom; k < lanes[l].LogTo; k++)
                    if (_levelLog[k].Tick <= n.StartTick)
                        own = _levelLog[k].Level;
                // The latest moment at or before the onset; at that moment the lane's own, else
                // the first lane's.
                int shared = -1;
                for (int k = 0; k < written.Count && written[k].Tick <= n.StartTick; k++)
                    if (shared < 0 || written[k].Tick > written[shared].Tick || written[k].Lane == l)
                        shared = k;
                if (shared < 0 || written[shared].Level == own)
                    continue;
                track.Notes[i] = Releveled(n, written[shared].Level - own);
            }
        }
        // After the span the part stands at the last level written in it.
        _velocity = written[^1].Level;
    }

    /// <summary>The part names under each brace (<see cref="Svg.Model.StaffGroupType.GrandStaff"/>)
    /// of the played score, every staff of the group at any depth.</summary>
    private static IEnumerable<HashSet<string>> GrandStaffPartSets(IEnumerable<Svg.Collector.RenderItemSpec> items)
    {
        foreach (var item in items)
        {
            if (item is not Svg.Collector.GrandStaffRenderSpec { GrandStaff: var g })
                continue;
            if (g.Type == Svg.Model.StaffGroupType.GrandStaff)
                yield return new HashSet<string>(PartsOf(g.Members), StringComparer.Ordinal);
            else
                foreach (var inner in GrandStaffPartSets(g.Members))
                    yield return inner;
        }

        static IEnumerable<string> PartsOf(IEnumerable<Svg.Collector.RenderItemSpec> members)
        {
            foreach (var m in members)
                switch (m)
                {
                    case Svg.Collector.SingleStaffSpec s: yield return s.Staff.VoiceName; break;
                    case Svg.Collector.CondensedStaffSpec c: foreach (var p in c.PartNames) yield return p; break;
                    case Svg.Collector.CombinedStaffSpec c: foreach (var p in c.PartNames) yield return p; break;
                    case Svg.Collector.GrandStaffRenderSpec inner: foreach (var p in PartsOf(inner.GrandStaff.Members)) yield return p; break;
                }
        }
    }

    private readonly Stack<(int numerator, int denominator)> _tupletStack = new();

    // The bar's context — the meter in force, the score's home meter, the pickup pending —
    // and its rules (a `time`, a section boundary, a `partial`, the bar line that spends it):
    // Semantics.BarContext, the one spelling the outputs move onto one by one (REFACTOR_PLAN
    // stage C2: this walk first). This walk counts durations, so the notes of a pickup need
    // nothing from it — the readers are MeasureTicks (what an empty `| |` bar, a bare `R` or a
    // chord row's first bar is worth) and PaddingTicks. MEASURED before the pickup arm existed
    // (session 357, scratch/p358/midi): `partial 4 | c'4 …` drew a one-beat spacer on the page
    // and sounded a FULL bar of silence here (first note at tick 1920 against 480 for the
    // `partial 4 s4 |` an author would type), both at the piece's opening and after a
    // mid-piece `partial` — the node fell to ProcessChildren and vanished. No book on disk
    // writes `partial N |` (13825 counted); the pair is kept honest by EmptyMeasureValidatorTests.
    private readonly Semantics.BarContext _bars = new();

    // The bar grid of the lane being played: where its current bar opened, the first note
    // that bar sounded, and whether that opening is a bar line at all (a lane's start may be
    // the middle of a bar a section boundary splits, or a bare anacrusis). A wrong-length
    // bar re-syncs at its closing bar line (AlignBarLine) — the page lays every part's bar
    // N under the others' bar N, and this walk, which counts durations, let one miscounted
    // bar push everything after it out of step with the other parts (owner's report
    // 2026-10-14, Lab sessions/p904/sync: `c'4 d e | g2 g c,8 | e1` beside a correct part
    // sounded its last bar an eighth early).
    private int _barStart;
    private int _barNotes;
    private bool _barKnown;
    // The first bar's length when the lane opens on a bar the parts disagree about
    // (FirstBarTargets), or null: that bar is then measured against this, not the meter.
    private int? _firstBarTicks;
    // The bar holds a phrase body, a repeat's turns or an `R1*N`: its bars close where their
    // beats fill, on the page as here (MeasureModel.Bar.Flowed) — AlignBarLine fills it out to
    // the bar line after its last full bar and cuts nothing.
    private bool _barFlows;
    // The length a note cut away by AlignBarLine carries until Export drops it: far enough
    // below zero that a tie extending it later cannot bring it back.
    private const int DroppedNote = int.MinValue / 2;

    // Tie handling: a tie (~) merges the next same-pitch note into the previous
    // one (one sustained note) instead of re-articulating it.
    // ⚠️ The previous ONSET, not the previous NOTE. A chord is one onset with several
    // notes, so `<c e>2 ~ <c e>2` has to extend BOTH of them; while this was a single
    // index a chord could neither be tied from nor tied into, and every tied chord
    // re-articulated in the MIDI while the page drew the tie and the MusicXML wrote
    // the second chord as a tie-stop (measured 2026-08-17 on 8 of 566 books).
    // ⚠️ ONE MEMORY PER PART, and these fields are the CURRENT part's (SyncTieSlot swaps them).
    // The walk plays a form section by section, every part's block of a section before the
    // next section, so a single slot was overwritten by the other parts between a part's
    // `c~ ||` and its next section's `c` — the tie the page draws over the boundary
    // re-articulated here whenever a book had two parts (measured 2026-09-28: `c''4~ ||` into
    // `c''4` sounded 480 + 480 ticks in a two-part book, 960 in a one-part one).
    private bool _tiePending;
    private readonly List<int> _lastOnset = new();
    private MidiTrack? _lastNoteTrack;
    // The section play (_sectionPlaySerial) the remembered onset sounded in — the section
    // carry rule (Svg.Collector.SectionPlayGraph): a tie is carried into the section PLAYED
    // next, over any repeat sign or ending, and no further (a section the part does not play
    // stands between: silence).
    private int _lastOnsetSerial;
    private string? _tieOwner;
    private readonly Dictionary<string, (bool Pending, int[] Onset, MidiTrack? Track, int Serial)> _tieSlots = new();
    // Counts every section play of the form, in the order they sound (PlaySectionByName).
    private int _sectionPlaySerial;

    /// <summary>Makes the tie fields the current part's, saving the previous part's.</summary>
    private void SyncTieSlot()
    {
        string part = _currentPart ?? "";
        if (part == _tieOwner)
            return;
        if (_tieOwner != null)
            _tieSlots[_tieOwner] = (_tiePending, _lastOnset.ToArray(), _lastNoteTrack, _lastOnsetSerial);
        _lastOnset.Clear();
        if (_tieSlots.TryGetValue(part, out var slot))
        {
            _tiePending = slot.Pending;
            _lastOnset.AddRange(slot.Onset);
            _lastNoteTrack = slot.Track;
            _lastOnsetSerial = slot.Serial;
        }
        else
        {
            _tiePending = false;
            _lastNoteTrack = null;
        }
        _tieOwner = part;
    }

    /// <summary>Sets the current part's pending tie.</summary>
    private void SetTiePending(bool pending)
    {
        SyncTieSlot();
        _tiePending = pending;
    }

    /// <summary>The notes a tie arriving at this onset may extend — the previous
    /// onset's, when a tie is pending on the same track in the same section play or the one
    /// played just before it, and nothing otherwise. The
    /// caller consumes each index it uses, so a chord that sounds one pitch twice
    /// cannot extend one note twice.</summary>
    private List<int> OpenTieTargets(MidiTrack track)
    {
        SyncTieSlot();
        bool carries = _lastOnsetSerial == _sectionPlaySerial || _lastOnsetSerial + 1 == _sectionPlaySerial;
        return _tiePending && carries && _lastNoteTrack == track ? new List<int>(_lastOnset) : new List<int>();
    }

    /// <summary>Extend the tied-from note of <paramref name="midiPitch"/> and return its
    /// index, or -1 when nothing ties into it. A tie joins noteheads of the SAME pitch —
    /// `&lt;c e&gt;~ &lt;c g&gt;` sustains the c and articulates the g — so an unmatched
    /// member starts its own note rather than silently borrowing a neighbour's.</summary>
    /// <remarks>The extension is the full written <paramref name="durationTicks"/>, not an
    /// articulation-shortened length: a staccato note that is tied-FROM gains full length
    /// on the merge. Rare (tie-over-staccato); kept deliberately, matching the intent of a
    /// sustained tied note.
    /// <para>
    /// The SAME pitch is the key and the quarter tone both (<paramref name="quarterBend"/>):
    /// <c>c~ cih</c> sounds two notes, the second bent, as LilyPond's tie joins only equal
    /// pitches (lily/tie-engraver.cc:158-165 compares <c>tone_pitch</c>, which counts the quarter
    /// tone; an enharmonic pair, one key and no bend, still ties). The key
    /// alone was compared until the external review of 2026-12-21 (item 25), so the c was held
    /// unbent through the c quarter-sharp.
    /// </para></remarks>
    private int ExtendTied(MidiTrack track, List<int> targets, int midiPitch, int durationTicks, int quarterBend = 0)
    {
        for (int k = 0; k < targets.Count; k++)
        {
            int i = targets[k];
            if (i < 0 || i >= track.Notes.Count || track.Notes[i].Pitch != midiPitch
                || track.Notes[i].QuarterBend != quarterBend) continue;
            track.Notes[i] = track.Notes[i] with
            {
                DurationTicks = track.Notes[i].DurationTicks + durationTicks,
            };
            targets.RemoveAt(k);
            return i;
        }
        return -1;
    }

    /// <summary>Record what this onset sounded, so the next tie knows what to extend.</summary>
    private void CloseOnset(MidiTrack track, List<int> indices, bool startsTie)
    {
        SyncTieSlot();
        // The part played an onset before this one and no silence came since (ForgetOnset), in
        // this section play or the one before it: these notes follow a note (MidiNote.FollowsNote).
        if (_lastOnset.Count > 0 && _lastNoteTrack == track
            && (_lastOnsetSerial == _sectionPlaySerial || _lastOnsetSerial + 1 == _sectionPlaySerial))
        {
            foreach (int i in indices)
                if (i >= 0 && i < track.Notes.Count && track.Notes[i].StartTick == _currentTick && !track.Notes[i].FollowsNote)
                    track.Notes[i] = track.Notes[i] with { FollowsNote = true };
        }
        _lastOnset.Clear();
        _lastOnset.AddRange(indices);
        _lastNoteTrack = track;
        _tiePending = startsTie;
        MarkTiedOut();
        _lastOnsetSerial = _sectionPlaySerial;
    }

    /// <summary>Writes the current part's pending tie on the notes of its last onset
    /// (<see cref="MidiNote.TiedOut"/>) — in a book played along its timeline, the only one with
    /// jumps the printed walk does not see (<see cref="PlayedTimeline"/>). A tie is written two
    /// ways, on the note (<c>CloseOnset</c>'s <c>startsTie</c>) and as the item after it
    /// (<c>TieSyntax</c> in the sequence), and both come here.</summary>
    private void MarkTiedOut()
    {
        if (_lastNoteTrack is not { } track)
            return;
        foreach (int i in _lastOnset)
            if (i >= 0 && i < track.Notes.Count && track.Notes[i].TiedOut != _tiePending)
                track.Notes[i] = track.Notes[i] with { TiedOut = _tiePending };
    }

    /// <summary>What the onset's marks ask of a singer and not of an instrument (owner's requests
    /// 2026-11-09, sessions 1182 and 1183): a breath after it (<c>@breath</c>, <c>@caesura</c>; a
    /// note tied into counts, its breath being after the tie's end), a hairpin beginning or ending.</summary>
    private static void MarkForSinger(MidiTrack track, IReadOnlyList<int> onset, IEnumerable<SyntaxNode> marks)
    {
        bool breath = false, inhale = false, ends = false;
        int swell = 0;
        (double Depth, double? Rate)? vibrato = null;
        string? sing = null;
        var head = SungGlide.Into.None;
        var tail = SungGlide.OutOf.None;
        foreach (var mark in marks)
        {
            switch (mark)
            {
                // The pitch moves a singer makes (Cantoria's request 2, a trial): into the head, out of the end.
                case ArticulationSyntax { Type: ArticulationType.Scoop }:
                    head = SungGlide.Into.FromBelow;
                    break;
                case ArticulationSyntax { Type: ArticulationType.Plop }:
                    head = SungGlide.Into.FromAbove;
                    break;
                case ArticulationSyntax { Type: ArticulationType.Fall }:
                    tail = SungGlide.OutOf.Down;
                    break;
                case ArticulationSyntax { Type: ArticulationType.Doit }:
                    tail = SungGlide.OutOf.Up;
                    break;
                // A fall or a doit written with it is where the note goes: a slide only where neither is.
                case ArticulationSyntax { Type: ArticulationType.None, Name: "glissando" or "slide" } when tail == SungGlide.OutOf.None:
                    tail = SungGlide.OutOf.ToNext;
                    break;
                case ArticulationSyntax { Type: ArticulationType.Breath }:
                    breath = inhale = true;
                    break;
                case ArticulationSyntax { Type: ArticulationType.Caesura }:
                    breath = true;
                    break;
                case DynamicSyntax { Level: DynamicLevel.None } hairpin when SyntaxFacts.IsDynamicSpannerName(hairpin.DynamicToken.Text):
                    swell = hairpin.DynamicToken.Text == "cresc" ? 1 : -1;
                    break;
                case MusicMarkSyntax { IsSpanEnd: true } end when SyntaxFacts.IsDynamicSpannerName(end.Name):
                    ends = true;
                    break;
                case MusicMarkSyntax written when AnnotationValues.Vibrato(written) is { } v:
                    vibrato = v;
                    break;
                // Several `@sing(…)` on one note are one: a name's last value stands.
                case MusicMarkSyntax settings when AnnotationValues.Sing(settings) is { } s:
                    sing = AnnotationValues.SingText([.. AnnotationValues.SingOf(sing), .. s]);
                    break;
                // The bare word is an articulation's node (a name with no argument list).
                case ArticulationSyntax { Type: ArticulationType.None, Name: "vibrato" }:
                    vibrato = (AnnotationValues.VibratoDefaultDepth, null);
                    break;
            }
        }
        var glide = new SungGlide(head, tail);
        if (!breath && !ends && swell == 0 && vibrato == null && sing == null && glide.IsNone)
            return;
        foreach (int i in onset)
            track.Notes[i] = track.Notes[i] with
            {
                BreathAfter = breath, Inhale = inhale, Swell = swell, SwellEnds = ends,
                Vibrato = vibrato?.Depth, VibratoRate = vibrato?.Rate, Sing = sing, Glide = glide,
            };
    }

    /// <summary>A silence (a rest, a slash) ends the tie memory both ways: no tie is pending
    /// past it, and nothing before it can be extended by a tie written after it.</summary>
    private void ForgetOnset()
    {
        SyncTieSlot();
        _tiePending = false;
        _lastOnset.Clear();
        _lastNoteTrack = null;
    }

    // Sounding-pitch transpose for the part currently being played. A part option
    // transpose: shifts every note by the interval's semitones (no respelling).
    private SyntaxNode? _root;

    /// <summary>The capo fret (the file's top-level <c>capo N</c> line, read through the plan of
    /// the score being played, <see cref="_playedSpec"/>), 0 for none: a <c>diagram(…)</c> item's
    /// strings sound that many semitones higher. Read once per export (<see cref="_capo"/>).</summary>
    private int Capo
    {
        get
        {
            if (_capo < 0)
                _capo = _root != null ? Semantics.LayoutPlanReader.ResolveFor(_root, _playedSpec).Chords.Capo : 0;
            return _capo;
        }
    }

    private int _capo = -1;
    private int _currentTransposeSemitones;

    // The file's scores as chord diagrams read them (ChordDiagramScores.Of), read once per export.
    private IReadOnlyList<Semantics.ChordDiagramScores.Score>? _diagramScores;

    /// <summary>
    /// The diagram the score being played draws under a chord row's <paramref name="entry"/> (the
    /// page's <c>ChordNameCollector.DiagramOf</c>): its open strings, lowest first, its frets counted
    /// from the capo, and the capo — or null where it draws none (no <c>chordDiagrams all</c>, no
    /// written shape, no table entry; <c>chordDiagrams none</c>) or the row sounds moved from what it
    /// writes (a transpose, a row typed for a transposing part), whose diagram is another chord's.
    /// </summary>
    private (int[] Open, System.Collections.Immutable.ImmutableArray<int> Frets, int Capo)? DrawnRowShape(
        ChordEntrySyntax entry, Music.ChordStructure chord, string rowName, int drop)
    {
        if (_root == null || _playedSpec == null || drop != 0 || _fileShiftSemitones + _scoreTransposeSemitones != 0)
            return null;
        _diagramScores ??= Semantics.ChordDiagramScores.Of(_root);
        var placing = Semantics.ChordDiagramScores.TuningsOfRowIn(_root, rowName, _diagramScores);
        var (score, word) = placing.FirstOrDefault(p => p.Score.Spec?.Name == _playedSpec.Name);
        if (score == null || word == null)
            return null;
        var (shapes, _) = Semantics.ChordDiagramScores.ShapesOf(entry);
        if (shapes.IsEmpty && !score.DrawsNamesAlone)
            return null;
        var tuning = Tablature.Tunings.Parse(word);
        string? section = score.Table != null ? Semantics.ChordDiagramScores.SectionNameOf(entry) : null;
        return Music.ChordShapes.Drawn(tuning, shapes, score.All, chord, score.Table, section, score.Capo) is { } drawn
            ? (Tablature.Tunings.GetTuning(tuning), drawn.Frets, score.Capo)
            : null;
    }

    /// <summary>The sounding MIDI pitches of a drawn shape (<see cref="DrawnRowShape"/>), lowest string first.</summary>
    private static List<int> ShapePitches((int[] Open, System.Collections.Immutable.ImmutableArray<int> Frets, int Capo) shape)
    {
        var pitches = new List<int>();
        for (int i = 0; i < shape.Frets.Length && i < shape.Open.Length; i++)
            if (shape.Frets[i] >= 0)
                pitches.Add(shape.Open[i] + shape.Capo + shape.Frets[i]);
        return pitches;
    }

    /// <summary>Written pitch → MIDI key: the chromatic transpose. The ONE funnel every
    /// pitched emission uses, so the transpose cannot miss a path. (A phrase-scoped
    /// DIATONIC shift was applied here first, in the written key, until the reference
    /// interval argument that armed it was removed 2026-08-28.)</summary>
    /// <remarks>
    /// ⚠️ THE RESULT IS NOT CLAMPED — <see cref="SoundKey"/> does that, once, where the note
    /// is emitted. It used to clamp here, and three callers then added a chord or arpeggio
    /// octave to the CLAMPED value and clamped again: <c>&lt;c e g&gt;,</c> on a chord already over the
    /// ceiling came out an octave below where the arithmetic says, because the shift was
    /// applied to 127 rather than to the pitch. Keeping the range out of the arithmetic also
    /// gives the warning something true to say about how far outside a note fell.
    /// </remarks>
    private int WrittenToMidi(int step, int alter, int octave)
    {
        return RelativeOctave.StepToMidi(step, alter, octave) + _currentTransposeSemitones;
    }

    /// <summary>The written key a note actually SOUNDS at: MIDI has 128 keys, so anything
    /// outside 0-127 is pinned to the edge — and said so, because the page and the MusicXML
    /// keep the octave the source wrote and only this output silently loses it.</summary>
    /// <remarks>
    /// ⚠️ THIS IS THE ONLY PLACE THE RANGE IS APPLIED. A book that runs off the top does it
    /// by its own spelling — `a'' a'' a''` in relative mode climbs two octaves a note — and
    /// the result was a run of identical 127s that no output, log or net mentioned
    /// (measured 2026-08-17: `audit/lpreg/fermata-b-obs-probe` pins 2 of 4 notes, and
    /// `test/section-meter-resets-to-global` 9 of 14, both in silence).
    /// </remarks>
    private int SoundKey(int writtenKey, int position)
    {
        if (writtenKey is >= 0 and <= 127) return writtenKey;
        _outOfRange.Add((position, writtenKey));
        return Math.Clamp(writtenKey, 0, 127);
    }

    // Every note this export could not sound where it was written: (source offset, the key
    // the arithmetic asked for). Reported rather than dropped — HANDOFF §2F, "if you drop
    // something, say so in Warnings".
    private readonly List<(int Position, int Key)> _outOfRange = new();

    /// <summary>One line per pitch this export had to pin to the edge of the MIDI range.</summary>
    public IReadOnlyList<string> Warnings => _outOfRange
        .Select(o => $"pitch out of MIDI range at offset {o.Position}: key {o.Key} "
            + $"sounds as {Math.Clamp(o.Key, 0, 127)} (the page and the MusicXML keep the written octave)")
        .Concat(_channelWarnings)
        .Concat(_tempoWarnings.Distinct())
        .ToList();

    // Phrase auto-transpose (movable motif): a phrase written in the score's home
    // key sounds in whatever key is in effect where it is referenced. _ambientTonic
    // tracks the running key (reset to home per section, advanced by key changes);
    // the reference site adds the home→ambient shift to _currentTransposeSemitones.
    private KeyTonic _homeTonic = KeyTonic.CMajor;
    private KeyTonic _ambientTonic = KeyTonic.CMajor;

    // The running WRITTEN key signature (sharps; flats negative) that scale-degree
    // chords (<d 3 5>) stack against. Reset to the score's key per section; the
    // part transpose is applied separately (semitone shift), so this stays written.
    private int _homeKeySharps;
    private int _keySharps;
    // The key the PIECE is in, for the one key lane a .mid has (MidiFile.KeyStarts): the
    // file's own; in a file that states none, its first part's header key — a single part
    // written `part melody { key bes major … }` is a piece in B flat (test/part-header-key).
    // Not what a degree chord stacks in: that is each part's (ArmKeyLane).
    private int _pieceKeySharps;

    // The running key PER PART inside the section being played — the lane twin of
    // _partPitchLanes for the key: a `key` written in a part's music is that part's alone
    // (LYS2023 says so), and a part's HEADER key is its home, so the key a part's block opens
    // in is the one its last block of this section left, else the section header's, else its
    // own header's, else the file's (ArmKeyLane). Until 2026-11-15 there was ONE running key:
    // a part header's `key d major` made every part's degree chords stack in D major (the
    // last header to state one won), and a key one part's music changed went on into the
    // next part's block — where the page kept each part in its own.
    private readonly Dictionary<string, (KeyTonic Tonic, int Sharps)> _partKeyLanes = new(StringComparer.Ordinal);
    // The key the section's header states for every part of it, or null.
    private (KeyTonic Tonic, int Sharps)? _sectionHeadKey;

    /// <summary>Opens <paramref name="partName"/>'s key lane: the key its block starts in.</summary>
    private void ArmKeyLane(string partName)
    {
        (_ambientTonic, _keySharps) = _partKeyLanes.TryGetValue(partName, out var left) ? left
            : _sectionHeadKey ?? PartHomeKey(partName) ?? (_homeTonic, _homeKeySharps);
        NotePartKey(partName);
    }

    // Each part's keys of the file being exported (MidiFile.PartKeyStarts).
    private Dictionary<string, SortedDictionary<int, int>>? _partKeyStarts;

    /// <summary>The key <paramref name="partName"/> is in from the current tick, as it sounds —
    /// the part's lane twin of <see cref="NoteKey(int)"/>, its transposition in.</summary>
    private void NotePartKey(string? partName)
    {
        if (_partKeyStarts == null || partName == null)
            return;
        if (!_partKeyStarts.TryGetValue(partName, out var lane))
            _partKeyStarts[partName] = lane = [];
        lane[_currentTick] = (((_keySharps * 7 + PartPlaybackShift(partName)) % 12) + 12) % 12;
    }

    /// <summary>The key a part's header states — its home — or null: the file's is.</summary>
    /// <remarks>
    /// ⚠️ Its SHARPS, under the file's TONIC: a part header's key is the signature the part is
    /// written under (what a degree chord stacks in), and NOT a modulation a phrase is moved
    /// to — the page plays `riff` in `part a { key d major }` as written, where a section
    /// header's or an in-music `key d major` moves it up a tone (measured 2026-11-15, Lab
    /// sessions/p1278/probe/ph.png; ScoreHomeKey.Read leaves the header out for the same reason).
    /// </remarks>
    private (KeyTonic Tonic, int Sharps)? PartHomeKey(string partName)
        => _partDecls.TryGetValue(partName, out var decl) && ScoreHomeKey.PartHeaderDeclaration(decl) is { } key
            ? (_homeTonic, SharpsOf(key))
            : null;

    private static int SharpsOf(KeySignatureSyntax key)
        => key.IsCustom ? 0 : KeySpelling.SharpsFor(
            key.Pitch.ToFullString().Trim().ToLowerInvariant(),
            key.Mode.Text.ToLowerInvariant()) ?? 0;

    /// <summary>
    /// The <c>form</c> to play, or null for the default (<see cref="ScoreForms.Primary"/>).
    /// </summary>
    /// <remarks>
    /// One <c>.mid</c> carries one arrangement, so a file with several movements needs one
    /// export per movement — which is what <c>lysc midi --score</c> / <c>--all</c> ask for.
    /// LilyPond answers the same way: two <c>\score</c> blocks with <c>\midi { }</c> write
    /// two files, <c>ts.mid</c> and <c>ts-1.mid</c> (2.26.0, measured).
    /// </remarks>
    public FormDeclarationSyntax? Form { get; init; }

    /// <summary>
    /// The <c>score</c> being written, or null to resolve it from the tree (the one whose
    /// form is being played, else the first).
    /// </summary>
    /// <remarks>
    /// Read for THREE things, all "what does this score show": which part a BARE section
    /// belongs to (<see cref="_bareSectionOwner"/>), which chord rows sound
    /// (<see cref="_soundingChordRows"/>) and which parts sound (<see cref="_soundingParts"/>).
    /// Everything else this export does is read from the music itself, so a file with no
    /// <c>score</c> at all plays exactly as before.
    /// </remarks>
    public RenderSpec? Score { get; init; }

    /// <summary>
    /// True: every part of the file sounds, whatever <see cref="Score"/> shows — the score still
    /// decides the form, the bare sections' owner and the chord rows that sound, so the timeline
    /// is the score's. The preview's practice menu lists the parts the score leaves out this way
    /// (owner's request 2026-11-09: "list every part, whatever the score; let the parts not in
    /// the score sound too"); until then that list was taken from an export with no score
    /// named, which falls to the FILE'S FIRST score — empty whenever the first score was the
    /// one shown. The <c>.mid</c> export never sets it.
    /// </summary>
    public bool AllParts { get; init; }

    /// <summary>
    /// The part a section that declares no <c>partName { }</c> block belongs to: the one
    /// part the score engraves, or null when the score names none or several.
    /// </summary>
    /// <remarks>
    /// ⚠️ WHY THE SCORE IS THE ONE WHO KNOWS. <c>section A { c4 … }</c> written outside any
    /// part block is music no block claims, and the only statement in the file that says
    /// whose it is is <c>score { staff bl }</c>. The page has always read it that way
    /// (RenderSpecParser → GetPartDefaults); this export did not read <c>score</c> at all,
    /// so a bare section got no part header, no anchor, no sounding shift and no
    /// section-boundary reset. MEASURED 2026-08-17 on
    /// <c>part bl { clef bass } section A { c'4 d e f } section B { g'4 f e d }</c>: the
    /// page and the MusicXML read C5 D5 E5 F5 / G4 F4 E4 D4, the MIDI played G6 for that
    /// second <c>g'</c>. Put the same music inside <c>bl { }</c> blocks and the difference
    /// is gone — which is the pair that says this is attribution and nothing else.
    /// <para>
    /// ⚠️ ONLY WHEN THE SCORE NAMES EXACTLY ONE PART. Two parts means the page draws the
    /// same music twice, in two registers, and one MIDI line cannot be both; that case is
    /// left as it was and warned about. It has NO instance in the corpus — 23 of the 566
    /// books write bare sections, 19 of them declare a non-default part, and not one gives
    /// a bare section to more than one part (measured 2026-08-17, HANDOFF §2F ⒢).
    /// </para>
    /// </remarks>
    private string? _bareSectionOwner;

    /// <summary>Initializes a new <see cref="MidiExporter"/> with the given timing resolution.</summary>
    public MidiExporter(int ticksPerQuarter = MidiFile.DefaultTicksPerQuarter)
    {
        _ticksPerQuarter = ticksPerQuarter;
    }

    private Dictionary<string, DrumInfo>? _drumOverrides; // drummap { } per-score
    private bool _exported;

    /// <summary>Exports the given syntax tree to a <see cref="MidiFile"/>. An exporter exports ONE tree:
    /// its walk state (the clock, the frames, the warnings) is not reset, so a second call would start
    /// where the first ended — it throws instead (review 2026-12-21). Make a new one.</summary>
    public MidiFile Export(SyntaxTree tree)
    {
        if (_exported)
            throw new InvalidOperationException("A MidiExporter exports one tree; make a new one for the next.");
        _exported = true;
        _drumOverrides = DrumOverrides.Build(tree.GetRoot());
        var midi = new MidiFile { TicksPerQuarterNote = _ticksPerQuarter };
        _barTicks = midi.BarTicks;
        _sectionStarts = midi.SectionStarts;
        _keyStarts = midi.KeyStarts;
        _partKeyStarts = midi.PartKeyStarts;

        var conductorTrack = new MidiTrack { Name = "Tempo", Channel = 0 };
        _conductorTrack = conductorTrack;
        // The default tempo at tick 0; a book's own `tempo` replaces it there (SetTempo:
        // one event per moment).
        conductorTrack.SetTempo(0, BpmToMicroseconds(_tempo));
        midi.Tracks.Add(conductorTrack);

        var mainTrack = new MidiTrack { Name = "Track 1", Channel = 0 };
        _root = tree.GetRoot();
        _capo = -1;
        _diagramScores = null;
        // Every section's voices and canonical bar count (SectionBarCounts, the semantic
        // counter): a part voice that writes fewer bars than its section-mates is padded
        // with silence when its play ends (PaddingTicks), as the page pads its staff.
        _sectionBars = Svg.Collector.SectionBarCounts.BuildSemanticIndex(_root);
        _phraseBodiesOfRoot = null;
        _meterPlan = Svg.Collector.SectionMeterPlan.Build(_root);
        _phraseBodies = new Dictionary<string, SyntaxNode>();
        _sections = new Dictionary<string, List<SectionDeclarationSyntax>>();
        _partDecls = new Dictionary<string, PartDeclarationSyntax>();
        var sectionsInOrder = new List<SectionDeclarationSyntax>();
        foreach (var n in _root.DescendantNodes())
        {
            if (n is PhraseDeclarationSyntax ph)
                _phraseBodies[ph.Name.Text] = ph.Body;
            else if (n is VariableDeclarationSyntax vd)
                _phraseBodies[vd.Name.Text] = vd.Expression;
            else if (n is SectionDeclarationSyntax sd)
            {
                if (!_sections.TryGetValue(sd.Name.Text, out var sameName))
                    _sections[sd.Name.Text] = sameName = new List<SectionDeclarationSyntax>();
                sameName.Add(sd);
                sectionsInOrder.Add(sd);
            }
            else if (n is PartDeclarationSyntax pd)
                _partDecls.TryAdd(pd.Name.Text, pd); // first-wins, matching the old first-match scans
        }
        _sectionHeaders = Semantics.SectionHeaders.Read(sectionsInOrder);
        _fileConcert = ConcertPitch.FileIsConcert(_root);
        _fileShift = PitchTransposer.NullIfIdentity(FileTranspose.Read(_root));
        _fileShiftSemitones = _fileShift is { } fs ? PitchTransposer.IntervalSemitones(fs.step, fs.alt, fs.oct) : 0;
        _homeTonic = ScoreHomeKey.Read(_root);
        _ambientTonic = _homeTonic;
        _homeKeySharps = ScoreHomeKey.Sharps(_root);
        _keySharps = _homeKeySharps;
        _pieceKeySharps = ScoreHomeKey.Declaration(_root) != null ? _homeKeySharps
            : ScoreHomeKey.PartHeaderDeclaration(_root.DescendantNodes<PartDeclarationSyntax>().FirstOrDefault()) is { } firstParts
                ? SharpsOf(firstParts) : 0;
        var (homeBeats, homeBeatType) = ScoreHomeMeter.Read(_root);
        _bars.HomeMeter = new Semantics.Meter(homeBeats, homeBeatType);
        // A top-level `time none` is the home too, as the page (MeasureBuilder.SetHomeMeter) and the
        // twin (LilyPondExporter) read it: a section that states no meter opens senza misura. Until
        // session 1446 only the pair was read, so such a section played in 4/4 and a bar longer than
        // four beats lost what ran past the fourth (AlignBarLine) with no warning, while the page drew
        // every note (Hatsuzuri's report 2026-12-28: `time none` … `e'4 g' a' c'' e'' f'' |`).
        _bars.HomeSenzaMisura = ScoreHomeMeter.Declaration(_root) is { IsSenzaMisura: true };
        _bars.SpendPartial();
        _formDriven = _root.DescendantNodes().OfType<FormDeclarationSyntax>().Any();
        _formPlayed = false;
        _declaredPlayed.Clear();
        _timeline.Clear();
        _signCuts = SignCutBars.For(_root, ScoreForms.Primary(_root));
        if (_signCuts is { IsEmpty: true })
            _signCuts = null;
        _playedSpec = RenderSpecParser.PlayedSpec(tree, Score, Form);
        _scoreTransposeSemitones = _playedSpec?.ScoreTranspose is { } moved
            ? PitchTransposer.IntervalSemitones(moved.step, moved.alt, moved.oct) : 0;
        _bareSectionOwner = RenderSpecParser.SingleEngravedPart(tree, Score, Form);
        _soundingChordRows = SoundingChordRows(tree, Score, Form);
        _flatRows = Semantics.FlatChordRows.Of(_root, _soundingChordRows);
        _flatRowsPlay = -1;
        _soundingParts = AllParts ? null : SoundingParts(_playedSpec);
        // A part a placed lyrics row sings sounds although no staff shows it (owner's decision
        // 2026-11-09, docs/singing-design.md §3): the row is the lyric line of a melody the score
        // does not engrave, and the preview sings it — so its notes are here, with the singer's
        // stand-in sound, and its words land on them (SingLyrics).
        if (_soundingParts != null && _playedSpec != null)
            _soundingParts.UnionWith(Svg.Collector.SungStaves.UnseenSungParts(_root, _playedSpec));
        // The rows that strum to a strokes part take that part's strokes (a recorder's walk
        // reads them first); the recorder itself reads none.
        _strokesPartOfRow.Clear();
        _strokesByRow = _recordStrokesFor == null ? StrokesOfPlacedRows(tree) : new(StringComparer.Ordinal);
        _partPitchLanes.Clear();
        _partVelocity.Clear();
        _velocity = DefaultVelocity;
        _sourceOrdinals = new Dictionary<int, int>();
        _swing.Clear();
        OpenBarGrid(mainTrack, null);
        _levelLog.Clear();
        _heldScripts.Clear();
        _holds.Clear();
        _sectionPlayStarts.Clear(); // (no net uses one exporter twice — the same open as the logs around it)
        _strikeLog.Clear();
        _graceLeadIns.Clear();
        _pedalLog.Clear();
        _anyPedal = tree.GetRoot().DescendantNodes().Any(n => PedalMark(n) != null);
        _guitarLines.Clear();
        _onGuitarLineCarrier = false;
        _anyGuitarLine = tree.GetRoot().DescendantNodes().Any(n => GuitarLineMark(n) != null);
        ProcessNode(_root, mainTrack, conductorTrack);
        int printedEnd = _currentTick;
        // A flat chord track's bars past the music go on (owner's decision 2026-11-07): bars of
        // the SCORE's meter in its home key — they stand after every section, and a section
        // that states no meter opens at the home — as the page pads the staves with them
        // (MeasureCollector.ExtendStavesToTheRows), the twin writes them and the MusicXML adds
        // their measures (MusicXmlExporter.EmitFlatRowsPastTheMusic).
        var pastTheMusic = _flatRows.Rest().ToList();
        if (pastTheMusic.Count > 0)
        {
            if (_bars.OpenSection(null, null))
                conductorTrack.SetTimeSignature(_currentTick, _bars.Meter.Beats, _bars.Meter.BeatType);
            _ambientTonic = _homeTonic;
            _keySharps = _homeKeySharps;
            int end = _currentTick;
            foreach (var (row, items) in pastTheMusic)
                end = Math.Max(end, PlayChordRow(items, row, _currentTick, mainTrack, _strokesByRow.GetValueOrDefault(row)));
            printedEnd = Math.Max(printedEnd, end);
            // Their bar lines, for the metronome and the loop (MidiFile.BarTicks), as the page draws them.
            int barTicks = FractionToTicks(_bars.MeterLength);
            for (int t = _currentTick + barTicks; t <= end && barTicks > 0; t += barTicks)
                _barTicks.Add(t);
        }
        ShareGrandStaffDynamics(mainTrack);
        ShareGrandStaffStrikes(mainTrack);
        SwellInstruments(mainTrack);
        // The notes an overfull bar ran past its bar line (AlignBarLine), once nothing indexes
        // the track any more.
        mainTrack.Notes.RemoveAll(n => n.DurationTicks < 0);
        EndTheHolds(mainTrack);
        SwingNotes(mainTrack);

        // Ensure there is an initial time signature at tick 0. If the score already
        // declared one at the downbeat (ProcessTimeSignature added it), keep that and
        // do NOT insert another: seeding the running (post-processing, i.e. final)
        // value here put a spurious downbeat event on any score whose time signature
        // changes later. Only seed the default when no tick-0 signature exists.
        if (!conductorTrack.TimeSignatures.Any(ts => ts.Tick == 0))
            conductorTrack.SetTimeSignature(0, _bars.Meter.Beats, _bars.Meter.BeatType);

        // The parts the score does not show are stripped HERE, after the whole stream is
        // played and before it is split: every part walked as before, so the timeline (a
        // section's length, a lane's padding, a tie's target, the tempo and meter events) is
        // the one the page has, and only the notes of the unseen parts leave it. Stripping
        // before the split also keeps them off the channel plan.
        if (_soundingParts is { } sounding)
        {
            mainTrack.Notes.RemoveAll(n => n.Part is { } part && !IsChordRowTrack(part) && !sounding.Contains(part));
            mainTrack.TextMarks.RemoveAll(r => r.Part is { } part && !IsChordRowTrack(part) && !sounding.Contains(part));
        }

        // A book played along its timeline (below) takes its words afterwards, on the notes as
        // they are PLAYED: a verse is the words of a pass, and the printed timeline has one.
        bool playedLater = _timeline is { Count: > 0 };
        var passRegionsWritten = new HashSet<int>();
        foreach (var n in mainTrack.Notes)
            if (n.PassRegionAt >= 0)
                passRegionsWritten.Add(n.PassRegionAt);
        if (!playedLater)
        {
            KeepPassNotes(mainTrack, null);
            SingLyrics(tree, mainTrack);
        }
        SplitIntoPartTracks(midi, mainTrack);
        AddPedals(midi, mainTrack.Name);
        // Each note's printed bar, while the notes and the bar lines are still as printed.
        TagPrintedBars(midi);
        // The time an `@rit` or a fermata moves, as printed — before the music is laid out as played.
        ApplyExpressiveTempo(conductorTrack);
        // The music was walked once, as printed: now it is played (PlayedTimeline).
        if (_timeline is { Count: > 0 } marks)
        {
            var passes = PlayedTimeline.Unfold(midi, marks, printedEnd);
            foreach (var partTrack in midi.Tracks)
                KeepPassNotes(partTrack, passes);
            var played = new MidiTrack();
            foreach (var partTrack in midi.Tracks)
                played.Notes.AddRange(partTrack.Notes);
            SingLyrics(tree, played, passes);
            // …and land where the main track's do: in the first part track (SplitIntoPartTracks).
            if (midi.Tracks.Count > 1)
                midi.Tracks[1].Lyrics.AddRange(played.Lyrics);
        }

        if (passRegionsWritten.Count > 0)
        {
            foreach (var track in midi.Tracks)
                foreach (var n in track.Notes)
                    if (n.PassRegionAt >= 0)
                        passRegionsWritten.Remove(n.PassRegionAt);
            SilentPassRegions = passRegionsWritten;
        }

        return midi;
    }

    // The `pass N {` regions open in the walk: the track, its first note's index, the passes.
    private readonly Stack<(MidiTrack Track, int First, PassSet Passes, int At)> _passRegions = new();

    /// <summary>
    /// After <see cref="Export(SyntaxTree)"/>: the source positions of the <c>pass N { … }</c>
    /// regions that wrote notes and none of whose notes is played — every pass named is one the
    /// music never makes there (a <c>pass 2</c> outside a repeat, a <c>pass 3</c> in a repeat
    /// played twice). <see cref="Semantics.PassRegionValidator"/> warns about them.
    /// </summary>
    public IReadOnlyCollection<int> SilentPassRegions { get; private set; } = [];

    /// <summary>
    /// Drops each note written inside <c>pass N { … }</c> from the passes it is not of: the
    /// pass of the PLAYED tick it starts at (<see cref="PlayedTimeline.PassAt"/>, the table a
    /// `verse N` reads), or pass 1 in a book that plays straight through (<paramref name="passes"/>
    /// null). Its time stays: the bar sounds a rest where it was dropped.
    /// </summary>
    private static void KeepPassNotes(MidiTrack track, IReadOnlyList<RepeatStream.PassStretch>? passes)
        => track.Notes.RemoveAll(n => !n.OnlyPasses.IsEmpty
            && !n.OnlyPasses.Contains(passes == null ? 1 : PlayedTimeline.PassAt(passes, n.StartTick)));

    /// <summary>Gives every note the bar it is printed in (<see cref="MidiNote.PrintedBar"/>): the
    /// number of printed bar lines at or before its start — so a pickup is bar 0 and the first
    /// whole bar 1 after it, else the first bar 0, as the page numbers its measures. Called while
    /// the walk is still as printed (before PlayedTimeline lays the piece out as it plays).</summary>
    private static void TagPrintedBars(MidiFile midi)
    {
        var lines = midi.BarTicks.Where(t => t > 0).ToArray();     // (a SortedSet: ascending)
        foreach (var track in midi.Tracks)
            for (int i = 0; i < track.Notes.Count; i++)
            {
                var n = track.Notes[i];
                int at = Array.BinarySearch(lines, n.StartTick);
                int bar = at >= 0 ? at + 1 : ~at;
                track.Notes[i] = n with { PrintedBar = bar };
            }
        foreach (var track in midi.Tracks)
            for (int i = 0; i < track.TextMarks.Count; i++)
            {
                var r = track.TextMarks[i];
                int at = Array.BinarySearch(lines, r.StartTick);
                track.TextMarks[i] = r with { PrintedBar = at >= 0 ? at + 1 : ~at };
            }
    }

    // Every pedal mark the walk plays, in the order it plays them: the part it is in, and where.
    // (The guitar lines' state is beside ProcessNode: PlayUnderGuitarLines.)
    private readonly List<(string? Part, int Tick, bool Down, int Controller)> _pedalLog = new();
    private bool _anyPedal;

    /// <summary>Whether <paramref name="node"/> is a pedal mark, and which: the pedal's MIDI
    /// controller and whether it goes down — `@sustain` / `@!sustain` (CC 64), `@sostenuto` /
    /// `@!sostenuto` (CC 66), `@unaCorda` / `@!unaCorda` or `@treCorde` (CC 67); null for
    /// anything else. The last two since 2026-11-13 (grammar evaluation 4): they were drawn
    /// and exported to MusicXML and LilyPond, and the MIDI said nothing.</summary>
    /// <remarks>LILYPOND-REF: lily/piano-pedal-performer.cc Piano_pedal_performer — the three
    /// pedals are controllers 64 (sustain), 66 (sostenuto) and 67 (una corda).</remarks>
    private static (int Controller, bool Down)? PedalMark(SyntaxNode node) => node switch
    {
        // A start is a bare word (an articulation), a terminator a mark.
        ArticulationSyntax { Type: ArticulationType.None } a when a.NameToken.Text == "sustain" => (PedalChange.Sustain, true),
        ArticulationSyntax { Type: ArticulationType.None } a when a.NameToken.Text == "sostenuto" => (PedalChange.Sostenuto, true),
        ArticulationSyntax { Type: ArticulationType.None } a when a.NameToken.Text == "unaCorda" => (PedalChange.Soft, true),
        ArticulationSyntax { Type: ArticulationType.None } a when a.NameToken.Text == "treCorde" => (PedalChange.Soft, false),
        MusicMarkSyntax { Name: "sustain" } m => (PedalChange.Sustain, !m.IsSpanEnd),
        MusicMarkSyntax { Name: "sostenuto" } m => (PedalChange.Sostenuto, !m.IsSpanEnd),
        MusicMarkSyntax { Name: "unaCorda" } m => (PedalChange.Soft, !m.IsSpanEnd),
        MusicMarkSyntax { Name: "treCorde" } => (PedalChange.Soft, false),
        _ => null,
    };

    /// <summary>
    /// Gives each track the pedal it plays under (owner's decision 2026-11-02,
    /// docs/pedal-playback-design.md): the marks of its own part and, on a grand staff, of the
    /// other hands too, as a piano's levels are shared (<see cref="ShareGrandStaffDynamics"/>): a
    /// pedal written in the left hand holds the right hand's tune. A mark pressing a pedal already
    /// down is a change, up and down at one tick. A pedal the form leaves down lifts at the end.
    /// </summary>
    /// <remarks>LILYSHARP-OWN: LilyPond's Piano_pedal_performer is consisted per Voice
    /// (ly/performer-init.ly:100-105), so its MIDI plays a pedal in the hand it is written in only;
    /// a piano's pedal holds the whole instrument.</remarks>
    private void AddPedals(MidiFile midi, string unclaimedTrack)
    {
        if (_pedalLog.Count == 0)
            return;
        var groups = _playedSpec == null ? [] : GrandStaffPartSets(_playedSpec.Items).Where(g => g.Count >= 2).ToList();
        // Each pedal is its own: a sustain is not lifted by a tre corde.
        foreach (var byPedal in _pedalLog.GroupBy(e => e.Controller))
        {
        int controller = byPedal.Key;
        foreach (var marks in byPedal.GroupBy(e => e.Part is { } part ? groups.FirstOrDefault(g => g.Contains(part))?.Min(StringComparer.Ordinal) ?? part : unclaimedTrack))
        {
            var members = marks.First().Part is { } one && groups.FirstOrDefault(g => g.Contains(one)) is { } group ? group : new HashSet<string> { marks.Key };
            var changes = new List<PedalChange>();
            bool down = false;
            foreach (var mark in marks.OrderBy(e => e.Tick))
            {
                if (mark.Down)
                {
                    // Both hands marking one moment are one press.
                    if (down && changes[^1].Tick == mark.Tick)
                        continue;
                    if (down)
                        changes.Add(new PedalChange(mark.Tick, false, controller));
                    changes.Add(new PedalChange(mark.Tick, true, controller));
                }
                else if (down)
                    changes.Add(new PedalChange(mark.Tick, false, controller));
                down = mark.Down;
            }
            if (down)
                changes.Add(new PedalChange(midi.EndTick, false, controller));
            foreach (var track in midi.Tracks.Where(t => members.Contains(t.Name)))
                track.Pedals.AddRange(changes);
            }
        }
        // One list a track, in tick order, whatever the pedal (a stable sort: a change stays up, then down).
        foreach (var track in midi.Tracks)
            if (track.Pedals.Count > 1)
            {
                var ordered = track.Pedals.Select((c, i) => (c, i)).OrderBy(x => x.c.Tick).ThenBy(x => x.i).Select(x => x.c).ToList();
                track.Pedals.Clear();
                track.Pedals.AddRange(ordered);
            }
    }

    // The one line that names the parts the channel plan gave another part's sound, when the
    // score plays more than fifteen different programs (PlanChannels), reported through Warnings.
    private readonly List<string> _channelWarnings = new();

    /// <summary>
    /// Splits the finished note stream into a track per part, each on its own channel with its
    /// General MIDI program (HANDOFF §2 F-midi).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The stream is played into ONE track first and split afterwards, on purpose: ties,
    /// voices, repeats and forms are resolved against that track while it is being written
    /// (OpenTieTargets indexes its notes), and splitting the finished list leaves all of that
    /// exactly as it was. Each note already knows its part (<see cref="MidiNote.Part"/>).
    /// </para>
    /// <para>
    /// Tracks follow the order in which each part first sounds; music no part claims keeps the
    /// old "Track 1". A pitched part takes the next channel from 0, stepping over 9 (the GM
    /// drum channel); drum notes keep channel 9 inside their part's track. With more than
    /// fifteen pitched parts the parts of one program share (<see cref="PlanChannels"/>) —
    /// a channel carries one sound — and <see cref="Warnings"/> says so only when the programs
    /// themselves do not fit. A drum-only track sends no program change.
    /// </para>
    /// <para>
    /// LILYSHARP-OWN: LilyPond's performer gives each staff its own channel in the same way
    /// but has no preset table; the sound a part plays is Lily#'s
    /// <see cref="Semantics.PartHeaderDefaults.MidiProgram"/>.
    /// </para>
    /// </remarks>
    private void SplitIntoPartTracks(MidiFile midi, MidiTrack mainTrack)
    {
        _channelWarnings.Clear();
        if (mainTrack.Notes.Count == 0)
            return;

        var order = new List<string?>();
        var byPart = new Dictionary<string, List<MidiNote>>(StringComparer.Ordinal);
        List<MidiNote>? unclaimed = null;
        foreach (var note in mainTrack.Notes)
        {
            if (note.Part is null)
            {
                if (unclaimed == null) { unclaimed = new List<MidiNote>(); order.Add(null); }
                unclaimed.Add(note);
                continue;
            }
            if (!byPart.TryGetValue(note.Part, out var list))
            {
                byPart[note.Part] = list = new List<MidiNote>();
                order.Add(note.Part);
            }
            list.Add(note);
        }

        // The chord rows' tracks (PlayChordRow) come AFTER every part's, whenever they first
        // sound, so a placed row never moves a part off the channel it had before rows sounded.
        order = order.Where(p => p is null || !IsChordRowTrack(p))
            .Concat(order.Where(p => p is not null && IsChordRowTrack(p)))
            .ToList();

        // A part only a voice sounds (docs/lyrics-singer-design.md §5): the preview gives it the
        // singing voice, and its instrument is the stand-in — the
        // named midiInstrument, else the preset's sound, else, for a singer that names neither,
        // the General MIDI choir (52, "choir aahs") rather than LilyPond's acoustic grand.
        var partSounds = _playedSpec is { } shownSpec ? Svg.Collector.SungStaves.Of(_root!, shownSpec) : null;
        var sungParts = partSounds == null ? new HashSet<string>(StringComparer.Ordinal)
            : partSounds.Sung.Except(partSounds.Played, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        var programs = new List<int>(order.Count);
        var pitchedParts = new List<bool>(order.Count);
        foreach (var part in order)
        {
            programs.Add(part is null ? 0
                // (a chord row's track: the row's midiInstrument, else the default sound — owner's decision 2026-12-03)
                : IsChordRowTrack(part) ? ChordRowProgram(part) ?? 0
                : Header(part) is { MidiInstrument: null, Preset: null } && sungParts.Contains(part) ? GeneralMidi.ChoirAahs
                : Header(part).MidiProgram);
            pitchedParts.Add((part is null ? unclaimed! : byPart[part]).Any(n => n.Channel != 9));
        }
        var (channels, sounds) = PlanChannels(order.Select(p => p ?? mainTrack.Name).ToList(), programs, pitchedParts,
            order.Select(p => p is null ? null : Header(p).MidiChannel).ToList());

        bool first = true;
        for (int index = 0; index < order.Count; index++)
        {
            var part = order[index];
            var notes = part is null ? unclaimed! : byPart[part];
            int program = sounds[index];
            bool pitched = pitchedParts[index];
            int channel = channels[index];

            var track = new MidiTrack
            {
                Name = part ?? mainTrack.Name,
                Channel = channel,
                Program = pitched ? program : null,
            };
            foreach (var note in notes)
                track.Notes.Add(note.Channel == 9 ? note : note with { Channel = channel });
            if (first)
            {
                track.Lyrics.AddRange(mainTrack.Lyrics);
                first = false;
            }
            // The part's rests with its notes (a part of rests alone has no track: nothing of it
            // plays); the ones of no part (the form's section names) where the notes of no part
            // are, else on the first track.
            track.TextMarks.AddRange(mainTrack.TextMarks.Where(r => r.Part == part
                || (r.Part is null && index == 0 && !order.Contains(null))));
            midi.Tracks.Add(track);
        }
    }

    /// <summary>
    /// The channel each part plays on and the program it sounds there (grammar evaluation 4,
    /// 2026-11-13): sixteen channels, one of them the kit's, hold fifteen pitched sounds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Up to fifteen pitched parts: a channel each, in order, stepping over the kit's — as it
    /// always was. More: every DIFFERENT program is promised a channel first, and the channels
    /// left over go to the parts in order; a part that finds none left shares the first channel
    /// of its own program, so no channel is ever given two sounds while the programs fit
    /// (a big band's two altos, four trumpets, four trombones and the piano's two hands).
    /// More than fifteen different programs: the two nearest by General MIDI number — the same
    /// family first — become one sound, the earlier part's, until fifteen are left, and ONE
    /// warning names the parts that play with another's sound.
    /// </para>
    /// <para>
    /// ⚠️ Until then the sixteenth pitched part on took an earlier part's channel only when that
    /// part happened to hold a channel by its own program, and otherwise channel 1 with a
    /// warning — the seventeenth part of a big band, its bass, played with the first alto's
    /// sound or gave the alto its own (Lab eval4 bigband r-05).
    /// </para>
    /// <para>
    /// LILYSHARP-OWN: a second port (meta event 0x21, a port a track) would give sixteen more
    /// channels, but a player that reads one port — most do — then plays both ports' channels
    /// as one, with no part knowing; sharing within the sixteen sounds the same everywhere.
    /// The preview plays these channels too (playbackCore.ts: one program a channel).
    /// </para>
    /// <para>
    /// A part that names its channel (<c>midiChannel N</c>, owner's decision 2026-11-28: a DAW's
    /// track is set up for a channel) plays there, and the parts that name none share out the
    /// channels left — the kit's and the named ones stepped over — by the rules above. Warned:
    /// two parts naming one channel with two sounds (a channel holds one program: the later
    /// track's is heard), a pitched part on channel 10 (a General MIDI synth plays it as drums),
    /// a part of drums alone naming another channel (its kit stays on 10: the preview's synth
    /// sounds a kit only there — LILYSHARP-OWN), and no channel left for the parts that name none.
    /// </para>
    /// </remarks>
    private (int[] Channels, int[] Programs) PlanChannels(
        IReadOnlyList<string> names, IReadOnlyList<int> programs, IReadOnlyList<bool> pitched,
        IReadOnlyList<int?>? named = null)
    {
        const int Kit = 9;
        int count = names.Count;
        var channels = new int[count];
        var sounds = programs.ToArray();
        Array.Fill(channels, Kit);
        // The parts that name their channel: there, and out of the share below.
        var taken = new Dictionary<int, int>();   // channel -> the first part that named it
        for (int i = 0; i < count; i++)
        {
            if (named?[i] is not { } ch)
                continue;
            if (!pitched[i])
            {
                if (ch != Kit)
                    _channelWarnings.Add($"part '{names[i]}' plays drums alone, and a kit sounds on channel 10: "
                        + $"its midiChannel {ch + 1} is not used");
                continue;
            }
            channels[i] = ch;
            if (ch == Kit)
                _channelWarnings.Add($"part '{names[i]}' is on channel 10, the drum kit's: a General MIDI synth "
                    + "(and the preview) plays its notes as drums");
            if (taken.TryGetValue(ch, out int first) && sounds[first] != sounds[i])
                _channelWarnings.Add($"parts '{names[first]}' and '{names[i]}' are both on channel {ch + 1} with two sounds "
                    + $"(\"{GeneralMidi.InstrumentNames[sounds[first]]}\", \"{GeneralMidi.InstrumentNames[sounds[i]]}\"): "
                    + "a channel holds one, and the later part's is heard");
            taken.TryAdd(ch, i);
        }
        var free = Enumerable.Range(0, 16).Where(c => c != Kit && !taken.ContainsKey(c)).ToList();
        var parts = Enumerable.Range(0, count).Where(i => pitched[i] && named?[i] is null).ToList();
        if (parts.Count == 0)
            return (channels, sounds);
        if (free.Count == 0)
        {
            _channelWarnings.Add("every pitched channel is named by a part: "
                + string.Join(", ", parts.Select(i => $"'{names[i]}'")) + " play on channel 1");
            foreach (int i in parts)
                channels[i] = 0;
            return (channels, sounds);
        }
        int Pitched = free.Count;
        int Nth(int n) => free[n];
        if (parts.Count <= Pitched)
        {
            for (int k = 0; k < parts.Count; k++)
                channels[parts[k]] = Nth(k);
            return (channels, sounds);
        }

        // More than fifteen different programs: the nearest two become one, the earlier's.
        var distinct = parts.Select(i => sounds[i]).Distinct().ToList();
        var playsAs = new Dictionary<int, int>();
        while (distinct.Count > Pitched)
        {
            (int Keep, int Give) best = (-1, -1);
            (int Family, int Distance, int Latest) bestKey = (int.MaxValue, int.MaxValue, int.MinValue);
            for (int a = 0; a < distinct.Count; a++)
                for (int b = a + 1; b < distinct.Count; b++)
                {
                    var key = (distinct[a] / 8 == distinct[b] / 8 ? 0 : 1, Math.Abs(distinct[a] - distinct[b]), -b);
                    if (key.CompareTo(bestKey) < 0)
                        (best, bestKey) = ((a, b), key);
                }
            playsAs[distinct[best.Give]] = distinct[best.Keep];
            distinct.RemoveAt(best.Give);
        }
        if (playsAs.Count > 0)
        {
            var shared = new List<string>();
            foreach (int i in parts)
            {
                int sound = sounds[i];
                while (playsAs.TryGetValue(sound, out int kept))
                    sound = kept;
                if (sound == sounds[i])
                    continue;
                shared.Add($"'{names[i]}' (\"{GeneralMidi.InstrumentNames[sounds[i]]}\") as \"{GeneralMidi.InstrumentNames[sound]}\"");
                sounds[i] = sound;
            }
            _channelWarnings.Add(
                "the score plays more than fifteen different instruments, and sixteen MIDI channels hold "
                + "fifteen pitched sounds: " + string.Join(", ", shared.Select(s => "part " + s))
                + " — each plays with the nearest sound another part has");
        }

        int spare = Pitched - distinct.Count, next = 0;
        var channelOfProgram = new Dictionary<int, int>();
        foreach (int i in parts)
        {
            if (!channelOfProgram.TryGetValue(sounds[i], out int own))
                channelOfProgram[sounds[i]] = channels[i] = Nth(next++);
            else if (spare > 0)
            {
                channels[i] = Nth(next++);
                spare--;
            }
            else
                channels[i] = own;
        }
        return (channels, sounds);
    }

    // The palm mute and the let ring running in each voice of each part, as the walk plays them.
    private readonly Dictionary<(string? Part, int Voice), (bool Palm, List<int>? Ringing)> _guitarLines = new();
    private bool _anyGuitarLine;
    private bool _onGuitarLineCarrier;

    /// <summary>Whether <paramref name="node"/> is a mark of a palm mute or a let ring: which
    /// line, and whether it opens it (<c>@palmMute</c>) or ends it (<c>@!palmMute</c>); null for
    /// every other node.</summary>
    private static (bool Palm, bool Opens)? GuitarLineMark(SyntaxNode node) => node switch
    {
        ArticulationSyntax { Type: ArticulationType.None } a when a.NameToken.Text is "palmMute" or "letRing"
            => (a.NameToken.Text == "palmMute", true),
        MusicMarkSyntax { IsSpanEnd: true, Name: "palmMute" or "letRing" } m => (m.Name == "palmMute", false),
        _ => null,
    };

    /// <summary>
    /// Plays <paramref name="node"/> under the guitar lines of its voice (owner-approved
    /// 2026-11-13, grammar evaluation 3): under a palm mute, <c>@palmMute … @!palmMute</c>, each
    /// note sounds half its length — the damped string dies at once; under a let ring,
    /// <c>@letRing … @!letRing</c>, each note sounds on to the end of the line's last note, or to
    /// where its own pitch is struck again. Both ends are included, as the page draws them.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: LilyPond plays neither (they are text spanners there). The half is the
    /// staccato's factor (ApplyArticulationType), the nearest mechanism this exporter has: a
    /// palm mute's darker tone is not something a MIDI note says. The barre changes no sound.
    /// A line carries from section to section as it is played, as the page pairs it.
    /// </remarks>
    private void PlayUnderGuitarLines(SyntaxNode node, MidiTrack track, MidiTrack conductorTrack)
    {
        int voice = 0;
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p is MusicBlockSyntax { Parent: ParallelExpressionSyntax parallel } branch)
            {
                voice = parallel.ChildNodes().OfType<MusicBlockSyntax>().TakeWhile(b => !ReferenceEquals(b, branch)).Count();
                break;
            }
        var key = (_currentPart, voice);
        var state = _guitarLines.GetValueOrDefault(key);
        var marks = node.DescendantNodes().Select(GuitarLineMark).OfType<(bool Palm, bool Opens)>().ToList();
        foreach (var mark in marks.Where(m => m.Opens))
            state = mark.Palm ? (true, state.Ringing) : (state.Palm, state.Ringing ?? []);

        int before = track.Notes.Count;
        _onGuitarLineCarrier = true;
        try { ProcessNode(node, track, conductorTrack); }
        finally { _onGuitarLineCarrier = false; }

        for (int i = before; i < track.Notes.Count; i++)
        {
            if (state.Palm && track.Notes[i].DurationTicks > 1)
                track.Notes[i] = track.Notes[i] with { DurationTicks = Math.Max(1, track.Notes[i].DurationTicks / 2) };
            state.Ringing?.Add(i);
        }
        foreach (var mark in marks.Where(m => !m.Opens))
        {
            if (mark.Palm)
                state = (false, state.Ringing);
            else if (state.Ringing is { } ringing)
            {
                foreach (int i in ringing)
                {
                    if (i >= track.Notes.Count || track.Notes[i].DurationTicks <= 0)
                        continue;
                    var note = track.Notes[i];
                    int end = _currentTick;
                    foreach (int j in ringing)
                        if (j < track.Notes.Count && track.Notes[j].Pitch == note.Pitch && track.Notes[j].Channel == note.Channel
                            && track.Notes[j].StartTick > note.StartTick)
                            end = Math.Min(end, track.Notes[j].StartTick);
                    if (end > note.StartTick + note.DurationTicks)
                        track.Notes[i] = note with { DurationTicks = end - note.StartTick };
                }
                state = (state.Palm, null);
            }
        }
        _guitarLines[key] = state;
    }

    private void ProcessNode(SyntaxNode node, MidiTrack track, MidiTrack conductorTrack)
    {
        if (node is RestSyntax rest)
        {
            // A rest under a fermata holds the time too (CollectExpressiveTempo).
            int restStart = _currentTick;
            ProcessNodeCore(node, track, conductorTrack);
            CollectExpressiveTempo(rest.Articulations, restStart);
            return;
        }
        if (node is not (NoteSyntax or ChordSyntax or BareDurationSyntax or ChordRepetitionSyntax or ArpeggioSyntax or DrumNoteSyntax))
        {
            ProcessNodeCore(node, track, conductorTrack);
            return;
        }
        // An onset: what its notes sound past the time it takes (a fermata's 150 %) is noted on
        // them (MidiNote.Overhang), so a repeat played again does not take that ring for a note
        // written at its start (PlayedTimeline).
        int first = track.Notes.Count;
        int onsetStart = _currentTick;
        _onsetFermata = false;
        ProcessNodeCore(node, track, conductorTrack);
        if (_onsetFermata && _currentTick > onsetStart && !_fermataTimes.Contains((onsetStart, _currentTick)))
            _fermataTimes.Add((onsetStart, _currentTick));
        _onsetFermata = false;
        // The time it moves: an `@rit` begun or ended on it, a fermata over it (docs/expressive-tempo-design.md).
        switch (node)
        {
            case NoteSyntax n: CollectExpressiveTempo(n.Articulations, onsetStart); break;
            case ChordSyntax c: CollectExpressiveTempo(c.Articulations, onsetStart); break;
            case BareDurationSyntax b: CollectExpressiveTempo(b.Articulations, onsetStart); break;
            case ChordRepetitionSyntax q: CollectExpressiveTempo(q.Articulations, onsetStart); break;
            case DrumNoteSyntax d: CollectExpressiveTempo(d.Articulations, onsetStart); break;
            case ArpeggioSyntax a: CollectExpressiveTempo(a.Articulations, onsetStart); break;
        }
        // …and the instrument the part has changed to, if any (MidiNote.Instrument).
        string? switched = _currentPart is { } part ? SwitchedInstrument(part) : null;
        for (int i = first; i < track.Notes.Count; i++)
        {
            var n = track.Notes[i];
            int past = n.StartTick + n.DurationTicks - _currentTick;
            if (past > 0 && n.DurationTicks > 0 && !n.IsGrace && !n.IsAfterGrace && n.StartTick < _currentTick)
                n = n with { Overhang = past };
            if (switched != null && n.Channel != 9)
                n = n with { Instrument = switched };
            track.Notes[i] = n;
        }
    }

    private void ProcessNodeCore(SyntaxNode node, MidiTrack track, MidiTrack conductorTrack)
    {
        if (_anyGuitarLine && !_onGuitarLineCarrier
            && node is NoteSyntax or ChordSyntax or BareDurationSyntax or ChordRepetitionSyntax or ArpeggioSyntax
            && (_guitarLines.Count > 0 || node.DescendantNodes().Any(n => GuitarLineMark(n) != null)))
        {
            PlayUnderGuitarLines(node, track, conductorTrack);
            return;
        }

        // The pedal goes down or up at the onset of what carries its mark, a rest as well as a note.
        if (_anyPedal && node is NoteSyntax or ChordSyntax or RestSyntax or BareDurationSyntax or SlashNoteSyntax or ChordRepetitionSyntax or ArpeggioSyntax or DrumNoteSyntax)
            foreach (var child in node.DescendantNodes())
                if (PedalMark(child) is { } pressed)
                    _pedalLog.Add((_currentPart, _currentTick, pressed.Down, pressed.Controller));

        switch (node)
        {
            case CompilationUnitSyntax cu:
                ProcessSequence(cu.Members.ToList(), track, conductorTrack);
                break;

            case PartDeclarationSyntax part:
                (_partOctaveAnchor, _partAbsoluteBase) = PartOctaveAnchors(part.Name.Text);
                _currentTimbre = PartTimbre(part.Name.Text);
                _currentPart = part.Name.Text;
                ProcessChildren(part, track, conductorTrack);
                (_partOctaveAnchor, _partAbsoluteBase) = (LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave, LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave);
                _currentTimbre = 0;
                _currentPart = null;
                break;

            case SectionDeclarationSyntax sectionDecl:
                // With a structure the play order is ITS job; declarations
                // are silent (they used to play in file order regardless).
                // With no form the sections play in declaration order, each ONCE and with
                // every part's copy together — `form { A B … }` over the names as they are
                // first declared (the page's reading, and Semantics.RepeatStream.DeclaredOrder).
                // ⚠️ Until 2026-11-15 each DECLARATION played where the walk met it, so a by-part
                // book's second part began after the first had ended:
                // `part mel { section A { … } } part bas { section A { … } }` with no form
                // sounded the bass's first note eight beats late (Lab sessions/p1243/probe/h-plain).
                if (!_formDriven && _declaredPlayed.Add(sectionDecl.SectionName))
                    PlaySectionByName(sectionDecl.SectionName, track, conductorTrack);
                break;

            case FormDeclarationSyntax formDecl:
                // A file may declare several named forms; MIDI plays the PRIMARY
                // one (`main`, else the first declared) so the .mid matches the
                // canonical arrangement.
                if (!_formPlayed && IsPrimaryForm(formDecl))
                {
                    _formPlayed = true;
                    PlayForm(formDecl, track, conductorTrack);
                }
                break;

            case ChordPartBlockSyntax { HasSections: false, Parent: CompilationUnitSyntax }:
                // A chord track written flat at the top level is played section by section
                // (PlaySectionChordRows). It is not in the music's time: walked as children, its bar
                // lines put the form a row's length late.
                break;

            case PartBlockSyntax partBlock:
                // A section's `partName { ... }` block: arm the part's transpose
                // (sounding-pitch shift) for the notes inside, then disarm it.
                // An instrument change holds to the end of the section it is written in, as a
                // `key` or a `clef` in the music does: each play starts on the part's own.
                _switchedInstrument.Remove(partBlock.Name);
                _currentTransposeSemitones = PartPlaybackShift(partBlock.Name);
                _currentTimbre = PartTimbre(partBlock.Name);
                ProcessChildren(partBlock, track, conductorTrack);
                _switchedInstrument.Remove(partBlock.Name);
                _currentTransposeSemitones = 0;
                break;

            case OctaveDirectiveSyntax octaveDir:
                // Octave-mode switch (top-level default or mid-stream). MIDI walks
                // in source order, so a file-level directive precedes the notes.
                _octaveAbsolute = octaveDir.IsAbsolute;
                break;

            case ClefDeclarationSyntax:
                // A clef is drawing only: it moves no octave frame (LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave).
                break;

            case CueExpressionSyntax cue:
                // A cue clef is drawing only: the body plays in the running relative frame
                // (LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave).
                // A cue is SILENT (grammar evaluation 4, 2026-11-13): it shows the player what
                // another instrument plays, and that instrument plays it. Its body is walked as
                // before — it takes its time, moves the relative frame and fills its bars — and
                // the notes it wrote leave with the notes a bar line cut (DroppedNote), so they
                // are in no track, no playback note, no sung voice. Its dynamics and pedals are
                // the other player's too: the level and the pedal stand as they did before it.
                // Until then the reading part played every cue with its own sound, and a pitched
                // cue in a drum part made the kit's track a piano's (Lab eval4 bigband r-04, r-03b).
                // LILYSHARP-OWN: LilyPond's \cueDuring quotes a voice into a CueVoice, which its
                // MIDI plays again; a Lily# cue is typed in the reading part and is print only.
                {
                    int firstCued = track.Notes.Count, levels = _levelLog.Count, pedals = _pedalLog.Count, level = _velocity;
                    int strikes = _strikeLog.Count;
                    ProcessNode(cue.Body, track, conductorTrack);
                    for (int i = firstCued; i < track.Notes.Count; i++)
                        track.Notes[i] = track.Notes[i] with { DurationTicks = DroppedNote };
                    _velocity = level;
                    _levelLog.RemoveRange(levels, _levelLog.Count - levels);
                    _strikeLog.RemoveRange(strikes, _strikeLog.Count - strikes);
                    _pedalLog.RemoveRange(pedals, _pedalLog.Count - pedals);
                    // A tie out of the cue's last note has nothing sounding to extend.
                    if (track.Notes.Count > firstCued)
                        _tiePending = false;
                }
                break;

            // `pass 2 { … }` (docs/eval4-features-design.md §3): its notes are played as any
            // others — they take their time, move the relative frame, fill their bars — and are
            // stamped with the passes they sound on; KeepPassNotes drops them from the others once
            // the music is played. Its dynamics and pedals are the player's: they stand.
            // ⚠️ A tie is cut at either brace: it would merge a note of some passes with one of
            // every pass into one note, which then sounds on the region's passes only (MEASURED:
            // '|: c'2 pass 2 { e'2~ } | e'1 :|' lost the e'1 on the first pass). Where both sides
            // sound, the note after the brace is struck again.
            case InstrumentSwitchSyntax change:
                SwitchInstrument(change);
                break;

            case PassStartSyntax passStart:
                _tiePending = false;
                _passRegions.Push((track, track.Notes.Count, passStart.Passes, passStart.SourceStart));
                break;
            case PassEndSyntax:
                _tiePending = false;
                if (_passRegions.TryPop(out var region))
                    for (int i = region.First; i < region.Track.Notes.Count; i++)
                        if (region.Track.Notes[i].OnlyPasses.IsEmpty)
                        {
                            region.Track.Notes[i] = region.Track.Notes[i] with { OnlyPasses = region.Passes, PassRegionAt = region.At };
                        }
                break;

            case MusicBlockSyntax block:
                ProcessSequence(block.Parent is PartBlockSyntax { Parent: SectionDeclarationSyntax planned } cell
                    ? WithPlannedMeters(planned.SectionName, cell, block.Items.ToList())
                    : block.Items.ToList(), track, conductorTrack);
                break;

            case NoteSyntax note:
                ProcessNote(note, track);
                break;

            case DrumNoteSyntax drumNote:
                ProcessDrumNote(drumNote, track);
                break;

            case TieSyntax:
                // Tie between two sibling notes — the next same-pitch note extends
                // the previous one rather than re-articulating. `8~ | 4` in a strokes part is
                // this same sibling, so the stroke it follows goes on into the next (RecordStroke).
                SetTiePending(true);
                MarkTiedOut();
                if (_recordStrokesFor != null && _currentPart == _recordStrokesFor)
                    _strokeTieOpen = true;
                break;

            case RestSyntax rest:
                if (rest.MeasureCount > 1)
                    _barFlows = true;
                ProcessRest(rest, conductorTrack, track);
                break;

            case ChordSyntax chord:
                ProcessChord(chord, track);
                break;

            case ChordRepetitionSyntax rep:
                ProcessChordRepetition(rep, track);
                break;

            case SlashNoteSyntax slash:
                ProcessSlashNote(slash);
                break;

            case BareDurationSyntax bare:
                ProcessBareDuration(bare, track);
                break;

            case ArpeggioSyntax arpeggio:
                ProcessArpeggio(arpeggio, track, conductorTrack);
                break;

            case TimeSignatureSyntax timeSig:
                // A meter changing inside a bar — a bar line left out before it (LYS2017) — leaves
                // it no one length: it flows (_barFlows), every note kept. So does one inside a
                // phrase body, which the bar check cannot price (MeasureModel's twin).
                if (_currentTick > _barStart || _activePhrases.Count > 0)
                    _barFlows = true;
                ProcessTimeSignature(timeSig, conductorTrack);
                break;

            case PartialDeclarationSyntax partial:
                // Anacrusis: the bar in progress is a pickup of this length until it closes
                // (Semantics.BarContext.SetPartial has the rule and LilyPond's reference).
                _bars.SetPartial(partial.ToFraction());
                break;

            case KeySignatureSyntax keySig:
                // MIDI pitches are absolute, so a key change emits nothing — but it
                // advances the phrase auto-transpose baseline (where a later phrase
                // reference lands) and the scale-degree key that <d 3 5> stacks on.
                _ambientTonic = KeyTonic.Of(keySig);
                _keySharps = keySig.IsCustom ? 0 : KeySpelling.SharpsFor(
                    keySig.Pitch.ToFullString().Trim().ToLowerInvariant(),
                    keySig.Mode.Text.ToLowerInvariant()) ?? 0;
                NoteKey();
                NotePartKey(_currentPart);
                break;

            case TempoDeclarationSyntax tempo:
                ProcessTempo(tempo, conductorTrack);
                break;

            case MetadataDeclarationSyntax:
                // title/composer only; nothing that affects MIDI
                break;

            case RepeatExpressionSyntax repeat:
                ProcessRepeat(repeat, track, conductorTrack);
                break;

            case PercentRepeatSyntax percent:
                ProcessPercentRepeat(percent, track, conductorTrack);
                break;

            case BeatRepeatSyntax beat:
                ProcessBeatRepeat(beat, track, conductorTrack);
                break;

            case PercentMarkSyntax stray:
                // A mark that repeats nothing (LYS1048): the bars it stands for, silent, as
                // the page draws them empty.
                ForgetOnset();
                if (stray.Bars > 1)
                    _barFlows = true;
                _currentTick += MeasureTicks() * Math.Max(1, stray.Bars);
                break;

            case TupletExpressionSyntax tuplet:
                _tupletStack.Push((tuplet.TupletRatio, tuplet.BaseDivision));
                ProcessNode(tuplet.Body, track, conductorTrack);
                _tupletStack.Pop();
                break;
            // `c2 afterGrace { d16 e }`: the run sounds at the END of the main note, which gives
            // up the run's time — the mirror of a leading grace taking it from the note after.
            case GraceExpressionSyntax { IsAfterGrace: true } afterGrace:
                if (Semantics.GraceBodySupport.AfterGraceHasMain(afterGrace))
                    ProcessAfterGrace(afterGrace, track);
                break;
            case GraceExpressionSyntax grace:
                ProcessGrace(grace, track);
                break;
            // Articulations and dynamics are handled within ProcessNote, skip here
            case ArticulationSyntax:
            case DynamicSyntax:
                break;

            case LyricsBlockSyntax:
                // Sung once every note exists (SingLyrics reads them off the page).
                break;

            case ParallelExpressionSyntax parallel:
                // Simultaneous voices (<< v1 \\ v2 >>): every voice sounds, each
                // starting at the block's tick — not just voices[0]. Notes carry
                // absolute start ticks, so we rewind to the block start before each
                // voice, then advance past the LONGEST one. Each voice also restarts
                // the relative-octave / default-duration state from the pre-block
                // value, so voice 2 is not skewed by voice 1's ending pitch.
                var voices = parallel.Voices;
                int blockStartTick = _currentTick;
                int startNoteName = _currentNoteName;
                int startOctave = _currentOctave;
                Fraction startDuration = _defaultDuration;
                int voicesEndTick = blockStartTick;
                // Every voice is in the bar the span opened in (AlignBarLine); a later voice's
                // cut reaches only its own notes — the first voice's later bars are already
                // written after the bar's first note. The music after the span goes on in the
                // first voice's bars.
                var gridAtStart = (_barStart, _barNotes, _barKnown, _firstBarTicks, _barFlows);
                (int, int, bool, int?, bool)? gridAfterFirst = null;
                int lane = 0;
                int leadClosedAt = -1; // the bar line the first voice ended on (_spanClosedAt)
                // The level the span opens at, and what each voice then logged and struck
                // (ShareSpanDynamics).
                int levelAtStart = _velocity;
                var lanes = new List<(int LogFrom, int LogTo, int NotesFrom, int NotesTo)>();
                foreach (var voice in voices)
                {
                    int notesBefore = track.Notes.Count;
                    int logBefore = _levelLog.Count;
                    if (lane > 0)
                    {
                        // A later voice opens where the span did, not where the voice before it ended.
                        _velocity = levelAtStart;
                        _accentPending = null;
                        _struckByPending = 0;
                    }
                    _currentTick = blockStartTick;
                    _currentNoteName = startNoteName;
                    _currentOctave = startOctave;
                    _defaultDuration = startDuration;
                    (_barStart, _barNotes, _barKnown, _firstBarTicks, _barFlows) = gridAtStart;
                    if (gridAfterFirst != null)
                        _barNotes = Math.Max(_barNotes, track.Notes.Count);
                    _pendingGraceSteal = 0; // a lane opens with no grace debt (PlaySection says why)
                    _clockCarry = default;
                    _sequenceClosedAt = -1;
                    ProcessNode(voice, track, conductorTrack);
                    if (lane == 0)
                        leadClosedAt = _sequenceClosedAt;
                    // Every note this voice added is the lane's (MidiNote.Voice), whatever path
                    // made it — a note, a chord, a grace, a repeated `q`; a nested span's own first
                    // voice takes the lane, its later voices keep their own number.
                    if (lane > 0)
                        for (int k = notesBefore; k < track.Notes.Count; k++)
                            if (track.Notes[k].Voice == 0)
                                track.Notes[k] = track.Notes[k] with { Voice = lane };
                    lane++;
                    lanes.Add((logBefore, _levelLog.Count, notesBefore, track.Notes.Count));
                    voicesEndTick = Math.Max(voicesEndTick, _currentTick);
                    gridAfterFirst ??= (_barStart, _barNotes, _barKnown, _firstBarTicks, _barFlows);
                }
                ShareSpanDynamics(track, lanes, blockStartTick, levelAtStart);
                (_barStart, _barNotes, _barKnown, _firstBarTicks, _barFlows) = gridAfterFirst is { } g
                    && g.Item1 != gridAtStart._barStart ? g : gridAtStart;
                _pendingGraceSteal = 0;
                _clockCarry = default;
                _currentTick = voicesEndTick;
                _spanClosedAt = !parallel.IsDrums && leadClosedAt == voicesEndTick ? voicesEndTick : -1;
                // …and the music AFTER the span reads from the frame the span opened in
                // too: no branch moves it, so which branch was written last cannot matter
                // (MeasureCollector's _parallelSpans carries the same rule for the page).
                // The note-value default is part of that frame (session 398): the LAST
                // branch's last value used to leak out here while the page took voice 0's.
                _currentNoteName = startNoteName;
                _currentOctave = startOctave;
                _defaultDuration = startDuration;
                break;

            case PhraseDeclarationSyntax:
            case VariableDeclarationSyntax:
                // Declarations are SILENT — bodies play where referenced.
                // Playing them here put every phrase once at tick 0 in a C4
                // frame, and the references then played nothing.
                break;

            case VariableReferenceSyntax varRef:
            {
                // A phrase reference expands in place, in a fresh default frame anchored at
                // the part's octave (the collector's RelativeResetMarker).
                string phName = varRef.Name.Text;
                if (_phraseBodies != null
                    && _phraseBodies.TryGetValue(phName, out var phraseBody)
                    && _activePhrases.Add(phName))
                {
                    _currentNoteName = RelativeOctave.FrameStartStep;
                    // Trailing marks on the reference (Chorus' / Chorus,) raise or
                    // lower the movable phrase, matching the SVG collector's frame shift.
                    _currentOctave = _partOctaveAnchor + varRef.OctaveOffset;
                    _defaultDuration = Fraction.Quarter;
                    // Auto-transpose the movable phrase from the home key to the
                    // ambient key here (sounds an octave/interval up or down), on
                    // top of any part transpose; restored after the body.
                    int savedTranspose = _currentTransposeSemitones;
                    _currentTransposeSemitones += PhraseTransposeSemitones();
                    // The same marks in ABSOLUTE mode: there is no running frame to
                    // move, so the shift lands on the absolute anchor instead — the
                    // collector's OctaveBase, this walker's _partAbsoluteBase.
                    int savedAbsBase = _partAbsoluteBase;
                    _partAbsoluteBase += varRef.OctaveOffset;
                    // The phrase's outgoing ANCHOR — its first note's bare
                    // letter resolved in the fresh frame above, the ambient
                    // tonic for a degree-opened body — captured before the
                    // body runs (a mid-body key change must not move it).
                    int? anchorStep = LilySharp.Core.Music.PhraseAnchor.Anchor(phraseBody,
                        n => _phraseBodies!.TryGetValue(n, out var b) ? b : null, out var anchorShape);
                    if (anchorStep == LilySharp.Core.Music.PhraseAnchor.Tonic)
                        anchorStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
                    // A body opening with a diagram(…) item: its lowest note, absolute.
                    var shapeAnchor = anchorStep == LilySharp.Core.Music.PhraseAnchor.Shape
                        ? ShapeAnchorOf(anchorShape) : null;
                    if (anchorStep == LilySharp.Core.Music.PhraseAnchor.Shape)
                        anchorStep = null;
                    // A phrase body's music is held to the written bar it plays in like any
                    // other (AlignBarLine), on the page as here.
                    ProcessNode(phraseBody, track, conductorTrack);
                    _currentTransposeSemitones = savedTranspose;
                    _partAbsoluteBase = savedAbsBase;
                    // Frame hand-off at the phrase's ANCHOR (matches the
                    // collector's ExitPhraseTranspose): the reference is ONE
                    // item, the chord rule — its interior never leaks, and its
                    // own marks shift what propagates, so a note after Melody'
                    // is relative to the shifted anchor. A pitchless body hands
                    // nothing off.
                    if (shapeAnchor is { } sa)
                    {
                        _currentNoteName = sa.Step;
                        _currentOctave = sa.Octave;
                    }
                    else if (anchorStep is { } astep)
                    {
                        int oct = RelativeOctave.Resolve(
                            RelativeOctave.FrameStartStep, _partOctaveAnchor + varRef.OctaveOffset, astep, 0);
                        _currentNoteName = astep;
                        _currentOctave = oct;
                    }
                    _activePhrases.Remove(phName);
                }
                break;
            }

            default:
                // Process any other nodes by visiting their children
                ProcessChildren(node, track, conductorTrack);
                break;
        }
    }

    /// <summary>True when <paramref name="form"/> is the one to play: <see cref="Form"/>
    /// when the caller named one, else the primary (<see cref="ScoreForms.Primary"/>).</summary>
    private bool IsPrimaryForm(FormDeclarationSyntax form)
        => ReferenceEquals(form, Form ?? ScoreForms.Primary(_root!));

    /// <summary>
    /// Plays <paramref name="body"/> as the music of <paramref name="partName"/>: its
    /// octave anchors, its clef, its timbre and its written→sounding shift, restored after.
    /// </summary>
    /// <remarks>
    /// The two callers are the two ways a section can belong to a part without a
    /// <c>partName { }</c> block around its music: BY-PART (the section is written
    /// inside <c>part X { … }</c>) and BARE (no block anywhere, the <c>score</c> says
    /// whose it is — see <see cref="_bareSectionOwner"/>). One house, because they arm the
    /// same six things and the by-part one had already grown a comment explaining that
    /// it must arm the sounding shift "too".
    /// <para>
    /// ⚠️ The part's pitch/duration lane is restored on entry and saved on exit, so
    /// concurrently played parts (one <c>PlaySection</c> call each, same structure
    /// reference) keep independent relative-octave chains WITHIN a section instead of
    /// inheriting the previous part's last note.
    /// </para>
    /// </remarks>
    /// <param name="octaveOffset">The shift the section REFERENCE that opened this play
    /// wrote (<c>~B'</c> = +1). It moves BOTH anchors — the relative one a bare letter
    /// resolves nearest to, and the absolute base — because the two octave MODES read
    /// different ones, and a shift that worked in only one would be a silent drop in the
    /// other (the collector's OctaveContext.ResetForSection moves the same pair).</param>
    private void PlayInPart(string partName, Action body, int octaveOffset = 0)
    {
        var (anchor, absBase) = PartOctaveAnchors(partName);
        anchor += octaveOffset;
        absBase += octaveOffset;
        var pitch = _partPitchLanes.TryGetValue(partName, out var saved)
            ? saved
            : (NoteName: RelativeOctave.FrameStartStep, Octave: anchor, Dur: Fraction.Quarter);
        _currentNoteName = pitch.NoteName;
        _currentOctave = pitch.Octave;
        _defaultDuration = pitch.Dur;
        SetLevel(LaneVelocity(partName), written: false, partName);
        ArmKeyLane(partName);
        _partOctaveAnchor = anchor;
        _partAbsoluteBase = absBase;
        _currentTimbre = PartTimbre(partName);
        var outerPart = _currentPart;
        _currentPart = partName;
        // Music without a PartBlockSyntax around it never passes the arming in ProcessNode,
        // so the part's shift is armed here — otherwise a bass or guitar sounded at
        // written pitch. ⚠️ The SAME shift as the part-block arm, transpose included: until
        // 2026-09-03 this line armed the sounding shift alone, so a by-part book's
        // `transpose` (and, with it, a concert-pitch file's instrument shift) reached the
        // page and not the .mid — measured on `part x { transpose d section A { c1 | } }`,
        // which played C4 where the by-section spelling of the same book played D4.
        // An instrument change holds to the end of the section it is written in.
        _switchedInstrument.Remove(partName);
        _currentTransposeSemitones = PartPlaybackShift(partName);
        _currentTimbre = PartTimbre(partName);
        body();
        _switchedInstrument.Remove(partName);
        _partPitchLanes[partName] = (_currentNoteName, _currentOctave, _defaultDuration);
        // (No key lane is kept here: a section written inside its part is one block a play —
        // poisoned 2026-11-15, keeping it changed nothing. The by-section loop keeps it.)
        _partVelocity[partName] = _velocity;
        (_partOctaveAnchor, _partAbsoluteBase) = (LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave, LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave);
        _currentTimbre = 0;
        _currentTransposeSemitones = 0;
        _currentPart = outerPart;
    }

    /// <summary>True when the section declares at least one <c>partName { }</c> block —
    /// i.e. its music says for itself whose it is.</summary>
    private static bool SectionHasPartBlock(SectionDeclarationSyntax section)
    {
        for (int i = 0; i < section.SlotCount; i++)
            if (section.GetChild(i) is PartBlockSyntax)
                return true;
        return false;
    }

    /// <summary>
    /// Plays one section: its part blocks run SIMULTANEOUSLY (each from the
    /// section's start tick; the section ends with the longest part), and each
    /// part reopens the octave frame and the note value the section starts at.
    /// </summary>
    private void PlaySection(SectionDeclarationSyntax section, MidiTrack track, MidiTrack conductorTrack,
        int octaveOffset = 0, int? firstBarTicks = null)
    {
        _sectionStarts?.TryAdd(_currentTick, section.SectionName);
        PlaySectionCore(section, track, conductorTrack, octaveOffset, firstBarTicks);
    }

    private void PlaySectionCore(SectionDeclarationSyntax section, MidiTrack track, MidiTrack conductorTrack,
        int octaveOffset, int? firstBarTicks)
    {
        // A section is self-contained: its phrase auto-transpose baseline and the
        // scale-degree key both revert to the score's home key (a mid-section
        // modulation cannot leak out).
        _ambientTonic = _homeTonic;
        _keySharps = _homeKeySharps;
        // ... and so do the two running defaults a bare letter reads. The lanes below
        // hold a part's chain BETWEEN its blocks inside this section, not across the
        // boundary into it — that is the whole of what "self-contained" means for pitch,
        // and it is the rule `test/section-octave-reset` names.
        _partPitchLanes.Clear();
        _partKeyLanes.Clear();
        _sectionHeadKey = null;

        // ⚠️ NOT THE TEMPO. A tempo is the piece's flow and not a section's: it holds to the
        // next one stated, across sections (owner's decision 2026-08-31, HANDOFF §3). So
        // `form { A B A }` with `tempo 100` in B's header plays the returning A at 100 — a
        // return is written, `tempo` in A's header. From 2026-11-12 to 2026-11-15 a section
        // with no tempo went back to the file's here; that was never the owner's decision.

        // A section's own header key — stated beside the part blocks (by-section) or
        // in a standalone by-part header — is not walked with the part cell's music,
        // so apply it up front (overriding the home reset) for every part of the section.
        if (_sectionHeaders.Keys.TryGetValue(section.SectionName, out var headerKey))
        {
            _ambientTonic = KeyTonic.Of(headerKey);
            _keySharps = SharpsOf(headerKey);
            _sectionHeadKey = (_ambientTonic, _keySharps);
        }
        // The key the PIECE is in here (one lane: the .mid's key signature, a sung third's
        // scale): the section's, else the file's — not the part's about to play.
        NoteKey(_sectionHeadKey?.Sharps ?? _pieceKeySharps);

        // ⚠️ THE METER AND THE PICKUP ARE THE SAME QUESTION, asked of the same registry
        // (Semantics.BarContext.OpenSection has the rule): the section's own `time` if it
        // states one, the SCORE meter if it does not — the revert is what this walk was
        // missing: a mid-section change stayed in the conductor track for every later section,
        // so the bar grid a DAW draws parted from the page after the first meter change — and
        // the header's `partial` as every part's first bar's pickup (the page shortens every
        // part's first bar with it, MeasureCollector.Form.cs). The event is written only when
        // the pair actually moves, so a boundary that changes nothing adds none
        // (ProcessTimeSignature is the other writer). Every part walks the section, so the
        // conductor track takes the event ONCE per tick (MidiTrack.SetTimeSignature).
        if (_bars.OpenSection(_sectionHeaders.Times.GetValueOrDefault(section.SectionName),
                _sectionHeaders.Partials.GetValueOrDefault(section.SectionName)))
            conductorTrack.SetTimeSignature(_currentTick, _bars.Meter.Beats, _bars.Meter.BeatType);

        // A by-part CHORD TRACK's section (`chords harmony { section A { … } }`): its
        // entries sound when the score places the row (PlayChordRow), and take their bars'
        // time; a row the score does not place sounds nothing and takes none, as before.
        if (section.Parent is ChordPartBlockSyntax chordTrack)
        {
            if (chordTrack.PartName is { } row && _soundingChordRows.Contains(row))
            {
                // (a bar the music's `|` closes short is that short under the row too: SectionMusicBars)
                var meterOfBar = SectionMeterOfBar(section.SectionName);
                _currentTick = PlayChordRow(Svg.Collector.ChordNameCollector.SectionItems(section),
                    row, _currentTick, track, _strokesByRow.GetValueOrDefault(row), meterOfBar,
                    SectionMusicBars(section.SectionName, meterOfBar));
            }
            return;
        }

        // The section's own chord-track cells (`section A { … chords harmony { C | F | } }`)
        // sound from its start, before any lane is played — whichever of the paths below
        // plays the music (a bare section's owner walks the children and never meets them
        // as cells) — and a row longer than every part (a chords-only section) still takes
        // its bars.
        int rowNotes = track.Notes.Count;
        int rowsEnd = PlaySectionChordRows(section, track);
        int rowsLastBar = _chordRowLastBar;

        // By-part grouping: the section lives INSIDE its part — arm that
        // part's anchor and play the children sequentially.
        for (var p = section.Parent; p != null; p = p.Parent)
        {
            if (p is PartDeclarationSyntax owner)
            {
                OpenBarGrid(track, firstBarTicks);
                PlayInPart(owner.Name.Text, () =>
                    {
                        ProcessSequence(WithPlannedMeters(section.SectionName, section, ChildrenOf(section)),
                            track, conductorTrack);
                        CloseLaneOf(track, section);
                    },
                    octaveOffset);
                return;
            }
        }

        // A section that declares no part block at all is music the SCORE attributes, not
        // the music (see _bareSectionOwner). Played inside that part exactly as a
        // by-part section is played inside the part that contains it.
        if (_bareSectionOwner is { } bareOwner && !SectionHasPartBlock(section))
        {
            OpenBarGrid(track, firstBarTicks);
            PlayInPart(bareOwner, () =>
                {
                    ProcessChildren(section, track, conductorTrack);
                    CloseLaneOf(track, section);
                },
                octaveOffset);
            _currentTick = RowsAndLanesEnd(_currentTick, rowsEnd, rowsLastBar, track, rowNotes);
            return;
        }

        int sectionStart = _currentTick;
        int sectionEnd = sectionStart, sectionWritten = sectionStart;
        var tickLanes = new Dictionary<string, int>();
        // The section's pickup belongs to EVERY part's first bar, as on the page (each part's
        // MeasureBuilder is armed at the boundary). One lane spends it at its first bar line,
        // so it is re-armed per lane: a second part used to open with a FULL bar — partial.lys
        // (`partial 2`, a melody and an empty `X { | | | }`) ran its section a bar and a half
        // past the page's 4,800 ticks.
        var sectionPickup = _bars.Partial;
        var sectionMeter = _bars.Save();
        // Each part block's first bar, when the parts disagree about it (AlignBarLine).
        var partBlocks = new List<(string, SyntaxNode)>();
        for (int i = 0; i < section.SlotCount; i++)
            if (section.GetChild(i) is PartBlockSyntax block && !partBlocks.Any(b => b.Item1 == block.Name))
                partBlocks.Add((block.Name, block));
        var firstBars = FirstBarTargets(partBlocks);
        for (int i = 0; i < section.SlotCount; i++)
        {
            var child = section.GetChild(i);
            if (child == null || child is SyntaxTokenNode)
                continue;
            if (child is PartBlockSyntax sectionPart)
            {
                string pname = sectionPart.Name;
                var (anchor, absBase) = PartOctaveAnchors(pname);
                // The reference's marks move both anchors here too — the by-section
                // twin of PlayInPart's line, and the reason it is written twice is that
                // this loop arms one lane PER PART BLOCK rather than one for the section.
                anchor += octaveOffset;
                absBase += octaveOffset;
                var pitch = _partPitchLanes.TryGetValue(pname, out var saved)
                    ? saved
                    : (NoteName: RelativeOctave.FrameStartStep, Octave: anchor, Dur: Fraction.Quarter);
                _currentTick = tickLanes.TryGetValue(pname, out int lt) ? lt : sectionStart;
                _currentNoteName = pitch.NoteName;
                _currentOctave = pitch.Octave;
                _defaultDuration = pitch.Dur;
                SetLevel(LaneVelocity(pname), written: false, pname);
                ArmKeyLane(pname);
                _partOctaveAnchor = anchor;
                _partAbsoluteBase = absBase;
                _currentTimbre = PartTimbre(pname);
                var outerPart = _currentPart;
                _currentPart = pname;
                // A lane opens with no grace debt: a grace that closed the PREVIOUS lane with
                // nothing after it to steal from used to take its ticks off this lane's first
                // note (MEASURED, sessions/p398/probes/r14/grace-steal-lane: the second part's
                // first crotchet 453 ticks, its whole section 27 short). Such a trailing
                // grace's steal is simply dropped — the note it would have shortened is in
                // another voice, or does not exist.
                _pendingGraceSteal = 0;
                _clockCarry = default;
                if (!tickLanes.ContainsKey(pname))
                {
                    _bars.Partial = sectionPickup;
                    // …and in the meter the section opens with: a `time` written in the lane
                    // before used to stand at this lane's start (harmless while nothing here read
                    // the meter at a lane's start; AlignBarLine does).
                    _bars.Restore(sectionMeter);
                }
                // A part's second block goes on from wherever its first stopped — no bar line
                // this walk can vouch for.
                OpenBarGrid(track, tickLanes.ContainsKey(pname) ? null
                    : firstBars.TryGetValue(pname, out int firstBar) ? firstBar : null);
                ProcessNode(sectionPart, track, conductorTrack);
                CloseLaneOf(track, sectionPart);
                _pendingGraceSteal = 0;
                _currentPart = outerPart;
                _partPitchLanes[pname] = (_currentNoteName, _currentOctave, _defaultDuration);
                _partKeyLanes[pname] = (_ambientTonic, _keySharps);
                _partVelocity[pname] = _velocity;
                // (where its music ends, before the silence that pads it: RowsAndLanesEnd)
                sectionWritten = Math.Max(sectionWritten, _currentTick);
                _currentTick += PaddingTicks(sectionPart);
                tickLanes[pname] = _currentTick;
                sectionEnd = Math.Max(sectionEnd, _currentTick);
                (_partOctaveAnchor, _partAbsoluteBase) = (LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave, LilySharp.Core.Svg.Model.InstrumentDefaults.DefaultAnchorOctave);
            }
            else if (child is ChordPartBlockSyntax)
            {
                // Played above, from the section's start (PlaySectionChordRows).
            }
            else
            {
                ProcessNode(child, track, conductorTrack);
                sectionEnd = Math.Max(sectionEnd, _currentTick);
                sectionWritten = Math.Max(sectionWritten, _currentTick);
            }
        }
        _currentTick = RowsAndLanesEnd(sectionEnd, rowsEnd, rowsLastBar, track, rowNotes, sectionWritten);
    }

    private void PlaySectionByName(string name, MidiTrack track, MidiTrack conductorTrack,
        int octaveOffset = 0)
    {
        // A structure reference to a by-part section name plays EVERY part's
        // copy of it concurrently — each from the shared start tick on its own
        // lane — not just the last-declared one (which silently dropped every
        // earlier part, and yielded no notes at all when a chords part was
        // declared last). By-section names map to a single-element list.
        // One section play of the form, whichever parts write it (a tie carries into the
        // next play only — see _sectionPlaySerial).
        _sectionPlaySerial++;
        if (_sections == null || !_sections.TryGetValue(name, out var sections))
            return;
        int start = _currentTick;
        _sectionPlayStarts.Add(start);
        int end = start, written = start;
        // A by-part chord track's copy is a row, not a lane (RowsAndLanesEnd).
        int rowsEnd = start, rowsLastBar = start, rowNotes = track.Notes.Count;
        // Each part's copy's first bar, when the copies disagree about it (AlignBarLine), asked
        // under the meter and pickup every copy opens with (PlaySectionCore's OpenSection).
        var firstBars = new Dictionary<SectionDeclarationSyntax, int>();
        if (sections.Count > 1)
        {
            var (meterBefore, pickupBefore) = (_bars.Save(), _bars.Partial);
            _bars.OpenSection(_sectionHeaders.Times.GetValueOrDefault(name), _sectionHeaders.Partials.GetValueOrDefault(name));
            firstBars = FirstBarTargets(sections.Where(s => s.Parent is PartDeclarationSyntax).Select(s => (s, (SyntaxNode)s)));
            _bars.Restore(meterBefore);
            _bars.Partial = pickupBefore;
        }
        foreach (var section in sections)
        {
            _currentTick = start;
            _pendingGraceSteal = 0; // each part's copy is a lane of its own (PlaySection says why)
            _clockCarry = default;
            PlaySection(section, track, conductorTrack, octaveOffset,
                firstBars.TryGetValue(section, out int firstBar) ? firstBar : null);
            if (section.Parent is not ChordPartBlockSyntax)
                written = Math.Max(written, _currentTick);   // (before the padding: RowsAndLanesEnd)
            // A by-part cell (or a bare section the score attributes to one part) is one
            // part's voice: pad it to the section's canonical bar count. A by-section
            // declaration pads each of its part blocks inside PlaySection; a chord-track
            // cell sounds nothing and pads nothing — its bars still count toward the
            // canonical length, which is what the parts are padded to.
            if (section.Parent is PartDeclarationSyntax
                || (_bareSectionOwner != null && !SectionHasPartBlock(section)))
                _currentTick += PaddingTicks(section);
            if (section.Parent is ChordPartBlockSyntax)
            {
                if (_currentTick > rowsEnd)
                    (rowsEnd, rowsLastBar) = (_currentTick, _chordRowLastBar);
                continue;
            }
            end = Math.Max(end, _currentTick);
        }
        _currentTick = RowsAndLanesEnd(end, rowsEnd, rowsLastBar, track, rowNotes, written);
    }

    // The book's section voices (SectionBarCounts.BuildSemanticIndex), read once per Export.
    private Svg.Collector.SectionBarCounts.SemanticIndex _sectionBars = new();

    /// <summary>
    /// The silence that brings one part voice's play of a section up to the section's
    /// canonical bar count, in ticks: one bar of the meter in force per missing bar — the
    /// full-measure spacers the page pads the short staff with (MeasureCollector's section
    /// padding). Without it a one-bar melody A beside a two-bar chord row A played B a bar
    /// early (scratch/ベースタブLy/tooLongChords.lys: B at bar 2, the page at bar 3; MEASURED
    /// 2026-09-10). Part-against-part already aligned through the lanes (the section's end is
    /// the longest lane) — this is what a chord row, which has no lane, adds.
    /// </summary>
    /// <remarks>Each missing bar is worth the score's meter at that bar of the section
    /// (<see cref="Svg.Collector.SectionMeterPlan"/>, HANDOFF §2 F-partmeter ⒜) when another
    /// part's <c>time</c> stands there — a 4/4 bar padding a part short of a 3/4 section ran
    /// the section a quarter past its longest lane.</remarks>
    private int PaddingTicks(SyntaxNode voice)
    {
        int missing = _sectionBars.Missing(voice, out _);
        if (missing <= 0)
            return 0;
        var key = voice is MusicBlockSyntax { Parent: PartBlockSyntax block } ? block : voice;
        if (_meterPlan.IsEmpty || !_sectionBars.ByContainer.TryGetValue(key, out var written))
            return missing * FractionToTicks(_bars.MeterLength);
        int ticks = 0;
        for (int bar = written.Bars; bar < written.Bars + missing; bar++)
            ticks += FractionToTicks(_meterPlan.MeterAt(written.SectionName, bar) is { IsSenzaMisura: false } t
                ? DurationCalculator.ParseTimeSignature(t.Beats, t.BeatType) : _bars.MeterLength);
        return ticks;
    }

    // The meters other parts write into each section's bars (SectionMeterPlan), read once per Export.
    private Svg.Collector.SectionMeterPlan _meterPlan = Svg.Collector.SectionMeterPlan.Empty;

    /// <summary>
    /// The music's bar at each bar of <paramref name="sectionName"/>'s play where it is SHORTER than
    /// the meter's — a bar its `|` closes short (`… | g1 | d,4 |`, LYS2001: the bar line is the bar)
    /// — else null: what a chord row's bar there is spread over (PlayChordRow's musicBar), as the
    /// page fits the row's bar to the longest music bar at its index (FitRowsToMusicBars). A voice
    /// that writes no bar there is padded with a whole one, and its last bar left open is closed a
    /// whole one (CloseLaneOf): each counts the meter's. Null for a section no part voice writes.
    /// </summary>
    private Func<int, Fraction?>? SectionMusicBars(string sectionName, Func<int, (int Beats, int BeatType)>? meterOfBar)
    {
        if (_root == null)
            return null;
        List<Svg.Collector.SectionBarCounts.SemanticVoice>? voices = null;
        foreach (var v in _sectionBars.ByContainer.Values)
            if (v.SectionName == sectionName && !v.IsChords && !v.IsLyrics)
                (voices ??= new()).Add(v);
        if (voices == null)
            return null;
        _phraseBodiesOfRoot ??= Svg.Collector.SectionBarCounts.PhraseBodies(_root);
        var opening = _sectionHeaders.Times.GetValueOrDefault(sectionName) is { IsSenzaMisura: false } time
            ? new Fraction(time.Beats, time.BeatType) : _bars.MeterLength;
        var lists = new List<List<Semantics.MeasureModel.Bar>>();
        foreach (var v in voices)
        {
            var voice = v;
            Func<int, TimeSignatureSyntax?>? planned = _meterPlan.IsEmpty ? null
                : bar => _meterPlan.ForeignChangeAt(voice.SectionName, bar, voice.Container);
            lists.Add(Semantics.MeasureModel.Split(voice.Container, _phraseBodiesOfRoot, opening, plannedMeterAt: planned));
        }
        return index =>
        {
            var meter = meterOfBar != null ? meterOfBar(index) : (_bars.Meter.Beats, _bars.Meter.BeatType);
            var whole = new Fraction(meter.Beats, meter.BeatType);
            var longest = Fraction.Zero;
            foreach (var bars in lists)
            {
                var b = index < bars.Count ? bars[index] : default;
                var length = index < bars.Count && b.BarLineEnd >= 0 && !b.IsEmpty && b.Duration > Fraction.Zero ? b.Duration : whole;
                if (length > longest)
                    longest = length;
            }
            return longest < whole ? longest : null;
        };
    }
    private IReadOnlyDictionary<string, SyntaxNode>? _phraseBodiesOfRoot;

    /// <summary>Sounds every chord-track cell written directly in <paramref name="section"/>
    /// whose row the score places, each from the current tick (the section's start), and
    /// returns where the longest ends — the current tick when there is none. The tick is
    /// left where it was: the lanes start from it.</summary>
    private int PlaySectionChordRows(SectionDeclarationSyntax section, MidiTrack track)
    {
        int start = _currentTick, end = _currentTick, lastBar = _currentTick;
        var meterOfBar = SectionMeterOfBar(section.SectionName);
        var musicBar = SectionMusicBars(section.SectionName, meterOfBar);
        void Row(int rowEnd)
        {
            if (rowEnd > end)
                (end, lastBar) = (rowEnd, _chordRowLastBar);
        }
        for (int i = 0; i < section.SlotCount; i++)
            if (section.GetChild(i) is ChordPartBlockSyntax { HasSections: false, PartName: { } row } cell
                && _soundingChordRows.Contains(row))
                Row(PlayChordRow(cell.Items, row, start, track, _strokesByRow.GetValueOrDefault(row), meterOfBar, musicBar));
        // A flat chord track gives this play the bars it prints. A section declared twice is one play.
        if (_flatRowsPlay != _sectionPlaySerial)
        {
            _flatRowsPlay = _sectionPlaySerial;
            foreach (var (flat, items) in _flatRows.Take(_sectionBars.Canonical.GetValueOrDefault(section.SectionName)))
                Row(PlayChordRow(items, flat, start, track, _strokesByRow.GetValueOrDefault(flat), meterOfBar, musicBar));
        }
        _chordRowLastBar = lastBar;
        return end;
    }

    /// <summary>The score's meter at each bar of <paramref name="sectionName"/>'s play, from
    /// the meter the section opened with (the one in force here: <c>_bars.OpenSection</c>
    /// applied its header) — <see cref="Svg.Collector.SectionMeterPlan.MeterOfBar"/>.</summary>
    private Func<int, (int Beats, int BeatType)> SectionMeterOfBar(string sectionName)
    {
        var opening = (_bars.Meter.Beats, _bars.Meter.BeatType);
        return bar => _meterPlan.MeterOfBar(sectionName, bar, opening);
    }

    // The chord tracks written flat at the top level, and the section play that last took bars of them.
    private Semantics.FlatChordRows _flatRows = Semantics.FlatChordRows.None;
    private int _flatRowsPlay = -1;

    // The chord rows the exported score PLACES, read once per Export (SoundingChordRows).
    private HashSet<string> _soundingChordRows = new(StringComparer.Ordinal);

    /// <summary>One stroke of a strokes part: its tick, its length, its velocity and its way
    /// (<see cref="StrumMark.Bow"/>: 1 <c>@downBow</c>, -1 <c>@upBow</c>, 0 unsaid).</summary>
    internal readonly record struct Stroke(int Tick, int Ticks, int Velocity, int Bow = 0);

    /// <summary>The way <paramref name="marks"/> strum: 1 <c>@downBow</c>, -1 <c>@upBow</c>, 0 neither.</summary>
    private static int BowOf(IEnumerable<SyntaxNode> marks)
    {
        foreach (var mark in marks)
            if (mark is ArticulationSyntax { Type: ArticulationType.DownBow })
                return 1;
            else if (mark is ArticulationSyntax { Type: ArticulationType.UpBow })
                return -1;
        return 0;
    }

    // The strokes part each placed row plays (StrokesOfPlacedRows): a row's struck chords are that part's strums.
    private Dictionary<string, string> _strokesPartOfRow = new(StringComparer.Ordinal);

    // `chords NAME plays STROKES` (owner's design 2026-11-01): each placed row's strokes, read once
    // per Export off a walk of the strokes part alone (StrokesOf) — the row's chords then sound at
    // them (PlayChordRow). A row that strums to no part has no entry and sounds as it always did.
    private Dictionary<string, IReadOnlyList<Stroke>> _strokesByRow = new(StringComparer.Ordinal);
    // The strokes part THIS walk records (StrokesOf's recorder), or null in an ordinary export.
    private string? _recordStrokesFor;
    private readonly List<Stroke> _recordedStrokes = new();
    private bool _strokeTieOpen;

    /// <summary>The strokes of every strokes part a placed chord row <c>plays</c>, by row.</summary>
    private Dictionary<string, IReadOnlyList<Stroke>> StrokesOfPlacedRows(SyntaxTree tree)
    {
        var rows = new Dictionary<string, IReadOnlyList<Stroke>>(StringComparer.Ordinal);
        if (_playedSpec == null)
            return rows;
        var byPart = new Dictionary<string, IReadOnlyList<Stroke>>(StringComparer.Ordinal);
        void Take(string rowName, string part)
        {
            if (rows.ContainsKey(rowName))
                return;
            if (!byPart.TryGetValue(part, out var strokes))
                byPart[part] = strokes = StrokesOf(tree, part);
            rows[rowName] = strokes;
            _strokesPartOfRow[rowName] = part;
        }
        foreach (var item in _playedSpec.Items)
            switch (item)
            {
                case ChordRowSpec { Plays: { } part } row:
                    Take(row.PartName, part);
                    break;
                // The row folded over the strokes staff it places (RenderSpecParser.FoldAdjacentRows).
                case SingleStaffSpec { Staff: { WithChords: { } rowName, ChordPlays: { } strokesPart } }:
                    Take(rowName, strokesPart);
                    break;
            }
        return rows;
    }

    /// <summary>The strokes of <paramref name="part"/> as the form plays them: a walk of its own,
    /// the same as this export's, that records the part's slashes (<see cref="RecordStroke"/>) and
    /// whose music is thrown away.</summary>
    private List<Stroke> StrokesOf(SyntaxTree tree, string part)
    {
        var recorder = new MidiExporter { _recordStrokesFor = part, Score = Score, Form = Form };
        recorder.Export(tree);
        return recorder._recordedStrokes;
    }

    /// <summary>Records a stroke of the part <see cref="StrokesOf"/> walks: its tick, its length —
    /// a tie on the stroke before joins this one to it — and its velocity: the level in force with
    /// the stroke's own dynamic and accent, or <paramref name="velocity"/> when the caller read them.</summary>
    private void RecordStroke(IEnumerable<SyntaxNode> articulations, int tick, int ticks, int? velocity = null)
    {
        if (_recordStrokesFor == null || _currentPart != _recordStrokesFor)
            return;
        int level = velocity ?? _velocity;
        if (velocity == null)
            foreach (var child in articulations)
                switch (child)
                {
                    case DynamicSyntax { Level: not DynamicLevel.None } dynamic:
                        level = Strike(dynamic);
                        break;
                    case ArticulationSyntax articulation:
                        (level, _) = ApplyArticulationType(articulation.Type, level, 100);
                        break;
                }
        // A tie joins only the stroke that ends where this one starts: a rest between them breaks it.
        if (_strokeTieOpen && _recordedStrokes.Count > 0 && _recordedStrokes[^1].Tick + _recordedStrokes[^1].Ticks == tick)
            _recordedStrokes[^1] = _recordedStrokes[^1] with { Ticks = _recordedStrokes[^1].Ticks + ticks };
        else
            _recordedStrokes.Add(new Stroke(tick, ticks, level, BowOf(articulations)));
        _strokeTieOpen = articulations.OfType<TieSyntax>().Any();
    }

    // The score being PLAYED (RenderSpecParser.PlayedSpec: Score, else the one engraving Form,
    // else the file's first), read once per Export; null for a file with no score.
    private RenderSpec? _playedSpec;

    // The parts the exported score SOUNDS, read once per Export (SoundingParts); null when
    // the file declares no score — then every part sounds, as it always did.
    private HashSet<string>? _soundingParts;

    /// <summary>
    /// The parts the score being exported sounds — the ones it engraves and its bare MIDI-only
    /// rows (<see cref="RenderSpec.SoundingPartNames"/>) — or null for a file with no score.
    /// A part the score neither shows nor names is a sketch to it, exactly as a chord row it
    /// does not place is (<see cref="SoundingChordRows"/>): until 2026-09-29 the preview's Play
    /// of <c>score p2 { staff p2 }</c> sounded every part of the file, p1 included.
    /// </summary>
    private static HashSet<string>? SoundingParts(RenderSpec? played)
        => played is { } spec
            ? new HashSet<string>(spec.SoundingPartNames, StringComparer.Ordinal)
            : null;

    /// <summary>True when <paramref name="part"/> sounds in this export: every part of a file
    /// with no score, else the ones the score shows or names.</summary>
    private bool PartSounds(string part) => _soundingParts == null || _soundingParts.Contains(part);

    // The track name a chord row's notes carry ("NAME (chords)", PlayChordRow) — what tells
    // them apart from a part's notes in the one stream (SplitIntoPartTracks, the strip).
    private const string ChordRowTrackSuffix = " (chords)";

    private static bool IsChordRowTrack(string part) => part.EndsWith(ChordRowTrackSuffix, StringComparison.Ordinal);

    /// <summary>The General MIDI program a chord row's track (<c>NAME (chords)</c>) plays: its <c>midiInstrument</c>
    /// (<see cref="Semantics.ChordRowSettings"/>), or null — the default sound.</summary>
    private int? ChordRowProgram(string track)
        => _root is { } root ? Semantics.ChordRowSettings.MidiProgramOf(root, track[..^ChordRowTrackSuffix.Length]) : null;

    /// <summary>
    /// The chord tracks the score being exported places — its <c>chords NAME</c> rows and
    /// the <c>staff … with chords NAME</c> attachments. Only these sound (owner decision
    /// 2026-09-25): a chord track no score shows is a sketch, not part of the piece. The
    /// score is <see cref="Score"/>, else the one engraving <see cref="Form"/>, else the
    /// file's first — the one the page draws by default.
    /// </summary>
    private static HashSet<string> SoundingChordRows(SyntaxTree tree, RenderSpec? score,
        FormDeclarationSyntax? form)
    {
        // ONE HOME with the MusicXML's harmonies (RenderSpecParser.PlacedChordRows, 2026-09-29)…
        var spec = RenderSpecParser.PlayedSpec(tree, score, form);
        var rows = RenderSpecParser.PlacedChordRows(spec);
        // …less a row the score prints and silences (`chords harmony silent`, 2026-11-23): the
        // harmonies are written, the row is not heard.
        if (spec != null && !spec.SilentChordRows.IsDefaultOrEmpty)
            rows.ExceptWith(spec.SilentChordRows);
        return rows;
    }

    /// <summary>
    /// Sounds one chord row's bars from <paramref name="startTick"/> and returns where they
    /// end. Each bar is split by the SAME grouping the page and the LilyPond twin read
    /// (<see cref="Svg.Collector.ChordNameCollector.SlotGroups"/>), so a symbol sounds exactly
    /// the span the page prints it over; a `.` holds it, a rest (N.C.) is silence, and every
    /// written symbol strikes again — a chord repeated across a bar line sounds twice. The
    /// pitches are the WINDOW voicing (<see cref="Music.ChordVoicing"/>), the one the hover
    /// lists, on a track of the row's own ("NAME (chords)", the default sound) at 70% of the
    /// velocity in force so the row accompanies rather than leads.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN (owner decision 2026-09-25, HANDOFF §1.1 第625): LilyPond engraves a
    /// ChordNames context and performs nothing for it. A pickup bar is gridded on the beats it
    /// has (<see cref="Svg.Collector.ChordRhythm.BeatsOf"/>), as the page grids it: until
    /// 2026-11-14 it kept the whole meter's grid and cut what ran past its end, so the second
    /// chord of <c>C7 F |</c> over two beats of pickup was never struck.
    /// </remarks>
    /// <param name="meterOfBar">The score's meter at each bar of the row, by bar index
    /// (<see cref="Svg.Collector.SectionMeterPlan.MeterOfBar"/> of the section the row sounds
    /// in): a <c>time</c> a part writes inside the section moves the bar's length and its grid
    /// from there. Null (a row past every section) keeps the meter in force. Until 2026-11-07
    /// every bar took the meter the section opened with, so under a <c>time 3/4</c> written in
    /// the music the row ran a beat long a bar (Lab sessions/p1120/probe/m-flat).</param>
    private int PlayChordRow(IEnumerable<SyntaxNode> items, string rowName, int startTick, MidiTrack track,
        IReadOnlyList<Stroke>? strokes = null, Func<int, (int Beats, int BeatType)>? meterOfBar = null,
        Func<int, Fraction?>? musicBar = null)
    {
        string part = rowName + ChordRowTrackSuffix;
        int timbre = PartTimbre(part);
        // The row's OWN lane: a row writes no dynamic, so this is the default — not whatever
        // the part lane played before it left in _velocity (the leak the per-part lanes close).
        int velocity = Math.Max(1, LaneVelocity(part) * 7 / 10);
        int barIndex = 0;
        int gridBeats = _bars.Meter.Beats, gridBeatType = _bars.Meter.BeatType;
        int barTicks = FractionToTicks(_bars.MeterLength);
        // The bar's slots are spread over the MUSIC's bar where that is another length than the
        // meter's (musicBar: a bar its `|` closed short), share for share — as the page fits a row's
        // bar to the music's (MeasureCollector.FitRowsToMusicBars) and the LilyPond twin scales it.
        // MEASURED before (2026-11-17, Lab sessions/p1290/mylife/m2): under `… | g1 | d,4 |` the row's
        // D sounded a whole bar where the page drew it over the bar's one beat, and every chord after
        // it a bar and three beats late of the page, the section's last one cut.
        double barScale = 1;
        void ArmBar()
        {
            if (meterOfBar != null)
                (gridBeats, gridBeatType) = meterOfBar(barIndex);
            int meterTicks = FractionToTicks(new Fraction(gridBeats, gridBeatType));
            barTicks = meterTicks;
            barScale = 1;
            if (musicBar?.Invoke(barIndex) is { } music && music > Fraction.Zero)
            {
                barTicks = FractionToTicks(music);
                barScale = (double)barTicks / meterTicks;
            }
        }
        ArmBar();
        // A section's pickup shortens the row's FIRST bar as it shortens every part's (the
        // page's pickup measure): amazing-grace's row opens with an empty `|` over the
        // one-beat pickup, and a full bar there played every later bar a bar late and ran the
        // section past its parts.
        int thisBarTicks = _bars.BarLength != _bars.MeterLength ? FractionToTicks(_bars.BarLength) : barTicks;
        // …and its slots are that pickup's (SlotGroups' pickup): the first bar only.
        Fraction? thisBarPickup = _bars.BarLength != _bars.MeterLength ? _bars.BarLength : null;
        if (thisBarPickup != null)
            barScale = 1;   // (a pickup is gridded on its own beats, not scaled)
        int tonicStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
        // The key the row's degrees are read in: the piece's here, then the row's own `key` from its
        // bar (owner's decision 2026-11-16: a row's key is that row's alone).
        int rowSharps = _keySharps;
        int barStart = startTick;
        var bar = new List<SyntaxNode>();
        // A track typed `for` a transposing part in its player's letters sounds that many
        // semitones lower (Semantics.ChordTrackPitch): read once, off the first item's tree.
        int? typedDrop = null;
        // The last stroke's notes, and what is left of it past the span it was struck in.
        var ringing = new List<int>();
        int ringingLeft = 0, ringingTo = -1;
        string? ringingChord = null;

        // The bar a `%` sounds again: the last bar that sounded, as it was read (a `%` before it
        // already replaced by its own).
        var lastBar = new List<SyntaxNode>();
        void Sound()
        {
            // A `%`: the bar before sounds again, its notes carrying the mark (MidiNote.Percent),
            // so the preview lights the `%` for the bar, not the chords it was played from (owner's
            // request 2026-11-16, as a part's `%`). The chords' own printed copies are not counted.
            PercentMarkSyntax? mark = null;
            int markOrdinal = 0, firstNote = track.Notes.Count;
            if (bar.Count == 1 && bar[0] is PercentMarkSyntax percentMark)
            {
                mark = percentMark;
                markOrdinal = NextOrdinal(mark.Span.Start);
                bar.Clear();
                bar.AddRange(lastBar);
            }
            if (bar.Count == 0)
                return;
            lastBar.Clear();
            lastBar.AddRange(bar);
            if (typedDrop == null)
            {
                SyntaxNode root = bar[0];
                while (root.Parent != null)
                    root = root.Parent;
                typedDrop = Semantics.ChordTrackPitch.TypedDrop(root, rowName, Semantics.ConcertPitch.FileIsConcert(root));
            }
            foreach (var (node, timing, duration) in
                     Svg.Collector.ChordNameCollector.SlotGroups(bar, gridBeats, gridBeatType, out _, thisBarPickup))
            {
                if (node is not ChordEntrySyntax entry
                    || Svg.Collector.ChordNameCollector.StructureOf(entry.SymbolText, tonicStep, rowSharps)
                        is not { } typed)
                    continue;
                var chord = Semantics.ChordTrackPitch.Sounding(typed, entry.SymbolText, typedDrop.Value, rowSharps);
                int onset = barStart + (int)Math.Round(FractionToTicks(timing) * barScale);
                int length = Math.Min((int)Math.Round(FractionToTicks(duration) * barScale), barStart + thisBarTicks - onset);
                if (length < 1)
                    continue;
                int position = entry.SourceStart;
                int ordinal = mark == null ? NextOrdinal(position) : 0;
                // The keys the row sounds: the strings of the diagram the score draws under the
                // name, where it draws one (owner's request 2026-12-15: the guitar's diagram showed
                // one chord and the row sounded another voicing of it, a keyboard's); else the
                // chord's tones as a keyboard voices them. Both are sounding pitch, moved only by the
                // file's top-level `transpose` (FileTranspose) and this score's own.
                var drawn = DrawnRowShape(entry, typed, rowName, typedDrop.Value);
                var keys = drawn is { } diagram
                    ? ShapePitches(diagram)
                    : Music.ChordVoicing.Window(chord).Select(t => t.Midi + _fileShiftSemitones + _scoreTransposeSemitones).ToList();
                // A row that strums to a strokes part (`chords NAME plays STROKES`, owner's design
                // 2026-11-01) sounds the chord at each stroke within its span, for the stroke's
                // length cut at the span's end, at the stroke's level (70%, as the row); a span
                // no stroke falls in is silent until the next stroke. A stroke that runs on past
                // its span (a tie over the bar line) sounds on into a span of the SAME chord, the
                // same notes held, and stops at a different one: it was struck as the old chord.
                if (strokes != null)
                {
                    if (ringingTo == onset && ringingChord == entry.SymbolText && ringingLeft > 0)
                    {
                        int more = Math.Min(ringingLeft, length);
                        foreach (int index in ringing)
                            track.Notes[index] = track.Notes[index] with { DurationTicks = track.Notes[index].DurationTicks + more };
                        ringingLeft -= more;
                        ringingTo = onset + length;
                    }
                    int strike = 0;
                    string? strokesPart = _strokesPartOfRow.GetValueOrDefault(rowName);
                    string? shape = strokesPart == null ? null
                        : drawn is { } shown ? Music.ChordVoicings.Spell(shown.Frets)
                        : RowShape(typed, strokesPart);
                    foreach (var stroke in strokes)
                    {
                        if (stroke.Tick < onset || stroke.Tick >= onset + length)
                            continue;
                        int strum = Math.Min(stroke.Ticks, onset + length - stroke.Tick);
                        int level = Math.Max(1, stroke.Velocity * 7 / 10);
                        // What the strumming hand holds and which way it goes (`lysc timeline`'s strums).
                        var held = strokesPart != null ? new StrumMark(strokesPart, rowName, shape, stroke.Bow) : null;
                        ringing.Clear();
                        foreach (int key in keys)
                        {
                            ringing.Add(track.Notes.Count);
                            track.Notes.Add(new MidiNote(track.Channel, SoundKey(key, position), level,
                                stroke.Tick, Math.Max(1, strum), position, SourceOrdinal: ordinal, Timbre: timbre, Part: part, Strike: strike, Strum: held));
                        }
                        strike++;
                        ringingLeft = stroke.Ticks - strum;
                        ringingTo = onset + length;
                        ringingChord = entry.SymbolText;
                    }
                    continue;
                }
                foreach (int key in keys)
                    track.Notes.Add(new MidiNote(track.Channel, SoundKey(key, position), velocity,
                        onset, length, position, SourceOrdinal: ordinal, Timbre: timbre, Part: part));
            }
            if (mark != null)
                for (int i = firstNote; i < track.Notes.Count; i++)
                    track.Notes[i] = track.Notes[i] with
                    {
                        Percent = new PercentCopy(mark.Span.Start, markOrdinal, track.Notes[i].StartTick - barStart, thisBarTicks),
                    };
            bar.Clear();
        }

        int thisBarTicksOfLast = 0;
        void Close()
        {
            Sound();
            thisBarTicksOfLast = thisBarTicks;
            barStart += thisBarTicks;
            _chordRowBarEnds.Add(barStart);
            barIndex++;
            ArmBar();
            thisBarTicks = barTicks;
            thisBarPickup = null;
        }

        // The page's walk of a placed row (ChordNameCollector.CollectPart), by the one rule of
        // what a row's bar line closes (Semantics.ChordRowBarLines).
        foreach (var item in items)
        {
            if (item is BarlineSyntax barline)
            {
                if (Semantics.ChordRowBarLines.Closes(barline, bar.Count > 0))
                    Close();
                // A repeat written in the row is the score's, as one written in a part is.
                NoteRepeatSign(barline, barStart, part ?? MusicLane);
                continue;
            }
            // An ending of the row (`[1.` … `]`, or closed by its `:|`): it opens at a bar
            // line, and its `]` closes the bar it is written in.
            if (item is InlineVoltaSyntax rowEnding)
            {
                _timeline.Add(new RepeatSign(barStart, RepeatSignKind.EndingStart,
                    Passes: PassSet.Of(rowEnding.Numbers), Lane: part ?? MusicLane));
                continue;
            }
            if (item is VoltaEndSyntax rowEnd)
            {
                // With no bar line after it, it closes its bar as one would — an empty one too,
                // `[2. ]` (Semantics.ChordRowBarLines.EndCloses).
                if (Semantics.ChordRowBarLines.EndCloses(rowEnd, bar.Count > 0))
                    Close();
                _timeline.Add(new RepeatSign(bar.Count > 0 ? barStart + thisBarTicks : barStart,
                    RepeatSignKind.EndingEnd, Lane: part ?? MusicLane));
                continue;
            }
            if (item is NavigationMarkSyntax rowMark)
            {
                // A text closes the bar it is written in; a sign opens the one after it.
                _timeline.Add(new RepeatSign(bar.Count > 0 ? barStart + thisBarTicks : barStart,
                    RepeatSignKind.Navigation, Navigation: rowMark.MarkType, Lane: part ?? MusicLane));
                continue;
            }
            // A `tempo` at a bar's head (owner's decision 2026-11-16) is the score's from that bar, as
            // one in a part's music: at the bar's tick. After a chord of its bar it is LYS1073, unread.
            if (item is KeySignatureSyntax rowKey && bar.Count == 0)
            {
                if (Semantics.ChordRowBarLines.KeyOf(rowKey) is { } k)
                    (tonicStep, rowSharps) = k;
                continue;
            }
            if (item is TempoDeclarationSyntax rowTempo && bar.Count == 0 && _conductorTrack != null)
            {
                int was = _currentTick;
                _currentTick = barStart;
                ProcessTempo(rowTempo, _conductorTrack);
                _currentTick = was;
                continue;
            }
            if (item is ChordEntrySyntax or RestSyntax or ChordExtendSyntax or PercentMarkSyntax)
                bar.Add(item);
        }
        if (bar.Count > 0)
            Close();
        _chordRowLastBar = barIndex > 0 ? barStart - thisBarTicksOfLast : startTick;
        return barStart;
    }

    // The conductor track of the export under way: a chord row's `tempo` writes to it (PlayChordRow).
    private MidiTrack? _conductorTrack;

    // Where the last bar of the chord row PlayChordRow (PlaySectionChordRows: the longest of
    // them) just sounded opened — what RowsAndLanesEnd asks.
    private int _chordRowLastBar;

    // Where each bar the section's chord rows sounded ends, until RowsAndLanesEnd reads them.
    private readonly SortedSet<int> _chordRowBarEnds = new();

    /// <summary>Where a section's play ends, its part lanes ending at <paramref name="lanesEnd"/>
    /// (padded to the section's bar count) and its chord rows at <paramref name="rowsEnd"/>: the
    /// later of the two — except that lanes which end INSIDE the rows' last bar are that bar's
    /// length, and the rows' notes (those from <paramref name="firstNote"/> on) stop there.</summary>
    /// <remarks>A row's bar was always the meter's, so a section that ends partway into a bar the
    /// next section's pickup completes (<c>section X { m { c'4 d' e' | } chords h { C | } }</c>
    /// before <c>section Y { partial 4 … }</c> in 4/4) ran a beat past its parts: everything after
    /// it sounded a beat late, where the page draws one bar there and the same file without the
    /// row played it right (grammar evaluation 3, 2026-11-13; MEASURED: m's note-ons at beats
    /// 0 1 2 4 5 for 0 1 2 3 4). LILYSHARP-OWN: LilyPond performs no ChordNames context. The parts
    /// say how long a bar is; a row has no durations to say it with.</remarks>
    private int RowsAndLanesEnd(int lanesEnd, int rowsEnd, int rowsLastBar, MidiTrack track, int firstNote,
        int? lanesWritten = null)
    {
        // The bars the rows play PAST the lanes are bars of the piece — all of them in a section
        // of rows alone, a lead sheet's — and their bar lines stand (MidiFile.BarTicks), as the
        // page draws them. Until 2026-11-14 only a part's lane marked a bar line, so a lead sheet
        // had none: its metronome counted whole bars of the meter from the first beat, and after
        // three beats of pickup every accent fell a beat before its bar line (MEASURED, Lab
        // sessions/p1242/orecchiante/probe-lsp.txt: bar lines at 1.5 3.5 5.5 s, accents at 0 2 4 6).
        // ⚠️ PAST THE MUSIC WRITTEN (`lanesWritten`), not past the lanes as padded: a part
        // shorter than its section's rows is padded with silence to the section's bars, and the
        // silence draws no bar line. Measured from the padded end, the rows' bar lines there were
        // left out too — a chord chart with a bass line written for its first bars lost every
        // accent after them, and a recording lined up bar by bar ran those bars in a rush
        // (owner's report 2026-11-16: "the play position jumps in section A"; MEASURED: a 2-bar
        // part on 4 bars of chords stood bar lines at 1 2 only).
        int written = Math.Min(lanesWritten ?? lanesEnd, lanesEnd);
        bool cut = lanesEnd < rowsEnd && lanesEnd > rowsLastBar;
        if (!cut && _barTicks != null)
            foreach (int barEnd in _chordRowBarEnds)
                if ((barEnd > written || (barEnd == written && written < lanesEnd)) && barEnd <= rowsEnd)
                    _barTicks.Add(barEnd);
        _chordRowBarEnds.Clear();
        if (lanesEnd >= rowsEnd || lanesEnd <= rowsLastBar)
            return Math.Max(lanesEnd, rowsEnd);
        for (int i = firstNote; i < track.Notes.Count; i++)
        {
            var n = track.Notes[i];
            if (n.DurationTicks <= 0 || n.Part?.EndsWith(ChordRowTrackSuffix, StringComparison.Ordinal) != true)
                continue;
            if (n.StartTick >= lanesEnd)
                track.Notes[i] = n with { DurationTicks = DroppedNote };
            else if (n.StartTick + n.DurationTicks > lanesEnd)
                track.Notes[i] = n with { DurationTicks = lanesEnd - n.StartTick };
        }
        return lanesEnd;
    }

    /// <summary>
    /// Plays the form: its sections walked ONCE, in the order the page prints them
    /// (<see cref="PlayFormAsPrinted"/>), the repeat signs, endings and navigation marks noted on
    /// the timeline — the form's own and the ones the music writes — and the piece played
    /// afterwards along them (<see cref="PlayedTimeline"/>). Display relabels ("A2") are visual
    /// and skipped.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ONE READER SINCE SESSION 1255 (owner's instruction 2026-11-15). Until then a book that
    /// wrote no sign in its music was played by a walk of its own, which walked the sections
    /// again for every pass (PlayRepeatBlock, PlayRepeatRun, RepeatFromTheBeginning; and in the
    /// music ProcessRepeatSpan) — the same form read two ways. MEASURED before dropping it (Lab
    /// sessions/p1255: 1268 exports of 1041 books, old walk against this one): every note, tempo,
    /// meter, key and word the same, but for one redundant meter event the old walk wrote. What
    /// the two did NOT share, and the rule that stands now — A REPLAYED BAR SOUNDS AS IT IS
    /// PRINTED AT ITS PLACE:
    /// a dynamic changed inside a form's <c>|: … :|</c> was carried back to the head of the next
    /// pass (<c>|: c1 | d1@ff :|</c> played the second c ff), where the same walk's D.C., D.S. and
    /// one-sided <c>:|</c> put the head's own level back, as an inline repeat always did; and a
    /// pedal held over a repeat sign (LYS4023 says it is cut there) stayed down until pressed
    /// again. LILYSHARP-OWN: LilyPond's MIDI unfolds the music in time
    /// (scm/music-functions.scm unfold-repeats), so its levels carry in played order. Observed
    /// by: <c>MidiRepeatTests.AReplayedBarSoundsAsItIsPrinted</c>.
    /// </para>
    /// ⚠️ A '~' REFERENCE HIDES A LABEL, NOT THE MUSIC. <c>~Name</c> is the same section
    /// reference with its rehearsal label suppressed (Parser.Form.cs ParseSilentSectionReference),
    /// so it has to play. Matching only <see cref="SectionReferenceSyntax"/> here silenced
    /// the whole section: <c>form { ~Main }</c> engraved correctly and exported ZERO
    /// notes, while the same book with the '~' dropped exported eight.
    /// The engraver has already been bitten by this once, in its repeat-block walk
    /// (MeasureCollector.Form.cs, "without this the section's measures were dropped entirely,
    /// not just its label") — a silent reference must be answered EVERYWHERE a plain one is.
    /// </remarks>
    private void PlayForm(FormDeclarationSyntax structure, MidiTrack track, MidiTrack conductorTrack)
    {
        // The item spellings are read ONCE, by FormWalk (a silent `~Name` is a
        // SectionRef like any other — the bite this method's remark records), and the
        // ROUTE through them once, by FormRoute.
        var items = FormWalk.Read(structure);
        _playOrder.Clear();
        FlattenPlays(items, _playOrder);
        _playIndex = 0;
        PlayFormAsPrinted(items, track, conductorTrack);
        _playOrder.Clear();

        static void FlattenPlays(IReadOnlyList<FormWalk.Item> walk, List<string> into)
        {
            foreach (var item in walk)
                switch (item)
                {
                    case FormWalk.SectionRef s: into.Add(s.Name); break;
                    case FormWalk.Repeat r: FlattenPlays(r.Children, into); break;
                    case FormWalk.Ending e: foreach (var s in e.Sections) into.Add(s.Name); break;
                }
        }
    }

    // The form's plays in the order PlayFormAsPrinted walks them, and how far it has come: a
    // section's end may stop inside its rows' last bar only where the NEXT play opens with a
    // pickup that completes the bar, or where none follows (RowsAndLanesEnd).
    private readonly List<string> _playOrder = new();
    private int _playIndex;
    private bool _nextPlayCompletesTheBar = true;

    // The repeat signs, endings and navigation marks of the PRINTED timeline, each at its tick:
    // every book is walked once, as the page prints it, and played afterwards along the marks
    // (PlayedTimeline; docs/inline-repeat-design.md §4). Empty for a book with none.
    private readonly List<RepeatSign> _timeline = new();

    // The lane of a sign the MUSIC writes in a book with no named part: never the form's (null),
    // so a sign the form and the music both write at one place is ONE sign (RepeatStream.Normalized).
    private const string MusicLane = "music";

    /// <summary>Notes a repeat bar line of the music on the timeline (a plain one says nothing):
    /// a <c>:|</c> with its written <c>*N</c>, a <c>|:</c>, and a <c>:|:</c> as both.</summary>
    private void NoteRepeatSign(BarlineSyntax sign, int tick, string? lane)
    {
        if (sign.BarToken.Kind is SyntaxKind.RepeatEndBar or SyntaxKind.RepeatBothBar)
            _timeline.Add(new RepeatSign(tick, RepeatSignKind.RepeatEnd,
                Count: sign.HasExplicitRepeatCount ? sign.RepeatCount : null, Lane: lane));
        if (sign.BarToken.Kind is SyntaxKind.RepeatStartBar or SyntaxKind.RepeatBothBar)
            _timeline.Add(new RepeatSign(tick, RepeatSignKind.RepeatStart, Lane: lane));
    }

    /// <summary>A section the form names, played — and its name in the form marked for the editor
    /// to light while the section plays (MidiTrack.TextMarks; owner's request 2026-11-17).</summary>
    private void PlayFormSection(FormWalk.SectionRef s, MidiTrack track, MidiTrack conductorTrack)
    {
        // The name itself: the reference's first token, or after the `~` of a silent one.
        int pos = s.Node is SectionReferenceSyntax ? s.Node.SourceStart
            : s.Node.GetChild(1) is SyntaxTokenNode name ? name.SourceStart : s.Node.SourceStart;
        int start = _currentTick, ordinal = NextOrdinal(pos);
        int next = ++_playIndex;
        _nextPlayCompletesTheBar = next >= _playOrder.Count || _sectionHeaders.Partials.ContainsKey(_playOrder[next]);
        PlaySectionByName(s.Name, track, conductorTrack, s.OctaveOffset);
        _nextPlayCompletesTheBar = true;
        if (_currentTick > start)
            track.TextMarks.Add(new TextMark(start, _currentTick - start, pos, ordinal, Part: null));
    }

    /// <summary>The form walked ONCE, in the order the page prints it, its own repeat signs,
    /// endings and navigation marks noted on the timeline beside the ones the music writes —
    /// one sequence, so a <c>|:</c> in a section pairs with a <c>:|</c> wherever it stands
    /// (docs/inline-repeat-design.md §3.3).</summary>
    private void PlayFormAsPrinted(IReadOnlyList<FormWalk.Item> items, MidiTrack track, MidiTrack conductorTrack, int? count = null)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case FormWalk.SectionRef s:
                    PlayFormSection(s, track, conductorTrack);
                    break;
                case FormWalk.Repeat repeat:
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.RepeatStart));
                    PlayFormAsPrinted(repeat.Children, track, conductorTrack, repeat.ExplicitPlayCount);
                    break;
                // Inside a block, the block's ':|' with the block's '*N'; and a ':|:' is both.
                case FormWalk.RepeatEnd:
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.RepeatEnd, Count: count));
                    break;
                case FormWalk.BothBar:
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.RepeatEnd, Count: count));
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.RepeatStart));
                    break;
                case FormWalk.Ending e:
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.EndingStart, Passes: PassSet.Of(e.Node.Numbers)));
                    foreach (var s in e.Sections)
                        PlayFormSection(s, track, conductorTrack);
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.EndingEnd));
                    break;
                case FormWalk.LoneRepeatEnd:
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.RepeatEnd));
                    break;
                case FormWalk.Other { Node: NavigationMarkSyntax nav }:
                    _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.Navigation, Navigation: nav.MarkType));
                    break;
            }
        }
    }

    /// <summary>
    /// Timbre family for the preview synth: the part's `instrument` property
    /// wins, else the part NAME itself is matched (a part called "flute"
    /// sounds flute-ish without any property).
    /// </summary>
    private int PartTimbre(string partName)
    {
        string? source = null;
        if (_partDecls.TryGetValue(partName, out var partDecl))
        {
            foreach (var prop in partDecl.Properties)
            {
                if (prop.NameToken.Text.ToLowerInvariant() == "instrument")
                {
                    // MIDI timbre follows the preset (the bare word), not a
                    // trailing "…" display label: instrument violin "1st Violin".
                    var texts = new System.Collections.Generic.List<string>();
                    for (int vi = 2; vi < prop.SlotCount; vi++)
                        if (prop.GetChild(vi) is SyntaxTokenNode vt)
                            texts.Add(vt.Text);
                    source = LilySharp.Core.Svg.Model.InstrumentDefaults.SplitInstrument(texts).Preset;
                    break;
                }
            }
        }
        // A part that NAMES its sound — a preset or a `midiInstrument` — takes the preview timbre
        // from the General MIDI program the .mid gives it, so the preview and the file cannot
        // disagree (the substring guess below read `double-bass` and `piano-bass` as a bass
        // guitar). A part that names none keeps the guess from its name: "flute" sounds
        // flute-ish without any property.
        // An instrument the part changed to in the music sounds as that preset.
        if (SwitchedInstrument(partName) is { } switched
            && LilySharp.Core.Svg.Model.InstrumentDefaults.GetMidiProgram(switched) is int switchedProgram)
            return GeneralMidi.PreviewTimbreFamily(switchedProgram);
        // A chord row that names its sound (ChordRowSettings) takes the preview timbre from it, as a part does.
        if (IsChordRowTrack(partName) && ChordRowProgram(partName) is int rowProgram)
            return GeneralMidi.PreviewTimbreFamily(rowProgram);
        var header = Header(partName);
        if (header.MidiInstrument != null
            || LilySharp.Core.Svg.Model.InstrumentDefaults.GetMidiProgram(header.Preset) != null)
            return GeneralMidi.PreviewTimbreFamily(header.MidiProgram);
        return TimbreFamily(source ?? partName);
    }

    private static int TimbreFamily(string name)
    {
        string s = name.ToLowerInvariant();
        bool Has(params string[] keys) => keys.Any(s.Contains);
        if (Has("flute", "piccolo", "recorder", "fife")) return 1;
        if (Has("clarinet")) return 2;
        if (Has("violin", "viola", "cello", "string", "contrabass", "fiddle")) return 3;
        if (Has("guitar", "banjo", "mandolin", "ukulele", "lute")) return Has("bass") ? 5 : 4;
        if (Has("bass")) return 5;
        if (Has("trumpet", "horn", "trombone", "tuba", "brass", "cornet")) return 6;
        if (Has("organ", "harmonium", "accordion")) return 7;
        // ⚠️ THE REEDS COME BEFORE THE VOICES. These are substring tests read in order,
        // and every saxophone is named after a voice range: 'alto-sax' matched "alto" and
        // played as a CHOIR before this line moved up. The voice test is the general one,
        // so it goes last among the families that can collide with it.
        if (Has("oboe", "bassoon", "sax")) return 2;
        if (Has("voice", "soprano", "alto", "tenor", "bariton", "choir", "vocal", "upper", "lower")) return 8;
        return 0; // piano-ish default
    }

    /// <summary>
    /// The part's SOUNDING shift (semitones) for playback: the octave the clef
    /// carries (treble_8 → −12) plus the resolved <c>transposition</c> (explicit
    /// property &gt; instrument preset &gt; tuning default). A bass sounds an octave
    /// below its bass-clef notation, a guitar an octave below its treble_8, a piccolo
    /// an octave above — so the .mid plays what the instrument really sounds, matching
    /// the tab. Shares the same resolution as the tab's fret shift.
    /// </summary>
    private int PartSoundingShift(string partName) => Header(partName).SoundingShiftSemitones;

    /// <summary>
    /// Everything between the letters a part is written with and the pitch the .mid plays:
    /// the part's <c>transpose</c> (its own option, else the file default, with a
    /// concert-pitch file's instrument shift composed in — the same answer as
    /// <c>PartTranspose.Read(root, name)</c>, from the cached declaration and without the
    /// per-call tree scan), plus the instrument's SOUNDING shift (bass 8vb, guitar treble_8,
    /// piccolo 8va, a clarinet's −2). Both move the played pitch, so the .mid sounds what
    /// the instrument really produces — matching the tab.
    /// </summary>
    /// <remarks>
    /// ⚠️ For a concert-pitch file the two halves CANCEL for a chromatic transposer — an
    /// alto saxophone's <c>c'</c> is printed <c>a'</c> (+9) and sounds <c>c'</c> (−9) — and
    /// the cancellation happens exactly once because the instrument shift enters through
    /// the transpose reader and nowhere else (ConcertPitch's remarks).
    /// </remarks>
    private int PartPlaybackShift(string partName)
    {
        var decl = _partDecls.TryGetValue(partName, out var pd) ? pd : null;
        // The one reader (PartTranspose.Read): its own, the concert-pitch file's instrument
        // shift inside, the file's top-level transpose outside (FileTranspose).
        var transpose = PartTranspose.Read(decl, _fileConcert, _fileShift);
        return (transpose is { } t ? PitchTransposer.IntervalSemitones(t.step, t.alt, t.oct) : 0)
            + _scoreTransposeSemitones + PartSoundingShift(partName) + SwitchedTranspositionDelta(partName);
    }

    // The instrument each part has changed to in the music so far (`instrument piccolo`,
    // docs/eval4-features-design.md §1), by part; a part not in it plays its own. Cleared as
    // each play of a section begins: a change holds to the end of its section, as a `key` and a
    // `clef` written in the music do.
    private readonly Dictionary<string, string> _switchedInstrument = new(StringComparer.Ordinal);

    /// <summary>The instrument <paramref name="partName"/> has changed to, or null.</summary>
    private string? SwitchedInstrument(string partName)
        => _switchedInstrument.TryGetValue(partName, out var preset) ? preset : null;

    /// <summary>What the instrument changed to sounds away from the part's own transposition:
    /// a flute that took the piccolo sounds an octave higher from there (0 with no change).</summary>
    /// <remarks>A part typed at concert pitch sounds its letters whatever plays them: 0.</remarks>
    private int SwitchedTranspositionDelta(string partName)
        => SwitchedInstrument(partName) is { } preset
            && !(ConcertPitch.PartMode(_partDecls.TryGetValue(partName, out var decl) ? decl : null) ?? _fileConcert)
            ? Svg.Model.InstrumentDefaults.GetTransposition(preset) - Header(partName).TranspositionSemitones
            : 0;

    /// <summary>
    /// <c>instrument piccolo</c> in the music: the part sounds the preset from here — its
    /// transposition moves the played pitch and its sound the preview timbre (the program is
    /// the note's, MidiTrack.ProgramOf). Back to the part's own instrument, the change is gone.
    /// </summary>
    private void SwitchInstrument(InstrumentSwitchSyntax change)
    {
        if (_currentPart is not { } part || change.Preset.Length == 0
            || !Svg.Model.InstrumentDefaults.IsKnownInstrument(change.Preset))
            return;
        int before = SwitchedTranspositionDelta(part);
        if (change.Preset == Header(part).Preset)
            _switchedInstrument.Remove(part);
        else
            _switchedInstrument[part] = change.Preset;
        _currentTransposeSemitones += SwitchedTranspositionDelta(part) - before;
        _currentTimbre = PartTimbre(part);
    }

    /// <summary>The part's octave anchor, resolved the way the page resolves it, so a bare
    /// <c>c</c> sounds at the octave it prints.</summary>
    /// <remarks>
    /// <c>octave N</c> &gt; preset &gt; 4 — the clef is not a step (user decision 2026-09-15).
    /// The chain itself lives in <see cref="LilySharp.Core.Svg.Model.InstrumentDefaults.AnchorOctave"/>.
    /// </remarks>
    private (int Relative, int Absolute) PartOctaveAnchors(string partName)
    {
        var header = Header(partName);
        return (header.AnchorOctave, header.AbsoluteBaseOctave);
    }

    /// <summary>What this part's header says about pitch, read once per lookup.</summary>
    private Semantics.PartHeaderDefaults Header(string partName)
        => _partDecls.TryGetValue(partName, out var pd)
            ? Semantics.PartHeaderDefaults.Read(pd)
            : Semantics.PartHeaderDefaults.Empty;

    private void ProcessChildren(SyntaxNode node, MidiTrack track, MidiTrack conductorTrack)
        => ProcessSequence(ChildrenOf(node), track, conductorTrack);

    private static List<SyntaxNode> ChildrenOf(SyntaxNode node)
    {
        var children = new List<SyntaxNode>();
        for (int i = 0; i < node.SlotCount; i++)
        {
            var child = node.GetChild(i);
            if (child != null && child is not SyntaxTokenNode)
                children.Add(child);
        }
        return children;
    }

    /// <summary>A part's own items of <paramref name="section"/> with each <c>time</c> another
    /// part writes at a bar's start put in front of that bar (<see cref="Svg.Collector.SectionMeterPlan"/>,
    /// HANDOFF §2 F-partmeter ⒜): an empty <c>| |</c> bar or a bare <c>R</c> this part writes
    /// there is a bar of the score's meter — they were a bar of the part's own until
    /// 2026-10-06 (Lab sessions/p849/pm). A stream whose bars are not all at its top level
    /// (a repeat, a phrase reference, a voice span) is played as written.</summary>
    private List<SyntaxNode> WithPlannedMeters(string section, SyntaxNode container, List<SyntaxNode> items)
        => _meterPlan.IsEmpty ? items : _meterPlan.WithForeignChanges(section, container, items).ToList();

    /// <summary>
    /// Processes a sibling sequence, expanding symbolic repeats: the span between
    /// a <c>|:</c> and its matching <c>:|</c> is played twice (volta repeat) so
    /// inline <c>|: … :|</c> actually repeats in playback, not just visually.
    /// Each pass restarts from the same relative-octave/duration/dynamic context.
    /// </summary>
    /// <remarks>LILYPOND-REF: scm/music-functions.scm (unfold-repeats); lily/volta-repeat-iterator.cc — repeated music is performed N times.</remarks>
    private void ProcessSequence(List<SyntaxNode> items, MidiTrack track, MidiTrack conductorTrack)
    {
        // An empty `| |` bar has to COST TIME here, or a gap written in one part pulls
        // everything after it a whole bar early against the others. The engraver never had
        // that problem — it walks BARS, so an item-less placeholder still held its slot —
        // and this walk counts DURATIONS, which is why the defect was audible only.
        // MEASURED before the repair (two staves, `c'1 | | e'1` against `c1 | g1 | c1`):
        // the upper part's third bar sounded at tick 1920 where the lower part's did at
        // 3840. Owner's decision 2026-08-28; the engraving half is
        // MeasureBuilder.EmitEmptyMeasure, which fills the same bar with a spacer.
        // ⚠️ THIS IS A SECOND SPELLING OF THE BARE-BARLINE RULE and it is admitted as one:
        // the collector's copy is MeasureBuilder.HandleBarline and the validators' is
        // MeasureModel.Split, and neither is reachable from here (this walk sees a SIBLING
        // LIST, not a measure stream). What keeps the three from drifting is not hope but
        // EmptyMeasureValidatorTests' identity pair — `| |` against the `s1` an author
        // would type by hand — which fails the moment any one of them answers differently.
        // The rule in this walk's terms: a bare `|` CLOSES the bar before it when time has
        // passed since the last boundary; otherwise it opens an EMPTY measure worth one
        // bar of silence. A typed barline (`||`, `:|`, `|.`) decorates a boundary and
        // never opens one.
        // ⚠️ THE SCOPE START COUNTS AS CLAIMED (owner's decision, 2026-08-28). It did not
        // until that day — a `|` opening the sequence found the boundary unclaimed and was
        // absorbed, so `section A { | | | | }` sounded three bars of silence where the page
        // now draws four. The engraving half is MeasureBuilder._confirmableBoundary; the
        // two halves are kept honest by EmptyMeasureValidatorTests' identity pair, which
        // plays `| |` against the `s1` an author would type by hand.
        int boundaryTick = _currentTick;
        bool boundaryClaimed = true;
        // A `|:` OPENING the scope closes nothing, so it leaves no silent bar behind it —
        // the one place `|` and `|:` part company (MeasureBuilder._atScopeStart is twin).
        bool atScopeStart = true;
        bool sawBarLine = false;
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] is BarlineSyntax bar)
            {
                sawBarLine = true;
                // `|:` pairs like a bare `|` (it OPENS the next bar rather than
                // decorating the one behind it), so `… | |: …` is a gap here too —
                // MeasureBuilder.HandleBarline owns the rule.
                bool pairsHere = bar.BarToken.Kind is SyntaxKind.Bar
                    || (bar.BarToken.Kind is SyntaxKind.RepeatStartBar && !atScopeStart);
                atScopeStart = false;
                bool timePassed = _currentTick > boundaryTick;
                // A sign that stands INSIDE a bar (`g a b :| g4 |`, SignCutBars): the bar behind
                // it is the first half of a bar, not a short bar to fill out, and the bar it
                // opens has that half behind it — its own line closes the whole bar.
                bool closesAHalf = _signCuts?.ClosesAFirstHalf(bar) == true;
                var headBehind = _signCuts?.HeadBehind(bar);
                if (_currentTick > _barStart && !closesAHalf)
                    AlignBarLine(track, items, i);
                if (pairsHere && _currentTick <= boundaryTick && boundaryClaimed)
                {
                    // …worth a bar of the meter. Under `time none` a bar has no length but
                    // its music's, and an empty one is as long as the part that writes the bar
                    // makes it: it costs nothing here and the lane is held to the section's
                    // longest. Until 2026-11-13 it cost a bar of the meter before — `vn1 { | }`
                    // beside the cello's cadenza left a bar line two beats into the cadenza
                    // (MidiFile.BarTicks; `lysc review` counted the bar twice, grammar evaluation 3).
                    if (!_bars.SenzaMisura)
                        _currentTick += MeasureTicks();  // the second of a `| |` pair
                }
                // The bar behind this barline is closed (time passed) or was the empty bar
                // just paid for: either way a pending pickup is SPENT and the meter is back
                // in force — the page's MeasureBuilder.ResetPerMeasureState at every measure close.
                // A typed barline on an empty span decorates and closes nothing, so it leaves
                // the pickup pending, as it leaves the bar open on the page.
                if (pairsHere || timePassed)
                    _bars.SpendPartial();
                boundaryTick = _currentTick;
                boundaryClaimed = true;
                // The line between the two halves is no bar line of the count (MidiFile.BarTicks).
                var barTicks = _barTicks;
                if (closesAHalf && headBehind != null)
                    _barTicks = null;
                MarkBarLine(track);
                _barTicks = barTicks;
                if (headBehind is { } head)
                    _barStart = _currentTick - FractionToTicks(head);
                // …and fall through: the repeat spans below key on the repeat barlines,
                // and every other node type still takes its ordinary path.
            }
            // A book that writes its repeats in the music is walked once and played afterwards
            // (PlayedTimeline): here the signs are only noted, each where it stands.
            if (items[i] is BarlineSyntax sign)
                NoteRepeatSign(sign, _currentTick, _currentPart ?? MusicLane);
            else if (items[i] is InlineVoltaSyntax ending)
            {
                _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.EndingStart, Passes: PassSet.Of(ending.Numbers), Lane: _currentPart ?? MusicLane));
                ProcessSequence(ending.Items.ToList(), track, conductorTrack);
                _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.EndingEnd, Lane: _currentPart ?? MusicLane));
                continue;
            }
            else if (items[i] is NavigationMarkSyntax nav)
            {
                _timeline.Add(new RepeatSign(_currentTick, RepeatSignKind.Navigation, Navigation: nav.MarkType, Lane: _currentPart ?? MusicLane));
                continue;
            }
            // NO SIGN IS UNFOLDED HERE: this walk sees one section's music, and a '|:' opened in
            // one section pairs with a ':|' in another (three books of the author's library spell
            // that). The music is laid out once, the signs noted where they stand (just above), and
            // the piece unfolded on the score's timeline (PlayFormAsPrinted, Midi.PlayedTimeline).
            // A percent mark in its repeat sounds the bars once more (ProcessPercentRepeat).
            if (items[i] is PercentMarkSyntax { Parent: PercentRepeatSyntax or BeatRepeatSyntax } mark && _percentFrames.Count > 0)
            {
                ReplayPercentBody(track, conductorTrack, mark);
                continue;
            }
            _spanClosedAt = -1;
            ProcessNode(items[i], track, conductorTrack);
            // A voice span whose first voice ended on a bar line: that bar line is this
            // stream's, so one written after the span is the second of a pair (_spanClosedAt).
            // (The span itself, not a phrase that ends in one: a phrase's exit is confirmed.)
            if (items[i] is ParallelExpressionSyntax && _spanClosedAt == _currentTick)
            {
                boundaryTick = _currentTick;
                boundaryClaimed = true;
                sawBarLine = true;
            }
        }
        // The bar line this sequence ended on, for the voice span it may be the first voice of
        // (ProcessNode's ParallelExpressionSyntax arm): none when music followed its last one.
        _sequenceClosedAt = sawBarLine && boundaryTick == _currentTick ? _currentTick : -1;
    }

    // Where the sequence walked last ended on a bar line of its own, or -1; and where a voice
    // span's FIRST voice did, when that is the span's end. The page reads a span's first voice
    // as the staff's own stream (MeasureModel.IsInsideNonLeadVoice; MeasureBuilder.
    // _confirmableBoundary): `voice { c'1 | } { e'1 | } | d'1 |` has written its `|` twice, and
    // the second is an EMPTY bar there. This walk gave each voice a sequence of its own, whose
    // bar line the sequence around it never saw — it found time passed and closed the bar again.
    // MEASURED 2026-11-12 (Lab sessions/p1226/md/eval2/left2, beside `c1 | d1 | e1 | f1 |`):
    // the page drew c'/e', an empty bar, d' in bar 3; the d' sounded at tick 1920, the other
    // part's bar 3 at 3840 — a bar early from there on. LILYSHARP-OWN. ⚠️ Not a drum chart: the
    // bar line after one confirms the bar its lines closed (MeasureModel.ChartExitMarker), and
    // that is what this walk already played.
    private int _sequenceClosedAt = -1;
    private int _spanClosedAt = -1;

    /// <summary>The percent repeats being played, innermost last: each one's bars and the
    /// frame they opened in (<see cref="ProcessPercentRepeat"/>).</summary>
    private readonly Stack<(List<SyntaxNode> Body, Dictionary<int, int> Ordinals,
        (int Octave, int NoteName, Fraction Duration) Frame)> _percentFrames = new();

    /// <summary>
    /// A percent repeat: its children walked in order as one sequence — the bars, their bar
    /// line, then each mark sounding the bars once more (<see cref="ReplayPercentBody"/>) with
    /// the bar lines between the marks. The page draws the bars once and a sign for each
    /// repetition, so every repetition sounds that one copy: the source ordinals and the
    /// pitch frame restart where the bars began, as they do for <see cref="ProcessRepeat"/>.
    /// </summary>
    private void ProcessPercentRepeat(PercentRepeatSyntax percent, MidiTrack track, MidiTrack conductorTrack)
    {
        _percentFrames.Push((percent.BodyItems.ToList(), new Dictionary<int, int>(_sourceOrdinals),
            (_currentOctave, _currentNoteName, _defaultDuration)));
        try
        {
            ProcessSequence(percent.ChildNodes().ToList(), track, conductorTrack);
        }
        finally
        {
            _percentFrames.Pop();
        }
    }

    /// <summary>
    /// A beat repeat, <c>{ … } % % %</c>: the figure, then each mark sounding it once more
    /// (<see cref="ReplayPercentBody"/>) — as a percent repeat's marks sound its bars, from the
    /// frame the figure opened in (docs/percent-repeat-design.md §5).
    /// </summary>
    private void ProcessBeatRepeat(BeatRepeatSyntax beat, MidiTrack track, MidiTrack conductorTrack)
    {
        var figure = beat.Figure.Items.ToList();
        _percentFrames.Push((figure, new Dictionary<int, int>(_sourceOrdinals),
            (_currentOctave, _currentNoteName, _defaultDuration)));
        try
        {
            ProcessSequence([.. figure, .. beat.Marks], track, conductorTrack);
        }
        finally
        {
            _percentFrames.Pop();
        }
    }

    /// <summary>How deep the walk is in a percent repeat's repetition (<see cref="ReplayPercentBody"/>).</summary>
    private int _percentRepeating;

    private void ReplayPercentBody(MidiTrack track, MidiTrack conductorTrack, PercentMarkSyntax mark)
    {
        var (body, ordinals, frame) = _percentFrames.Peek();
        // The mark's own printed copy, counted as a note's is (a section printed twice prints the
        // mark twice); the body's ordinals restart for the replay, the mark's count kept.
        int markPos = mark.Span.Start;
        int markOrdinal = _sourceOrdinals.GetValueOrDefault(markPos);
        var restored = new Dictionary<int, int>(ordinals);
        // (every mark of the repeat keeps its count across the others' replays)
        foreach (var other in mark.Parent!.ChildNodes().OfType<PercentMarkSyntax>())
            if (_sourceOrdinals.TryGetValue(other.Span.Start, out int k))
                restored[other.Span.Start] = k;
        restored[markPos] = markOrdinal + 1;
        _sourceOrdinals = restored;
        (_currentOctave, _currentNoteName, _defaultDuration) = frame;
        int start = _currentTick, first = track.Notes.Count, firstRest = track.TextMarks.Count;
        // None of the bars' dynamics sound again (Strike), nor do their hairpins start or end
        // again: the page prints the sign and no dynamic there, and a crescendo runs on through
        // it (owner's decision 2026-11-15). MEASURED before (2026-11-17, Lab sessions/p1290/pctxml/q2):
        // `c''4@p d'' e''@cresc f'' | % | g''1@f` played the repeated bar 78 82, then 70 — the
        // crescendo started again from its p on the third beat — then 82 and f.
        _percentRepeating++;
        try
        {
            ProcessSequence(body, track, conductorTrack);
        }
        finally
        {
            _percentRepeating--;
        }
        for (int i = first; i < track.Notes.Count; i++)
            if (track.Notes[i].Swell != 0 || track.Notes[i].SwellEnds)
                track.Notes[i] = track.Notes[i] with { Swell = 0, SwellEnds = false };
        // The bars' rests are not lit again: the mark is, for the whole of them (its lights).
        track.TextMarks.RemoveRange(firstRest, track.TextMarks.Count - firstRest);
        // Each note the mark sounds carries it (MidiNote.Percent): the preview lights the mark, not
        // the bars' notes it was played from.
        int length = _currentTick - start;
        for (int i = first; i < track.Notes.Count; i++)
        {
            var n = track.Notes[i];
            if (n.Percent == null)
                track.Notes[i] = n with { Percent = new PercentCopy(markPos, markOrdinal, n.StartTick - start, length) };
        }
    }

    /// <summary>Opens a lane's bar grid at the current tick: its first bar is held to
    /// <paramref name="firstBarTicks"/> when the parts disagree about it, to the pickup when
    /// one is declared, and otherwise left alone — a lane may open mid-bar (a bar the section
    /// boundary splits) or on a bare anacrusis, and nothing here can tell which.</summary>
    private void OpenBarGrid(MidiTrack track, int? firstBarTicks)
    {
        _barStart = _currentTick;
        _barNotes = track.Notes.Count;
        _firstBarTicks = firstBarTicks;
        _barKnown = firstBarTicks != null;
        _barFlows = false;
    }

    /// <summary>A lane's music has ended: the span after its last bar line is held to the bar
    /// it opened, as the page holds it — cut when it overfills, never filled out (it may be the
    /// first half of a bar the next section completes).</summary>
    private void CloseLane(MidiTrack track)
    {
        if (_currentTick > _barStart)
            AlignBarLine(track, null, -1);
    }

    /// <summary>
    /// <see cref="CloseLane"/> for a part's play of a section (<paramref name="voice"/>, what its
    /// padding is counted for): a bar the part left OPEN — music after its last bar line, as a bar
    /// being written is — is a whole bar, silent after its music, where the section has bars past
    /// it (the padding follows) or the next play does not open with a pickup to complete it — as
    /// the page closes it (MeasureCollector.CloseOpenBar). A bar its `|` closed short stays short
    /// (the bar line is the bar). Owner's report 2026-11-17 (Lab sessions/p1290/mylife): `… | g1 |
    /// d,4` with no `|` under eight bars of chords ran the section to 7¼ bars, and every later
    /// section sounded a bar and three beats early.
    /// </summary>
    /// <remarks>
    /// The whole bar so closed stands its bar line (<see cref="MidiFile.BarTicks"/>), as the page
    /// draws one there. Until 2026-11-25 none stood: a chord row's bar lines stand only past the
    /// music written (<see cref="RowsAndLanesEnd"/>), and the written `|` that the lane would
    /// have marked was not there. One bar line short, every later note was numbered a bar less
    /// (<see cref="MidiNote.PrintedBar"/>), and the preview's A-B repeat on bar 57 sounded bar
    /// 58. Owner's report (今宵の月のように, Lab sessions/p1382): a bass line ending `… | a, d`.
    /// </remarks>
    private void CloseLaneOf(MidiTrack track, SyntaxNode voice)
    {
        // (A pickup still pending — `section P { partial 2 }` whose body is `r8` — is the next
        // section's to fill, as the page leaves it: only the padding closes it.)
        if (_currentTick > _barStart && !_bars.SenzaMisura
            && ((!_nextPlayCompletesTheBar && _bars.Partial == null) || PaddingTicks(voice) > 0))
        {
            bool known = _barKnown || _bars.Partial != null;
            int length = known && _bars.Partial == null && _firstBarTicks is { } first ? first : MeasureTicks();
            if (length > 0 && _currentTick <= _barStart + length)
            {
                _currentTick = _barStart + length;
                MarkBarLine(track);
            }
        }
        CloseLane(track);
    }

    // The bar lines' ticks of the file being exported (MidiFile.BarTicks).
    private SortedSet<int>? _barTicks;

    // The sections' starting ticks of the file being exported (MidiFile.SectionStarts).
    private SortedDictionary<int, string>? _sectionStarts;

    // The keys' starting ticks of the file being exported (MidiFile.KeyStarts), and the one
    // place that writes them: the scale in force from here on, as it sounds.
    private SortedDictionary<int, int>? _keyStarts;
    private void NoteKey() => NoteKey(_keySharps);
    private void NoteKey(int sharps)
    {
        if (_keyStarts != null)
            _keyStarts[_currentTick] = (((sharps * 7 + _fileShiftSemitones + _scoreTransposeSemitones) % 12) + 12) % 12;
    }

    /// <summary>A bar line at the current tick: the next bar opens here.</summary>
    // The bars a sign in the music cuts, in a book that writes its repeats there (null otherwise).
    private SignCutBars? _signCuts;

    private void MarkBarLine(MidiTrack track)
    {
        _barTicks?.Add(_currentTick);
        _barStart = _currentTick;
        _barNotes = track.Notes.Count;
        _firstBarTicks = null;
        _barKnown = true;
        _barFlows = false;
    }

    /// <summary>
    /// Closes a bar whose length is wrong at its bar line, so the bars after it start where
    /// the other parts' do. The span since the last bar line is the bar it opened (the meter,
    /// a pickup, or the first bar the parts settle on) — plus the bars a left-out bar line
    /// would have made, by <see cref="Semantics.WrittenBar"/>, the rule the page reads it by:
    /// short of that it is filled with silence, past it it is cut there (a note sounding
    /// across the end is shortened, one starting past it is not played, as the page does
    /// not draw it). The page puts bar N under bar N of every part — it walks bars, this
    /// walk counts durations.
    /// </summary>
    /// <remarks>
    /// A span of whole bars (a multi-bar rest, an unfolded repeat with no bar line between its
    /// turns) is left as it is. Only a bar that opened on a bar line (or a declared pickup) is
    /// filled out when short; one that did not (a lane's first, which may be a pickup or the
    /// rest of a bar the section boundary split) is only cut when it overfills the meter, as
    /// the page cuts it. <paramref name="items"/> null is a lane's end — the music after its
    /// last bar line, which the page holds to the same rule: cut, never filled out.
    /// A short bar with nothing sounding after it in <paramref name="items"/> is left short
    /// too: it is the first half of a bar the section boundary splits, written with a bar
    /// line (`… a,, a,, | break` before a section opening with the other two beats — the
    /// owner's Disco Inferno; MeasureValidator's splitByBoundary), and the section's end is
    /// the longest lane's anyway.
    /// </remarks>
    private void AlignBarLine(MidiTrack track, List<SyntaxNode>? items, int barLine)
    {
        if (_bars.SenzaMisura)
            return;
        bool known = _barKnown || _bars.Partial != null;
        int length = known && _bars.Partial == null && _firstBarTicks is { } first ? first : MeasureTicks();
        if (length <= 0)
            return;
        // The bars after the first are the meter's, whatever the first was (a pickup).
        int meter = FractionToTicks(_bars.MeterLength);
        int elapsed = _currentTick - _barStart;
        // A bar that flows (_barFlows), or bars with a bar line left out (LYS2017), are as many
        // bars as their beats fill, the last one filled out; they are never cut. Any other span
        // is the one bar it opened.
        bool fills = _barFlows || Semantics.WrittenBar.MissingBarLines(elapsed, length, meter) > 0;
        int more = !fills || meter <= 0 || elapsed <= length ? 0 : (elapsed - length + meter - 1) / meter;
        int end = _barStart + length + more * meter;
        // The bars a span with its bar lines left out fills (LYS2017) have their bar lines, as the
        // page draws them: the metronome accents each, and a recording lined up bar by bar
        // (timeWarp counts the accents) gives each one of its bars. MEASURED before (owner's report
        // 2026-11-17, MissingBarLineBeatsTests): `e'1 e'` stood one bar line for its two bars —
        // eight beats laid over one bar of the recording, the metronome at twice the tempo. Closing
        // a lane (no written bar line after the span) stands the last one too.
        if (fills && more > 0 && _barTicks != null && !_barFlows)
        {
            for (int t = _barStart + length; t < end; t += meter)
                _barTicks.Add(t);
            if (items == null)
                _barTicks.Add(end);
        }
        if (_currentTick == end || fills && _currentTick > end)
            return;
        if (_currentTick < end)
        {
            if (!known || items == null)
                return;
            for (int k = barLine + 1; k < items.Count; k++)
                if (items[k] is not (BarlineSyntax or BreakSyntax or LyricsBlockSyntax))
                {
                    _currentTick = end;
                    break;
                }
            return;
        }
        for (int i = _barNotes; i < track.Notes.Count; i++)
        {
            var n = track.Notes[i];
            if (n.DurationTicks <= 0)
                continue;
            if (n.StartTick >= end)
                track.Notes[i] = n with { DurationTicks = DroppedNote };
            else if (n.StartTick + n.DurationTicks > end)
                track.Notes[i] = n with { DurationTicks = end - n.StartTick };
        }
        _currentTick = end;
    }

    /// <summary>
    /// The first-bar length each lane of a section is held to, by the lane's key, when the
    /// lanes disagree about it (an empty map when they agree, or there is one lane): the
    /// meter when any lane fills it, else the longest that does not overfill it, else the
    /// meter. Lanes that agree are a pickup or a bar the boundary splits — the same for
    /// every part, so nothing to re-sync.
    /// </summary>
    private Dictionary<T, int> FirstBarTargets<T>(IEnumerable<(T Key, SyntaxNode Scope)> lanes) where T : notnull
    {
        var targets = new Dictionary<T, int>();
        if (_bars.Partial != null || _bars.SenzaMisura)
            return targets;
        var meter = _bars.MeterLength;
        var firsts = new List<(T Key, Fraction Duration)>();
        foreach (var (key, scope) in lanes)
        {
            var bars = Semantics.MeasureModel.Split(scope, _phraseBodies!, meter);
            if (bars.Count > 0 && !bars[0].IsEmpty && bars[0].Duration != Fraction.Zero)
                firsts.Add((key, bars[0].Duration));
        }
        if (firsts.Count < 2 || firsts.All(f => f.Duration == firsts[0].Duration))
            return targets;
        var target = firsts.Any(f => f.Duration == meter) ? meter
            : firsts.Where(f => f.Duration < meter).Select(f => f.Duration).DefaultIfEmpty(meter).Max();
        foreach (var (key, _) in firsts)
            targets[key] = FractionToTicks(target);
        return targets;
    }

    /// <summary>One measure of the meter in force, in ticks — what an empty <c>| |</c> bar
    /// costs. The same length <c>MeasureBuilder.EmitEmptyMeasure</c> gives that bar's
    /// spacer, so the two walks agree on what the gap is worth — and, as there, a pending
    /// <c>partial</c> IS the meter in force: the empty pickup <c>partial 4 |</c> is worth
    /// the one beat the page draws, not the whole bar it drew nothing of.</summary>
    private int MeasureTicks()
        => FractionToTicks(_bars.BarLength);

    /// <summary>
    /// Calculates the MIDI pitch using LilyPond's relative octave algorithm.
    /// Finds the closest octave to the previous note, then applies explicit octave modifiers.
    /// </summary>
    private int CalculateRelativeMidiPitch(PitchSyntax pitch)
    {
        int noteName = GetNoteName(pitch.BaseName);

        // Absolute mode: '/, are offsets from a fixed C4 anchor (bare c = C4),
        // stateless. Relative mode (default): closest-octave rule + '/, offset,
        // shared with the collector and the MusicXML exporter (RelativeOctave is
        // the single source of truth). Matches MeasureCollector exactly.
        int targetOctave = _octaveAbsolute
            ? _partAbsoluteBase + pitch.OctaveOffset
            : RelativeOctave.Resolve(
                _currentNoteName, _currentOctave, noteName, pitch.OctaveOffset);

        // Update current state for next note
        _currentNoteName = noteName;
        _currentOctave = targetOctave;

        // Calculate MIDI pitch (shared step→MIDI formula), then diatonic shift +
        // transpose + clamp (WrittenToMidi).
        return WrittenToMidi(
            RelativeOctave.StepIndex(pitch.BaseName), pitch.AccidentalOffset, targetOctave);
    }

    /// <summary>
    /// The sounding shift, in semitones, that moves a movable phrase from the
    /// score's home key to the current ambient key (nearest octave). 0 when there
    /// is nothing to do — ambient equals home, or either key is custom/atonal.
    /// </summary>
    private int PhraseTransposeSemitones()
    {
        if (!_homeTonic.Valid || !_ambientTonic.Valid)
            return 0;
        var target = PitchTransposer.MovableInterval(
            _homeTonic.Step, _homeTonic.Alter, _ambientTonic.Step, _ambientTonic.Alter);
        return target is { } t
            ? PitchTransposer.IntervalSemitones(t.step, t.alt, t.oct)
            : 0;
    }

    /// <summary>
    /// Gets the note name index (c=0, d=1, e=2, f=3, g=4, a=5, b=6).
    /// </summary>
    private static int GetNoteName(char baseName) => RelativeOctave.StepIndex(baseName);

    /// <summary>
    /// Plays an arpeggio (<c>&lt;&lt; c e g &gt;&gt;</c>) — a written-out broken chord — as
    /// SEQUENTIAL notes that EQUALLY SUBDIVIDE the group's total (an auto-tuplet when the
    /// share is not a plain note value: 3 in a beat = a triplet, 5 = a quintuplet). The
    /// octaves anchor to the first pitched member (the chord rule) and scale degrees
    /// (<c>&lt;&lt; c 3 5 &gt;&gt;</c>) resolve against the root and the key.
    /// </summary>
    private void ProcessArpeggio(ArpeggioSyntax arpeggio, MidiTrack track, MidiTrack conductorTrack)
    {
        // Bare pitches, degrees, chords and/or rests, with shares — a diagram(…) member spread
        // into its notes (the page's MeasureCollector.ProcessArpeggio).
        var members = Music.ArpeggioSpread.Of(arpeggio, ShapeNotesOf);
        if (members.Count == 0)
            return;

        // The group occupies its total (trailing `>>N`, or the inherited running duration);
        // its members split that into shares (one each, plus one per spaced dot). Push the
        // auto-tuplet so every played duration scales like `tuplet num/base { … }`, and
        // force each member's length — its shares of the unit — via _defaultDuration. A
        // member's parts (ArpeggioSubdivision.SpellShares) are ONE sounding note here.
        Fraction total = arpeggio.TotalDuration?.ToFraction() ?? _defaultDuration;
        var sub = ArpeggioSubdivision.Compute(Music.ArpeggioSpread.ShareCount(members), total);
        if (sub.HasTuplet)
            _tupletStack.Push((sub.TupletNum, sub.TupletBase));
        var savedDefault = _defaultDuration;
        // Octave marks after '>>' shift the whole group (like a chord's '<c e g>,'): applied
        // to the ROOT, inherited by the stacked members / degrees via the anchor octave.
        int groupOctave = arpeggio.OctaveOffset;

        // A dynamic on the group (`<< c e g >>@f`) takes effect at its start,
        // exactly as if written on the first member (running state thereafter).
        foreach (var a in arpeggio.Articulations)
            if (a is DynamicSyntax { Level: not DynamicLevel.None } dyn)
                Hold(dyn);

        // The ROOT is the first PITCHED member (leading rests just advance time); it
        // resolves relatively and anchors the group. Every later PITCHED member STACKS
        // above it — the same octave placement as a `<c e g>` chord member, so the pitches
        // are order-independent — while rests keep the normal frame. Absolute mode makes
        // each stacked member's octave = anchor + (step >= root ? 0 : 1) + its own '/, marks.
        bool savedAbsolute = _octaveAbsolute;
        // ⚠️ The ABSOLUTE base, because the stacking below switches absolute mode ON and
        // spells each member's octave itself. The relative seed is untouched.
        int savedAnchor = _partAbsoluteBase;
        // The incoming frame, for a group with no pitched member (see the end).
        int frameNameIn = _currentNoteName, frameOctaveIn = _currentOctave;
        bool rootSet = false;
        int anchorOctave = 0;
        int rootStep = 0;
        foreach (var ((member, shares, _, _, _, _), spreadNote) in members)
        {
            _defaultDuration = sub.MemberDisplay * new Fraction(shares);
            if (member is ScaleDegreeSyntax degree)
            {
                // Degrees anchor on the root — or, before any pitched member, on the
                // KEY TONIC (like an omitted-root degree chord), which then becomes
                // the group's anchor and outgoing reference. A custom/atonal key has
                // no tonic, so fall back to C.
                if (!rootSet)
                {
                    rootSet = true;
                    rootStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
                    anchorOctave = RelativeOctave.Resolve(_currentNoteName, _currentOctave, rootStep, 0) + groupOctave;
                }
                EmitArpeggioMidiDegree(degree, track, rootStep, anchorOctave);
                continue;
            }

            char? letter = RelativeOctave.FirstPitchLetter(member);
            // The group octave shift applies to the ROOT member only; the stacked members
            // inherit it via the anchor octave the shifted root sets.
            bool isRoot = !rootSet && letter is not null;
            // Under `octave absolute` nothing stacks — every member is where it is written, and
            // the marks after '>>' move each (MeasureCollector.MusicWalk ProcessArpeggio;
            // grammar evaluation 4, 2026-11-13).
            if (rootSet && letter is { } l && !savedAbsolute)
            {
                _octaveAbsolute = true;
                _partAbsoluteBase = anchorOctave + (RelativeOctave.StepIndex(l) >= rootStep ? 0 : 1);
            }
            else
            {
                _octaveAbsolute = savedAbsolute; // the root, and any rest
            }
            if (member is PitchSyntax pitch)
                EmitArpeggioMidiPitch(pitch, track, isRoot || (savedAbsolute && spreadNote is null) ? groupOctave : 0);
            else if (member is ChordSyntax chord)
            {
                // A spread note plays as its diagram(…) item narrowed to that note (the page's rule).
                _spreadNote = spreadNote is { } sn ? (chord.Green, sn) : null;
                ProcessChord(chord, track, isRoot || (savedAbsolute && spreadNote is null) ? groupOctave : 0);
                _spreadNote = null;
            }
            else
                ProcessNode(member, track, conductorTrack); // rest
            if (!rootSet && spreadNote is { } rootNote)
            {
                rootSet = true;
                anchorOctave = rootNote.Octave;
                rootStep = rootNote.Step;
            }
            else if (!rootSet && letter is { } rl)
            {
                rootSet = true;
                anchorOctave = _currentOctave;
                rootStep = RelativeOctave.StepIndex(rl);
            }
        }
        _octaveAbsolute = savedAbsolute;
        _partAbsoluteBase = savedAnchor;
        if (sub.HasTuplet)
            _tupletStack.Pop();
        // Acts like one note: a trailing `>>N` carries N as the running duration; an inherited
        // total leaves it unchanged.
        _defaultDuration = arpeggio.TotalDuration?.ToFraction() ?? savedDefault;
        // THE GROUP WRITES THE FRAME the way a chord does (user decision, 2026-09-27): the
        // next note is relative to the group's ANCHOR, the root's bare letter (or the tonic)
        // plus the marks after '>>'; a group of rests hands the incoming frame on, shifted
        // by the marks (MeasureCollector.MusicWalk ProcessArpeggio).
        bool anchored = rootSet && !savedAbsolute;
        _currentOctave = anchored ? anchorOctave : frameOctaveIn + groupOctave;
        _currentNoteName = anchored ? rootStep : frameNameIn;
    }

    /// <summary>Play one bare arpeggio pitch at the forced member duration, resolved through
    /// the octave frame the caller set up (root relative, later members stacked absolute).
    /// <paramref name="octaveShift"/> is the group-level octave mark, applied to the root (0
    /// for stacked members, which inherit it via the anchor).</summary>
    private void EmitArpeggioMidiPitch(PitchSyntax pitch, MidiTrack track, int octaveShift)
    {
        // Stacked members arrive in forced-absolute mode (plain path). The ROOT, in
        // relative mode, is read as a single note — nearest, then its own '/, marks —
        // and where it sounds is the anchor the group stacks on and propagates (session 914).
        int midiPitch;
        if (_octaveAbsolute)
        {
            midiPitch = CalculateRelativeMidiPitch(pitch) + octaveShift * 12;
            _currentOctave += octaveShift; // so the anchor octave carries the group shift
        }
        else
        {
            int step = GetNoteName(pitch.BaseName);
            int anchor = RelativeOctave.Resolve(_currentNoteName, _currentOctave, step, 0)
                + pitch.OctaveOffset + octaveShift;
            midiPitch = WrittenToMidi(step, pitch.AccidentalOffset, anchor);
            _currentNoteName = step;
            _currentOctave = anchor;
        }
        // The member's own dynamic and scripts, read as a note's are (ProcessNote).
        int velocity = Standing();
        int durationPercent = 100;
        foreach (var child in pitch.Articulations)
        {
            switch (child)
            {
                case DynamicSyntax { Level: not DynamicLevel.None } dynamic:
                    velocity = Strike(dynamic);
                    break;
                case ArticulationSyntax articulation:
                    (velocity, durationPercent) = ApplyArticulationType(articulation.Type, velocity, durationPercent);
                    break;
            }
        }
        (velocity, durationPercent) = ApplyRunMarks(pitch, velocity, durationPercent);
        int ticks = ClockTicks(_defaultDuration);
        int actualTicks = Math.Max(1, ticks * durationPercent / 100);
        NoteHold(pitch, ticks, durationPercent);
        track.Notes.Add(new MidiNote(track.Channel, SoundKey(midiPitch, pitch.SourceStart), velocity,
            _currentTick, actualTicks, pitch.SourceStart, QuarterBend: pitch.QuarterOffset,
            SourceOrdinal: NextOrdinal(pitch.SourceStart), Timbre: _currentTimbre, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
        // The last member is what a '~' after '>>' ties on from (OpenTieTargets).
        CloseOnset(track, [track.Notes.Count - 1], false);
        _currentTick += ticks;
    }

    /// <summary>Play one scale-degree arpeggio member, stacked on the group's anchor (the
    /// root, or the key tonic when no pitched member precedes — the caller resolves it) by
    /// diatonic steps in the key, then transposed like a pitch.</summary>
    private void EmitArpeggioMidiDegree(ScaleDegreeSyntax degree, MidiTrack track, int rootStep, int anchorOctave)
    {
        var (step, alter, octave) = ChordDegrees.Resolve(
            rootStep, anchorOctave, degree.Number, degree.Alteration, degree.OctaveOffset, _keySharps);
        int midiPitch = WrittenToMidi(step, alter, octave);
        int ticks = ClockTicks(_defaultDuration);
        track.Notes.Add(new MidiNote(track.Channel, SoundKey(midiPitch, degree.SourceStart), _velocity,
            _currentTick, ticks, degree.SourceStart,
            SourceOrdinal: NextOrdinal(degree.SourceStart), Timbre: _currentTimbre, Part: _currentPart));
        CloseOnset(track, [track.Notes.Count - 1], false); // see EmitArpeggioMidiPitch
        _currentTick += ticks;
    }


    private void ProcessNote(NoteSyntax note, MidiTrack track)
    {
        int midiPitch = CalculateRelativeMidiPitch(note.Pitch);

        var duration = GetDuration(note.Duration);
        int durationTicks = ClockTicks(duration);
        durationTicks -= ConsumeGraceSteal(durationTicks); // grace notes steal from this note

        // `a4@rest` is a REST that takes its staff position from a written pitch, so it is
        // SILENT — MeasureCollector.CreatePitchedRestItem's remark says "must not sound in
        // MIDI", and until 2026-08-17 it did: the probe `a'4@rest c'4 r4 g'4@rest` played 3
        // note-ons against the control's 1. It leaves here rather than earlier because the
        // two lines above are exactly what it must still do — move the relative-octave frame
        // on (CalculateRelativeMidiPitch) and carry the duration to the next item — which is
        // the whole of what the note it replaces contributes.
        if (Semantics.PitchedRest.Is(note))
        {
            SetTiePending(false); // like any rest: a tie cannot span it
            _currentTick += durationTicks;
            return;
        }

        // Process articulations and dynamics
        int velocity = Standing();
        int durationPercent = 100;

        foreach (var child in note.Articulations)
        {
            switch (child)
            {
                // A spanner (@cresc/@decresc/@dim) is a DynamicSyntax with no level; letting
                // it through set velocity 0 and silenced the rest of the part (fantasia.lys L65).
                case DynamicSyntax { Level: not DynamicLevel.None } dynamic:
                    velocity = Strike(dynamic);
                    break;

                case ArticulationSyntax articulation:
                    (velocity, durationPercent) = ApplyArticulationType(articulation.Type, velocity, durationPercent);
                    break;
            }
        }

        // A sounding note keeps at least one tick: if a short value times a
        // duration-shortening articulation (e.g. staccato) rounds to 0, its NoteOff
        // would land on the same tick as its NoteOn and — because NoteOff sorts before
        // NoteOn — be emitted first, leaving a stuck note.
        (velocity, durationPercent) = ApplyRunMarks(note, velocity, durationPercent);
        int actualDuration = Math.Max(1, durationTicks * durationPercent / 100);
        NoteHold(note, durationTicks, durationPercent);

        bool startsTie = note.Articulations.OfType<TieSyntax>().Any();
        // ⚠️ Pinned to the range BEFORE the tie is matched: the notes already in the track
        // hold sounding keys, so comparing a written 134 against a stored 127 would refuse
        // to merge a tie the page draws.
        // A natural harmonic at a fret, `e,4@harmonic(12)` (owner-approved 2026-11-13, grammar
        // evaluation 3): the note written is the open string and what sounds is its partial —
        // the page's reading (MeasureCollector.CreateNoteItem), from the one table.
        int harmonicSemitones = Music.Harmonics.NaturalSemitones(Music.Harmonics.FretOn(note));
        midiPitch = SoundKey(midiPitch + harmonicSemitones, note.SourceStart);

        // What a following bare duration copies (same contract as
        // _resolvedChordNotes): the SOUNDING key, resolved by this walk — of the note
        // written, so a bare duration after a harmonic is the open string, as on the page.
        _resolvedNoteSound[note] = (midiPitch - harmonicSemitones, note.Pitch.QuarterOffset);

        // If the previous onset tied into this one (same pitch on the same track),
        // extend that note instead of emitting a new note-on/off pair.
        var targets = OpenTieTargets(track);
        int tiedInto = ExtendTied(track, targets, midiPitch, durationTicks, note.Pitch.QuarterOffset);
        if (tiedInto >= 0)
        {
            MarkForSinger(track, [tiedInto], note.Articulations);
            CloseOnset(track, [tiedInto], startsTie); // continue a tie chain (c~ c~ c)
            _currentTick += durationTicks;
            return;
        }

        track.Notes.Add(new MidiNote(track.Channel, midiPitch, velocity,
            _currentTick, actualDuration, note.SourceStart,
            QuarterBend: note.Pitch.QuarterOffset,
            SourceOrdinal: NextOrdinal(note.SourceStart), Timbre: _currentTimbre, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
        int sounded = track.Notes.Count - 1;
        MarkForSinger(track, [sounded], note.Articulations);
        CloseOnset(track, [sounded], startsTie);
        Restrike(track, [sounded], sounded, note.Tremolo, duration, _currentTick, durationTicks, durationPercent);
        _currentTick += durationTicks;
    }

    /// <summary>A drum note in parentheses is a GHOST NOTE — the snare's soft stroke between
    /// the beats — and is struck softly (owner's decision 2026-11-26, docs/drum-steps-design.md
    /// §2: <c>sn16@parenthesize</c> and a steps chart's <c>g</c> play the same). A pitched note
    /// in parentheses is an editor's note and plays as written.</summary>
    private static bool IsGhost(DrumNoteSyntax drum)
        => drum.Articulations.Any(a => a is ArticulationSyntax { Name: "parenthesize" });

    /// <summary>A ghost note's velocity: two fifths of the stroke it would have been (an mf
    /// stroke's 90 or so becomes 36), never silent.</summary>
    private static int GhostVelocity(int velocity) => Math.Max(1, velocity * 2 / 5);

    /// <summary>Drum note → GM percussion: channel 10 (0-based 9), pitch =
    /// the drum's GM key, duration/velocity semantics as pitched notes.
    /// Timbre 9 selects the preview's noise-based drum patch.</summary>
    private void ProcessDrumNote(DrumNoteSyntax drum, MidiTrack track)
    {
        SetTiePending(false); // drums do not tie
        var info = DrumOverrides.Resolve(_drumOverrides, drum.DrumName);
        var duration = GetDuration(drum.Duration);
        int durationTicks = ClockTicks(duration);
        durationTicks -= ConsumeGraceSteal(durationTicks);

        int velocity = Standing();
        int durationPercent = 100;
        foreach (var child in drum.Articulations)
        {
            switch (child)
            {
                case DynamicSyntax { Level: not DynamicLevel.None } dynamic:
                    velocity = Strike(dynamic);
                    break;
                case ArticulationSyntax articulation:
                    (velocity, durationPercent) = ApplyArticulationType(articulation.Type, velocity, durationPercent);
                    break;
            }
        }

        (velocity, durationPercent) = ApplyRunMarks(drum, velocity, durationPercent);
        if (IsGhost(drum))
            velocity = GhostVelocity(velocity);
        int actualDuration = Math.Max(1, durationTicks * durationPercent / 100);
        NoteHold(drum, durationTicks, durationPercent);
        track.Notes.Add(new MidiNote(9, info.GmKey, velocity, _currentTick, actualDuration,
            drum.SourceStart, SourceOrdinal: NextOrdinal(drum.SourceStart), Timbre: 9, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
        // A drum's hairpin is played as any part's (SwellInstruments reads the mark off the
        // note). Until 2026-11-19 no drum note carried it, and `sn4@p@cresc sn sn sn@f` struck
        // 70 70 70 95 where a pitched part's four notes go 70 78 87 95 (MEASURED, Lab
        // sessions/p1318/mid/p3.lys against p1.lys).
        int hit = track.Notes.Count - 1;
        MarkForSinger(track, [hit], drum.Articulations);
        CloseOnset(track, [hit], startsTie: false);
        // `sn2:32`: a roll, its strokes struck (Restrike).
        Restrike(track, [hit], hit, drum.Tremolo, duration, _currentTick, durationTicks, durationPercent);
        _currentTick += durationTicks;
    }

    private void ProcessRest(RestSyntax rest, MidiTrack? conductorTrack = null, MidiTrack? track = null)
    {
        // Where it stands and how long it lasts, for the editor to light it while it lasts
        // (MidiTrack.TextMarks; owner's request 2026-11-17) — kept however the clock moves below.
        int start = _currentTick, ordinal = NextOrdinal(rest.SourceStart);
        // A rest takes the scripts an empty chord before it wrote, as the page and LilyPond draw
        // them on it (`c''2 <>@accent r4 d''4`), and sounds none: until session 1329 they went on
        // to the d'' (Lab sessions/p1329/g r1). A spacer takes none: they go on to the next note,
        // as the page draws them (owner's decision 2026-11-20; LYS4085 says so). A full-bar rest
        // takes them as `r` does — the page draws them over it and MusicXML writes them on its
        // <note>: until session 1359 they went on to the next bar's first note (`<>@accent R1 |
        // d''1` accented the d''; Lab sessions/p1359/mmr a1).
        if (rest.RestText is "r" or "R")
            _heldScripts.Remove(_currentPart ?? "", out _);
        ProcessRestTime(rest, conductorTrack);
        if (track != null && _currentTick > start)
            track.TextMarks.Add(new TextMark(start, _currentTick - start, rest.SourceStart, ordinal, _currentPart));
    }

    private void ProcessRestTime(RestSyntax rest, MidiTrack? conductorTrack)
    {
        // A bare `R*N` with another part's `time` inside it: each bar is a bar of the score's
        // meter there, as the page lays it (SectionMeterPlan.ChangesInsideRun) — bar by bar,
        // the change applied where it stands. Read as N bars of the first one's length, the
        // music after the run sounded early or late against the other parts and the run's
        // changes never reached this part (grammar evaluation 4, 2026-11-14).
        if (conductorTrack != null && _meterPlan.ChangesInsideRun(rest) is { } inside)
        {
            ForgetOnset();
            int bars = rest.MeasureCount;
            for (int bar = 0; bar < bars; bar++)
            {
                if (bar > 0)
                {
                    _barTicks?.Add(_currentTick);
                    if (bar - 1 < inside.Count && inside[bar - 1] is { } change)
                        ProcessTimeSignature(change, conductorTrack);
                }
                int ticks = MeasureTicks();
                if (bar == 0)
                    ticks -= ConsumeGraceSteal(ticks);
                _currentTick += ticks;
            }
            return;
        }
        // A rest breaks any pending tie (a tie cannot span a rest) — and forgets the onset
        // before it, so a `~` WRITTEN AFTER the rest (`c4 r4 ~ c4`) has nothing to extend:
        // until session 398 it still pointed at the pre-rest c, which then swallowed the c
        // after the rest into one note sounding through the silence (MEASURED,
        // LilySharp-Lab/sessions/p398/probes/r14/tie-over-rest: one note of 960 ticks
        // where the page draws two crotchets and a rest).
        ForgetOnset();
        // A bare `R` lasts its bar (Music.BarRest) and leaves the running duration alone.
        // ⚠️ `*N` is N of them, as on the page (MeasureCollector.MusicWalk expands the run):
        // until 2026-10-02 this read one, so `R1*3 | c'1` sounded the c a bar after the
        // rest began, where the page draws it after three.
        int durationTicks = (Music.BarRest.IsBare(rest)
            ? MeasureTicks()
            : ClockTicks(GetDuration(rest.Duration))) * rest.MeasureCount;
        // …and N bars have N−1 bar lines inside them, which the page draws (or counts under
        // one church rest) and MidiFile.BarTicks did not hold: `c''1 | R*3 | c''1 |` was three
        // bars to everything that counts them — `lysc review` called a 61-bar quartet 78 and a
        // 5-bar line 3 (grammar evaluation 3, 2026-11-13) — and the metronome's.
        if (rest.MeasureCount > 1 && _barTicks != null && durationTicks > 0)
            for (int bar = 1; bar < rest.MeasureCount; bar++)
                _barTicks.Add(_currentTick + bar * (durationTicks / rest.MeasureCount));
        durationTicks -= ConsumeGraceSteal(durationTicks); // grace notes steal from this rest
        _currentTick += durationTicks;
    }

    /// <summary>The sounding notes of every chord this walk has emitted, keyed by
    /// node — what a following <c>q</c> copies (resolved ABSOLUTE pitches; LP
    /// expands repetitions after \relative, so a q never re-reads the frame).</summary>
    private readonly Dictionary<ChordSyntax, List<(int MidiPitch, int QuarterBend, bool IsDrum, bool IsStruck)>> _resolvedChordNotes = new();

    /// <summary>The sounding key of every pitched note this walk has emitted -
    /// what a following bare duration copies. Same contract as
    /// <see cref="_resolvedChordNotes"/>.</summary>
    private readonly Dictionary<NoteSyntax, (int MidiPitch, int QuarterBend)> _resolvedNoteSound = new();

    /// <summary>A slash note is SILENT - it has no pitch to sound - and, like a
    /// rest, breaks any pending tie. It still occupies its time and carries the
    /// running duration forward.</summary>
    private void ProcessSlashNote(SlashNoteSyntax slash)
    {
        ForgetOnset();
        var duration = GetDuration(slash.Duration);
        int durationTicks = ClockTicks(duration);
        durationTicks -= ConsumeGraceSteal(durationTicks);
        // A strokes part's slash is a stroke the chord row that plays it sounds at (RecordStroke).
        RecordStroke(slash.Articulations, _currentTick, durationTicks);
        _currentTick += durationTicks;
    }

    /// <summary>A bare duration - the previous note, chord or slash again at the
    /// written length (LILYPOND-REF: lily/parser.yy music_embedded). Pitches come
    /// from this walk's recorded resolutions, exactly as a <c>q</c>'s do; the
    /// repetition's OWN post-events (dynamics, tie) apply, the original's do not.</summary>
    private void ProcessBareDuration(BareDurationSyntax bare, MidiTrack track)
    {
        var duration = GetDuration(bare.Duration);
        int durationTicks = ClockTicks(duration);
        durationTicks -= ConsumeGraceSteal(durationTicks);
        int startTick = _currentTick;

        int velocity = Standing();
        int durationPercent = 100;
        foreach (var child in bare.Articulations)
        {
            switch (child)
            {
                case DynamicSyntax { Level: not DynamicLevel.None } dynamic:
                    velocity = Strike(dynamic);
                    break;
                case ArticulationSyntax articulation:
                    (velocity, durationPercent) = ApplyArticulationType(articulation.Type, velocity, durationPercent);
                    break;
            }
        }
        (velocity, durationPercent) = ApplyRunMarks(bare, velocity, durationPercent);
        int actualDuration = Math.Max(1, durationTicks * durationPercent / 100);
        NoteHold(bare, durationTicks, durationPercent);
        bool startsTie = bare.Articulations.OfType<TieSyntax>().Any();

        // A bare value after a slash is that stroke again (`/4 8 8 4 4` in a part that comps; a
        // strokes part's bare values are slash notes themselves, Parser.ParseStrokeOfBareValue).
        if (Music.BareDurations.OriginalOf(bare) is SlashNoteSyntax)
            RecordStroke(bare.Articulations, startTick, durationTicks, velocity);

        switch (Music.BareDurations.OriginalOf(bare))
        {
            case NoteSyntax note when _resolvedNoteSound.TryGetValue(note, out var sound):
            {
                var targets = OpenTieTargets(track);
                int tiedInto = ExtendTied(track, targets, sound.MidiPitch, durationTicks, sound.QuarterBend);
                if (tiedInto >= 0)
                {
                    MarkForSinger(track, [tiedInto], bare.Articulations);
                    CloseOnset(track, [tiedInto], startsTie);
                    break;
                }
                track.Notes.Add(new MidiNote(track.Channel, sound.MidiPitch, velocity,
                    startTick, actualDuration, bare.SourceStart,
                    QuarterBend: sound.QuarterBend,
                    SourceOrdinal: NextOrdinal(bare.SourceStart), Timbre: _currentTimbre, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
                int sounded = track.Notes.Count - 1;
                MarkForSinger(track, [sounded], bare.Articulations);
                CloseOnset(track, [sounded], startsTie);
                Restrike(track, [sounded], sounded, bare.Tremolo, duration, startTick, durationTicks, durationPercent);
                break;
            }
            case ChordSyntax chord when _resolvedChordNotes.TryGetValue(chord, out var notes):
            {
                // The full chord again - same emission as ProcessChordRepetition,
                // displacement included: a run that reached here through a `q'` repeats
                // the chord where that q left it. Drums are exempt for the same reason.
                var tieTargets = OpenTieTargets(track);
                var onset = new List<int>();
                var drums = new List<int>();
                int firstNew = track.Notes.Count;
                int ordinal = NextOrdinal(bare.SourceStart);
                int semitones = 12 * Music.BareDurations.DisplacementOf(bare);
                foreach (var n in notes)
                {
                    if (n.IsDrum)
                    {
                        track.Notes.Add(new MidiNote(9, n.MidiPitch, velocity, startTick, actualDuration,
                            bare.SourceStart, SourceOrdinal: ordinal, Timbre: 9, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
                        drums.Add(track.Notes.Count - 1);
                        continue;
                    }
                    // Through the one place the MIDI range is held (SoundKey): the shift can carry a
                    // chord near the edge off it (review 2026-12-21).
                    int pitch = SoundKey(n.MidiPitch + semitones, bare.SourceStart);
                    if (n.IsStruck)
                    {
                        StrikeAgain(track, pitch, n.QuarterBend, velocity, startTick, actualDuration, bare.SourceStart, ordinal);
                        continue;
                    }
                    int tiedInto = ExtendTied(track, tieTargets, pitch, durationTicks, n.QuarterBend);
                    if (tiedInto >= 0) { onset.Add(tiedInto); continue; }
                    track.Notes.Add(new MidiNote(track.Channel, pitch, velocity, startTick, actualDuration,
                        bare.SourceStart, QuarterBend: n.QuarterBend, SourceOrdinal: ordinal, Timbre: _currentTimbre, Part: _currentPart,
                        Accent: velocity - _velocity, Sforzando: _struckBy));
                    onset.Add(track.Notes.Count - 1);
                }
                MarkStrum(track, firstNew, chord, bare.Articulations);
                MarkForSinger(track, [.. onset, .. drums], bare.Articulations);
                CloseOnset(track, onset, startsTie);
                Restrike(track, [.. onset, .. drums], firstNew, bare.Tremolo, duration, startTick, durationTicks, durationPercent);
                break;
            }
            case DrumNoteSyntax drum:
            {
                var info = DrumOverrides.Resolve(_drumOverrides, drum.DrumName);
                track.Notes.Add(new MidiNote(9, info.GmKey, velocity, startTick, actualDuration,
                    bare.SourceStart, SourceOrdinal: NextOrdinal(bare.SourceStart), Timbre: 9, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
                int hit = track.Notes.Count - 1;
                MarkForSinger(track, [hit], bare.Articulations); // its hairpin, as ProcessDrumNote's
                CloseOnset(track, [hit], startsTie: false);
                Restrike(track, [hit], hit, bare.Tremolo, duration, startTick, durationTicks, durationPercent);
                break;
            }
            default:
                // A slash (silent) or an unresolved repeat (validator reports it):
                // occupy the time, sound nothing, break any pending tie.
                SetTiePending(false);
                break;
        }

        _currentTick = startTick + durationTicks;
    }

    /// <summary>
    /// What ONE member of a chord SOUNDS, and the frame it leaves behind.
    /// </summary>
    /// <remarks>
    /// THE one spelling of the chord's octave rule for this exporter: <see cref="ProcessChord"/>
    /// reads it for the main stream and <c>ProcessGrace</c> for a chord inside a
    /// <c>grace { }</c> body.
    /// <para>
    /// ⚠️ IT WAS TWO SPELLINGS UNTIL SESSION 308, AND THEY DISAGREED BY AN OCTAVE. The grace
    /// arm resolved each member RELATIVE TO THE PREVIOUS ONE, under a comment claiming it
    /// "matches ProcessChord / CreateChordItem" — which it did not. MEASURED
    /// (scratch/p308/ab/d_chordwide against d_mainwide): <c>grace { &lt;c b&gt;16 }</c> sounded
    /// 60 and 59 where <c>&lt;c b&gt;4</c> in the same file sounds 60 and 71, and where the
    /// page and the MusicXML both say B4. It was unobservable while the page drew no grace
    /// chord at all; teaching the page to draw one is what made the two comparable, which is
    /// why <c>Semantics.GraceBodySupport</c> tells whoever touches a grace body to count all
    /// four readers.
    /// </para>
    /// <para>
    /// The first member is the ROOT, read as a single note (nearest, then its own marks); where
    /// it SOUNDS is the chord's ANCHOR, and every other member STACKS above it, so the chord's
    /// pitches do not depend on the written order. A deliberate Lily# divergence from LilyPond
    /// (which chains member to member), matching <c>MusicXmlExporter</c> and
    /// <c>MeasureCollector</c>.
    /// </para>
    /// <para>
    /// ⚠️ THE CALLER DECIDES THE FRAME THE CHORD LEAVES. This advances the running state to
    /// the root's anchor while the members are placed; the caller then sets the frame to the
    /// chord's anchor (user decision 2026-09-27, <c>MeasureCollector.CreateChordItem</c>; the
    /// twin does the same). Session 394 changed the page and the twin and left this exporter
    /// and the MusicXML one on the old rule for a day — four readers of one sentence, again.
    /// </para>
    /// </remarks>
    private int ResolveChordMemberPitch(
        PitchSyntax pitch, bool isFirst, int chordOctave, int chordShift,
        ref int firstNoteName, ref int firstOctave)
    {
        if (isFirst)
        {
            int midiPitch;
            if (_octaveAbsolute)
            {
                midiPitch = CalculateRelativeMidiPitch(pitch) + chordShift; // advances state
                firstOctave = _currentOctave + chordOctave;
            }
            else
            {
                // The root where it SOUNDS — nearest, then its own '/, marks — is the
                // chord's ANCHOR (<c' e g> = C5 E5 G5, and the next note is relative to
                // C5; session 914).
                int rootStep = GetNoteName(pitch.BaseName);
                int anchor = RelativeOctave.Resolve(_currentNoteName, _currentOctave, rootStep, 0)
                    + pitch.OctaveOffset + chordOctave;
                midiPitch = WrittenToMidi(rootStep, pitch.AccidentalOffset, anchor);
                _currentNoteName = rootStep;
                _currentOctave = anchor;
                firstOctave = anchor;
            }
            firstNoteName = _currentNoteName;
            return midiPitch;
        }
        if (_octaveAbsolute)
            // Absolute mode: each member is a fixed pitch, no stacking.
            return CalculateRelativeMidiPitch(pitch) + chordShift;
        int step = GetNoteName(pitch.BaseName);
        int octave = firstOctave + (step >= firstNoteName ? 0 : 1) + pitch.OctaveOffset;
        return WrittenToMidi(step, pitch.AccidentalOffset, octave);
    }

    /// <summary>A <c>diagram(…)</c> item's strings on the current part's tuning, as written — the
    /// page's reading (Music.ShapeChords); the capo raises the strings (2026-09-29).</summary>
    private System.Collections.Immutable.ImmutableArray<Music.ShapeNote> ShapeNotesOf(ChordSyntax chord)
    {
        // A spread note of a << >> group (ArpeggioSpread) is the item narrowed to that one note.
        if (_spreadNote is { } spread && ReferenceEquals(spread.Item, chord.Green))
            return [spread.Note];
        var header = _currentPart != null ? Header(_currentPart) : Semantics.PartHeaderDefaults.Empty;
        return Music.ShapeChords.Notes(chord, Music.ShapeChords.TuningOf(header),
            header.SoundingShiftSemitones - Capo, _keySharps, Capo, header.FrettedTuning != null);
    }

    /// <summary>The tuning a strumming part holds its shapes on: its fretted instrument's, else the guitar's.</summary>
    internal static TuningType StrumTuning(Semantics.PartHeaderDefaults header)
        => Music.ShapeChords.TuningOf(header);

    /// <summary>The shape a chord row's chord is held in where it strums to <paramref name="strokesPart"/>
    /// and the score draws no diagram for it (<see cref="DrawnRowShape"/> gives the one it draws): the
    /// usual shape on that part's tuning, pressed above the capo; null where the tuning has none.</summary>
    private string? RowShape(Music.ChordStructure chord, string strokesPart)
    {
        var tuning = StrumTuning(Header(strokesPart));
        return Music.ChordShapes.Default(tuning, chord.Pressed(Tablature.Tunings.CapoOn(tuning, Capo), 0)) is { } usual
            ? Music.ChordVoicings.Spell(usual.Frets)
            : null;
    }

    /// <summary>Marks the notes from <paramref name="firstNew"/> on as a stroke of
    /// <paramref name="item"/> when it is a chord from a shape (<see cref="MidiNote.Strum"/>): the
    /// shape it plays (its usual one where it names a chord only) and the way <paramref name="marks"/> say.
    /// A spread item (<c>&lt;&lt; diagram(…) &gt;&gt;</c>) is picked, not strummed.</summary>
    private void MarkStrum(MidiTrack track, int firstNew, ChordSyntax? item, IEnumerable<SyntaxNode> marks)
    {
        if (item is not { IsShapeChord: true } || _currentPart == null || firstNew >= track.Notes.Count
            || _spreadNote is { } spread && ReferenceEquals(spread.Item, item.Green))
            return;
        var tuning = StrumTuning(Header(_currentPart));
        string? shape = Music.ShapeChords.ShapeFor(Music.ShapeChords.Words(item), tuning, Tablature.Tunings.CapoOn(tuning, Capo));
        if (shape != null)
            shape = Music.ChordVoicings.Spell(Music.ChordShapes.Frets(shape));
        var mark = new StrumMark(_currentPart, null, shape, BowOf(marks));
        for (int i = firstNew; i < track.Notes.Count; i++)
            if (track.Notes[i].Channel != 9)
                track.Notes[i] = track.Notes[i] with { Strum = mark };
    }

    /// <summary>The <c>diagram(…)</c> member of a <c>&lt;&lt; &gt;&gt;</c> group being played one
    /// note at a time and the note it plays now (the page's MeasureCollector._spreadNote).</summary>
    private (Syntax.InternalSyntax.GreenNode Item, Music.ShapeNote Note)? _spreadNote;

    /// <summary>A phrase's outgoing anchor when its body opens with a <c>diagram(…)</c> item
    /// (<see cref="Music.PhraseAnchor.Shape"/>): the item's lowest note as written, as
    /// (step, octave) — the page's MeasureCollector.EnterPhraseTranspose; null when the part's
    /// tuning has no shape for it.</summary>
    private (int Step, int Octave)? ShapeAnchorOf(ChordSyntax? shape)
        => shape != null && Music.ShapeChords.Lowest(ShapeNotesOf(shape)) is { } low ? (low.Step, low.Octave) : null;

    private void ProcessChord(ChordSyntax chord, MidiTrack track, int extraOctave = 0)
    {
        // The empty chord <> carries marks and occupies no time; a duration written on it
        // still becomes the default (Semantics.MeasureDurations has the LilyPond measurements).
        // It used to take its time here like any chord: `c'4 <>@sfz d e f` sounded five beats,
        // and AlignBarLine then cut the bar's last note (audit/lp-regression/lys/empty-chord).
        if (chord.IsEmpty)
        {
            if (chord.Duration is { } written)
                GetDuration(written);
            foreach (var child in chord.Articulations)
                if (child is DynamicSyntax { Level: not DynamicLevel.None } dynamic)
                    Hold(dynamic);
                // A script stands at this moment, on the onset that begins it, as the page draws
                // it (ApplyRunMarks plays it). Until session 1328 none sounded: `c''2 <>@accent
                // d''2` played d'' unaccented (Lab sessions/p1328/end e10).
                else if (child is ArticulationSyntax { Type: not ArticulationType.None } script)
                {
                    if (!_heldScripts.TryGetValue(_currentPart ?? "", out var held))
                        _heldScripts[_currentPart ?? ""] = held = new List<ArticulationType>();
                    held.Add(script.Type);
                }
            return;
        }

        // A chord is ONE onset: a tie arriving here extends every member the previous
        // onset also sounded, and a member it did not sound articulates. The other two
        // outputs already state the same rule from their own side — the MusicXML
        // exporter's "Ties apply to EVERY member of the chord", and the collector's
        // HasTieAfter, which draws one tie per head.
        var tieTargets = OpenTieTargets(track);
        bool startsTie = chord.Articulations.OfType<TieSyntax>().Any();
        var tiedMembers = chord.HasTiedMembers ? chord.TiedMembers.Select(m => m.SourceStart).ToHashSet() : null;
        var onTiedMembers = new List<int>();
        var onset = new List<int>();
        var resolved = new List<(int MidiPitch, int QuarterBend, bool IsDrum, bool IsStruck)>();

        int startTick = _currentTick;
        int firstNew = track.Notes.Count;
        var pitches = chord.Pitches.ToList();
        // One ordinal per chord ONSET — every head shares the chord's source
        // position and must map to the same printed copy.
        int chordOrdinal = NextOrdinal(chord.SourceStart);

        // Use the chord's own typed duration, not a descendant scan (which could
        // pick up a duration on an inner pitch if the grammar ever allowed it).
        var duration = chord.Duration is { } cd ? GetDuration(cd) : _defaultDuration;
        int durationTicks = ClockTicks(duration);
        durationTicks -= ConsumeGraceSteal(durationTicks); // grace notes steal from this chord

        // The chord's own dynamic and scripts, read as a note's are (ProcessNote). Until
        // 2026-09-26 a chord ignored them and `<c e>4@f` played at the running level.
        int velocity = Standing();
        int durationPercent = 100;
        foreach (var child in chord.Articulations)
        {
            switch (child)
            {
                case DynamicSyntax { Level: not DynamicLevel.None } dynamic:
                    velocity = Strike(dynamic);
                    break;
                case ArticulationSyntax articulation:
                    (velocity, durationPercent) = ApplyArticulationType(articulation.Type, velocity, durationPercent);
                    break;
            }
        }
        foreach (var type in MemberScriptTypes(chord))
            (velocity, durationPercent) = ApplyArticulationType(type, velocity, durationPercent);
        (velocity, durationPercent) = ApplyRunMarks(chord, velocity, durationPercent);
        int soundTicks = Math.Max(1, durationTicks * durationPercent / 100);
        NoteHold(chord, durationTicks, durationPercent);

        // The first member is the ROOT, read as a single note; where it SOUNDS is the
        // chord's ANCHOR, and every other member STACKS above the anchor — the same
        // octave placement as a scale degree, so a chord's pitches are independent of
        // the order its notes are written (<c e g> == <c 3 5> == <c g e>). A later
        // member's own '/, marks are LOCAL to that one note; the root's move the
        // anchor (session 914). A deliberate Lily# divergence from LilyPond, matching
        // the collector and the MusicXML exporter.
        // Octave marks after the closing '>' (<1 3 5>' / <c e g>,,) shift the whole
        // chord; folding it into firstOctave flows through every stacked/degree member,
        // matching the collector and MusicXML exporter.
        // extraOctave is the enclosing arpeggio's group-level shift when this chord is the
        // arpeggio's root (`<< <c e> g >>,`); 0 otherwise.
        int chordOctave = chord.ChordOctaveOffset + extraOctave;
        int chordShift = chordOctave * 12;
        // THE CHORD WRITES THE FRAME (user decision, 2026-09-27): the note after the chord
        // is relative to its ANCHOR — MeasureCollector.CreateChordItem's frame update. The
        // incoming frame is kept for a chord that anchors nothing and for absolute mode.
        int frameNameIn = _currentNoteName, frameOctaveIn = _currentOctave;

        bool isFirst = true;
        int firstNoteName = _currentNoteName;
        int firstOctave = _currentOctave;

        // The members' written keys first, all of them: an ARTIFICIAL harmonic,
        // `<c' f'@harmonic>4` (owner-approved 2026-11-13, grammar evaluation 3), sounds ONE
        // pitch for its stopped and its touched note, and which one is read off the pair
        // (Music.Harmonics.ArtificialSounds; LILYSHARP-OWN — LilyPond plays the two written).
        var memberKeys = new int[pitches.Count];
        for (int m = 0; m < pitches.Count; m++)
        {
            memberKeys[m] = ResolveChordMemberPitch(
                pitches[m], isFirst, chordOctave, chordShift, ref firstNoteName, ref firstOctave);
            isFirst = false;
        }
        Music.Harmonics.ArtificialSounds(pitches, memberKeys);

        for (int m = 0; m < pitches.Count; m++)
        {
            var pitch = pitches[m];
            // The stopped note of an artificial harmonic: it sounds in the touched one's place.
            if (memberKeys[m] == Music.Harmonics.Silent)
                continue;
            int midiPitch = SoundKey(memberKeys[m], chord.SourceStart);
            // A STRUCK member (`<c e g@struck>2`, Music.StruckNotes; owner's decision 2026-11-19,
            // Calamo request 31): struck with the chord and let go — a quarter at most, and in a
            // tremolo at the first stroke only. It is always a new attack and nothing ties on
            // from it, so it stays out of the onset. LILYSHARP-OWN: LilyPond, drawing the same
            // small head by a tweak, sounds the note as long as the chord at every stroke.
            if (Music.StruckNotes.IsStruck(pitch))
            {
                // A `q` or a bare duration after the chord strikes it again (ProcessChordRepetition).
                resolved.Add((midiPitch, pitch.QuarterOffset, false, true));
                if (_tremoloStroke > 0)
                    continue;
                int struckTicks = Math.Min(soundTicks, ClockTicks(Music.StruckNotes.Longest));
                track.Notes.Add(new MidiNote(track.Channel, midiPitch, velocity, startTick, struckTicks, chord.SourceStart,
                    QuarterBend: pitch.QuarterOffset,
                    SourceOrdinal: chordOrdinal, Timbre: _currentTimbre, Part: _currentPart, MemberPos: pitch.SourceStart,
                    Accent: velocity - _velocity, Sforzando: _struckBy));
                continue;
            }
            int tiedInto = ExtendTied(track, tieTargets, midiPitch, durationTicks, pitch.QuarterOffset);
            if (tiedInto >= 0)
                onset.Add(tiedInto);
            else
            {
                track.Notes.Add(new MidiNote(track.Channel, midiPitch, velocity, startTick, soundTicks, chord.SourceStart,
                    QuarterBend: pitch.QuarterOffset,
                    SourceOrdinal: chordOrdinal, Timbre: _currentTimbre, Part: _currentPart, MemberPos: pitch.SourceStart,
                    Accent: velocity - _velocity, Sforzando: _struckBy));
                onset.Add(track.Notes.Count - 1);
            }
            // A tie written on members (<c f d~>) goes on from those notes alone.
            if (tiedMembers?.Contains(pitch.SourceStart) == true)
                onTiedMembers.Add(onset[^1]);
            resolved.Add((midiPitch, pitch.QuarterOffset, false, false));
        }

        // diagram(SYMBOL SHAPE): the shape's strings on the part's tuning, written as the part
        // writes a sounding pitch and then played the way every written pitch is — the page's
        // reading (MeasureCollector.CreateChordItem; Music.ShapeChords). No usable shape: the
        // item sounds nothing and keeps its time (a spacer, LYS1040).
        Music.ShapeNote? shapeLowest = null;
        if (chord.IsShapeChord)
        {
            var shapeNotes = ShapeNotesOf(chord);
            shapeLowest = Music.ShapeChords.Lowest(shapeNotes);
            foreach (var sn in shapeNotes)
            {
                int midiPitch = SoundKey(WrittenToMidi(sn.Step, sn.Alter, sn.Octave), chord.SourceStart);
                int tiedInto = ExtendTied(track, tieTargets, midiPitch, durationTicks);
                if (tiedInto >= 0)
                    onset.Add(tiedInto);
                else
                {
                    track.Notes.Add(new MidiNote(track.Channel, midiPitch, velocity, startTick, soundTicks, chord.SourceStart,
                        SourceOrdinal: chordOrdinal, Timbre: _currentTimbre, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
                    onset.Add(track.Notes.Count - 1);
                }
                resolved.Add((midiPitch, 0, false, false));
            }
        }

        // Omitted root (<1 3 5> / <3 5>): anchor the degrees on the key's tonic
        // (degree 1 = tonic), resolved relatively like a written root.
        if (pitches.Count == 0 && chord.Degrees.Any())
        {
            int tonicStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
            firstOctave = RelativeOctave.Resolve(_currentNoteName, _currentOctave, tonicStep, 0) + chordOctave;
            firstNoteName = tonicStep;
            _currentNoteName = tonicStep;
            _currentOctave = firstOctave;
        }

        // Scale-degree members (<d 3 5 7,>): stack on the root by diatonic steps in
        // the (written) key, then add the part transpose like any pitch.
        foreach (var degree in chord.Degrees)
        {
            var (step, alter, octave) = ChordDegrees.Resolve(
                firstNoteName, firstOctave, degree.Number, degree.Alteration,
                degree.OctaveOffset, _keySharps);
            int midiPitch = SoundKey(WrittenToMidi(step, alter, octave), chord.SourceStart);
            int tiedInto = ExtendTied(track, tieTargets, midiPitch, durationTicks);
            if (tiedInto >= 0)
                onset.Add(tiedInto);
            else
            {
                track.Notes.Add(new MidiNote(track.Channel, midiPitch, velocity, startTick, soundTicks, chord.SourceStart,
                    SourceOrdinal: chordOrdinal, Timbre: _currentTimbre, Part: _currentPart, MemberPos: degree.SourceStart,
                    Accent: velocity - _velocity, Sforzando: _struckBy));
                onset.Add(track.Notes.Count - 1);
            }
            resolved.Add((midiPitch, 0, false, false));
        }

        // Drum chord members: GM percussion alongside any pitched members. They are
        // deliberately left OUT of the onset: drums do not tie (ProcessDrumNote), so a
        // tie must not find one and sustain a cymbal.
        var drumHits = new List<int>();
        foreach (var drum in chord.DrumNames)
        {
            var dinfo = DrumOverrides.Resolve(_drumOverrides, drum.DrumName);
            int memberVelocity = IsGhost(drum) ? GhostVelocity(velocity) : velocity;
            track.Notes.Add(new MidiNote(9, dinfo.GmKey, memberVelocity, startTick, soundTicks, chord.SourceStart,
                SourceOrdinal: chordOrdinal, Timbre: 9, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
            drumHits.Add(track.Notes.Count - 1);
            resolved.Add((dinfo.GmKey, 0, true, false));
        }
        _resolvedChordNotes[chord] = resolved;
        MarkStrum(track, firstNew, chord, chord.Articulations);
        // …but they carry the chord's hairpin, as a single drum note does (ProcessDrumNote).
        MarkForSinger(track, [.. onset, .. drumHits], chord.Articulations);
        CloseOnset(track, tiedMembers is null ? onset : onTiedMembers, startsTie);
        Restrike(track, [.. onset, .. drumHits], firstNew, chord.Tremolo, duration, startTick, durationTicks, durationPercent);

        // The next note is relative to the chord's ANCHOR (the root's bare letter or the
        // tonic, plus the whole-chord marks); a chord that anchors nothing, and absolute
        // mode, hand the incoming frame on shifted by the marks.
        bool anchored = !_octaveAbsolute && (pitches.Count > 0 || chord.Degrees.Any());
        _currentNoteName = anchored ? firstNoteName : frameNameIn;
        _currentOctave = anchored ? firstOctave : frameOctaveIn + chordOctave;
        // A chord from a shape hands on its lowest sounding note, as written (the page's rule).
        if (shapeLowest is { } low && !_octaveAbsolute)
        {
            _currentNoteName = low.Step;
            _currentOctave = low.Octave;
        }

        _currentTick = startTick + durationTicks;
    }

    /// <summary>A <c>q</c> chord repetition: the ORIGINAL chord's resolved notes
    /// at the repetition's own duration. The octave frame is NOT touched — LP
    /// expands q after \relative resolution, so a q is transparent to the frame.
    /// A bad repetition (no chord before it) still advances time silently; the
    /// validator reports it.</summary>
    /// <remarks>LILYPOND-REF: scm/music-functions.scm:854-946 copy-repeat-chord + expand-repeat-chords!</remarks>
    private void ProcessChordRepetition(ChordRepetitionSyntax rep, MidiTrack track)
    {
        // A q is an onset like the chord it copies, so it ties like one — `<c e>2~ q`
        // sustains, `q~ q` chains. The MusicXML exporter already reads `rep.Articulations`
        // for the same tie; leaving this walk out would have kept the third spelling of
        // one rule broken after the first two were fixed.
        var tieTargets = OpenTieTargets(track);
        bool startsTie = rep.Articulations.OfType<TieSyntax>().Any();
        var onset = new List<int>();
        var drumHits = new List<int>();

        int startTick = _currentTick;
        int firstNew = track.Notes.Count;
        var duration = rep.Duration is { } rd ? GetDuration(rd) : _defaultDuration;
        int durationTicks = ClockTicks(duration);
        durationTicks -= ConsumeGraceSteal(durationTicks);

        // The q's own dynamic and scripts, read as a chord's are (ProcessChord). Until 2026-11-19
        // a q read none of them: `<c' e'>4@p q q@f q` struck all four at p — the f was drawn and
        // never sounded, nor stood for what follows — and `q@staccato` was held its full length
        // (MEASURED, Lab sessions/p1318/mid/q1.lys: 70 70 70 70, 480 ticks each). A bare value
        // after a chord, the same chord again, has always read its own (ProcessBareDuration).
        int velocity = Standing();
        int durationPercent = 100;
        foreach (var child in rep.Articulations)
        {
            switch (child)
            {
                case DynamicSyntax { Level: not DynamicLevel.None } dynamic:
                    velocity = Strike(dynamic);
                    break;
                case ArticulationSyntax articulation:
                    (velocity, durationPercent) = ApplyArticulationType(articulation.Type, velocity, durationPercent);
                    break;
            }
        }
        (velocity, durationPercent) = ApplyRunMarks(rep, velocity, durationPercent);
        int soundTicks = Math.Max(1, durationTicks * durationPercent / 100);
        NoteHold(rep, durationTicks, durationPercent);

        if (ChordRepetitions.OriginalOf(rep) is { } original
            && _resolvedChordNotes.TryGetValue(original, out var notes))
        {
            // q' sounds the chord an octave up, accumulated along the q chain.
            // ⚠️ A DRUM chord is exempt: its "pitch" is an instrument slot on channel 10,
            // not a pitch, so displacing it would silently pick a different instrument.
            int semitones = 12 * ChordRepetitions.DisplacementOf(rep);
            int ordinal = NextOrdinal(rep.SourceStart);
            foreach (var n in notes)
            {
                if (n.IsDrum)
                {
                    track.Notes.Add(new MidiNote(9, n.MidiPitch, velocity, startTick, soundTicks,
                        rep.SourceStart, SourceOrdinal: ordinal, Timbre: 9, Part: _currentPart, Accent: velocity - _velocity, Sforzando: _struckBy));
                    drumHits.Add(track.Notes.Count - 1);
                    continue;
                }
                int pitch = SoundKey(n.MidiPitch + semitones, rep.SourceStart);
                if (n.IsStruck)
                {
                    StrikeAgain(track, pitch, n.QuarterBend, velocity, startTick, soundTicks, rep.SourceStart, ordinal);
                    continue;
                }
                int tiedInto = ExtendTied(track, tieTargets, pitch, durationTicks, n.QuarterBend);
                if (tiedInto >= 0) { onset.Add(tiedInto); continue; }
                track.Notes.Add(new MidiNote(track.Channel, pitch, velocity, startTick, soundTicks,
                    rep.SourceStart, QuarterBend: n.QuarterBend, SourceOrdinal: ordinal, Timbre: _currentTimbre, Part: _currentPart,
                    Accent: velocity - _velocity, Sforzando: _struckBy));
                onset.Add(track.Notes.Count - 1);
            }
            MarkStrum(track, firstNew, original, rep.Articulations);
        }
        MarkForSinger(track, [.. onset, .. drumHits], rep.Articulations);
        CloseOnset(track, onset, startsTie);
        Restrike(track, [.. onset, .. drumHits], firstNew, rep.Tremolo, duration, startTick, durationTicks, durationPercent);

        _currentTick = startTick + durationTicks;
    }

    /// <summary>A struck member (<see cref="Music.StruckNotes"/>) of the chord a <c>q</c> or a bare
    /// duration repeats: struck again and let go, as in the chord itself — a quarter at most, at the
    /// first stroke of a tremolo only, never tied into nor out of (it stays out of the onset).
    /// Until session 1332 a repetition left it out, and the q's page drew it a full head.</summary>
    private void StrikeAgain(MidiTrack track, int pitch, int quarterBend, int velocity, int startTick,
        int soundTicks, int source, int ordinal)
    {
        if (_tremoloStroke > 0)
            return;
        track.Notes.Add(new MidiNote(track.Channel, pitch, velocity, startTick,
            Math.Min(soundTicks, ClockTicks(Music.StruckNotes.Longest)), source,
            QuarterBend: quarterBend, SourceOrdinal: ordinal, Timbre: _currentTimbre, Part: _currentPart,
            Accent: velocity - _velocity, Sforzando: _struckBy));
    }

    /// <summary>
    /// Plays a stem tremolo's strokes (owner's decision 2026-11-20, Calamo request 33: "打ち直しを
    /// 全部鳴らす"): each of the onset's notes written at <paramref name="startTick"/> becomes that
    /// many notes, one a stroke, each shaped by the note's marks as a note that long is —
    /// <c>&lt;fis b dis' fis'&gt;2.:8@portato</c> is six eighths played portato, as the same
    /// music written out. A struck member (Music.StruckNotes) is not in the onset and sounds once,
    /// as in a <c>repeat tremolo</c>; a note a tie extended into keeps its one sound. The last
    /// stroke is what a tie goes on from: the walk's last onset becomes the last strokes.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: LilyPond's MIDI plays <c>c2:8</c> as one half note — the stroke is drawn
    /// only (lily/stem-tremolo.cc; ly/articulate.ly writes the strokes out, the plain
    /// performer does not). Until 2026-11-20 Lily# did the same.
    /// </remarks>
    private void Restrike(MidiTrack track, IReadOnlyList<int> indices, int from, SyntaxTokenNode? tremolo,
        Fraction written, int startTick, int durationTicks, int durationPercent)
    {
        int strokes = Music.TremoloStrokes.Of(tremolo, written);
        if (strokes < 2 || durationTicks < strokes)
            return;
        int each = durationTicks / strokes;
        int Sound(int ticks) => Math.Max(1, ticks * durationPercent / 100);
        var lastOf = new Dictionary<int, int>();
        foreach (int i in indices)
        {
            if (i < from || i >= track.Notes.Count || track.Notes[i].StartTick != startTick || lastOf.ContainsKey(i))
                continue;
            var first = track.Notes[i];
            track.Notes[i] = first with { DurationTicks = Sound(each), TiedOut = false };
            for (int s = 1; s < strokes; s++)
            {
                int ticks = s == strokes - 1 ? durationTicks - s * each : each;
                track.Notes.Add(first with { StartTick = startTick + s * each, DurationTicks = Sound(ticks), FollowsNote = true,
                    TiedOut = s == strokes - 1 && first.TiedOut });
            }
            lastOf[i] = track.Notes.Count - 1;
        }
        for (int k = 0; k < _lastOnset.Count; k++)
            if (lastOf.TryGetValue(_lastOnset[k], out int last))
                _lastOnset[k] = last;
    }

    private void ProcessTimeSignature(TimeSignatureSyntax timeSig, MidiTrack conductorTrack)
    {
        // `time none` writes NO meta event and leaves the running meter alone
        // (Semantics.BarContext.SetTime has the rule and LilyPond's reference): the bars the
        // MIDI grid draws through a cadenza are the last meter's — the same picture a DAW gets
        // from LilyPond's file. Before session 353 this wrote the 4/4 the syntax falls back to,
        // so a `time none` after a 3/4 stretch flipped the DAW's grid to 4/4 where the page
        // shows no meter.
        if (!_bars.SetTime(timeSig))
            return;
        conductorTrack.SetTimeSignature(_currentTick, _bars.Meter.Beats, _bars.Meter.BeatType);
    }

    private void ProcessTempo(TempoDeclarationSyntax tempo, MidiTrack conductorTrack)
    {
        // The meta event is microseconds per QUARTER, so the bpm is read in the unit the
        // source states (TempoValue.QuarterBpm): `tempo 2 = 60` is 120 crotchets a minute,
        // `tempo 4. = 40` is 60. Until session 398 the unit was ignored and both played at
        // the written figure — half and two-thirds speed.
        // A section's header tempo that restates the one standing — a tempo held over two
        // sections, written in both since a section with none returns to the file's — changes
        // nothing: no event (grammar evaluation 3, 2026-11-13; the page prints nothing for it).
        if (tempo.Parent is SectionDeclarationSyntax section
            && _sectionHeaders.Tempos.TryGetValue(section.SectionName, out var header) && header.Span == tempo.Span
            && Semantics.SectionHeaders.RestatesTempo(tempo, _tempoStanding))
            return;
        _tempoStanding = tempo.Value;
        if (tempo.Value.QuarterBpm is double quarterBpm)
        {
            _tempo = (int)System.Math.Round(quarterBpm);
            conductorTrack.SetTempo(_currentTick, BpmToMicroseconds(quarterBpm));
        }
        // The swing its equation prints (`tempo … swing`, `swing 16`) is played from here on
        // (SwingNotes).
        if (tempo.Value.SwingSubdivision is 8 or 16)
            _swing.Add((_currentTick, tempo.Value.SwingSubdivision));
    }

    /// <summary>Where a swing feel starts, and what it swings (8 or 16), in the order met.</summary>
    private readonly List<(int Tick, int Subdivision)> _swing = new();

    /// <summary>
    /// Plays the swing a tempo mark's equation prints (owner's request 2026-10-29: `tempo … swing`
    /// was drawn and not heard): from the tick of the first such mark on, a note that starts — or
    /// ends — on the second of a pair of the swung value moves to the third of a triplet over the
    /// pair, as the equation reads (♫ = ♩♪³): a pair of eighths in a beat sounds long–short. The
    /// pairs are counted from the bar line, so a pickup keeps them. Only that place moves: a note on
    /// the beat, a triplet, a sixteenth elsewhere keep their time; the drums swing with the band.
    /// </summary>
    /// <remarks>
    /// LILYSHARP-OWN: LilyPond's MIDI plays its swing equation straight unless the score asks for
    /// swing through scm/swing.scm; Lily# plays what the mark says, in the 2:1 triplet feel the
    /// mark prints. The feel lasts to the end: Lily# has no mark that ends it.
    /// </remarks>
    private void SwingNotes(MidiTrack track)
    {
        if (_swing.Count == 0)
            return;
        var swing = _swing.OrderBy(s => s.Tick).ToList();
        var bars = (_barTicks ?? Enumerable.Empty<int>()).Prepend(0).Distinct().OrderBy(t => t).ToList();
        int Swung(int tick)
        {
            int sub = 0;
            foreach (var (from, s) in swing)
                if (from <= tick) sub = s; else break;
            if (sub == 0)
                return tick;
            int pair = _ticksPerQuarter * 8 / sub;
            int i = bars.BinarySearch(tick);
            int bar = bars[i >= 0 ? i : System.Math.Max(0, ~i - 1)];
            return (tick - bar) % pair == pair / 2 ? tick + (int)System.Math.Round(pair / 6.0) : tick;
        }
        for (int i = 0; i < track.Notes.Count; i++)
        {
            var n = track.Notes[i];
            int start = Swung(n.StartTick), end = Swung(n.StartTick + n.DurationTicks);
            if (start != n.StartTick || end != n.StartTick + n.DurationTicks)
                track.Notes[i] = n with { StartTick = start, DurationTicks = System.Math.Max(1, end - start) };
        }
    }

    // Which reading of a tremolo's body the walk is in, 0 at the first and outside every tremolo:
    // a struck chord member sounds at the first stroke only (Music.StruckNotes).
    private int _tremoloStroke;

    private void ProcessRepeat(RepeatExpressionSyntax repeat, MidiTrack track, MidiTrack conductorTrack)
    {
        int repeatCount = 2;
        if (int.TryParse(repeat.Count.Text, out int count))
            repeatCount = count;

        // A tremolo (one slashed note) is engraved ONCE. A repeat of an unknown word (refused
        // by the parser) plays its body once, as the page draws it.
        string repType = repeat.RepeatType.Text;
        if (repType != "tremolo")
            repeatCount = 1;
        bool engravedOnce = repType is "tremolo";
        var ordSnapshot = engravedOnce ? new Dictionary<int, int>(_sourceOrdinals) : null;

        // ⚠️ AND SO IS THE PITCH FRAME, for the same reason and it is the same fact: the
        // page draws ONE copy, so every iteration has to sound that copy. Without this the
        // walk re-entered the body with the frame the previous iteration left, and a body
        // that moves the frame climbed. MEASURED 2026-08-17 on audit/lpreg/chord-tremolo-whole
        // (`repeat tremolo 32 { g''64 a }`, a page of one G5-A5 pair): the MIDI played
        // 79 81 103 105 and then 127 sixty times — a rising figure pinned against the top of
        // the MIDI range, where the page, the MusicXML and LilyPond all have thirty-two G5-A5
        // pairs. The duration default rides along because it carries the same way: the second
        // iteration of `{ c4 d }` must be two quarters, not whatever the last note left.
        var frame = (_currentOctave, _currentNoteName, _defaultDuration);

        int figureStart = _currentTick, pedalsBefore = _pedalLog.Count, pedalsOfTheBody = pedalsBefore, bodyEnd = _currentTick;
        int strokeOutside = _tremoloStroke;
        for (int i = 0; i < repeatCount; i++)
        {
            if (i > 0 && ordSnapshot != null)
                _sourceOrdinals = new Dictionary<int, int>(ordSnapshot);
            if (i > 0)
                (_currentOctave, _currentNoteName, _defaultDuration) = frame;
            if (engravedOnce)
                _tremoloStroke = i;
            ProcessNode(repeat.Body, track, conductorTrack);
            if (i == 0)
                (pedalsOfTheBody, bodyEnd) = (_pedalLog.Count, _currentTick);
        }
        _tremoloStroke = strokeOutside;
        if (engravedOnce)
            StandTremoloPedals(figureStart, bodyEnd, _currentTick, pedalsBefore, pedalsOfTheBody);
        // (Until 2026-09-17 this walk alone played a LilyPond-style `alternative { … }`
        // clause after the body — the page, the twin and the MusicXML dropped it — choosing
        // the LAST ending for every pass beyond the endings' count, where LilyPond's `\volta`
        // -less alternative repeats the FIRST. The clause left the language; HANDOFF §2 R1.)
    }

    /// <summary>
    /// A pedal mark written inside a tremolo is ONE mark, as the page draws it: the marks the
    /// repetitions after the first read again are dropped, and each of the first reading's
    /// stands where its note's HEAD stands in the figure — the place it has in the body, taken
    /// of the whole. In a pair the first note's is at the tremolo's start and the second's at
    /// its half, under the second head, where the page prints the sign.
    /// </summary>
    /// <remarks>
    /// Owner's decision 2026-11-19 (Calamo request 29, "B"). Until then every repetition read
    /// the mark: <c>repeat tremolo 8 { e32@sustain g }</c> pressed and then changed the pedal
    /// seven times, and a lift on the second note came one stroke after the tremolo began.
    /// Pedals alone — a dynamic or an accent is its note's at every stroke.
    /// LILYPOND-REF: scm/define-music-callbacks.scm:56-59 make-tremolo-set — what a tremolo
    /// repeat engraves and performs is "a stretched copy of its body", so LilyPond's MIDI has
    /// the lift at the second head's moment too (2.26.0, as Calamo measured it: tick 864 of a
    /// tremolo from 576 to 1152, docs/repro/pedal-after-tremolo-2026-11-19.md there).
    /// </remarks>
    private void StandTremoloPedals(int figureStart, int bodyEnd, int figureEnd, int before, int ofTheBody)
    {
        if (_pedalLog.Count == before)
            return;
        _pedalLog.RemoveRange(ofTheBody, _pedalLog.Count - ofTheBody);
        int body = bodyEnd - figureStart;
        if (body <= 0)
            return;
        for (int i = before; i < ofTheBody; i++)
        {
            var mark = _pedalLog[i];
            long into = (long)(mark.Tick - figureStart) * (figureEnd - figureStart) / body;
            _pedalLog[i] = mark with { Tick = figureStart + (int)into };
        }
    }

    private Fraction GetDuration(DurationSyntax? duration)
    {
        if (duration == null) return _defaultDuration;
        _defaultDuration = duration.ToFraction();
        return _defaultDuration;
    }

    private int FractionToTicks(Fraction duration)
    {
        // Round rather than truncate: independent flooring of each duration biases
        // nested tuplets progressively earlier. Rounding is identical for the common
        // power-of-two durations and only differs on awkward tuplet remainders.
        long baseTicks = RoundedDiv(duration.Numerator * 4 * _ticksPerQuarter, duration.Denominator);

        // Apply tuplet scaling: each note plays in (denominator/numerator) of normal time
        foreach (var (numerator, denominator) in _tupletStack)
        {
            baseTicks = RoundedDiv(baseTicks * denominator, numerator);
        }

        return (int)baseTicks;
    }

    /// <summary>What the clock owes the next note, in ticks: the exact end of the last note less the
    /// tick it was rounded to. Empty when a lane opens.</summary>
    private (long Over, long Under) _clockCarry;

    /// <summary>
    /// The ticks a note moves the clock, which keeps its exact place: a note stands at the tick
    /// nearest its written moment and a group ends on its beat. Rounded note by note, 7 16ths in
    /// 480 ticks were 69 each and the group 483, late by that much again at each group of the bar.
    /// </summary>
    private int ClockTicks(Fraction duration)
    {
        long over = duration.Numerator * 4L * _ticksPerQuarter, under = duration.Denominator;
        foreach (var (numerator, denominator) in _tupletStack)
        {
            over *= denominator;
            under *= numerator;
        }
        if (_clockCarry.Under != 0)
        {
            over = over * _clockCarry.Under + _clockCarry.Over * under;
            under *= _clockCarry.Under;
        }
        long common = (long)System.Numerics.BigInteger.GreatestCommonDivisor(over, under);
        over /= common;
        under /= common;
        long ticks = RoundedDiv(Math.Max(0, over), under);
        _clockCarry = (over - ticks * under, under);
        return (int)ticks;
    }

    /// <summary>Nearest-integer division for non-negative operands (a &gt;= 0, b &gt; 0).</summary>
    private static long RoundedDiv(long a, long b) => b <= 0 ? 0 : (a + b / 2) / b;

    // Truncated, as the integer division before it was: a rounding here moved the tempo meta of
    // 157 books by one microsecond in the session-398 sweep, for no reader's benefit.
    // A written tempo past what the event holds (MidiTrack.SetTempo keeps it to the edge) is said
    // (review 2026-12-21): slower than about 3.58 bpm, or so fast a quarter is under a microsecond.
    private int BpmToMicroseconds(double bpm)
    {
        long us = (long)(60_000_000 / Math.Max(1.0, bpm));
        if (us is >= 1 and <= MidiTrack.MaxMicrosecondsPerBeat)
            return (int)us;
        int held = (int)Math.Clamp(us, 1, MidiTrack.MaxMicrosecondsPerBeat);
        _tempoWarnings.Add($"tempo {bpm:0.###} to the quarter is past what a MIDI file can say: it plays at {60_000_000.0 / held:0.##}");
        return held;
    }

    private readonly List<string> _tempoWarnings = new();

    /// <summary>
    /// An afterGrace's run, played as a leading grace would be (<see cref="ProcessGrace"/>:
    /// 9/40 of each written value) but moved back so it ENDS where the main note ends, and the
    /// main note, which sounded up to here, cut off where the run begins. A run longer than
    /// the main note leaves it one tick.
    /// </summary>
    private void ProcessAfterGrace(GraceExpressionSyntax grace, MidiTrack track)
    {
        int end = _currentTick, first = track.Notes.Count, stealBefore = _pendingGraceSteal;
        ProcessGrace(grace, track);
        int run = _currentTick - end;
        _currentTick = end;
        _pendingGraceSteal = stealBefore;
        // The main note: the latest-starting sounding notes before the run (a chord's members
        // share its start).
        int mainStart = -1;
        for (int i = first - 1; i >= 0; i--)
            if (!track.Notes[i].IsGrace) { mainStart = track.Notes[i].StartTick; break; }
        if (mainStart < 0 || run <= 0)
            return;
        int at = Math.Max(mainStart + 1, end - run);
        for (int i = first; i < track.Notes.Count; i++)
            track.Notes[i] = track.Notes[i] with { StartTick = track.Notes[i].StartTick - (end - at), IsAfterGrace = true };
        for (int i = first - 1; i >= 0 && track.Notes[i].StartTick >= mainStart; i--)
            if (!track.Notes[i].IsGrace && track.Notes[i].StartTick + track.Notes[i].DurationTicks > at)
                track.Notes[i] = track.Notes[i] with { DurationTicks = at - track.Notes[i].StartTick };
    }

    private void ProcessGrace(GraceExpressionSyntax grace, MidiTrack track)
    {
        // Grace notes/chords steal time from the following note (see
        // _pendingGraceSteal), so the beat after the grace pair stays on the
        // metric grid. Duration threads WITHIN the grace group: a written value
        // (grace c16) is honored and carried to later unwritten items; an
        // unwritten leading grace falls back to an EIGHTH. The main stream's
        // _defaultDuration is untouched — the grace has its own local memory.
        //
        // ⚠️ That eighth is the LAYOUT's rule, and it has to be read from there:
        // MeasureCollector.CollectGraceNotes' graceDefaultDuration = Fraction.Eighth.
        // LilyPond has no grace-specific default at all (a bare note takes the
        // previous written duration), so this is LILYSHARP-OWN and Lily# used to
        // answer it in three places with three answers — 1/8 on the page, 1/32
        // here, and a quarter in the .ly twin. The page is the one that decides;
        // fixed 2026-08-01 (docs/HANDOFF.md §1).
        //
        // Sounding time is 9/40 of the grace's NOTATED duration, LilyPond's
        // built-in MIDI behavior. LILYPOND-REF: ly/articulate.ly
        // ac:defaultGraceFactor = 9/40 ("though the notation reference says 1/4").
        Fraction? written = null;
        int GraceTicks(Fraction? w)
        {
            long notatedTicks = FractionToTicks(w ?? Fraction.Eighth);
            return (int)RoundedDiv(notatedTicks * 9, 40);
        }

        // ⚠️ THE BODY IS READ THROUGH THE STATEMENT THE PAGE READS. A phrase named in a
        // grace body is a CONTAINER, so it is expanded here exactly as it is in
        // MeasureCollector.CollectGraceNotes — the two used to disagree, and the page won:
        // MEASURED 2026-08-30 (session 301, scratch/p301/ab), `grace { G } c'4 c'2.` against
        // the same music written inline, `octave absolute` so the frames match — the SVG is
        // byte-identical with data-pos masked, and this walker's MIDI was byte-identical to
        // the book WITH NO GRACE IN IT (91 bytes against the inline book's 107). Session 300
        // taught the page and the report to expand a reference and left the sound behind, and
        // the comment on GraceBodySupport says "written once and read TWICE" while there are
        // four readers: this one, the page, GraceBodyValidator and MusicXmlExporter.
        // ⚠️ THE NARROWING BELOW IS STILL WIDER THAN THE PAGE'S, on purpose and separately:
        // a REST in a grace body SOUNDS here (since 2026-07-10) and is still dropped by the
        // page, which is the half of docs/HANDOFF.md §2 U8 that is open. (A CHORD was on that
        // line until session 308, which taught the page to draw one - and found that this
        // walker had been sounding it at the WRONG OCTAVE all along; see
        // ResolveChordMemberPitch.) That
        // asymmetry is about which GROBS a grace column can hold; a phrase reference names no
        // grob at all, which is why it is the one that could be closed on its own.
        // ⚠️ THIS WALKER'S MAIN STREAM HAS NO SUCH BUDGET, and the asymmetry is real rather
        // than theoretical: MEASURED 2026-08-30 (session 301, scratch/p301/budget) on a
        // doubling phrase DAG (`P(n) = P(n-1) P(n-1)`, 26 source lines), `lysc svg` truncates
        // at the budget and SAYS SO (LYS1033, "the picture is TRUNCATED from here on") while
        // `lysc midi` emits all 1,048,576 notes (9.4 MB) and `lysc xml` all of them again
        // (192 MB), silently. LYS1033's wording is about the PICTURE and, since 2026-09-08
        // (owner's decision: the budget is the page's, a MIDI of a million notes is a correct
        // output), it also SAYS that the other three outputs write the whole expansion.
        // A grace body is budgeted here anyway because the cap has ONE home and this is the
        // shared expander's own parameter — not because this walker counts anywhere else.
        int expansionBudget = Svg.Collector.MeasureCollector.DefaultExpansionBudgetCap;
        // The frame a phrase reference opens, kept per expansion so a nested one restores in
        // order. ⚠️ Only what THIS reader reads is saved: the sounding transpose, the
        // absolute-octave base, and the marks/anchor the hand-off needs. The rule is the
        // page's (docs/HANDOFF.md §1 session 300, "the boundary restores what that reader
        // reads") — the grace's own duration memory is RESET on entry and deliberately not
        // restored on exit, because CollectGraceNotes does neither.
        // ⚠️ ALLOCATED ONLY IF A REFERENCE IS ACTUALLY WRITTEN: a grace body naming a phrase
        // is rare (2 books in the whole 1754-book sweep), and this method runs once per grace
        // in the piece.
        Stack<(int Transpose, int AbsBase, int? Anchor, int Offset, (int Step, int Octave)? ShapeAnchor)>? phraseFrames = null;

        foreach (var (item, _) in Semantics.GraceBodySupport.BodyElements(
                     grace,
                     name => _phraseBodies is { } table
                             && table.TryGetValue(name, out var body) ? body : null,
                     () => expansionBudget-- > 0))
        {
            switch (item)
            {
                case Svg.Collector.RelativeResetMarker reset:
                {
                    // The same fresh frame the main stream's phrase reference opens (ProcessNode's
                    // VariableReferenceSyntax arm), armed from the MARKER rather than from
                    // the reference node — the expander has already read the marks and the
                    // anchor off it, and reading them twice is how the two walks would drift.
                    // ⚠️ IT IS THE SECOND SPELLING OF THAT ARM, and it cannot be folded into
                    // it: that one takes a reference node and recurses through ProcessNode,
                    // this one takes an already-flattened marker. Checklist 7.7's answer for
                    // a pair that cannot be folded is a DIFFERENTIAL net, and it is
                    // GraceNoteMidiTests.APhraseInAGraceBody_HandsThePlayedChainBackAtItsAnchor:
                    // it asks both spellings for the note after the same phrase and demands
                    // one answer.
                    int? anchor = reset.AnchorStep == Music.PhraseAnchor.Tonic
                        ? (_ambientTonic.Valid ? _ambientTonic.Step : 0)
                        : reset.AnchorStep == Music.PhraseAnchor.Shape ? null
                        : reset.AnchorStep;
                    var shapeAnchor = reset.AnchorStep == Music.PhraseAnchor.Shape
                        ? ShapeAnchorOf(reset.AnchorShape) : null;
                    (phraseFrames ??= new()).Push((_currentTransposeSemitones,
                        _partAbsoluteBase, anchor, reset.OctaveOffset, shapeAnchor));
                    _currentNoteName = RelativeOctave.FrameStartStep;
                    _currentOctave = _partOctaveAnchor + reset.OctaveOffset;
                    _currentTransposeSemitones += PhraseTransposeSemitones();
                    _partAbsoluteBase += reset.OctaveOffset;
                    // `grace { c'16 G }` gives G's first undurated note the group's EIGHTH,
                    // not the sixteenth written before the reference — the same answer
                    // `grace { G }` gives it, so a reference cannot be told from the music
                    // it names by what it does to the next note's length.
                    written = null;
                    break;
                }

                case Svg.Collector.PhraseEndMarker:
                {
                    // A marker pair is emitted or omitted together (GraceBodySupport.Expand
                    // pays for the whole entry or none of it), so the stack cannot underflow.
                    // ⚠️ THE GUARD IS THE PAGE'S OWN SHAPE, not a fallback invented here:
                    // MeasureCollector.ExitPhraseTranspose guards all three of its saves with
                    // the same `Count > 0`. Reading the same markers with a stricter rule
                    // than the walk they were designed for is how two readers start
                    // disagreeing about a malformed book.
                    if (phraseFrames is not { Count: > 0 })
                        break;
                    var (savedTranspose, savedAbsBase, anchor, offset, shapeAnchor) = phraseFrames.Pop();
                    _currentTransposeSemitones = savedTranspose;
                    _partAbsoluteBase = savedAbsBase;
                    // The reference hands the chain back at its ANCHOR — one item, the chord
                    // rule — so a grace note written after it reads the frame it would read
                    // after one in the main stream. A pitchless body hands nothing off.
                    if (shapeAnchor is { } sa)
                    {
                        _currentNoteName = sa.Step;
                        _currentOctave = sa.Octave;
                    }
                    else if (anchor is { } astep)
                    {
                        _currentNoteName = astep;
                        _currentOctave = RelativeOctave.Resolve(
                            RelativeOctave.FrameStartStep, _partOctaveAnchor + offset, astep, 0);
                    }
                    break;
                }

                // A TUPLET IN A GRACE BODY IS A CONTAINER, AND THIS READER DOES READ ITS
                // RATIO. MEASURED 2026-08-30 (session 302, scratch/p302/lp) on LilyPond's own
                // \midi at division 384 - on the WSL LilyPond, v2.27.3, NOT the canonical
                // 2.26.0 (the pinned Windows binary stalled 13 minutes without writing a byte;
                // docs/RULES.md 5.5). The ticks are therefore QUALITATIVE; what is canonical is
                // the mechanism they agree with, cited on GraceTupletStartMarker and read in
                // the 2.26.0 source. `\grace { d'16 e' f' } c'4` sounds its three grace
                // notes at ticks 0 / 21 / 43 and hands the main note over at 64, while
                // `\grace { \tuplet 3/2 { d'16 e' f' } } c'4` sounds them at 0 / 14 / 29 and
                // hands over at 43 = round(64 * 2/3). LilyPond scales a grace body's tuplet
                // exactly as it scales one in the main stream.
                // ⚠️ THE ARITHMETIC IS THE HOUSE THAT WAS ALREADY HERE, not a second
                // spelling: GraceTicks calls FractionToTicks, which multiplies by every entry
                // on _tupletStack, so pushing the ratio is the whole change. The page reads
                // nothing off it (a grace note is DRAWN from its written duration - measured
                // on LilyPond 2.26.0, session 301) and its bracket and number stay reported.
                case Svg.Collector.GraceTupletStartMarker t:
                    _tupletStack.Push((t.Actual, t.Normal));
                    break;

                // ⚠️ THE POP IS UNGUARDED ON PURPOSE. The pair is emitted or omitted
                // together (GraceBodySupport.Expand pays for a whole entry or none of it), so
                // it cannot underflow - and a `Count > 0` guard would not make it safe if it
                // could: _tupletStack is SHARED with the main stream, so an unpaired close
                // would pop an enclosing tuplet's own entry and the guard would wave it
                // through. Checklist 7.7 calls that shape a fallback that turns a bug green.
                case Svg.Collector.GraceTupletEndMarker:
                    _tupletStack.Pop();
                    break;

                case NoteSyntax note:
                {
                    if (note.Duration != null) written = note.Duration.ToFraction();
                    int g = GraceTicks(written);
                    int midiPitch = SoundKey(CalculateRelativeMidiPitch(note.Pitch), note.SourceStart);
                    var (graceVelocity, graceLength) = GraceScripts(note.Articulations, g);
                    track.Notes.Add(new MidiNote(track.Channel, midiPitch, graceVelocity, _currentTick, graceLength,
                        note.SourceStart, QuarterBend: note.Pitch.QuarterOffset,
                        SourceOrdinal: NextOrdinal(note.SourceStart), Timbre: _currentTimbre, Part: _currentPart,
                        IsGrace: true, Accent: graceVelocity - _velocity, Sforzando: _graceStruckBy));
                    _currentTick += g;
                    _pendingGraceSteal += g;
                    break;
                }
                // A flam's grace (`acciaccatura { sn16 } sn4`): the drum's key on the drum
                // channel, as ProcessDrumNote plays it. Until 2026-10-11 it fell through and
                // the flam played as a single stroke.
                case DrumNoteSyntax drum:
                {
                    if (drum.Duration != null) written = drum.Duration.ToFraction();
                    int g = GraceTicks(written);
                    var info = DrumOverrides.Resolve(_drumOverrides, drum.DrumName);
                    var (graceVelocity, graceLength) = GraceScripts(drum.Articulations, g);
                    track.Notes.Add(new MidiNote(9, info.GmKey, graceVelocity, _currentTick, graceLength,
                        drum.SourceStart, SourceOrdinal: NextOrdinal(drum.SourceStart),
                        Timbre: 9, Part: _currentPart, IsGrace: true, Accent: graceVelocity - _velocity, Sforzando: _graceStruckBy));
                    _currentTick += g;
                    _pendingGraceSteal += g;
                    break;
                }
                case ChordSyntax chord:
                {
                    if (chord.Duration != null) written = chord.Duration.ToFraction();
                    int g = GraceTicks(written);
                    int chordOrdinal = NextOrdinal(chord.SourceStart);
                    var (graceVelocity, graceLength) = GraceScripts(chord.Articulations, g, MemberScriptTypes(chord));
                    // Within-chord relative octave: the root's LETTER is the chord's ANCHOR
                    // and every other member STACKS above it, and the item AFTER the chord is
                    // relative to that anchor. Asked of ResolveChordMemberPitch, which is what
                    // ProcessChord asks — this arm SPELLED IT OUT until session 308, claimed
                    // in a comment to match, and did not: it resolved each member relative to
                    // the previous one and put `grace { <c b>16 }` an octave under the head
                    // the page draws.
                    bool isFirst = true;
                    int chordShift = chord.ChordOctaveOffset * 12;
                    int frameNameIn = _currentNoteName, frameOctaveIn = _currentOctave;
                    int firstNoteName = _currentNoteName, firstOctave = _currentOctave;
                    foreach (var pitch in chord.Pitches)
                    {
                        int mp = SoundKey(
                            ResolveChordMemberPitch(pitch, isFirst, chord.ChordOctaveOffset,
                                chordShift, ref firstNoteName, ref firstOctave),
                            chord.SourceStart);
                        isFirst = false;
                        track.Notes.Add(new MidiNote(track.Channel, mp, graceVelocity, _currentTick, graceLength,
                            chord.SourceStart, QuarterBend: pitch.QuarterOffset,
                            SourceOrdinal: chordOrdinal, Timbre: _currentTimbre, Part: _currentPart,
                            IsGrace: true, Accent: graceVelocity - _velocity, Sforzando: _graceStruckBy, MemberPos: pitch.SourceStart));
                    }
                    // A diagram(…) item in a grace body: its strings, as ProcessChord plays them.
                    Music.ShapeNote? graceLowest = null;
                    if (chord.IsShapeChord)
                    {
                        var shapeNotes = ShapeNotesOf(chord);
                        graceLowest = Music.ShapeChords.Lowest(shapeNotes);
                        foreach (var sn in shapeNotes)
                            track.Notes.Add(new MidiNote(track.Channel,
                                SoundKey(WrittenToMidi(sn.Step, sn.Alter, sn.Octave), chord.SourceStart),
                                graceVelocity, _currentTick, graceLength, chord.SourceStart,
                                SourceOrdinal: chordOrdinal, Timbre: _currentTimbre, Part: _currentPart,
                                IsGrace: true, Accent: graceVelocity - _velocity, Sforzando: _graceStruckBy));
                    }
                    // Scale-degree and drum members, as ProcessChord plays them. Until session 1433
                    // (review 2026-12-21) a grace chord of degrees or of drums kept its time and
                    // sounded nothing. An omitted root anchors the degrees on the key's tonic.
                    bool degrees = chord.Degrees.Any();
                    if (isFirst && degrees)
                    {
                        int tonicStep = _ambientTonic.Valid ? _ambientTonic.Step : 0;
                        firstOctave = RelativeOctave.Resolve(_currentNoteName, _currentOctave, tonicStep, 0) + chord.ChordOctaveOffset;
                        firstNoteName = tonicStep;
                    }
                    foreach (var degree in chord.Degrees)
                    {
                        var (step, alter, octave) = ChordDegrees.Resolve(
                            firstNoteName, firstOctave, degree.Number, degree.Alteration,
                            degree.OctaveOffset, _keySharps);
                        track.Notes.Add(new MidiNote(track.Channel, SoundKey(WrittenToMidi(step, alter, octave), chord.SourceStart),
                            graceVelocity, _currentTick, graceLength, chord.SourceStart,
                            SourceOrdinal: chordOrdinal, Timbre: _currentTimbre, Part: _currentPart,
                            IsGrace: true, Accent: graceVelocity - _velocity, Sforzando: _graceStruckBy, MemberPos: degree.SourceStart));
                    }
                    foreach (var member in chord.DrumNames)
                    {
                        var dinfo = DrumOverrides.Resolve(_drumOverrides, member.DrumName);
                        int memberVelocity = IsGhost(member) ? GhostVelocity(graceVelocity) : graceVelocity;
                        track.Notes.Add(new MidiNote(9, dinfo.GmKey, memberVelocity,
                            _currentTick, graceLength, chord.SourceStart,
                            SourceOrdinal: chordOrdinal, Timbre: 9, Part: _currentPart, IsGrace: true,
                            Accent: memberVelocity - _velocity, Sforzando: _graceStruckBy));
                    }
                    // The chord's anchor is the next note's frame — ProcessChord's rule.
                    bool anchored = !_octaveAbsolute && (!isFirst || degrees);
                    _currentNoteName = anchored ? firstNoteName : frameNameIn;
                    _currentOctave = anchored ? firstOctave : frameOctaveIn + chord.ChordOctaveOffset;
                    if (graceLowest is { } gl && !_octaveAbsolute)
                    {
                        _currentNoteName = gl.Step;
                        _currentOctave = gl.Octave;
                    }
                    _currentTick += g;
                    _pendingGraceSteal += g;
                    break;
                }
                case RestSyntax rest:
                {
                    if (rest.Duration != null) written = rest.Duration.ToFraction();
                    int g = GraceTicks(written);
                    // A grace rest is a silent spacer: it consumes grace time (the
                    // following note steals it) but emits no note — and takes the scripts an
                    // empty chord before it wrote, as the page draws them on its column.
                    // (A grace spacer takes none, as a full one: owner's decision 2026-11-20.)
                    if (rest.RestText == "r")
                        GraceScripts(rest.Articulations, g);
                    _currentTick += g;
                    _pendingGraceSteal += g;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// The number of ticks the next timed event must give up to the grace notes
    /// that preceded it, clamped so the event keeps at least one tick. Resets the
    /// pending steal once consumed.
    /// </summary>
    private int ConsumeGraceSteal(int durationTicks)
    {
        if (_pendingGraceSteal <= 0)
            return 0;
        _graceLeadIns[(_currentPart ?? "", _currentTick)] = _currentTick - _pendingGraceSteal;
        int steal = Math.Min(_pendingGraceSteal, Math.Max(0, durationTicks - 1));
        _pendingGraceSteal = 0;
        return steal;
    }

    /// <summary>The marks of the runs <paramref name="item"/> stands in and did not open
    /// (<c>c8@staccato d e f@!staccato</c>, owner's decision 2026-11-12), applied as marks written
    /// on it are: the run is played note for note as the single marks would be.</summary>
    private (int velocity, int durationPercent) ApplyRunMarks(SyntaxNode item, int velocity, int durationPercent)
    {
        // A run of a head style (@notehead(cross) … @!notehead) is the page's: it plays as written.
        foreach (var opener in Semantics.ArticulationRuns.Covering(item))
            if (opener is ArticulationSyntax mark)
                (velocity, durationPercent) = ApplyArticulationType(mark.Type, velocity, durationPercent);
        // …and the scripts an empty chord before it wrote (ProcessChord: they stand at this onset).
        if (_heldScripts.Remove(_currentPart ?? "", out var heldScripts))
            foreach (var held in heldScripts)
                (velocity, durationPercent) = ApplyArticulationType(held, velocity, durationPercent);
        return (velocity, durationPercent);
    }

    /// <summary>The accent dynamic the grace just read by <see cref="GraceScripts"/> was struck with
    /// (<see cref="MidiNote.Sforzando"/>; 0 for none): a grace is a note of the hand, whose level a
    /// shared dynamic moves (<see cref="Releveled"/>) and whose stroke the other hand shares.
    /// Until session 1440 a grace carried neither it nor its <c>Accent</c>, so its whole velocity was
    /// read as its level: a left-hand <c>grace { e16@sfz }</c> under the right hand's <c>@p</c> sounded
    /// at 84, not 104 (Lab sessions/p1440/grace g4).</summary>
    private int _graceStruckBy;

    // A grace's dynamic is being struck (GraceScripts): Strike logs it at its run's beat.
    private bool _inGraceScripts;

    /// <summary>The velocity and the sounding length of a grace that takes <paramref name="ticks"/>:
    /// the scripts the page draws on it (GraceBodySupport.IsCarriedScript) and those an empty chord
    /// before it wrote (<see cref="_heldScripts"/>: the grace begins at its moment), played as a
    /// full-size note's are.</summary>
    /// <remarks>Until session 1329 a grace sounded none: `grace { e''16@accent }` played at the
    /// standing velocity, and `c''2 &lt;&gt;@accent grace { e''16 } d''2` accented the d'' while the
    /// page (and LilyPond) drew the accent on the e'' (Lab sessions/p1329/g s2).
    /// Its own dynamic is struck as a full-size note's is (<see cref="Strike"/>): a level stands
    /// from the grace on, an accent is the grace's alone. Until session 1347 a grace's dynamic
    /// sounded nowhere: `c''4@p grace { e''16@f } d''4 e'' f''` drew the f under the grace and
    /// played every note after it at p (Lab sessions/p1347/grace g1).</remarks>
    private (int Velocity, int Ticks) GraceScripts(IEnumerable<SyntaxNode> annotations, int ticks,
        IEnumerable<ArticulationType>? memberScripts = null)
    {
        int velocity = _velocity, durationPercent = 100;
        _graceStruckBy = 0;
        foreach (var annotation in annotations)
            if (annotation is DynamicSyntax { Level: not DynamicLevel.None } dynamic)
            {
                _inGraceScripts = true;
                velocity = Strike(dynamic);
                _inGraceScripts = false;
                _graceStruckBy = _struckBy;
            }
            else if (annotation is ArticulationSyntax script && Semantics.GraceBodySupport.IsCarriedScript(script))
                (velocity, durationPercent) = ApplyArticulationType(script.Type, velocity, durationPercent);
        foreach (var type in memberScripts ?? [])
            (velocity, durationPercent) = ApplyArticulationType(type, velocity, durationPercent);
        if (_heldScripts.Remove(_currentPart ?? "", out var held))
            foreach (var type in held)
                (velocity, durationPercent) = ApplyArticulationType(type, velocity, durationPercent);
        return (velocity, Math.Max(1, ticks * durationPercent / 100));
    }

    /// <summary>The scripts written on <paramref name="chord"/>'s members (<c>&lt;e''@accent g''&gt;4</c>)
    /// that the chord does not write itself, each kind once: they sound on the whole chord. The page
    /// draws them as it draws the chord's own — one accent, one dot over the chord, which a player
    /// reads as the chord's — so a chord plays them as it would play `&lt;e'' g''&gt;4@accent`.</summary>
    /// <remarks>Until session 1347 a member's scripts sounded nowhere: the page drew the accent of
    /// <c>&lt;e''@accent g''&gt;4</c> and the chord played at the level (Lab sessions/p1347/grace g6;
    /// a grace chord's, g3, the same). The MusicXML writes them on that member's &lt;note&gt;.</remarks>
    private static IEnumerable<ArticulationType> MemberScriptTypes(ChordSyntax chord)
    {
        var own = chord.Articulations.OfType<ArticulationSyntax>().Select(a => a.Type).ToHashSet();
        return chord.Pitches.SelectMany(p => p.Articulations.OfType<ArticulationSyntax>())
            .Where(a => a.Type != ArticulationType.None && Semantics.GraceBodySupport.IsCarriedScript(a))
            .Select(a => a.Type).Distinct().Where(type => !own.Contains(type)).ToList();
    }

    // ===== The time an `@rit` and a fermata move (docs/expressive-tempo-design.md) =====

    // The tempo spans of the export running, as printed: rit./rall. (slower) or accel. (faster),
    // from the onset of the note that opens one to the end of the note that closes it.
    private readonly List<(int Start, int End, bool Faster)> _tempoSpans = [];
    // The ones open, by their word (`rit`, `rall`, `accel`).
    private readonly Dictionary<string, int> _openTempoSpans = new(StringComparer.Ordinal);
    // The fermatas, each from its onset to the end of its written length.
    private readonly List<(int Start, int End)> _fermataTimes = [];

    /// <summary>The speed an rit. or rall. arrives at, and an accel.'s, of the tempo it began at.</summary>
    internal const double RitardandoArrival = 0.7, AccelerandoArrival = 1.3;

    /// <summary>How much longer a fermata holds the time than its written length.</summary>
    internal const double FermataHold = 1.5;

    // A fermata sounded on the onset being played — however it reached it (its own, a chord
    // member's, an empty chord's handed on): the onset's wrapper records its time.
    private bool _onsetFermata;

    private int FermataNoted(int durationPercent)
    {
        _onsetFermata = true;
        return durationPercent;
    }

    /// <summary>Notes the time the onset just played (from <paramref name="start"/> to the tick now)
    /// moves: an `@rit` / `@rall` / `@accel` it opens or closes, a fermata over it.</summary>
    private void CollectExpressiveTempo(ChildNodeList articulations, int start)
    {
        foreach (var a in articulations)
        {
            if (a is ArticulationSyntax { Type: ArticulationType.Fermata } && _currentTick > start)
            {
                if (!_fermataTimes.Contains((start, _currentTick)))
                    _fermataTimes.Add((start, _currentTick));
            }
            // `@rit` reads as an articulation, `@!rit` as a mark.
            else if (a is ArticulationSyntax { Name: "rit" or "rall" or "accel" } opens)
                _openTempoSpans.TryAdd(opens.Name, start);
            else if (a is MusicMarkSyntax { Name: "rit" or "rall" or "accel" } mark)
            {
                if (!mark.IsSpanEnd)
                    _openTempoSpans.TryAdd(mark.Name, start);
                else if (_openTempoSpans.Remove(mark.Name, out int from) && _currentTick > from
                         && !_tempoSpans.Contains((from, _currentTick, mark.Name == "accel")))
                    _tempoSpans.Add((from, _currentTick, mark.Name == "accel"));
            }
        }
    }

    /// <summary>
    /// Writes the time the walk noted onto the tempo map, as printed: each rit./rall. slows the tempo
    /// it began at, a sixteenth a step, to <see cref="RitardandoArrival"/> of it at its end (an
    /// accel. to <see cref="AccelerandoArrival"/>) and gives it back after — save where a written
    /// `tempo` stands there; then each fermata holds the time <see cref="FermataHold"/> times its
    /// written length, over the tempo in force under it.
    /// </summary>
    private void ApplyExpressiveTempo(MidiTrack conductor)
    {
        _openTempoSpans.Clear();
        if (_tempoSpans.Count == 0 && _fermataTimes.Count == 0)
            return;
        int TempoAt(int tick)
        {
            int at = conductor.TempoChanges.Count > 0 ? conductor.TempoChanges[0].MicrosecondsPerBeat : BpmToMicroseconds(_tempo);
            foreach (var change in conductor.TempoChanges)
                if (change.Tick <= tick) at = change.MicrosecondsPerBeat;
                else break;
            return at;
        }
        // The tempos the FILE writes, before any span adds its steps: a written `tempo` is stronger
        // than the span (docs/expressive-tempo-design.md §2).
        var written = conductor.TempoChanges.Select(c => c.Tick).ToHashSet();
        int step = Math.Max(1, _ticksPerQuarter / 4);
        foreach (var (start, end, faster) in _tempoSpans.OrderBy(s => s.Start))
        {
            int baseTempo = TempoAt(start);
            // A `tempo` written inside the span ends it there and stands: the span's steps went on
            // over it until the external review of 2026-12-21 (item 25), so the written tempo was
            // heard for a sixteenth at most and the span's own tempo given back at its end.
            int stop = end;
            foreach (int tick in written)
                if (tick > start && tick < stop)
                    stop = tick;
            double arrival = faster ? AccelerandoArrival : RitardandoArrival;
            for (int tick = start; tick < stop; tick += step)
            {
                // From the tempo it began at, its first step, to the arrival at its end.
                double speed = 1 + (arrival - 1) * (tick - start) / (double)System.Math.Max(1, end - start - step);
                conductor.SetTempo(tick, (int)Math.Round(baseTempo / Math.Max(0.1, speed)));
            }
            if (stop == end && !written.Contains(end))
                conductor.SetTempo(end, baseTempo);
        }
        // One fermata a moment, whichever parts write it: the longest note under it.
        foreach (var (start, end) in _fermataTimes.GroupBy(f => f.Start).Select(g => (g.Key, g.Max(f => f.End))).OrderBy(f => f.Key))
        {
            int after = TempoAt(end);
            // The tempo under the fermata, each step of an rit. under it held as long again.
            var under = conductor.TempoChanges.Where(c => c.Tick > start && c.Tick < end).ToList();
            int first = TempoAt(start);
            conductor.SetTempo(start, (int)Math.Round(first * FermataHold));
            foreach (var change in under)
                conductor.SetTempo(change.Tick, (int)Math.Round(change.MicrosecondsPerBeat * FermataHold));
            conductor.SetTempo(end, after);
        }
        _tempoSpans.Clear();
        _fermataTimes.Clear();
    }

    // The notes a fermata holds past their written length (NoteHold), of the export running:
    // where each starts, its written length, the part, and the span of the text that wrote it.
    private readonly List<(int Start, int Written, string? Part, int From, int To)> _holds = [];

    /// <summary>Notes the note or chord <paramref name="node"/> sounds, at the current tick, as
    /// held past its <paramref name="writtenTicks"/> when <paramref name="durationPercent"/> is
    /// over 100 (a fermata) — for <see cref="EndTheHolds"/>.</summary>
    private void NoteHold(SyntaxNode node, int writtenTicks, int durationPercent)
    {
        if (durationPercent > 100)
            _holds.Add((_currentTick, writtenTicks, _currentPart, node.Span.Start, node.Span.End));
    }

    /// <summary>
    /// A fermata's note rings half again its length (ApplyArticulationType) — where nothing
    /// follows it. The music after it is not held back (a fermata does not stop the clock), so a
    /// hold within the piece ends where the next note of any part begins — the music goes on there,
    /// whoever plays it: until session 1363 the held
    /// chord rang over the next bar's harmony and struck its own pitch again while still sounding
    /// (Lab sessions/p1362/eval5 orchestra r-02b, piano r-08).
    /// </summary>
    private void EndTheHolds(MidiTrack track)
    {
        foreach (var (start, written, part, from, to) in _holds)
        {
            int next = int.MaxValue;
            foreach (var n in track.Notes)
                if (n.StartTick >= start + written && n.StartTick < next)
                    next = n.StartTick;
            if (next == int.MaxValue)
                continue;
            for (int i = 0; i < track.Notes.Count; i++)
            {
                var n = track.Notes[i];
                if (n.Part == part && n.StartTick == start && n.SourcePos >= from && n.SourcePos < to
                    && n.StartTick + n.DurationTicks > next)
                    track.Notes[i] = n with { DurationTicks = Math.Max(written, next - start) };
            }
        }
        _holds.Clear();
    }

    // LILYPOND-REF: ly/articulate.ly — duration factors: ac:staccatoFactor (1 . 2) = 50%,
    // ac:portatoFactor (3 . 4) = 75%, ac:tenutoFactor (1 . 1) = 100%,
    // ac:staccatissimoFactor (1 . 4) = 25%.
    private (int velocity, int durationPercent) ApplyArticulationType(
        ArticulationType type, int velocity, int durationPercent)
    {
        return type switch
        {
            ArticulationType.Staccato => (velocity, 50),                      // Half duration
            ArticulationType.Staccatissimo => (velocity, 25),                 // Even shorter (LP 1/4)
            ArticulationType.Accent => (Math.Min(127, velocity + 20), durationPercent),
            ArticulationType.Tenuto => (velocity, 100),                       // Full duration
            ArticulationType.Marcato => (Math.Min(127, velocity + 30), 80),   // Louder, slightly shorter
            ArticulationType.Portato => (velocity, 75),                       // Slightly shorter
            // A fermata holds the TIME (CollectExpressiveTempo, docs/expressive-tempo-design.md):
            // its note is as long as it is written, the tempo slower under it.
            ArticulationType.Fermata => (velocity, FermataNoted(durationPercent)),
            _ => (velocity, durationPercent)
        };
    }

    // The verses of the lyric sections whose section's own music repeats, of the tree last asked.
    private SyntaxNode? _versesRoot;
    private List<(TextSpan Span, HashSet<int> Own, HashSet<int> Cell)>? _versesOfRepeatingSections;

    /// <summary>The <c>verse N { }</c> holding <paramref name="position"/>, when the section it
    /// writes the words of repeats in its own music (<c>VerseRepeatValidator</c>'s sections):
    /// the passes it names, and the passes the verses of its lyric section name between them.</summary>
    private (HashSet<int> Own, HashSet<int> Cell)? VerseOfARepeatingSection(SyntaxNode root, int position)
    {
        if (!ReferenceEquals(root, _versesRoot) || _versesOfRepeatingSections == null)
        {
            _versesRoot = root;
            _versesOfRepeatingSections = [];
            var repeating = Semantics.VerseRepeatValidator.PassesOfRepeatingSections(root);
            if (repeating.Count > 0)
                foreach (var cell in root.DescendantNodesOfKinds(SyntaxKind.LyricVerse).GroupBy(v => v.Parent))
                {
                    string? section = null;
                    for (var up = cell.Key; up != null && section == null; up = up.Parent)
                        section = (up as SectionDeclarationSyntax)?.SectionName;
                    if (section == null || !repeating.ContainsKey(section))
                        continue;
                    var named = new HashSet<int>();
                    var own = cell.Select(v => (v.Span, Plays: Svg.Collector.LyricsCollector.PlaysOfVerseAt(root, v.Span.Start).ToHashSet())).ToList();
                    foreach (var verse in own)
                        named.UnionWith(verse.Plays);
                    foreach (var verse in own)
                        _versesOfRepeatingSections.Add((verse.Span, verse.Plays, named));
                }
        }
        foreach (var verse in _versesOfRepeatingSections)
            if (position >= verse.Span.Start && position < verse.Span.End)
                return (verse.Own, verse.Cell);
        return null;
    }

    /// <summary>
    /// The words as lyric meta events, each on the onset the page sets it on (SungSyllables):
    /// a page note is the k-th printing of its source in its part (MidiNote.SourceOrdinal), and
    /// a repeat sounds that printing once a pass.
    /// </summary>
    /// <remarks>
    /// Words with no verse number are sung every pass. A <c>verse N { }</c> is sung on the Nth,
    /// and a row wrapped past the last bar on the pass of its row; where the music sounds fewer
    /// times than that (a verse on its own written-out printing), on the last.
    /// <para>Until 2026-11-04 this was a count of its own, on onsets: a slur held nothing, a bar
    /// with more syllables than notes pushed the next, words past the last bar and a top-level
    /// or by-part track were not written, and <c>verse N { }</c> sang the words "verse" and "N".</para>
    /// The events go to the main track and land in the first part track (SplitIntoPartTracks),
    /// wherever the sung part's notes went.
    /// </remarks>
    /// <param name="played">The pass of each played tick (<see cref="PlayedTimeline.Unfold"/>),
    /// for a book played along its timeline; null for a book the form's own walk plays.</param>
    private void SingLyrics(SyntaxTree tree, MidiTrack track, IReadOnlyList<Semantics.RepeatStream.PassStretch>? played = null)
    {
        if (_playedSpec is not { } spec)
            return;
        var sung = Svg.Collector.SungSyllables.Read(tree, Music.LyricSinger.WithSungWords(tree.GetRoot(), spec), holds: true);
        if (sung.Count == 0)
            return;
        var bySource = track.Notes.ToLookup(n => n.SourcePos);
        var wrappedTracks = sung.Where(s => s.Lyric.WrapRow > 0).Select(s => s.Track).ToHashSet();
        var languageOf = Music.LyricLanguage.ReaderOf(tree.GetRoot());
        var singerOf = Music.LyricSinger.ReaderOf(tree.GetRoot(), spec);
        var genderOf = Music.LyricSinger.GenderReaderOf(tree.GetRoot());
        var sings = Music.LyricSinger.SungReaderOf(tree.GetRoot(), spec);
        var settingsOf = Music.LyricSinger.SettingsReaderOf(tree.GetRoot(), spec);
        // The passes the verses written on each note name, between them — what a pass no verse
        // names falls back on.
        var versedPasses = new Dictionary<(int Source, int Printing, string Part, string? Track), SortedSet<int>>();
        foreach (var (lyric, item, printing, part, sungTrack, _, _, _, _) in sung)
                if (lyric.StanzaLabel > 0)
                {
                    var key = (item.SourcePosition, printing, part, sungTrack);
                    if (!versedPasses.TryGetValue(key, out var named))
                        versedPasses[key] = named = [];
                    named.UnionWith(Svg.Collector.LyricsCollector.PlaysOfVerseAt(tree.GetRoot(), lyric.SourcePosition).Select(play => play - 1));
                }
        // A note the words hold a syllable over (`_`, a detached `~`, a slur, a tie; a verse's own
        // too: it counts among the passes its verse names, above) files a Held event, on the passes
        // a syllable there would be sung on: only a held note with no syllable is sung (SungVoices).
        foreach (var (lyric, item, printing, part, sungTrack, reading, phonemes, expressions, held) in sung)
        {
            var notes = bySource[item.SourcePosition].ToList();
            // A phrase two parts play stands at one source position, and its ordinals run on
            // from one part into the next: the page's k-th printing is the part's own k-th.
            if (notes.Any(n => n.Part == part))
                notes = notes.Where(n => n.Part == part).ToList();
            var ordinals = notes.Select(n => n.SourceOrdinal).Distinct().Order().ToList();
            if (printing >= ordinals.Count)
                continue;
            var onsets = notes.Where(n => n.SourceOrdinal == ordinals[printing])
                .Select(n => n.StartTick).Distinct().Order().ToList();
            IEnumerable<int> passes = lyric.StanzaLabel > 0
                ? Svg.Collector.LyricsCollector.PlaysOfVerseAt(tree.GetRoot(), lyric.SourcePosition).Select(play => play - 1)
                : wrappedTracks.Contains(sungTrack) ? new[] { lyric.WrapRow }
                : Enumerable.Range(0, onsets.Count);
            // A pass past the verses written — a third time through with two verses, the stretch a
            // `ds` plays again — sings the LAST verse written before it (owner's rules 2026-11-14,
            // docs/inline-repeat-design.md §6: the words of the last pass; a verse missing still sings).
            // The same for a repeat the FORM writes (owner's decision the same day): until then
            // such a pass sang nothing.
            if (lyric.StanzaLabel > 0
                && versedPasses.TryGetValue((item.SourcePosition, printing, part, sungTrack), out var written))
            {
                var own = passes.ToHashSet();
                var more = new List<int>(own);
                for (int pass = 0; pass < onsets.Count; pass++)
                    if (!written.Contains(pass) && written.Where(w => w < pass).DefaultIfEmpty(-1).Max() is int last && own.Contains(last))
                        more.Add(pass);
                passes = more;
            }
            IEnumerable<int> ticks = passes.Select(pass => onsets[Math.Min(pass, onsets.Count - 1)]).Distinct();
            // In a section whose own music repeats, a verse is the words of a PASS, and a note
            // sounds on the passes its bar is played on — an ending's on its own, however few
            // times that is (rule 3 of the same rules): the verse sings where the pass is one
            // of its own, or one no verse of its lyric section names and the last named before
            // it is its own. Until session 1253 the passes were counted off the note's onsets,
            // so under a second ending — one onset — every verse landed on it and the first
            // written was sung.
            if (played != null && lyric.StanzaLabel > 0 && VerseOfARepeatingSection(tree.GetRoot(), lyric.SourcePosition) is { } verse)
                ticks = onsets.Where(tick => PlayedTimeline.PassAt(played, tick) is int pass
                    && (verse.Own.Contains(pass)
                        || (!verse.Cell.Contains(pass) && verse.Own.Contains(verse.Cell.Where(w => w < pass).DefaultIfEmpty(0).Max())))).ToList();
            foreach (int tick in ticks)
                track.Lyrics.Add(new LyricEvent(tick, lyric.Text, part, reading, languageOf(sungTrack), singerOf(sungTrack, part), genderOf(singerOf(sungTrack, part), part), lyric.ConnectorType == Svg.Model.LyricConnectorType.Hyphen, sings(sungTrack, part), sungTrack, settingsOf(sungTrack, part), held ? -1 : lyric.SourcePosition, phonemes, expressions, held));
        }
    }
}