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
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests.MusicXml;

/// <summary>
/// Shape assertions on the exported MusicXML — the "roundtrip lite" guard for
/// the exporter gaps found in the grammar audit: multi-voice measures must
/// MERGE (voice numbers + backup), repeats must unfold to their played
/// length, drum notes serialize unpitched, and lyric elisions split inside
/// one lyric element.
/// </summary>
public class MusicXmlExportShapeTests
{
    private static XDocument Export(string source)
    {
        var tree = SyntaxTree.Parse(source);
        return new MusicXmlExporter().Export(tree).ToXml();
    }

    /// <summary>
    /// A score whose lengths need more divisions of a quarter than the exporter will write
    /// (tuplets of 7, 11, 13, 17 and 19 together) is written cut to the division below — and
    /// said. Until session 1433 nothing said it (review 2026-12-21, item 9). A plain score says
    /// nothing.
    /// </summary>
    [Fact]
    public void LengthsPastTheMostDivisions_AreSaid()
    {
        static string Book(string music) => "octave absolute\ntime 4/4\npart m { clef treble }\nsection A { m { "
            + music + " } }\nform { A }\nscore { staff m }\n";
        string Run(int n, int value) => string.Join(" ", Enumerable.Repeat($"c''{value}", n));
        string many = $"tuplet 7/4 {{ {Run(7, 16)} }} tuplet 11/8 {{ {Run(11, 32)} }} tuplet 13/8 {{ {Run(13, 32)} }} "
            + $"tuplet 17/16 {{ {Run(17, 64)} }} | tuplet 19/16 {{ {Run(19, 64)} }} c''2. |";

        var exporter = new MusicXmlExporter();
        exporter.Export(SyntaxTree.Parse(Book(many)));
        Assert.Contains(exporter.Warnings, w => w.Contains("divisions of a quarter"));

        var plain = new MusicXmlExporter();
        plain.Export(SyntaxTree.Parse(Book("tuplet 3/2 { c''8 c'' c'' } c''4 c''2 |")));
        Assert.Empty(plain.Warnings);
    }

    [Fact]
    public void MultiVoice_MergesMeasuresWithBackup()
    {
        var doc = Export("""
            part pno { clef treble }
            section A {
              pno {
                voice { c''4 d' e' f' | g'1 | }
                { c'4 c c c | c1 | }
              }
            }
            form { A }
            score { staff pno }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(2, measures.Count);               // NOT 4 (serialized voices)
        Assert.Equal(2, doc.Descendants("backup").Count());
        // Full-bar rewind: 4/4 at 24 divisions per quarter.
        Assert.All(doc.Descendants("backup"),
            b => Assert.Equal("96", b.Element("duration")!.Value));
        Assert.Equal(5, doc.Descendants("note").Count(n => n.Element("voice")?.Value == "1"));
        Assert.Equal(5, doc.Descendants("note").Count(n => n.Element("voice")?.Value == "2"));
    }

    [Fact]
    public void ThreeVoices_BackupRewindsToBarStartNotCumulatively()
    {
        // Regression: the third voice's <backup> summed EVERY forward note already
        // merged into the measure (voice1 + voice2), rewinding past the bar start.
        // Each backup must equal one bar (96 at 24 divisions per quarter, 4/4).
        var doc = Export("""
            part pno { clef treble }
            section A {
              pno {
                voice { c''4 d' e' f' | }
                { c'4 d e f | }
                { e'4 f g a | }
              }
            }
            form { A }
            score { staff pno }
            """);
        var backups = doc.Descendants("backup").ToList();
        Assert.Equal(2, backups.Count);
        Assert.All(backups, b => Assert.Equal("96", b.Element("duration")!.Value));
    }

    [Fact]
    public void GroupedByPartSection_ExportsItsInlineNotes_NotAnEmptyPart()
    {
        // A by-part `part m { section A { … } }` cell holds its music INLINE.
        // The inline notes used to hit ProcessNode's skip-declarations case, so the
        // part exported empty; now they emit under the enclosing part's name and clef.
        var doc = Export("""
            part m { clef bass
              section A { c' d e f | }
            }
            form { A }
            score { staff m }
            """);
        Assert.Equal(4, doc.Descendants("note").Count());
        Assert.Equal("m", doc.Descendants("part-name").Single().Value);
        // The enclosing part's clef (bass = F/4) is applied.
        var clef = doc.Descendants("clef").First();
        Assert.Equal("F", clef.Element("sign")!.Value);
        Assert.Equal("4", clef.Element("line")!.Value);
    }

    [Fact]
    public void GroupedByPartPart_WithSeveralSections_ConcatenatesThem()
    {
        // Two sections of the same part flow into one continuous part.
        var doc = Export("""
            part m { clef treble
              section A { c' d e f | }
              section B { g a b c' | }
            }
            form { A B }
            score { staff m }
            """);
        Assert.Equal(8, doc.Descendants("note").Count());
        Assert.Single(doc.Descendants("score-part"));
    }

    [Fact]
    public void TiedChord_TiesEveryChordMember()
    {
        // Regression: <c e g>~ <c e g> tied only the first note; all members tie.
        var doc = Export("""
            octave absolute
            time 4/4
            part m { clef treble }
            section A { m { <c'' e'' g''>2~ <c'' e'' g''>2 | } }
            form { A }
            score { staff m }
            """);
        var ties = doc.Descendants("tie").ToList();
        Assert.Equal(3, ties.Count(t => t.Attribute("type")!.Value == "start"));
        Assert.Equal(3, ties.Count(t => t.Attribute("type")!.Value == "stop"));
    }

    /// <summary>
    /// A slash ties to the next slash — written on the slash (<c>/8~ /8</c>), across the bar
    /// (<c>/8~ | /4</c>) and into a bare duration that repeats it (<c>/2~ | 4</c>) — and never
    /// to a pitched note, which is not the same head (the page warns there, LYS4007). Until
    /// 2026-09-29 (HANDOFF §1.1 第662 ⑻) the slash arms paired no tie: the start was written
    /// with no stop, then retracted for want of one, so the tie left the document.
    /// </summary>
    /// <remarks>
    /// Poisons (RULES §5.4): drop the pairing from ProcessSlashNote and the first two pairs
    /// go; from the bare-duration slash arm and the third goes; let SameNotehead match a
    /// slash to a pitch and the last bar writes a pair the page draws nothing for.
    /// </remarks>
    [Fact]
    public void TiedSlash_TiesSlashToSlash_AndNeverToAPitch()
    {
        var doc = Export("""
            octave absolute
            time 4/4
            part m { clef treble }
            section A { m { /4 /4 /8~ /8 /4 | /2 /2~ | 4 /2 | /4 /4 /4 /8~ | /8 /2. | c''2~ /2 | } }
            form { A }
            score { staff m }
            """);
        var notes = doc.Descendants("note").ToList();
        Assert.Equal(17, notes.Count);
        var starts = notes.Where(n => n.Elements("tie").Any(t => (string?)t.Attribute("type") == "start")).ToList();
        var stops = notes.Where(n => n.Elements("tie").Any(t => (string?)t.Attribute("type") == "stop")).ToList();
        Assert.Equal(3, starts.Count);
        Assert.Equal(3, stops.Count);
        // Every tied head is a slash, and each stop is the note right after its start.
        Assert.All(starts.Concat(stops), n => Assert.Equal("slash", n.Element("notehead")?.Value));
        foreach (var start in starts)
            Assert.Contains(notes[notes.IndexOf(start) + 1], stops);
        // The pitched c' before a slash: no start survives, and the slash after it no stop.
        var c = notes.Single(n => n.Element("pitch") != null);
        Assert.Empty(c.Elements("tie"));
    }

    [Fact]
    public void StructureOrder_EmitsSectionsInStructureOrderWithReplay()
    {
        // The structure gives the played ORDER; a replayed section reappears.
        // (Previously the export dumped sections in declaration order, so 'A B A'
        // collapsed to just A, B.)
        var doc = Export("""
            octave absolute
            part m { clef treble }
            section A { m { c''4 d'' e'' f'' | } }
            section B { m { g''4 a'' b'' c''' | } }
            form { A B A }
            score { staff m }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(3, measures.Count);   // A, B, A — not 2
        string First(XElement m) => m.Descendants("note").First(n => n.Element("pitch") != null)
            .Element("pitch")!.Element("step")!.Value;
        Assert.Equal(new[] { "C", "G", "C" }, measures.Select(First));
    }

    [Fact]
    public void StructureRepeat_BracketsSpanWithForwardAndBackwardBarlines()
    {
        var doc = Export("""
            octave absolute
            part m { clef treble }
            section A { m { c''4 d'' e'' f'' | } }
            section B { m { g''4 a'' b'' c''' | d'''4 c''' b'' a'' | } }
            form { A |: B :| }
            score { staff m }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(3, measures.Count);   // A(1) + B(2)
        bool HasRepeat(XElement m, string loc, string dir) =>
            m.Elements("barline").Any(bl => bl.Attribute("location")?.Value == loc
                && bl.Element("repeat")?.Attribute("direction")?.Value == dir);
        Assert.True(HasRepeat(measures[1], "left", "forward"));    // B opens the repeat
        Assert.True(HasRepeat(measures[2], "right", "backward"));  // B closes it
        Assert.False(HasRepeat(measures[0], "left", "forward"));   // A is outside the repeat
    }

    [Fact]
    public void FiguredBass_ExportsFigureNumberWithAccidental()
    {
        var doc = Export("""
            octave absolute
            part m { clef treble }
            section A { m { c''4@figuredBass(#6) d'' e'' f'' | } }
            form { A }
            score { staff m }
            """);
        var figs = doc.Descendants("figured-bass").ToList();
        Assert.Single(figs);
        var figure = figs[0].Element("figure")!;
        Assert.Equal("6", figure.Element("figure-number")!.Value);
        Assert.Equal("sharp", figure.Element("suffix")!.Value);
    }

    [Fact]
    public void Tuplet_EmitsTupletBracketNotations()
    {
        var doc = Export("""
            octave absolute
            time 4/4
            part m { clef treble }
            section A { m { tuplet 3/2 { c''8 d'' e'' } r4 c''2 | } }
            form { A }
            score { staff m }
            """);
        var tuplets = doc.Descendants("tuplet").ToList();
        Assert.Equal(2, tuplets.Count);
        Assert.Equal("start", tuplets[0].Attribute("type")!.Value);
        Assert.Equal("stop", tuplets[1].Attribute("type")!.Value);
        // The bracket lives in <notations>; the duration math <time-modification> stays.
        Assert.All(tuplets, t => Assert.Equal("notations", t.Parent!.Name.LocalName));
        Assert.Equal(3, doc.Descendants("time-modification").Count());
    }

    [Fact]
    public void LeadingRepeatBar_DoesNotEmitEmptyMeasure()
    {
        var doc = Export("""
            octave absolute
            time 4/4
            part m { clef treble }
            section A { m { |: c''4 d'' e'' f'' | g'' a'' b'' c''' :| } }
            form { A }
            score { staff m }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(2, measures.Count);   // NOT 3 — no spurious empty leading measure
        Assert.True(measures[0].Elements("barline").Any(b =>
            b.Element("repeat")?.Attribute("direction")?.Value == "forward"));
        Assert.Equal(4, measures[0].Elements("note").Count());   // the notes land in measure 1
    }

    [Fact]
    public void Volta_EmitsEndingBrackets()
    {
        var doc = Export("""
            octave absolute
            time 4/4
            part m { clef treble }
            section A { m { c''4 d'' e'' f'' | } }
            section D { m { g''4 a'' b'' c''' | } }
            section O { m { e''4 f'' g'' a'' | } }
            form { |: A [1. D] :| [2. O] }
            score { staff m }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(3, measures.Count);   // A, 1st ending D, 2nd ending O

        bool HasEnding(XElement m, string num, string type) =>
            m.Elements("barline").Elements("ending").Any(e =>
                e.Attribute("number")?.Value == num && e.Attribute("type")?.Value == type);
        bool HasRepeat(XElement m, string dir) =>
            m.Elements("barline").Elements("repeat").Any(r => r.Attribute("direction")?.Value == dir);

        Assert.True(HasRepeat(measures[0], "forward"));        // A opens the repeat
        Assert.True(HasEnding(measures[1], "1", "start"));     // 1st ending brackets
        Assert.True(HasEnding(measures[1], "1", "stop"));
        Assert.True(HasRepeat(measures[1], "backward"));       // :| caps the 1st ending
        Assert.True(HasEnding(measures[2], "2", "start"));     // 2nd ending
        // `[2. O]` hooks (its `]`): "stop". `-]` would be "discontinue" (VoltaBracketShapeTests).
        Assert.True(HasEnding(measures[2], "2", "stop"));
        Assert.False(HasRepeat(measures[2], "backward"));      // 2nd ending does not repeat
    }

    [Fact]
    public void NavMarks_EmitSignsAtTargetsAndJumpWordsAtEnds()
    {
        var doc = Export("""
            octave absolute
            time 4/4
            part m { clef treble }
            section A { m { c''4 d'' e'' f'' | } }
            section B { m { g''4 a'' b'' c''' | } }
            section C { m { e''4 f'' g'' a'' | } }
            form { A segno B ds al fine C fine }
            score { staff m }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(3, measures.Count);

        // The segno SIGN opens its target section B (measure 2), not the piece.
        Assert.Single(doc.Descendants("segno"));
        Assert.Single(measures[1].Descendants("segno"));
        // Jump-from words sit at the END of the section just played.
        Assert.Contains(measures[1].Descendants("words"), w => w.Value == "D.S. al Fine"); // end of B
        Assert.Contains(measures[2].Descendants("words"), w => w.Value == "Fine");         // end of C
        // …with the matching <sound> playback attributes.
        Assert.Contains(doc.Descendants("sound"), s => s.Attribute("dalsegno")?.Value == "segno");
        Assert.Contains(doc.Descendants("sound"), s => s.Attribute("fine")?.Value == "yes");
    }

    /// <summary>
    /// A form-level <c>_"text"</c> reaches MusicXML as a bare <c>&lt;words&gt;</c> on the
    /// last measure of the section just played — the position MeasureCollector already
    /// gives it, and the one the jump-from navigation marks above use.
    /// </summary>
    /// <remarks>
    /// The exporter walked past this node while the mapping existed for every one of its
    /// siblings, and the remark above WalkForm said so — but that remark said the same about
    /// nav marks and volta endings, which had both shipped. So the assertions here pin the
    /// POSITION and the absence of <c>&lt;sound&gt;</c> rather than merely that a
    /// <c>&lt;words&gt;</c> appears somewhere: "it is exported" is the claim that rotted.
    /// <para>
    /// ⚠️ <c>placement</c> is asserted as "below" against the ENGINE, not against the
    /// exporter: CustomTextEngraver's baseline is below the staff middle while
    /// MusicMarkEngraver's is above it. The first draft of both this test and the method it
    /// covers said "above", copied from the nav marks — the test agreed with the code and
    /// they were wrong together, which is the failure mode a test written after the code is
    /// prone to. The number to check a placement against lives in the engraver.
    /// </para>
    /// </remarks>
    [Fact]
    public void CustomText_EmitsWordsAtEndOfTheSectionJustPlayed()
    {
        var doc = Export("""
            octave absolute
            time 4/4
            part m { clef treble }
            section A { m { c''4 d'' e'' f'' | } }
            section B { m { g''4 a'' b'' c''' | } }
            form { A _"rit." B fine }
            score { staff m }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(2, measures.Count);

        // END of the section just played — measure 1 (A), not the start of B.
        var words = doc.Descendants("words").Where(w => w.Value == "rit.").ToList();
        Assert.Single(words);
        Assert.Contains(measures[0].Descendants("words"), w => w.Value == "rit.");
        Assert.DoesNotContain(measures[1].Descendants("words"), w => w.Value == "rit.");

        // BELOW the staff — CustomTextEngraver's baseline (2.0 - 5.5 Y-up from the staff
        // middle) is under it. The Fine in the same form is a nav mark, whose engraver puts
        // it at 2.0 - (-2.0), over the staff: one document, the two sides opposed, so a later
        // edit cannot quietly collapse them onto one value.
        var dir = words[0].Ancestors("direction").Single();
        var fine = doc.Descendants("words").Single(w => w.Value == "Fine")
                      .Ancestors("direction").Single();
        Assert.Equal("below", dir.Attribute("placement")?.Value);
        Assert.Equal("above", fine.Attribute("placement")?.Value);

        // Free text carries no playback meaning: the <direction> holding it has no <sound>
        // — while Fine, which does, keeps its own.
        Assert.Empty(dir.Elements("sound"));
        Assert.NotEmpty(fine.Elements("sound"));
    }

    /// <summary>
    /// <c>R1*N</c> is N measures — <c>&lt;multiple-rest&gt;N</c> on the first, a whole-measure
    /// rest in each — and the rest's post-events reach the document; a spacer is a rest that
    /// is not printed. Until 2026-09-29 (HANDOFF §1.1 第662 ⑷) the exporter wrote ONE bar for
    /// the N (a 17-bar part came out 13), read only the chord family of a rest's post-events
    /// (the fermata and the dynamic were dropped), and wrote <c>s</c> as a rest every other
    /// program draws.
    /// </summary>
    /// <remarks>
    /// MusicXML 4.0: measure-style/multiple-rest (attributes), rest@measure="yes",
    /// note@print-object. Poisons (RULES §5.4): write one bar per <c>R1*N</c> and the measure
    /// count and the multiple-rest go red; skip ProcessArticulations on the rest and the
    /// dynamic and the fermata go red; drop PrintObject and the spacer's attribute goes red.
    /// </remarks>
    [Fact]
    public void MultiMeasureRest_WritesEveryBar_WithItsPostEvents_AndASpacerIsNotPrinted()
    {
        var doc = Export("""
            octave absolute
            part m { clef treble }
            section A { m { c''1 | R1*3@p@fermata | s2 d''2 | r1 | } }
            form { A }
            score { staff m }
            """);
        var measures = doc.Descendants("measure").ToList();
        Assert.Equal(6, measures.Count);

        // The run: its count on the first bar's attributes, a whole-measure rest in each.
        Assert.Equal("3", measures[1].Descendants("multiple-rest").Single().Value);
        Assert.Empty(doc.Descendants("multiple-rest").Skip(1));
        for (int i = 1; i <= 3; i++)
        {
            var rest = Assert.Single(measures[i].Elements("note"));
            Assert.Equal("yes", rest.Element("rest")!.Attribute("measure")?.Value);
            Assert.Equal("96", rest.Element("duration")!.Value);
        }

        // The dynamic at the run's first bar, the fermata on its rest — once each.
        var p = Assert.Single(doc.Descendants("p"));
        Assert.Same(measures[1], p.Ancestors("measure").Single());
        var fermata = Assert.Single(doc.Descendants("fermata"));
        Assert.Same(measures[1], fermata.Ancestors("measure").Single());

        // The spacer holds its half bar and prints nothing; the plain rest after it prints.
        var spacer = measures[4].Elements("note").First();
        Assert.NotNull(spacer.Element("rest"));
        Assert.Equal("no", spacer.Attribute("print-object")?.Value);
        Assert.Null(spacer.Element("rest")!.Attribute("measure"));
        var plain = Assert.Single(measures[5].Elements("note"));
        Assert.Null(plain.Attribute("print-object"));
        Assert.Null(plain.Element("rest")!.Attribute("measure"));
    }

    [Fact]
    public void PercentRepeat_ExportsMeasureRepeatSign()
    {
        // A one-measure percent body exports the SIGN: repeated measures keep
        // their REAL notes under measure-style measure-repeat (hidden behind
        // the % by importers, full bars for strict ones).
        var doc = Export("""
            part m { clef treble }
            section A { m { c''4 d' e' f' | % } }
            form { A }
            score { staff m }
            """);
        Assert.Equal(2, doc.Descendants("measure").Count());
        Assert.Equal(8, doc.Descendants("note").Count());
        Assert.Single(doc.Descendants("measure-repeat")
            .Where(m => (string?)m.Attribute("type") == "start"));
    }

    [Fact]
    public void DrumNotes_SerializeUnpitchedWithNotehead()
    {
        var doc = Export("""
            part kit { clef percussion }
            section A { kit { bd4 sn hh hh | } }
            form { A }
            score { staff kit }
            """);
        Assert.Equal(4, doc.Descendants("unpitched").Count());
        Assert.Equal("percussion", doc.Descendants("clef").First().Element("sign")!.Value);
        // hh carries the cross head; bd/sn have none.
        Assert.Equal(2, doc.Descendants("notehead").Count(n => n.Value == "x"));
    }

    [Fact]
    public void DirectionFamily_ExportsWedgePedalOttavaRepeatHarmony()
    {
        var doc = Export("""
            octave absolute
            part pno { clef treble }
            section A { pno {
              |: c''4@sustain@chord(Dm7) d''@cresc e'' f''@!sustain | g''1@f :|
              a''4@8va b'' a''@!8va g'' | c''1@chord(G7/B) |
            } }
            form { A }
            score { staff pno }
            """);
        Assert.Single(doc.Descendants("repeat").Where(r => (string?)r.Attribute("direction") == "forward"));
        Assert.Single(doc.Descendants("repeat").Where(r => (string?)r.Attribute("direction") == "backward"));
        Assert.Single(doc.Descendants("wedge").Where(w => (string?)w.Attribute("type") == "crescendo"));
        Assert.Single(doc.Descendants("wedge").Where(w => (string?)w.Attribute("type") == "stop"));
        Assert.Single(doc.Descendants("pedal").Where(p => (string?)p.Attribute("type") == "start"));
        Assert.Single(doc.Descendants("pedal").Where(p => (string?)p.Attribute("type") == "stop"));
        Assert.Single(doc.Descendants("octave-shift").Where(o => (string?)o.Attribute("type") == "down"));
        Assert.Single(doc.Descendants("octave-shift").Where(o => (string?)o.Attribute("type") == "stop"));
        var kinds = doc.Descendants("harmony").Select(h => h.Element("kind")!.Value).ToList();
        Assert.Equal(new[] { "minor-seventh", "dominant" }, kinds);
        Assert.Equal("B", doc.Descendants("bass-step").Single().Value);
    }

    /// <summary>An <c>@sustain</c> while the pedal is down is a change: <c>&lt;pedal type="change"&gt;</c>
    /// where the pedal draws a line, the stop and the start where it is the signs alone (MusicXML's
    /// change is for lines). It was a second start with no stop before it (evaluation 5, 2026-11-22).
    /// The part's pedal is its own: another part's down pedal changes nothing, across sections too.</summary>
    [Theory]
    [InlineData("", "start change stop")]
    [InlineData(" pedal mixed", "start change stop")]
    [InlineData(" pedal text", "start stop start stop")]
    public void ASustainWhileThePedalIsDown_IsAChange(string style, string expected)
    {
        var doc = Export($$"""
            octave absolute
            part lh { clef bass{{style}} }
            part rh { clef treble }
            section A { lh { d,2@sustain a,,2 | } rh { d'2@sustain e'2@!sustain | } }
            section B { lh { a,,2@sustain d,2@!sustain | } rh { f'2@sustain g'2@!sustain | } }
            form { A B }
            score { staff rh  staff lh }
            """);
        string Pedals(string id) => string.Join(" ", doc.Descendants("part").Single(p => (string?)p.Attribute("id") == id)
            .Descendants("pedal").Select(p => (string?)p.Attribute("type")));
        // The parts in the score's order: rh, then lh.
        var ids = doc.Descendants("part").Select(p => (string)p.Attribute("id")!).ToList();
        Assert.Equal("start stop start stop", Pedals(ids[0]));
        Assert.Equal(expected, Pedals(ids[1]));
    }

    /// <summary>
    /// A direction stands at ITS note (HANDOFF §1.1 第662 ⑹, 2026-09-29): the measure writes
    /// its directions at its head with an &lt;offset&gt; in divisions, so <c>c4 d@cresc</c>
    /// opens the wedge on beat 2, not beat 1; a dynamic on a bar's last note stays in that bar;
    /// the una corda is written (as words, MusicXML having no pedal type for it — 第662 ⑴) and
    /// a quindicesima is an octave line of size 15, on its stop too.
    /// </summary>
    [Fact]
    public void Directions_StandAtTheirNotes_UnaCordaAndQuindicesimaAreWritten()
    {
        var doc = Export("""
            octave absolute
            part pno { clef treble }
            section A { pno {
              c''4 d''@cresc e'' f''@f | c''4@unaCorda d'' e'' f''@treCorde | c''4@15ma d'' e'' f''@!15ma | c''1@p |
            } }
            form { A }
            score { staff pno }
            """);
        int OffsetOf(XElement directionType)
            => (int?)directionType.Parent!.Element("offset") ?? 0;
        var measures = doc.Descendants("measure").ToList();
        // Bar 1: the wedge on beat 2 (24 divisions a quarter), the f on beat 4 — in bar 1.
        var wedge = measures[0].Descendants("wedge").Single(w => (string?)w.Attribute("type") == "crescendo");
        Assert.Equal(24, OffsetOf(wedge.Parent!));
        var f = measures[0].Descendants("dynamics").Single();
        Assert.Equal(72, OffsetOf(f.Parent!));
        Assert.Equal(72, OffsetOf(measures[0].Descendants("wedge").Single(w => (string?)w.Attribute("type") == "stop").Parent!));
        // Bar 2: una corda at the head, tre corde on beat 4; no pedal element.
        var words = measures[1].Descendants("words").ToList();
        Assert.Equal(new[] { "una corda", "tre corde" }, words.Select(w => w.Value));
        Assert.Equal(new[] { 0, 72 }, words.Select(w => OffsetOf(w.Parent!)));
        Assert.Empty(measures[1].Descendants("pedal"));
        // Bar 3: the quindicesima, size 15 on the start and on the stop.
        var shifts = measures[2].Descendants("octave-shift").ToList();
        Assert.Equal(new[] { "down", "stop" }, shifts.Select(s => (string?)s.Attribute("type")));
        Assert.All(shifts, s => Assert.Equal("15", (string?)s.Attribute("size")));
        // Bar 4: a dynamic on the part's last note is written (it was held for a next note that never came).
        Assert.Single(measures[3].Descendants("dynamics"));
        // Every direction precedes the bar's notes in the stream; the offset says where it stands.
        Assert.True(measures[0].Elements("direction").Any() && measures[0].Elements().TakeWhile(e => e.Name != "note").Any(e => e.Name == "direction"));
    }

    /// <summary>
    /// Free text and a rehearsal mark ON A NOTE reach MusicXML (HANDOFF §1.1 第672's hole,
    /// 2026-09-29 — both fell through the one-word direction table and were dropped):
    /// <c>@text("…")</c> is a <c>&lt;words&gt;</c> direction at the note's offset, below unless
    /// <c>.up</c>; <c>@mark("…")</c> a <c>&lt;rehearsal&gt;</c>, above; a text on a
    /// multi-measure rest stands on the run's first bar.
    /// </summary>
    [Fact]
    public void TextAndRehearsalMark_OnANote_AreDirections()
    {
        var doc = Export("""
            octave absolute
            part pno { clef treble }
            section A { pno {
              c''4@text("dolce") d'' e''@text("sub.").up f'' | R1*2@text("tacet") | g''1@mark("C") |
            } }
            form { A }
            score { staff pno }
            """);
        int OffsetOf(XElement directionType)
            => (int?)directionType.Parent!.Element("offset") ?? 0;
        string PlacementOf(XElement directionType)
            => (string?)directionType.Parent!.Attribute("placement") ?? "";
        var measures = doc.Descendants("measure").ToList();

        var bar1 = measures[0].Descendants("words").ToList();
        Assert.Equal(new[] { "dolce", "sub." }, bar1.Select(w => w.Value));
        Assert.Equal(new[] { 0, 48 }, bar1.Select(w => OffsetOf(w.Parent!)));
        Assert.Equal(new[] { "below", "above" }, bar1.Select(w => PlacementOf(w.Parent!)));

        // The multi-measure rest: the text on its first bar, at its head; nothing on the second.
        var tacet = Assert.Single(measures[1].Descendants("words"));
        Assert.Equal("tacet", tacet.Value);
        Assert.Equal(0, OffsetOf(tacet.Parent!));
        Assert.Empty(measures[2].Descendants("words"));

        var mark = Assert.Single(measures[3].Descendants("rehearsal"));
        Assert.Equal("C", mark.Value);
        Assert.Equal("above", PlacementOf(mark.Parent!));
        Assert.Empty(doc.Descendants("words").Where(w => w.Value == "C"));
    }

    [Fact]
    public void LyricElision_SplitsInsideOneLyric()
    {
        var doc = Export("""
            part v { clef treble }
            section A {
              v { c''4 d' | }
              lyrics words { glo ri~a | }
            }
            form { A }
            score { staff v  lyrics words }
            """);
        var lyric = doc.Descendants("lyric")
            .First(l => l.Elements("elision").Any());
        Assert.Equal(new[] { "ri", "a" }, lyric.Elements("text").Select(t => t.Value));
    }

    private static string PhraseBook(string phrases, string music)
        => "octave absolute\npart m { clef treble }\n" + phrases
           + "\nsection A { m {\n" + music + "\n} }\n"
           + "form { A }\nscore { staff m }\n";

    private static string[] GraceNotes(string book)
        => Export(book).Descendants("note")
            .Where(n => n.Element("grace") != null)
            .Select(n => n.Element("pitch")!.Element("step")!.Value
                         + n.Element("pitch")!.Element("octave")!.Value
                         + "/" + n.Element("type")!.Value)
            .ToArray();

    /// <summary>
    /// A phrase named in a <c>grace { }</c> body is EXPORTED — the same notes, in the same
    /// order, as writing them in the body.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS WALK WAS THE FOURTH READER OF ONE STATEMENT. What a grace body carries is
    /// stated once in <c>Semantics.GraceBodySupport</c>, whose remarks said "read twice";
    /// session 300 taught the page and LYS4020 that a phrase reference is a container, and
    /// <c>MusicXmlExporter.ProcessGraceNotes</c> was still walking <c>grace.Body.Items</c>
    /// itself. MEASURED 2026-08-30 (session 301, scratch/p301/ab): the book exported NO
    /// <c>&lt;grace/&gt;</c> at all where the page engraved two grace notes.
    /// ⚠️ The first assert is what makes the second one say something: two EMPTY exports are
    /// also "equal", and empty is exactly what the defect produced.
    /// </remarks>
    [Theory]
    [InlineData("phrase G { d'16 e' }", "grace { G } c'1 |", "grace { d'16 e' } c'1 |")]
    [InlineData("phrase I { d'16 e' }\nphrase O { I f'16 }",
                "grace { O } c'1 |", "grace { d'16 e' f'16 } c'1 |")]
    [InlineData("phrase G { d'16 e' }",
                "grace { c'16 G a'16 } c'1 |", "grace { c'16 d'16 e' a'16 } c'1 |")]
    public void APhraseReferenceInAGraceBody_ExportsWhatThePhraseHolds(
        string phrases, string written, string control)
    {
        Assert.NotEmpty(GraceNotes(PhraseBook("", control)));
        Assert.Equal(GraceNotes(PhraseBook("", control)),
                     GraceNotes(PhraseBook(phrases, written)));
    }

    /// <summary>
    /// A grace group keeps its OWN duration memory, opening at an eighth and threading a
    /// written value forward, and it never touches the main stream's.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE EIGHTH IS THE LAYOUT'S RULE (<c>MeasureCollector.CollectGraceNotes</c>'
    /// <c>graceDefaultDuration</c>; LilyPond has no grace-specific default at all), and this
    /// walker used to be a FOURTH answer to it: it shared the exporter's main-stream default,
    /// so <c>grace { c' } d'4</c> exported a QUARTER where the page, the MIDI and the
    /// <c>.ly</c> twin all say an eighth (MEASURED 2026-08-30, session 301). 2026-08-01 found
    /// the same question answered three ways and made the page its one home; this row is the
    /// fourth reader arriving there.
    /// <para>
    /// ⚠️ THE THIRD ASSERT IS THE ONE THAT MOVED A TRACKED BOOK. Sharing the main stream's
    /// memory meant a grace also LEAKED its value outward: <c>Fixtures/test/ossia-beams.lys</c>
    /// writes <c>d4@glissando grace { d8 } c</c> in 4/4, and the exported bar summed to 3.5
    /// quarters because the <c>c</c> inherited the grace's eighth instead of the <c>d4</c>'s
    /// quarter (MEASURED on the corpus sweep, scratch/p301/sweep.json — the only tracked book
    /// this session moved). The page and the MIDI had it right the whole time.
    /// </para>
    /// </remarks>
    [Fact]
    public void AGraceGroup_OpensAtAnEighthAndLeavesTheMainStreamAlone()
    {
        static string[] Types(string music)
            => Export(PhraseBook("", music)).Descendants("note")
                .Select(n => (n.Element("grace") != null ? "grace:" : "main:")
                             + n.Element("type")!.Value)
                .ToArray();

        // The undurated grace opens at the group's eighth, not at the main stream's quarter…
        Assert.Equal(new[] { "grace:eighth", "main:quarter" }, Types("grace { c' } d'4 |"));
        // …a written value threads to the next grace item…
        Assert.Equal(new[] { "grace:16th", "grace:16th", "main:quarter" },
            Types("grace { c'16 d' } e'4 |"));
        // …and none of it reaches the note after the grace, which is still the quarter it
        // inherits from the main stream.
        Assert.Equal(new[] { "main:quarter", "grace:16th", "main:quarter" },
            Types("c'4 grace { d'16 } e' |"));
    }

    /// <summary>Every exported pitch as step+octave, in order — RELATIVE mode, where the
    /// frame a phrase opens and the anchor it hands back are the things being watched.</summary>
    private static string[] RelativePitches(string phrases, string music)
        => Export("part m { clef treble }\n" + phrases
                  + "\nsection A { m {\n" + music + "\n} }\n"
                  + "form { A }\nscore { staff m }\n")
            .Descendants("pitch")
            .Select(p => p.Element("step")!.Value + p.Element("octave")!.Value)
            .ToArray();

    /// <summary>
    /// A phrase body is EXPORTED in a fresh relative frame inside a grace: the same
    /// reference writes the same pitches wherever the grace starts from.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS ROW EXISTS BECAUSE A POISON FOUND NOTHING. Session 301 poisoned the fresh
    /// frame in this walker (<c>h_xmlnoframe</c>, scratch/p301/poison.py) and the whole suite
    /// stayed green: the grace rows above are all written <c>octave absolute</c>, where there
    /// is no running frame for the rule to touch. A poison that turns nothing red is the
    /// report that the net is missing (RULES §5.4). The MIDI twin of this row was red on the
    /// first run, which is what said the hole was in the NET rather than in the rule.
    /// ⚠️ The second half is not decoration: "both books agree" is also what a walker that
    /// had stopped resolving relative octaves would say, so the INLINE spelling of the same
    /// two notes is asserted to DISAGREE across the same variation.
    /// </remarks>
    [Fact]
    public void APhraseInAGraceBody_IsExportedInAFreshFrame()
    {
        const string G = "phrase G { d16 e }";
        Assert.Equal(
            RelativePitches(G, "c'2 grace { G } c'2 | e'1 |")[1..3],
            RelativePitches(G, "c,,2 grace { G } c'2 | e'1 |")[1..3]);
        Assert.NotEqual(
            RelativePitches("", "c'2 grace { d16 e } c'2 | e'1 |")[1..3],
            RelativePitches("", "c,,2 grace { d16 e } c'2 | e'1 |")[1..3]);
    }

    /// <summary>
    /// A reference inside a grace hands the exported chain back at the phrase's ANCHOR — the
    /// chord rule, so the phrase's interior never leaks into the note written after it.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS ROW ALSO EXISTS BECAUSE A POISON FOUND NOTHING (<c>i_xmlnoanchor</c>), and it
    /// is a SEPARATE row from the fresh frame above for the reason §5.4 asks the red sets to
    /// differ: the two poisons name two sentences, and one test covering both would have said
    /// they were one. ⚠️ The pair is the point — equality with the main-stream reference
    /// alone would also hold for a walker that had stopped moving the frame at all, so the
    /// inline spelling is asserted to leave it somewhere ELSE (<c>grace { d16 d' }</c> ends
    /// an octave up and hands THAT over).
    /// </remarks>
    [Fact]
    public void APhraseInAGraceBody_HandsTheExportedChainBackAtItsAnchor()
    {
        const string H = "phrase H { d16 d' }";
        Assert.Equal(
            RelativePitches(H, "H c2 c2 | e'1 |")[2],
            RelativePitches(H, "grace { H } c2 c2 | e'1 |")[2]);
        Assert.NotEqual(
            RelativePitches("", "grace { d16 d' } c2 c2 | e'1 |")[2],
            RelativePitches(H, "grace { H } c2 c2 | e'1 |")[2]);
    }

    /// <summary>
    /// A tuplet in a grace body is EXPORTED — the notes, and the ratio as
    /// <c>&lt;time-modification&gt;</c>.
    /// </summary>
    /// <remarks>
    /// ⚠️ THE FIRST ASSERT IS NOT A FORMALITY. MEASURED 2026-08-30 (session 302,
    /// scratch/p302/ab) the MusicXML for this book was BYTE-IDENTICAL to the book with no
    /// grace in it: this exporter, the page and the MIDI each walked past the tuplet and lost
    /// the whole body. ⚠️ The ratio is LilyPond's, measured on its own <c>\midi</c>
    /// (scratch/p302/lp): a grace body's tuplet scales the played length by normal/actual
    /// exactly as one in the main stream does.
    /// <para>
    /// ⚠️ THE ABSENT <c>&lt;notations&gt;&lt;tuplet&gt;</c> IS ASSERTED ON PURPOSE, and it is
    /// the one narrowing this arm makes. That element asks the reading program to DRAW a
    /// bracket and a number, which are exactly the two grobs a grace column cannot hold and
    /// which <c>GraceBodyValidator</c> reports as dropped in the same book (LYS4020). Writing
    /// them here would put the two readers that place grobs into disagreement and make that
    /// warning false for one of them. ⇒ The day the page learns the bracket, this line is the
    /// one that goes red and says so.
    /// </para>
    /// </remarks>
    [Fact]
    public void ATupletInAGraceBody_ExportsItsNotesAndItsRatio()
    {
        var doc = Export("octave absolute\npart m { clef treble }\n"
                         + "section A { m {\ngrace { tuplet 3/2 { d''16 e' f' } } c'4 c'2. |\n} }\n"
                         + "form { A }\nscore { staff m }\n");

        var graces = doc.Descendants("note").Where(n => n.Element("grace") != null).ToArray();
        Assert.Equal(3, graces.Length);

        Assert.All(graces, g =>
        {
            var mod = g.Element("time-modification");
            Assert.NotNull(mod);
            Assert.Equal("3", mod!.Element("actual-notes")!.Value);
            Assert.Equal("2", mod.Element("normal-notes")!.Value);
            // The DRAWN duration is the written sixteenth: the ratio is a length, and the
            // page engraves a grace note from what was written (LilyPond 2.26.0, session
            // 301 — the three notes are byte-identical to the untupleted spelling).
            Assert.Equal("16th", g.Element("type")!.Value);
        });

    }

    /// <summary>
    /// The ratio STOPS at the grace: <c>_tupletStack</c> is shared with the main stream, so a
    /// push this walk forgot to pop would stamp <c>&lt;time-modification&gt;</c> on every note
    /// after the grace and shrink its <c>&lt;duration&gt;</c> — the rest of the part, silently
    /// wrong, with the grace itself still exporting correctly.
    /// </summary>
    /// <remarks>
    /// ⚠️ IT IS A ROW OF ITS OWN, not an assert on the one above, for the reason §5.4 asks
    /// the red sets to differ: the push and the pop are two sentences, and a poison on either
    /// would have reddened one test name and said they were one.
    /// </remarks>
    [Fact]
    public void ATupletInAGraceBody_DoesNotLeakItsRatioIntoTheMainStream()
    {
        var doc = Export("octave absolute\npart m { clef treble }\n"
                         + "section A { m {\ngrace { tuplet 3/2 { d''16 e' f' } } c'4 c'2. |\n} }\n"
                         + "form { A }\nscore { staff m }\n");

        var plain = doc.Descendants("note").Where(n => n.Element("grace") == null).ToArray();
        Assert.Equal(2, plain.Length);
        Assert.All(plain, n => Assert.Null(n.Element("time-modification")));
        Assert.Equal(new[] { "24", "72" }, plain.Select(n => n.Element("duration")!.Value));
    }

    /// <summary>
    /// …and it claims no BRACKET. <c>&lt;notations&gt;&lt;tuplet&gt;</c> asks the reading
    /// program to draw a bracket and a number, and those are exactly the two grobs a grace
    /// column cannot hold — <c>GraceBodyValidator</c> reports them as dropped (LYS4020) in
    /// this very book. Writing them here would put the two readers that place grobs into
    /// disagreement and make that warning false for one of them.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS ROW IS MEANT TO GO RED THE DAY THE PAGE LEARNS THE BRACKET, and to name itself
    /// as the line to change — the way <c>GraceBodyValidatorTests</c>'s theory row for the
    /// tuplet did on 2026-08-30. The main stream's tuplet arm already has the spelling to
    /// reuse.
    /// </remarks>
    [Fact]
    public void ATupletInAGraceBody_ClaimsNoBracketThePageDoesNotDraw()
    {
        var doc = Export("octave absolute\npart m { clef treble }\n"
                         + "section A { m {\ngrace { tuplet 3/2 { d''16 e' f' } } c'4 c'2. |\n} }\n"
                         + "form { A }\nscore { staff m }\n");

        var graces = doc.Descendants("note").Where(n => n.Element("grace") != null).ToArray();
        Assert.Equal(3, graces.Length);
        Assert.Empty(graces.SelectMany(g => g.Descendants("tuplet")));
    }

    /// <summary>The same body with no tuplet round it carries no
    /// <c>&lt;time-modification&gt;</c> — the control that fixes what the row above measures.
    /// </summary>
    [Fact]
    public void AGraceBodyWithoutATuplet_CarriesNoTimeModification()
    {
        var doc = Export("octave absolute\npart m { clef treble }\n"
                         + "section A { m {\ngrace { d''16 e' f' } c'4 c'2. |\n} }\n"
                         + "form { A }\nscore { staff m }\n");

        var graces = doc.Descendants("note").Where(n => n.Element("grace") != null).ToArray();
        Assert.Equal(3, graces.Length);
        Assert.All(graces, g => Assert.Null(g.Element("time-modification")));
    }

    /// <summary>The <c>&lt;notations&gt;</c> of the notes of <paramref name="music"/>, grace or
    /// full-size, one string a note ("" for a note with none).</summary>
    private static string[] Notations(string music, bool grace)
        => Export(PhraseBook("", music)).Descendants("note")
            .Where(n => (n.Element("grace") != null) == grace)
            .Select(n => n.Element("notations")?.ToString(SaveOptions.DisableFormatting) ?? "")
            .ToArray();

    /// <summary>
    /// A grace note's scripts are EXPORTED, as a full-size note's are: the stem-side
    /// articulations, the fermata, the ornaments, the bowing marks, the thumb — what the page
    /// draws on a grace column (<c>GraceBodySupport.IsCarriedScript</c> / <c>IsCarriedThumb</c>).
    /// Until 2026-11-14 (session 1232) the grace <c>&lt;note&gt;</c> carried the four jazz
    /// gestures and nothing else, on a page that draws every one of these.
    /// </summary>
    /// <remarks>
    /// The grace note is asked for the SAME <c>&lt;notations&gt;</c> the full-size note with the
    /// same mark writes: the marks go through one reader (<c>ProcessArticulations</c>), so the
    /// two cannot be spelled apart.
    /// </remarks>
    [Theory]
    [InlineData("@staccato", "staccato")]
    [InlineData("@staccatissimo", "staccatissimo")]
    [InlineData("@accent", "accent")]
    [InlineData("@marcato", "strong-accent")]
    [InlineData("@tenuto", "tenuto")]
    [InlineData("@portato", "detached-legato")]
    [InlineData("@fermata", "fermata")]
    [InlineData("@trill", "trill-mark")]
    [InlineData("@mordent", "mordent")]
    [InlineData("@prall", "inverted-mordent")]
    [InlineData("@turn", "turn")]
    [InlineData("@upBow", "up-bow")]
    [InlineData("@downBow", "down-bow")]
    [InlineData("@thumb", "thumb-position")]
    [InlineData("@bend(full)", "bend")]
    [InlineData("@staccato@fermata@trill", "trill-mark")]
    public void AGraceNotesScript_IsExportedAsAFullSizeNotesIs(string marks, string element)
    {
        string onAGrace = Assert.Single(Notations($"grace {{ d''16{marks} }} e''4 f'' g'' a'' |", grace: true));
        Assert.Contains("<" + element, onAGrace);
        // The full-size note with the same marks writes the same <notations>.
        Assert.Equal(Notations($"d''4{marks} e''4 f'' g'' |", grace: false)[0], onAGrace);
        // The control: the main note after the grace carries none of it.
        Assert.All(Notations($"grace {{ d''16{marks} }} e''4 f'' g'' a'' |", grace: false), n => Assert.Equal("", n));
    }

    /// <summary>A grace CHORD's script is written on its first member, a member's own on that
    /// member, a grace rest's fermata on the rest — as the page draws each.</summary>
    [Fact]
    public void AGraceChordsScripts_AreExportedOnTheNoteThatCarriesThem()
    {
        var chord = Notations("grace { <d'' f''>16@staccato } e''4 f'' g'' a'' |", grace: true);
        Assert.Contains("<staccato", chord[0]);
        Assert.Equal("", chord[1]);

        var member = Notations("grace { <d'' f''@accent>16 } e''4 f'' g'' a'' |", grace: true);
        Assert.Equal("", member[0]);
        Assert.Contains("<accent", member[1]);

        var rest = Notations("grace { r16@fermata d''16 } e''4 f'' g'' a'' |", grace: true);
        Assert.Contains("<fermata", rest[0]);
        Assert.Equal("", rest[1]);
    }

    /// <summary>
    /// …and a mark the page DROPS on a grace note stays unexported: <c>@trill(sharp)</c>, the
    /// ornament with its accidental, is not engraved in grace time (LYS4020 says so in this very
    /// book), so the grace <c>&lt;note&gt;</c> claims no ornament — while the full-size note with
    /// the same mark writes it.
    /// </summary>
    /// <remarks>
    /// ⚠️ THIS ROW IS MEANT TO GO RED THE DAY THE PAGE LEARNS THE MARK in grace time, as the
    /// tuplet bracket's row above is.
    /// </remarks>
    [Fact]
    public void AMarkThePageDropsOnAGraceNote_StaysUnexported()
    {
        string book = PhraseBook("", "grace { d''16@trill(sharp) } e''4 f'' g'' a'' |");
        var tree = SyntaxTree.Parse(book);
        Assert.Contains(LilySharp.Core.Semantics.SemanticValidation.Run(tree),
            d => d.Code == DiagnosticCodes.UnengravedGraceContent);

        Assert.Equal("", Assert.Single(Notations("grace { d''16@trill(sharp) } e''4 f'' g'' a'' |", grace: true)));
        // The control: on a full-size note the same mark is its ornament and accidental-mark.
        string fullSize = Notations("d''4@trill(sharp) e''4 f'' g'' |", grace: false)[0];
        Assert.Contains("<trill-mark", fullSize);
        Assert.Contains("<accidental-mark", fullSize);
    }

    /// <summary>What a bar says beside its pitches and lengths, in document order: each
    /// <c>&lt;direction&gt;</c> (its type, and its offset where it has one) and, for each note,
    /// its <c>&lt;notations&gt;</c>, <c>&lt;notehead&gt;</c> and ties. A grace note reads as any
    /// note, so a grace's bar can be held against the same marks on a full-size note.</summary>
    private static string Marks(string music)
    {
        var parts = new List<string>();
        foreach (var e in Export(PhraseBook("", music)).Descendants("measure").First().Elements())
        {
            if (e.Name.LocalName == "direction" && e.Element("direction-type")!.Element("rehearsal") == null)
                parts.Add("DIR " + string.Concat(e.Element("direction-type")!.Elements().Select(x => x.ToString(SaveOptions.DisableFormatting)))
                    + (e.Element("offset") is { } offset ? " +" + offset.Value : ""));
            else if (e.Name.LocalName == "note")
                parts.Add("NOTE " + (e.Element("notations")?.ToString(SaveOptions.DisableFormatting) ?? "")
                    + (e.Element("notehead")?.ToString(SaveOptions.DisableFormatting) ?? "")
                    + string.Concat(e.Elements("tie").Select(t => " tie-" + t.Attribute("type")!.Value)));
        }
        return string.Join("\n", parts);
    }

    /// <summary>
    /// The OTHER marks the page draws off a grace column are exported as a full-size note's are:
    /// the dynamic level and the hairpin's start, the text, a pedal and an ottava that start on
    /// the grace, the fingering, the tab letters, the half-ties, the head marks, the breathing
    /// sign and the glissando (<c>GraceBodySupport.IsCarried…</c>). Until session 1235 a grace
    /// <c>&lt;note&gt;</c> wrote none of them — and a span STARTED on a grace left its stop alone
    /// in the file (<c>&lt;pedal type="stop"/&gt;</c> with no start).
    /// </summary>
    /// <remarks>
    /// The grace's bar is held against the bar that writes the same marks on a full-size note
    /// where the grace stood: the same <c>&lt;direction&gt;</c>s in the same order before the
    /// note, the same <c>&lt;notations&gt;</c> on it, and the span's end on the same note after
    /// it. The marks go through one reader (<c>ProcessArticulations</c>).
    /// </remarks>
    [Theory]
    [InlineData("@f", "", "<f")]
    [InlineData("@sfz", "", "<sfz")]
    [InlineData("@cresc", "@!cresc", "<wedge type=\"crescendo\"")]
    [InlineData("@text(\"dolce\")", "", "dolce")]
    [InlineData("@sustain", "@!sustain", "<pedal type=\"start\"")]
    [InlineData("@8va", "@!8va", "<octave-shift type=\"down\"")]
    // The text spanner and the trill spanner, written on any note since session 1236.
    [InlineData("@rit", "@!rit", "rit.</words>")]
    [InlineData("@textSpan(\"poco rit.\")", "@!textSpan", "poco rit.")]
    [InlineData("@trillSpan", "@!trillSpan", "<wavy-line type=\"start\"")]
    [InlineData("@finger(2)", "", "<fingering>2")]
    [InlineData("@tap", "", "<tap")]
    [InlineData("@laissezVibrer", "", "let-ring")]
    [InlineData("@repeatTie", "", "tie-stop")]
    [InlineData("@dead", "", "<notehead>x")]
    [InlineData("@notehead(cross)", "", "<notehead>x")]
    [InlineData("@parenthesize", "", "parentheses=\"yes\"")]
    [InlineData("@breath", "", "<breath-mark")]
    [InlineData("@caesura", "", "<caesura")]
    [InlineData("@glissando", "", "<glissando type=\"start\"")]
    [InlineData("@f@finger(1)@staccato", "", "<staccato")]
    public void AGraceNotesOtherMarks_AreExportedAsAFullSizeNotesAre(string marks, string end, string says)
    {
        // The grace takes no time: the bar after it is the full-size bar after its first note.
        string onAGrace = Marks($"grace {{ d''16{marks} }} e''4 f''{end} g'' a'' |");
        string fullSize = Marks($"d''4{marks} e''4 f''{end} g'' a''4 |");
        Assert.Contains(says, onAGrace);
        // The span's end stands a quarter later in the full-size bar (its first note takes one).
        Assert.Equal(System.Text.RegularExpressions.Regex.Replace(fullSize, @" \+\d+", ""),
            System.Text.RegularExpressions.Regex.Replace(onAGrace, @" \+\d+", ""));
    }

    /// <summary>A glissando INTO a grace note ends on the grace, as the page draws it; its stop
    /// went past the grace to the main note.</summary>
    [Fact]
    public void AGlissandoIntoAGraceNote_EndsOnIt()
    {
        var notes = Export(PhraseBook("", "c''4@glissando grace { d''16 } e''4 f'' g'' |")).Descendants("note").ToList();
        Assert.NotNull(notes[1].Element("grace"));
        Assert.Contains("<glissando type=\"stop\"", notes[1].ToString(SaveOptions.DisableFormatting));
        Assert.DoesNotContain("<glissando", notes[2].ToString(SaveOptions.DisableFormatting));
    }

    /// <summary>A grace CHORD's level stands before its members and its fingering on the first.</summary>
    [Fact]
    public void AGraceChordsDirections_StandBeforeItsMembers()
    {
        string[] lines = Marks("grace { <d'' f''>16@f@finger(1) } e''4 f'' g'' a'' |").Split('\n');
        Assert.StartsWith("DIR <dynamics", lines[0]);
        Assert.Contains("<fingering>1", lines[1]);
        Assert.Equal("NOTE ", lines[2]);
    }

    /// <summary>A grace chord's arpeggio is on every member, with its arrow; its bracket is the
    /// two ends. Until session 1236 the page drew both and the file had neither.</summary>
    [Fact]
    public void AGraceChordsArpeggio_IsWrittenAsAFullSizeChordsIs()
    {
        var wavy = Export(PhraseBook("", "grace { <d'' f''>16@arpeggio } e''4 f'' g'' a'' |")).Descendants("note").Take(2).ToList();
        Assert.All(wavy, n => Assert.Single(n.Descendants("arpeggiate")));
        var arrowed = Export(PhraseBook("", "grace { <d'' f''>16@arpeggio(down) } e''4 f'' g'' a'' |")).Descendants("arpeggiate").ToList();
        Assert.Equal(["down", "down"], arrowed.Select(a => (string?)a.Attribute("direction")));
        var bracket = Export(PhraseBook("", "grace { <d'' f''>16@arpeggio(bracket) } e''4 f'' g'' a'' |")).Descendants("non-arpeggiate").ToList();
        Assert.Equal(["bottom", "top"], bracket.Select(a => (string?)a.Attribute("type")));
    }

    /// <summary>A grace chord's head marks — a member's own, or the chord's on every member —
    /// are each member's <c>&lt;notehead&gt;</c>, as a full-size chord's are.</summary>
    [Fact]
    public void AGraceChordsHeadMarks_AreItsMembers()
    {
        string[] Heads(string music) => Export(PhraseBook("", music)).Descendants("note").Take(2)
            .Select(n => n.Element("notehead")?.ToString(SaveOptions.DisableFormatting) ?? "").ToArray();
        Assert.Equal(["<notehead>x</notehead>", ""], Heads("grace { <d''@dead f''>16 } e''4 f'' g'' a'' |"));
        Assert.Equal(["<notehead>diamond</notehead>", "<notehead>diamond</notehead>"],
            Heads("grace { <d'' f''>16@notehead(diamond) } e''4 f'' g'' a'' |"));
        Assert.Equal(["", "<notehead parentheses=\"yes\">normal</notehead>"],
            Heads("grace { <d'' f''@parenthesize>16 } e''4 f'' g'' a'' |"));
    }

    /// <summary>What stands at a grace REST's moment is written before it, as before a grace
    /// note: the level, the words, and a span's start — whose stop stood alone in the file.</summary>
    [Theory]
    [InlineData("@f", "", "<f")]
    [InlineData("@text(\"dolce\")", "", "dolce")]
    [InlineData("@sustain", "@!sustain", "<pedal type=\"start\"")]
    [InlineData("@8va", "@!8va", "<octave-shift type=\"down\"")]
    [InlineData("@cresc", "@!cresc", "<wedge type=\"crescendo\"")]
    [InlineData("@rit", "@!rit", "rit.</words>")]
    public void AGraceRestsDirections_AreWritten(string marks, string end, string says)
        => Assert.Contains(says, Marks($"grace {{ r16{marks} }} e''4 f''{end} g'' a'' |"));

    /// <summary><c>@pluck(p)</c> is the note's <c>&lt;technical&gt;&lt;pluck&gt;</c>.</summary>
    [Fact]
    public void APluckingFinger_IsTheNotesPluck()
    {
        var doc = Export(PhraseBook("", "c''4@pluck(p) d''@pluck(i) e''@pluck(m) f''@pluck(a) |"));
        Assert.Equal(["p", "i", "m", "a"], doc.Descendants("technical").Elements("pluck").Select(p => p.Value));
        // …and it is read back.
        var (lys, _) = new LilySharp.Core.MusicXmlImport.MusicXmlImporter().Import(doc.ToString());
        Assert.Contains("d''4@pluck(i) e''4@pluck(m) f''4@pluck(a)", lys);
    }
}
