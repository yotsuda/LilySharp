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

using System.Linq;
using LilySharp.Core.LilyPond;
using LilySharp.Core.Midi;
using LilySharp.Core.MusicXml;
using LilySharp.Core.Playback;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A part names its MIDI channel — <c>midiChannel N</c>, 1 to 16 as a DAW numbers them (owner's
/// decision 2026-11-28: a DAW's track is set up for a channel, so the part must come out there).
/// The .mid, the MIDI output (the playback's notes), and the MusicXML carry it; the parts that
/// name none share out the channels left.
/// </summary>
[Trait("Category", "Unit")]
public class MidiChannelTests
{
    private static string Book(string parts, string sectionBody, string staves) =>
        "title \"t\"\ntime 4/4\noctave absolute\n" + parts
        + "\nsection A {\n" + sectionBody + "\n}\nform { A }\nscore x { " + staves + " }\n";

    private static SyntaxTree Parse(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        Assert.DoesNotContain(SemanticValidation.Run(tree), d => d.Severity == DiagnosticSeverity.Error);
        return tree;
    }

    private const string Three = "part vln { instrument violin  midiChannel 5 }\npart gtr { instrument guitar }\npart fl { instrument flute }";
    private const string ThreeMusic = "vln { c''4 d'' e'' f'' | }\ngtr { c4 e g c' | }\nfl { c''1 | }";

    [Fact]
    public void ANamedChannel_IsThePartsInTheMid_AndTheOthersShareOutTheRest()
    {
        var exporter = new MidiExporter();
        var midi = exporter.Export(Parse(Book(Three, ThreeMusic, "staff vln staff gtr staff fl")));
        var channels = midi.Tracks.Skip(1).ToDictionary(t => t.Name, t => t.Channel);
        // midiChannel 5 is channel 4 (0-based); the others take 0 and 1 in order.
        Assert.Equal(4, channels["vln"]);
        Assert.Equal(0, channels["gtr"]);
        Assert.Equal(1, channels["fl"]);
        Assert.All(midi.Tracks.Single(t => t.Name == "vln").Notes, n => Assert.Equal(4, n.Channel));
        Assert.Empty(exporter.Warnings);
        // A named channel is stepped over by the parts that name none.
        var crowded = new MidiExporter().Export(Parse(Book(
            "part a { midiChannel 1 }\npart b { }\npart c { }", "a { c'1 | }\nb { d'1 | }\nc { e'1 | }", "staff a staff b staff c")));
        Assert.Equal([0, 1, 2], crowded.Tracks.Skip(1).Select(t => t.Channel));
        var stepped = new MidiExporter().Export(Parse(Book(
            "part a { }\npart b { midiChannel 1 }\npart c { }", "a { c'1 | }\nb { d'1 | }\nc { e'1 | }", "staff a staff b staff c")));
        Assert.Equal([1, 0, 2], stepped.Tracks.Skip(1).Select(t => t.Channel));
    }

    /// <summary>The MIDI output plays the playback's notes on their channels: the named one too.</summary>
    [Fact]
    public void ThePlaybacksNotes_AreOnTheNamedChannel()
    {
        var pb = ScorePlayback.Of(Parse(Book(Three, ThreeMusic, "staff vln staff gtr staff fl")), (string?)null);
        int vln = System.Array.IndexOf(pb.Parts!, "vln");
        Assert.All(pb.Notes!.Where(n => n.N == vln && !n.L), n => Assert.Equal(4, n.C));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("17")]
    [InlineData("three")]
    [InlineData("2.5")]
    public void AChannelOutsideOneToSixteen_IsRefused(string value)
    {
        var tree = SyntaxTree.Parse(Book($"part p1 {{ midiChannel {value} }}", "p1 { c'1 | }", "staff p1"));
        var said = tree.Diagnostics.Concat(SemanticValidation.Run(tree)).ToList();
        Assert.Contains(said, d => d.Severity == DiagnosticSeverity.Error && d.Message.Contains("midiChannel"));
        Assert.Null(PartHeaderDefaults.Read(tree.GetRoot().DescendantNodes().OfType<PartDeclarationSyntax>().First()).MidiChannel);
    }

    [Fact]
    public void TheEdges_OneAndSixteen_AreTaken()
    {
        var midi = new MidiExporter().Export(Parse(Book(
            "part a { midiChannel 16 }\npart b { midiChannel 1 }", "a { c'1 | }\nb { d'1 | }", "staff a staff b")));
        Assert.Equal([15, 0], midi.Tracks.Skip(1).Select(t => t.Channel));
    }

    [Fact]
    public void TwoPartsOnOneChannel_WithTwoSounds_AreWarned_WithOneSound_AreNot()
    {
        var two = new MidiExporter();
        two.Export(Parse(Book("part a { instrument violin  midiChannel 3 }\npart b { instrument flute  midiChannel 3 }",
            "a { c''1 | }\nb { d''1 | }", "staff a staff b")));
        Assert.Contains("'a' and 'b' are both on channel 3", Assert.Single(two.Warnings));
        var one = new MidiExporter();
        one.Export(Parse(Book("part a { instrument violin  midiChannel 3 }\npart b { instrument violin  midiChannel 3 }",
            "a { c''1 | }\nb { d''1 | }", "staff a staff b")));
        Assert.Empty(one.Warnings);
    }

    [Fact]
    public void APitchedPartOnTen_IsWarned_AndADrumPartsKit_StaysOnTen()
    {
        var pitched = new MidiExporter();
        var m1 = pitched.Export(Parse(Book("part a { midiChannel 10 }", "a { c'1 | }", "staff a")));
        Assert.Equal(9, m1.Tracks[1].Channel);
        Assert.Contains("channel 10, the drum kit's", Assert.Single(pitched.Warnings));

        var drums = new MidiExporter();
        var m2 = drums.Export(Parse(Book("part vln { instrument violin }\npart dr { midiChannel 3 }",
            "vln { c''1 | }\ndr { bd4 sn bd sn | }", "staff vln staff dr")));
        Assert.All(m2.Tracks.Single(t => t.Name == "dr").Notes, n => Assert.Equal(9, n.Channel));
        Assert.Contains("'dr' plays drums alone", Assert.Single(drums.Warnings));
        // (its channel is not taken from the others: the violin keeps channel 1)
        Assert.Equal(0, m2.Tracks.Single(t => t.Name == "vln").Channel);
    }

    [Fact]
    public void EveryChannelNamed_TheRestPlayOnChannelOne_AndAreWarned()
    {
        var parts = string.Join("\n", Enumerable.Range(1, 16).Where(c => c != 10).Select(c => $"part n{c} {{ midiChannel {c} }}")) + "\npart extra { }";
        var body = string.Join("\n", Enumerable.Range(1, 16).Where(c => c != 10).Select(c => $"n{c} {{ c'1 | }}")) + "\nextra { d'1 | }";
        var staves = string.Join(" ", Enumerable.Range(1, 16).Where(c => c != 10).Select(c => $"staff n{c}")) + " staff extra";
        var exporter = new MidiExporter();
        var midi = exporter.Export(Parse(Book(parts, body, staves)));
        Assert.Equal(0, midi.Tracks.Single(t => t.Name == "extra").Channel);
        Assert.Contains("'extra'", Assert.Single(exporter.Warnings));
    }

    [Fact]
    public void TheMusicXml_WritesTheNamedChannel_AndTheTwinNothing()
    {
        string xml = new MusicXmlExporter().Export(Parse(Book(Three, ThreeMusic, "staff vln staff gtr staff fl"))).ToXml().ToString();
        Assert.Contains("<midi-channel>5</midi-channel>", xml);
        // (LilyPond's own MIDI has no per-staff channel to name: the twin leaves it out)
        Assert.DoesNotContain("midiChannel", new LilyPondExporter().Export(Parse(Book(Three, ThreeMusic, "staff vln staff gtr staff fl"))));
    }
}
