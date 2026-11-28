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

namespace LilySharp.Core.Playback;

// The answer of the editor's lilysharp/playback request and of each file its export renders — the
// notes a score plays, in seconds, with what a player needs to sound them as the preview does.
// Here, not in the language server, since session 1421: `lysc wav` renders the same list
// (docs/mix-engine-design.md §4.7), and the CLI references the core alone.
//
// The JSON is the wire's: the property names are the letters the page reads, and a member the
// answer leaves out is left out by its ShouldSerializeX method — Newtonsoft's convention, which
// the language server's formatter honours with no attribute and no reference from here
// (PlaybackWireTests holds it to that). A preview's answer is as large as a keystroke's price.
/// <summary>One playable note, in SECONDS (tempo map already applied).</summary>
public class PlaybackNote
{
    /// <summary>The <see cref="P"/> of an entry that is the sustain pedal changing on channel
    /// <see cref="C"/>, at <see cref="T"/>. It travels in the list as a metronome click does (no
    /// source position), so the practice tempo, a muted part, a loop and a count-in move it with
    /// the notes (docs/pedal-playback-design.md).</summary>
    public const double PedalPitch = -1;

    public double T { get; set; }   // onset (s)
    public double D { get; set; }   // duration (s)
    public double P { get; set; }   // MIDI pitch (fractional for quarter tones); PedalPitch = a pedal change, no note
    public int V { get; set; }      // velocity 0-127; of a pedal change, its value: 127 down, 0 up
    public int S { get; set; }      // source offset (-1 = none) for follow-along highlight
    public int O { get; set; }      // printed-copy ordinal of this onset among same-S copies
    public int I { get; set; }      // timbre family for the preview's fallback oscillator synth
    /// <summary>The MIDI channel (0-15) the .mid export plays the note on — the part's
    /// (<c>MidiExporter.SplitIntoPartTracks</c>); 9 is the GM drum channel. The preview's
    /// SoundFont synth plays the note on this channel, so a part keeps one sound.</summary>
    public int C { get; set; }
    /// <summary>The General MIDI program (0-127) of the note's channel — the part's
    /// <c>midiInstrument</c>, else its preset's default, else 0 (<c>MidiTrack.Program</c>);
    /// 0 on the drum channel, where the program is not read.</summary>
    public int G { get; set; }
    /// <summary>The note's track: its index in <see cref="PlaybackResponse.Parts"/> — what the
    /// preview's part switches mute it by (owner's request 2026-10-25).</summary>
    public int N { get; set; }
    /// <summary>Which stroke of its chord this is (<c>MidiNote.Strike</c>), in a chord row that
    /// plays a strokes part — what the preview's loop tells a later stroke from a repeat by.</summary>
    public int K { get; set; }
    /// <summary>A note of a SUNG part in a section none of its voices sings (a singer line's
    /// <c>in</c> left it to nobody): the part's instrument plays it, though the part is a voice
    /// (owner's decision 2026-11-12; <c>Midi.SungVoices.Unsung</c>). False everywhere else.</summary>
    public bool U { get; set; }
    /// <summary>A light, not a note: a `%` lit for the bars it sounds (<c>MidiNote.Percent</c>;
    /// owner's request 2026-11-16) — its <see cref="S"/> and <see cref="O"/> the mark's, its
    /// <see cref="T"/> and <see cref="D"/> the bars'. Nothing sounds it (<see cref="P"/> 0,
    /// <see cref="V"/> 0); the follow-along lights it, a video too.</summary>
    public bool L { get; set; }
    /// <summary>A light the editor's text shows and the score does not: a rest, lit in the text
    /// while it lasts (owner's request 2026-11-17; <c>MidiTrack.TextMarks</c>) — always with
    /// <see cref="L"/>. False everywhere else, and then not written.</summary>
    public bool E { get; set; }
    public bool ShouldSerializeE() => E;
    /// <summary>The bar the note is printed in, from 0 (a pickup is bar 0) as the page numbers its
    /// measures (<c>MidiNote.PrintedBar</c>): the preview's A-B repeat picks its bars by it
    /// (docs/ab-repeat-design.md). -1 where unknown (a pedal change).</summary>
    public int M { get; set; } = -1;
    /// <summary>Of a note a `%` sounds (its <see cref="S"/> and <see cref="O"/> are the mark's, so the
    /// mark lights): the source offset of the note it plays again. What the preview's loop and A-B
    /// repeat tell the bar's notes apart by — without it, every note of the bar after its pitch's
    /// first was taken for a repeat and dropped (owner's report 2026-11-17: only the first beat of
    /// a `%` bar sounded). Null everywhere else, and then not written.</summary>
    public int? Q { get; set; }
    public bool ShouldSerializeQ() => Q != null;
    /// <summary>WHO sings the note's section, in a sung part with several singer lines: the keys
    /// of the voices that sing there (<c>SungVoiceDto.Key</c>; <c>Midi.SungVoices.SungBy</c>).
    /// The editor, which knows what this machine can sing, plays on the instrument a section all
    /// of whose singers are missing while another line of the part sings (found 2026-11-13: it
    /// stayed silent). Null everywhere else — a part with one voice, an unsung section
    /// (<see cref="U"/>), a part that is played — and then not written.</summary>
    public string[]? W { get; set; }
    public bool ShouldSerializeW() => W != null;
    /// <summary>The level of the note's line (its fader times the file's mix, 1 as written) —
    /// set by the EDITOR, never the server, on a list it hands a MIDI output
    /// (<c>lilysharp/midiOut/play</c>): sent as the channel's CC 7, the velocity kept (owner's
    /// request 2026-11-28: a sampled instrument's velocity is its timbre). Null otherwise.</summary>
    public double? A { get; set; }
    public bool ShouldSerializeA() => A != null;
    /// <summary>…and where the line stands, −1 left to 1 right, where the file's mix is known:
    /// the channel's CC 10. Null otherwise.</summary>
    public double? X { get; set; }
    public bool ShouldSerializeX() => X != null;
}

/// <summary>One metronome beat: when (seconds) and whether it opens a bar.</summary>
public class PlaybackBeat
{
    public double T { get; set; }
    /// <summary>The bar's first beat, clicked louder.</summary>
    public bool A { get; set; }
    /// <summary>Where the beat stands in quarter notes from the piece's start (repeats played
    /// out, as the times are) — what a MIDI output's clock counts: the editor hands the beats,
    /// on the time of the list it plays, to <c>lilysharp/midiOut/play</c>, and the server sends
    /// 24 clocks a quarter and the Song Position Pointer from them (owner's request 2026-11-28:
    /// a DAW follows Lily#'s tempo and place).</summary>
    public double Q { get; set; }
}

/// <summary>One row of the mix a score sounds with (<c>Semantics.MixStrip</c>): a line and what
/// the file's <c>mix</c> sets of it. A setting not written is null and not sent.</summary>
public class PlaybackMixLine
{
    /// <summary><c>part</c>, <c>chords</c>, <c>voice</c>, <c>recording</c> or <c>master</c>.</summary>
    public string Kind { get; set; } = "";
    /// <summary>The part or chord track as the row names it; empty for the recording and the master.</summary>
    public string Name { get; set; } = "";
    /// <summary>The line's name among <see cref="PlaybackResponse.Parts"/> — a part's own, a
    /// chord track's with <c> (chords)</c> after it — or, of a voice, the part it sings; null for
    /// the recording and the master.</summary>
    public string? Track { get; set; }
    public bool ShouldSerializeTrack() => Track != null;
    /// <summary>The fader in dB (<c>MixPlan.MinDb</c>, silence, to <c>MixPlan.MaxDb</c>).</summary>
    public double? Volume { get; set; }
    public bool ShouldSerializeVolume() => Volume != null;
    /// <summary>The fader as a gain: 1 as written, 0 silent (<c>MixPlan.GainOf</c>).</summary>
    public double? Gain { get; set; }
    public bool ShouldSerializeGain() => Gain != null;
    /// <summary>The place between the speakers: -1 left, 0 the middle, 1 right.</summary>
    public double? Pan { get; set; }
    public bool ShouldSerializePan() => Pan != null;
    /// <summary>The line's switch (<c>Semantics.MixStrip.On</c>): false, <c>off</c> — it does not sound; true, <c>on</c> —
    /// it does, a part the score does not sound too. Null, neither written: as the score has it.</summary>
    public bool? On { get; set; }
    public bool ShouldSerializeOn() => On != null;
}

/// <summary>The mix a score sounds with, and the mixes the file names (docs/mix-engine-design.md §4).</summary>
public class PlaybackMix
{
    /// <summary>The named mix <see cref="Lines"/> was read from; null for the file's unnamed
    /// one (with the score's own rows over it), or none.</summary>
    public string? Name { get; set; }
    /// <summary>The named mix the SCORE asks for, whatever was asked to be heard
    /// (<c>PlaybackParams.MixName</c>); null when it names none.</summary>
    public string? Own { get; set; }
    /// <summary>The file's named mixes, in document order.</summary>
    public string[] Names { get; set; } = [];
    /// <summary>The rows, each line once, in the order first written.</summary>
    public PlaybackMixLine[] Lines { get; set; } = [];
}

/// <summary>Response for the lilysharp/playback request.</summary>
public class PlaybackResponse
{
    /// <summary>The mix the score sounds with — the file's <c>mix</c> blocks as the score reads
    /// them, or the named one asked for (<c>PlaybackParams.MixName</c>). Its lines are
    /// the file's: a row of a part this score does not sound is among them, and names no track
    /// of <see cref="Parts"/>.</summary>
    public PlaybackMix? Mix { get; set; }
    public PlaybackNote[]? Notes { get; set; }
    /// <summary>What the editor's text lights while it plays besides the notes (owner's requests
    /// 2026-11-17): the rests, the form's section names and the syllables sung — each a light
    /// (<see cref="PlaybackNote.L"/>, <see cref="PlaybackNote.E"/>), in time order. Apart from
    /// <see cref="Notes"/>, which the exports and every reader of the notes take as they are; the
    /// editor puts them among the notes it plays, where the page's timing reaches them too.</summary>
    public PlaybackNote[]? Lights { get; set; }
    public bool ShouldSerializeLights() => Lights != null;
    /// <summary>The name of each track the notes play on (<see cref="PlaybackNote.N"/>): a part's,
    /// a chord row's (<c>NAME (chords)</c>), in the export's track order.</summary>
    public string[]? Parts { get; set; }
    /// <summary>The names among <see cref="Parts"/> of the parts the score does NOT sound — the
    /// file's other parts in this score's form, appended after the score's tracks with their
    /// notes, for the practice menu to turn on; the editor plays them only when it does (owner's
    /// request 2026-11-08). Empty for a file with no score.</summary>
    public string[]? Extra { get; set; }
    /// <summary>The parts the score SINGS — a voice asked for, shown on a staff with a lyrics row under it that sings
    /// the part — and the parts it PLAYS — shown on a staff with no words under it; a part may be
    /// both, on two staves (<c>Svg.Collector.SungStaves</c>, owner's decision 2026-11-08). The
    /// editor lets a voice stand in for the instrument only where the part is sung and not
    /// played.</summary>
    public string[]? Sung { get; set; }
    public string[]? Played { get; set; }
    /// <summary>The beats a metronome clicks, in seconds: one per beat of the meter in force,
    /// the first of each bar accented.</summary>
    public PlaybackBeat[]? Beats { get; set; }
    /// <summary>The names the score's rows show, top to bottom — each staff's, tab's or chord row's
    /// part or track as written (a chord row folded onto the staff below it before that staff's part), each once — so
    /// that a list of the parts can go as the page does (Shosa's request 5: the stems' order,
    /// <c>lilysharp/playback</c>'s <see cref="Parts"/> being the tracks' own order). A chord
    /// track's playback name is this name with " (chords)" after it.</summary>
    public string[]? Rows { get; set; }
    /// <summary>Where the music's last bar ends, in seconds: its closing bar line, or the end of the
    /// meter's bar the last note ends in — the last of the bars a loop rounds to.</summary>
    public double BarEnd { get; set; }
    public string? Error { get; set; }
}

/// <summary>One WAV, MP3 or MP4 the editor writes: where it goes, and its score's notes as
/// <c>lilysharp/playback</c> gives them (<c>ExportParams.PlaybackOnly</c>).</summary>
public class PlaybackExport
{
    public string OutputPath { get; set; } = "";
    public PlaybackNote[] Notes { get; set; } = [];
    /// <summary>The notes' tracks by <see cref="PlaybackNote.N"/> — the practice menu silences a
    /// part by its name (<see cref="PlaybackResponse.Parts"/>).</summary>
    public string[] Parts { get; set; } = [];
    /// <summary>The parts the score does not sound, off unless the menu turned them on
    /// (<see cref="PlaybackResponse.Extra"/>).</summary>
    public string[] Extra { get; set; } = [];
    /// <summary>The parts the score sings and plays (<see cref="PlaybackResponse.Sung"/>): the
    /// editor mixes a sung part's voice into the file in its instrument's place.</summary>
    public string[] Sung { get; set; } = [];
    public string[] Played { get; set; } = [];
    /// <summary>The beats the metronome and the count-in click (<see cref="PlaybackResponse.Beats"/>).</summary>
    public PlaybackBeat[] Beats { get; set; } = [];
    /// <summary>Where the music's last bar ends (<see cref="PlaybackResponse.BarEnd"/>): with the
    /// beats, the score's bars that a recording beside the chart lines up with — the editor mixes
    /// the recording in as the preview plays it (docs/recording-design.md §7).</summary>
    public double BarEnd { get; set; }
    /// <summary>The names the score's rows show, top to bottom (<see cref="PlaybackResponse.Rows"/>).</summary>
    public string[] Rows { get; set; } = [];
    /// <summary>The mix the score sounds with (<see cref="PlaybackResponse.Mix"/>): the editor
    /// applies each line's volume and place to the file it renders, under the practice menu's
    /// faders (docs/mix-engine-design.md §4).</summary>
    public PlaybackMix? Mix { get; set; }
    /// <summary>The score's name, as <c>VideoFramesParams.Score</c> names it back for an
    /// MP4's pictures: "" for the unnamed score, null for a file that declares none.</summary>
    public string? Score { get; set; }
}
