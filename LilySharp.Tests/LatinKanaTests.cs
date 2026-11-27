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
using System.Linq;
using LilySharp.Core.Midi;
using LilySharp.Core.Music;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Words in Latin letters under a Japanese voice (Orecchiante's request 29, 2026-11-27): the
/// voice sings the ones of a small table as kana (<c>Ah</c> → あぁ, <see cref="LatinKana"/>), a
/// reading still wins, a syllable no voice that sings kana can sing is not sung — the voice rests
/// there and sings the rest — and the file says so at the syllable (LYS4087).
/// </summary>
[Trait("Category", "Unit")]
public class LatinKanaTests
{
    private static string Book(string words, string music = "c'4 d' | e' f' |", string language = "", string singer = "singer sings verse on melody") => $$"""
        tempo 4 = 120
        time 2/4
        {{language}}
        part melody { clef treble  instrument soprano }
        section A {
          melody { {{music}} }
          lyrics verse { {{words}} }
        }
        {{singer}}
        form { A }
        score { staff melody  lyrics verse on melody }
        """;

    private static SungVoice Voice(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics.Select(d => d.Message)));
        var score = RenderSpecParser.FindAll(tree).FirstOrDefault();
        var midi = new MidiExporter { Form = score?.Form, Score = score }.Export(tree);
        return Assert.Single(SungVoices.Read(midi, MidiClock.SecondsOf(midi)));
    }

    private static List<Diagnostic> Unsung(string source)
        => SemanticValidation.Run(SyntaxTree.Parse(source)).Where(d => d.Code == DiagnosticCodes.UnsungSyllable).ToList();

    [Fact]
    public void WordsInLatinLetters_AreSungAsTheirKana_AndSaidOnce()
    {
        var voice = Voice(Book("Ah~Ah Oh~yeah | baby ら |"));
        Assert.Equal(new[] { "あぁあぁ", "おぅいぇー", "べいびー", "ら" }, voice.Notes.Select(n => n.Lyric));
        Assert.Equal(SungVoices.SungAsKana + "Ah‿Ah → あぁあぁ, Oh‿yeah → おぅいぇー, baby → べいびー", Assert.Single(voice.Warnings));
        Assert.Null(voice.WarningAt);
    }

    [Fact]
    public void AWrittenReading_Wins()
    {
        var voice = Voice(Book("Ah[あー] ら | ら ら |"));
        Assert.Equal("あー", voice.Notes[0].Lyric);
        Assert.Empty(voice.Warnings);
    }

    [Fact]
    public void TheMarksAroundAWord_AreNotSung()
    {
        var voice = Voice(Book("Ah… ゆめ、 | \"yeah,\" Ｏｈ |"));
        Assert.Equal(new[] { "あぁ", "ゆめ", "いぇー", "おぅ" }, voice.Notes.Select(n => n.Lyric));
    }

    [Fact]
    public void ASyllableNoKanaVoiceCanSing_IsARest_AndTheRestIsSung()
    {
        string book = Book("ゆ Wheee | き 空 |");
        var voice = Voice(book);
        Assert.Equal(new[] { "ゆ", "き" }, voice.Notes.Select(n => n.Lyric));
        Assert.True(voice.Notes[0].Breath);     // the voice rests after ゆ
        string warning = Assert.Single(voice.Warnings);
        Assert.StartsWith("2 syllable(s) are not kana and are not sung", warning);
        Assert.EndsWith(": Wheee 空", warning);
        Assert.Equal(book.IndexOf("d' |", StringComparison.Ordinal), voice.WarningAt);
    }

    [Fact]
    public void TheNotesAnUnsungSyllableHolds_RestToo()
    {
        var voice = Voice(Book("Wheee _ | き ら |"));
        Assert.Equal(new[] { "き", "ら" }, voice.Notes.Select(n => n.Lyric));
    }

    [Fact]
    public void AnUnsungSyllable_MovesOntoTheGraceBeforeItsNote_AndIsNotSungThereEither()
    {
        var voice = Voice(Book("Wheee ら | き ら |", music: "grace { d'16 } c'4 d' | e' f' |"));
        Assert.Equal(new[] { "ら", "き", "ら" }, voice.Notes.Select(n => n.Lyric));
    }

    [Fact]
    public void TheNoticeOfTheWordsSungAsKana_HasNoPlace()
    {
        string notice = SungVoices.SungAsKana + "Ah → あぁ";
        Assert.Equal(notice, LilySharp.Core.Audio.SingerFailure.WithPlace(notice, "line 5 (section A, bar 1)"));
        Assert.EndsWith("— the first at line 5 (section A, bar 1)", LilySharp.Core.Audio.SingerFailure.WithPlace("1 syllable(s) are not kana and are not sung", "line 5 (section A, bar 1)"));
    }

    [Fact]
    public void AnotherLanguage_KeepsItsWords()
    {
        var voice = Voice(Book("Ah Wheee | la la |", language: "language english"));
        Assert.Equal(new[] { "Ah", "Wheee", "la", "la" }, voice.Notes.Select(n => n.Lyric));
        Assert.Empty(voice.Warnings);
    }

    [Fact]
    public void ASyllableNoKanaVoiceCanSing_IsAnErrorAtIt()
    {
        string book = Book("Ah Wheee | 空 空[そら] |");
        var errors = Unsung(book);
        Assert.Equal(new[] { book.IndexOf("Wheee", StringComparison.Ordinal), book.IndexOf("空 ", StringComparison.Ordinal) }, errors.Select(d => d.Span.Start));
        Assert.All(errors, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.Contains("Wheee[かな]", errors[0].Message);
    }

    [Theory]
    [InlineData("language english", "singer sings verse on melody")]     // a voice of another language reads its own letters
    [InlineData("", "")]                                                   // printed words: nobody sings them
    public void WordsNoJapaneseVoiceSings_AreNotChecked(string language, string singer)
        => Assert.Empty(Unsung(Book("Ah Wheee | 空 ら |", language: language, singer: singer)));

    [Fact]
    public void AReadingThatIsNotKana_IsLys4037sAlone()
    {
        var all = SemanticValidation.Run(SyntaxTree.Parse(Book("Wheee[wee] ら | ら ら |")));
        Assert.DoesNotContain(all, d => d.Code == DiagnosticCodes.UnsungSyllable);
        Assert.Contains(all, d => d.Code == DiagnosticCodes.LyricReadingNotKana);
    }

    [Theory]
    [InlineData("Ah", "あぁ")]
    [InlineData("OH", "おぅ")]
    [InlineData("(Ah)", "あぁ")]
    [InlineData("Ｙｅａｈ", "いぇー")]
    [InlineData("ろ‿う", "ろう")]
    [InlineData("Oh~ね", "おぅね")]
    [InlineData("…", null)]
    [InlineData("Wheee", null)]
    [InlineData("空", null)]
    public void TheTable_ReadsAWord(string sung, string? kana)
        => Assert.Equal(kana, LatinKana.Sung(sung, out _));
}
