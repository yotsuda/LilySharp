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
using LilySharp.Core.Editing;
using LilySharp.Core.Midi;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Join Sections (owner's request 2026-11-17): sections declared one after another, played in a row
/// by every form, become one — the first's name, each cell's music run on — and the piece sounds
/// as it did. What the boundary reset is written out at each join; what cannot be is refused.
/// </summary>
public class SectionJoinerTests
{
    private static string Sound(string source)
        => string.Join(" ", new MidiExporter().Export(SyntaxTree.Parse(source)).Tracks.SelectMany(t => t.Notes)
            .OrderBy(n => n.StartTick).ThenBy(n => n.Pitch).Select(n => $"{n.Part}:{n.StartTick}:{n.Pitch}:{n.DurationTicks}"));

    private static string Joined(string source, params string[] names)
    {
        var r = SectionJoiner.Join(source, names);
        Assert.True(r.NewText != null, r.Error);
        Assert.Equal(Sound(source), Sound(r.NewText!));
        return r.NewText!;
    }

    [Fact]
    public void TwoSections_BecomeOne_AndTheFormPlaysIt()
    {
        const string src = """
            time 4/4
            part bass { instrument bass }
            section A {
              chords harmony { C | F | }
              bass { c4 e g e | f a c a | }
            }
            section B {
              chords harmony { G | C | }
              bass { g, b d b | c1 | }
            }
            form { A B A }
            score { chords harmony  staff bass }
            """;
        var r = SectionJoiner.Join(src, ["A", "B"]);
        Assert.Null(r.NewText);   // A plays alone at the end: B does not always follow it
        Assert.Contains("without B after it", r.Error);

        string text = Joined(src.Replace("form { A B A }", "form { A B }"), "A", "B");
        Assert.DoesNotContain("section B", text);
        Assert.True(text.Contains("form { A }"), text);
        Assert.True(text.Contains("chords harmony { C | F | G | C | }"), text);
    }

    /// <summary>Relative octaves: the later section's first pitch opened a fresh frame; joined, it
    /// runs on from the earlier one's last pitch, so it is re-marked where it would move.</summary>
    [Fact]
    public void TheRelativeFrame_IsPutBack()
    {
        const string src = """
            time 4/4
            part a { clef treble }
            section A { a { c''4 d e f | g a b c | } }
            section B { a { c'4 d e f | } }
            form { A B }
            score { staff a }
            """;
        string text = Joined(src, "A", "B");
        // (c' after the c'' that ended A: two octaves down from the c an unmarked c would be)
        Assert.True(text.Contains("g a b c | c,,4 d e f |"), text);
    }

    [Fact]
    public void AFirstNoteWithNoLength_TakesTheFourASectionOpensWith()
    {
        const string src = """
            time 4/4
            part a { clef treble }
            section A { a { c'2 d | } }
            section B { a { e f g a | } }
            form { A B }
            score { staff a }
            """;
        string text = Joined(src, "A", "B");
        // (and re-marked: after d, an e opening a fresh frame was the one below)
        Assert.True(text.Contains("c'2 d | e,4 f g a |"), text);
    }

    [Fact]
    public void APartAMiddleSectionLacks_RestsItsBars_AndAMeterChangeIsWrittenAtTheJoin()
    {
        const string src = """
            time 4/4
            part a { clef treble }
            part b { clef bass }
            section A { a { c'1 | d | } b { c1 | c | } }
            section B { time 3/4 a { e2. | } }
            section C { a { f1 | } b { f1 | } }
            form { A B C }
            score { staff a  staff b }
            """;
        string text = Joined(src, "A", "B", "C");
        Assert.True(text.Contains("R*1 |"), text);
        Assert.True(text.Contains("time 3/4"), text);
        Assert.True(text.Contains("time 4/4"), text);   // back to the score's for C
    }

    [Fact]
    public void AnOpenBarBeforeAJoin_IsRefused()
    {
        const string src = """
            time 4/4
            part a { clef treble }
            section A { a { c'1 | d4 } }
            section B { a { e1 | } }
            form { A B }
            score { staff a }
            """;
        Assert.Contains("ends inside a bar", SectionJoiner.Join(src, ["A", "B"]).Error);
    }

    [Fact]
    public void WordsAndChordsRunOn_AndThreeSectionsJoin()
    {
        const string src = """
            time 4/4
            part v { clef treble }
            section A { chords h { C | } v { c'2 d | } lyrics w { la la | } }
            section B { chords h { F | } v { e2 f | } lyrics w { lo lo | } }
            section C { chords h { G | } v { g1 | } lyrics w { lu | } }
            form { A B C }
            score { chords h  staff v  lyrics w on v }
            """;
        string text = Joined(src, "A", "B", "C");
        Assert.True(text.Contains("chords h { C | F | G | }"), text);
        Assert.True(!text.Contains("section C"), text);
    }

    // ---- sections written by part (owner's decision 2026-11-30: the preview's Join Sections, the
    // counterpart of Split Section Here, on the New Score template) ----------------------------------

    private static string Lf(string text) => text.Replace("\r\n", "\n");

    private static string Cut(string source, string section, int bars, string name)
    {
        var r = SectionCutter.Cut(source, section, bars, name);
        Assert.True(r.NewText != null, r.Error);
        return r.NewText!;
    }

    /// <summary>The New Score template as a new file has it.</summary>
    private static readonly string Template = Lf("""
        // New to Lily#? Ctrl+Space lists what you can write. On a new line type "lesson", Ctrl+Space, pick lesson-01.
        // On a note: Ctrl+Shift+Up/Down = the next note of the key, Ctrl+Shift+PageUp/PageDown = an octave (on a tempo, key or clef too).
        title "Untitled"

        tempo 100
        time 4/4
        key c major

        part melody {
          clef treble
          section A { c'4 d e f | g2 g | c d | e f }
        }

        form { A }

        mix mix1 {
          master pan 43R volume +4dB
          melody volume 0dB
        }

        score {
          mix mix1
          staff melody
        }

        """);

    [Fact]
    public void TheTemplateSplitThenJoined_IsTheFileItWas()
    {
        string cut = Cut(Template, "A", 2, "A2");
        Assert.Equal(Template
            .Replace("  section A { c'4 d e f | g2 g | c d | e f }", "  section A { c'4 d e f | g2 g | }\n  section A2 { c''2 d | e f }")
            .Replace("form { A }", "form { A A2 }"), cut);
        // (the running half note Split wrote on c'' taken back off, the octave marks it put on it too)
        Assert.Equal(Template, Joined(cut, "A", "A2"));
        // With CR LF line ends, the same.
        Assert.Equal(Template.Replace("\n", "\r\n"), Joined(Cut(Template.Replace("\n", "\r\n"), "A", 2, "A2"), "A", "A2"));
    }

    // Owner's question 2026-11-30: a later section opening with a repeat `|:` — side by side with the
    // first one's closing `|` it closed an empty bar, and the join was refused as changing the piece.
    [Theory]
    [InlineData("g2 g |", "|: c'4 d e f | g1 :|", "g2 g |:", "c'4 d e f | g1 :|", 3)]
    [InlineData("g2 g :|", "|: c'4 d e f :|", "g2 g :|:", "c'4 d e f :|", 3)]
    [InlineData("g2 g | break", "|: c'1 :|", "g2 g |: break", "c'1 :|", 3)]
    [InlineData("g2 g |", "|| c'1 |.", "g2 g ||", "c'1 |.", 3)]
    [InlineData("g2 g |", "c'1 |", "g2 g |", "c'1 |", 0)]          // nothing to merge
    [InlineData("g2 g :|", "|| c'1 |", "g2 g :|", "|| c'1 |", 0)]  // two lines that are not one: left as written
    public void TwoBarLinesWhereThePiecesMeet_AreOne(string prev, string next, string prevAfter, string nextAfter, int removed)
        => Assert.Equal((prevAfter, nextAfter, removed), SectionJoiner.MergeSeam(prev, next));

    [Fact]
    public void ALaterSectionOpeningWithARepeat_Joins_AndSoundsAsBefore()
    {
        const string byPart = """
            time 4/4
            key c major
            part melody {
              section A { c'4 d e f | g2 g | }
              section B { |: c'4 d e f | g1 :| }
            }
            form { A B }
            score { staff melody }
            """;
        // (relative octaves: B's first c', a fifth under the g before it, is marked down to sound where it did)
        string joined = Joined(Lf(byPart), "A", "B");
        Assert.True(joined.Contains("section A { c'4 d e f | g2 g |: c,4 d e f | g1 :| }"), joined);
        Assert.DoesNotContain("section B", joined);
        const string topLevel = """
            time 4/4
            key c major
            part melody { }
            section A { melody { c'4 d e f | g2 g | } }
            section B { melody { |: c'4 d e f | g1 :| } }
            form { A B }
            score { staff melody }
            """;
        Assert.Contains("melody { c'4 d e f | g2 g |: c,4 d e f | g1 :| }", Joined(Lf(topLevel), "A", "B"));
        // A repeat closing A, one opening B: `:|:`.
        string both = Joined(Lf(byPart.Replace("g2 g | }", "g2 g :| }").Replace("{ c'4 d e f | g2 g", "{ |: c'4 d e f | g2 g")), "A", "B");
        Assert.Contains("|: c'4 d e f | g2 g :|: c,4 d e f | g1 :|", both);
    }

    [Fact]
    public void TwoPartsWrittenByPart_JoinTogether_EachInItsOwnStyle()
    {
        string src = Lf("""
            time 4/4
            part upper {
              clef treble
              section A {
                c''4 d e f | g2 g |
                a4 g f e | d1 |
              }
            }
            part lower {
              clef bass
              section A { c1 | e1 | f1 | g1 | }
            }
            form { A A }
            score { staff upper  staff lower }
            """);
        string cut = Cut(src, "A", 2, "B");
        Assert.Contains("form { A B A B }", cut);
        // (a section written over lines comes back over lines; a value written on every note stays written)
        Assert.Equal(src, Joined(cut, "A", "B"));
    }

    [Fact]
    public void ChordAndLyricsTracks_AndATopLevelSection_JoinWithTheParts()
    {
        string src = Lf("""
            time 4/4
            part melody {
              clef treble
              section A { c'4 d e f | g2 g | c d | e f | }
            }
            chords harmony { section A { C | G | F | C | } }
            lyrics words { section A { la la la la | lo lo | li li | lu lu | } }
            section A { chords top { C | G | F | C | } }
            form { A }
            score { chords top  chords harmony  staff melody  lyrics words on melody }
            """);
        string cut = Cut(src, "A", 2, "A2");
        Assert.Contains("section A2 { chords top { F | C | } }", cut);
        Assert.Equal(src, Joined(cut, "A", "A2"));
    }

    [Fact]
    public void AMeterAndClefTheFirstHalfChangedTo_StatedAgain_AreTakenBackOff()
    {
        string src = Lf("""
            time 4/4
            part a {
              clef treble
              section A { c'1 | clef bass time 3/4 c,2. | e2. | g2. | }
            }
            form { A }
            score { staff a }
            """);
        string cut = Cut(src, "A", 3, "B");
        Assert.Contains("section B { time 3/4 clef bass g2. | }", cut);
        Assert.Equal(src, Joined(cut, "A", "B"));
    }

    [Fact]
    public void AChangeTheNextSectionDoesNotStateAgain_IsRefused()
    {
        string src = Lf("""
            time 4/4
            part a {
              clef treble
              section A { c'1 | clef bass c,1 | }
              section B { c'1 | }
            }
            form { A B }
            score { staff a }
            """);
        string? error = SectionJoiner.Join(src, ["A", "B"]).Error;
        Assert.NotNull(error);
        Assert.Contains("Part a's section A changes `clef bass` inside its music", error);
        // Changed back before the end: nothing runs on, and they join.
        string back = src.Replace("clef bass c,1 |", "clef bass c,1 | clef treble c'1 |");
        Assert.Contains("section A { c'1 | clef bass c,1 | clef treble c'1 | c1 | }", Joined(back, "A", "B"));
    }

    [Fact]
    public void ARunningValueTheNextSectionReliedOn_IsWritten_AndAPartWithTheFirstOnly_StaysAsItIs()
    {
        string src = Lf("""
            time 4/4
            part upper { clef treble section A { c'2 d | } section B { e f g a | } }
            part lower { clef bass section A { c1 | } }
            form { A B }
            score { staff upper  staff lower }
            """);
        string text = Joined(src, "A", "B");
        // (B's e took the 4 a section opens with; and re-marked: opening a fresh frame it was the e below d)
        Assert.True(text.Contains("part upper { clef treble section A { c'2 d | e,4 f g a | } }"), text);
        Assert.Contains("part lower { clef bass section A { c1 | } }", text);
        Assert.Contains("form { A }", text);
    }

    [Fact]
    public void APartThatSkipsASection_RestsItsBars()
    {
        string src = Lf("""
            time 4/4
            part upper { clef treble section A { c'1 | } section B { d'1 | } section C { e'1 | } }
            part lower { clef bass section A { c1 | } section C { e1 | } }
            form { A B C }
            score { staff upper  staff lower }
            """);
        string text = Joined(src, "A", "B", "C");
        Assert.Contains("part lower { clef bass section A { c1 | R*1 | e1 | } }", text);
    }

    [Fact]
    public void SectionsWrittenByPart_Refusals()
    {
        // Not one after another in the part.
        string apart = Lf("""
            time 4/4
            part a { clef treble section A { c'1 | } section C { d'1 | } section B { e'1 | } }
            form { A B C }
            score { staff a }
            """);
        Assert.Contains("does not write A, B one after another", SectionJoiner.Join(apart, ["A", "B"]).Error);
        // An open bar before the join.
        string open = Lf("""
            time 4/4
            part a { clef treble section A { c'1 | d4 } section B { e'1 | } }
            form { A B }
            score { staff a }
            """);
        Assert.Contains("Part a's section A ends inside a bar", SectionJoiner.Join(open, ["A", "B"]).Error);
        // A form playing the second alone.
        Assert.Contains("without A right before it", SectionJoiner.Join(open.Replace("d4 }", "d1 | }").Replace("form { A B }", "form { A B B }"), ["A", "B"]).Error);
        // Words missing from the first, written in the second.
        string words = Lf("""
            time 4/4
            part v { clef treble section A { c'1 | } section B { d'1 | } }
            lyrics w { section B { la | } }
            form { A B }
            score { staff v  lyrics w on v }
            """);
        Assert.Contains("Lyrics w does not write section A", SectionJoiner.Join(words, ["A", "B"]).Error);
        // A top-level section of the second name only.
        string top = Lf("""
            time 4/4
            part v { clef treble section A { c'1 | } section B { d'1 | } }
            section B { chords h { C | } }
            form { A B }
            score { chords h  staff v }
            """);
        Assert.Contains("Section B is written at the top level and A before it is not", SectionJoiner.Join(top, ["A", "B"]).Error);
    }

    [Fact]
    public void TheEditorsCaret_OnASectionWrittenInAPart_JoinsItWithTheNext()
    {
        string cut = Cut(Template, "A", 2, "A2");
        var tree = SyntaxTree.Parse(cut);
        int head = cut.IndexOf("section A {", System.StringComparison.Ordinal) + 2;
        Assert.True(SectionJoiner.OnSectionHead(tree, head));
        Assert.Equal(new[] { "A", "A2" }, SectionJoiner.SectionsAt(tree, head, head));
        Assert.Null(SectionJoiner.SectionsAt(tree, cut.IndexOf("section A2", System.StringComparison.Ordinal) + 2, cut.IndexOf("section A2", System.StringComparison.Ordinal) + 2));
    }

    /// <summary>The preview's Join Sections asks the server with the two names (lilysharp/joinSections).</summary>
    [Fact]
    public void TheServer_JoinsSectionsWrittenInAPart_ByName()
    {
        string cut = Cut(Template, "A", 2, "A2");
        var server = new LilySharp.Lsp.LilySharpLanguageServer(System.IO.Stream.Null, System.IO.Stream.Null);
        var uri = new System.Uri("file:///join-template.lys");
        server.DidOpen(new LilySharp.Lsp.Protocol.DidOpenTextDocumentParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentItem { Uri = uri, Text = cut, LanguageId = "lilysharp", Version = 1 },
        });
        var r = server.JoinSectionsAsync(new LilySharp.Lsp.JoinSectionsParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = uri }, Sections = ["A", "A2"],
        }, System.Threading.CancellationToken.None).Result;
        Assert.True(r.Success, r.Error);
        Assert.Equal(Template, r.NewText);
        Assert.Equal("Joined A + A2 into A; the forms play A where they played them in a row.", r.Plan);
    }
}
