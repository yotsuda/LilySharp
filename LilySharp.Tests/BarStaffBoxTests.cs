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

using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Renderer;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The preview's page carries one invisible box per bar per staff (rect.bar-staff) with where
/// that bar is written (data-start): a click on the bar in the preview takes the editor there
/// (owner request 2026-10-14). The place is the bar's first note, rest or chord — not the
/// barline before it, and in a section's first bar not the section's own start.
/// </summary>
[Trait("Category", "Unit")]
public class BarStaffBoxTests
{
    private const string Book = """
        octave absolute
        time 4/4
        part rh { }
        part lh { clef bass }
        section A {
          partial 4
          rh { g''4 | c'''1 | d'''2 e''' | }
          lh { r4 | c'1 | d'1 | }
        }
        section B {
          rh { f'''1 | }
          lh {
            f2 g | }
        }
        form { A B }
        score { staff rh staff lh }
        """;

    private static readonly Regex Box = new(
        @"<rect class=""bar-staff"" data-start=""(\d+)""(?: data-span=""\d+ \d+"")?(?: data-row="""")? x=""([^""]+)"" y=""([^""]+)"" width=""([^""]+)"" height=""([^""]+)""");

    [Fact]
    public void EachBarOfEachStaff_GoesToItsFirstNote()
    {
        string preview = SvgGenerator.Generate(SyntaxTree.Parse(Book), SvgRenderOptions.Preview());
        var boxes = Box.Matches(preview).Cast<Match>().ToList();
        Assert.Equal(8, boxes.Count);   // four bars, two staves

        // The upper staff stands higher on the page (a smaller device y).
        double top = boxes.Min(b => Num(b, 3));
        string Written(Match b) => Book[int.Parse(b.Groups[1].Value)..].TrimStart().Split(' ', '\n', '\r')[0];
        Assert.Equal(new[] { "g''4", "c'''1", "d'''2", "f'''1" },
            boxes.Where(b => Num(b, 3) == top).Select(Written));
        Assert.Equal(new[] { "r4", "c'1", "d'1", "f2" },
            boxes.Where(b => Num(b, 3) != top).Select(Written));

        // A staff tall, and as wide as the bar's own box.
        Assert.All(boxes, b => Assert.Equal(4, Num(b, 5), 3));
        var bars = Regex.Matches(preview, @"<rect class=""bar-box"" data-bar=""\d+""(?: data-m=""\d+"")?(?: data-sec=""[^""]*"")? x=""([^""]+)"" y=""[^""]+"" width=""([^""]+)""");
        Assert.Equal(bars.Select(m => m.Groups[1].Value).OrderBy(x => x),
            boxes.Where(b => Num(b, 3) == top).Select(b => b.Groups[2].Value).OrderBy(x => x));
    }

    /// <summary>Each bar's written stretch (data-span, the caret in it lights the bar): from its
    /// first note to the bar line closing it — the bar's own text, never the section's start nor
    /// another part's text before a section's first bar (Measure.SourceStart has both).</summary>
    [Fact]
    public void EachBarOfEachStaff_SpansItsOwnText()
    {
        string preview = SvgGenerator.Generate(SyntaxTree.Parse(Book), SvgRenderOptions.Preview());
        var spans = Regex.Matches(preview, @"data-start=""(\d+)"" data-span=""(\d+) (\d+)""").Cast<Match>()
            .Select(m => (S: int.Parse(m.Groups[1].Value), F: int.Parse(m.Groups[2].Value), T: int.Parse(m.Groups[3].Value)))
            .ToList();
        Assert.Equal(8, spans.Count);
        Assert.All(spans, x => Assert.Equal(x.S, x.F));
        Assert.Equal(new[] { "g''4 |", "r4 |", "c'''1 |", "c'1 |", "d'''2 e''' |", "d'1 |", "f'''1 |", "f2 g |" },
            spans.Select(x => Book[x.F..(x.T + 1)]));
    }

    /// <summary>A drum chart written in phrase words (owner's report 2026-11-01: a kit of
    /// <c>drums { hats back kick } |</c> bars stayed lit in the preview whatever the caret did). The
    /// chart's hits carry the phrase bodies' positions, so each bar's stretch ran from the phrases
    /// at the top of the file down to its own bar line, and every Dr bar held the caret. A bar is
    /// written where its chart is: its stretch is the chart's text, and a click on it goes there.</summary>
    [Fact]
    public void ADrumChartOfPhrases_SpansItsChart_NotThePhraseBodies()
    {
        const string book = "time 4/4\npart kit { clef percussion }\nphrase hats { hh8 hh hh hh hh hh hh hh | }\nphrase kick { bd4 r bd r | }\n"
            + "section A {\n  kit { drums { hats kick } | drums { hats kick } | }\n}\nform { A }\nscore { staff kit }\n";
        string preview = SvgGenerator.Generate(SyntaxTree.Parse(book), SvgRenderOptions.Preview());
        var spans = Regex.Matches(preview, @"data-start=""(\d+)"" data-span=""(\d+) (\d+)""").Cast<Match>()
            .Select(m => (S: int.Parse(m.Groups[1].Value), F: int.Parse(m.Groups[2].Value), T: int.Parse(m.Groups[3].Value)))
            .ToList();
        Assert.Equal(new[] { "drums { hats kick } |", "drums { hats kick } |" }, spans.Select(x => book[x.F..(x.T + 1)]));
        Assert.All(spans, x => Assert.Equal(x.S, x.F));
        // The hits themselves still point into the phrase bodies (a click on a note goes there).
        Assert.Contains($"data-pos=\"{book.IndexOf("hh8")}\"", preview);
        // A chart written out keeps its own text too — the chart's start, not its first hit's.
        string inline = book.Replace("drums { hats kick }", "drums { { hh8 hh hh hh hh hh hh hh } { bd4 r bd r } }");
        var own = Regex.Matches(SvgGenerator.Generate(SyntaxTree.Parse(inline), SvgRenderOptions.Preview()), @"data-span=""(\d+) (\d+)""").Cast<Match>()
            .Select(m => inline[int.Parse(m.Groups[1].Value)..(int.Parse(m.Groups[2].Value) + 1)]).ToList();
        Assert.Equal(2, own.Count);
        Assert.All(own, s => Assert.Equal("drums { { hh8 hh hh hh hh hh hh hh } { bd4 r bd r } } |", s));
    }

    private static List<string> Stretches(string book) =>
        Regex.Matches(SvgGenerator.Generate(SyntaxTree.Parse(book), SvgRenderOptions.Preview()), @"data-start=""(\d+)"" data-span=""(\d+) (\d+)""").Cast<Match>()
            .Select(m => (S: int.Parse(m.Groups[1].Value), F: int.Parse(m.Groups[2].Value), T: int.Parse(m.Groups[3].Value)))
            .Select(x => { Assert.Equal(x.S, x.F); return book[x.F..(x.T + 1)]; }).ToList();

    /// <summary>A bar of a phrase called by name (owner's report 2026-11-27: a kit of
    /// <c>beatA | % | beatB |</c> bars, Orecchiante's grooves written as
    /// <c>phrase beatA { steps { … } }</c>, stayed lit in the preview whatever the caret did — the
    /// same as 2026-11-01's chart of phrase words, for a bar that is the phrase's name alone). Its
    /// stretch ran from the phrase body at the top of the file down to the bar line after the name.
    /// It is written at the name: a drum chart's or a pitched phrase's, one bar long or more.</summary>
    [Fact]
    public void ABarOfAPhraseCalledByName_SpansTheName_NotThePhraseBody()
    {
        const string kit = "time 4/4\npart kit { clef percussion }\nphrase beatA { steps { hh \"x... x... x... x...\" } }\n"
            + "phrase two { steps { bd \"x... .... .... .... | x... .... .... ....\" } }\n"
            + "section A {\n  kit { beatA | % | two | steps { sn \".... x... .... x...\" } | }\n}\nform { A }\nscore { staff kit }\n";
        // (two's first bar closes inside the body: its stretch is the name's first character)
        Assert.Equal(new[] { "beatA |", "% |", "tw", "two |", "steps { sn \".... x... .... x...\" } |" }, Stretches(kit));

        const string bass = "time 4/4\npart bass { clef bass }\nphrase riff { c4 d e f | }\nphrase two { c1 | d1 | }\n"
            + "section A {\n  bass { riff | g1 | two | }\n}\nform { A }\nscore { staff bass }\n";
        Assert.Equal(new[] { "riff |", "g1 |", "tw", "two |" }, Stretches(bass));
    }

    /// <summary>A chords row's box stands where its names are (owner's report 2026-11-16: on a
    /// chord chart the box a hover lights stood above the names, their lower half outside it —
    /// it was the row's reserved band, whose top is 2.9 above the names' baseline and which is
    /// 2.5 tall). It spans the names' ink, the raised 7 included, with a little room round it.</summary>
    [Fact]
    public void AChordRowsBox_StandsWhereItsNamesAre()
    {
        const string book = "time 4/4\nsection A {\n  chords h {\n    D | C7 | F7 | G Am |\n  }\n}\nform { ~A }\nscore { chords h }\n";
        string preview = SvgGenerator.Generate(SyntaxTree.Parse(book), SvgRenderOptions.Preview());
        double systemY = double.Parse(Regex.Match(preview, @"<g class=""system"">\s*<g transform=""translate\([^,]+,([^)]+)\)").Groups[1].Value, CultureInfo.InvariantCulture);
        int at = book.IndexOf("C7", StringComparison.Ordinal);
        var box = Box.Matches(preview).Cast<Match>().First(b => b.Groups[1].Value == at.ToString(CultureInfo.InvariantCulture));
        double top = systemY + Num(box, 3), bottom = top + Num(box, 5);
        // The name's baseline and its raised 7's (page y, down-positive).
        var texts = Regex.Matches(preview, $@"<text x=""[^""]+"" y=""([^""]+)"" font-size=""([^""]+)""[^>]*data-pos=""{at}""").Cast<Match>()
            .Select(m => (Y: double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), Size: double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))
            .ToList();
        Assert.Equal(2, texts.Count);
        double baseline = texts.Max(t => t.Y);
        var raised = texts.First(t => t.Y < baseline);
        Assert.InRange(bottom - baseline, 0.1, 0.6);                            // just under the baseline
        Assert.InRange(raised.Y - 0.7 * raised.Size - top, 0.1, 0.8);         // just over the raised 7's cap
        Assert.True(bottom - top < 4.0, $"{bottom - top}");
    }

    /// <summary>A chords row's bar spans its own text, from its first chord to the bar line closing
    /// it (owner's report 2026-11-16: a click on bar 13 of a chord chart lit bar 16). A row's bar
    /// had no stretch where it held one chord, so the caret on it was in no bar and the preview lit
    /// the next bar on the line — the one bar of two chords, whose stretch stopped at its second
    /// chord's start. The last bar, with no bar line after it, ends just past its last chord.</summary>
    [Fact]
    public void AChordRowsBars_SpanTheirOwnText()
    {
        const string book = "time 4/4\nsection A {\n  chords h {\n    D7 | C7 | A# C@todo(\"or A#?\") | F\n  }\n}\nform { ~A }\nscore { chords h }\n";
        string preview = SvgGenerator.Generate(SyntaxTree.Parse(book), SvgRenderOptions.Preview());
        var spans = Regex.Matches(preview, @"data-start=""(\d+)"" data-span=""(\d+) (\d+)"" data-row").Cast<Match>()
            .Select(m => (S: int.Parse(m.Groups[1].Value), F: int.Parse(m.Groups[2].Value), T: int.Parse(m.Groups[3].Value)))
            .ToList();
        Assert.Equal(new[] { "D7 |", "C7 |", "A# C@todo(\"or A#?\") |", "F\n" }, spans.Select(x => book[x.F..(x.T + 1)]));
        Assert.All(spans, x => Assert.Equal(x.S, x.F));
    }

    // The playing bar is tinted on the staves' boxes alone (owner's request 2026-11-16): a row's
    // box says it is a row's, as the one-line staff a rows-only score draws under it does not.
    [Fact]
    public void ARowsBox_SaysItIsARows_AStaffsDoesNot()
    {
        const string book = "time 4/4\nsection A {\n  chords h { D | C7 | }\n  lyrics w { la la | la | }\n}\nform { ~A }\nscore { chords h  lyrics w }\n";
        string preview = SvgGenerator.Generate(SyntaxTree.Parse(book), SvgRenderOptions.Preview());
        var boxes = Regex.Matches(preview, @"<rect class=""bar-staff""[^>]*>").Cast<Match>().Select(m => m.Value).ToList();
        int rows = boxes.Count(b => b.Contains("data-row=\"\"")), staves = boxes.Count - rows;
        Assert.Equal(4, rows);       // the chords row's and the lyrics row's, two bars each
        Assert.Equal(2, staves);     // the one-line staff's
        Assert.DoesNotContain("data-row", SvgGenerator.Generate(SyntaxTree.Parse(Book), SvgRenderOptions.Preview()));
    }

    // A bar that opens a labelled section says so (data-sec): the A-B repeat's "this section as
    // A-B" runs from it to the bar before the next (docs/ab-repeat-design.md §1).
    [Fact]
    public void ABarOpeningASection_NamesIt()
    {
        string preview = SvgGenerator.Generate(SyntaxTree.Parse(Book), SvgRenderOptions.Preview());
        var bars = Regex.Matches(preview, @"<rect class=""bar-box"" data-bar=""\d+"" data-m=""(\d+)""(?: data-sec=""([^""]*)"")?").Cast<Match>()
            .Select(m => (M: int.Parse(m.Groups[1].Value), Sec: m.Groups[2].Success ? m.Groups[2].Value : null)).ToList();
        Assert.Equal(new[] { 0, 1, 2, 3 }, bars.Select(b => b.M));
        Assert.Equal(new[] { "A", null, null, "B" }, bars.Select(b => b.Sec));
    }

    // Every bar says the section it is played in (data-sn), its label shown or not: the preview's
    // Join Sections finds the bar line between two sections by it (owner's decision 2026-11-30).
    // A label is not a name (data-sec is the label, on the first bar alone); one section, none.
    [Fact]
    public void EveryBar_NamesTheSectionItIsPlayedIn()
    {
        static string?[] Played(string book) => Regex.Matches(SvgGenerator.Generate(SyntaxTree.Parse(book), SvgRenderOptions.Preview()),
                @"<rect class=""bar-box""[^>]*?(?: data-sn=""([^""]*)"")? fill=""none""").Cast<Match>()
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : null).ToArray();
        Assert.Equal(new[] { "A", "A", "A", "B" }, Played(Book));
        Assert.Equal(new[] { "A", "A", "A", "B" }, Played(Book.Replace("form { A B }", "form { A \"Verse\" ~B }")));
        // (the top staff resting through B, which it does not write: the bars are still B's)
        Assert.Equal(new[] { "A", "A", "A", "B" }, Played(Book.Replace("rh { f'''1 | }", "")));
        Assert.Equal(new[] { "A", "A", "A", "A", "A", "A" }, Played(Book.Replace("form { A B }", "form { A A }")));
        Assert.Equal(new string?[] { null, null, null }, Played(Book.Replace("form { A B }", "form { A }")));
    }

    [Fact]
    public void AnExportedPage_HasNone()
        => Assert.DoesNotContain("bar-staff", SvgGenerator.Generate(SyntaxTree.Parse(Book), SvgRenderOptions.Default));

    private static double Num(Match m, int g) => double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
}
