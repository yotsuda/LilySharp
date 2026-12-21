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
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using LilySharp.Lsp;
using LilySharp.Lsp.MidiOut;
using Xunit;
using LilySharp.Core.Playback;

namespace LilySharp.Tests.Lsp;

/// <summary>
/// MIDI out (docs/playback-design.md §6, stage B): the note list the preview plays becomes
/// the channel messages a port is sent — the same events the webview's <c>toEvents</c> makes
/// (test/playbackCore.test.ts, mirrored here case for case) — and the player sends them as
/// their time comes, silences on a stop, and answers every failure as an error, never an
/// exception. The port is a recorder: no device is needed, and none is on the CI machines.
/// </summary>
public class MidiOutTests
{
    private static PlaybackNote Note(double t, double d, double p, int c = 0, int g = 0, int i = 0, int v = 90)
        => new() { T = t, D = d, P = p, V = v, S = (int)(10 * t), O = 0, I = i, C = c, G = g };

    private static string Kind(MidiOutEvent e) => (e.Status & 0xF0) switch
    {
        MidiOutEvents.NoteOn => "on",
        MidiOutEvents.NoteOff => "off",
        MidiOutEvents.Program => "program",
        MidiOutEvents.PitchBend => "bend",
        MidiOutEvents.Control => "control",
        _ => "?",
    };

    private static int BendValue(MidiOutEvent e) => e.Data1 | (e.Data2 << 7);

    // ---- the events (MidiOutEvents.From) ----

    [Fact]
    public void EachPitchedChannelsProgram_IsSetOnceFirst_AndDrumsGetNone()
    {
        var events = MidiOutEvents.From(
        [
            Note(0, 1, 60, c: 0, g: 40),
            Note(0, 1, 36, c: MidiOutEvents.DrumChannel, i: 9),
            Note(1, 1, 64, c: 1, g: 73),
            Note(2, 1, 62, c: 0, g: 40),
        ], 0);
        var programs = events.Where(e => Kind(e) == "program").Select(e => (e.Channel, (int)e.Data1)).ToList();
        Assert.Equal([(0, 40), (1, 73)], programs);
        Assert.Equal(["program", "program"], events.Take(2).Select(Kind));
        Assert.DoesNotContain(events, e => Kind(e) == "program" && e.Channel == MidiOutEvents.DrumChannel);
    }

    /// <summary>An instrument change in the music (<c>instrument piccolo</c>): the channel's
    /// program changes where a note of another starts, before that note — the webview's case
    /// of the same name.</summary>
    [Fact]
    public void AChannelsProgram_ChangesWhereANoteOfAnotherStarts()
    {
        var events = MidiOutEvents.From(
        [
            Note(0, 1, 72, c: 0, g: 73),
            Note(1, 1, 84, c: 0, g: 72),
            Note(2, 1, 84, c: 0, g: 72),
            Note(3, 1, 72, c: 0, g: 73),
        ], 0);
        Assert.Equal([(0.0, 73), (1.0, 72), (3.0, 73)],
            events.Where(e => Kind(e) == "program").Select(e => (e.Time, (int)e.Data1)));
        Assert.Equal(["off", "program", "on"], events.Where(e => e.Time == 1).Select(Kind));
    }

    [Fact]
    public void ANotesOff_ComesBeforeItsReStrike_AtTheSameInstant()
    {
        var events = MidiOutEvents.From([Note(0, 1, 60), Note(1, 1, 60)], 0);
        Assert.Equal(["off", "on"], events.Where(e => e.Time == 1).Select(Kind));
    }

    /// <summary>A note's end and its re-strike one instant apart in the last bit only — two C5
    /// eighths of a user's file at 162 bpm, stretched to the practice menu's 150% (2026-10-25):
    /// the off sorted after the on and silenced the second note.</summary>
    [Theory]
    [InlineData(0.5)]
    [InlineData(0.8)]
    [InlineData(1.2)]
    [InlineData(1.5)]
    public void ANotesOff_ComesBeforeItsReStrike_WhenTheirTimesDifferInTheLastBit(double speed)
    {
        double k = 1 / speed;
        var events = MidiOutEvents.From([Note(4.259255 * k, 0.1851850000000006 * k, 72), Note(4.44444 * k, 0.1851849999999997 * k, 72)], 0);
        Assert.Equal(["on", "off", "on", "off"], events.Where(e => Kind(e) is "on" or "off").Select(Kind));
    }

    [Fact]
    public void NotesBeforeTheOffset_AreDroppedWhole_AndTheRestTimedFromIt()
    {
        var notes = new[] { Note(0, 1, 60), Note(1, 1, 62), Note(2, 1, 64) };
        var ons = MidiOutEvents.From(notes, 1).Where(e => Kind(e) == "on").Select(e => (e.Time, (int)e.Data1)).ToList();
        Assert.Equal([(0.0, 62), (1.0, 64)], ons);
        Assert.Equal(3, MidiOutEvents.EndOf(notes, 1));
    }

    [Fact]
    public void AQuarterTone_BendsTheWheelUpFromTheKeyBelow_AndCentresItAfter()
    {
        var events = MidiOutEvents.From([Note(0, 1, 60.5)], 0);
        var bends = events.Where(e => Kind(e) == "bend").Select(e => (e.Time, BendValue(e))).ToList();
        Assert.Equal([(0.0, MidiOutEvents.BendCentre + 2048), (1.0, MidiOutEvents.BendCentre)], bends);
        var kinds = events.Select(Kind).ToList();
        Assert.True(kinds.IndexOf("bend") < kinds.IndexOf("on"));
        Assert.Equal(60, events.First(e => Kind(e) == "on").Data1);
    }

    [Fact]
    public void AnUnnamedChannel_TakesTheTimbresProgram_AndTheDrumFamilyTheDrumChannel()
    {
        Assert.Equal(MidiOutEvents.DrumChannel, MidiOutEvents.ChannelOf(-1, 9));
        Assert.Equal(0, MidiOutEvents.ChannelOf(-1, 3));
        Assert.Equal(48, MidiOutEvents.ProgramOf(-1, 3));
        Assert.Equal(40, MidiOutEvents.ProgramOf(40, 3));
        // The pitched channels in order, the drums on the drum channel; what a stop silences.
        var events = MidiOutEvents.From([Note(0, 1, 60, c: 2), Note(0, 1, 36, c: -1, i: 9)], 0);
        Assert.Equal([2, 9], MidiOutEvents.ChannelsOf(events));
    }

    [Fact]
    public void AShortNote_LastsThirtyMilliseconds_AndTheVelocityIsAtLeastOne()
    {
        var events = MidiOutEvents.From([Note(0, 0.001, 60, v: 0)], 0);
        Assert.Equal(0.03, events.First(e => Kind(e) == "off").Time);
        Assert.Equal(1, events.First(e => Kind(e) == "on").Data2);
    }

    // ---- a DAW's sync and the lines' levels (owner's request 2026-11-28) ----

    /// <summary>A line's level and place as the editor marks the notes (A, X): each channel's CC 7
    /// and CC 10 once, at the start, before its first note — the velocity the note's own.</summary>
    [Fact]
    public void ALinesLevelAndPlace_AreItsChannelsVolumeAndPan_AtTheStart_TheVelocityKept()
    {
        PlaybackNote Lined(double t, int c, double? a, double? x, int i = 0) { var n = Note(t, 0.5, 60, c: c, g: 40, i: i, v: 90); n.A = a; n.X = x; return n; }
        var events = MidiOutEvents.From([Lined(0, 0, 0.5, -0.2), Lined(0.5, 0, 0.9, 1), Lined(1, 1, 1, null), Lined(1, 9, 2, 0, i: 9)], 0);
        var controls = events.Where(e => Kind(e) == "control").Select(e => (e.Time, e.Channel, (int)e.Data1, (int)e.Data2)).ToList();
        Assert.Equal([(0.0, 0, 7, 71), (0.0, 0, 10, 51), (0.0, 1, 7, 100), (0.0, 9, 7, 127), (0.0, 9, 10, 64)], controls);
        // (before each channel's first note, with its program)
        var kinds = events.Where(e => e.Channel == 0).Select(Kind).ToList();
        Assert.Equal(["program", "control", "control", "on"], kinds.Take(4));
        Assert.All(events.Where(e => Kind(e) == "on"), e => Assert.Equal(90, e.Data2));
        // A list the editor did not mark: no CC at all, as before.
        Assert.DoesNotContain(MidiOutEvents.From([Note(0, 1, 60)], 0), e => Kind(e) == "control");
        Assert.Equal([0, 71, 100, 122, 127, 127], new[] { 0, 0.5, 1, 1.5, 2, 4 }.Select(MidiOutEvents.VolumeOf));
        Assert.Equal([0, 32, 64, 96, 127], new[] { -1, -0.5, 0, 0.5, 1 }.Select(MidiOutEvents.PanOf));
    }

    private static MidiOutEvents.ClockPoint P(double t, double q) => new(t, q);

    /// <summary>From the top at a quarter of 0.5 s: the pointer at 0, Start, a clock every 1/48 s,
    /// Stop at the end — the clock never in a channel's silence.</summary>
    [Fact]
    public void TheClock_FromTheTop_IsThePointerStartTwentyFourAQuarterAndStop()
    {
        var clock = MidiOutEvents.Clock([P(0, 0), P(0.5, 1), P(1, 2)], 0, 1);
        Assert.Equal((MidiOutEvents.SongPosition, 0, 0), (clock[0].Status, (int)clock[0].Data1, (int)clock[0].Data2));
        Assert.Equal(MidiOutEvents.Start, clock[1].Status);
        var ticks = clock.Where(e => e.Status == MidiOutEvents.ClockTick).Select(e => e.Time).ToList();
        Assert.Equal(49, ticks.Count);                           // 0 … 1 s, 48 steps
        Assert.Equal(1.0 / 48, ticks[1] - ticks[0], 5);
        Assert.Equal((MidiOutEvents.StopClock, 1.0), (clock[^1].Status, clock[^1].Time));
        Assert.Empty(MidiOutEvents.ChannelsOf(clock));
    }

    /// <summary>From the middle, with the tempo halving at quarter 2: the pointer at the next
    /// sixteenth, Continue, and the ticks follow the beats' times on the list.</summary>
    [Fact]
    public void TheClock_FromAPlace_ContinuesAtTheNextSixteenth_AndFollowsTheTempo()
    {
        // quarters 0–2 at 0.5 s each, then 1 s each
        var map = new[] { P(0, 0), P(0.5, 1), P(1, 2), P(2, 3), P(3, 4) };
        var clock = MidiOutEvents.Clock(map, 0.6, 3);
        // 0.6 s is quarter 1.2 → sixteenth 4.8 → the pointer at 5 (quarter 1.25, at 0.625 s)
        Assert.Equal(5, clock[0].Data1 | (clock[0].Data2 << 7));
        Assert.Equal(MidiOutEvents.Continue, clock[1].Status);
        var ticks = clock.Where(e => e.Status == MidiOutEvents.ClockTick).Select(e => e.Time).ToList();
        Assert.Equal(0.625 - 0.6, ticks[0], 6);
        // a tick's step: 0.5/24 before quarter 2, 1/24 after
        int at2 = ticks.FindIndex(t => t > 1 - 0.6 + 1e-9);
        // (the events' times are to the microsecond)
        Assert.Equal(0.5 / 24, ticks[1] - ticks[0], 5);
        Assert.Equal(1.0 / 24, ticks[at2 + 1] - ticks[at2], 5);
        // past the last beat, the last stretch's pace
        Assert.Equal(1.0 / 24, MidiOutEvents.Clock([P(0, 0), P(1, 1)], 0, 3).Where(e => e.Status == MidiOutEvents.ClockTick).Select(e => e.Time).Skip(30).Take(2).Aggregate((a, b) => b - a), 5);
    }

    /// <summary>A count-in before the music (the beats moved by it): the pointer at 0 and Start
    /// where the music starts, not at the list's zero.</summary>
    [Fact]
    public void TheClock_AfterACountIn_StartsWithTheMusic()
    {
        var clock = MidiOutEvents.Clock([P(2, 0), P(2.5, 1), P(3, 2)], 0, 3);
        Assert.Equal(0, clock[0].Data1 | (clock[0].Data2 << 7));
        Assert.Equal(MidiOutEvents.Start, clock[1].Status);
        Assert.Equal(2.0, clock.First(e => e.Status == MidiOutEvents.ClockTick).Time, 6);
        Assert.True(clock[1].Time < 2.0);
    }

    [Fact]
    public void NoClock_ForAMapThatJumpsBack_OrIsTooShort_OrPastThePointersReach()
    {
        Assert.Empty(MidiOutEvents.Clock([P(0, 0), P(1, 2), P(2, 0), P(3, 2)], 0, 3));   // a loop's next round
        Assert.Empty(MidiOutEvents.Clock([P(0, 0)], 0, 3));
        Assert.Empty(MidiOutEvents.Clock([P(0, 5000), P(1, 5100)], 0.5, 1));   // sixteenth 20200
    }

    /// <summary>Merged with the notes: the pointer and Start before the first note of the same
    /// instant, the clock's Stop after the last note's off.</summary>
    [Fact]
    public void TheClock_AndTheNotes_GoInTheOneOrder()
    {
        var notes = MidiOutEvents.From([Note(0, 1, 60, g: 40)], 0);
        var all = MidiOutEvents.Merge(notes, MidiOutEvents.Clock([P(0, 0), P(0.5, 1)], 0, 1));
        var statuses = all.Select(e => e.Status).ToList();
        Assert.Equal([MidiOutEvents.SongPosition, MidiOutEvents.Start, (byte)0xC0, (byte)0x90], statuses.Take(4));
        Assert.Equal(MidiOutEvents.StopClock, statuses[^1]);
        Assert.True(statuses.IndexOf(0x80) < statuses.Count - 1);
    }

    // ---- the player (MidiOutPlayer), on a recording port ----

    private sealed class Recorder : IMidiOutPort
    {
        public readonly List<(double At, byte Status, byte D1, byte D2)> Sent = [];
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public bool Disposed;
        public string Name { get; }
        public Recorder(string name) { Name = name; }
        public void Send(byte status, byte data1, byte data2)
        {
            lock (Sent) Sent.Add((Clock.Elapsed.TotalSeconds, status, data1, data2));
        }
        public void Dispose() => Disposed = true;
    }

    private static (MidiOutPlayer Player, List<Recorder> Opened) PlayerWithRecorder()
    {
        var opened = new List<Recorder>();
        var player = new MidiOutPlayer(name =>
        {
            if (name == "gone") throw new InvalidOperationException("MIDI output \"gone\" is not there");
            var r = new Recorder(name);
            opened.Add(r);
            return r;
        });
        return (player, opened);
    }

    [Fact]
    public void Play_SendsTheProgramThenTheNotes_InOrder_NeverEarly_AndTheEndIsTheLastOff()
    {
        var (player, opened) = PlayerWithRecorder();
        var (startedAt, end) = player.Play("Recorder", [Note(0, 0.05, 60, g: 40), Note(0.08, 0.05, 62, g: 40)], 0);
        Assert.Equal(0.13, end, 6);
        Assert.InRange(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - startedAt, 0, 2000);
        var port = Assert.Single(opened);
        SpinWait.SpinUntil(() => { lock (port.Sent) return port.Sent.Count >= 5; }, 3000);
        List<(double At, byte Status, byte D1, byte D2)> sent;
        lock (port.Sent) sent = [.. port.Sent];
        Assert.Equal(5, sent.Count);
        Assert.Equal((byte)0xC0, sent[0].Status);
        Assert.Equal(40, sent[0].D1);
        Assert.Equal([(0x90, 60), (0x80, 60), (0x90, 62), (0x80, 62)],
            sent.Skip(1).Select(s => ((int)s.Status, (int)s.D1)));
        // The clock: each event no earlier than its time (the recorder's clock started a
        // hair before the player's), and the whole within a generous second.
        var scheduled = new[] { 0, 0, 0.05, 0.08, 0.13 };
        for (int i = 0; i < scheduled.Length; i++)
            Assert.True(sent[i].At >= scheduled[i] - 0.002 && sent[i].At < scheduled[i] + 1.0,
                $"event {i} at {sent[i].At:F4}s for {scheduled[i]}s");
        player.Dispose();
    }

    [Fact]
    public void Stop_SilencesEveryChannelTouched_AndWakesTheThreadAtOnce()
    {
        var (player, opened) = PlayerWithRecorder();
        player.Play("Recorder", [Note(0, 0.02, 60, c: 3), Note(5, 1, 62, c: 3), Note(5, 1, 36, c: 9, i: 9)], 0);
        var port = opened[0];
        SpinWait.SpinUntil(() => { lock (port.Sent) return port.Sent.Count >= 3; }, 3000);
        var stopping = Stopwatch.StartNew();
        player.Stop();
        Assert.True(stopping.ElapsedMilliseconds < 1000, "the stop waited for the thread's sleep");
        List<(double At, byte Status, byte D1, byte D2)> sent;
        lock (port.Sent) sent = [.. port.Sent];
        // The program, the first note on and off; then the silence on 3 and 9 and nothing of the 5 s notes.
        var silence = sent.Skip(3).ToList();
        Assert.Equal([0xB3, 0xB3, 0xB3, 0xE3, 0xB9, 0xB9, 0xB9, 0xE9], silence.Select(s => (int)s.Status));
        Assert.Equal([64, 123, 120], silence.Take(3).Select(s => (int)s.D1));
        Assert.Equal(MidiOutEvents.BendCentre, silence[3].D1 | (silence[3].D2 << 7));
        Assert.DoesNotContain(sent, s => s.Status == 0x93 && s.D1 == 62);
        player.Dispose();
    }

    /// <summary>Owner's request 2026-11-28: a level or a place moved while the port plays is its
    /// channel's CC now; a play with the clock tells the DAW to stop when it is stopped.</summary>
    [Fact]
    public void LevelsWhileItPlays_AreCCsNow_AndAStopWithTheClock_StopsTheDaw()
    {
        var (player, opened) = PlayerWithRecorder();
        player.Play("Recorder", [Note(0, 0.02, 60, c: 3), Note(5, 1, 62, c: 3)], 0, [P(0, 0), P(0.5, 1)]);
        var port = opened[0];
        SpinWait.SpinUntil(() => { lock (port.Sent) return port.Sent.Any(s => s.Status == MidiOutEvents.ClockTick); }, 3000);
        player.SetLevels("Recorder", [(3, 0.5, -1.0), (4, null, 0.5)]);
        player.SetLevels("Another", [(3, 1.0, null)]);             // (not the open port: nothing)
        List<(double At, byte Status, byte D1, byte D2)> sent;
        lock (port.Sent) sent = [.. port.Sent];
        Assert.Equal([(0xB3, 7, 71), (0xB3, 10, 0), (0xB4, 10, 96)],
            sent.Where(s => s.Status is 0xB3 or 0xB4 && s.D1 is 7 or 10).Select(s => ((int)s.Status, (int)s.D1, (int)s.D2)));
        Assert.Equal([MidiOutEvents.SongPosition, MidiOutEvents.Start], sent.Where(s => s.Status is MidiOutEvents.SongPosition or MidiOutEvents.Start).Select(s => s.Status));
        player.Stop();
        lock (port.Sent) sent = [.. port.Sent];
        Assert.Equal(MidiOutEvents.StopClock, sent[^1].Status);
        player.Dispose();
    }

    [Fact]
    public void APlay_OnAnotherPort_ClosesTheFirst_AndOnTheSame_KeepsIt()
    {
        var (player, opened) = PlayerWithRecorder();
        player.Play("A", [Note(0, 0.01, 60)], 0);
        player.Play("A", [Note(0, 0.01, 60)], 0);
        Assert.Single(opened);
        player.Play("B", [Note(0, 0.01, 60)], 0);
        Assert.Equal(2, opened.Count);
        Assert.True(opened[0].Disposed);
        Assert.Equal("B", player.PortName);
        player.Dispose();
        Assert.True(opened[1].Disposed);
        Assert.Null(player.PortName);
    }

    [Fact]
    public void AStrike_SetsTheProgramOnTheAuditionChannel_AndTheReleaseLetsGo_DrumsOnTheirChannel()
    {
        var (player, opened) = PlayerWithRecorder();
        int c = player.Strike("Recorder", [60.0, 64.4], timbre: 3, program: -1);
        Assert.Equal(MidiOutEvents.AuditionChannel, c);
        player.Release(c, [60.0, 64.4]);
        int d = player.Strike("Recorder", [36.0], timbre: 9, program: -1);
        Assert.Equal(MidiOutEvents.DrumChannel, d);
        var sent = opened[0].Sent.Select(s => ((int)s.Status, (int)s.D1, (int)s.D2)).ToList();
        Assert.Equal([(0xCF, 48, 0), (0x9F, 60, 100), (0x9F, 64, 100), (0x8F, 60, 0), (0x8F, 64, 0), (0x99, 36, 100)], sent);
        player.Dispose();
    }

    // ---- the machine's own port, where there is one ----

    /// <summary>
    /// On macOS the CoreMIDI P/Invoke (CoreMidiPort) is reached as far as a machine with no
    /// MIDI device lets it: the destinations listed — each name read through CoreFoundation —
    /// and a port that is not there refused with the sentence the user reads, before any client
    /// is made. The CI's macOS leg runs this (external review 2026-12-21, item 32: nothing there
    /// had loaded CoreMIDI, so a wrong signature would have shown on a user's Mac first).
    /// </summary>
    [Fact]
    public void OnMacOS_CoreMidiLists_AndRefusesAPortThatIsNotThere()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var names = MidiOutPorts.Names();
        Assert.All(names, n => Assert.False(string.IsNullOrEmpty(n)));
        var ex = Assert.Throws<InvalidOperationException>(() => MidiOutPorts.Open("no such port — lily# test"));
        Assert.Contains("is not there", ex.Message);
    }

    /// <summary>
    /// The one net that touches the OS: on a Windows machine the Microsoft GS Wavetable Synth
    /// is always listed, so the winmm P/Invoke (WinMmPort) is exercised for real — opened,
    /// sent a program, three short notes, a strike and its release, silenced and closed — in
    /// under half a second. Elsewhere, or without it, the net passes on nothing: the
    /// CoreMIDI and ALSA ports are not reachable from a CI runner.
    /// <para>
    /// ⚠️ LISTED IS NOT OPENABLE: the GitHub Windows runner lists the synth but has no audio
    /// device, and winmm refuses the open (MMSYSERR_ERROR, "Undefined external error" — CI
    /// 2026-10-20). That refusal is a sentence the user would read, which is the product
    /// working; the net then has nothing to play through and stops there. The not-there
    /// sentence needs only the list, so it is checked first, on every Windows machine.
    /// </para>
    /// </summary>
    [Fact]
    public void TheMachinesOwnSynth_WhereThereIsOne_OpensPlaysAndCloses()
    {
        if (!OperatingSystem.IsWindows()) return;
        var names = MidiOutPorts.Names();
        const string gs = "Microsoft GS Wavetable Synth";
        if (!names.Contains(gs)) return;
        // A port that is not there, on this OS's own list — the sentence names what is.
        var ex = Assert.Throws<InvalidOperationException>(() => MidiOutPorts.Open("no such port — lily# test"));
        Assert.Contains(gs, ex.Message);

        using var player = new MidiOutPlayer();
        double end;
        try
        {
            (_, end) = player.Play(gs, [Note(0, 0.05, 60, g: 0), Note(0.06, 0.05, 64), Note(0.12, 0.05, 67)], 0);
        }
        catch (InvalidOperationException refused) when (refused.Message.Contains("could not be opened"))
        {
            // Listed but refused (no audio device): nothing was started.
            Assert.Null(player.PortName);
            return;
        }
        Assert.Equal(0.17, end, 6);
        Assert.Equal(gs, player.PortName);
        Thread.Sleep(220);
        Assert.Equal(MidiOutEvents.AuditionChannel, player.Strike(gs, [72.0], timbre: 0, program: 0));
        player.Release(MidiOutEvents.AuditionChannel, [72.0]);
        player.Stop();
    }

    // ---- the requests ----

    private static LilySharpLanguageServer Server() => new(Stream.Null, Stream.Null);

    [Fact]
    public void ThePortList_IsAnAnswer_WhateverTheMachineHas()
    {
        var response = Server().MidiOutPortList();
        // On a machine with no MIDI API in reach the error is the answer; otherwise a list,
        // possibly empty (a CI runner). Never a throw.
        Assert.True(response.Error != null || response.Ports != null);
    }

    [Fact]
    public void APortThatIsNotThere_IsAnError_NotAnException_AndNothingIsStarted()
    {
        var server = Server();
        var play = server.MidiOutPlay(new MidiOutPlayParams
        {
            Port = "no such port — lily# test", Notes = [Note(0, 1, 60)], Offset = 0,
        });
        Assert.False(play.Started);
        Assert.Contains("no such port", play.Error);
        Assert.Null(server.MidiOut.PortName);
        var strike = server.MidiOutStrike(new MidiOutStrikeParams { Port = "no such port — lily# test", Pitches = [60] });
        Assert.Equal(-1, strike.Channel);
        Assert.NotNull(strike.Error);
        Assert.Null(server.MidiOutStop().Error);
        Assert.Null(server.MidiOutRelease(new MidiOutReleaseParams { Channel = 15, Pitches = [60] }).Error);
        server.DisposeMidiOut();
    }
}
