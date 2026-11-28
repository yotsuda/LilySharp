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

using LilySharp.Core.Playback;

namespace LilySharp.Lsp.MidiOut;

/// <summary>One channel message at a time, in seconds from the playback's start.</summary>
public readonly record struct MidiOutEvent(double Time, byte Status, byte Data1, byte Data2)
{
    public int Channel => Status & 0x0F;
}

/// <summary>
/// The note list the preview plays (<see cref="PlaybackNote"/>, seconds) turned into the
/// channel messages a MIDI output port is sent, in order — the server-side twin of the
/// webview's <c>toEvents</c> (editors/vscode/src/webview/playbackCore.ts), with the same
/// rules so the external synth hears what the preview's synth hears: each pitched channel's
/// program once, at the start; a quarter tone as the key below bent up by the wheel, centred
/// after; at one instant a note's off before its own re-strike, the programs and bends before
/// the notes that need them. Pure; <see cref="MidiOutPlayer"/> does the clock.
/// </summary>
public static class MidiOutEvents
{
    public const int DrumChannel = 9;
    /// <summary>The channel the auditions strike on (the step keys, Alt+P, the caret): the
    /// last one, which a score's parts take only past fourteen pitched sounds.</summary>
    public const int AuditionChannel = 15;
    public const int BendCentre = 8192;
    /// <summary>One semitone of the wheel at a synth's default ±2 range.</summary>
    public const int BendPerSemitone = 4096;
    private const double BendEpsilon = 0.01;
    private const double MinDuration = 0.03;
    public const byte NoteOff = 0x80, NoteOn = 0x90, Control = 0xB0, Program = 0xC0, PitchBend = 0xE0;
    public const byte AllSoundOff = 120, AllNotesOff = 123, Sustain = 64;
    public const byte ChannelVolume = 7, ChannelPan = 10;
    /// <summary>System messages a DAW syncs to (owner's request 2026-11-28): the Song Position
    /// Pointer (in sixteenths, two data bytes), Start / Continue / Stop, and the Timing Clock —
    /// 24 a quarter note.</summary>
    public const byte SongPosition = 0xF2, ClockTick = 0xF8, Start = 0xFA, Continue = 0xFB, StopClock = 0xFC;
    public const int ClocksPerQuarter = 24;
    /// <summary>The CC 7 of a line as written (gain 1): General MIDI's default, so a line at its
    /// written level sounds as a synth or a DAW's instrument does untouched.</summary>
    public const int VolumeAsWritten = 100;

    /// <summary>A line's gain (1 as written) as its CC 7: General MIDI reads the controller as
    /// (v/127)² of the full level, so v = 100·√gain — 100 as written, 71 half (−6 dB). The top
    /// is 127: +4.2 dB, under the fader's +6 dB (a CC cannot go higher).</summary>
    public static int VolumeOf(double gain)
        => gain <= 0 ? 0 : Math.Clamp((int)Math.Round(VolumeAsWritten * Math.Sqrt(gain)), 1, 127);

    /// <summary>A place, −1 left to 1 right, as CC 10: 0, 64 the middle, 127.</summary>
    public static int PanOf(double pan)
        => Math.Clamp((int)Math.Round(64 + Math.Clamp(pan, -1, 1) * 64), 0, 127);

    /// <summary>The program a timbre family sounds with when no part names one (the
    /// oscillator patches' families: 0 piano, 1 flute, 2 reed, 3 strings, 4 guitar, 5 bass,
    /// 6 brass, 7 organ, 8 voice, 9 drums): the nearest General MIDI voice.</summary>
    public static readonly int[] FamilyProgram = [0, 73, 71, 48, 24, 33, 61, 19, 52, 0];

    public static int ChannelOf(int channel, int timbre)
        => channel is >= 0 and <= 15 ? channel : timbre == 9 ? DrumChannel : 0;

    public static int ProgramOf(int program, int timbre)
        => program is >= 0 and <= 127 ? program
            : timbre >= 0 && timbre < FamilyProgram.Length ? FamilyProgram[timbre] : 0;

    private static int KindOrder(MidiOutEvent e) => e.Status switch
    {
        // (at one instant: the position and the start before anything; the clock's stop last)
        SongPosition => -3,
        Start or Continue => -2,
        StopClock => 5,
        ClockTick => 4,
        _ => ChannelKindOrder(e),
    };

    private static int ChannelKindOrder(MidiOutEvent e) => (e.Status & 0xF0) switch
    {
        // (a line's volume and place after its program, before its first note)
        Control when e.Data1 is ChannelVolume or ChannelPan => 2,
        Control => e.Data2 == 0 ? -1 : 2,
        NoteOff => 0,
        Program => 1,
        PitchBend => 2,
        _ => 3,
    };

    /// <summary>The events of <paramref name="notes"/> from <paramref name="offset"/>
    /// seconds into the piece on, timed from the offset; notes already past it are dropped
    /// whole.</summary>
    /// <remarks>A note the editor gave its line's level (<see cref="PlaybackNote.A"/>) and place
    /// (<see cref="PlaybackNote.X"/>) sets its channel's CC 7 and CC 10 at the start — the first
    /// such note of each channel; the velocity is the note's own.</remarks>
    public static List<MidiOutEvent> From(IEnumerable<PlaybackNote> notes, double offset)
    {
        var events = new List<(MidiOutEvent E, int I)>();
        var programs = new Dictionary<int, int>();
        var sounding = new Dictionary<int, int>();
        var leveled = new HashSet<int>();
        var placed = new HashSet<int>();
        int serial = 0;
        // Times to the microsecond: a note's end and the next one's start that are one instant
        // can differ in the last bit (a tempo the practice menu stretched, 2026-10-25), and the
        // off sorted after the re-strike silenced it — a repeated note went missing.
        void Add(double t, byte status, int d1, int d2)
            => events.Add((new MidiOutEvent(Math.Round(t, 6), status, (byte)Math.Clamp(d1, 0, 127), (byte)Math.Clamp(d2, 0, 127)), serial++));

        foreach (var n in notes)
        {
            if (n.T < offset - 0.001) continue;
            int c = ChannelOf(n.C, n.I);
            if (n.P < 0)
            {
                Add(Math.Max(0, n.T - offset), (byte)(Control | c), Sustain, n.V);
                continue;
            }
            double t = Math.Max(0, n.T - offset);
            if (n.A is { } level && leveled.Add(c))
                Add(0, (byte)(Control | c), ChannelVolume, VolumeOf(level));
            if (n.X is { } place && placed.Add(c))
                Add(0, (byte)(Control | c), ChannelPan, PanOf(place));
            if (c != DrumChannel)
            {
                // The channel's first program at the start; a later note of another — the part
                // changed instrument (`instrument piccolo`) — changes it where that note starts.
                int g = ProgramOf(n.G, n.I);
                if (!programs.ContainsKey(c)) programs[c] = g;
                else if (sounding[c] != g) Add(t, (byte)(Program | c), g, 0);
                sounding[c] = g;
            }
            double off = t + Math.Max(MinDuration, n.D);
            int key = (int)Math.Floor(n.P + BendEpsilon);
            double frac = n.P - key;
            byte on = (byte)(NoteOn | c), release = (byte)(NoteOff | c);
            if (Math.Abs(frac) >= BendEpsilon)
            {
                int value = Math.Clamp((int)Math.Round(BendCentre + frac * BendPerSemitone), 0, 16383);
                Add(t, (byte)(PitchBend | c), value & 0x7F, value >> 7);
                Add(off, (byte)(PitchBend | c), BendCentre & 0x7F, BendCentre >> 7);
            }
            Add(t, on, key, Math.Max(1, (int)Math.Round((double)n.V)));
            Add(off, release, key, 0);
        }
        foreach (var (c, g) in programs)
            Add(0, (byte)(Program | c), g, 0);
        return events
            .OrderBy(x => x.E.Time)
            .ThenBy(x => KindOrder(x.E))
            .ThenBy(x => x.I)
            .Select(x => x.E)
            .ToList();
    }

    /// <summary>When the last note from <paramref name="offset"/> on ends, in seconds from
    /// the piece's start.</summary>
    public static double EndOf(IEnumerable<PlaybackNote> notes, double offset)
    {
        double end = offset;
        foreach (var n in notes)
        {
            if (n.T < offset - 0.001 || n.P < 0) continue;
            end = Math.Max(end, n.T + Math.Max(MinDuration, n.D));
        }
        return end;
    }

    /// <summary>The channels <paramref name="events"/> touch — what a stop has to silence. (A
    /// system message names no channel: its low four bits are its kind.)</summary>
    public static IReadOnlyList<int> ChannelsOf(IEnumerable<MidiOutEvent> events)
        => events.Where(e => e.Status < 0xF0).Select(e => e.Channel).Distinct().OrderBy(c => c).ToList();

    /// <summary>One point of a clock map: a time of the list played (seconds) and where the
    /// piece is then, in quarter notes from its start (<see cref="PlaybackBeat.Q"/>).</summary>
    public readonly record struct ClockPoint(double T, double Q);

    /// <summary>
    /// What a DAW syncs to while the list plays from <paramref name="offset"/> (owner's request
    /// 2026-11-28): the Song Position Pointer at the first sixteenth at or after the offset, then
    /// Start (at the piece's top) or Continue, then 24 Timing Clocks a quarter note — their times
    /// read off <paramref name="map"/> (the score's beats on the list's time, so a practice tempo,
    /// a count-in or a recording's pace is followed), straight between two of its points and on
    /// past the last at the last stretch's pace — up to <paramref name="end"/>, where the clock
    /// stops. Timed from the offset, as <see cref="From"/>'s events. Empty with fewer than two
    /// points that move forward.
    /// </summary>
    /// <remarks>
    /// The music between the offset and that sixteenth sounds before the DAW starts (less than a
    /// sixteenth): the pointer counts whole sixteenths, and a slave starts on the first clock after
    /// Start / Continue. A place past the pointer's reach (16383 sixteenths — 34 minutes at a
    /// quarter of 120) sends no clock at all.
    /// </remarks>
    public static List<MidiOutEvent> Clock(IReadOnlyList<ClockPoint> map, double offset, double end)
    {
        var points = map.Where(p => double.IsFinite(p.T) && double.IsFinite(p.Q)).OrderBy(p => p.T).ToList();
        // (each point after the first must move the piece forward: a jump back — a loop's next round —
        // is no map a clock can count)
        for (int i = 1; i < points.Count; i++)
            if (points[i].Q <= points[i - 1].Q || points[i].T <= points[i - 1].T)
                return [];
        if (points.Count < 2)
            return [];
        var events = new List<MidiOutEvent>();
        double q0 = QuarterAt(points, offset);
        int sixteenth = Math.Max(0, (int)Math.Ceiling(q0 * 4 - 1e-6));
        if (sixteenth > 16383)
            return [];
        double from = TimeAt(points, sixteenth / 4.0) - offset;
        if (from < 0) from = 0;
        events.Add(new MidiOutEvent(Math.Round(Math.Max(0, from - 0.001), 6), SongPosition, (byte)(sixteenth & 0x7F), (byte)(sixteenth >> 7)));
        events.Add(new MidiOutEvent(Math.Round(Math.Max(0, from - 0.001), 6), sixteenth == 0 ? Start : Continue, 0, 0));
        double last = end - offset;
        for (long k = 0; ; k++)
        {
            double t = TimeAt(points, sixteenth / 4.0 + (double)k / ClocksPerQuarter) - offset;
            if (t > last + 1e-9) break;
            events.Add(new MidiOutEvent(Math.Round(Math.Max(0, t), 6), ClockTick, 0, 0));
        }
        events.Add(new MidiOutEvent(Math.Round(Math.Max(0, last), 6), StopClock, 0, 0));
        return events;
    }

    /// <summary><see cref="From"/>'s events and <see cref="Clock"/>'s together, in the one order.</summary>
    public static List<MidiOutEvent> Merge(List<MidiOutEvent> notes, List<MidiOutEvent> clock)
        => clock.Count == 0 ? notes
            : notes.Select((e, i) => (E: e, I: i)).Concat(clock.Select((e, i) => (E: e, I: notes.Count + i)))
                .OrderBy(x => x.E.Time).ThenBy(x => KindOrder(x.E)).ThenBy(x => x.I).Select(x => x.E).ToList();

    private static double QuarterAt(List<ClockPoint> p, double t)
    {
        int i = 0;
        while (i < p.Count - 2 && t > p[i + 1].T) i++;
        var (a, b) = (p[i], p[i + 1]);
        return a.Q + (t - a.T) * (b.Q - a.Q) / (b.T - a.T);
    }

    private static double TimeAt(List<ClockPoint> p, double q)
    {
        int i = 0;
        while (i < p.Count - 2 && q > p[i + 1].Q) i++;
        var (a, b) = (p[i], p[i + 1]);
        return a.T + (q - a.Q) * (b.T - a.T) / (b.Q - a.Q);
    }

    /// <summary>What a stop sends a channel: every note off, every sound off, the wheel
    /// centred — a synth left with a note hanging is the one thing a MIDI player must not do.</summary>
    public static IEnumerable<MidiOutEvent> Silence(int channel)
    {
        yield return new MidiOutEvent(0, (byte)(Control | channel), Sustain, 0);
        yield return new MidiOutEvent(0, (byte)(Control | channel), AllNotesOff, 0);
        yield return new MidiOutEvent(0, (byte)(Control | channel), AllSoundOff, 0);
        yield return new MidiOutEvent(0, (byte)(PitchBend | channel), BendCentre & 0x7F, BendCentre >> 7);
    }
}
