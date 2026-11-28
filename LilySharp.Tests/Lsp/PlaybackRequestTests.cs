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
using LilySharp.Lsp;
using LilySharp.Lsp.Protocol;
using Xunit;
using LilySharp.Core.Playback;

namespace LilySharp.Tests.Lsp;

/// <summary>
/// The <c>lilysharp/playback</c> request plays the score the preview is SHOWING: the
/// request names the picker's score and the notes are that score's parts (user report
/// 2026-09-29: with <c>score p2 { staff p2 }</c> picked, Play sounded p1 too). No
/// name, or a name no score has, is the first score — the same fallback the drawing uses.
/// </summary>
public class PlaybackRequestTests
{
    // scratch/parts.lys: p1 and p2 on one form; `main` shows both, "p2" shows p2 alone.
    private const string Doc =
        "section A {\n" +
        "  p1 { c''4 d e f | g2 g | }\n" +
        "  p2 { e' f g a | b2 b }\n" +
        "}\n\nform { A }\n\n" +
        "score {\n  staff p1\n  staff p2\n}\n\n" +
        "score p2 {\n  staff p2\n}\n";

    // A violin, a part that names no sound, and a drum kit — three channels, two programs.
    private const string Sounds =
        "part vn { midiInstrument \"violin\" }\n" +
        "part pno\n" +
        "part kit { clef percussion }\n" +
        "section A {\n" +
        "  vn { c''4 d e f | }\n" +
        "  pno { e' f g a | }\n" +
        "  kit { bd4 bd sn bd | }\n" +
        "}\n\nform { A }\n\n" +
        "score {\n  staff vn\n  staff pno\n  staff kit\n}\n";

    private static PlaybackResponse Playback(string? renderName) => Playback(Doc, renderName);

    private static PlaybackResponse Playback(string doc, string? renderName)
    {
        var server = new LilySharpLanguageServer(Stream.Null, Stream.Null);
        var uri = new Uri("file:///parts.lys");
        server.DidOpen(new DidOpenTextDocumentParams
        {
            TextDocument = new TextDocumentItem { Uri = uri, Text = doc, Version = 1, LanguageId = "lilysharp" },
        });
        return server.GetPlayback(new PlaybackParams
        {
            TextDocument = new TextDocumentIdentifier { Uri = uri },
            RenderName = renderName,
        });
    }

    // p1 opens on c'' (72) and p2 on e' (64): the two parts never share a pitch on the first
    // beat, so the onset-0 pitches say which parts sound.
    // Shosa's request 5 (owner's decision 2026-11-20): a mixer's lines go as the page does. 糸 (Bank
    // Band) declares bass alone and writes `score { chords prog  tab bass }`: prog first.
    [Fact]
    public void TheRows_AreTheScoresOrder_NotTheParts()
    {
        const string ito = "part bass { instrument bass5 }\n"
            + "section A { chords prog { C | G | }  bass { c,1 | g,1 | } }\n"
            + "form { A }\n"
            + "score {\n  chords prog\n  tab bass\n}\n";
        var pb = Playback(ito, null);
        Assert.Null(pb.Error);
        Assert.Equal(["prog", "bass"], pb.Rows);
        Assert.Equal(["Tempo", "bass", "prog (chords)"], pb.Parts);     // the tracks' own order, unchanged
        // As written, whatever the sections write first; the picked score's own; a file with no
        // score block goes as the page draws it.
        Assert.Equal(["p1", "p2"], Playback(null).Rows);
        Assert.Equal(["p2"], Playback("p2").Rows);
        Assert.Equal(["bass", "harmony", "melody"],
            Playback("section A { melody { c''1 | }  chords harmony { C | }  bass { c1 | } }\nform { A }\nscore { staff bass  chords harmony  staff melody }\n", null).Rows);
        // No score block: no rows — the parts' own order is the page's then (each part a staff, as they come).
        var bare = Playback("section A { a { c''1 | }  b { c1 | } }\nform { A }\n", null);
        Assert.Empty(bare.Rows!);
        Assert.Equal(["a", "b"], bare.Parts!.Where(p => p != "Tempo"));
    }

    private static int[] PitchesAtOnset0(PlaybackResponse pb)
    {
        Assert.Null(pb.Error);
        Assert.NotNull(pb.Notes);
        return pb.Notes!.Where(n => n.T == 0).Select(n => (int)n.P).OrderBy(p => p).ToArray();
    }

    [Fact]
    public void ThePickedScore_PlaysItsPartsAlone()
    {
        // The score's own tracks come first; p1, which it does not sound, follows as an Extra the
        // editor leaves silent unless the practice menu turns it on (ExtraPartsPlaybackTests).
        var pb = Playback("p2");
        Assert.Equal(new[] { "p1" }, pb.Extra);
        int own = pb.Parts!.Length - pb.Extra!.Length;
        var ownNotes = pb.Notes!.Where(n => n.N < own).ToArray();
        Assert.Equal(6, ownNotes.Length);
        Assert.Equal(new[] { 64 }, ownNotes.Where(n => n.T == 0).Select(n => (int)n.P).ToArray());
    }

    /// <summary>Owner's request 2026-11-09 ("the menu lists only the score's parts; list every
    /// part, whatever the score"): the parts the FIRST score leaves out are Extras too — the
    /// list used to come from an export with no score named, which fell to the first score
    /// itself, so it was empty exactly when the first (the default) score was shown.</summary>
    [Fact]
    public void TheFirstScore_ListsThePartsItLeavesOut_AsExtra()
    {
        const string doc =
            "section A {\n  p1 { c''4 d e f | }\n  p2 { e' f g a | }\n  p3 { c4 d e f | }\n}\n\nform { A }\n\n" +
            "score {\n  staff p1\n}\n\nscore all {\n  staff p1\n  staff p2\n  staff p3\n}\n";
        var pb = Playback(doc, null);
        Assert.Null(pb.Error);
        Assert.Equal(new[] { "p2", "p3" }, pb.Extra);
        Assert.Equal(new[] { "Tempo", "p1", "p2", "p3" }, pb.Parts);   // the conductor track leads the list
        // Their notes ride in the list on the extra tracks, where the menu can turn them on.
        Assert.Equal(12, pb.Notes!.Length);
        Assert.Empty(Playback(doc, "all").Extra!);
    }

    [Fact]
    public void NoScoreNamed_PlaysTheFirstScore()
    {
        var pb = Playback(null);
        Assert.Equal(12, pb.Notes!.Length);
        Assert.Equal(new[] { 64, 72 }, PitchesAtOnset0(pb));
    }

    [Fact]
    public void AScoreThatIsNotInTheFile_FallsBackToTheFirst_AsTheDrawingDoes()
    {
        Assert.Equal(12, Playback("gone").Notes!.Length);
    }

    /// <summary>
    /// Every note names the channel and the General MIDI program the .mid export plays it
    /// with (MidiExporter.SplitIntoPartTracks, MidiTrack.Program), so the preview's SoundFont
    /// synth sounds the instruments the export does: the violin on its own channel with its
    /// program, the part naming no sound on the next with LilyPond's default (the acoustic
    /// grand, 0), the kit on the drum channel, where the program is not read.
    /// </summary>
    [Fact]
    public void EveryNote_CarriesTheChannelAndTheProgram_TheMidWouldPlayItWith()
    {
        var pb = Playback(Sounds, null);
        Assert.Null(pb.Error);
        var programByChannel = pb.Notes!
            .GroupBy(n => n.C)
            .ToDictionary(g => g.Key, g => g.Select(n => n.G).Distinct().Single());
        Assert.Equal(new[] { 0, 1, 9 }, programByChannel.Keys.OrderBy(c => c));
        Assert.Equal(40, programByChannel[0]);   // violin: GM 41, 0-based
        Assert.Equal(0, programByChannel[1]);
        Assert.Equal(0, programByChannel[9]);
        Assert.Equal(4, pb.Notes!.Count(n => n.C == 9));
        Assert.All(pb.Notes!.Where(n => n.C == 9), n => Assert.Equal(9, n.I));
    }

    /// <summary>Every note names its track, and the response names the tracks — what the
    /// preview's part switches mute by (owner's request 2026-10-25).</summary>
    [Fact]
    public void EveryNote_NamesItsPart()
    {
        var pb = Playback(Sounds, null);
        Assert.NotNull(pb.Parts);
        var byPart = pb.Notes!.GroupBy(n => pb.Parts![n.N]).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new[] { "kit", "pno", "vn" }, byPart.Keys.OrderBy(k => k, StringComparer.Ordinal));
        Assert.All(byPart.Values, c => Assert.Equal(4, c));
        Assert.All(pb.Notes!.Where(n => pb.Parts![n.N] == "kit"), n => Assert.Equal(9, n.C));
    }

    /// <summary>The metronome's beats: a 4/4 bar of quarters at 120 is four beats half a second
    /// apart, the first accented.</summary>
    [Fact]
    public void TheBeats_AreTheMetersBeats_TheFirstOfEachBarAccented()
    {
        var pb = Playback(Sounds, null);
        Assert.NotNull(pb.Beats);
        Assert.Equal(new[] { 0.0, 0.5, 1.0, 1.5 }, pb.Beats!.Select(b => Math.Round(b.T, 3)));
        Assert.Equal(new[] { true, false, false, false }, pb.Beats!.Select(b => b.A));
        // …each with its place in quarter notes, what a MIDI output's clock counts (owner's request 2026-11-28).
        Assert.Equal(new[] { 0.0, 1, 2, 3 }, pb.Beats!.Select(b => b.Q));
    }

    /// <summary>A pickup keeps the accents on the bar lines (owner's report 2026-10-25): the
    /// meter's grid from tick 0 had accented the pickup's beat and every bar's second.</summary>
    [Fact]
    public void APickupsBeat_IsNoBarsFirst_AndTheBarsAfterItAreAccentedOnTheirBarLines()
    {
        const string doc = "time 4/4\npart m { }\nsection A {\n  partial 4\n  m { g4 | c'4 d e f | g1 | }\n}\nform { A }\nscore { staff m }\n";
        var pb = Playback(doc, null);
        Assert.Null(pb.Error);
        // At 120: the pickup's beat at 0, the bars at 0.5 and 2.5.
        Assert.Equal(new[] { 0.0, 0.5, 1.0, 1.5, 2.0, 2.5, 3.0, 3.5, 4.0 }, pb.Beats!.Select(b => Math.Round(b.T, 3)));
        Assert.Equal(new[] { 0.5, 2.5 }, pb.Beats!.Where(b => b.A).Select(b => Math.Round(b.T, 3)));
    }

    /// <summary>A last note held past its bar line by a fermata: the beats stop at the closing bar
    /// line, which is where the music's last bar ends (owner's report 2026-10-25: a loop guessed a
    /// bar past it and went round a bar late).</summary>
    [Fact]
    public void TheClosingBarLine_EndsTheBeats_AndTheLastBar_PastAFermatasHold()
    {
        const string doc = "time 4/4\npart m { }\nsection A {\n  m { c''4 d e f | g1@fermata |. }\n}\nform { A }\nscore { staff m }\n";
        var pb = Playback(doc, null);
        Assert.Null(pb.Error);
        // The fermata holds the time of its bar half again (docs/expressive-tempo-design.md, 2026-11-23):
        // the second bar is 3 seconds at 120, its beats 0.75 apart; until then 2, the note ringing past it.
        Assert.Equal(5.0, Math.Round(pb.BarEnd, 3));
        Assert.Equal(4.25, Math.Round(pb.Beats!.Max(b => b.T), 3));
        Assert.Equal(new[] { 0.0, 2.0 }, pb.Beats!.Where(b => b.A).Select(b => Math.Round(b.T, 3)));
    }

    [Fact]
    public void AText_PlaysAsTheDocumentWould_AndAChangedOneAsChanged()
    {
        // lilysharp/playbackText (owner's request 2026-10-25): an AI candidate is heard before it
        // is accepted — the same notes the document's own Play gives for the same text, and the
        // candidate's for the candidate.
        var server = new LilySharpLanguageServer(Stream.Null, Stream.Null);
        var asIs = server.GetPlaybackText(new PlaybackTextParams { Text = Doc, RenderName = "p2" });
        var opened = Playback("p2");
        Assert.Equal(opened.Notes!.Select(n => (n.T, n.P)), asIs.Notes!.Select(n => (n.T, n.P)));

        var changed = server.GetPlaybackText(new PlaybackTextParams { Text = Doc.Replace("e' f g a | b2 b", "g a b c | d2 d") });
        Assert.Null(changed.Error);
        var opening = changed.Notes!.Where(n => n.T == 0).Select(n => (int)n.P).ToArray();
        Assert.Contains(55, opening);          // p2 now opens on g (G3, the nearest to its anchor)
        Assert.DoesNotContain(64, opening);    // not on the e it opened on
        Assert.Equal("Score has errors", server.GetPlaybackText(new PlaybackTextParams { Text = "section A { p1 { c4 d" }).Error);
    }

    /// <summary>
    /// A `%` bar lights its mark, for the whole bar (owner's request 2026-11-16: the bar it repeats
    /// lit instead, its notes, as though the music jumped back). Its notes carry the mark's place
    /// and printed copy, and a light — no sound — spans the bar; a section played twice lights the
    /// mark's second copy on its second play. `| % % |` marks each light their own bar.
    /// </summary>
    [Fact]
    public void APercentBar_LightsItsMark_ForTheWholeBar()
    {
        const string doc = "tempo 4 = 120\ntime 4/4\npart m\nsection A { m { c'8 d e f g4 r | % | % % | } }\nform { A A }\nscore { staff m }\n";
        var pb = Playback(doc, null);
        Assert.Null(pb.Error);
        int[] marks = Enumerable.Range(0, doc.Length).Where(i => doc[i] == '%').ToArray();
        int written = doc.IndexOf("c'8", StringComparison.Ordinal);
        var lights = pb.Notes!.Where(n => n.L).OrderBy(n => n.T).ToArray();
        // three marks, the section played twice: six bars lit, two seconds each, no sound
        Assert.Equal(6, lights.Length);
        // The written bar's rest, lit in the editor while it lasts (E) on each play of the section —
        // and not in the bars the marks sound again (the mark is lit there).
        int rest = doc.IndexOf(" r |", StringComparison.Ordinal) + 1;
        var rests = pb.Lights!.Where(n => n.S == rest).OrderBy(n => n.T).ToArray();
        Assert.All(rests, r => { Assert.True(r.L); Assert.Equal(rest, r.S); Assert.Equal(0.5, r.D, 3); Assert.Equal(0, r.V); });
        Assert.Equal(new[] { 1.5, 9.5 }, rests.Select(r => Math.Round(r.T, 3)));
        Assert.Equal(new[] { 0, 1 }, rests.Select(r => r.O));
        Assert.Equal(new[] { 0, 4 }, rests.Select(r => r.M));
        Assert.All(lights, l => { Assert.Equal(2.0, l.D, 3); Assert.Equal(0, l.V); });
        Assert.Equal(new[] { 2.0, 4.0, 6.0, 10.0, 12.0, 14.0 }, lights.Select(l => Math.Round(l.T, 3)));
        Assert.Equal(new[] { marks[0], marks[1], marks[2], marks[0], marks[1], marks[2] }, lights.Select(l => l.S));
        Assert.Equal(new[] { 0, 0, 0, 1, 1, 1 }, lights.Select(l => l.O));
        // the notes the marks sound light the mark, not the bar they repeat
        var sounding = pb.Notes!.Where(n => !n.L && n.P > 0).ToArray();
        Assert.All(sounding.Where(n => n.T % 8.0 >= 2.0 - 1e-6), n => Assert.Contains(n.S, marks));
        Assert.All(sounding.Where(n => n.T % 8.0 < 2.0 - 1e-6), n => Assert.DoesNotContain(n.S, marks));
        Assert.Contains(sounding, n => n.S == written && Math.Abs(n.T) < 1e-6);
        Assert.DoesNotContain(sounding, n => n.S == written && n.T > 1.0 && n.T < 8.0);
    }

    /// <summary>
    /// A `%` bar's notes say which written note each plays again (Q), so the preview's loop and
    /// A-B repeat tell them apart (owner's report 2026-11-17: A-B over bars whose `%` repeats a bar
    /// of the same two pitches sounded only the first beat — every later note, same S, O and pitch,
    /// was taken for a repeat). The written bar's notes carry no R.
    /// </summary>
    [Fact]
    public void TheServersNotes_HaveNoR_WhichMarksARelayedCandidate()
    {
        // The preview takes a list with any note's R set for an AI candidate's relayed notes and
        // lights nothing on its own score (previewHtml.ts followAlong: notes.some(n => n.R !== undefined)).
        // The `%` notes' source field was first named R: every score with a `%` stopped lighting
        // its notes while it played (owner's report 2026-11-17).
        Assert.Null(typeof(PlaybackNote).GetProperty("R"));
    }

    [Fact]
    public void APercentBarsNotes_SayTheWrittenNoteEachPlays()
    {
        const string doc = "tempo 4 = 120\ntime 4/4\npart m\nsection A { m { d8 d' d d' d d' d d' | % | % | } }\nscore { staff m }\n";
        var pb = Playback(doc, null);
        Assert.Null(pb.Error);
        var sounding = pb.Notes!.Where(n => !n.L && n.P > 0).OrderBy(n => n.T).ToArray();
        Assert.Equal(24, sounding.Length);
        int bar = doc.IndexOf("d8", StringComparison.Ordinal);
        int[] written = sounding.Take(8).Select(n => n.S).ToArray();
        Assert.All(sounding.Take(8), n => Assert.Null(n.Q));
        // each % bar: its eight notes play the eight written ones, in order, each its own
        foreach (var copy in new[] { sounding.Skip(8).Take(8), sounding.Skip(16).Take(8) })
        {
            Assert.Equal(written.Select(w => (int?)w), copy.Select(n => n.Q));
            Assert.Equal(8, copy.Select(n => (n.S, n.O, n.P, n.K, n.Q)).Distinct().Count());
        }
        Assert.Equal(bar, written[0]);
    }

    /// <summary>A chord row's `%` lights its mark for the bar too (owner's request 2026-11-16), and
    /// the chord it sounds again keeps its own printed copies: the second play lights its second.</summary>
    [Fact]
    public void AChordRowsPercent_LightsItsMark_ForTheWholeBar()
    {
        const string doc = "tempo 4 = 120\ntime 4/4\nsection A { chords h { C | % | G F | % | } }\nform { A A }\nscore { chords h }\n";
        var pb = Playback(doc, null);
        Assert.Null(pb.Error);
        int[] marks = Enumerable.Range(0, doc.Length).Where(i => doc[i] == '%').ToArray();
        int c = doc.IndexOf("C |", StringComparison.Ordinal);
        var lights = pb.Notes!.Where(n => n.L).OrderBy(n => n.T).ToArray();
        Assert.Equal(new[] { 2.0, 6.0, 10.0, 14.0 }, lights.Select(l => Math.Round(l.T, 3)));
        Assert.All(lights, l => Assert.Equal(2.0, l.D, 3));
        Assert.Equal(new[] { marks[0], marks[1], marks[0], marks[1] }, lights.Select(l => l.S));
        Assert.Equal(new[] { 0, 0, 1, 1 }, lights.Select(l => l.O));
        var sounding = pb.Notes!.Where(n => !n.L && n.P > 0).ToArray();
        // the % bars' chords light the mark; C lights only in its own bar, its copy 0 then 1
        Assert.All(sounding.Where(n => n.T % 8.0 is >= 2.0 - 1e-6 and < 4.0 - 1e-6 or >= 6.0 - 1e-6), n => Assert.Contains(n.S, marks));
        Assert.Equal(new[] { 0, 1 }, sounding.Where(n => n.S == c).Select(n => n.O).Distinct().OrderBy(o => o));
        Assert.All(sounding.Where(n => n.S == c), n => Assert.True(n.T % 8.0 < 2.0 - 1e-6, $"C at {n.T}"));
    }

    /// <summary>
    /// Each note names the bar it is PRINTED in (M, from 0 — what the page's bar boxes call data-m):
    /// the A-B repeat picks its bars by it (docs/ab-repeat-design.md). A repeat plays its bars again
    /// under their printed numbers; a pickup is bar 0; a section the form plays twice is printed
    /// twice, under new numbers.
    /// </summary>
    [Theory]
    [InlineData("time 4/4\npart m\nsection A { m { |: c'1 | d'1 :| e'1 | } }\nform { A }\nscore { staff m }\n", new[] { 0, 1, 0, 1, 2 })]
    [InlineData("time 4/4\npart m\nsection A { partial 4  m { g4 | c'1 | d'1 | } }\nform { A }\nscore { staff m }\n", new[] { 0, 1, 2 })]
    [InlineData("time 4/4\npart m\nsection A { m { c'1 | d'1 | } }\nform { A A }\nscore { staff m }\n", new[] { 0, 1, 2, 3 })]
    public void EachNote_NamesTheBarItIsPrintedIn(string doc, int[] bars)
    {
        var pb = Playback(doc, null);
        Assert.Null(pb.Error);
        Assert.Equal(bars, pb.Notes!.Where(n => n.P > 0 && !n.L).OrderBy(n => n.T).Select(n => n.M));
    }
}
