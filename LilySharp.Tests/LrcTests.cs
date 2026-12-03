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
using LilySharp.Core.Export;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The words as a timed lyrics file (owner's request 2026-12-03): a line of the file a line of the
/// lyrics block, stamped with the second it is sung, each syllable stamped too.
/// </summary>
[Trait("Category", "Unit")]
public class LrcTests
{
    private const string Birthday =
        "title \"Birthday\"\ntime 4/4\npart mel { clef treble }\n"
        + "section A {\n  mel { c'4 d' e' f' | g'2 g' | }\n  lyrics words {\n    Hap- py birth- day |\n    to you |\n  }\n}\n"
        + "form { A A }\nscore { staff mel  lyrics words }\n";

    private static System.Collections.Generic.IReadOnlyList<Lrc.Words> WordsOf(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        var spec = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), null);
        return Lrc.Of(tree, spec, spec?.Form);
    }

    [Fact]
    public void ALineOfTheBlock_IsALineOfTheFile_AsTheFormSingsIt()
    {
        var words = Assert.Single(WordsOf(Birthday));
        Assert.Equal("mel", words.Key);
        // (120 to the quarter: a bar is 2 s; the form sings A twice)
        Assert.Equal([0.0, 2.0, 4.0, 6.0], words.Lines.Select(l => l.Seconds));
        Assert.Equal(
            "[00:00.00]Happy birthday\n[00:02.00]to you\n[00:04.00]Happy birthday\n[00:06.00]to you\n",
            Lrc.Write(words, eachSyllable: false));
    }

    [Fact]
    public void WordsOnOneLineOfTheText_BreakAfterFourBars_AndBeforeASection()
    {
        // (owner's decision 2026-12-03: the frogs' song written on one line made one line of the file)
        string source = "time 4/4\npart mel { clef treble }\n"
            + "section A { mel { c'1 | d'1 | e'1 | f'1 | g'1 | a'1 | } }\nsection B { mel { b'1 | c''1 | } }\n"
            + "lyrics words { section A { か | え | る | の | う | た | } section B { が | き | } }\n"
            + "form { A B }\nscore { staff mel  lyrics words }\n";
        // (a word does not break: a hyphen holds the next bar's syllable on its line)
        Assert.Equal("[00:00.00]かえるの\n[00:08.00]うた\n[00:12.00]がき\n", Lrc.Write(WordsOf(source)[0], eachSyllable: false));
        string english = source.Replace("か | え | る | の | う | た |", "a | b | c | d- | e | f |");
        Assert.StartsWith("[00:00.00]a b c de\n[00:10.00]f\n", Lrc.Write(WordsOf(english)[0], eachSyllable: false));
    }

    [Fact]
    public void ALineBreaksAtTheBreathBeforeIt_APickupGoingWithItsPhrase()
    {
        // (owner's request 2026-12-03: `たいせつで す` before a section — `す` begins the next line,
        // stamped with its own second; the song's pickup `な` goes with the phrase it leads into)
        string source = "time 4/4\npart mel { clef treble }\n"
            + "section P { mel { r2. g'4 | } }\n"
            + "section A { mel { c'4 d' e' f' | g'2 r4 a'4 | } }\nsection B { mel { c''2 d''2 | } }\n"
            + "lyrics words { section P { な | } section A { た い せ つ | で す | } section B { ぴ い | } }\n"
            + "form { P A B }\nscore { staff mel  lyrics words }\n";
        Assert.Equal("[00:01.50]なたいせつで\n[00:05.50]すぴい\n", Lrc.Write(WordsOf(source)[0], eachSyllable: false));
    }

    [Fact]
    public void ARestOfTwoBarsOrMore_BlanksTheLyrics_UntilTheWordsComeBack()
    {
        // (owner's decision 2026-12-03: an interlude, an outro — a stamped empty line where the voice
        // stopped; a rest of a bar alone keeps the line up)
        // (a piano plays on through the outro: the music goes on after the last words)
        string source = "time 4/4\npart mel { clef treble }\npart pno { clef bass }\n"
            + "section A { mel { c'1 | R1 | d'1 | R1*2 | e'1 | R1*3 | }  pno { c1 | c | c | c | c | c | c | c | c | } }\n"
            + "lyrics words { section A { か | | き | | | く | | | | } }\n"
            + "form { A }\nscore { staff mel  lyrics words  staff pno }\n";
        // か and き stand within four bars, one line (a bar's rest between: a space, no blank); two bars
        // of rest after き blank it; after く the piano's three bars blank it too.
        Assert.Equal("[00:00.00]か き\n[00:06.00]\n[00:10.00]く\n[00:12.00]\n", Lrc.Write(WordsOf(source)[0], eachSyllable: false));
    }

    [Fact]
    public void EachSyllable_IsStampedToo_AndTheTitleIsTagged()
    {
        var words = WordsOf(Birthday)[0];
        string text = Lrc.Write(words, eachSyllable: true, title: "Birthday");
        Assert.StartsWith("[ti:Birthday]\n[00:00.00]<00:00.00>Hap<00:00.50>py <00:01.00>birth<00:01.50>day\n[00:02.00]<00:02.00>to <00:03.00>you\n", text);
    }

    [Fact]
    public void JapaneseIsWrittenWithoutSpaces_AndAReadingPrintsItsWord()
    {
        string source = "time 4/4\npart mel { clef treble }\n"
            + "section A {\n  mel { c'4 d' e' f' | }\n  lyrics words language japanese {\n    き ら 漢[かん] じ~て |\n  }\n}\n"
            + "form { A }\nscore { staff mel  lyrics words }\n";
        // (two syllables on one note, printed with a tie, side by side in the words)
        Assert.Equal("[00:00.00]きら漢じて\n", Lrc.Write(WordsOf(source)[0], eachSyllable: false));
        // (where the voice rests an eighth or more, a half-width space: a breath — owner's decision the same day)
        string rests = "time 4/4\npart mel { clef treble }\n"
            + "section A {\n  mel { c'4 d' r e' | f'4 g'8 r8 a'4 b'8 c''8 | }\n  lyrics words language japanese {\n    か え る | う た が き こ |\n  }\n}\n"
            + "form { A }\nscore { staff mel  lyrics words }\n";
        Assert.Equal("[00:00.00]かえ るうた がきこ\n", Lrc.Write(WordsOf(rests)[0], eachSyllable: false));
        string english = "time 4/4\npart mel { clef treble }\n"
            + "section A {\n  mel { c'4 d' e' f' | }\n  lyrics words {\n    I don't~you know |\n  }\n}\n"
            + "form { A }\nscore { staff mel  lyrics words }\n";
        Assert.Equal("[00:00.00]I don't you know\n", Lrc.Write(WordsOf(english)[0], eachSyllable: false));
    }

    [Fact]
    public void ATimeline_MovesTheSeconds_StraightBetweenItsPoints_AndOnPastThem()
    {
        // (a chart on its recording's bars at half speed after a 1 s lead: score 0 → 1, 2 → 5)
        var timeline = new Lrc.Timeline([(0, 1), (2, 5)]);
        Assert.Equal(1, timeline[0]);
        Assert.Equal(3, timeline[1]);
        Assert.Equal(9, timeline[4]);          // past the last point, at the last stretch's pace
        Assert.Equal(2.5, new Lrc.Timeline([(0, 0.5)])[2]);
        Assert.Equal(2, new Lrc.Timeline([])[2]);
        Assert.StartsWith("[00:01.00]Happy birthday\n[00:05.00]to you\n", Lrc.Write(WordsOf(Birthday)[0], false, timeline));
        Assert.Equal("01:02.35", Lrc.Stamp(62.345));
    }

    [Fact]
    public void TheExport_WritesTheFile_AndNamesTheWordsChosen()
    {
        var tree = SyntaxTree.Parse(Birthday);
        string path = Path.Combine(Path.GetTempPath(), $"lrc-{System.Guid.NewGuid():N}.lrc");
        try
        {
            var result = ScoreExport.Write(tree, "lrc", path, null);
            Assert.Contains("Words: mel — words", result.Notes);
            // (the lines alone unless each syllable is asked for: a lyrics card — owner's decision the same day)
            Assert.StartsWith("[ti:Birthday]\n[00:00.00]Happy birthday\n", File.ReadAllText(path));
            Assert.Equal(".lrc", ScoreExport.Extensions["lrc"]);
            Assert.Throws<System.ArgumentException>(() => ScoreExport.Write(tree, "lrc", path, null, new ExportOptions { LrcWords = "nobody" }));
            Assert.Throws<System.ArgumentException>(() => ScoreExport.Write(SyntaxTree.Parse("part p { clef treble }\nsection A { p { c'1 | } }\nform { A }\n"), "lrc", path, null));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
