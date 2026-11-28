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
using System.Xml.Linq;
using LilySharp.Core.MusicXml;
using LilySharp.Core.MusicXmlImport;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.MusicXml;

/// <summary>
/// A measure-repeat sign is its STAFF's: a <c>&lt;measure-style&gt;</c> with no number is every
/// staff's of the part, and every voice's of the staff. Until session 1407 the <c>%</c> of a
/// grand staff's upper hand went out unnumbered and the lower hand's not at all, and the reader
/// read no number — out and back, <c>rh { … | % | }  lh { c1 | d1 | }</c> came home with the
/// left hand's d a c — and one voice's <c>%</c> stood over what the other voices play
/// (Lab sessions/p1407/pc).
/// </summary>
[Trait("Category", "Unit")]
public class MusicXmlPercentStaffTests
{
    private static XDocument Export(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        return new MusicXmlExporter().Export(tree).ToXml();
    }

    private static string Piano(string rh, string lh)
        => "octave absolute\ntime 4/4\nkey c major\npart rh { clef treble }\npart lh { clef bass }\n"
           + "section A { rh { " + rh + " } lh { " + lh + " } }\nform { A }\nscore { grandStaff { staff rh\n staff lh } }\n";

    private static string Solo(string music)
        => "octave absolute\ntime 4/4\nkey c major\npart p { clef treble }\nsection A { p { " + music + " } }\nform { A }\nscore { staff p }\n";

    private static string Import(string xml)
    {
        var (lys, _) = new MusicXmlImporter().Import(xml);
        Assert.False(SyntaxTree.Parse(lys).HasErrors, lys);
        return lys.Replace("\r", "").Replace("@mark(\"A\")", "");
    }

    /// <summary>Each sign as "m{measure}:{type}" plus "({count})" on a start and "#{staff}" on
    /// one that names its staff, in file order.</summary>
    private static string Marks(XDocument doc)
        => string.Join(" ", doc.Descendants("measure").SelectMany(m => m.Descendants("measure-style")
            .Where(s => s.Element("measure-repeat") != null)
            .Select(s => $"m{m.Attribute("number")!.Value}:{s.Element("measure-repeat")!.Attribute("type")!.Value}"
                + (s.Element("measure-repeat")!.Value.Length > 0 ? $"({s.Element("measure-repeat")!.Value})" : "")
                + (s.Attribute("number") is { } n ? "#" + n.Value : ""))));

    private static string[] Notes(XDocument doc)
        => doc.Descendants("measure").Select(m => string.Join(" ", m.Elements("note").Select(n => n.Element("pitch") is { } p
            ? p.Element("step")!.Value + p.Element("octave")!.Value + "/" + n.Element("duration")!.Value
            : "r"))).ToArray();

    [Theory]
    // One hand's sign names its staff, and the other hand's bars are its own.
    [InlineData("c''4 d'' e'' f'' | % | g''1 |", "c1 | d1 | e1 |",
        "m2:start(1)#1 m3:stop#1", "c''4 d''4 e''4 f''4 | % | g''1", "c1 | d1 | e1")]
    [InlineData("c''1 | d''1 | e''1 |", "c4 d e f | % | g1 |",
        "m2:start(1)#2 m3:stop#2", "c''1 | d''1 | e''1", "c4 d4 e4 f4 | % | g1")]
    // Two hands starting and stopping together are one sign.
    [InlineData("c''4 d'' e'' f'' | % | g''1 |", "c4 d e f | % | g1 |",
        "m2:start(1) m3:stop", "c''4 d''4 e''4 f''4 | % | g''1", "c4 d4 e4 f4 | % | g1")]
    // …and each end that is one hand's alone names it.
    [InlineData("c''4 d'' e'' f'' | % | g''1 | a''1 |", "c4 d e f | % | % | c1 |",
        "m2:start(1) m3:stop#1 m4:stop#2", "| % | g''1 | a''1", "c4 d4 e4 f4 | % | % | c1")]
    [InlineData("c''4 d'' e'' f'' | % | % | g''1 |", "c4 d e f | g1 | % | c1 |",
        "m2:start(1)#1 m3:start(1)#2 m4:stop", "c''4 d''4 e''4 f''4 | % | % | g''1", "c4 d4 e4 f4 | g1 | % | c1")]
    // One hand stopping where the other starts: two measure-styles on the bar.
    [InlineData("c''4 d'' e'' f'' | % | g''1 | % |", "c1 | d1 | % | e1 |",
        "m2:start(1)#1 m3:stop#1 m3:start(1)#2 m4:start(1)#1 m4:stop#2", "| % | g''1 | %", "c1 | d1 | % | e1")]
    [InlineData("c''1 | d''1 | e''1 | f''1 | g''1 |", "c4 d e f | g1 | %2 | c1 |",
        "m3:start(2)#2 m5:stop#2", "c''1 | d''1 | e''1 | f''1 |", "c4 d4 e4 f4 | g1 | %2 | c1")]
    // Starting together, but not the same sign.
    [InlineData("c''1 | d''1 | %2 | e''1 |", "c1 | d1 | % | % | e1 |",
        "m3:start(2)#1 m3:start(1)#2 m5:stop", "c''1 | d''1 | %2 | e''1", "c1 | d1 | % | % |")]
    public void OnAGrandStaff_ASignIsItsHands(string rh, string lh, string marks, string upperBack, string lowerBack)
    {
        var first = Export(Piano(rh, lh));
        Assert.Equal(marks, Marks(first));
        string back = Import(first.ToString());
        Assert.Contains(upperBack, back);
        Assert.Contains(lowerBack, back);
        var again = Export(back);
        Assert.Equal(marks, Marks(again));
        Assert.Equal(Notes(first), Notes(again));
    }

    [Theory]
    // Every voice writes the sign: the staff's.
    [InlineData("voice { c''4 d'' e'' f'' | % | } { c'2 d'2 | % | } e''1 | f''1 |", "m2:start(1) m3:stop")]
    // One voice alone: none, whichever voice — and no stop is left for the bar after the span.
    [InlineData("voice { c''1 | % | } { c'2 d'2 | e'1 | } e''1 | f''1 |", "")]
    [InlineData("voice { c''1 | d''1 | } { c'2 d'2 | % | } e''1 | f''1 |", "")]
    // Sign by sign: the one both write stays, with its stop.
    [InlineData("voice { c''1 | % | d''1 | % | } { c'2 d'2 | % | e'1 | f'1 | } e''1 | f''1 |", "m2:start(1) m3:stop")]
    // …and the one only the first voice writes goes with its stop.
    [InlineData("voice { c''1 | % | d''1 | e''1 | } { c'2 d'2 | e'1 | f'1 | g'1 | } e''1 |", "")]
    // A sign before the span keeps its stop, on the span's first bar.
    [InlineData("c''1 | % | voice { d''1 | e''1 | } { c'2 d'2 | % | } f''1 |", "m2:start(1) m3:stop")]
    // The same sign of another length is another sign.
    [InlineData("voice { c''1 | % | % | } { c'2 d'2 | % | e'1 | } e''1 |", "")]
    public void InASpanOfVoices_TheSignStaysWhereEveryVoiceWritesIt(string music, string marks)
        => Assert.Equal(marks, Marks(Export(Solo(music))));

    private static string Foreign(params string[] measures)
        => "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list><part id=\"P1\">"
           + string.Concat(measures.Select((m, i) => $"<measure number=\"{i + 1}\">" + m + "</measure>"))
           + "</part></score-partwise>";

    private const string TwoStaves = "<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>"
        + "<clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>";

    private static string Style(string type, string number = "")
        => "<attributes><measure-style" + (number.Length > 0 ? $" number=\"{number}\"" : "") + $"><measure-repeat type=\"{type}\">"
           + (type == "start" ? "1" : "") + "</measure-repeat></measure-style></attributes>";

    // A whole note on each staff: the upper's in octave 5, the lower's in octave 3.
    private static string Bar(string upper, string lower)
        => $"<note><pitch><step>{upper}</step><octave>5</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type><staff>1</staff></note>"
           + "<backup><duration>4</duration></backup>"
           + $"<note><pitch><step>{lower}</step><octave>3</octave></pitch><duration>4</duration><voice>5</voice><type>whole</type><staff>2</staff></note>";

    [Fact]
    public void AnotherWritersNumberedSign_IsThatStaffsAlone()
    {
        string lys = Import(Foreign(TwoStaves + Bar("C", "C"), Style("start", "2") + Bar("D", "C"), Style("stop", "2") + Bar("E", "D")));
        Assert.Contains("c''1 | d''1 | e''1", lys);
        Assert.Contains("c1 | % | d1", lys);
    }

    /// <summary>A staff's own stop ends its sign under the part's, which runs on for the other.</summary>
    [Fact]
    public void AStaffsStop_UnderThePartsSign_LeavesTheOtherStaffRepeating()
    {
        string lys = Import(Foreign(TwoStaves + Bar("C", "C"), Style("start") + Bar("C", "C"), Style("stop", "1") + Bar("D", "C"), Style("stop") + Bar("E", "D")));
        Assert.Contains("c''1 | % | d''1 | e''1", lys);
        Assert.Contains("c1 | % | % | d1", lys);
    }

    /// <summary>An unnumbered sign is every staff's, and ends what a staff had of its own.</summary>
    [Fact]
    public void AnUnnumberedStop_EndsEveryStaffsSign()
    {
        string lys = Import(Foreign(TwoStaves + Bar("C", "C"), Style("start", "2") + Bar("D", "C"), Style("stop") + Bar("E", "D"), Bar("F", "E")));
        Assert.Contains("c''1 | d''1 | e''1 | f''1", lys);
        Assert.Contains("c1 | % | d1 | e1", lys);
    }

    /// <summary>A part of one staff may name it all the same.</summary>
    [Fact]
    public void AOneStaffPartsNumberedSign_IsRead()
    {
        const string head = "<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
        static string W(string step)
            => $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type></note>";
        Assert.Contains("c'1 | % | d'1", Import(Foreign(head + W("C"), Style("start", "1") + W("C"), Style("stop", "1") + W("D"))));
    }
}
