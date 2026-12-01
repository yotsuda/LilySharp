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
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.Midi;

/// <summary>
/// The sung voices (docs/singing-design.md §3–§4): a part's words on its notes in seconds, read
/// off the MIDI export's lyric events and clock — the page's placement and the playback's time,
/// nothing counted again. Session 1125.
/// </summary>
[Trait("Category", "Unit")]
public class SungVoicesTests
{
    private static List<SungVoice> Voices(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics.Select(d => d.Message)));
        var score = RenderSpecParser.FindAll(tree).FirstOrDefault();
        var midi = new MidiExporter { Form = score?.Form, Score = score }.Export(tree);
        return SungVoices.Read(midi, MidiClock.SecondsOf(midi));
    }

    private static string Book(string music, string words, string parts = "part melody { clef treble  instrument soprano }",
        string rows = "staff melody  lyrics verse on melody", string head = "", string singer = "singer sings verse on melody") => $$"""
        {{head}}
        tempo 4 = 120
        time 2/4
        {{parts}}
        section A {
          melody { {{music}} }
          lyrics verse { {{words}} }
        }
        {{singer}}
        form { A }
        score { {{rows}} }
        """;

    // The owner's 雪やこんこ, two bars: ゆ on c', its vowel held on the d (`_`), き, や | こん, こ and a rest.
    private const string YukiMusic = "c'8. d16 c8. d16 | c4 a8 r |";
    private const string YukiWords = "ゆ _ き や | こん こ |";

    // ── words over syllables (owner's request 2026-11-09, session 1190) ──

    [Fact]
    public void AHyphen_SaysTheNextSyllableIsOfTheSameWord()
    {
        var notes = Assert.Single(Voices(Book("c'4 d | e f |", "Twin- kle | lit- tle |", head: "language english"))).Notes;
        Assert.Equal(new[] { true, false, true, false }, notes.Select(n => n.Hyphen));
        Assert.Equal(new[] { "Twin", "kle", "lit", "tle" }, notes.Select(n => n.Lyric));
    }

    [Fact]
    public void AHyphen_MovesWithItsSyllableOntoAGrace()
    {
        var notes = Assert.Single(Voices(Book("grace { d'16 } c'4 d | e f |", "Twin- kle | lit- tle |", head: "language english"))).Notes;
        Assert.True(notes[0].Hyphen);       // the grace took the syllable
        Assert.False(notes[1].Hyphen);      // its note carries the vowel on
    }

    // ── the breath heard (owner's decisions 2026-11-09, session 1184) ──

    [Fact]
    public void ABreathBeforeANote_IsHeard()
    {
        var notes = Assert.Single(Voices(Book("c'4@breath d | e f |", "さ く | ら よ |"))).Notes;
        Assert.True(notes[0].Inhale);
        Assert.False(notes[1].Inhale);
    }

    [Fact]
    public void ABreathBeforeARest_IsNot()
        => Assert.False(Assert.Single(Voices(Book("c'4@breath r | d e |", "さ | く ら |"))).Notes[0].Inhale);

    [Fact]
    public void ABreathOnTheLastNote_IsNot()
        => Assert.False(Assert.Single(Voices(Book("c'4 d | e f@breath |", "さ く | ら よ |"))).Notes[^1].Inhale);

    [Fact]
    public void ACaesura_IsASilence()
    {
        var notes = Assert.Single(Voices(Book("c'4@caesura d | e f |", "さ く | ら よ |"))).Notes;
        Assert.True(notes[0].Breath);
        Assert.False(notes[0].Inhale);
    }

    // ── dynamics and graces (owner's request 2026-11-09, session 1183) ──

    private static double Square(double velocity) => Math.Round(Math.Pow(velocity / 90, 2), 4);

    [Fact]
    public void NoMarking_LeavesTheAudioAlone()
        => Assert.All(Assert.Single(Voices(Book("c'4 d | e f |", "さ く | ら よ |"))).Notes, n => { Assert.Null(n.Level); Assert.Null(n.LevelEnd); });

    [Fact]
    public void ADynamic_IsTheLevelOfItsNotes()
    {
        var notes = Assert.Single(Voices(Book("c'4@p d | e f@f |", "さ く | ら よ |"))).Notes;
        Assert.Equal(new double?[] { Square(70), Square(70), Square(70), Square(95) }, notes.Select(n => n.Level));
        Assert.All(notes, n => Assert.Null(n.LevelEnd));
    }

    [Fact]
    public void AnAccent_IsItsNotesAlone()
    {
        var notes = Assert.Single(Voices(Book("c'4@p d@accent | e f |", "さ く | ら よ |"))).Notes;
        Assert.True(notes[1].Level > notes[0].Level);
        Assert.Equal(notes[0].Level, notes[2].Level);
    }

    [Fact]
    public void AHairpin_RunsToTheNextLevel()
    {
        var notes = Assert.Single(Voices(Book("c'4@p@cresc d | e f@f |", "さ く | ら よ |"))).Notes;
        Assert.Equal(Square(70), notes[0].Level);
        Assert.Equal(Square(70 + (25.0 / 3)), notes[0].LevelEnd);
        Assert.Equal(Square(70 + (25.0 / 3)), notes[1].Level);
        Assert.Equal(Square(70 + (50.0 / 3)), notes[1].LevelEnd);
        Assert.Equal(Square(95), notes[3].Level);
        Assert.Null(notes[3].LevelEnd);
    }

    [Fact]
    public void AnAccentInsideAHairpin_IsOverTheHairpin_WhichGoesOnThroughIt()
    {
        // The accented note used to be read as the level the crescendo was going to: the
        // hairpin ended on it and the third note fell back to piano.
        var notes = Assert.Single(Voices(Book("c'4@p@cresc d@accent | e f@f |", "さ く | ら よ |"))).Notes;
        Assert.Equal(Square(70 + (25.0 / 3) + 20), notes[1].Level);
        Assert.Equal(Square(70 + (50.0 / 3)), notes[2].Level);
        Assert.Equal(Square(95), notes[2].LevelEnd);
        Assert.Equal(Square(95), notes[3].Level);
    }

    [Fact]
    public void AHairpinWithNothingAfterIt_GoesTwoDynamics_AndStays()
    {
        var notes = Assert.Single(Voices(Book("c'4@decresc d | e f@!decresc | g a |", "さ く | ら よ | き く |"))).Notes;
        Assert.True(notes[2].Level < notes[0].Level);
        Assert.Equal(Square(74), notes[3].Level);
        Assert.Equal(Square(74), notes[5].Level);
    }

    [Fact]
    public void ACaesura_IsABreath()
    {
        var notes = Assert.Single(Voices(Book("c'4@caesura d | e f |", "さ く | ら よ |"))).Notes;
        Assert.True(notes[0].Breath);
        Assert.Equal(1.0 / 3, notes[0].Duration, 6);
    }

    [Fact]
    public void ALeadingGrace_TakesTheSyllable_AndItsNoteCarriesTheVowelOn()
    {
        var notes = Assert.Single(Voices(Book("grace { d'16 } c'4 d | e f |", "さ く | ら よ |"))).Notes;
        Assert.Equal(new[] { "さ", null, "く", "ら", "よ" }, notes.Select(n => n.Lyric));
        Assert.True(notes[1].Melisma);
        Assert.Equal(notes[1].Start, notes[0].Start + notes[0].Duration, 6);
    }

    [Fact]
    public void AnAfterGrace_CarriesTheVowelOfTheNoteBefore()
    {
        var notes = Assert.Single(Voices(Book("c'2 afterGrace { d16 } | e2 |", "さ | く |"))).Notes;
        Assert.Equal(new[] { "さ", null, "く" }, notes.Select(n => n.Lyric));
        Assert.True(notes[1].Melisma);
    }

    // ── @breath (owner's request 2026-11-09, session 1182) ──

    [Fact]
    public void ABreathMark_MakesRoomInItsNote_AndTheNextStartsOnTheBeat()
    {
        var notes = Assert.Single(Voices(Book("c'4@breath d | e f |", "さ く | ら よ |"))).Notes;
        Assert.True(notes[0].Breath);
        Assert.Equal(1.0 / 3, notes[0].Duration, 6);        // a third of a 0.5 s note, under the quarter-second
        Assert.Equal(0.5, notes[1].Start, 6);
        Assert.False(notes[1].Breath);
        Assert.Equal(0.5, notes[1].Duration, 6);
    }

    [Fact]
    public void ALongNote_GivesAQuarterOfASecond()
    {
        var notes = Assert.Single(Voices(Book("c'2@breath | d2 |", "さ | く |"))).Notes;
        Assert.Equal(0.75, notes[0].Duration, 6);
        Assert.Equal(1.0, notes[1].Start, 6);
    }

    [Fact]
    public void ABreathBeforeARest_TakesNothingMore()
    {
        var notes = Assert.Single(Voices(Book("c'4@breath r | d e |", "さ | く ら |"))).Notes;
        Assert.True(notes[0].Breath);
        Assert.Equal(0.5, notes[0].Duration, 6);
    }

    [Fact]
    public void ABreathOnAChord_IsItsTopNotes()
    {
        var notes = Assert.Single(Voices(Book("<c' e>4@breath d | e f |", "さ く | ら よ |"))).Notes;
        Assert.Equal(64, notes[0].Pitch);
        Assert.True(notes[0].Breath);
        Assert.Equal(1.0 / 3, notes[0].Duration, 6);
    }

    [Fact]
    public void ABreathOnABareDuration_AndOnTheTiesEnd_Count()
    {
        var bare = Assert.Single(Voices(Book("c'4 4@breath | d e |", "さ く | ら よ |"))).Notes;
        Assert.True(bare[1].Breath);
        var tied = Assert.Single(Voices(Book("c'4~ c@breath | d e |", "さ | ら よ |"))).Notes;
        Assert.True(tied[0].Breath);
        Assert.Equal(1.0 - 0.25, tied[0].Duration, 6);
    }

    [Fact]
    public void NoMark_NoBreathBetweenJoinedNotes()
        => Assert.All(Assert.Single(Voices(Book("c'4 d | e f |", "さ く | ら よ |"))).Notes.SkipLast(1), n => Assert.False(n.Breath));

    [Fact]
    public void TheWords_StandOnTheirNotes_InSeconds_AndAHeldNoteIsAMelisma()
    {
        var voice = Assert.Single(Voices(Book(YukiMusic, YukiWords)));
        Assert.Equal("melody", voice.Part);
        Assert.Equal("ja", voice.Language);
        Assert.Empty(voice.Warnings);
        Assert.Equal(new[] { "ゆ", null, "き", "や", "こん", "こ" }, voice.Notes.Select(n => n.Lyric));
        Assert.Equal(new[] { false, true, false, false, false, false }, voice.Notes.Select(n => n.Melisma));
        // 120 to the quarter: a quarter is 0.5 s, a dotted eighth 0.375 s, a sixteenth 0.125 s.
        Assert.Equal(new[] { 0.0, 0.375, 0.5, 0.875, 1.0, 1.5 }, voice.Notes.Select(n => System.Math.Round(n.Start, 6)));
        Assert.Equal(new[] { 0.375, 0.125, 0.375, 0.125, 0.5, 0.25 }, voice.Notes.Select(n => System.Math.Round(n.Duration, 6)));
        Assert.Equal(new double[] { 60, 62, 60, 62, 60, 57 }, voice.Notes.Select(n => n.Pitch));
    }

    [Fact]
    public void ABreath_IsAfterTheLastNoteBeforeARest_AndAfterTheLast()
    {
        var voice = Assert.Single(Voices(Book(YukiMusic, YukiWords)));
        // や runs straight into こん across the bar line: no breath there; こ is followed by a rest.
        Assert.Equal(new[] { false, false, false, false, false, true }, voice.Notes.Select(n => n.Breath));
        var two = Assert.Single(Voices(Book("c'4 r | d4 e |", "a | b c |", head: "language english")));
        Assert.Equal(new[] { true, false, true }, two.Notes.Select(n => n.Breath));
    }

    [Fact]
    public void ASlurredNote_TakesNoSyllable_AndIsAMelisma()
    {
        // LilyPond's \lyricsto: the notes inside the slur take none (the words are per bar).
        var voice = Assert.Single(Voices(Book("c'4( d) | e f |", "la | la la |", head: "language english")));
        Assert.Equal(new[] { "la", null, "la", "la" }, voice.Notes.Select(n => n.Lyric));
        Assert.Equal(new[] { false, true, false, false }, voice.Notes.Select(n => n.Melisma));
    }

    [Fact]
    public void AChord_SingsItsTopNote()
    {
        var voice = Assert.Single(Voices(Book("<c' e' g'>4 r | <d' f'>2 |", "a | b |", head: "octave absolute\nlanguage english")));
        Assert.Equal(new double[] { 67, 65 }, voice.Notes.Select(n => n.Pitch));
        Assert.Equal(new[] { "a", "b" }, voice.Notes.Select(n => n.Lyric));
    }

    [Fact]
    public void NotesAfterTheWordsRanOut_AreNotSung_PastARest()
    {
        var voice = Assert.Single(Voices(Book("c'4 d | r e | f g |", "a b |", head: "language english")));
        Assert.Equal(new[] { "a", "b" }, voice.Notes.Select(n => n.Lyric));
    }

    [Fact]
    public void SyllablesThatAreNotKana_AreNotSung_AndSaidInAWarning()
    {
        // Until Orecchiante's request 29 (2026-11-27) 雪 went to the engine, which refused the part.
        var voice = Assert.Single(Voices(Book("c'4 d | e2 |", "雪 や | こ |")));
        Assert.Equal(new[] { "や", "こ" }, voice.Notes.Select(n => n.Lyric));
        var warning = Assert.Single(voice.Warnings);
        Assert.Contains("雪", warning);
        Assert.DoesNotContain("や", warning);
    }

    [Fact]
    public void APartWithNoWords_IsNoVoice_AndEachPartWithWordsAndAVoiceIsOne()
    {
        var book = """
            time 2/4
            part sop { instrument soprano }
            part alt { instrument alto }
            section A {
              sax { c'4 d | e2 | }
              sop { g'4 a | b2 | }
              alt { e'4 f | g2 | }
              lyrics s { ラ ラ | ラ | }
              lyrics a { ル ル | ル | }
            }
            singer sings s on sop
            singer sings a on alt
            form { A }
            score { staff sax  staff sop  lyrics s on sop  staff alt  lyrics a on alt }
            score { staff sax  staff sop  lyrics s on sop  staff alt  lyrics a on alt }
            """;
        var voices = Voices(book);
        Assert.Equal(new[] { "sop", "alt" }, voices.Select(v => v.Part));
        Assert.All(voices, v => Assert.Equal(3, v.Notes.Count));
    }

    [Fact]
    public void TwoLyricRowsOnOnePart_AreOneVoice_TheFirstWords()
    {
        // The owner's file prints the verse under the melody twice (two rows): one voice, sung once.
        var voices = Voices(Book(YukiMusic, YukiWords,
            rows: "staff melody  lyrics verse on melody  staff melody  lyrics verse on melody"));
        var voice = Assert.Single(voices);
        Assert.Equal(6, voice.Notes.Count);
    }

    /// <summary>A part a singer line sings (docs/lyrics-singer-design.md): its track's program — the
    /// stand-in the preview plays while there is no voice, and what the .mid plays — is its named
    /// instrument, else its preset's sound, else the General MIDI choir; a part with no singer
    /// keeps LilyPond's acoustic grand.</summary>
    [Theory]
    [InlineData("part melody { clef treble }", false, 0)]
    [InlineData("part melody { clef treble }", true, 52)]
    [InlineData("part melody { midiInstrument \"flute\" }", true, 73)]
    [InlineData("part melody { instrument soprano }", true, 52)]
    [InlineData("part melody { instrument piano }", true, 0)]
    public void ASungPartsStandIn_IsItsInstrument_ElseTheChoir(string part, bool sung, int program)
    {
        var tree = SyntaxTree.Parse(Book(YukiMusic, YukiWords, parts: part, singer: sung ? "singer sings verse on melody" : ""));
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics.Select(d => d.Message)));
        var score = RenderSpecParser.FindAll(tree).First();
        var midi = new MidiExporter { Form = score.Form, Score = score }.Export(tree);
        var track = midi.Tracks.Single(t => t.Name == "melody");
        Assert.Equal(program, track.Program);
    }

    // ── who sings (owner's decision 2026-11-10, session 1217): words are sung where a voice is asked for ──

    [Theory]
    [InlineData("part melody { clef treble }", "", false)]
    [InlineData("part melody { instrument soprano }", "", false)]      // a voice's preset asks for nothing
    [InlineData("part melody { clef treble }", "singer sings verse", true)]
    [InlineData("part melody { instrument piano-right }", "singer sings verse", true)]
    [InlineData("part melody { clef treble }", "singer \"a/b\" sings verse", true)]
    [InlineData("part melody { clef treble }", "singer male sings verse on melody", true)]
    public void WordsAreSung_OnlyWhereASingerLineSaysSo(string part, string singer, bool sung)
        => Assert.Equal(sung, Voices(Book(YukiMusic, YukiWords, parts: part, singer: singer)).Count == 1);

    [Fact]
    public void ASingerLineThatNamesAVoice_ReachesThePart()
    {
        var voice = Assert.Single(Voices("""
            part melody { clef treble }
            section A {
              melody { voice alt { c'4 d e f | } { c4 d e f | } }
              lyrics verse { ら ら ら ら | }
            }
            singer "a/b" sings verse on alt
            form { A }
            score { staff melody  lyrics verse on alt }
            """));
        Assert.Equal("a/b", voice.Singer);
    }

    [Fact]
    public void APartNoStaffShows_DoesNotSound()
    {
        var tree = SyntaxTree.Parse("""
            time 2/4
            part melody { clef treble }
            part horn { instrument horn }
            section A {
              melody { c'4 d | e2 | }
              horn { c'4 d | e2 | }
              lyrics verse { ラ ラ | ラ | }
            }
            form { A }
            score { staff horn  lyrics verse on melody }
            """);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics.Select(d => d.Message)));
        var score = RenderSpecParser.FindAll(tree).First();
        var midi = new MidiExporter { Form = score.Form, Score = score }.Export(tree);
        Assert.DoesNotContain(midi.Tracks, t => t.Name == "melody" && t.Notes.Count > 0);
    }

    [Fact]
    public void AHiddenStaff_IsSungWithoutBeingShown()
    {
        var voice = Assert.Single(Voices("""
            time 2/4
            part melody { clef treble }
            part horn { instrument horn }
            section A {
              melody { c'4 d | e2 | }
              horn { c'4 d | e2 | }
              lyrics verse { ラ ラ | ラ | }
            }
            singer sings verse on melody
            form { A }
            score { staff horn  staff melody hidden }
            """));
        Assert.Equal("verse", voice.Track);
    }

    [Fact]
    public void AScoreWithEveryStaffHidden_IsRefused()
    {
        var validator = new LilySharp.Core.Semantics.LyricSingsValidator();
        validator.Validate(SyntaxTree.Parse(Book(YukiMusic, YukiWords, rows: "staff melody hidden")));
        Assert.Contains(validator.Diagnostics, d => d.Code == LilySharp.Core.Syntax.DiagnosticCodes.ScoreAllStavesHidden);
    }

    [Fact]
    public void AVoice_NamesTheLyricsTrackItSings()
    {
        var voice = Assert.Single(Voices(Book(YukiMusic, YukiWords, parts: "part melody { instrument soprano }")));
        Assert.Equal("verse", voice.Track);
    }

    [Fact]
    public void WordsNotSung_StayInTheMidiFile()
    {
        var tree = SyntaxTree.Parse(Book(YukiMusic, YukiWords, parts: "part melody { clef treble }", singer: ""));
        var score = RenderSpecParser.FindAll(tree).First();
        var midi = new MidiExporter { Form = score.Form, Score = score }.Export(tree);
        Assert.Contains(midi.Tracks.SelectMany(t => t.Lyrics), l => l.Text == "ゆ" && !l.Voiced);
        Assert.Empty(SungVoices.Read(midi, MidiClock.SecondsOf(midi)));
    }

    // ── a sung part on a condensed staff (owner, 2026-11-13, kaze.lys) ──

    // The owner's choir, cut to three sections: a key change opens the Bridge, a key and a
    // meter change the Final, and the alto is the SECOND part of the vocal score's condensed
    // staff. Its words are read off a staff added for it (LyricSinger.WithSungWords), which
    // had lost the changes the condensed staff junks from its later parts while the words had
    // been placed counting them: the Bridge's first あ was gone, and the Final's か ぜ よ stood
    // one note late with its よ off the bar. NEUTRINO refused the phrase that began wordless.
    private const string Choir = """
        language japanese
        tempo 4 = 112
        time 3/4
        key d major
        octave absolute
        part sop { instrument soprano  lyrics sw }
        part alt { instrument alto  lyrics aw }
        part pr { instrument piano-right }
        singer female "neutrino/REINA" on alt
        section Spoken {
          sop { b'4 b' b'@caesura | }
          alt { b'4 b' b'@caesura | }
          lyrics sw { う た を | }
          lyrics aw { う た を | }
          pr { b'2. | }
        }
        section Bridge {
          key e major
          sop { <e' gis'>2( <gis' b'>4 | <a' cis''>2.) | b'2 b'4 | }
          alt { b2.( | cis'2.) | dis'2 dis'4 | }
          lyrics sw { Ah[あ] __ | | Ah[あ] か | }
          lyrics aw { Ah[あ] __ | | Ah[あ] か | }
          pr { r4 e''4 e'' | r4 e'' e'' | b'2. | }
        }
        section Final {
          key e major
          time 4/4
          sop { gis''2 fis''4 e'' | fis''4 b'2 b'4 | }
          alt { r4 b'4 b' gis' | r4 b'4 b' fis' | }
          lyrics sw { ぜ よ う | た え こ | }
          lyrics aw { か ぜ よ | か ぜ よ | }
          pr { e'1 | e'1 | }
        }
        form { Spoken Bridge Final }
        score { staff sop  lyrics sw  staff alt  lyrics aw }
        score choir { staff sop  lyrics sw  staff alt  lyrics aw  grandStaff { staff pr } }
        score vocal { condensedStaff { sop alt }  lyrics sw on sop  grandStaff { staff pr } }
        score bare { condensedStaff { sop alt } }
        score under { condensedStaff { alt sop } }
        """;

    private static string?[] AltoOf(string scoreName)
    {
        var tree = SyntaxTree.Parse(Choir);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics.Select(d => d.Message)));
        var score = RenderSpecParser.FindAll(tree).Single(s => (s.Name ?? "") == scoreName);
        var midi = new MidiExporter { Form = score.Form, Score = score }.Export(tree);
        var voice = Assert.Single(SungVoices.Read(midi, MidiClock.SecondsOf(midi)), v => v.Part == "alt");
        return voice.Notes.Select(n => n.Lyric).ToArray();
    }

    [Theory]
    [InlineData("")]
    [InlineData("choir")]
    [InlineData("vocal")]
    [InlineData("bare")]
    [InlineData("under")]
    public void APartOnACondensedStaff_SingsTheWordsItSingsOnAStaffOfItsOwn(string score)
        => Assert.Equal(
            new[] { "う", "た", "を", /* Bridge */ "あ", null, "あ", "か", /* Final */ "か", "ぜ", "よ", "か", "ぜ", "よ" },
            AltoOf(score));

    [Fact]
    public void APartsOwnStaffBesideACondensedStaff_KeepsItsKeyAndMeterChanges()
    {
        // The page's side of the same fault: `staff alt` beside `condensedStaff { sop alt }`
        // drew no new key signature at the Bridge and no meter at the Final.
        var tree = SyntaxTree.Parse(Choir + "\nscore both { condensedStaff { sop alt }  staff alt  lyrics aw }\n");
        var spec = RenderSpecParser.FindAll(tree).Single(s => s.Name == "both");
        var page = new MeasureCollector().CollectMultiStaff(tree, spec);
        var own = page.StaffGroups.SelectMany(g => g.Staves).Last().PrimaryVoice.Measures;
        Assert.Contains(own[1].Items, i => i is LilySharp.Core.Svg.Model.KeySignatureChangeItem);
        Assert.Contains(own[4].Items, i => i is LilySharp.Core.Svg.Model.TimeSignatureChangeItem);
        // …and the condensed staff still takes one of each: the alto's are junked there.
        var condensed = page.StaffGroups.SelectMany(g => g.Staves).First();
        Assert.DoesNotContain(condensed.Voices[1].Measures[1].Items, i => i is LilySharp.Core.Svg.Model.KeySignatureChangeItem);
        // The words under the alto's own staff stand on its notes: Ah on the Bridge's first.
        var ah = page.Lyrics.First(l => l.Text == "Ah");
        Assert.IsType<LilySharp.Core.Svg.Model.NoteItem>(own[ah.MeasureIndex].Items[ah.ItemIndex]);
        Assert.Equal(1, ah.MeasureIndex);
    }

    // ── a phrase never begins with a note that has no syllable (owner, 2026-11-13) ──

    [Fact]
    public void AHeldNoteAfterABreath_BeginsAPhraseOnTheVowel()
    {
        var notes = Assert.Single(Voices(Book("c'4( d'@breath | e' f') |", "か | |"))).Notes;
        Assert.Equal(new[] { "か", null, "あ", null }, notes.Select(n => n.Lyric));
        Assert.Equal(new[] { false, true, false, true }, notes.Select(n => n.Melisma));
        Assert.True(notes[1].Breath);
    }

    [Fact]
    public void AHeldNoteAfterACaesura_HoldsAnNAsAnN()
        => Assert.Equal(new[] { "こん", null, "ん", null },
            Assert.Single(Voices(Book("c'4( d'@caesura | e' f') |", "こん | |"))).Notes.Select(n => n.Lyric));

    [Fact]
    public void AHeldNoteAfterAStaccatoNote_IsSungAndBeginsAPhrase()
    {
        // Until 2026-11-13 the cut made a gap in ticks, and the rest of the hold was not sung at all.
        var notes = Assert.Single(Voices(Book("c'4@staccato( d' | e' f') |", "きょ | |"))).Notes;
        Assert.Equal(new[] { "きょ", "お", null, null }, notes.Select(n => n.Lyric));
    }

    [Fact]
    public void ANoteAfterARestWithNoWords_IsStillNotSung()
        => Assert.Equal(new[] { "か", null },
            Assert.Single(Voices(Book("c'4( d' | r e') |", "か | |"))).Notes.Select(n => n.Lyric));

    [Fact]
    public void AnotherLanguagesHeldNote_SingsItsSyllableAgain()
        => Assert.Equal(new[] { "Ah", null, "Ah", null },
            Assert.Single(Voices(Book("c'4( d'@breath | e' f') |", "Ah | |", head: "language english"))).Notes.Select(n => n.Lyric));

    [Theory]
    [InlineData("か", "あ")]
    [InlineData("きょ", "お")]
    [InlineData("こん", "ん")]
    [InlineData("そっ", "お")]
    [InlineData("ラー", "あ")]
    [InlineData("を", "お")]
    [InlineData("ろう", "う")]
    [InlineData("雪", "雪")]
    public void TheVowelAHeldNoteSings_IsTheLastMoras(string syllable, string vowel)
        => Assert.Equal(vowel, SungVoices.VowelOf(syllable, SungVoices.Japanese));

    [Fact]
    public void NoPhraseOfTheChoir_BeginsWithoutASyllable()
    {
        var tree = SyntaxTree.Parse(Choir.Replace("singer female \"neutrino/REINA\" on alt", "singer female on sop\nsinger female on alt"));
        foreach (var score in RenderSpecParser.FindAll(tree))
        {
            var midi = new MidiExporter { Form = score.Form, Score = score }.Export(tree);
            foreach (var voice in SungVoices.Read(midi, MidiClock.SecondsOf(midi)))
                for (int i = 0; i < voice.Notes.Count; i++)
                    Assert.True(voice.Notes[i].Lyric != null || (i > 0 && !voice.Notes[i - 1].Breath),
                        $"{score.Name}/{voice.Part}: note {i} begins a phrase with no syllable");
        }
    }

    [Fact]
    public void AnElision_IsSungAsBothKanaOnItsNote()
    {
        // `ろ~う` prints ろ‿う; sent as printed it was "not kana" (owner, 2026-11-13, kaze.lys).
        var voice = Assert.Single(Voices(Book("c'4 d' | e' f' |", "だ ろ~う | か ら |")));
        Assert.Equal(new[] { "だ", "ろう", "か", "ら" }, voice.Notes.Select(n => n.Lyric));
        Assert.Empty(voice.Warnings);
    }

    [Fact]
    public void ASyllableThatIsNotKana_SaysWhereItsNoteIs()
    {
        string book = Book("c'4 d' | e' f' |", "ゆ き | Wheee ら |");     // `la` is sung as ら since Orecchiante's request 29
        var voice = Assert.Single(Voices(book));
        Assert.Contains("Wheee", Assert.Single(voice.Warnings));
        Assert.Equal(book.IndexOf("e' f'", StringComparison.Ordinal), voice.WarningAt);
    }

    [Fact]
    public void Kana_IsHiraganaKatakanaAndTheLongVowelMark()
    {
        Assert.True(SungVoices.IsKana("ゆ"));
        Assert.True(SungVoices.IsKana("こん"));
        Assert.True(SungVoices.IsKana("ラー"));
        Assert.True(SungVoices.IsKana("ｱ"));
        Assert.False(SungVoices.IsKana("雪"));
        Assert.False(SungVoices.IsKana("la"));
        Assert.False(SungVoices.IsKana(""));
    }

    // ── a bar the words leave empty (owner's report 2026-12-01, Untitled-1.lys) ──

    [Fact]
    public void ABarTheWordsLeaveEmpty_IsNotSung()
    {
        // The owner's file: the voice held え through the three empty bars.
        var voice = Assert.Single(Voices("""
            tempo 100
            time 4/4
            part melody {
              lyrics verse
              section A { e'4 d e f | g2 g | c d | e f }
            }
            lyrics verse {
              section A {
                ほ え ほ え | | | |
              }
            }
            form { A }
            singer female on melody sings verse
            score { staff melody  lyrics verse }
            """));
        Assert.Equal(new[] { "ほ", "え", "ほ", "え" }, voice.Notes.Select(n => n.Lyric));
        Assert.True(voice.Notes[^1].Breath);
    }

    [Fact]
    public void AHoldAcrossABarLine_IsStillSung()
    {
        var notes = Assert.Single(Voices(Book("c'4 d | e f |", "あ _ | _ _ |"))).Notes;
        Assert.Equal(new string?[] { "あ", null, null, null }, notes.Select(n => n.Lyric));
        Assert.Equal(new[] { false, true, true, true }, notes.Select(n => n.Melisma));
    }

    // ── to hold a vowel, write `_` (owner's decision 2026-12-01) ──

    [Fact]
    public void TheNotesLeftAfterABarsLastSyllable_AreNotSung()
    {
        // Three syllables over four notes in one bar, nothing holding the fourth: the voice rests
        // there (it carried ら on until 2026-12-01).
        var notes = Assert.Single(Voices(Book("c'8 d e f | g4 a |", "さ く ら | よ い |"))).Notes;
        Assert.Equal(new[] { "さ", "く", "ら", "よ", "い" }, notes.Select(n => n.Lyric));
        Assert.True(notes[2].Breath);
    }

    [Fact]
    public void ABarTheWordsDoNotWriteAtAll_IsNotSung()
    {
        // The words end before the music (no `| |` written): the bars after rest too, as
        // `| |` does (they were the last syllable's melisma until 2026-12-01).
        var notes = Assert.Single(Voices(Book("c'4 d | e f |", "さ く |"))).Notes;
        Assert.Equal(new[] { "さ", "く" }, notes.Select(n => n.Lyric));
    }

    [Fact]
    public void TheOwnersFile_WithTheBarsNotWritten_SingsBarOneOnly()
    {
        var voice = Assert.Single(Voices("""
            tempo 100
            time 4/4
            part melody {
              lyrics verse
              section A { e'4 d e f | g2 g | c d | e f }
            }
            lyrics verse {
              section A {
                ほ え ほ え |
              }
            }
            form { A }
            singer female on melody sings verse
            score { staff melody  lyrics verse }
            """));
        Assert.Equal(new[] { "ほ", "え", "ほ", "え" }, voice.Notes.Select(n => n.Lyric));
    }

    [Fact]
    public void SlurredNotes_AreStillTheSyllablesMelisma()
    {
        // A slur's notes take no syllable (LyricsCollector.BuildNoteIndices): held, and sung.
        var notes = Assert.Single(Voices(Book("c'8( d e) f | g4 a |", "さ く | よ い |"))).Notes;
        Assert.Equal(new string?[] { "さ", null, null, "く", "よ", "い" }, notes.Select(n => n.Lyric));
        Assert.Equal(new[] { false, true, true, false, false, false }, notes.Select(n => n.Melisma));
    }

    [Fact]
    public void ASlurAcrossABarLine_HoldsIntoTheNextBar()
    {
        var notes = Assert.Single(Voices(Book("c'4 d( | e) f |", "さ く | よ |"))).Notes;
        Assert.Equal(new string?[] { "さ", "く", null, "よ" }, notes.Select(n => n.Lyric));
    }

    [Fact]
    public void ATiedNote_IsStillHeld()
    {
        var notes = Assert.Single(Voices(Book("c'4 d~ | d e |", "さ く | よ |"))).Notes;
        // The tie merges into one note in the playback, or holds く over its second note.
        Assert.Equal(new[] { "さ", "く", "よ" }, notes.Where(n => n.Lyric != null).Select(n => n.Lyric));
        Assert.Equal(4 * 0.5, notes.Where(n => n.Lyric != null || n.Melisma).Sum(n => n.Duration), 2);
    }

    [Fact]
    public void ASlurAfterTheWordsRunOut_IsNotSung()
    {
        // The slur opens on a note no syllable took: nothing holds it.
        var notes = Assert.Single(Voices(Book("c'4 d | e( f) |", "さ く |"))).Notes;
        Assert.Equal(new[] { "さ", "く" }, notes.Select(n => n.Lyric));
    }

    [Fact]
    public void AnEmptyBarOfTheSecondVerse_SilencesOnlyTheSecondPass()
    {
        var voice = Assert.Single(Voices("""
            tempo 4 = 120
            time 2/4
            part melody { clef treble  instrument soprano }
            section A {
              melody { c'4 d | e f | }
              lyrics verse {
                verse 1 { さ く | ら よ | }
                verse 2 { は な | | }
              }
            }
            singer sings verse on melody
            form { A A }
            score { staff melody  lyrics verse on melody }
            """));
        Assert.Equal(new[] { "さ", "く", "ら", "よ", "は", "な" }, voice.Notes.Select(n => n.Lyric));
        Assert.True(voice.Notes[^1].Breath);
    }

    // ── a quoted blank (owner's decision 2026-12-01: the voice rests there, as the page holds nothing) ──

    [Fact]
    public void AQuotedBlank_IsARest_AndSoAreTheWordlessNotesAfterIt()
    {
        // さ on c', a blank on d, nothing on e and f: only さ is sung in the bar.
        var notes = Assert.Single(Voices(Book("c'8 d e f | g4 a |", "さ \"\" | よ い |"))).Notes;
        Assert.Equal(new[] { "さ", "よ", "い" }, notes.Select(n => n.Lyric));
        Assert.True(notes[0].Breath);       // the phrase ends before the blank
    }

    [Fact]
    public void ASyllableAfterABlank_BeginsAPhraseOfItsOwn()
    {
        var notes = Assert.Single(Voices(Book("c'8 d e f | g4 a |", "さ \"\" く ら | よ い |"))).Notes;
        Assert.Equal(new[] { "さ", "く", "ら", "よ", "い" }, notes.Select(n => n.Lyric));
        Assert.True(notes[0].Breath);
        Assert.False(notes[1].Melisma);
        Assert.Equal(0.5, notes[1].Start, 3);   // e', the third eighth at 4 = 120
    }

    [Fact]
    public void AHoldAfterASyllable_IsStillSung_WhereNoBlankIs()
    {
        var notes = Assert.Single(Voices(Book("c'8 d e f | g4 a |", "さ _ く ~ | よ い |"))).Notes;
        Assert.Equal(new string?[] { "さ", null, "く", null, "よ", "い" }, notes.Select(n => n.Lyric));
    }

    [Fact]
    public void ABlankInTheSecondVerse_RestsOnlyInTheSecondPass()
    {
        var voice = Assert.Single(Voices("""
            tempo 4 = 120
            time 2/4
            part melody { clef treble  instrument soprano }
            section A {
              melody { c'4 d | e f | }
              lyrics verse {
                verse 1 { さ く | ら よ | }
                verse 2 { は "" | な よ | }
              }
            }
            singer sings verse on melody
            form { A A }
            score { staff melody  lyrics verse on melody }
            """));
        Assert.Equal(new[] { "さ", "く", "ら", "よ", "は", "な", "よ" }, voice.Notes.Select(n => n.Lyric));
        Assert.True(voice.Notes[4].Breath);     // は, before the blank
    }

}
