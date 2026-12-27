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
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Layout;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.MusicXml;

/// <summary>
/// The side a dynamic or a hairpin stands on (session 1260), in three places that had three
/// readings. The page read the two voices of a staff as ONE stream, so a lower voice's
/// <c>@p</c> rode up onto the upper voice's <c>@f.up</c> and a lower voice's <c>.down</c> broke
/// the upper voice's line; <c>lysc xml</c> read them in the order it writes the voices, another
/// answer again; and <c>lysc import</c> read no <c>placement</c> at all, so <c>@f.up</c> came
/// back as <c>@f</c>. Now a line is its voice's in all three, and the reader writes the side
/// wherever the placement is not what the mark would get unsaid.
/// MEASURED (LilyPond 2.26.0, Lab sessions/p1260/side/ly/s4.png): one line a Voice — the upper
/// voice's f and hairpin above, the lower voice's p and mf below.
/// </summary>
[Trait("Category", "Unit")]
public class DynamicSideRoundTripTests
{
    private static string Book(string bars, bool lyrics = false)
        => "octave absolute\ntime 4/4\npart m { clef treble }\nsection A {\n  m {\n" + bars + "\n  }\n"
           + (lyrics ? "  lyrics words { la la la la | la | }\n" : "")
           + "}\nform { A }\n" + (lyrics ? "score {\n  staff m\n  lyrics words\n}\n" : "score { staff m }\n");

    private const string TwoVoices =
        "voice { e''4@f.up f'' g'' a'' } { b'4@p c'' d'' e'' } | voice { e''2@cresc.up g''@ff } { b'2@pp.down c''@mf } |";

    private static XDocument Document(string src)
    {
        var tree = SyntaxTree.Parse(src);
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
        return XDocument.Parse(new MusicXmlExporter().Export(tree).ToXml().ToString());
    }

    /// <summary>Every level and opening wedge of the document with the side its direction
    /// stands on, in document order: <c>f:above</c>, <c>crescendo:below</c>.</summary>
    private static List<string> Sides(XDocument doc)
        => doc.Descendants("direction")
            .Select(d => (Side: (string?)d.Attribute("placement"),
                Name: d.Descendants("dynamics").FirstOrDefault()?.Elements().First().Name.LocalName
                    ?? d.Descendants("wedge").Select(w => (string?)w.Attribute("type")).FirstOrDefault(t => t != "stop")))
            .Where(d => d.Name != null)
            .Select(d => d.Name + ":" + d.Side)
            .ToList();

    // (Without the section's own mark, which the reader writes on the first note.)
    private static string Import(XDocument doc)
        => new MusicXmlImporter().Import(doc.ToString()).Item1.Replace("\r", "").Replace("@mark(\"A\")", "");

    /// <summary>The page: each voice's marks ride that voice's line.</summary>
    [Fact]
    public void OnThePage_AVoicesSideSaysNothingOfTheOtherVoicesMarks()
    {
        var tree = SyntaxTree.Parse(Book(TwoVoices));
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
        var layout = new LayoutEngine().Layout(SvgGenerator.CollectScore(tree, RenderSpecParser.FindFirst(tree)));
        bool Above(string text) => layout.DynamicLayouts.Single(d => d.Text == text).IsAbove;
        Assert.True(Above("f"));
        Assert.False(Above("p"));     // beside the upper voice's @f.up: it used to ride up onto it
        Assert.True(Assert.Single(layout.HairpinLayouts).IsAbove);
        Assert.True(Above("ff"));     // the upper voice's line: the lower voice's .down used to break it
        Assert.False(Above("pp"));
        Assert.False(Above("mf"));
    }

    /// <summary>The upper voice's hairpin still runs where the lower voice's first mark stands,
    /// at the same moment: the lower voice starts a line of its own.</summary>
    [Fact]
    public void OnThePage_ALaterVoiceStartsALineOfItsOwn()
    {
        var tree = SyntaxTree.Parse(Book("voice { e''1@cresc.up } { b'1@p } |"));
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
        var layout = new LayoutEngine().Layout(SvgGenerator.CollectScore(tree, RenderSpecParser.FindFirst(tree)));
        Assert.True(Assert.Single(layout.HairpinLayouts).IsAbove);
        Assert.False(Assert.Single(layout.DynamicLayouts).IsAbove);
    }

    /// <summary>The document says the page's sides.</summary>
    [Fact]
    public void TheDocument_PlacesEachVoicesMarksOnItsOwnLine()
        => Assert.Equal(
            ["f:above", "p:below", "crescendo:above", "ff:above", "pp:below", "mf:below"],
            Sides(Document(Book(TwoVoices))));

    /// <summary>Out and back, a written side is still written, and one the line gives is not.</summary>
    [Theory]
    // Each moment a line of its own.
    [InlineData("b'4@f.up c''@p e''@mf.up f''@f | c''1 |", "b'4@f.up c''4@p e''4@mf.up f''4@f")]
    // The level that ends a hairpin follows the line its start's level wrote.
    [InlineData("c''4@f.up@decresc d'' e'' g''@p | c''1 |", "c''4@f.up@decresc d''4 e''4 g''4@p")]
    // A level that breaks off the hairpin's line says so.
    [InlineData("c''4@p@cresc.up d'' e''@f.down f'' | c''1@mf |", "c''4@p@cresc.up d''4 e''4@f.down f''4 | c''1@mf")]
    // The level that ends the hairpin ends the line: the next level is the staff's again.
    [InlineData("c''4@cresc.up d''@f e''@p f'' | c''1 |", "c''4@cresc.up d''4@f e''4@p f''4")]
    // Two voices, each its own line.
    [InlineData(TwoVoices, "e''2@cresc.up g''2@ff")]
    [InlineData(TwoVoices, "b'2@pp c''2@mf")]
    public void OutAndBack_TheSidesAreTheBooks(string bars, string expected)
    {
        var first = Document(Book(bars));
        string back = Import(first);
        Assert.Contains(expected, back);
        Assert.Equal(Sides(first), Sides(Document(back)));
    }

    /// <summary>A later voice's line runs on from one <c>voice { } { }</c> to the next while its
    /// hairpin does: the level that ends it there follows the side its start wrote.</summary>
    [Fact]
    public void ALaterVoicesLine_RunsOnIntoTheNextVoiceBlock()
    {
        var first = Document(Book("voice { e''1@mp } { b'2@cresc.up c''2 } | voice { e''1@mf } { b'1@f } |"));
        Assert.Equal(["mp:below", "crescendo:above", "mf:below", "f:above"], Sides(first));
        string back = Import(first);
        Assert.Contains("b'2@cresc.up c''2 | b'1@f", back);
        Assert.Equal(Sides(first), Sides(Document(back)));
    }

    private static string Sections(string form, string parts, params string[] sections)
        => "octave absolute\ntime 4/4\n" + string.Concat(parts.Split(' ').Select(p => "part " + p + " { clef treble }\n"))
           + string.Concat(sections.Select((s, i) => "section " + (char)('A' + i) + " { " + s + " }\n"))
           + "form { " + form + " }\nscore { " + string.Join("\n ", parts.Split(' ').Select(p => "staff " + p)) + " }\n";

    /// <summary>A line runs on through a section's edge while its hairpin does, as the page's
    /// does: the next section's level that ends it stands on the side its start wrote. Until
    /// session 1405 the document forgot the line at every section and said <c>below</c> under
    /// a page that draws the level above (Lab sessions/p1405/cut s4 t2 t4 t5 t6) — and the book
    /// read back said <c>@f.down</c>.</summary>
    [Theory]
    [InlineData("A B", "m", new[] { "m { c'2 d'2@cresc.up | }", "m { d'1 | f'1@f | }" },
        new[] { "crescendo:above", "f:above" })]
    // Each part its own line, written a section at a time, turn by turn.
    [InlineData("A B", "m n", new[] { "m { c'2 d'2@cresc.up | } n { c'2 d'2@cresc | }", "m { d'1 | f'1@f | } n { d'1 | f'1@f | }" },
        new[] { "crescendo:above", "f:above", "crescendo:below", "f:below" })]
    // A later voice's line too.
    [InlineData("A B", "m", new[] { "m { voice { c''1 | } { c'2 d'2@cresc.up | } }", "m { voice { c''1@mf | } { d'1@f | } }" },
        new[] { "crescendo:above", "mf:below", "f:above" })]
    // …and it is that part's: the next part's later voice starts its own.
    [InlineData("A", "m n", new[] { "m { voice { c''1 | } { c'2 d'2@cresc.up | } } n { voice { c''1 | } { c'1@f | } }" },
        new[] { "crescendo:above", "f:below" })]
    // A level alone ends its line with its moment: nothing runs on.
    [InlineData("A B", "m", new[] { "m { c'2@p.up d'2 | }", "m { d'1@f | }" },
        new[] { "p:above", "f:below" })]
    // Played again, the same again.
    [InlineData("A B A B", "m", new[] { "m { c'2@p d'2@cresc.up | }", "m { d'1@f | f'1@decresc | }" },
        new[] { "p:below", "crescendo:above", "f:above", "diminuendo:below", "p:below", "crescendo:above", "f:above", "diminuendo:below" })]
    public void ALine_RunsOnThroughASectionsEdge(string form, string parts, string[] sections, string[] sides)
    {
        string book = Sections(form, parts, sections);
        var first = Document(book);
        Assert.Equal(sides, Sides(first));
        // The page's own sides, level by level (its hairpins follow the same lines).
        var tree = SyntaxTree.Parse(book);
        var layout = new LayoutEngine().Layout(SvgGenerator.CollectScore(tree, RenderSpecParser.FindFirst(tree)));
        var levels = sides.Where(s => !s.Contains("endo")).Select(s => s.Split(':')).ToList();
        foreach (var name in levels.Select(l => l[0]).Distinct())
            Assert.Equal(
                levels.Where(l => l[0] == name).Select(l => l[1] == "above").OrderBy(a => a),
                layout.DynamicLayouts.Where(d => d.Text == name).Select(d => d.IsAbove).OrderBy(a => a));
        string back = Import(first);
        Assert.DoesNotContain(".down", back);
        Assert.Equal(sides, Sides(Document(back)));
    }

    /// <summary>Over lyrics the staff's own side is above: there <c>.down</c> is what is said.</summary>
    [Fact]
    public void OverLyrics_TheSideSaidIsBelow()
    {
        var first = Document(Book("c''4@f d''@p.down e''@decresc f'' | g''1@pp |", lyrics: true));
        Assert.Equal(["f:above", "p:below", "diminuendo:above", "pp:above"], Sides(first));
        string back = Import(first);
        Assert.Contains("c''4@f d''4@p.down e''4@decresc f''4 | g''1@pp", back);
        Assert.Equal(Sides(first), Sides(Document(back)));
    }

    private static string Foreign(string directions)
        => "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
           + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats>"
           + "<beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>" + directions
           + string.Concat(new[] { "C", "D", "E", "F" }.Select(s =>
               $"<note><pitch><step>{s}</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>"))
           + "</measure></part></score-partwise>";

    private static string Level(string name, string? placement, int offset = 0)
        => "<direction" + (placement != null ? $" placement=\"{placement}\"" : "") + $"><direction-type><dynamics><{name}/></dynamics>"
           + "</direction-type>" + (offset > 0 ? $"<offset>{offset}</offset>" : "") + "</direction>";

    /// <summary>Another program's file: a placement above is said, one below is the staff's
    /// own, and a direction with no placement says nothing.</summary>
    [Fact]
    public void AForeignFile_SaysOnlyTheSideThatIsNotTheStaffsOwn()
    {
        string lys = new MusicXmlImporter().Import(Foreign(
            Level("f", "above") + Level("p", "below", 1) + Level("mf", null, 2))).Item1;
        Assert.Contains("c'4@f.up d'4@p e'4@mf f'4", lys);
    }

    private static string LevelPlacedItself(string name, string? own, string? direction, int offset = 0)
        => "<direction" + (direction != null ? $" placement=\"{direction}\"" : "") + "><direction-type><dynamics"
           + (own != null ? $" placement=\"{own}\"" : "") + $"><{name}/></dynamics></direction-type>"
           + (offset > 0 ? $"<offset>{offset}</offset>" : "") + "</direction>";

    /// <summary>The side said on the <c>&lt;dynamics&gt;</c> element itself is read, and it
    /// says more than its direction does (session 1437: until then only the direction's was
    /// read, so these came back as the staff's own side).</summary>
    [Fact]
    public void AForeignFile_TheSideOnTheDynamicsItself_IsRead()
    {
        string lys = new MusicXmlImporter().Import(Foreign(
            LevelPlacedItself("f", "above", null) + LevelPlacedItself("p", "above", "below", 1)
            + LevelPlacedItself("mf", "below", "above", 2) + LevelPlacedItself("ff", null, "above", 3))).Item1;
        Assert.Contains("c'4@f.up d'4@p.up e'4@mf f'4@ff.up", lys);
    }

    /// <summary>A level written on a note's own <c>&lt;notations&gt;</c> (MusicXML's other
    /// place for one) marks that note, with the side it says (session 1437: these were dropped
    /// whole, with no word).</summary>
    [Fact]
    public void AForeignFile_ALevelOnTheNotesOwnNotations_MarksThatNote()
    {
        static string Note(string step, string notations)
            => $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>"
               + (notations.Length > 0 ? "<notations>" + notations + "</notations>" : "") + "</note>";
        string xml = "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats>"
            + "<beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>"
            + Note("C", "<dynamics><p/></dynamics>") + Note("D", "")
            + Note("E", "<dynamics placement=\"above\"><sfz/></dynamics>") + Note("F", "<dynamics placement=\"below\"><f/></dynamics>")
            + "</measure></part></score-partwise>";
        string lys = new MusicXmlImporter().Import(xml).Item1;
        Assert.Contains("c'4@p d'4 e'4@sfz.up f'4@f", lys);
    }

    /// <summary>A level on a grace note's own <c>&lt;notations&gt;</c> is a moment of the line
    /// as a main note's level is (the page reads a grace as an item of its voice): its side is
    /// said only where the line would give the other. Until session 1438 one placed above was
    /// always written <c>.up</c> and one placed below never <c>.down</c>, so over lyrics (where
    /// the staff's side is above) a level placed below came back above (Lab
    /// sessions/p1438/grace).</summary>
    [Theory]
    [InlineData(false, "", "below", "grace { d''8@p } c''4")]
    [InlineData(false, "", "above", "grace { d''8@p.up } c''4")]
    [InlineData(true, "", "below", "grace { d''8@p.down } c''4")]
    [InlineData(true, "", "above", "grace { d''8@p } c''4")]
    [InlineData(true, "", null, "grace { d''8@p } c''4")]
    // A hairpin opened above keeps its line open: a level placed above follows it, unsaid…
    [InlineData(false, "above", "above", "b'4@cresc.up grace { d''8@p } c''4")]
    // …one placed below breaks off.
    [InlineData(false, "above", "below", "b'4@cresc.up grace { d''8@p.down } c''4")]
    public void AForeignFile_AGraceNotesLevel_SaysOnlyTheSideItsLineWouldNotGive(
        bool lyrics, string wedge, string? placement, string expected)
    {
        string lyric = lyrics ? "<lyric number=\"1\"><syllabic>single</syllabic><text>la</text></lyric>" : "";
        string xml = "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>2</beats>"
            + "<beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>"
            + (wedge.Length > 0 ? $"<direction placement=\"{wedge}\"><direction-type><wedge type=\"crescendo\"/></direction-type></direction>" : "")
            + "<note><pitch><step>B</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>" + lyric + "</note>"
            + "<note><grace/><pitch><step>D</step><octave>5</octave></pitch><voice>1</voice><type>eighth</type><notations><dynamics"
            + (placement != null ? $" placement=\"{placement}\"" : "") + "><p/></dynamics></notations></note>"
            + "<note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>" + lyric + "</note>"
            + "</measure></part></score-partwise>";
        Assert.Contains(expected, new MusicXmlImporter().Import(xml).Item1);
    }

    /// <summary>The grace note's level ends the hairpin, as a level does on the page: the line
    /// closes with its moment, so the main note's level placed above is said again.</summary>
    [Fact]
    public void AForeignFile_AGraceNotesLevel_EndsTheHairpinsLine()
    {
        string xml = "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>2</beats>"
            + "<beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>"
            + "<direction placement=\"above\"><direction-type><wedge type=\"crescendo\"/></direction-type></direction>"
            + "<note><pitch><step>B</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>"
            + "<direction placement=\"above\"><direction-type><dynamics><f/></dynamics></direction-type></direction>"
            + "<note><grace/><pitch><step>D</step><octave>5</octave></pitch><voice>1</voice><type>eighth</type>"
            + "<notations><dynamics placement=\"above\"><p/></dynamics></notations></note>"
            + "<note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type></note>"
            + "</measure></part></score-partwise>";
        Assert.Contains("b'4@cresc.up grace { d''8@p } c''4@f.up", new MusicXmlImporter().Import(xml).Item1);
    }

    /// <summary>A level whose direction names the lower staff, met first by a right-hand note
    /// written on that staff, goes home to the left hand (MusicXmlReader.SendDirectedMarksHome)
    /// with the side it was placed on (no net held either until session 1438; Lab
    /// sessions/p1438/home h2).</summary>
    [Fact]
    public void AForeignFile_ALevelSentToItsStaff_TakesItsSideAlong()
    {
        static string Note(string step, int octave, int voice, int staff)
            => $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>1</duration><voice>{voice}</voice>"
               + $"<type>quarter</type><staff>{staff}</staff></note>";
        string xml = "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>2</beats><beat-type>4</beat-type></time>"
            + "<staves>2</staves><clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>"
            + Note("C", 5, 1, 1)
            + "<direction placement=\"above\"><direction-type><dynamics><f/></dynamics></direction-type><staff>2</staff></direction>"
            + Note("D", 3, 1, 2) + "<backup><duration>2</duration></backup>" + Note("C", 3, 5, 2) + Note("B", 2, 5, 2)
            + "</measure></part></score-partwise>";
        string lys = new MusicXmlImporter().Import(xml).Item1;
        Assert.Contains("c''4 d4@cross |", lys);
        Assert.Contains("c4 b,4@f.up |", lys);
    }

    /// <summary>A hairpin over a repeat sign is cut at the section's edge and started again on
    /// the next section's first note (LysWriter.CutSpan); started again, it stands where it
    /// stood, and so does the level that ends it. Until session 1438 it took the staff's side,
    /// and the level, written to follow the uncut line, went down with it (Lab
    /// sessions/p1438/cut c1).</summary>
    [Theory]
    [InlineData("", "above", "above", false, "d''4@cresc.up e''4 f''4@!cresc", "g''4@cresc.up a''4 b''4@f c'''4", true, true)]
    // (At one moment the hairpin joins the line before the level: the level follows it.)
    [InlineData("above", "above", "above", false, "d''4@f@cresc.up e''4 f''4@!cresc", "g''4@cresc.up a''4 b''4@f c'''4", true, true)]
    [InlineData("", "above", "below", false, "d''4@cresc.up e''4 f''4@!cresc", "g''4@cresc.up a''4 b''4@f.down c'''4", true, false)]
    [InlineData("", "below", "below", false, "d''4@cresc e''4 f''4@!cresc", "g''4@cresc a''4 b''4@f c'''4", false, false)]
    // Over lyrics the staff's own side is above: there nothing is said.
    [InlineData("", "above", "above", true, "d''4@cresc e''4 f''4@!cresc", "g''4@cresc a''4 b''4@f c'''4", true, true)]
    public void AForeignFile_AHairpinCutAtARepeat_StartsAgainOnItsSide(string levelBefore, string wedge, string levelEnd,
        bool lyrics, string first, string second, bool hairpinsAbove, bool endAbove)
    {
        string lyric = lyrics ? "<lyric number=\"1\"><syllabic>single</syllabic><text>la</text></lyric>" : "";
        string Note(string step, int octave) => $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>1</duration>"
            + "<voice>1</voice><type>quarter</type>" + lyric + "</note>";
        string xml = "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>"
            + "<clef><sign>G</sign><line>2</line></clef></attributes>"
            + "<barline location=\"left\"><bar-style>heavy-light</bar-style><repeat direction=\"forward\"/></barline>"
            + Note("C", 5)
            + (levelBefore.Length > 0 ? $"<direction placement=\"{levelBefore}\"><direction-type><dynamics><f/></dynamics></direction-type></direction>" : "")
            + $"<direction placement=\"{wedge}\"><direction-type><wedge type=\"crescendo\"/></direction-type></direction>"
            + Note("D", 5) + Note("E", 5) + Note("F", 5)
            + "<barline location=\"right\"><bar-style>light-heavy</bar-style><repeat direction=\"backward\"/></barline></measure>"
            + "<measure number=\"2\">" + Note("G", 5) + Note("A", 5)
            + $"<direction placement=\"{levelEnd}\"><direction-type><wedge type=\"stop\"/></direction-type></direction>"
            + $"<direction placement=\"{levelEnd}\"><direction-type><dynamics><f/></dynamics></direction-type></direction>"
            + Note("B", 5) + Note("C", 6) + "</measure></part></score-partwise>";
        string lys = new MusicXmlImporter().Import(xml).Item1;
        Assert.Contains(first, lys);
        Assert.Contains(second, lys);
        // …as the page draws the book read back.
        var tree = SyntaxTree.Parse(lys);
        Assert.False(tree.HasErrors, string.Join(", ", tree.Diagnostics.Select(d => d.Message)));
        var layout = new LayoutEngine().Layout(SvgGenerator.CollectScore(tree, RenderSpecParser.FindFirst(tree)));
        Assert.Equal(2, layout.HairpinLayouts.Count(h => h.IsAbove == hairpinsAbove));
        Assert.Equal(endAbove, layout.DynamicLayouts.Last(d => d.Text == "f").IsAbove);
    }

    /// <summary>…and a hairpin said nowhere, following the line a hairpin before it opened above,
    /// is said above where it starts again: there it opens a line of its own (Lab
    /// sessions/p1438/cut c3).</summary>
    [Fact]
    public void AForeignFile_AHairpinThatFollowedItsLine_StartsAgainOnThatSide()
    {
        static string Note(string step, int octave) => $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch>"
            + "<duration>1</duration><voice>1</voice><type>quarter</type></note>";
        static string Above(string type) => $"<direction placement=\"above\"><direction-type>{type}</direction-type></direction>";
        string xml = "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>"
            + "<clef><sign>G</sign><line>2</line></clef></attributes>"
            + "<barline location=\"left\"><bar-style>heavy-light</bar-style><repeat direction=\"forward\"/></barline>"
            + Above("<dynamics><f/></dynamics>") + Above("<wedge type=\"diminuendo\"/>") + Note("C", 5)
            + Above("<wedge type=\"stop\"/>") + Above("<dynamics><p/></dynamics>") + Above("<wedge type=\"crescendo\"/>")
            + Note("D", 5) + Note("E", 5) + Note("F", 5)
            + "<barline location=\"right\"><bar-style>light-heavy</bar-style><repeat direction=\"backward\"/></barline></measure>"
            + "<measure number=\"2\">" + Note("G", 5) + Note("A", 5) + Above("<wedge type=\"stop\"/>") + Above("<dynamics><f/></dynamics>")
            + Note("B", 5) + Note("C", 6) + "</measure></part></score-partwise>";
        string lys = new MusicXmlImporter().Import(xml).Item1;
        Assert.Contains("c''4@f@decresc.up d''4@p@cresc e''4 f''4@!cresc", lys);
        Assert.Contains("g''4@cresc.up a''4 b''4@f c'''4", lys);
    }

    /// <summary>…and one on a chord's later head is the chord's, as its slur is; a chord
    /// prints one level, so the head's own stands.</summary>
    [Theory]
    [InlineData("", "<dynamics placement=\"above\"><mf/></dynamics>", "<c' e'>4@mf.up d'4")]
    [InlineData("<dynamics><p/></dynamics>", "<dynamics><f/></dynamics>", "<c' e'>4@p d'4")]
    public void AForeignFile_ALevelOnAChordsLaterHead_IsTheChords(string head, string later, string expected)
    {
        static string Note(string step, string notations, bool chord = false, string type = "quarter", int duration = 1)
            => "<note>" + (chord ? "<chord/>" : "") + $"<pitch><step>{step}</step><octave>4</octave></pitch><duration>{duration}</duration><voice>1</voice><type>{type}</type>"
               + (notations.Length > 0 ? "<notations>" + notations + "</notations>" : "") + "</note>";
        string xml = "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name></score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>2</beats>"
            + "<beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>"
            + Note("C", head) + Note("E", later, chord: true) + Note("D", "")
            + "</measure></part></score-partwise>";
        Assert.Contains(expected, new MusicXmlImporter().Import(xml).Item1);
    }
}
