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
using LilySharp.Core.MusicXml;
using LilySharp.Core.MusicXmlImport;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.MusicXml;

/// <summary>
/// A grace note's own marks (session 1437). The reader's grace note carried no mark at all,
/// so <c>lysc xml</c>'s own <c>grace { e''16@accent }</c> — an accent in the grace note's
/// <c>&lt;notations&gt;</c> — came back from <c>lysc import</c> bare, and so did a grace
/// note's staccato, fermata, gesture (the scoop written before a note) and ornament. Measured
/// out and back in Lab sessions/p1437/grace (g1).
/// </summary>
[Trait("Category", "Unit")]
public class MusicXmlGraceMarksImportTests
{
    private static string Book(string bars)
        => "octave absolute\ntime 4/4\npart m { clef treble }\nsection A {\n  m {\n" + bars + "\n  }\n}\nform { A }\nscore { staff m }\n";

    private static string OutAndBack(string bars)
    {
        var tree = SyntaxTree.Parse(Book(bars));
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
        string xml = new MusicXmlExporter().Export(tree).ToXml().ToString();
        return new MusicXmlImporter().Import(xml).Item1.Replace("@mark(\"A\")", "");
    }

    [Theory]
    [InlineData("c''4 grace { e''16@accent } d''4 e'' f'' |", "grace { e''16@accent } d''4")]
    [InlineData("c''4 grace { f''16 g''16@staccato } e''4 f'' g'' |", "grace { f''16 g''16@staccato } e''4")]
    [InlineData("c''4 grace { a''8@fermata } f''4 g'' a'' |", "grace { a''8@fermata } f''4")]
    // The gesture before a note is the grace note's (session 1228 writes it there).
    [InlineData("grace { d''16@scoop } e''4 f'' g'' a'' |", "grace { d''16@scoop } e''4")]
    // A grace chord's mark is the chord's, said once.
    [InlineData("c''4 grace { <d'' f''>16@accent } e''4 f'' g'' |", "grace { <d'' f''>16@accent } e''4")]
    // …and the group's slur still opens after it.
    [InlineData("c''4 grace { d''16@tenuto( } e''4) f'' g'' |", "grace { d''16@tenuto( } e''4)")]
    public void OutAndBack_AGraceNotesMarksAreItsOwn(string bars, string expected)
        => Assert.Contains(expected, OutAndBack(bars));

    private static string Foreign(string graceNotations)
        => "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
           + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>1</beats>"
           + "<beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>"
           + "<note><grace/><pitch><step>D</step><octave>5</octave></pitch><voice>1</voice><type>eighth</type>"
           + "<notations>" + graceNotations + "</notations></note>"
           + "<note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>"
           + "</measure></part></score-partwise>";

    /// <summary>Another program's grace note: its ornament, and a level on its own notations
    /// with the side said above.</summary>
    [Theory]
    [InlineData("<ornaments><mordent/></ornaments>", "grace { d''8@mordent } c''4")]
    [InlineData("<dynamics placement=\"above\"><f/></dynamics>", "grace { d''8@f.up } c''4")]
    [InlineData("<dynamics><p/></dynamics><articulations><accent/></articulations>", "grace { d''8@accent@p } c''4")]
    public void AForeignFile_AGraceNotesMarksAreRead(string notations, string expected)
        => Assert.Contains(expected, new MusicXmlImporter().Import(Foreign(notations)).Item1);

    /// <summary>A mark another program writes on a grace chord's later note is the chord's.</summary>
    [Fact]
    public void AForeignFile_AMarkOnAGraceChordsLaterNote_IsTheChords()
    {
        string xml = Foreign("").Replace("<notations></notations></note>",
            "</note><note><grace/><chord/><pitch><step>F</step><octave>5</octave></pitch><voice>1</voice><type>eighth</type>"
            + "<notations><articulations><accent/></articulations></notations></note>");
        Assert.Contains("grace { <d'' f''>8@accent } c''4", new MusicXmlImporter().Import(xml).Item1);
    }
}
