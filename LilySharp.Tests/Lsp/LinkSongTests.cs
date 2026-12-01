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
using System.IO;
using System.Linq;
using LilySharp.Core.Midi;
using LilySharp.Core.Playback;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using LilySharp.Lsp;
using LilySharp.Lsp.Protocol;
using Xunit;

namespace LilySharp.Tests.Lsp;

/// <summary>
/// The song a DAW plays from Lily# (docs/daw-link-design.md §4, step L0): every part in quarter notes
/// — the written .mid's notes, channels and sounds — with the tempo map the DAW is made to run by, and
/// its key; <c>lilysharp/link/song</c> for the open document or a file on the disk.
/// </summary>
[Trait("Category", "Unit")]
public class LinkSongTests
{
    private const string Song =
        "octave absolute\ntempo 4 = 120\ntime 4/4\n"
        + "part lead { instrument flute  midiChannel 5 }\npart bass { instrument bass }\npart spare { instrument violin }\n"
        + "section A { lead { c''4 d'' e'' f''@fermata | g''1 | } bass { c,2 g,, | c,1 | } spare { c'1 | c'1 | } }\n"
        + "section B { lead { tempo 4 = 90 e''2 d'' | c''1 | } bass { c,1 | c,1 | } spare { c'1 | c'1 | } }\n"
        + "form { A B A }\nscore { staff lead  staff bass }\n";

    private static (SyntaxTree Tree, RenderSpec? Spec) Parse(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        return (tree, RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), null));
    }

    [Fact]
    public void APartWithNoNotesYet_IsAPartAllTheSame_OnItsChannel()
    {
        // Owner's report 2026-12-01: `part kit { clef percussion }` had no part in the song, and Suonatore could load no
        // instrument for it ("no part kit") — an instrument is chosen before the notes are written.
        const string book =
            "time 4/4\npart pno { clef treble }\npart kit {\n  clef percussion\n}\npart ch { clef treble  midiChannel 4 }\n"
            + "section A { pno { c'1 | } }\nform { A }\nscore { staff pno  staff kit }\n";
        var (tree, spec) = Parse(book);
        var song = LinkSong.Of(tree, spec);
        Assert.Null(song.Error);
        Assert.Equal(["pno", "kit", "ch"], song.Parts.Select(p => p.Name));
        var kit = song.Parts.Single(p => p.Name == "kit");
        Assert.Empty(kit.Notes);
        Assert.Equal(9, kit.Channel);
        Assert.True(kit.InScore);
        Assert.False(kit.Muted);
        var ch = song.Parts.Single(p => p.Name == "ch");
        Assert.Equal(3, ch.Channel);
        Assert.False(ch.InScore);   // (not in the score: muted, as a part with notes outside it is)
        Assert.True(ch.Muted);
    }

    [Fact]
    public void TheNotesAVoiceSings_AreMarked_AndTheScoresMixGoesWithTheSong()
    {
        // Owner's request 2026-12-01: Suonatore's own player sounds the voice where a singer sings, and plays by the mix.
        // A has words (sung); B has none (nobody sings it: the instrument's, SungVoices.Unsung).
        const string book =
            "time 4/4\npart melody { clef treble }\npart bass { clef bass }\n"
            + "section A { melody { c'4 d' e' f' | } bass { c1 | } lyrics verse { ら ら ら ら } }\n"
            + "section B { melody { g'1 | } bass { g,1 | } }\n"
            + "singer sings verse on melody\nform { A B }\n"
            + "mix stage { voice melody volume -3dB  bass pan 50L }\n"
            + "score { mix stage  staff melody  lyrics verse on melody  staff bass }\n";
        var (tree, spec) = Parse(book);
        var song = LinkSong.Of(tree, spec);
        Assert.Null(song.Error);
        var melody = song.Parts.Single(p => p.Name == "melody");
        Assert.Equal([true, true, true, true, false], melody.Notes.Select(n => n.Sung));
        Assert.All(song.Parts.Single(p => p.Name == "bass").Notes, n => Assert.False(n.Sung));
        var voice = Assert.Single(song.Mix, l => l.Kind == "voice");
        Assert.Equal(("melody", -3.0), (voice.Track, voice.Volume!.Value));
        Assert.Equal(-0.5, Assert.Single(song.Mix, l => l.Kind == "part" && l.Track == "bass").Pan!.Value, 6);
        // No singer, nothing sung.
        Assert.All(LinkSong.Of(Parse(Song).Tree, Parse(Song).Spec).Parts.SelectMany(p => p.Notes), n => Assert.False(n.Sung));
    }

    private const string Mapped =
        "time 4/4\n"
        + "part vn { clef treble  sound \"HALion Sonic/Solo Violin\" }\npart va { clef alto  sound \"HALion Sonic/Viola\" }\npart fl { clef treble }\n"
        + "section A { vn { c''4@p( d'' e'') f''@staccato | g''2:32 a''2@f | c''4@pizz d'' e''@conSord f''@arco | g''4@tech(\"Leg Agile\") a'' b''@!tech c''' | } "
        + "va { c'1 | c'1 | c'1 | c'1 | } fl { c''1 | c''1 | c''1 | c''1 | } }\n"
        + "form { A }\nscore { staff vn  staff va  staff fl }\n";

    [Fact]
    public void APartsExpressionMap_GivesEachNoteItsSound_AndTheDynamicsACurve()
    {
        // Owner's decisions 2026-12-01 (Suonatore docs/expression-design.md): the map for a part's sound — one for the sound
        // before one for its instrument; a note's sound the one whose techniques are all on, the most of them.
        const string maps =
            "expression \"HALion Sonic/Solo Violin\" { dynamics cc 11  natural key 24  legato key 25  staccato key 26  tremolo key 29\n"
            + "  pizz key 30  pizz + conSord key 31 channel 3  \"Leg Agile\" key 32 vel 90 }\n"
            + "expression \"HALion Sonic\" { natural key 12 }\n";
        var (tree, spec) = Parse(maps + Mapped);
        var song = LinkSong.Of(tree, spec);
        Assert.Null(song.Error);
        var vn = song.Parts.Single(p => p.Name == "vn");
        Assert.Equal(("HALion Sonic/Solo Violin", "cc 11"), (vn.Expression!.Target, vn.Expression.Dynamics));
        string[] names = [.. vn.Expression.Slots.Select(s => s.Name)];
        Assert.Equal(new[] { 0x90, 32, 90 }, vn.Expression.Slots.Single(s => s.Name == "\"Leg Agile\"").Actions.Single());
        // c d e under the slur, f staccato, g a tremolo joined to one half note, a natural; pizz., pizz. muted (on channel 3: 2 counted from 0),
        // arco: natural, the library's legato held three notes, natural again.
        Assert.Equal(["legato", "legato", "legato", "staccato", "tremolo", "natural", "pizz", "pizz", "pizz + conSord", "natural",
            "\"Leg Agile\"", "\"Leg Agile\"", "natural", "natural"], vn.Notes.Select(n => names[n.Slot!.Value]));
        Assert.Equal(2.0, vn.Notes[4].Len, 6);
        Assert.Equal(2, vn.Notes[8].Ch);
        // p, then f from the a.
        Assert.Equal([0.0, 6.0], vn.Dynamics.Select(d => d.Q));
        Assert.True(vn.Dynamics[0].Level < vn.Dynamics[1].Level);
        // The viola falls back to the instrument's map, played by velocity: no curve.
        var va = song.Parts.Single(p => p.Name == "va");
        Assert.Equal(("HALion Sonic", "velocity"), (va.Expression!.Target, va.Expression.Dynamics));
        Assert.All(va.Notes, n => Assert.Equal(0, n.Slot));
        Assert.Empty(va.Dynamics);
        // No sound, no map: as before.
        var fl = song.Parts.Single(p => p.Name == "fl");
        Assert.Null(fl.Expression);
        Assert.All(fl.Notes, n => Assert.Null(n.Slot));
        // A book's own map wins over one written after it (a using's text is appended after the book's).
        var (twice, twiceSpec) = Parse(maps.Replace("{ natural key 12 }", "{ natural key 12 }\nexpression \"HALion Sonic/Solo Violin\" { natural key 99 }") + Mapped);
        Assert.Equal(24, LinkSong.Of(twice, twiceSpec).Parts.Single(p => p.Name == "vn").Expression!.Slots[0].Actions[0][1]);
    }

    [Fact]
    public void AMapFrom_ACubaseFile_IsReadBesideTheBook()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lys-xmap-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, "Violin.expressionmap"),
                "<InstrumentMap><member name=\"slots\"><list name=\"obj\" type=\"obj\">"
                + "<obj class=\"PSoundSlot\" ID=\"1\"><obj class=\"PSlotMidiAction\" name=\"action\" ID=\"2\"><member name=\"midiMessages\"><list name=\"obj\" type=\"obj\">"
                + "<obj class=\"POutputEvent\" ID=\"3\"><int name=\"status\" value=\"144\"/><int name=\"data1\" value=\"24\"/><int name=\"data2\" value=\"120\"/></obj>"
                + "</list></member><int name=\"channel\" value=\"-1\"/></obj><member name=\"name\"><string name=\"s\" value=\"Long\"/></member></obj>"
                + "</list></member></InstrumentMap>");
            var (tree, spec) = Parse("expression \"HALion Sonic/Solo Violin\" from \"Violin.expressionmap\"\n" + Mapped);
            var vn = LinkSong.Of(tree, spec, Path.Combine(dir, "book.lys")).Parts.Single(p => p.Name == "vn");
            Assert.Null(vn.Expression!.Problem);
            Assert.Equal(new[] { 0x90, 24, 120 }, Assert.Single(vn.Expression.Slots).Actions.Single());
            Assert.All(vn.Notes, n => Assert.Equal(0, n.Slot));
            // Not found: said, and nothing played by it.
            var lost = LinkSong.Of(tree, spec, Path.Combine(Path.GetTempPath(), "elsewhere.lys")).Parts.Single(p => p.Name == "vn");
            Assert.Contains("not found", lost.Expression!.Problem);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void APartsSound_GoesWithIt()
    {
        // Owner's decisions 2026-12-01: `sound "PLUGIN/SOUND"` is the VST3 sound Suonatore plays the part with.
        var (tree, spec) = Parse(Song.Replace("part bass { instrument bass }", "part bass { instrument bass  sound \"HALion Sonic/Finger Bass\" }"));
        var song = LinkSong.Of(tree, spec);
        Assert.Equal([null, "HALion Sonic/Finger Bass", null], song.Parts.Select(p => p.Sound));
        // The .mid is as before: the sound is Suonatore's alone.
        var (plain, plainSpec) = Parse(Song);
        Assert.Equal(LinkSong.Of(plain, plainSpec).Parts.Select(p => p.Program), song.Parts.Select(p => p.Program));
    }

    [Fact]
    public void EachPart_IsTheMidsTrack_InQuarterNotes()
    {
        var (tree, spec) = Parse(Song);
        var song = LinkSong.Of(tree, spec);
        Assert.Null(song.Error);
        var midi = new MidiExporter { Form = spec?.Form, Score = spec }.Export(tree);
        int tpq = midi.TicksPerQuarterNote;
        // The score's two parts in the export's order, then the spare (not in the score).
        Assert.Equal(["lead", "bass", "spare"], song.Parts.Select(p => p.Name));
        foreach (var part in song.Parts.Take(2))
        {
            var track = midi.Tracks.Single(t => t.Name == part.Name);
            Assert.Equal(track.Channel, part.Channel);
            Assert.Equal(track.Program, part.Program);
            Assert.True(part.InScore);
            Assert.False(part.Muted);
            Assert.Equal(track.Notes.OrderBy(n => n.StartTick).ThenBy(n => n.Pitch).Select(n => ((double)n.StartTick / tpq, (double)n.DurationTicks / tpq, n.Pitch, n.Velocity)),
                part.Notes.Select(n => (n.Q, n.Len, n.Key, n.Vel)));
        }
        // The lead names channel 5: channel 4, 0-based; the bass takes the first free one.
        Assert.Equal(4, song.Parts[0].Channel);
        Assert.All(song.Parts[0].Notes, n => Assert.Equal(4, n.Ch));
        Assert.Equal(0, song.Parts[1].Channel);
        // A B A, the repeats played out: 6 bars of 4 quarters; the lead's first note of the second A at 16.
        Assert.Equal(24, song.End);
        Assert.Contains(song.Parts[0].Notes, n => n.Q == 16 && n.Key == 72);
    }

    [Fact]
    public void TheTempoMap_IsTheDawsOwn_AndItsKeyFollowsTheTempoAlone()
    {
        var (tree, spec) = Parse(Song);
        var song = LinkSong.Of(tree, spec);
        var midi = new MidiExporter { Form = spec?.Form, Score = spec }.Export(tree);
        var map = TempoMapForDaw.Of(midi, tree.GetRoot(), spec).Tracks[0];
        Assert.Equal(map.TempoChanges.Count, song.Tempo.Length);
        Assert.Equal(120, song.Tempo[0].Bpm);
        // (a tempo goes through MIDI's microseconds a quarter: 90 is 666667 µs, 90.00009 back — as a DAW reads it too)
        Assert.Contains(song.Tempo, t => t.Q == 8 && Math.Abs(t.Bpm - 90) < 0.001);   // B's written 90
        Assert.Contains(song.Tempo, t => t.Q == 3 && Math.Abs(t.Bpm - 80) < 0.001);   // the fermata's hold (120 × 2/3)
        Assert.Equal([(0.0, 4, 4)], song.Meters.Select(m => (m.Q, m.Num, m.Den)));
        Assert.Equal(["A", "B", "A", TempoMapForDaw.EndMarker], song.Markers.Select(m => m.Name));
        Assert.Matches("^[0-9a-f]{16}$", song.TempoKey);
        // A note changed: the same key. A tempo changed: another.
        var (t1, s1) = Parse(Song.Replace("g''1 |", "a''1 |"));
        var other = LinkSong.Of(t1, s1);
        Assert.NotEqual(song.Parts[0].Notes.Select(n => n.Key), other.Parts[0].Notes.Select(n => n.Key));
        Assert.Equal(song.TempoKey, other.TempoKey);
        var (t2, s2) = Parse(Song.Replace("tempo 4 = 90", "tempo 4 = 100"));
        Assert.NotEqual(song.TempoKey, LinkSong.Of(t2, s2).TempoKey);
    }

    /// <summary>Owner 2026-11-29: every part goes, the DAW turns them on and off; they start muted as
    /// the score hears them — a part not in the score muted, unless its mix turns it on; one its mix
    /// turns off muted.</summary>
    [Fact]
    public void EveryPartGoes_MutedAsTheScoreHearsIt()
    {
        var (tree, spec) = Parse(Song);
        var song = LinkSong.Of(tree, spec);
        var spare = song.Parts.Single(p => p.Name == "spare");
        Assert.False(spare.InScore);
        Assert.True(spare.Muted);
        Assert.NotEmpty(spare.Notes);

        var (t2, s2) = Parse(Song.Replace("score { staff lead  staff bass }", "mix stage { spare on  bass off }\nscore { mix stage  staff lead  staff bass }"));
        var mixed = LinkSong.Of(t2, s2).Parts.ToDictionary(p => p.Name);
        Assert.False(mixed["spare"].Muted);
        Assert.False(mixed["spare"].InScore);
        Assert.True(mixed["bass"].Muted);
        Assert.True(mixed["bass"].InScore);
        Assert.False(mixed["lead"].Muted);
    }

    [Fact]
    public void AScoreWithErrors_IsAnError_NotAnException()
    {
        var song = LinkSong.Of(SyntaxTree.Parse("part p { }\nsection A { p { c'4 d' | } \n"), null);
        Assert.NotNull(song.Error);
        Assert.Empty(song.Parts);
    }

    private static readonly Uri DocUri = new("file:///link.lys");

    /// <summary>The request: the open document as it stands; a file on the disk when none is open.</summary>
    [Fact]
    public void TheRequest_ReadsTheOpenDocument_OrTheFile()
    {
        var server = new LilySharpLanguageServer(Stream.Null, Stream.Null);
        server.DidOpen(new DidOpenTextDocumentParams
        {
            TextDocument = new TextDocumentItem { Uri = DocUri, Text = Song, LanguageId = "lilysharp", Version = 1 },
        });
        var open = server.GetLinkSong(new LinkSongParams { TextDocument = new TextDocumentIdentifier { Uri = DocUri } });
        Assert.Null(open.Error);
        Assert.Equal(["lead", "bass", "spare"], open.Parts.Select(p => p.Name));

        string path = Path.Combine(Path.GetTempPath(), $"lys-link-{Guid.NewGuid():N}.lys");
        try
        {
            File.WriteAllText(path, Song);
            var onDisk = server.GetLinkSong(new LinkSongParams { Path = path });
            Assert.Null(onDisk.Error);
            Assert.Equal(3, onDisk.Parts.Length);
            Assert.Equal(open.TempoKey, onDisk.TempoKey);
        }
        finally
        {
            File.Delete(path);
        }
        Assert.NotNull(server.GetLinkSong(new LinkSongParams { Path = @"C:\nowhere\none.lys" }).Error);
    }
}
