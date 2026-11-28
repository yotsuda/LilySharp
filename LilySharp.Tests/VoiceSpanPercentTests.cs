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
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A <c>%</c> one voice of a <c>voice { } { }</c> span writes beside another voice's own music
/// is written out as notes, as one part's is on a condensed staff
/// (GrammarEvaluation3Tests.ACondensedStaff_WritesOutAPercentOnlyOnePartWrites): the sign
/// stands for its STAFF's bar, and until session 1408 the other voice's notes were left out
/// with it — <c>voice { c''1 | % | } { c'2 d'2 | e'1 | }</c> drew no e', which the sound and
/// the exports had (Lab sessions/p1408/pc).
/// </summary>
[Trait("Category", "Unit")]
public class VoiceSpanPercentTests
{
    private static string Book(string music)
        => "octave absolute\ntime 4/4\nkey c major\npart x { clef treble }\nsection A { x { " + music + " } }\nform { A }\nscore { staff x }\n";

    private static MultiStaffScore Page(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        return SvgGenerator.CollectScore(tree, RenderSpecParser.FindFirst(tree));
    }

    /// <summary>The notes of each voice of the first staff, bar by bar: "4 0 1 / 2 2 1".</summary>
    private static string Notes(MultiStaffScore score)
        => string.Join(" / ", score.EnumerateStaves().First().Staff.Voices.Select(v =>
            string.Join(" ", v.Measures.Select(m => m.Items.Count(i => i is NoteItem)))));

    [Theory]
    // One voice's mark beside the other's music: the bar again, as notes, and no sign.
    [InlineData("voice { c''1 | % | } { c'2 d'2 | e'1 | } e''1 |", 0, "1 1 1 / 2 1 0")]
    [InlineData("voice { c''1 | d''1 | } { c'2 d'2 | % | } e''1 |", 0, "1 1 1 / 2 2 0")]
    // Every voice marks the bar: the sign, and nothing under it.
    [InlineData("voice { c''4 d'' e'' f'' | % | } { c'2 d'2 | % | } e''1 |", 2, "4 0 1 / 2 0 0")]
    // Mark by mark: the bar both mark keeps its sign.
    [InlineData("voice { c''1 | % | d''1 | % | } { c'2 d'2 | % | e'1 | f'1 | } e''1 |", 2, "1 0 1 1 1 / 2 0 1 1 0")]
    // A mark written out is music of its own to the other voice: its `%` goes too.
    [InlineData("voice { c''4 d'' e'' f'' | g''1 | %2 | } { c'2 d'2 | e'1 | f'1 | % | } e''1 |", 0, "4 1 4 1 1 / 2 1 1 1 0")]
    // Music beside the LAST bar a mark covers writes it out too.
    [InlineData("voice { c''1 | d''1 | %2 | } { c'2 d'2 | e'1 | % | g'1 | } e''1 |", 0, "1 1 1 1 1 / 2 1 1 1 0")]
    public void AMarkBesideAnotherVoicesMusic_IsWrittenOut(string music, int signs, string notes)
    {
        var page = Page(Book(music));
        Assert.Equal(signs, page.PercentRepeats.Length);
        Assert.Equal(notes, Notes(page));
    }

    /// <summary>The written-out bar is the bar it repeats, from the frame that bar opened in.</summary>
    [Fact]
    public void TheBarWrittenOut_IsTheBarItRepeats()
    {
        static int[] Positions(MultiStaffScore score, int voice, int bar)
            => [.. score.EnumerateStaves().First().Staff.Voices[voice].Measures[bar].Items.OfType<NoteItem>().Select(n => n.StaffPosition)];
        string relative = Book("voice { e'4 g' e'' g'' | % | } { c'1 | d'1 | }").Replace("octave absolute", "octave relative");
        var page = Page(relative);
        Assert.Equal(Positions(page, 0, 0), Positions(page, 0, 1));
        Assert.Equal(4, Positions(page, 0, 1).Length);
    }

    /// <summary>On a score of several staves too: the hand with the span writes its mark out, and
    /// the other hand's sign is its own staff's.</summary>
    [Fact]
    public void OnAGrandStaff_TheSpansMarkIsWrittenOut_AndTheOtherHandsSignStands()
    {
        var page = Page("octave absolute\ntime 4/4\nkey c major\npart rh { clef treble }\npart lh { clef bass }\n"
            + "section A { rh { voice { c''1 | % | } { c'2 d'2 | e'1 | } } lh { c1 | % | } }\nform { A }\nscore { grandStaff { staff rh\n staff lh } }\n");
        Assert.Equal("1 1 / 2 1", Notes(page));
        Assert.Equal(1, Assert.Single(page.PercentRepeats).StaffIndex);
    }

    /// <summary>The collector's one-staff walk reads the same rule.</summary>
    [Fact]
    public void TheOneStaffWalk_WritesTheMarkOutToo()
    {
        var score = new MeasureCollector().Collect(TestPaper.ParseAtIndentZero("voice { c''1 | % | } { c'2 d'2 | e'1 | }"));
        Assert.Empty(score.PercentRepeats);
        var both = new MeasureCollector().Collect(TestPaper.ParseAtIndentZero("voice { c''1 | % | } { c'2 d'2 | % | }"));
        Assert.Equal(2, both.PercentRepeats.Length);
    }

    private static readonly LilySharp.Core.Svg.Renderer.SvgRenderOptions Opt = new() { EmbedFont = false };

    private static string Full(string src) => SvgGenerator.Generate(SyntaxTree.Parse(src), Opt).Replace("\r\n", "\n");

    /// <summary>Whether a mark is written out hangs on what ANOTHER voice writes — text that
    /// stands after it: typed there, the preview (which keeps what an edit did not touch) draws
    /// what the full render draws, and again when it is typed back.</summary>
    [Theory]
    // The other voice's mark becomes music: the first voice's sign becomes notes.
    [InlineData("{ c'2 d'2 | % | e'1 | f'1 | }", "{ c'2 d'2 | g'1 | e'1 | f'1 | }")]
    // …and its music a mark: the first voice's notes become the sign.
    [InlineData("e'1 | f'1 | }", "e'1 | % | }")]
    // In the first voice: the second's sign follows.
    [InlineData("voice { c''1 | % |", "voice { c''1 | b'1 |")]
    public void TypedInOneVoice_ThePreviewDrawsWhatTheFullRenderDraws(string plain, string typed)
    {
        string book = "octave absolute\ntime 4/4\npart m { clef treble }\n"
            + "section A { m { c'4 d' e' f' | g' a' b' c'' | voice { c''1 | % | d''1 | % | } { c'2 d'2 | % | e'1 | f'1 | } c'4 d' e' f' | g'1 | } }\n"
            + "section B { m { e'4 f' g' a' | b'1 | c''4 b' a' g' | f'1 | } }\nform { A B }\nscore { staff m }\n";
        Assert.Contains(plain, book);
        string with = book.Replace(plain, typed);
        Assert.NotEqual(Full(book), Full(with));

        var typing = new IncrementalCompiler(SyntaxTree.Parse(book), Opt);
        typing.Render();
        Assert.Equal(Full(with), typing.RenderIncremental(SyntaxTree.Parse(with)).Replace("\r\n", "\n"));
        Assert.Equal(Full(book), typing.RenderIncremental(SyntaxTree.Parse(book)).Replace("\r\n", "\n"));
    }

    /// <summary>A mark in the body of a phrase a voice plays is that voice's mark, at the bars
    /// the phrase lands in: until session 1409 it was not looked at, and
    /// <c>voice { riff } { c'2 d'2 | e'1 | }</c> drew no e' (Lab sessions/p1409/ph).</summary>
    [Theory]
    // The phrase's mark beside the other voice's music: notes, and no sign.
    [InlineData("phrase riff { c''1 | % | }", "voice { riff } { c'2 d'2 | e'1 | } e''1 |", 0, "1 1 1 / 2 1 0")]
    // …in the second voice, and after a bar of the voice's own.
    [InlineData("phrase riff { c''1 | % | }", "voice { c''1 | d''1 | } { riff } e''1 |", 0, "1 1 1 / 1 1 0")]
    [InlineData("phrase riff { c''1 | % | }", "voice { g''1 | riff } { c'2 d'2 | e'1 | f'1 | } e''1 |", 0, "1 1 1 1 / 2 1 1 0")]
    // Both voices' phrases mark the bar: the sign stands.
    [InlineData("phrase riff { c''1 | % | }\nphrase low { c'2 d'2 | % | }", "voice { riff } { low } e''1 |", 2, "1 0 1 / 2 0 0")]
    // The same phrase at two references: written out beside music, a sign beside a mark.
    [InlineData("phrase riff { c''1 | % | }", "voice { riff riff } { c'2 d'2 | e'1 | f'1 | % | } e''1 |", 2, "1 1 1 0 1 / 2 1 1 0 0")]
    // …and a sign where it is played alone.
    [InlineData("phrase riff { c''1 | % | }", "voice { riff } { c'2 d'2 | e'1 | } riff", 1, "1 1 1 0 / 2 1 0 0")]
    // The span itself in a phrase body: the reference is found from the span's voice inward.
    [InlineData("phrase riff { c''1 | % | }\nphrase both { voice { riff } { c'2 d'2 | e'1 | } }", "both e''1 |", 0, "1 1 1 / 2 1 0")]
    // A phrase playing the phrase.
    [InlineData("phrase riff { c''1 | % | }\nphrase outer { riff }", "voice { outer } { c'2 d'2 | e'1 | } e''1 |", 0, "1 1 1 / 2 1 0")]
    // A phrase's mark written out is music of its own to the other voice: its `%` goes too.
    [InlineData("phrase riff { c''4 d'' e'' f'' | g''1 | %2 | }", "voice { riff } { c'2 d'2 | e'1 | f'1 | % | } e''1 |", 0, "4 1 4 1 1 / 2 1 1 1 0")]
    public void APhrasesMarkBesideAnotherVoicesMusic_IsWrittenOut(string phrases, string music, int signs, string notes)
    {
        var page = Page(Book(music).Replace("part x", phrases + "\npart x"));
        Assert.Equal(signs, page.PercentRepeats.Length);
        Assert.Equal(notes, Notes(page));
    }

    /// <summary>On a condensed staff the same: the mark of a phrase one part plays is written
    /// out beside the other part's notes (it stood as a sign over them until session 1409, Lab
    /// sessions/p1409/ph c1), and stands as a sign where the other part marks the bar too.</summary>
    [Theory]
    [InlineData("riff", "c'2 d'2 | e'1 |", 0, "1 1 / 2 1")]
    [InlineData("c'2 d'2 | e'1 |", "riff", 0, "2 1 / 1 1")]
    [InlineData("riff", "c'2 d'2 | % |", 2, "1 0 / 2 0")]
    [InlineData("riff", "low", 2, "1 0 / 2 0")]
    // The same phrase at two references: written out beside notes, a sign beside a mark.
    [InlineData("riff riff", "c'2 d'2 | e'1 | f'1 | % |", 2, "1 1 1 0 / 2 1 1 0")]
    // A mark written out is music of its own to the other part: its `%` goes too (until
    // session 1410 it stood, over the g'' of the second bar written out — Lab sessions/p1410/px k1).
    [InlineData("c''4 d'' e'' f'' | g''1 | %2 |", "c'2 d'2 | e'1 | f'1 | % |", 0, "4 1 4 1 / 2 1 1 1")]
    [InlineData("c'2 d'2 | e'1 | f'1 | % |", "c''4 d'' e'' f'' | g''1 | %2 |", 0, "2 1 1 1 / 4 1 4 1")]
    // …and the bar both mark, after one written out, keeps its sign.
    [InlineData("c''1 | % | % |", "c'2 d'2 | e'1 | % |", 2, "1 1 0 / 2 1 0")]
    // …and with a span's mark written out elsewhere in the book.
    [InlineData("riff", "c'2 d'2 | e'1 |", 0, "1 1 / 2 1", "voice { g'1 | % | } { e'1 | f'1 | }")]
    public void OnACondensedStaff_APhrasesMarkBesideTheOtherPartsNotes_IsWrittenOut(string a, string b, int signs, string notes,
        string third = "")
    {
        var page = Page("octave absolute\ntime 4/4\nphrase riff { c''1 | % | }\nphrase low { c'2 d'2 | % | }\n"
            + "part a { clef treble }\npart b { clef treble }\npart m { clef treble }\n"
            + "section A { a { " + a + " } b { " + b + " }" + (third.Length > 0 ? " m { " + third + " }" : "") + " }\n"
            + "form { A }\nscore { condensedStaff { a b }" + (third.Length > 0 ? "\n staff m" : "") + " }\n");
        Assert.Equal(signs, page.PercentRepeats.Length);
        Assert.Equal(notes, Notes(page));
    }

    /// <summary>A <c>combinedStaff</c> reads the same rule (Lab sessions/p1411/cs m-books): a
    /// phrase's mark, and the mark beside one written out.</summary>
    [Theory]
    [InlineData("riff", "c'2 d'2 | e'1 |", 2)]
    [InlineData("c''4 d'' e'' f'' | g''1 | %2 |", "c'2 d'2 | e'1 | f'1 | % |", 4)]
    public void OnACombinedStaff_TheMarksAreWrittenOutTheSameWay(string a, string b, int bars)
    {
        var page = Page("octave absolute\ntime 4/4\nphrase riff { c''1 | % | }\n"
            + "part a { clef treble }\npart b { clef treble }\nsection A { a { " + a + " } b { " + b + " } }\n"
            + "form { A }\nscore { combinedStaff { a b } }\n");
        Assert.Empty(page.PercentRepeats);
        // (The two parts in one rhythm are drawn as chords of one voice: every bar holds music.)
        var voices = page.EnumerateStaves().First().Staff.Voices;
        Assert.Equal(bars, voices.Max(v => v.Measures.Length));
        for (int bar = 0; bar < bars; bar++)
            Assert.Contains(voices, v => bar < v.Measures.Length && v.Measures[bar].Items.Any(i => i is NoteItem or ChordItem));
    }

    /// <summary>The one-staff walk and the preview read a phrase's mark the same way: typed in
    /// the other voice, or in the phrase, the preview draws what the full render draws.</summary>
    [Theory]
    [InlineData("{ c'2 d'2 | e'1 | }", "{ c'2 d'2 | % | }")]
    [InlineData("phrase riff { c''1 | % | }", "phrase riff { c''1 | b'1 | }")]
    public void TypedBesideAPhrasesMark_ThePreviewDrawsWhatTheFullRenderDraws(string plain, string typed)
    {
        string book = "octave absolute\ntime 4/4\nphrase riff { c''1 | % | }\npart m { clef treble }\n"
            + "section A { m { c'4 d' e' f' | g' a' b' c'' | voice { riff } { c'2 d'2 | e'1 | } c'4 d' e' f' | g'1 | } }\n"
            + "section B { m { e'4 f' g' a' | b'1 | c''4 b' a' g' | f'1 | } }\nform { A B }\nscore { staff m }\n";
        Assert.Contains(plain, book);
        string with = book.Replace(plain, typed);
        Assert.NotEqual(Full(book), Full(with));

        var typing = new IncrementalCompiler(SyntaxTree.Parse(book), Opt);
        typing.Render();
        Assert.Equal(Full(with), typing.RenderIncremental(SyntaxTree.Parse(with)).Replace("\r\n", "\n"));
        Assert.Equal(Full(book), typing.RenderIncremental(SyntaxTree.Parse(book)).Replace("\r\n", "\n"));

        var one = new MeasureCollector().Collect(SyntaxTree.Parse(book));
        Assert.Empty(one.PercentRepeats);
        Assert.Equal(2, new MeasureCollector().Collect(SyntaxTree.Parse(book.Replace("e'1 | }", "% | }"))).PercentRepeats.Length);
    }

    /// <summary>A voice's bar the other does not reach, and a drum chart's lines, keep the sign.</summary>
    [Fact]
    public void WhereNoOtherVoiceWritesMusic_TheSignStands()
        => Assert.Single(Page(Book("voice { c''1 | % | } { c'2 d'2 | } e''1 |")).PercentRepeats);
}
