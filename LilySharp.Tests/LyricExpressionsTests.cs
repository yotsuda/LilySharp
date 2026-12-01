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
using System.Text.Json;
using LilySharp.Core.Audio;
using LilySharp.Core.LilyPond;
using LilySharp.Core.Midi;
using LilySharp.Core.Music;
using LilySharp.Core.MusicXml;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Expressions of the voice written on the words — <c>ゆ@breathy</c>, <c>き@whisper@breathOut</c>,
/// <c>verse 2@whisper { … }</c> (Cantoria's request 4, 2026-12-01; <see cref="LyricExpressions"/>):
/// the sung score carries them as <c>"expressions": [...]</c> on the syllable's note; the page and
/// every file print the word alone.
/// </summary>
[Trait("Category", "Unit")]
public sealed class LyricExpressionsTests
{
    private static string Book(string words, string music = "c'4 d e f |", string language = "japanese", string head = "lyrics") => $$"""
        tempo 4 = 120
        time 4/4
        part melody { clef treble  instrument soprano }
        section A {
          melody { {{music}} }
          {{head}} words language {{language}} { {{words}} }
        }
        singer sings words on melody
        form { A }
        score { staff melody  lyrics words on melody }
        """;

    private static SungVoice Voice(SyntaxTree tree)
    {
        var score = RenderSpecParser.FindAll(tree).First();
        var midi = new MidiExporter { Form = score.Form, Score = score }.Export(tree);
        return Assert.Single(SungVoices.Read(midi, MidiClock.SecondsOf(midi)));
    }

    private static string?[] Sent(SyntaxTree tree) => Voice(tree).Notes.Select(n => n.Expressions).ToArray();

    [Theory]
    [InlineData("ゆ@breathy", "ゆ", "ゆ", null, "breathy")]
    [InlineData("漢[かん]@whisper", "漢", "かん", null, "whisper")]
    [InlineData("병[/pp.y.eo.NG/]@crisp", "병", "병", "pp y eo NG", "crisp")]
    [InlineData("漢[かん][/k.a.N/]@dark", "漢", "かん", "k a N", "dark")]
    [InlineData("き@whisper@breathOut", "き", "き", null, "whisper breathOut")]
    [InlineData("き@BREATHOUT@Whisper", "き", "き", null, "breathOut whisper")]     // any case; written canonical
    [InlineData("き@ord@crisp", "き", "き", null, "ord crisp")]
    public void AnExpression_IsGluedLast_AndIsNoPartOfTheWord(string raw, string printed, string sung, string? phonemes, string words)
    {
        var w = LyricReading.Parse(raw);
        Assert.Null(w.ReadingProblem);
        Assert.Null(w.ExpressionProblem);
        Assert.Equal(printed, w.Printed);
        Assert.Equal(sung, w.Sung);
        Assert.Equal(phonemes, w.Phonemes);
        Assert.Equal(words.Split(' '), w.Expressions);
        Assert.Equal((printed, sung, (string?)null), LyricReading.Split(raw));
        Assert.DoesNotContain(LyricReading.Readings(raw), r => r.Contains('@'));
    }

    [Theory]
    [InlineData("ゆ@scoop", "write it on the note")]
    [InlineData("ゆ@vibrato", "write it on the note")]
    [InlineData("ゆ@fall", "write it on the note")]
    [InlineData("ゆ@glissando", "write it on the note")]
    [InlineData("ゆ@breath", "write it on the note")]
    [InlineData("ゆ@breathe", "is no expression")]
    [InlineData("ゆ@breathe", "@breathy @whisper")]             // the message names the vocabulary
    [InlineData("ゆ@breathy[ゆ]", "after its [reading] and its [/phonemes/]")]
    [InlineData("漢@whisper[かん]", "after its [reading] and its [/phonemes/]")]
    [InlineData("병@crisp[/pp/]", "after its [reading] and its [/phonemes/]")]
    [InlineData("@breathy", "no syllable before")]
    [InlineData("ゆ@", "no word after")]
    [InlineData("ゆ@breathy@whisper", "both of the breath")]
    [InlineData("ゆ@dark@bright", "both of the colour")]
    [InlineData("ゆ@crisp@crisp", "twice")]
    [InlineData("ゆ@breathy(2)", "takes no amount")]
    public void AWrongExpression_IsAnError_NamingWhatIsRight(string raw, string says)
    {
        var w = LyricReading.Parse(raw);
        Assert.Null(w.ReadingProblem);
        Assert.NotNull(w.ExpressionProblem);
        Assert.Contains(says, w.ExpressionProblem);
        Assert.Empty(w.Expressions);
        Assert.DoesNotContain("@", w.Printed);     // the word still prints as its brackets say

        var tree = SyntaxTree.Parse(Book(raw + " き こ ね |"));
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(DiagnosticCodes.LyricExpression, d.Code);
        Assert.Equal(raw, tree.GetRoot().ToFullString().Substring(d.Span.Start, d.Span.Length));
    }

    [Fact]
    public void AQuotedSyllable_PrintsItsAt()
    {
        var tree = SyntaxTree.Parse(Book("\"a@b\" き こ ね |"));
        Assert.Empty(tree.Diagnostics.Where(d => d.Code == DiagnosticCodes.LyricExpression));
        var page = new MeasureCollector().Collect(tree, "melody", attachedLyricParts: new[] { "words" });
        Assert.Contains(page.Lyrics, l => l.Text == "a@b");
    }

    [Theory]
    [InlineData(new string[0], new[] { "whisper" }, "whisper")]
    [InlineData(new[] { "whisper" }, new string[0], "whisper")]
    [InlineData(new[] { "whisper" }, new[] { "breathy" }, "breathy")]                    // the same axis: the syllable wins
    [InlineData(new[] { "whisper", "dark" }, new[] { "breathy" }, "breathy dark")]       // other axes stay
    [InlineData(new[] { "whisper" }, new[] { "crisp" }, "whisper crisp")]                // different axes stack
    [InlineData(new[] { "whisper", "crisp" }, new[] { "ord" }, null)]                    // ord: none of the verse's
    [InlineData(new[] { "whisper" }, new[] { "ord", "tense" }, "tense")]
    [InlineData(new string[0], new[] { "ord" }, null)]                                   // ord is never sent
    [InlineData(new string[0], new[] { "kobushi", "bright", "breathOut", "relaxed" }, "relaxed bright breathOut kobushi")]   // the vocabulary's order
    public void Resolve_SyllableOverVerse(string[] block, string[] syllable, string? sent)
        => Assert.Equal(sent, LyricExpressions.Resolve(block, syllable));

    [Fact]
    public void TheScore_CarriesThem_OnTheSyllablesNote_NeverOnAMelismas()
    {
        var tree = SyntaxTree.Parse(Book("ゆ@whisper@breathOut ~ き こ@CRISP |"));
        Assert.Empty(tree.Diagnostics);
        var voice = Voice(tree);
        Assert.Equal(new[] { "ゆ", null, "き", "こ" }, voice.Notes.Select(n => n.Lyric));
        Assert.Equal(new[] { "whisper breathOut", null, null, "crisp" }, voice.Notes.Select(n => n.Expressions));

        using var json = JsonDocument.Parse(SungScoreJson.Write(voice, 48000));
        var notes = json.RootElement.GetProperty("notes").EnumerateArray().ToList();
        Assert.Equal(new[] { "whisper", "breathOut" }, notes[0].GetProperty("expressions").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(new[] { "crisp" }, notes[3].GetProperty("expressions").EnumerateArray().Select(e => e.GetString()));
        Assert.False(notes[1].TryGetProperty("expressions", out _));
        Assert.False(notes[2].TryGetProperty("expressions", out _));
    }

    [Fact]
    public void NothingWritten_NothingSent()
    {
        var voice = Voice(SyntaxTree.Parse(Book("ゆ き こ ね |")));
        Assert.DoesNotContain("expressions", SungScoreJson.Write(voice, 48000));
    }

    [Fact]
    public void AVerse_GivesItsWordsToEachSyllable_TheSyllableOverriding()
    {
        var tree = SyntaxTree.Parse(Book("verse 1@whisper { ゆ こ@breathy き@ord ね@crisp | }"));
        Assert.Empty(tree.Diagnostics);
        Assert.Single(tree.GetRoot().DescendantNodes().Where(n => n.Kind == SyntaxKind.LyricVerse));
        Assert.Equal(new[] { "whisper", "breathy", null, "whisper crisp" }, Sent(tree));
    }

    [Fact]
    public void AVerseIsTheBlock_NothingCarriesPastIt()
    {
        // The words after the verse — the same section sung again in a second verse — are not whispered.
        var tree = SyntaxTree.Parse(Book("verse 1@whisper { ゆ き こ ね | } verse 2 { な つ の そ | }").Replace("form { A }", "form { A A }"));
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(new[] { "whisper", "whisper", "whisper", "whisper", null, null, null, null }, Sent(tree));
    }

    [Theory]
    [InlineData("verse 1@ord", "on the verse it means nothing")]
    [InlineData("verse 1@scoop", "write it on the note")]
    [InlineData("verse 1@whisper@breathy", "both of the breath")]
    [InlineData("verse 1@whispr", "is no expression")]
    public void AWrongVerseExpression_IsAnError_AndTheVerseStands(string header, string says)
    {
        var tree = SyntaxTree.Parse(Book(header + " { ゆ き こ ね | }"));
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(DiagnosticCodes.LyricExpression, d.Code);
        Assert.Contains(says, d.Message);
        Assert.Equal(header["verse 1".Length..],tree.GetRoot().ToFullString().Substring(d.Span.Start, d.Span.Length));
        Assert.Single(tree.GetRoot().DescendantNodes().Where(n => n.Kind == SyntaxKind.LyricVerse));
        Assert.Equal(new string?[] { null, null, null, null }, Sent(tree));
    }

    [Fact]
    public void AMidWordSyllable_TakesItBeforeItsHyphen()
    {
        var tree = SyntaxTree.Parse(Book("Twin@crisp- kle twin- kle |", language: "english"));
        Assert.Empty(tree.Diagnostics);
        var page = new MeasureCollector().Collect(tree, "melody", attachedLyricParts: new[] { "words" });
        Assert.Equal(new[] { "Twin", "kle", "twin", "kle" }, page.Lyrics.OrderBy(l => l.ItemIndex).Select(l => l.Text));
        Assert.Equal(new[] { "crisp", null, null, null }, Sent(tree));

        // After the hyphen it is a syllable of its own with no word: the error says where it goes.
        var wrong = SyntaxTree.Parse(Book("Twin-@crisp kle twin- kle |", language: "english"));
        Assert.Contains("Twin@crisp- kle", Assert.Single(wrong.Diagnostics, d => d.Code == DiagnosticCodes.LyricExpression).Message);
    }

    [Fact]
    public void AnExpressionOnANote_IsAnError_SayingWriteItOnTheSyllable()
    {
        var tree = SyntaxTree.Parse(Book("ゆ き こ ね |", music: "c'4@breathy d e@breathOut f |"));
        var found = SemanticValidation.Run(tree).Where(d => d.Code == DiagnosticCodes.LyricExpression).ToList();
        Assert.Equal(2, found.Count);
        Assert.All(found, d => Assert.Contains("write it on the SYLLABLE", d.Message));
        Assert.All(found, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
    }

    [Fact]
    public void AVowelSungAgainAfterABreath_GoesOnWithTheVoice_AndTakesTheBreathOut()
    {
        // Cantoria's answer (2026-12-01): the axis words go on; crisp and kobushi stay on the first
        // note; breathOut is the END of the syllable, so it moves to the vowel sung again.
        var tree = SyntaxTree.Parse(Book("ゆ@whisper@breathOut@crisp@kobushi _ き こ |", music: "c'4@breath d e f |"));
        Assert.Empty(tree.Diagnostics);
        var notes = Voice(tree).Notes;
        Assert.Equal(new[] { "ゆ", "う", "き", "こ" }, notes.Select(n => n.Lyric));
        Assert.Equal(new[] { "whisper crisp kobushi", "whisper breathOut", null, null }, notes.Select(n => n.Expressions));
    }

    [Fact]
    public void SeveralVowelsSungAgain_OnlyTheLastTakesTheBreathOut_FromABlockToo()
    {
        var tree = SyntaxTree.Parse(Book("verse 1@breathOut { ゆ@dark _ _ こ | }", music: "c'4@breath d@breath e f |", head: "lyrics@whisper"));
        Assert.Empty(tree.Diagnostics);
        var notes = Voice(tree).Notes;
        Assert.Equal(new[] { "ゆ", "う", "う", "こ" }, notes.Select(n => n.Lyric));
        Assert.Equal(new[] { "whisper dark", "whisper dark", "whisper dark breathOut", "whisper breathOut" }, notes.Select(n => n.Expressions));
    }

    [Fact]
    public void WithNoVowelSungAgain_TheBreathOutStaysOnTheSyllablesNote()
    {
        var notes = Voice(SyntaxTree.Parse(Book("ゆ@breathOut _ き こ |"))).Notes;
        Assert.Equal(new[] { "ゆ", null, "き", "こ" }, notes.Select(n => n.Lyric));
        Assert.Equal(new[] { "breathOut", null, null, null }, notes.Select(n => n.Expressions));
    }

    [Fact]
    public void AGraceLeadingTheNote_TakesThemWithItsSyllable()
    {
        var tree = SyntaxTree.Parse(Book("ゆ こ@kobushi き ね |", music: "c'4 grace { e'16 } d4 e f |"));
        Assert.Empty(tree.Diagnostics);
        var notes = Voice(tree).Notes;
        int at = notes.ToList().FindIndex(n => n.Lyric == "こ");
        Assert.Equal("kobushi", notes[at].Expressions);
        Assert.Null(notes[at + 1].Expressions);
    }

    [Fact]
    public void ThePageAndTheFiles_AreAsIfNothingWereWritten()
    {
        string plain = Book("verse 1 { ゆ- き こ ね | }");
        string expressed = Book("verse 1@whisper { ゆ@breathy- き@crisp@breathOut こ@ord ね | }");
        var a = SyntaxTree.Parse(plain);
        var b = SyntaxTree.Parse(expressed);
        Assert.Empty(b.Diagnostics);

        var pageA = new MeasureCollector().Collect(a, "melody", attachedLyricParts: new[] { "words" });
        var pageB = new MeasureCollector().Collect(b, "melody", attachedLyricParts: new[] { "words" });
        Assert.Equal(pageA.Lyrics.Select(l => (l.Text, l.ConnectorType)), pageB.Lyrics.Select(l => (l.Text, l.ConnectorType)));

        Assert.Equal(new LilyPondExporter().Export(a), new LilyPondExporter().Export(b));
        string xml = new MusicXmlExporter().Export(b).ToXml().ToString();
        Assert.DoesNotContain("@", xml);
        Assert.DoesNotContain("breathy", xml);
        Assert.Equal(new MusicXmlExporter().Export(a).ToXml().ToString(), xml);

        var score = RenderSpecParser.FindAll(b).First();
        var midi = new MidiExporter { Form = score.Form, Score = score }.Export(b);
        Assert.All(midi.Tracks.SelectMany(t => t.Lyrics), l => Assert.DoesNotContain("@", l.Text));
        Assert.Equal(MidOf(plain), MidOf(expressed));
        Assert.Equal(new LilySharp.Core.Vocaloid.VsqxExporter().Export(a).ToString(), new LilySharp.Core.Vocaloid.VsqxExporter().Export(b).ToString());
    }

    private static byte[] MidOf(string source)
    {
        var tree = SyntaxTree.Parse(source);
        var spec = RenderSpecParser.FindFirst(tree);
        var midi = new MidiExporter { Form = spec?.Form, Score = spec }.Export(tree);
        using var bytes = new System.IO.MemoryStream();
        MidiForFile.Shape(midi, tree.GetRoot(), spec).WriteTo(bytes);
        return bytes.ToArray();
    }

    [Fact]
    public void TheSourceRoundTrips_WithTheExpressionsInPlace()
    {
        string source = Book("verse 1@whisper@dark { 漢[かん]@breathy 병[/pp.y/]@crisp- き@ord こ | }");
        Assert.Equal(source, SyntaxTree.Parse(source).GetRoot().ToFullString());
    }

    // ---- the track block: the words glued to its keyword (owner's decision 2026-12-01) ----

    private static LyricsBlockSyntax Block(SyntaxTree tree) => Assert.Single(tree.GetRoot().DescendantNodes<LyricsBlockSyntax>());

    [Fact]
    public void ATrackBlock_TakesThemOnItsKeyword_AndItsHeaderReadsAsBefore()
    {
        var tree = SyntaxTree.Parse(Book("ゆ き こ ね |", head: "lyrics@whisper@Dark"));
        Assert.Empty(tree.Diagnostics);
        var block = Block(tree);
        Assert.Equal("words", block.VoiceName);
        Assert.Equal("japanese", block.Language);
        Assert.Equal(new[] { "whisper", "dark" }, block.Expressions);
        Assert.Equal(new[] { "whisper dark", "whisper dark", "whisper dark", "whisper dark" }, Sent(tree));
    }

    [Theory]
    [InlineData("lyrics@whisper w { a b c d | }", "w", null)]
    [InlineData("lyrics@whisper w language english { a b c d | }", "w", "english")]
    public void TheHeaderReaders_DoNotMistakeTheWordsForAName(string cell, string? name, string? language)
    {
        var tree = SyntaxTree.Parse("part melody { clef treble }\nsection A {\n  melody { c'4 d e f | }\n  " + cell + "\n}\nform { A }\nscore { staff melody }\n");
        Assert.DoesNotContain(tree.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        var block = Block(tree);
        Assert.Equal(name, block.VoiceName);
        Assert.Equal(name, block.NameToken?.Text);
        Assert.Equal(language, block.Language);
        Assert.Equal(new[] { "whisper" }, block.Expressions);
        Assert.Equal("lyrics", block.LyricsKeyword.Text[..6]);
    }

    [Theory]
    [InlineData("lyrics@ord", "on the track it means nothing")]
    [InlineData("lyrics@scoop", "write it on the note")]
    [InlineData("lyrics@whisper@breathy", "both of the breath")]
    [InlineData("lyrics@whispr", "is no expression")]
    public void AWrongTrackExpression_IsAnError_AndTheTrackStands(string head, string says)
    {
        var tree = SyntaxTree.Parse(Book("ゆ き こ ね |", head: head));
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(DiagnosticCodes.LyricExpression, d.Code);
        Assert.Contains(says, d.Message);
        Assert.Equal(head["lyrics".Length..], tree.GetRoot().ToFullString().Substring(d.Span.Start, d.Span.Length));
        Assert.Equal("words", Block(tree).VoiceName);
        Assert.Empty(Block(tree).Expressions);
        Assert.Equal(new string?[] { null, null, null, null }, Sent(tree));
    }

    [Fact]
    public void ThreeLayers_TrackVerseSyllable_TheInnermostWinsOnEachAxis_OrdDropsBothBlocks()
    {
        var tree = SyntaxTree.Parse(Book("verse 1@breathy@crisp { ゆ こ@bright き@ord ね@relaxed | }", head: "lyrics@whisper@dark"));
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(new[] { "breathy dark crisp", "breathy bright crisp", null, "breathy relaxed dark crisp" }, Sent(tree));
    }

    [Theory]
    [InlineData(new[] { "whisper", "dark" }, new[] { "breathy" }, new string[0], "breathy dark")]
    [InlineData(new[] { "whisper", "kobushi" }, new[] { "crisp" }, new[] { "ord" }, null)]
    [InlineData(new[] { "whisper", "kobushi" }, new[] { "crisp" }, new[] { "ord", "tense" }, "tense")]
    [InlineData(new[] { "whisper" }, new string[0], new[] { "breathy" }, "breathy")]
    [InlineData(new[] { "breathOut" }, new[] { "breathOut" }, new string[0], "breathOut")]
    public void Resolve_ThreeLayers(string[] track, string[] verse, string[] syllable, string? sent)
        => Assert.Equal(sent, LyricExpressions.Resolve(track, verse, syllable));

    [Fact]
    public void EachBlockOfATrack_CoversItsOwnBraces_NothingCarriesOn()
    {
        var tree = SyntaxTree.Parse("""
            tempo 4 = 120
            time 4/4
            part melody { clef treble  instrument soprano }
            section A {
              melody { c'4 d e f | }
              lyrics@whisper words { ゆ き こ ね | }
            }
            section B {
              melody { g'4 f e d | }
              lyrics words { な つ の そ | }
            }
            singer sings words on melody
            form { A B }
            score { staff melody  lyrics words on melody }
            """);
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(new[] { "whisper", "whisper", "whisper", "whisper", null, null, null, null }, Sent(tree));
    }

    [Fact]
    public void ATrackBlocksWords_LeaveThePageAndTheFilesAsTheyWere()
    {
        string plain = Book("ゆ- き こ ね |");
        string expressed = Book("ゆ- き こ@ord ね |", head: "lyrics@whisper@crisp");
        var a = SyntaxTree.Parse(plain);
        var b = SyntaxTree.Parse(expressed);
        Assert.Empty(b.Diagnostics);
        var pageA = new MeasureCollector().Collect(a, "melody", attachedLyricParts: new[] { "words" });
        var pageB = new MeasureCollector().Collect(b, "melody", attachedLyricParts: new[] { "words" });
        Assert.Equal(pageA.Lyrics.Select(l => (l.Text, l.ConnectorType)), pageB.Lyrics.Select(l => (l.Text, l.ConnectorType)));
        Assert.Equal(new LilyPondExporter().Export(a), new LilyPondExporter().Export(b));
        Assert.Equal(new MusicXmlExporter().Export(a).ToXml().ToString(), new MusicXmlExporter().Export(b).ToXml().ToString());
        Assert.Equal(MidOf(plain), MidOf(expressed));
        Assert.Equal(expressed, b.GetRoot().ToFullString());

        using var json = JsonDocument.Parse(SungScoreJson.Write(Voice(b), 48000));
        var notes = json.RootElement.GetProperty("notes").EnumerateArray().ToList();
        Assert.Equal(new[] { "whisper", "crisp" }, notes[0].GetProperty("expressions").EnumerateArray().Select(e => e.GetString()));
        Assert.False(notes[2].TryGetProperty("expressions", out _));      // こ@ord, the third syllable
    }

    [Fact]
    public void TheVocabulary_IsNoAnnotationName()
    {
        foreach (var word in LyricExpressions.Vocabulary)
            Assert.DoesNotContain(AnnotationNames.All, n => string.Equals(n, word, System.StringComparison.OrdinalIgnoreCase));
    }
}
