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
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.MusicXml;

/// <summary>
/// A fretted part read from MusicXML (owner's decision 2026-11-15): a part with a TAB staff, or
/// whose staff names its strings (<c>&lt;staff-tuning&gt;</c>), comes back saying so —
/// <c>instrument guitar</c>, or a <c>tuning</c> for strings that are no preset's — and its
/// one-note wavy lines are its <c>@vibrato</c>. Until then no imported part was fretted, so the
/// wave `lysc xml` writes for a guitar's <c>@vibrato</c> was not read back (on a part nobody
/// frets the mark is a singer's, and a warning). The General MIDI sound decides nothing.
/// </summary>
[Trait("Category", "Unit")]
public class MusicXmlFrettedImportTests
{
    private const string Wave = "<wavy-line type=\"start\" number=\"1\"/><wavy-line type=\"stop\" number=\"1\"/>";

    /// <summary>The book written to MusicXML and read back; no error, and no warning, in what
    /// comes back.</summary>
    private static string ComesBack(string header, string music, string score)
    {
        var tree = SyntaxTree.Parse($"octave absolute\ntime 4/4\npart gt {{ {header} }}\n"
            + $"section A {{ gt {{ {music} }} }}\nform {{ A }}\nscore {{ {score} }}");
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        // (The section's label comes back as a mark on its first note, and a tab's strings as
        // the notes' string numbers.)
        return System.Text.RegularExpressions.Regex.Replace(
            Read(new MusicXmlExporter().Export(tree).ToXml().ToString()).Replace("@mark(\"A\")", ""), @"\\\d", "");
    }

    private static string Read(string xml)
    {
        var (lys, _) = new MusicXmlImporter().Import(xml);
        Assert.Empty(SemanticValidation.Run(SyntaxTree.Parse(lys)).Select(d => d.Message));
        return lys.Replace("\r", "");
    }

    /// <summary>The part's header line.</summary>
    private static string Header(string lys) => lys.Split('\n').First(l => l.StartsWith("part ", System.StringComparison.Ordinal));

    /// <summary>Another program's one-part file: <paramref name="attributes"/> after the
    /// divisions and the time, then <paramref name="measure"/>.</summary>
    private static string Foreign(string attributes, string measure, string scorePart = "")
        => "<score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>P</part-name>" + scorePart + "</score-part></part-list>"
            + "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>"
            + attributes + "</attributes>" + measure + "</measure></part></score-partwise>";

    private static string Note(string step, int octave, string ornaments = "", int? staff = null)
        => $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>1</duration><voice>{staff ?? 1}</voice><type>quarter</type>"
            + (staff is { } s ? $"<staff>{s}</staff>" : "")
            + (ornaments.Length > 0 ? $"<notations><ornaments>{ornaments}</ornaments></notations>" : "") + "</note>";

    private static string Bar(string ornaments = Wave, int octave = 3)
        => Note("E", octave, ornaments) + Note("G", octave) + Note("A", octave) + Note("B", octave);

    private const string GClef = "<clef><sign>G</sign><line>2</line></clef>";
    private const string TabClef = "<clef><sign>TAB</sign><line>5</line></clef>";

    /// <summary>The open strings as a staff's details, line 1 first.</summary>
    private static string Strings(params (string Step, int Octave)[] strings)
        => $"<staff-details><staff-lines>{strings.Length}</staff-lines>"
            + string.Concat(strings.Select((s, i) => $"<staff-tuning line=\"{i + 1}\"><tuning-step>{s.Step[..1]}</tuning-step>"
                + (s.Step.Length > 1 ? $"<tuning-alter>{(s.Step[1] == '#' ? 1 : -1)}</tuning-alter>" : "")
                + $"<tuning-octave>{s.Octave}</tuning-octave></staff-tuning>"))
            + "</staff-details>";

    private static readonly (string, int)[] GuitarStrings = [("E", 2), ("A", 2), ("D", 3), ("G", 3), ("B", 3), ("E", 4)];
    private static readonly (string, int)[] BassStrings = [("E", 1), ("A", 1), ("D", 2), ("G", 2)];

    /// <summary>A guitar's <c>@vibrato</c> comes back, on a note and on a chord, with the part a
    /// guitar's again: the staff beside its tab, and the tab alone.</summary>
    [Theory]
    [InlineData("staff gt\n tab gt")]
    [InlineData("tab gt")]
    public void AGuitarsVibrato_ComesBackWithItsInstrument(string score)
    {
        string lys = ComesBack("instrument guitar", "e'2@vibrato b4 g4 | <c' e' g'>2@vibrato r2 |", score);
        Assert.Contains(" instrument guitar ", Header(lys));
        Assert.Contains("@vibrato b4", lys);
        Assert.Contains("<c' e' g'>2@vibrato", lys);
    }

    /// <summary>The score comes back with its TAB staff — beside the notation staff, or alone —
    /// and the file's capo with it. Until session 1441 the score said <c>staff gt</c> either way
    /// and <c>&lt;capo&gt;</c> was not read, so the TAB was lost and a capo's frets counted from
    /// the nut (Lab sessions/p1441/tab t1–t3).</summary>
    [Theory]
    [InlineData("", "staff gt\n tab gt", "  staff guitar\n  tab guitar\n}")]
    [InlineData("", "tab gt", "score {\n  tab gt\n}")]
    [InlineData("capo 2\n", "staff gt\n tab gt", "  staff guitar\n  tab guitar\n}")]
    public void TheScoresTabStaff_AndTheCapo_ComeBack(string capo, string score, string written)
    {
        var tree = SyntaxTree.Parse($"octave absolute\ntime 4/4\n{capo}part gt {{ instrument guitar }}\n"
            + $"section A {{ gt {{ fis4 b4 e'4 a'4 | }} }}\nform {{ A }}\nscore {{ {score} }}");
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        string lys = Read(new MusicXmlExporter().Export(tree).ToXml().ToString());
        Assert.EndsWith(written, lys.TrimEnd());
        if (capo.Length > 0)
            Assert.Contains("\ncapo 2\n", lys);
        else
            Assert.DoesNotContain("capo", lys);
    }

    /// <summary>A second capo that is not the first is said and left: Lily# has one a file.</summary>
    [Fact]
    public void ASecondCapo_IsSaidAndLeft()
    {
        string details(int capo) => $"<staff-details><staff-lines>6</staff-lines><capo>{capo}</capo></staff-details>";
        string xml = Foreign(TabClef + details(3), Bar(""))
            .Replace("</measure></part>", "</measure><measure number=\"2\"><attributes>" + details(5) + "</attributes>" + Bar("") + "</measure></part>");
        var (lys, report) = new MusicXmlImporter().Import(xml);
        Assert.Contains("\ncapo 3\n", lys.Replace("\r", ""));
        Assert.Contains(report.Warnings, w => w.Contains("capo at fret 5"));
    }

    /// <summary>The strings that are a preset's come back as that preset — a bass with the octave
    /// it is written above its sound.</summary>
    [Theory]
    [InlineData("guitar", "e'1@vibrato |", "instrument guitar }")]
    [InlineData("bass", "e1@vibrato |", "instrument bass transposition 8vb }")]
    [InlineData("bass5", "e1@vibrato |", "instrument bass5 transposition 8vb }")]
    [InlineData("bass6", "e1@vibrato |", "instrument bass6 transposition 8vb }")]
    [InlineData("ukulele", "e''1@vibrato |", "instrument ukulele }")]
    [InlineData("banjo", "e'1@vibrato |", "instrument banjo }")]
    public void APresetsStrings_AreItsInstrument(string preset, string music, string header)
    {
        string lys = ComesBack("instrument " + preset, music, "staff gt\n tab gt");
        Assert.EndsWith(header, Header(lys));
        Assert.DoesNotContain(" tuning ", Header(lys));
        Assert.Contains("1@vibrato", lys);
    }

    /// <summary>Strings that are no preset's are a <c>tuning</c> — the word of a named one, the
    /// list of any other — and no instrument is guessed; the part is fretted all the same.</summary>
    [Theory]
    [InlineData("clef treble_8 tuning guitarDropD", "tuning guitarDropD }")]
    [InlineData("clef treble_8 tuning \"d, a, d g a d'\"", "tuning guitarDadgad }")]
    [InlineData("clef treble_8 tuning \"c, g, d g a d'\"", "tuning \"c, g, d g a d'\" }")]
    [InlineData("clef treble_8 tuning tenorUkulele", "tuning tenorUkulele }")]
    public void OtherStrings_AreATuning(string written, string header)
    {
        string lys = ComesBack(written, "d'2@vibrato a4 g4 |", "staff gt\n tab gt");
        Assert.EndsWith(header, Header(lys));
        Assert.DoesNotContain(" instrument ", Header(lys));
        Assert.Contains("d'2@vibrato", lys);
    }

    /// <summary>A notation staff that names its strings is a fretted part's with no TAB staff.</summary>
    [Fact]
    public void AStaffThatNamesItsStrings_IsFretted()
    {
        string lys = Read(Foreign(GClef + Strings(GuitarStrings), Bar()));
        Assert.EndsWith("{ clef treble instrument guitar }", Header(lys));
        Assert.Contains("e4@vibrato g4", lys);
    }

    /// <summary>A TAB staff that names no strings is a guitar's — a bass's on four lines, when
    /// the file states the octave a bass is written above its sound.</summary>
    [Fact]
    public void ATabStaffWithNoStrings_IsAGuitars_OrABasssOnFourLines()
    {
        Assert.EndsWith("instrument guitar }", Header(Read(Foreign(TabClef, Bar()))));
        Assert.EndsWith("instrument guitar }", Header(Read(Foreign(TabClef + "<staff-details><staff-lines>6</staff-lines></staff-details>", Bar()))));
        string bass = Read(Foreign(TabClef + "<staff-details><staff-lines>4</staff-lines></staff-details>"
            + "<transpose><chromatic>0</chromatic><octave-change>-1</octave-change></transpose>", Bar()));
        Assert.EndsWith("instrument bass transposition 8vb }", Header(bass));
        Assert.Contains("e4@vibrato", bass);
    }

    /// <summary>A bass's preset and tunings carry its octave. A bass the file writes at the pitch
    /// it sounds is a bass all the same: its header states <c>transposition c'</c> — "none",
    /// which <c>transposition</c> could not say until it took a pitch (2026-11-15; the part was
    /// left undeclared and its wave unread) — its notes stay where they were, and its wave is
    /// its vibrato.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABassWrittenAtItsSoundingPitch_SaysSo(bool namesItsStrings)
    {
        string details = namesItsStrings ? Strings(BassStrings) : "<staff-details><staff-lines>4</staff-lines></staff-details>";
        string lys = Read(Foreign(TabClef + details, Bar(octave: 2)));
        Assert.EndsWith("{ clef treble instrument bass transposition c' }", Header(lys));
        Assert.Contains("e,4@vibrato g,4", lys);
        // It sounds what it writes: E2, not the E1 a bass's own octave would make of it.
        var tree = SyntaxTree.Parse(lys);
        var spec = LilySharp.Core.Svg.Collector.RenderSpecParser.FindFirst(tree);
        var midi = new LilySharp.Core.Midi.MidiExporter { Form = spec?.Form, Score = spec }.Export(tree);
        Assert.Equal(40, midi.Tracks.SelectMany(t => t.Notes).First().Pitch);
    }

    /// <summary>A shift no marker writes — three octaves, here — is the pitch a written middle C
    /// sounds; it was a warning, and the part came in at written pitch.</summary>
    [Fact]
    public void AShiftWithNoMarker_IsWrittenAsAPitch()
    {
        var (lys, report) = new MusicXmlImporter().Import(Foreign(TabClef + Strings(BassStrings)
            + "<transpose><chromatic>0</chromatic><octave-change>-3</octave-change></transpose>", Bar(octave: 2)));
        Assert.EndsWith("instrument bass transposition c,, }", Header(lys.Replace("\r", "")));
        Assert.Empty(report.Warnings);
    }

    /// <summary>The sound decides nothing: a part with a guitar's General MIDI program and no
    /// TAB staff or strings is not fretted, and its one-note wave is not read. Nor are the bowed
    /// strings' tunings a fretted instrument's, or strings that spell no tuning.</summary>
    [Fact]
    public void TheSoundAndTheBowedStrings_DeclareNothing()
    {
        string guitarSound = "<score-instrument id=\"P1-I1\"><instrument-name>Guitar</instrument-name></score-instrument>"
            + "<midi-instrument id=\"P1-I1\"><midi-channel>1</midi-channel><midi-program>25</midi-program></midi-instrument>";
        (string, int)[] violin = [("G", 3), ("D", 4), ("A", 4), ("E", 5)];
        (string, int)[] three = [("G", 3), ("D", 4), ("A", 4)];
        (string, int)[] unheard = [("G", 10), ("D", 11), ("A", 11), ("E", 12)];
        // A guitar's six with one string a quarter tone off, and with one that names no octave.
        string quarterTone = Strings(GuitarStrings).Replace("<tuning-step>B</tuning-step>", "<tuning-step>B</tuning-step><tuning-alter>-0.5</tuning-alter>");
        string noOctave = Strings(GuitarStrings).Replace("<tuning-octave>4</tuning-octave>", "");
        Assert.NotEqual(Strings(GuitarStrings), quarterTone);
        Assert.NotEqual(Strings(GuitarStrings), noOctave);
        foreach (string lys in new[]
        {
            Read(Foreign(GClef, Bar(), guitarSound)),
            Read(Foreign(GClef + Strings(violin), Bar())),
            Read(Foreign(GClef + Strings(three), Bar())),
            Read(Foreign(GClef + Strings(unheard), Bar())),
            Read(Foreign(GClef + quarterTone, Bar())),
            Read(Foreign(GClef + noOctave, Bar())),
        })
        {
            Assert.EndsWith("{ clef treble }", Header(lys));
            Assert.DoesNotContain("vibrato", lys);
            Assert.DoesNotContain("trillSpan", lys);
        }
    }

    /// <summary>On a fretted part a trill's line is still a trill spanner: only the wave started
    /// and stopped on its one note, with no trill-mark, is the vibrato.</summary>
    [Fact]
    public void ATrillsLineOnAFrettedPart_IsStillATrillSpanner()
    {
        string trill = Read(Foreign(GClef + Strings(GuitarStrings), Bar("<trill-mark/>" + Wave)));
        Assert.Contains("e4@trillSpan@!trillSpan", trill);
        Assert.DoesNotContain("vibrato", trill);
        string line = Read(Foreign(GClef + Strings(GuitarStrings),
            Note("E", 3, "<wavy-line type=\"start\" number=\"1\"/>") + Note("G", 3)
            + Note("A", 3, "<wavy-line type=\"stop\" number=\"1\"/>") + Note("B", 3)));
        Assert.Contains("e4@trillSpan g4 a4@!trillSpan", line);
        Assert.DoesNotContain("vibrato", line);
    }

    /// <summary>A rest has nothing to shake: a wave a file hangs on one is not read.</summary>
    [Fact]
    public void AWaveOnARest_IsNotRead()
    {
        string rest = "<note><rest/><duration>1</duration><voice>1</voice><type>quarter</type>"
            + $"<notations><ornaments>{Wave}</ornaments></notations></note>";
        string lys = Read(Foreign(GClef + Strings(GuitarStrings), rest + Note("G", 3, Wave) + Note("A", 3) + Note("B", 3)));
        Assert.Contains("r4 g4@vibrato a4", lys);
    }

    /// <summary>The strings are read where they stand: a flat or a sharp open string, and the
    /// lines in whatever order the file lists them.</summary>
    [Fact]
    public void TheStrings_AreReadByTheirLineAndTheirAlter()
    {
        // E♭ standard has no name: a list, sharps for the black keys.
        (string, int)[] flat = [("Eb", 2), ("Ab", 2), ("Db", 3), ("Gb", 3), ("Bb", 3), ("Eb", 4)];
        Assert.EndsWith("tuning \"dis, gis, cis fis ais dis'\" }", Header(Read(Foreign(GClef + Strings(flat), Bar()))));
        string reversed = "<staff-details>" + string.Concat(GuitarStrings.Select((s, i) => (s, i)).Reverse()
            .Select(x => $"<staff-tuning line=\"{x.i + 1}\"><tuning-step>{x.s.Item1}</tuning-step><tuning-octave>{x.s.Item2}</tuning-octave></staff-tuning>"))
            + "</staff-details>";
        Assert.EndsWith("instrument guitar }", Header(Read(Foreign(GClef + reversed, Bar()))));
    }

    /// <summary>A part of two notation staves that names its strings: each staff it splits into
    /// is that instrument's, and each reads its own waves.</summary>
    [Theory]
    [InlineData(false, "instrument guitar }")]
    [InlineData(true, "tuning guitarDropD }")]
    public void TheStavesOfASplitPart_AreEachTheInstruments(bool droppedD, string header)
    {
        (string, int)[] strings = droppedD ? [("D", 2), .. GuitarStrings[1..]] : GuitarStrings;
        string lys = Read(Foreign("<staves>2</staves><clef number=\"1\"><sign>G</sign><line>2</line></clef>"
            + "<clef number=\"2\"><sign>F</sign><line>4</line></clef>" + Strings(strings),
            Note("E", 4, Wave, staff: 1) + Note("G", 4, staff: 1) + Note("A", 4, staff: 1) + Note("B", 4, staff: 1)
            + "<backup><duration>4</duration></backup>"
            + Note("E", 3, Wave, staff: 2) + Note("G", 3, staff: 2) + Note("A", 3, staff: 2) + Note("B", 3, staff: 2)));
        var headers = lys.Split('\n').Where(l => l.StartsWith("part ", System.StringComparison.Ordinal)).ToList();
        Assert.Equal(2, headers.Count);
        Assert.All(headers, h => Assert.EndsWith(header, h));
        Assert.Contains("e'4@vibrato", lys);
        Assert.Contains("e4@vibrato", lys);
    }

    private static readonly (string, int)[] DropDStrings = [("D", 2), .. GuitarStrings[1..]];

    /// <summary>The strings under a staff's number.</summary>
    private static string StringsOf(int staff, (string, int)[] strings)
        => Strings(strings).Replace("<staff-details>", $"<staff-details number=\"{staff}\">");

    /// <summary>A notation staff and a TAB that name other strings: the TAB's are the part's, as
    /// its frets count from them, whichever staff comes first — and the other is said. Until
    /// session 1442 the lowest-numbered staff's stood, so the standard strings a notation staff
    /// named beside a TAB in drop D dropped its low D from the TAB (Lab sessions/p1442/tun s1).</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void ATabsStrings_StandOverANotationStaffs(int tabStaff)
    {
        int notation = 3 - tabStaff;
        string xml = Foreign($"<staves>2</staves><clef number=\"{notation}\"><sign>G</sign><line>2</line><clef-octave-change>-1</clef-octave-change></clef>"
            + $"<clef number=\"{tabStaff}\"><sign>TAB</sign><line>5</line></clef>"
            + StringsOf(notation, GuitarStrings) + StringsOf(tabStaff, DropDStrings),
            Note("D", 3, staff: 1) + Note("A", 3, staff: 1) + Note("D", 4, staff: 1) + Note("G", 4, staff: 1)
            + "<backup><duration>4</duration></backup>"
            + Note("D", 3, staff: 2) + Note("A", 3, staff: 2) + Note("D", 4, staff: 2) + Note("G", 4, staff: 2));
        var (lys, report) = new MusicXmlImporter().Import(xml);
        Assert.EndsWith("tuning guitarDropD }", Header(lys.Replace("\r", "")));
        Assert.Contains(report.Warnings, w => w.Contains($"staff {notation} names other strings than staff {tabStaff}"));
    }

    /// <summary>A TAB whose strings cannot be read gives way to a staff whose strings can.</summary>
    [Fact]
    public void ATabsUnreadableStrings_GiveWayToAStaffsThatCanBeRead()
    {
        string unreadable = StringsOf(2, GuitarStrings).Replace("<tuning-step>B</tuning-step>", "<tuning-step>H</tuning-step>");
        string xml = Foreign("<staves>2</staves><clef number=\"1\"><sign>G</sign><line>2</line></clef>"
            + "<clef number=\"2\"><sign>TAB</sign><line>5</line></clef>" + StringsOf(1, GuitarStrings) + unreadable,
            Note("E", 3, staff: 1) + Note("G", 3, staff: 1) + Note("A", 3, staff: 1) + Note("B", 3, staff: 1)
            + "<backup><duration>4</duration></backup>"
            + Note("E", 3, staff: 2) + Note("G", 3, staff: 2) + Note("A", 3, staff: 2) + Note("B", 3, staff: 2));
        Assert.EndsWith("instrument guitar }", Header(Read(xml)));
    }

    /// <summary>A staff retuned in the course of the piece keeps its first strings — a part has
    /// one tuning — and the retuning is said; strings stated again as they were are not. Until
    /// session 1442 nothing was said, and a TAB retuned to drop D lost its low D's frets (Lab
    /// sessions/p1442/tun s4).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARetunedStaff_KeepsItsFirstStrings_AndSaysSo(bool retuned)
    {
        string xml = Foreign(TabClef + Strings(GuitarStrings), Bar(""))
            .Replace("</measure></part>", "</measure><measure number=\"2\"><attributes>"
                + Strings(retuned ? DropDStrings : GuitarStrings) + "</attributes>" + Bar("") + "</measure></part>");
        var (lys, report) = new MusicXmlImporter().Import(xml);
        Assert.EndsWith("instrument guitar }", Header(lys.Replace("\r", "")));
        if (retuned)
            Assert.Contains(report.Warnings, w => w.StartsWith("m.2: staff 1 is retuned here"));
        else
            Assert.DoesNotContain(report.Warnings, w => w.Contains("retuned"));
    }

    /// <summary>A note with the string and the fret another program plays it at.</summary>
    private static string Fretted(string step, int octave, int str, int fret)
        => $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>"
            + $"<notations><technical><string>{str}</string><fret>{fret}</fret></technical></notations></note>";

    /// <summary>A guitar's: written an octave above its sound.</summary>
    private const string GuitarTranspose = "<transpose><diatonic>0</diatonic><chromatic>0</chromatic><octave-change>-1</octave-change></transpose>";

    /// <summary>A bar of a guitar in the standard strings, at the frets they give: E2, B2, E3, G3
    /// sounding on strings 6, 5, 4, 3.</summary>
    private static string StandardBar(int lowFret = 0)
        => Fretted("E", 3, 6, lowFret) + Fretted("B", 3, 5, 2) + Fretted("E", 4, 4, 2) + Fretted("G", 4, 3, 0);

    /// <summary>Lily#'s own frets come back in silence — a capo, other strings, a bass: the
    /// reader counts them as `lysc xml` writes them, from the sounding pitch and the capo.</summary>
    [Theory]
    [InlineData("", "instrument guitar", "e,4\\6 b,4 e4 g4 |")]
    [InlineData("capo 2\n", "instrument guitar", "fis4 b4 e'4 a'4 |")]
    [InlineData("", "instrument guitar  tuning guitarDropD", "d,4\\6 a,4\\5 d4\\4 g4\\3 |")]
    [InlineData("", "instrument bass", "e,4 a,4 d4 g4 |")]
    // A grace note below the lowest string, which the TAB draws at 0 (Lab sessions/p1444: four
    // bass books of the corpus).
    [InlineData("", "instrument bass", "grace { g,,16 } e,4 a,4 d4 g4 |")]
    public void LilySharpsOwnFrets_ComeBackInSilence(string capo, string header, string music)
    {
        var tree = SyntaxTree.Parse($"octave absolute\ntime 4/4\n{capo}part gt {{ {header} }}\n"
            + $"section A {{ gt {{ {music} }} }}\nform {{ A }}\nscore {{ staff gt\n tab gt }}");
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        string xml = new MusicXmlExporter().Export(tree).ToXml().ToString();
        Assert.Contains("<fret>", xml);
        var (_, report) = new MusicXmlImporter().Import(xml);
        Assert.DoesNotContain(report.Warnings, w => w.Contains("other frets"));
    }

    /// <summary>A grace note no string frets — above the 24th fret of the highest — has no fret in
    /// the file, as the TAB draws none for it. Until session 1446 `lysc xml` wrote a guitar's
    /// grace g''' at fret 51 of the low E (the reader does not question so high a fret).</summary>
    [Fact]
    public void AGraceAboveTheTopFret_IsWrittenWithNoFret()
    {
        var tree = SyntaxTree.Parse("octave absolute\ntime 4/4\npart gt { instrument guitar }\n"
            + "section A { gt { grace { g'''16 } e'''4 r2. | } }\nform { A }\nscore { staff gt\n tab gt }");
        string xml = new MusicXmlExporter().Export(tree).ToXml().ToString();
        var frets = System.Text.RegularExpressions.Regex.Matches(xml, "<fret>(\\d+)</fret>")
            .Select(m => m.Groups[1].Value);
        Assert.Equal(["24"], frets);
    }

    /// <summary>A TAB that names no strings is a guitar's in the standard strings; frets that are
    /// another tuning's (drop D's open low D) are said, as its TAB shows other numbers. Until
    /// session 1443 the fret was not read, and nothing was said (Lab sessions/p1443/fret f3).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FretsTheStringsDoNotGive_AreSaid(bool dropD)
    {
        string bar = dropD
            ? Fretted("D", 3, 6, 0) + Fretted("B", 3, 5, 2) + Fretted("E", 4, 4, 2) + Fretted("G", 4, 3, 0)
            : StandardBar();
        var (lys, report) = new MusicXmlImporter().Import(Foreign(TabClef + GuitarTranspose, bar));
        Assert.Contains(" instrument guitar ", Header(lys.Replace("\r", "")));
        if (dropD)
            Assert.Contains(report.Warnings, w => w.StartsWith("m.1: 1 note is at other frets than the file's: Lily# frets each"));
        else
            Assert.DoesNotContain(report.Warnings, w => w.Contains("other frets"));
    }

    /// <summary>A file with a capo that counts its frets from the nut is told apart: the TAB
    /// shows them the capo's frets lower (Lab sessions/p1443/fret f2).</summary>
    [Fact]
    public void FretsCountedFromTheNut_UnderACapo_AreSaidSo()
    {
        string bar = Fretted("F", 3, 6, 1) + Fretted("B", 3, 5, 2) + Fretted("E", 4, 4, 2) + Fretted("G", 4, 3, 0);
        var (_, report) = new MusicXmlImporter().Import(
            Foreign(TabClef + GuitarTranspose + "<staff-details><staff-lines>6</staff-lines><capo>1</capo></staff-details>", bar));
        Assert.Contains(report.Warnings, w => w.StartsWith("m.1: 4 notes are at other frets than the file's: the file counts them from the nut")
            && w.EndsWith("shows them 1 lower."));
    }

    /// <summary>The warning names the first bar whose frets differ, once a part.</summary>
    [Fact]
    public void TheFretsWarning_NamesTheFirstBarTheyDiffer()
    {
        string xml = Foreign(TabClef + GuitarTranspose, StandardBar())
            .Replace("</measure></part>", "</measure><measure number=\"2\">" + StandardBar(lowFret: 3)
                + "</measure><measure number=\"3\">" + StandardBar(lowFret: 5) + "</measure></part>");
        var (_, report) = new MusicXmlImporter().Import(xml);
        Assert.Single(report.Warnings, w => w.Contains("other frets"));
        Assert.Contains(report.Warnings, w => w.StartsWith("m.2: 2 notes are"));
    }

    /// <summary>A grace note's string and fingering come back, and a grace chord's members'
    /// strings — their own, and those outside the brackets paired as a full-size chord's. Until
    /// session 1444 the reader read no grace note's <c>&lt;technical&gt;</c>, and `lysc xml` wrote
    /// no grace chord member's string, so its TAB put <c>&lt;b\3 d'\2&gt;</c> both on string 2
    /// (Lab sessions/p1444/grace g1–g4).</summary>
    [Theory]
    [InlineData("grace { b16\\3 } c'4\\2 grace { g16\\3 } a4\\3 d'2 |", "grace { b16\\3 } c'4\\2 grace { g16\\3 } a4\\3 d'2 |")]
    [InlineData("acciaccatura { g16\\3@finger(2) } a4\\3 grace { e'16\\1 f'16\\1 } d'2 r4 |", "acciaccatura { g16\\3@finger(2) } a4\\3 grace { e'16\\1 f'16\\1 } d'2 r4 |")]
    [InlineData("grace { <b\\3 d'\\2>16 } c'4\\2 b2. |", "grace { <b\\3 d'\\2>16 } c'4\\2 b2. |")]
    [InlineData("grace { <b d'>16\\3\\2 } c'4\\2 grace { <g b d'>16\\4\\3 } a4\\3 d'2 |", "grace { <b\\3 d'\\2>16 } c'4\\2 grace { <g\\4 b\\3 d'\\3>16 } a4\\3 d'2 |")]
    public void AGraceNotesStrings_ComeBack(string music, string back)
    {
        var tree = SyntaxTree.Parse("octave absolute\ntime 4/4\npart gt { instrument guitar }\n"
            + $"section A {{ gt {{ {music} }} }}\nform {{ A }}\nscore {{ staff gt\n tab gt }}");
        Assert.False(tree.HasErrors, string.Join("; ", tree.Diagnostics));
        string xml = new MusicXmlExporter().Export(tree).ToXml().ToString();
        var (lys, report) = new MusicXmlImporter().Import(xml);
        Assert.Contains(back, lys.Replace("@mark(\"A\")", ""));
        Assert.DoesNotContain(report.Warnings, w => w.Contains("other frets"));
    }

    /// <summary>A grace note's fret is compared as a main note's (until session 1444 it was not):
    /// one at another fret than its string gives is counted in the warning.</summary>
    [Theory]
    [InlineData(2, false)]
    [InlineData(4, true)]
    public void AGraceNotesFret_IsComparedToo(int graceFret, bool said)
    {
        // B2 sounding (written B3, a guitar's octave above), on string 5: fret 2.
        string grace = "<note><grace/><pitch><step>B</step><octave>3</octave></pitch><voice>1</voice><type>16th</type>"
            + $"<notations><technical><string>5</string><fret>{graceFret}</fret></technical></notations></note>";
        string xml = Foreign(TabClef + GuitarTranspose, grace + StandardBar());
        var (lys, report) = new MusicXmlImporter().Import(xml);
        Assert.Contains("grace { b16\\5 }", lys);
        if (said)
            Assert.Contains(report.Warnings, w => w.StartsWith("m.1: 1 note is at other frets than the file's"));
        else
            Assert.DoesNotContain(report.Warnings, w => w.Contains("other frets"));
    }
}
