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

using System.IO;
using System.Linq;
using System.Text;
using LilySharp.Core.Export;
using LilySharp.Core.Midi;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The piece's time for a DAW (docs/daw-tempo-map-design.md §5; owner's goal 2026-11-28,
/// DAW-led playback): one track, no notes — the tempo as Lily# plays it, the meters with every
/// bar a DAW must count as Lily# does, the keys, a marker at each section.
/// </summary>
[Trait("Category", "Unit")]
public class TempoMapForDawTests
{
    private static SyntaxTree Parse(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        return tree;
    }

    private static (MidiFile Played, MidiFile Map) Both(string source)
    {
        var tree = Parse(source);
        var spec = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), null);
        var played = new MidiExporter { Form = spec?.Form, Score = spec }.Export(tree);
        return (played, TempoMapForDaw.Of(played, tree.GetRoot(), spec));
    }

    private const string Song =
        "octave absolute\ntempo 4 = 120\ntime 4/4\nkey g major\npart m { clef treble }\n"
        + "section A { m { g'4 a' b' c'' | d''2 d''@fermata | } }\n"
        + "section B { m { tempo 4 = 90 e''4@rit d'' c'' b'@!rit | g'1 | } }\n"
        + "form { A B A }\nscore { staff m }\n";

    [Fact]
    public void TheMap_IsOneTrackOfTime_TheTempoAsItPlays_AndAMarkerAtEachSection()
    {
        var (played, map) = Both(Song);
        var track = Assert.Single(map.Tracks);
        Assert.Equal("Tempo", track.Name);
        Assert.Empty(track.Notes);
        Assert.Empty(track.Lyrics);
        // The tempo exactly as the preview and the .mid play it: the fermata's hold, the rit.'s steps,
        // the written 90 — every change of every track, once a tick.
        var tempos = played.Tracks.SelectMany(t => t.TempoChanges).GroupBy(t => t.Tick).Select(g => g.Last()).OrderBy(t => t.Tick).ToList();
        Assert.Equal(tempos, track.TempoChanges);
        Assert.True(track.TempoChanges.Count > 5, "the rit. and the fermata are in it");
        // The form's sections as played, A twice, and the end.
        Assert.Equal(["A", "B", "A", TempoMapForDaw.EndMarker], track.Markers.Select(m => m.Text));
        Assert.Equal(played.SectionStarts.Keys, track.Markers.SkipLast(1).Select(m => m.Tick));
        Assert.Equal(played.EndTick, track.Markers[^1].Tick);
        // The key (G major: one sharp) and the meter.
        Assert.Contains((0, 1), track.KeySignatures);
        Assert.Equal((0, 4, 4), (track.TimeSignatures[0].Tick, track.TimeSignatures[0].Numerator, track.TimeSignatures[0].Denominator));
    }

    [Fact]
    public void APickup_IsABarOfItsOwnLength_ThenTheMeter()
    {
        var (_, map) = Both("octave absolute\ntime 3/4\npart m { }\nsection A { m { partial 4 d'4 | g'2 a'4 | b'2. | } }\nform { A }\nscore { staff m }\n");
        int tpq = map.TicksPerQuarterNote;
        Assert.Equal([(0, 1, 4), (tpq, 3, 4)], map.Tracks[0].TimeSignatures.Select(t => (t.Tick, t.Numerator, t.Denominator)));
    }

    /// <summary>A short bar inside the piece (a section's own pickup): a bar of its own length,
    /// the meter back at the next bar line — so the DAW's bars after it stand where Lily#'s do.</summary>
    [Fact]
    public void AShortBarInThePiece_IsABarOfItsOwnLength_AndTheMeterComesBack()
    {
        var (played, map) = Both("octave absolute\ntime 4/4\npart m { }\n"
            + "section A { m { c'1 | d'1 | } }\nsection B { partial 2 m { e'2 | f'1 | g'1 | } }\n"
            + "form { A B }\nscore { staff m }\n");
        int tpq = map.TicksPerQuarterNote;
        int bar = 4 * tpq;
        Assert.Contains(2 * bar + 2 * tpq, played.BarTicks);
        Assert.Equal([(0, 4, 4), (2 * bar, 2, 4), (2 * bar + 2 * tpq, 4, 4)],
            map.Tracks[0].TimeSignatures.Select(t => (t.Tick, t.Numerator, t.Denominator)));
        // Every bar line Lily# plays is a bar line of the map's meters.
        var lines = new System.Collections.Generic.List<int>();
        var meters = map.Tracks[0].TimeSignatures;
        for (int tick = 0, i = 0; tick < played.EndTick; )
        {
            while (i + 1 < meters.Count && meters[i + 1].Tick <= tick) i++;
            tick += meters[i].Numerator * 4 * tpq / meters[i].Denominator;
            lines.Add(tick);
        }
        Assert.All(played.BarTicks.Where(t => t > 0 && t < played.EndTick), t => Assert.Contains(t, lines));
    }

    /// <summary>The written .mid has the same meters and markers (MidiForFile.Shape): REAPER read
    /// a .mid with a section's short opening bar written as the meter, and put every bar after it
    /// one bar late (2026-11-28, Lab sessions/p1426/reaper).</summary>
    [Fact]
    public void TheWrittenMid_HasTheSameMetersAndMarkers()
    {
        string source = "octave absolute\ntime 4/4\npart m { }\n"
            + "section A { m { c'1 | d'1 | } }\nsection B { partial 2 m { e'2 | f'1 | g'1 | } }\n"
            + "form { A B }\nscore { staff m }\n";
        var tree = Parse(source);
        var spec = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), null);
        var played = new MidiExporter { Form = spec?.Form, Score = spec }.Export(tree);
        var written = MidiForFile.Shape(played, tree.GetRoot(), spec);
        var map = TempoMapForDaw.Of(played, tree.GetRoot(), spec);
        Assert.Equal(map.Tracks[0].TimeSignatures, written.Tracks.SelectMany(t => t.TimeSignatures).OrderBy(t => t.Tick));
        Assert.Equal(["A", "B"], written.Tracks[0].Markers.Select(m => m.Text));
        Assert.Equal(["A", "B", TempoMapForDaw.EndMarker], map.Tracks[0].Markers.Select(m => m.Text));
    }

    /// <summary>The REAPER script (docs/daw-tempo-map-design.md §4 step 4): the tempo map and the
    /// markers at their places in quarter notes — REAPER times them by its own map (seconds rounded
    /// put a marker at a bar line in the bar before, 2026-11-29) — every tempo change once, a meter only
    /// where it changes, and the markers it added before found by number and name.</summary>
    [Fact]
    public void TheReaperScript_PlacesEverythingInQuarterNotes_AndReplacesOnlyItsOwnMarkers()
    {
        var (_, map) = Both(Song);
        string lua = ReaperTempoScript.Of(map, "song");
        var track = map.Tracks[0];
        int tpq = map.TicksPerQuarterNote;
        // One tempo row a tick of change; the first at 0 with the meter.
        int rows = lua.Split('\n').SkipWhile(l => l != "local tempo = {").Skip(1).TakeWhile(l => l != "}").Count();
        Assert.Equal(track.TempoChanges.Select(t => t.Tick).Concat(track.TimeSignatures.Select(m => m.Tick)).Distinct().Count(), rows);
        Assert.Contains("  { 0, 120, 4, 4 },", lua);
        // The markers by quarter notes: B starts after A's two bars of 4/4 = quarter 8.
        int bTick = track.Markers.First(m => m.Text == "B").Tick;
        Assert.Contains($"  {{ {bTick / tpq}, \"B\" }},", lua);
        Assert.Contains("TimeMap_QNToTime_abs(proj, t[1])", lua);
        Assert.Contains("TimeMap_QNToTime_abs(proj, m[1])", lua);
        Assert.Contains("if ours[m.number] == m.name then reaper.DeleteProjectMarker(proj, m.number, false) end", lua);
        Assert.Contains("reaper.Undo_EndBlock2(proj, \"Lily#: tempo map of song\", -1)", lua);
        // …and it says what it wrote, and where, in REAPER's console (owner's report 2026-11-29).
        Assert.Contains("reaper.ShowConsoleMsg(\"Lily#: the tempo map of song is written into \"", lua);
        // Names as Lua strings: quotes and backslashes escaped, other text as it is (UTF-8).
        Assert.Equal("\"a \\\"b\\\" c\\\\d サビ\"", ReaperTempoScript.LuaString("a \"b\" c\\d サビ"));
        Assert.Equal("\"x\\ny\"", ReaperTempoScript.LuaString("x\ny"));
    }

    [Fact]
    public void TheReaperScript_IsWrittenAsUtf8WithoutAMark()
    {
        var tree = Parse(Song);
        string path = Path.Combine(Path.GetTempPath(), $"lys-reaper-{System.Guid.NewGuid():N}.reaper.lua");
        try
        {
            ScoreExport.Write(tree, "reaper", path, null);
            byte[] bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "a byte-order mark would be read by Lua as code");
            Assert.StartsWith("-- lys-reaper-", Encoding.UTF8.GetString(bytes));
            Assert.Equal(".reaper.lua", ScoreExport.Extensions["reaper"]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>What is written: one track of meta events — no note on, the markers as meta 0x06 —
    /// through the export's format `tempomap`, named .tempo.mid.</summary>
    [Fact]
    public void TheFile_HoldsMetaEventsAlone_AndTheMarkersAsText()
    {
        var tree = Parse(Song);
        string path = Path.Combine(Path.GetTempPath(), $"lys-tempomap-{System.Guid.NewGuid():N}.tempo.mid");
        try
        {
            var result = ScoreExport.Write(tree, "tempomap", path, null);
            Assert.Equal([path], result.Files);
            byte[] bytes = File.ReadAllBytes(path);
            Assert.Equal("MThd", Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.Equal(1, bytes[11]);                                    // one track
            int Find(params byte[] needle) => Enumerable.Range(0, bytes.Length - needle.Length + 1)
                .Count(i => needle.Select((b, k) => bytes[i + k] == b).All(x => x));
            Assert.Equal(1, Find([0xFF, 0x06, 0x01, (byte)'B']));
            Assert.Equal(2, Find([0xFF, 0x06, 0x01, (byte)'A']));
            Assert.Equal(1, Find([0xFF, 0x06, 0x03, (byte)'E', (byte)'n', (byte)'d']));
            Assert.Equal(0, Find([0x90]));                                  // no note on, channel 1
            Assert.Equal(".tempo.mid", ScoreExport.Extensions["tempomap"]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
