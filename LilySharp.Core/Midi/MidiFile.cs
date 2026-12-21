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

namespace LilySharp.Core.Midi;

/// <summary>
/// Represents a MIDI track containing notes and events.
/// </summary>
public class MidiTrack
{
    /// <summary>The track name (written as an MIDI track-name meta event).</summary>
    public string Name { get; set; } = "";
    /// <summary>The MIDI channel (0-based) this track's events are emitted on.</summary>
    public int Channel { get; set; }
    /// <summary>The General MIDI program (0-based) sent at tick 0 on every channel the track's
    /// pitched notes use, or null to send none (the conductor track, a drum-only track).</summary>
    public int? Program { get; set; }

    /// <summary>The program <paramref name="note"/> sounds with: the instrument the part changed
    /// to in the music (<see cref="MidiNote.Instrument"/>, <c>instrument piccolo</c>) when it names
    /// a General MIDI sound, else the track's <see cref="Program"/>. Null where the track sends none.</summary>
    public int? ProgramOf(MidiNote note)
        => Program is null ? null
            : note.Instrument is { } preset && Svg.Model.InstrumentDefaults.GetMidiProgram(preset) is int changed ? changed
            : Program;

    /// <summary>What sounds the track, by name (an instrument-name meta event, 0x04), or null:
    /// the voice that sings it (<see cref="MidiForFile"/>). The preview does not read it.</summary>
    public string? Instrument { get; set; }
    /// <summary>The piece's copyright line (a copyright-notice meta event, 0x02, the track's
    /// first event at tick 0), or null — on the first track of a written file only
    /// (<see cref="MidiForFile"/>; owner's decision 2026-11-13). The preview does not read it.</summary>
    public string? Copyright { get; set; }
    /// <summary>The notes played on this track.</summary>
    public List<MidiNote> Notes { get; } = [];
    /// <summary>The tempo changes on this track.</summary>
    public List<TempoChange> TempoChanges { get; } = [];
    /// <summary>The time-signature changes on this track.</summary>
    public List<TimeSignatureChange> TimeSignatures { get; } = [];
    /// <summary>The key signatures on this track, each a tick and its sharps (flats below zero),
    /// written as key-signature meta events (0x59, major). Only a written file has them
    /// (<see cref="MidiForFile"/>): what reads a .mid spells its notes by them.</summary>
    public List<(int Tick, int Fifths)> KeySignatures { get; } = [];
    /// <summary>The lyric events on this track.</summary>
    public List<LyricEvent> Lyrics { get; } = [];
    /// <summary>The pedals' changes on this track's channel, in tick order — the sustain pedal's,
    /// and the sostenuto's and the soft pedal's on their own controllers
    /// (<see cref="PedalChange.Controller"/>). The notes keep
    /// their written lengths: the checks read those, and a DAW edits the pedal as a pedal.</summary>
    public List<PedalChange> Pedals { get; } = [];
    /// <summary>The places in the text the editor lights while their music lasts — this track's
    /// rests, and (on the first track) the form's section names — as played (the repeats laid
    /// out; owner's requests 2026-11-17). Nothing sounds them, and a written file has none.</summary>
    public List<TextMark> TextMarks { get; } = [];
    /// <summary>Markers (meta event 0x06): a tick and its words — the sections' names on a tempo
    /// map for a DAW (<see cref="TempoMapForDaw"/>), which a DAW shows on its timeline. Only that
    /// file has them; the preview does not read them.</summary>
    public List<(int Tick, string Text)> Markers { get; } = [];

    /// <summary>The longest quarter a Set Tempo meta event can say: three bytes of microseconds,
    /// about 3.58 beats a minute.</summary>
    public const int MaxMicrosecondsPerBeat = 0xFF_FFFF;

    /// <summary>
    /// Sets the tempo from <paramref name="tick"/> on: ONE event per moment — a tempo already
    /// at that tick is replaced (the last writer wins), and a tempo equal to the one in force
    /// before it writes nothing. The list stays in tick order.
    /// </summary>
    /// <remarks>
    /// The value is held to 1..<see cref="MaxMicrosecondsPerBeat"/>, what the event can say.
    /// LILYPOND-REF: lily/tempo-performer.cc:60-68 Tempo_performer::process_music — an
    /// Audio_tempo only when tempoWholesPerMinute differs from the last one announced.
    /// Until 2026-10-03 the exporter appended every tempo it met, so the file opened with
    /// the 120 the exporter seeds and the book's own tempo at the same tick 0.
    /// </remarks>
    public void SetTempo(int tick, int microsecondsPerBeat)
    {
        // The Set Tempo meta event holds three bytes: a tempo past them is held at the edge, never
        // wrapped (review 2026-12-21: under about 3.58 bpm the low three bytes made another tempo).
        microsecondsPerBeat = Math.Clamp(microsecondsPerBeat, 1, MaxMicrosecondsPerBeat);
        int at = LastAtOrBefore(TempoChanges, tick, t => t.Tick);
        if (at >= 0 && TempoChanges[at].Tick == tick)
        {
            TempoChanges[at] = new TempoChange(tick, microsecondsPerBeat);
            return;
        }
        if (at >= 0 && TempoChanges[at].MicrosecondsPerBeat == microsecondsPerBeat)
            return;
        TempoChanges.Insert(at + 1, new TempoChange(tick, microsecondsPerBeat));
    }

    /// <summary>
    /// Sets the meter from <paramref name="tick"/> on: ONE event per moment — a meter already
    /// at that tick is replaced (the last writer wins). A meter equal to the one in force is
    /// written when asked for: the caller decides whether a boundary that changes nothing
    /// writes (it does not, MidiExporter.PlaySection) and whether a written <c>time</c>
    /// does (it does, as LilyPond's performer emits on a \time event even when the fraction
    /// is unchanged). The list stays in tick order.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/time-signature-performer.cc:102-115 Time_signature_performer::process_music
    /// — one Audio_time_signature per timestep. Until 2026-10-03 every PART's walk through a
    /// section added the section's meter, so a five-part book carried each change five
    /// times at one tick.
    /// </remarks>
    public void SetTimeSignature(int tick, int numerator, int denominator)
    {
        int at = LastAtOrBefore(TimeSignatures, tick, t => t.Tick);
        if (at >= 0 && TimeSignatures[at].Tick == tick)
        {
            TimeSignatures[at] = new TimeSignatureChange(tick, numerator, denominator);
            return;
        }
        TimeSignatures.Insert(at + 1, new TimeSignatureChange(tick, numerator, denominator));
    }

    /// <summary>The last tick this track sounds or says anything at: a note's release, a
    /// tempo, a meter, a lyric. Zero for an empty track.</summary>
    public int LastTick
    {
        get
        {
            int last = 0;
            foreach (var n in Notes) last = Math.Max(last, n.StartTick + n.DurationTicks);
            foreach (var t in TempoChanges) last = Math.Max(last, t.Tick);
            foreach (var t in TimeSignatures) last = Math.Max(last, t.Tick);
            foreach (var l in Lyrics) last = Math.Max(last, l.Tick);
            foreach (var m in Markers) last = Math.Max(last, m.Tick);
            return last;
        }
    }

    // The index of the last entry at or before `tick` in a tick-ordered list, or -1.
    private static int LastAtOrBefore<T>(List<T> list, int tick, Func<T, int> tickOf)
    {
        int at = -1;
        for (int i = 0; i < list.Count && tickOf(list[i]) <= tick; i++)
            at = i;
        return at;
    }
}

/// <summary>
/// Represents a complete MIDI file.
/// </summary>
public class MidiFile
{
    /// <summary>The default resolution of 480 ticks per quarter note.</summary>
    public const int DefaultTicksPerQuarter = 480;

    /// <summary>The timing resolution in ticks per quarter note.</summary>
    public int TicksPerQuarterNote { get; set; } = DefaultTicksPerQuarter;
    /// <summary>The tracks contained in this MIDI file.</summary>
    public List<MidiTrack> Tracks { get; } = [];

    /// <summary>
    /// The ticks the bar lines stand at, as the music plays (every part's, repeats unfolded) —
    /// where the bars begin, a pickup's end the first of them. Not written to .mid files: the
    /// preview's metronome accents them and its loop rounds whole bars by them (owner's report
    /// 2026-10-25: a pickup no meter change marked shifted the accents).
    /// </summary>
    public SortedSet<int> BarTicks { get; } = [];

    /// <summary>The ticks the sections begin at as the music plays, each with its section's name —
    /// the composition checks read a section's end by them. Not written to .mid files.</summary>
    public SortedDictionary<int, string> SectionStarts { get; } = [];

    /// <summary>The ticks a key begins at as the music plays, each with the pitch class of its
    /// major scale's tonic AS IT SOUNDS (the file's and the score's <c>transpose</c>
    /// in; a minor key's is its relative major's) — the scale a voice that sings a third above
    /// steps along (<see cref="SungVoices"/>). Not written to .mid files.</summary>
    public SortedDictionary<int, int> KeyStarts { get; } = [];

    /// <summary>Each part's own keys, as <see cref="KeyStarts"/> holds the piece's: the ticks its
    /// blocks open at and its music changes key at, each with its major scale's tonic as the part
    /// sounds (its transposition in). A written .mid states them on the part's track where they
    /// are not the piece's (<see cref="MidiForFile"/>).</summary>
    public Dictionary<string, SortedDictionary<int, int>> PartKeyStarts { get; } = new(StringComparer.Ordinal);

    /// <summary>The piece's end: the last tick any track sounds or says anything at.
    /// Every track's end-of-track stands here (<see cref="WriteTo"/>).</summary>
    public int EndTick => Tracks.Count == 0 ? 0 : Tracks.Max(t => t.LastTick);

    /// <summary>
    /// Writes the MIDI file to a stream.
    /// </summary>
    /// <remarks>
    /// Every track runs to the PIECE's end, not to its own last event: a conductor track
    /// whose last meter change is in the middle of the piece, or a part that rests through
    /// the last bars, still ends where the music ends, so a player or a DAW reading the
    /// tracks' lengths sees one piece of one length.
    /// LILYPOND-REF: lily/staff-performer.cc:219-227 Staff_performer::finalize — every
    /// audio staff's end_mom_ is the performance's end moment — and
    /// lily/midi-walker.cc:77-82 Midi_walker::finalize — the end-of-track is pushed at
    /// end_tick minus the track's last tick. Until 2026-10-03 each track ended at its own
    /// last event (a delta of 0 before the end-of-track).
    /// </remarks>
    public void WriteTo(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        WriteHeader(writer);
        var channelPlans = PlanQuarterToneChannels();
        int end = EndTick;
        for (int i = 0; i < Tracks.Count; i++)
        {
            WriteTrack(writer, Tracks[i], channelPlans[i], end);
        }
    }

    /// <summary>
    /// MPE-lite channel plan for quarter tones: pitch bend is CHANNEL-wide, so
    /// a bent note sharing its channel with a simultaneous plain note would
    /// bend both. Each track's bent notes move to an auxiliary channel per
    /// bend value (¼-up and ¼-down each get their own), leaving the main
    /// channel clean; if the 16-channel space runs out, the affected notes
    /// fall back to in-channel bends (correct for monophonic lines).
    /// Returns, per track, the per-note output channel (null = no overrides).
    /// </summary>
    private List<int[]?> PlanQuarterToneChannels()
    {
        var used = new HashSet<int> { 9 }; // GM percussion stays reserved
        foreach (var t in Tracks)
            used.Add(t.Channel);
        var free = new Queue<int>(Enumerable.Range(0, 16).Where(c => !used.Contains(c)));

        var plans = new List<int[]?>(Tracks.Count);
        foreach (var t in Tracks)
        {
            if (t.Channel == 9 || !t.Notes.Any(n => n.QuarterBend != 0))
            {
                plans.Add(null);
                continue;
            }
            var auxByBend = new Dictionary<int, int>();
            var plan = new int[t.Notes.Count];
            for (int i = 0; i < t.Notes.Count; i++)
            {
                var n = t.Notes[i];
                if (n.QuarterBend == 0)
                {
                    plan[i] = n.Channel;
                    continue;
                }
                if (!auxByBend.TryGetValue(n.QuarterBend, out int aux))
                {
                    aux = free.Count > 0 ? free.Dequeue() : n.Channel;
                    auxByBend[n.QuarterBend] = aux;
                }
                plan[i] = aux;
            }
            plans.Add(plan);
        }
        return plans;
    }

    /// <summary>
    /// Saves the MIDI file to disk.
    /// </summary>
    public void Save(string path)
    {
        using var stream = File.Create(path);
        WriteTo(stream);
    }

    private void WriteHeader(BinaryWriter writer)
    {
        writer.Write((byte)'M');
        writer.Write((byte)'T');
        writer.Write((byte)'h');
        writer.Write((byte)'d');
        WriteBigEndian32(writer, 6);
        WriteBigEndian16(writer, 1);
        WriteBigEndian16(writer, (ushort)Tracks.Count);
        WriteBigEndian16(writer, (ushort)TicksPerQuarterNote);
    }

    private void WriteTrack(BinaryWriter writer, MidiTrack track, int[]? channelPlan, int endTick)
    {
        using var trackStream = new MemoryStream();
        using var trackWriter = new BinaryWriter(trackStream);

        var events = BuildEventList(track, channelPlan);

        // The copyright notice: the first event of the track, at tick 0 (the Standard MIDI
        // File's place for it: the first track, before any other event).
        if (!string.IsNullOrEmpty(track.Copyright))
        {
            WriteVariableLength(trackWriter, 0);
            trackWriter.Write((byte)0xFF);
            trackWriter.Write((byte)0x02);
            var copyrightBytes = System.Text.Encoding.UTF8.GetBytes(track.Copyright);
            WriteVariableLength(trackWriter, copyrightBytes.Length);
            trackWriter.Write(copyrightBytes);
        }

        int lastTick = 0;
        foreach (var evt in events)
        {
            int delta = evt.Tick - lastTick;
            WriteVariableLength(trackWriter, delta);

            switch (evt.Type)
            {
                case MidiEventType.ProgramChange:
                    trackWriter.Write((byte)(0xC0 | (evt.Channel & 0x0F)));
                    trackWriter.Write((byte)(evt.Data1 & 0x7F));
                    break;
                case MidiEventType.PedalUp:
                case MidiEventType.PedalDown:
                    trackWriter.Write((byte)(0xB0 | (evt.Channel & 0x0F)));
                    // The pedal's own controller: 64 sustain, 66 sostenuto, 67 soft (PedalChange).
                    trackWriter.Write((byte)evt.Data1);
                    trackWriter.Write((byte)(evt.Type == MidiEventType.PedalDown ? 127 : 0));
                    break;
                case MidiEventType.PitchBend:
                    trackWriter.Write((byte)(0xE0 | (evt.Channel & 0x0F)));
                    trackWriter.Write((byte)(evt.Data1 & 0x7F));
                    trackWriter.Write((byte)((evt.Data1 >> 7) & 0x7F));
                    break;
                case MidiEventType.NoteOn:
                    trackWriter.Write((byte)(0x90 | (evt.Channel & 0x0F)));
                    trackWriter.Write((byte)evt.Data1);
                    trackWriter.Write((byte)evt.Data2);
                    break;
                case MidiEventType.NoteOff:
                    trackWriter.Write((byte)(0x80 | (evt.Channel & 0x0F)));
                    trackWriter.Write((byte)evt.Data1);
                    trackWriter.Write((byte)0);
                    break;
                case MidiEventType.Tempo:
                    trackWriter.Write((byte)0xFF);
                    trackWriter.Write((byte)0x51);
                    trackWriter.Write((byte)0x03);
                    trackWriter.Write((byte)((evt.Data1 >> 16) & 0xFF));
                    trackWriter.Write((byte)((evt.Data1 >> 8) & 0xFF));
                    trackWriter.Write((byte)(evt.Data1 & 0xFF));
                    break;
                case MidiEventType.TimeSignature:
                    trackWriter.Write((byte)0xFF);
                    trackWriter.Write((byte)0x58);
                    trackWriter.Write((byte)0x04);
                    trackWriter.Write((byte)evt.Data1);
                    trackWriter.Write((byte)evt.Data2);
                    trackWriter.Write((byte)24);
                    trackWriter.Write((byte)8);
                    break;
                case MidiEventType.TrackName:
                    trackWriter.Write((byte)0xFF);
                    trackWriter.Write((byte)0x03);
                    var nameBytes = System.Text.Encoding.UTF8.GetBytes(track.Name ?? "");
                    WriteVariableLength(trackWriter, nameBytes.Length);
                    trackWriter.Write(nameBytes);
                    if (!string.IsNullOrEmpty(track.Instrument))
                    {
                        trackWriter.Write((byte)0x00);      // right after the name, at the same tick
                        trackWriter.Write((byte)0xFF);
                        trackWriter.Write((byte)0x04);
                        var instrumentBytes = System.Text.Encoding.UTF8.GetBytes(track.Instrument);
                        WriteVariableLength(trackWriter, instrumentBytes.Length);
                        trackWriter.Write(instrumentBytes);
                    }
                    break;
                case MidiEventType.KeySignature:
                    trackWriter.Write((byte)0xFF);
                    trackWriter.Write((byte)0x59);
                    trackWriter.Write((byte)0x02);
                    trackWriter.Write(unchecked((byte)(sbyte)evt.Data1));
                    trackWriter.Write((byte)0x00);
                    break;
                case MidiEventType.Lyric:
                    trackWriter.Write((byte)0xFF);
                    trackWriter.Write((byte)0x05); // Lyric meta event
                    var lyricBytes = System.Text.Encoding.UTF8.GetBytes(evt.Text ?? "");
                    WriteVariableLength(trackWriter, lyricBytes.Length);
                    trackWriter.Write(lyricBytes);
                    break;
                case MidiEventType.Marker:
                    trackWriter.Write((byte)0xFF);
                    trackWriter.Write((byte)0x06); // Marker meta event
                    var markerBytes = System.Text.Encoding.UTF8.GetBytes(evt.Text ?? "");
                    WriteVariableLength(trackWriter, markerBytes.Length);
                    trackWriter.Write(markerBytes);
                    break;
            }
            lastTick = evt.Tick;
        }

        // The end-of-track at the piece's end (Midi_walker::finalize's delta).
        WriteVariableLength(trackWriter, Math.Max(0, endTick - lastTick));
        trackWriter.Write((byte)0xFF);
        trackWriter.Write((byte)0x2F);
        trackWriter.Write((byte)0x00);

        trackWriter.Flush(); // ensure every buffered byte is in trackStream before length/ToArray

        writer.Write((byte)'M');
        writer.Write((byte)'T');
        writer.Write((byte)'r');
        writer.Write((byte)'k');
        WriteBigEndian32(writer, (int)trackStream.Length);
        writer.Write(trackStream.ToArray());
    }

    private List<MidiEvent> BuildEventList(MidiTrack track, int[]? channelPlan = null)
    {
        var events = new List<MidiEvent>();

        if (!string.IsNullOrEmpty(track.Name))
            events.Add(new MidiEvent(0, MidiEventType.TrackName, track.Channel, 0, 0));

        // The part's sound, at tick 0 on every channel its notes use: the track's own and any
        // quarter-tone auxiliary channel the plan moved bent notes to (a program change is
        // CHANNEL-wide, as the bend is). Channel 9 is the drum kit and takes none.
        if (track.Program is int program)
        {
            var channels = new SortedSet<int> { track.Channel };
            for (int ni = 0; ni < track.Notes.Count; ni++)
                channels.Add(channelPlan != null ? channelPlan[ni] : track.Notes[ni].Channel);
            channels.Remove(9);
            foreach (int ch in channels)
                events.Add(new MidiEvent(0, MidiEventType.ProgramChange, ch, program, 0));

            // An instrument change in the music (`instrument piccolo`): the program changes on
            // the note's channel where a note first sounds with another (MidiNote.Instrument). A
            // program change sorts before a note on at one tick (the event order below).
            var sounding = new Dictionary<int, int>();
            foreach (int ni in Enumerable.Range(0, track.Notes.Count).OrderBy(i => track.Notes[i].StartTick))
            {
                var note = track.Notes[ni];
                int ch = channelPlan != null ? channelPlan[ni] : note.Channel;
                if (ch == 9 || track.ProgramOf(note) is not int wanted)
                    continue;
                if ((sounding.TryGetValue(ch, out int had) ? had : program) == wanted)
                    continue;
                events.Add(new MidiEvent(note.StartTick, MidiEventType.ProgramChange, ch, wanted, 0));
                sounding[ch] = wanted;
            }
        }

        // The pedal on every channel the notes use, as the program is: it is channel-wide too.
        if (track.Pedals.Count > 0)
        {
            var pedalled = new SortedSet<int> { track.Channel };
            for (int ni = 0; ni < track.Notes.Count; ni++)
                pedalled.Add(channelPlan != null ? channelPlan[ni] : track.Notes[ni].Channel);
            pedalled.Remove(9);
            foreach (var pedal in track.Pedals)
                foreach (int ch in pedalled)
                    events.Add(new MidiEvent(pedal.Tick, pedal.Down ? MidiEventType.PedalDown : MidiEventType.PedalUp, ch, pedal.Controller, 0));
        }

        foreach (var tempo in track.TempoChanges)
            events.Add(new MidiEvent(tempo.Tick, MidiEventType.Tempo, 0, tempo.MicrosecondsPerBeat, 0));

        foreach (var ts in track.TimeSignatures)
        {
            // Denominator is a power of two; take its exact log2 via trailing-zero
            // count. Floating-point Math.Log2 can return e.g. 2.9999… for 8 and
            // truncate to 2.
            int denomPow = ts.Denominator > 0
                ? System.Numerics.BitOperations.TrailingZeroCount((uint)ts.Denominator)
                : 2;
            events.Add(new MidiEvent(ts.Tick, MidiEventType.TimeSignature, 0, ts.Numerator, denomPow));
        }

        // Quarter tones: on the standard ±2-semitone (±8192-unit) bend range,
        // 50 cents = 2048 units. The channel plan routes bent notes to auxiliary
        // channels
        // (bend set once per channel); the fallback keeps in-channel bends,
        // switching the value only when it changes. Bend events sort BEFORE
        // note-on at the same tick (enum order).
        // ⚠️ In the order the notes SOUND, as the program changes above: the track's list holds a
        // part's voices one after the other, so in list order the second voice's first note was
        // compared with the first voice's last bend and its own bend could go unwritten (external
        // review 2026-12-21, item 25).
        var channelBend = new Dictionary<int, int>();
        foreach (int ni in Enumerable.Range(0, track.Notes.Count).OrderBy(i => track.Notes[i].StartTick))
        {
            var note = track.Notes[ni];
            int channel = channelPlan != null ? channelPlan[ni] : note.Channel;
            int want = note.QuarterBend;
            if (channelBend.GetValueOrDefault(channel) != want)
            {
                events.Add(new MidiEvent(note.StartTick, MidiEventType.PitchBend,
                    channel, 8192 + want * 2048, 0));
                channelBend[channel] = want;
            }
        }
        AddNoteEvents(track, channelPlan, events);

        foreach (var (tick, fifths) in track.KeySignatures)
            events.Add(new MidiEvent(tick, MidiEventType.KeySignature, 0, fifths, 0));

        foreach (var lyric in track.Lyrics)
            if (!lyric.Held)        // a note a syllable is held over: no word to write
                events.Add(new MidiEvent(lyric.Tick, MidiEventType.Lyric, 0, 0, 0, lyric.Text));

        foreach (var (tick, text) in track.Markers)
            events.Add(new MidiEvent(tick, MidiEventType.Marker, 0, 0, 0, text));

        events.Sort((a, b) =>
        {
            int cmp = a.Tick.CompareTo(b.Tick);
            return cmp != 0 ? cmp : a.Type.CompareTo(b.Type);
        });

        return events;
    }

    /// <summary>
    /// Each note's on and off, with notes of one pitch on one channel that overlap played as
    /// LilyPond plays them: one MIDI channel can sound a pitch only once, and a note-off ends
    /// it whichever note it was written for.
    /// </summary>
    /// <remarks>
    /// LILYPOND-REF: lily/midi-walker.cc:88-147 Midi_walker::do_start_note — a note of a pitch
    /// already sounding MERGES with it when the two start together (one note-on, held to the
    /// later end), and otherwise INTERRUPTS it: the old note stops where the new one starts,
    /// and the new one sounds to the later of the two ends. Until the external review of
    /// 2026-12-21 (item 25) every note wrote its own on and off, so <c>voice { c'2 } { c'4 c'4 }</c>
    /// ended the half note with the first quarter's off, and a note struck again while a longer
    /// one rang was cut by the longer one's off later. Per track, as LilyPond's walker is per
    /// staff; per channel, since the channel is what a player sounds a pitch on.
    /// </remarks>
    private static void AddNoteEvents(MidiTrack track, int[]? channelPlan, List<MidiEvent> events)
    {
        var order = Enumerable.Range(0, track.Notes.Count).OrderBy(i => track.Notes[i].StartTick).ToArray();
        // (channel, pitch) → the note sounding there: its start and its end.
        var sounding = new Dictionary<(int Channel, int Pitch), (int Start, int Stop)>();
        foreach (int ni in order)
        {
            var note = track.Notes[ni];
            int channel = channelPlan != null ? channelPlan[ni] : note.Channel;
            int start = note.StartTick, stop = note.StartTick + note.DurationTicks;
            var key = (channel, note.Pitch);
            if (sounding.TryGetValue(key, out var held))
            {
                if (held.Stop > start && held.Start == start)
                {
                    sounding[key] = (held.Start, Math.Max(held.Stop, stop));   // merged
                    continue;
                }
                if (held.Stop > start)
                {
                    stop = Math.Max(held.Stop, stop);                         // interrupted
                    events.Add(new MidiEvent(start, MidiEventType.NoteOff, channel, note.Pitch, 0));
                }
                else
                    events.Add(new MidiEvent(held.Stop, MidiEventType.NoteOff, channel, note.Pitch, 0));
            }
            events.Add(new MidiEvent(start, MidiEventType.NoteOn, channel, note.Pitch, note.Velocity));
            sounding[key] = (start, stop);
        }
        foreach (var ((channel, pitch), held) in sounding)
            events.Add(new MidiEvent(held.Stop, MidiEventType.NoteOff, channel, pitch, 0));
    }

    private static void WriteBigEndian16(BinaryWriter writer, int value)
    {
        writer.Write((byte)((value >> 8) & 0xFF));
        writer.Write((byte)(value & 0xFF));
    }

    private static void WriteBigEndian32(BinaryWriter writer, int value)
    {
        writer.Write((byte)((value >> 24) & 0xFF));
        writer.Write((byte)((value >> 16) & 0xFF));
        writer.Write((byte)((value >> 8) & 0xFF));
        writer.Write((byte)(value & 0xFF));
    }

    private static void WriteVariableLength(BinaryWriter writer, int value)
    {
        if (value < 0) value = 0;
        var bytes = new List<byte> { (byte)(value & 0x7F) };
        value >>= 7;
        while (value > 0)
        {
            bytes.Add((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }
        bytes.Reverse();
        foreach (var b in bytes) writer.Write(b);
    }

    // ⚠️ THE ORDER IS THE SORT at a shared tick (BuildEventList): the track's name and its
    // program change come before any note it starts at tick 0 — a player sets the sound
    // before the first note-on — and a bend before the note-on it bends. A pedal changed on a
    // note lifts before the old notes end and presses before the new one starts, so it catches
    // the new chord and not the old.
    private enum MidiEventType { TrackName = 0, ProgramChange = 1, PedalUp = 2, NoteOff = 3, PitchBend = 4, PedalDown = 5, NoteOn = 6, Tempo = 7, TimeSignature = 8, Lyric = 9, KeySignature = 10, Marker = 11 }
    private readonly record struct MidiEvent(int Tick, MidiEventType Type, int Channel, int Data1, int Data2, string? Text = null);
}