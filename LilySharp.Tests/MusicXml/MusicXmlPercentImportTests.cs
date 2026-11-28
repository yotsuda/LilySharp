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
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LilySharp.Core.MusicXml;
using LilySharp.Core.MusicXmlImport;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.MusicXml;

/// <summary>
/// A measure-repeat sign reads back as the mark it was written from: <c>%</c>, or <c>%N</c>
/// over N bars. <c>lysc xml</c> writes a <c>%</c> as the sign over the bars' own notes, and
/// until session 1406 the reader took the notes alone — a <c>%</c> came back written out, with
/// the marks the page prints once on every repetition (Lab sessions/p1406/pc).
/// </summary>
[Trait("Category", "Unit")]
public class MusicXmlPercentImportTests
{
    private static XDocument Export(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        return new MusicXmlExporter().Export(tree).ToXml();
    }

    private static string Book(string music)
        => "octave absolute\ntime 4/4\nkey c major\npart p { clef treble }\nsection A { p { " + music + " } }\nform { A }\nscore { staff p }\n";

    // (Without the section's own mark, which the reader writes on the first note.)
    private static string Import(string xml)
    {
        var (lys, _) = new MusicXmlImporter().Import(xml);
        Assert.False(SyntaxTree.Parse(lys).HasErrors, lys);
        return lys.Replace("\r", "").Replace("@mark(\"A\")", "");
    }

    /// <summary>What a reader is told of each bar: its measure-repeat and its notes.</summary>
    private static string[] Bars(XDocument doc)
        => doc.Descendants("measure").Select(m =>
            (m.Descendants("measure-repeat").FirstOrDefault() is { } r ? (string?)r.Attribute("type") + r.Value + " " : "")
            + string.Join(" ", m.Elements("note").Select(n => n.Element("pitch") is { } p
                ? p.Element("step")!.Value + p.Element("octave")!.Value + "/" + n.Element("duration")!.Value
                : "r"))).ToArray();

    [Theory]
    [InlineData("c'4 d' e' f' | % | % | g'1 |", "c'4 d'4 e'4 f'4 | % | % | g'1")]
    [InlineData("c'2 d' | e' f' | %2 | %2 | g'1 |", "c'2 d'2 | e'2 f'2 | %2 | %2 |")]
    // The mark's own closing line is written as it is, and the line that closes the bars repeated.
    [InlineData("c'4 d' e' f' | % | % || g'1 |", "| % | % ||")]
    [InlineData("c'4 d' e' f' || % | g'1 |", "c'4 d'4 e'4 f'4 ||")]
    // What follows the run opens as it did.
    [InlineData("c'4 d' e' f' | % | key d major d'1 |", "| % | key d major d'1")]
    // The marks of the bars are the bars': the page prints them once, and so does the book.
    [InlineData("c'4@rit d' e'@!rit f' | % | g'1 |", "c'4@rit d'4 e'4@!rit f'4 | % | g'1")]
    [InlineData("c'4@f d'@accent e'@fermata f' | % | g'1 |", "c'4@f d'4@accent e'4@fermata f'4 | % | g'1")]
    public void OutAndBack_TheMarkIsTheBooks(string music, string expected)
    {
        var first = Export(Book(music));
        string back = Import(first.ToString());
        Assert.Contains(expected, back);
        Assert.Equal(Bars(first), Bars(Export(back)));
    }

    [Fact]
    public void AMarkUnderARepeatSign_ReadsBack()
    {
        var first = Export(Book("|: c'4 d' e' f' | % :| g'1 |"));
        string back = Import(first.ToString());
        Assert.Single(Regex.Matches(back, "c'4 d'4 e'4 f'4"));
        Assert.Contains("| %", back);
        Assert.Equal(Bars(first), Bars(Export(back)));
    }

    /// <summary>A mark is its part's, not a voice's: a part of several voices is written out.</summary>
    [Fact]
    public void InAPartOfSeveralVoices_TheBarsAreWrittenOut()
        => Assert.DoesNotContain("%", Import(Export(Book("voice { c''1 | % | } { c'2 d'2 | e'1 | }")).ToString()));

    private static string Foreign(params string[] measures)
        => "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list><part id=\"P1\">"
           + string.Concat(measures.Select((m, i) => $"<measure number=\"{i + 1}\">" + m + "</measure>"))
           + "</part></score-partwise>";

    private const string Head = "<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
    private const string Stop = "<attributes><measure-style><measure-repeat type=\"stop\"/></measure-style></attributes>";

    private static string Start(string count = "", string before = "")
        => "<attributes>" + before + "<measure-style><measure-repeat type=\"start\">" + count + "</measure-repeat></measure-style></attributes>";

    private static string W(string step)
        => $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type></note>";

    [Fact]
    public void ASignWithNoCount_IsOneBar_AndRunsToItsStop()
        => Assert.Contains("c'1 | % | % | d'1", Import(Foreign(Head + W("C"), Start() + W("C"), W("C"), Stop + W("D"))));

    [Fact]
    public void ASignWithNoStop_RunsToThePartsEnd()
        => Assert.Contains("c'1 | % | %", Import(Foreign(Head + W("C"), Start("1") + W("C"), W("C"))));

    /// <summary>The measures behind another writer's sign may hold anything — a rest, nothing:
    /// the sign is what is read.</summary>
    [Fact]
    public void TheSignIsRead_WhateverStandsBehindIt()
        => Assert.Contains("c'1 | % | d'1", Import(Foreign(Head + W("C"),
            Start("1") + "<note><rest measure=\"yes\"/><duration>4</duration><voice>1</voice></note>", Stop + W("D"))));

    [Fact]
    public void ASignOverTwoBars_IsOneMarkATwoBars()
    {
        string lys = Import(Foreign(Head + W("C"), W("D"), Start("2") + W("C"), W("D"), W("C"), W("D"), Stop + W("E")));
        Assert.Contains("c'1 | d'1 | %2 | %2 |", lys);
        Assert.Contains("e'1", lys);
    }

    /// <summary>Where a mark cannot say it, the bars are written out: nothing to repeat before
    /// it, a repetition cut short, a bar that opens with a change.</summary>
    [Theory]
    // The sign on the piece's first bar.
    [InlineData(new[] { "S1|C", "C", "X|D" }, "c'1 | % | d'1")]
    // Two bars repeated and one bar written before them.
    [InlineData(new[] { "H|C", "S2|C", "D", "X|E" }, "c'1 | c'1 | d'1 | e'1")]
    // A repetition of two with one bar left of it.
    [InlineData(new[] { "H|C", "D", "S2|C", "D", "C", "X|E" }, "c'1 | d'1 | %2 | c'1 |")]
    public void WhereAMarkCannotSayIt_TheBarsAreWrittenOut(string[] bars, string expected)
    {
        string lys = Import(Foreign(bars.Select((b, i) =>
        {
            var parts = b.Split('|');
            string head = parts.Length == 1 ? "" : parts[0] switch
            {
                "H" => Head,
                "X" => Stop,
                var s => (i == 0 ? Head : "") + Start(s[1..]),
            };
            return head + W(parts[^1]);
        }).ToArray()));
        Assert.Contains(expected, lys);
    }

    private static string Mark(string letter)
        => $"<direction placement=\"above\"><direction-type><rehearsal>{letter}</rehearsal></direction-type></direction>";

    /// <summary>(Under a score's own marks a change cuts no section: the bar is inside one.)</summary>
    [Fact]
    public void ABarThatOpensWithAChange_IsWrittenOut()
    {
        string lys = Import(Foreign(Head + Mark("A") + W("C"), Start("1", "<key><fifths>2</fifths></key>") + W("C"), Stop + W("D")));
        Assert.DoesNotContain("%", lys);
        Assert.Contains("| key d major c'1 |", lys);
    }

    /// <summary>A mark repeats bars of its own section, and stands for bars of its own section.</summary>
    [Fact]
    public void ASignAcrossASectionsEdge_IsWrittenOut()
    {
        // The sign on the first bar of the section the mark B opens.
        Assert.DoesNotContain("%", Import(Foreign(Head + Mark("A") + W("C"), Start("1") + Mark("B") + W("C"), Stop + W("D"))));
        // A sign of two whose second bar opens it.
        Assert.DoesNotContain("%", Import(Foreign(Head + Mark("A") + W("C"), W("D"), Start("2") + W("C"), Mark("B") + W("D"), Stop + W("E"))));
    }

    /// <summary>A line other than a plain one inside the two bars a sign repeats has no place in
    /// a <c>%2</c>: those bars are written out.</summary>
    [Fact]
    public void ALineInsideTheBarsOfASign_WritesThemOut()
    {
        const string doubleLine = "<barline location=\"right\"><bar-style>light-light</bar-style></barline>";
        string lys = Import(Foreign(Head + W("C"), W("D"), Start("2") + W("C") + doubleLine, W("D"), Stop + W("E")));
        Assert.DoesNotContain("%", lys);
        Assert.Contains("c'1 ||", lys);
    }

    /// <summary>The bars a mark repeats are whole bars: a pickup under a sign is written out.</summary>
    [Fact]
    public void APickupUnderASign_IsWrittenOut()
    {
        const string quarter = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>";
        string xml = Foreign(Head + quarter, Start("1") + W("D"), Stop + W("E"))
            .Replace("<measure number=\"1\">", "<measure number=\"0\" implicit=\"yes\">");
        Assert.DoesNotContain("%", Import(xml));
    }

    /// <summary>A part's sign is each of its staves'.</summary>
    [Fact]
    public void OnTwoStaves_EachStaffTakesTheSign()
    {
        const string two = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>"
            + "<clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>";
        string Bar(string a, string b)
            => W(a).Replace("</note>", "<staff>1</staff></note>") + "<backup><duration>4</duration></backup>"
               + W(b).Replace("<voice>1</voice>", "<voice>5</voice>").Replace("</note>", "<staff>2</staff></note>");
        string lys = Import(Foreign(two + Bar("C", "E"), Start("1") + Bar("C", "E"), Stop + Bar("D", "F")));
        Assert.Equal(2, Regex.Matches(lys, @"\| % \|").Count);
        string ofTwo = Import(Foreign(two + Bar("C", "E"), Bar("D", "F"), Start("2") + Bar("C", "E"), Bar("D", "F"), Stop + Bar("G", "A")));
        Assert.Equal(2, Regex.Matches(ofTwo, @"\| %2 \|").Count);
    }
}
