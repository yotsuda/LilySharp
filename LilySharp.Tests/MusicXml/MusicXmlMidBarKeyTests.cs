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
using System.Xml.Linq;
using LilySharp.Core.MusicXml;
using LilySharp.Core.MusicXmlImport;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.MusicXml;

/// <summary>
/// A key written after a bar's first notes stands where it was written in the file, as the page
/// draws it: an &lt;attributes&gt; in the note stream. Until 2026-11-28 it waited for the next
/// bar's head — a bar late, never in the last bar, never from a later voice (Lab
/// sessions/p1404/key).
/// </summary>
[Trait("Category", "Unit")]
public class MusicXmlMidBarKeyTests
{
    private static XDocument Export(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        return new MusicXmlExporter().Export(tree).ToXml();
    }

    private const string Head = "octave absolute\ntime 4/4\nkey c major\n";

    private static XDocument Music(string music, string part = "clef treble") => Export(
        Head + "part p { " + part + " }\nsection A { p { " + music + " } }\nform { A }\nscore { staff p }\n");

    private static XDocument Hands(string upper, string lower) => Export(
        Head + "part rh { clef treble }\npart lh { clef bass }\nsection A { rh { " + upper + " } lh { " + lower + " } }\n"
        + "form { A }\nscore { grandStaff { staff rh\n staff lh } }\n");

    /// <summary>Each key as "bar/moment in quarters:fifths[#staff]", read along the file as a reader does.</summary>
    private static string[] Keys(XDocument doc)
    {
        var rows = new List<string>();
        int bar = 0, divisions = 1;
        foreach (var measure in doc.Descendants("measure"))
        {
            bar++;
            int at = 0;
            foreach (var el in measure.Elements())
            {
                if (el.Name == "attributes")
                {
                    if (el.Element("divisions") is { } d)
                        divisions = int.Parse(d.Value);
                    foreach (var key in el.Elements("key"))
                        rows.Add($"{bar}/{(double)at / divisions:0.##}:{key.Element("fifths")?.Value ?? "none"}"
                            + (key.Attribute("number") is { } number ? "#" + number.Value : ""));
                }
                else if (el.Name == "backup")
                    at -= int.Parse(el.Element("duration")!.Value);
                else if (el.Name == "forward")
                    at += int.Parse(el.Element("duration")!.Value);
                else if (el.Name == "note" && el.Element("chord") == null && el.Element("grace") == null)
                    at += int.Parse(el.Element("duration")!.Value);
            }
        }
        return rows.ToArray();
    }

    [Fact]
    public void AKeyInTheBar_StandsWhereItWasWritten_InTheLastBarToo()
        => Assert.Equal(new[] { "1/0:0", "1/2:2", "3/2:-2" },
            Keys(Music("c'2 key d major fis'2 | g'1 | c'2 key bes major d'2 |")));

    [Fact]
    public void TheNextBar_DoesNotRestateIt_AndTheNextSectionGoesHome()
    {
        Assert.Equal(new[] { "1/0:0", "1/2:2" }, Keys(Music("c'2 key d major fis'2 | clef bass g1 |")));
        Assert.Equal(new[] { "1/0:0", "1/2:2", "2/0:0" }, Keys(Export(
            Head + "part p { clef treble }\nsection A { p { c'2 key d major fis'2 | } }\nsection B { p { g'1 | } }\nform { A B }\nscore { staff p }\n")));
    }

    /// <summary>After the bar's last note — a full bar, or one its bar line closes short — it is
    /// the next bar's, in that bar's own attributes.</summary>
    [Theory]
    [InlineData("c'1 key d major | d'1 |")]
    [InlineData("c'1 | key d major d'1 |")]
    [InlineData("c'4 key d major | d'1 |")]
    public void AKeyAtABarLine_StaysInTheNextBarsOwnAttributes(string music)
    {
        var doc = Music(music);
        Assert.Equal(new[] { "1/0:0", "2/0:2" }, Keys(doc));
        Assert.Equal("attributes", doc.Descendants("measure").ElementAt(1).Elements().First().Name.LocalName);
        Assert.Single(doc.Descendants("measure").First().Elements("attributes"));
    }

    /// <summary>What an instrument change writes before the bar's first note is no note: the
    /// key after it is still the bar head's (it was lost in a last bar, and a bar late elsewhere).</summary>
    [Theory]
    [InlineData("c'1 | instrument piccolo key d major d'1 |", new[] { "1/0:0", "2/0:2" })]
    [InlineData("c'1 | instrument piccolo time 3/4 key d major d'2. | d'2. |", new[] { "1/0:0", "2/0:2" })]
    public void AfterAnInstrumentChangeAtABarHead_TheKeyIsTheBarsOwn(string music, string[] keys)
    {
        var doc = Music(music, "instrument flute");
        Assert.Equal(keys, Keys(doc));
        Assert.NotNull(doc.Descendants("measure").ElementAt(1).Elements().First(e => e.Name == "attributes").Element("key"));
    }

    [Fact]
    public void ARestatedKey_WritesNothing_UnlessForced()
    {
        Assert.Equal(new[] { "1/0:0" }, Keys(Music("c'2 key c major d'2 |")));
        Assert.Equal(new[] { "1/0:0", "1/2:0" }, Keys(Music("c'2 key! c major d'2 |")));
    }

    [Fact]
    public void AKeyInATuplet_StandsAtItsMember()
    {
        var rows = Keys(Music("tuplet 3/2 { c'4 key d major fis' g' } c'2 |"));
        Assert.Equal("1/0:0", rows[0]);
        Assert.StartsWith("1/0.67:2", rows[1]);
    }

    [Fact]
    public void NoSignature_IsAnEmptyKey()
        => Assert.Equal(new[] { "1/0:0", "1/2:none", "2/2:2" }, Keys(Music("c'2 key none d'2 | c'2 key d major d'2 |")));

    /// <summary>A later voice's bars are merged behind the first voice's: its key is in the note
    /// stream at its moment, at a bar's head too.</summary>
    [Theory]
    [InlineData("voice { c''1 | c''1 | } { c'2 key d major fis'2 | g'1 | }", new[] { "1/0:0", "1/2:2" })]
    [InlineData("voice { c''1 | c''1 | } { c'1 | key d major g'1 | }", new[] { "1/0:0", "2/0:2" })]
    [InlineData("voice { c''2 key d major d''2 | c''1 | } { c'2 key d major fis'2 | g'1 | }", new[] { "1/0:0", "1/2:2" })]
    [InlineData("voice { c''1 | c''1 | } { c'1 key d major | g'1 | }", new[] { "1/0:0", "1/4:2" })]
    public void ALaterVoicesKey_StandsAtItsMoment(string music, string[] keys)
        => Assert.Equal(keys, Keys(Music(music)));

    [Fact]
    public void OnAPercussionStaff_NoKeyIsWritten()
        => Assert.Empty(Keys(Music("c'2 key d major c'2 | c'1 |", "clef percussion")));

    [Fact]
    public void ATransposedPart_WritesItsOwnKey()
        => Assert.Equal(new[] { "1/0:2", "1/2:4" }, Keys(Export(
            "octave absolute\npitch concert\ntime 4/4\nkey c major\npart p { instrument clarinet }\n"
            + "section A { p { c'2 key d major fis'2 | g'1 | } }\nform { A }\nscore pitch transposed { staff p }\n")));

    /// <summary>A key in the music is its part's alone: both hands at one moment say it once,
    /// as the part's; one hand alone names its staff.</summary>
    [Theory]
    [InlineData("c''2 key d major fis''2 |", "c2 key d major d2 |", new[] { "1/0:0", "1/2:2" })]
    [InlineData("c''2 key d major fis''2 |", "c2 d2 |", new[] { "1/0:0", "1/2:2#1" })]
    [InlineData("c''2 d''2 |", "c2 key d major d2 |", new[] { "1/0:0", "1/2:2#2" })]
    [InlineData("c''2 key d major fis''2 |", "c4 key d major d4 e2 |", new[] { "1/0:0", "1/2:2#1", "1/1:2#2" })]
    [InlineData("c''2 key d major fis''2 |", "c2 key g major d2 |", new[] { "1/0:0", "1/2:2#1", "1/2:1#2" })]
    public void OnAGrandStaff_TheKeyIsThePartsOrNamesItsStaff(string upper, string lower, string[] keys)
        => Assert.Equal(keys, Keys(Hands(upper, lower)));

    private static string Import(string xml)
    {
        var (lys, _) = new MusicXmlImporter().Import(xml);
        Assert.False(SyntaxTree.Parse(lys).HasErrors, lys);
        return lys;
    }

    private static string Book(params string[] measures)
        => "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list><part id=\"P1\">"
           + string.Concat(measures.Select((m, i) => $"<measure number=\"{i + 1}\">" + m + "</measure>"))
           + "</part></score-partwise>";

    private const string OneStaff = "<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
    private const string TwoStaves = "<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>"
        + "<clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>";

    private static string ToKey(int fifths, int staff = 0)
        => "<attributes><key" + (staff > 0 ? $" number=\"{staff}\"" : "") + $"><fifths>{fifths}</fifths></key></attributes>";

    private static string N(string step, int staff = 0, int voice = 1, int duration = 2)
        => $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>{duration}</duration><voice>{voice}</voice><type>{(duration == 4 ? "whole" : "half")}</type>"
           + (staff > 0 ? $"<staff>{staff}</staff>" : "") + "</note>";

    [Fact]
    public void ReadingBack_AKeyInTheBar_StandsBeforeTheNoteAtItsMoment()
        => Assert.Contains("c'2 key d major d'2 |", Import(Book(OneStaff + N("C") + ToKey(2) + N("D"))));

    /// <summary>The bars after it are in that key: a later bar's own statement of it is a
    /// restatement (<c>key!</c>), and a change from it is a change.</summary>
    [Fact]
    public void ReadingBack_TheNextBars_MeetTheKeyTheBarLeft()
    {
        var restated = Import(Book(OneStaff + N("C") + ToKey(2) + N("D"), N("E", duration: 4), ToKey(2) + N("F", duration: 4)));
        Assert.Contains("c'2 key d major d'2 | e'1 |", restated);
        Assert.Contains("key! d major f'1", restated);
        var changed = Import(Book(OneStaff + N("C") + ToKey(2) + N("D"), N("E", duration: 4), ToKey(1) + N("F", duration: 4)));
        Assert.Contains("key g major f'1", changed);
        Assert.DoesNotContain("key!", changed);
    }

    [Fact]
    public void ReadingBack_ARestatementInTheBar_IsForced()
        => Assert.Contains("c'2 key! c major d'2 |", Import(Book(OneStaff + N("C") + ToKey(0) + N("D"))));

    [Fact]
    public void ReadingBack_AKeyAfterTheLastNote_OpensTheNextBar()
        => Assert.Contains("| key d major e'1", Import(Book(OneStaff + N("C") + N("D") + ToKey(2), N("E", duration: 4))));

    [Fact]
    public void ReadingBack_AnUnnumberedKeyOfTwoStaves_IsEachStaffs_AndANumberedOneItsStaffs()
    {
        string bar(string key) => TwoStaves + N("C", 1, 1) + key + N("D", 1, 1) + "<backup><duration>4</duration></backup>" + N("E", 2, 5) + N("F", 2, 5);
        var both = Import(Book(bar(ToKey(2))));
        Assert.Contains("c'2 key d major d'2", both);
        Assert.Contains("e'2 key d major f'2", both);
        var upper = Import(Book(bar(ToKey(2, 1))));
        Assert.Contains("c'2 key d major d'2", upper);
        Assert.DoesNotContain("e'2 key d major f'2", upper);
        var lower = Import(Book(bar(ToKey(2, 2))));
        Assert.DoesNotContain("c'2 key d major d'2", lower);
        Assert.Contains("e'2 key d major f'2", lower);
    }

    [Fact]
    public void ReadingBack_AKeyAfterThePiecesLastNote_IsNoMark()
        => Assert.DoesNotContain("@key", Import(Book(OneStaff + N("C") + N("D") + ToKey(2))));

    /// <summary>A section cut for another reason after it opens in the key the bar left: here
    /// that key is the one a later section opens in, so it is the file's, and the opening
    /// section states its own.</summary>
    [Fact]
    public void ReadingBack_ASectionCutAfterIt_OpensInTheKeyItLeft()
    {
        const string toTwoFour = "<attributes><time><beats>2</beats><beat-type>4</beat-type></time></attributes>";
        var lys = Import(Book(OneStaff + N("C") + ToKey(2) + N("D"), N("E", duration: 4), toTwoFour + N("F")));
        Assert.Contains("\nkey d major\n", lys.ReplaceLineEndings("\n"));
        Assert.Contains("key c major c'2 key d major d'2 | e'1 |", lys);
        Assert.Contains("time 2/4 f'2 |", lys);
    }

    /// <summary>A return to the file's key after it is a change, where the piece is cut.</summary>
    [Fact]
    public void ReadingBack_AReturnToTheFilesKey_IsAChange()
    {
        var lys = Import(Book(OneStaff + N("C") + ToKey(2) + N("D"), N("E", duration: 4), ToKey(0) + N("F", duration: 4)));
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(lys, @"section \w+ \{").Count);
    }

    [Fact]
    public void ReadingBack_BarRestsDoNotFoldOverAKey()
    {
        const string rest = "<note><rest measure=\"yes\"/><duration>4</duration><voice>1</voice></note>";
        string first = OneStaff.Replace("</attributes>", "<measure-style><multiple-rest>3</multiple-rest></measure-style></attributes>") + rest;
        Assert.Contains("R*3", Import(Book(first, rest, rest)));
        var withKey = Import(Book(first + ToKey(2), rest, rest));
        Assert.DoesNotContain("R*3", withKey);
        Assert.Contains("key d major R", withKey);
    }

    [Theory]
    [InlineData("c'2 key d major fis'2 | g'1 | c'2 key bes major d'2 |")]
    [InlineData("c'2 d'2 | c'2 key! c major d'2 |")]
    [InlineData("voice { c''1 | c''1 | } { c'2 key d major fis'2 | g'1 | }")]
    [InlineData("voice { c''1 | c''1 | } { c'1 | key d major g'1 | }")]
    [InlineData("c'2 key none d'2 | c'2 key d major d'2 |")]
    public void ReadingBack_TheWholeRoundTrip_KeepsEveryKeysMoment(string music)
    {
        var doc = Music(music);
        var (lys, _) = new MusicXmlImporter().Import(doc.ToString());
        var again = new MusicXmlExporter().Export(SyntaxTree.Parse(lys)).ToXml();
        Assert.Equal(Keys(doc), Keys(again));
    }

    [Theory]
    [InlineData("c''2 key d major fis''2 | g''1 |", "c2 key d major d2 | fis1 |")]
    [InlineData("c''2 key d major fis''2 | g''1 |", "c2 d2 | fis1 |")]
    [InlineData("c''2 d''2 | g''1 |", "c2 key d major d2 | fis1 |")]
    public void ReadingBack_AGrandStaffsRoundTrip_KeepsEachHandsKey(string upper, string lower)
    {
        var doc = Hands(upper, lower);
        var (lys, _) = new MusicXmlImporter().Import(doc.ToString());
        var again = new MusicXmlExporter().Export(SyntaxTree.Parse(lys)).ToXml();
        Assert.Equal(Keys(doc), Keys(again));
    }
}
