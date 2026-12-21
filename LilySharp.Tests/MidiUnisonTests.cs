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

using System.Collections.Generic;
using System.Linq;
using LilySharp.Core.Midi;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Notes of one pitch that overlap on one channel, written as LilyPond writes them
/// (lily/midi-walker.cc:88-147): starting together they are one note to the later end;
/// a note struck while another of its pitch sounds stops that one and sounds to the later
/// end. Each note wrote its own on and off until the external review of 2026-12-21
/// (item 25), so the first off ended both.
/// </summary>
[Trait("Category", "Unit")]
public class MidiUnisonTests
{
    private static string[] PitchEvents(string music, int pitch)
    {
        var midi = new MidiExporter().Export(SyntaxTree.Parse(
            "octave absolute\npart m { clef treble }\nsection A { m { " + music + " } }\nform { ~A }\nscore { staff m }\n"));
        return MidiPedalTests.FileEvents(midi)
            .Where(e => e.EndsWith($"on{pitch}") || e.EndsWith($"off{pitch}"))
            .Select(e => e.Split(' ')[0] + " " + e.Split(' ')[2])
            .ToArray();
    }

    [Fact]
    public void TwoVoicesInUnison_StartTogether_AsOneNote_ThenTheSecondQuarterStrikesAgain()
    {
        var events = PitchEvents("voice { c'2 r2 | } { c'4 c'4 r2 | }", 60);
        int q = int.Parse(events[1].Split(' ')[0]);   // the first off: the second quarter's start
        // One on at 0 (merged), the second quarter interrupts at q and holds to the half's end.
        Assert.Equal(new[] { "0 on60", $"{q} off60", $"{q} on60", $"{2 * q} off60" }, events);
    }

    [Theory]
    // A tie joins equal pitches, the quarter tone counted (lily/tie-engraver.cc:158-165): c' to
    // c' quarter-sharp is two notes, the second bent; it was one held c' (item 25 too).
    [InlineData("c'2~ cih'2 |", 2)]
    [InlineData("cih'2~ c'2 |", 2)]
    [InlineData("c'2~ c'2 |", 1)]
    [InlineData("cih'2~ cih'2 |", 1)]
    public void ATie_JoinsTheSamePitch_QuarterToneIncluded(string music, int notes)
    {
        var midi = new MidiExporter().Export(SyntaxTree.Parse(
            "octave absolute\npart m { clef treble }\nsection A { m { " + music + " } }\nform { ~A }\nscore { staff m }\n"));
        var sounded = midi.Tracks.SelectMany(t => t.Notes).ToList();
        Assert.Equal(notes, sounded.Count);
        if (notes == 2)
            Assert.NotEqual(sounded[0].QuarterBend, sounded[1].QuarterBend);
    }

    /// <summary>With every channel taken, a part's quarter tones are bent on its own channel
    /// (MidiFile.PlanQuarterToneChannels' fallback), the bend written where it changes. It was
    /// followed in the order the notes were LISTED — a part's voices one after the other — so
    /// the first voice's second c quarter-sharp, after the second voice's plain e, got no bend
    /// back (item 25).</summary>
    [Fact]
    public void WithNoChannelLeft_TheBendFollowsTheNotesInTime()
    {
        var parts = string.Join("\n", Enumerable.Range(0, 15).Select(k => $"part p{k} {{ clef treble }}"));
        var cells = "p0 { voice { cih'1 | cih'1 | } { e'1 | r1 | } } "
            + string.Join(" ", Enumerable.Range(1, 14).Select(k => $"p{k} {{ c'1 | c'1 | }}"));
        var staves = string.Join(" ", Enumerable.Range(0, 15).Select(k => $"staff p{k}"));
        var midi = new MidiExporter().Export(SyntaxTree.Parse(
            $"octave absolute\n{parts}\nsection A {{ {cells} }}\nform {{ ~A }}\nscore {{ {staves} }}\n"));

        int bar = midi.TicksPerQuarterNote * 4;
        int channel = midi.Tracks.First(t => t.Notes.Any(n => n.QuarterBend != 0)).Notes.First().Channel;
        var bends = BendEvents(midi).Where(b => b.Channel == channel).ToList();
        // The second bar's c quarter-sharp is bent: the last bend at or before its start is up.
        var standing = bends.Where(b => b.Tick <= bar).OrderBy(b => b.Tick).ThenBy(b => b.Order).Last();
        Assert.Equal(8192 + 2048, standing.Value);
    }

    private static List<(int Tick, int Channel, int Value, int Order)> BendEvents(MidiFile midi)
    {
        using var stream = new System.IO.MemoryStream();
        midi.WriteTo(stream);
        byte[] b = stream.ToArray();
        var found = new List<(int, int, int, int)>();
        int i = 14;
        while (i < b.Length)
        {
            int end = i + 8 + (b[i + 4] << 24 | b[i + 5] << 16 | b[i + 6] << 8 | b[i + 7]);
            i += 8;
            int tick = 0;
            while (i < end)
            {
                int delta = 0;
                while (true) { byte v = b[i++]; delta = delta << 7 | v & 0x7F; if ((v & 0x80) == 0) break; }
                tick += delta;
                byte status = b[i++];
                if (status == 0xFF) { i++; int len = 0; while (true) { byte v = b[i++]; len = len << 7 | v & 0x7F; if ((v & 0x80) == 0) break; } i += len; continue; }
                switch (status & 0xF0)
                {
                    case 0xE0: found.Add((tick, status & 15, b[i] | b[i + 1] << 7, found.Count)); i += 2; break;
                    case 0xC0 or 0xD0: i += 1; break;
                    default: i += 2; break;
                }
            }
        }
        return found;
    }

    [Fact]
    public void ANoteStruckWhileALongerOneSounds_IsNotCutByTheLongerOnesOff()
    {
        // The whole note sounds through the bar; the lower voice strikes c' again on beat 3.
        var events = PitchEvents("voice { c'1 | } { r2 c'4 r4 | }", 60);
        Assert.Equal(2, events.Count(e => e.EndsWith("on60")));
        Assert.Equal(2, events.Count(e => e.EndsWith("off60")));
        // Never two ons in a row: a channel sounds a pitch once.
        for (int i = 1; i < events.Length; i++)
            Assert.False(events[i - 1].EndsWith("on60") && events[i].EndsWith("on60"), string.Join(", ", events));
        // The last off is the whole note's end, not the quarter's.
        int whole = int.Parse(events[^1].Split(' ')[0]);
        int struck = int.Parse(events[2].Split(' ')[0]);
        Assert.Equal(whole, struck * 2);
    }
}
