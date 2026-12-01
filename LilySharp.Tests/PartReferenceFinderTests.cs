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
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The part-name resolver that powers the editor's "rename a part" refactor:
/// it finds a part's declaration and every reference (section-body part blocks,
/// score staff/ossia/tab targets, bare-name midi renders) while ignoring tokens
/// the compiler reads as something else (clef words, display names, chord parts).
/// </summary>
[Trait("Category", "Unit")]
public class PartReferenceFinderTests
{
    private static SyntaxNode Root(string src) => SyntaxTree.Parse(src).GetRoot();

    [Fact]
    public void FindsDeclarationSectionBlockAndStaffRender()
    {
        var root = Root("""
            part rh { clef treble }
            part lh { clef bass }
            section A {
              rh { c'4 d e f | }
              lh { c'2 g | }
            }
            form { A }
            score s {
              grandStaff { staff rh  staff lh }
            }
            """);

        // decl + section block + grand-staff render item.
        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "rh").Count);
        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "lh").Count);
        Assert.All(PartReferenceFinder.Occurrences(root, "rh"), t => Assert.Equal("rh", t.Text));
    }

    [Fact]
    public void StaffClefKeywordIsNotThePartToken()
    {
        var src = """
            part lh { clef bass }
            section A { lh { c'2 } }
            score s { staff bass lh }
            """;
        var root = Root(src);

        // Three "lh" occurrences; the `bass` clef word before the render part is
        // never one of them.
        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "lh").Count);
        Assert.Empty(PartReferenceFinder.Occurrences(root, "bass"));

        // Caret on the render's `bass` clef word resolves to no part;
        // caret on the following `lh` resolves to the part token.
        int bassInRender = src.LastIndexOf("bass");
        int lhInRender = src.LastIndexOf("lh");
        Assert.Null(PartReferenceFinder.PartNameTokenAt(root, bassInRender));
        Assert.Equal("lh", PartReferenceFinder.PartNameTokenAt(root, lhInRender)?.Text);
    }

    /// <summary>
    /// The other side of the same slot: a clef word that is ALL the render item holds is
    /// the PART name, not a clef with the name left off — the reading
    /// RenderSpecParser.ParseStaff has always had ("<c>staff bass</c> references a part
    /// literally named bass") and ParseOssia states outright ("a clef word alone is a name").
    /// </summary>
    /// <remarks>
    /// The selection took slot 1 of a one-token list and returned null, so <c>staff bass</c>
    /// reached NEITHER reader of this class: <c>SymbolReferenceValidator</c> never saw a
    /// reference, so LYS1007 could not fire and a score naming a part that does not exist
    /// engraved as a blank staff while <c>lysc check</c> answered "No errors found"; and a
    /// rename of a part that IS named <c>bass</c> rewrote the declaration and the section
    /// block while leaving this staff pointing at the old name. Both are the one omission.
    /// </remarks>
    [Fact]
    public void ALoneClefWordAfterStaffIsThePartToken()
    {
        var src = """
            part bass { clef bass }
            section A { bass { c'2 } }
            score s { staff bass }
            """;
        var root = Root(src);

        // decl + section block + staff render — the same three the sibling test counts
        // for `lh`, now for a part whose NAME is a clef word.
        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "bass").Count);
        Assert.Equal("bass", PartReferenceFinder.PartNameTokenAt(root, src.LastIndexOf("bass"))?.Text);
    }

    /// <summary>
    /// …and the <c>as lines N</c> selector is cut before the slot is read, the same cut
    /// RenderSpecParser makes. Uncut it supplied the second slot, so the clef reading won
    /// and the selector's own <c>as</c> was collected as the part — LYS1007 then said
    /// "Undefined part: 'as'", and a rename would have rewritten the selector.
    /// </summary>
    [Fact]
    public void LinesSelectorIsNotTheStaffPartToken()
    {
        var src = """
            part bass { clef bass }
            section A { bass { c'2 } }
            score s { staff bass as lines 1 }
            """;
        var root = Root(src);

        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "bass").Count);
        Assert.Empty(PartReferenceFinder.Occurrences(root, "as"));
        Assert.Null(PartReferenceFinder.PartNameTokenAt(root, src.LastIndexOf("as lines")));
    }

    [Fact]
    public void WithChordsTailIsNotRenamedAsAPart()
    {
        var src = """
            part m { clef treble }
            chords ch { C }
            section A { m { c'4 } }
            score s { staff m with chords ch }
            """;
        var root = Root(src);

        // The staff's part token is `m`; the `ch` after `with chords` is a chord
        // part in a different namespace and must not be collected as a part ref.
        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "m").Count);
        int chInRender = src.LastIndexOf("ch");
        Assert.Null(PartReferenceFinder.PartNameTokenAt(root, chInRender));
    }

    [Fact]
    public void TildeAndDisplayNameAreSkipped()
    {
        var root = Root("""
            section A { flute { c'4 } }
            score s { staff ~flute "Flöte" }
            """);

        // section block + staff render — the `~` suppressor and the "Flöte"
        // display string are not part tokens.
        var occ = PartReferenceFinder.Occurrences(root, "flute");
        Assert.Equal(2, occ.Count);
        Assert.All(occ, t => Assert.Equal("flute", t.Text));
        Assert.Empty(PartReferenceFinder.Occurrences(root, "Flöte"));
    }

    [Fact]
    public void OssiaAndTabTargetsAreCollected()
    {
        var ossia = Root("""
            section A {
              melody { c'4 d e f | }
              ossia_melody { r1 | }
            }
            form { A }
            score s { staff melody  ossia ossia_melody }
            """);
        Assert.Equal(2, PartReferenceFinder.Occurrences(ossia, "ossia_melody").Count);

        var tab = Root("""
            part bl { clef treble_8 }
            section A { bl { c4 } }
            score s { tab bl }
            """);
        Assert.Equal(3, PartReferenceFinder.Occurrences(tab, "bl").Count);
    }

    /// <summary>
    /// `tab NAME as numbers | full` — the tab STYLE selector, which
    /// RenderSpecParser.ParseTab strips before reading the part. Taking the last target
    /// token flat read `numbers` as the part: the score failed semantic validation with
    /// LYS1007 "Undefined part: 'numbers'" (the committed fixture test/tab-as-numbers.lys
    /// would not render through the CLI), and a rename would have rewritten the selector.
    /// </summary>
    [Fact]
    public void TabStyleSelectorIsNotThePartToken()
    {
        var src = """
            part m { clef treble }
            section A { m { c'4 } }
            score s { staff m  tab m as numbers }
            """;
        var root = Root(src);

        // decl + section block + staff render + tab render.
        Assert.Equal(4, PartReferenceFinder.Occurrences(root, "m").Count);
        Assert.Empty(PartReferenceFinder.Occurrences(root, "numbers"));
        Assert.Null(PartReferenceFinder.PartNameTokenAt(root, src.LastIndexOf("numbers")));
        // The tab render's own part token is the `m` before the selector.
        int mInTab = src.LastIndexOf("m as numbers");
        Assert.Equal("m", PartReferenceFinder.PartNameTokenAt(root, mInTab)?.Text);
    }

    /// <summary>
    /// Both selectors at once (`tab m as numbers with chords h as both`): the chord part
    /// `h` belongs to a different namespace and neither display word is a part.
    /// </summary>
    [Fact]
    public void TabStyleAndChordDisplaySelectorsAreBothSkipped()
    {
        var src = """
            part m { clef treble }
            chords h { C }
            section A { m { c'4 } }
            score s { tab m as numbers with chords h as both }
            """;
        var root = Root(src);

        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "m").Count);
        Assert.Empty(PartReferenceFinder.Occurrences(root, "numbers"));
        Assert.Empty(PartReferenceFinder.Occurrences(root, "both"));
        Assert.Null(PartReferenceFinder.PartNameTokenAt(root, src.LastIndexOf("h ")));
    }

    /// <summary>A tuning override keeps the part as the token after it, selector or not.</summary>
    [Fact]
    public void TabTuningOverrideIsNotThePartToken()
    {
        var src = """
            part gt { clef treble_8 }
            section A { gt { c4 } }
            score s { tab bass gt as full }
            """;
        var root = Root(src);

        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "gt").Count);
        Assert.Empty(PartReferenceFinder.Occurrences(root, "full"));
        Assert.Null(PartReferenceFinder.PartNameTokenAt(root, src.LastIndexOf("bass")));
    }

    // ── row render targets: a SEPARATE namespace, resolved separately ──

    private const string RowSheet = """
        section Main {
          chords prog { C | G | }
          lyrics words { la la | la la | }
        }
        form { Main }
        score x { chords prog as roman  lyrics words }
        """;

    /// <summary>
    /// A score's <c>chords NAME</c> / <c>lyrics NAME</c> rows are reference tokens, tagged
    /// with which track they name — and the display selector after a chord row is not one.
    /// </summary>
    [Fact]
    public void RowRenderTargetsAreCollectedAndTagged()
    {
        var rows = PartReferenceFinder.Tracks(Root(RowSheet)).References;

        Assert.Collection(rows,
            r => { Assert.Equal("prog", r.Token.Text); Assert.True(r.IsChord); },
            r => { Assert.Equal("words", r.Token.Text); Assert.False(r.IsChord); });
    }

    /// <summary>The names those rows can resolve to come from the NAMED blocks, per kind.</summary>
    [Fact]
    public void RowTrackNamesComeFromTheirOwnNamedBlocks()
    {
        var rows = PartReferenceFinder.Tracks(Root(RowSheet));
        Assert.Equal(new[] { "prog" }, rows.ChordTracks.OrderBy(s => s));
        Assert.Equal(new[] { "words" }, rows.LyricTracks.OrderBy(s => s));
    }

    /// <summary>
    /// An UNNAMED <c>chords { … }</c> is the file's unnamed track (an unnamed <c>lyrics { … }</c>, LYS4089, declares none)
    /// (2026-10-09), declared by its keyword — never by slot 1, which is the opening BRACE
    /// and which a naive reading would have collected as a track called "{".
    /// </summary>
    [Fact]
    public void UnnamedChordBlockDeclaresTheUnnamedTrack_AnUnnamedLyricsBlockNothing()
    {
        var rows = PartReferenceFinder.Tracks(Root("""
            section Main {
              m { c4 d e f | }
              chords { c1 | }
              lyrics { la la la la | }
            }
            form { Main }
            score x { staff m }
            """));
        Assert.Equal(new[] { SyntaxFacts.UnnamedChordsName }, rows.ChordTracks);
        Assert.Empty(rows.LyricTracks);     // a lyrics track always has a name (LYS4089)
    }

    /// <summary>
    /// And the row family stays OUT of the part-rename set, which is not an oversight: the
    /// language server resolves chord and lyric track names itself, and more completely —
    /// block, row and <c>with chords|lyrics</c> clause
    /// (LilySharpLanguageServer.Navigation.ChordNameTokens / LyricsNameTokens). Claiming
    /// those tokens here took the caret away from that resolver and answered with a smaller
    /// set; three LSP tests said so.
    /// </summary>
    [Fact]
    public void RowTrackNamesAreNotPartNames()
    {
        var root = Root(RowSheet);
        Assert.Empty(PartReferenceFinder.Occurrences(root, "prog"));
        Assert.Empty(PartReferenceFinder.Occurrences(root, "words"));
        Assert.Empty(PartReferenceFinder.Occurrences(root, "roman"));
    }

    /// <summary>
    /// The BARE members of <c>condensedStaff</c> / <c>combinedStaff</c> are part references
    /// too, so a rename reaches them — it did not, and neither did the undefined-part check.
    /// Nothing else resolved them: unlike the chord/lyric rows, the language server has no
    /// resolver of its own for these, so collecting them here takes no caret away.
    /// </summary>
    [Fact]
    public void BareMembersOfCondensedAndCombinedStaffAreReferences()
    {
        var root = Root("""
            part fl1 { clef treble }
            part fl2 { clef treble }
            section A { fl1 { c'4 } fl2 { e'4 } }
            score s { condensedStaff { fl1 fl2 }  combinedStaff { fl1 fl2 } }
            """);

        // header + section block + condensed member + combined member.
        Assert.Equal(4, PartReferenceFinder.Occurrences(root, "fl1").Count);
        Assert.Equal(4, PartReferenceFinder.Occurrences(root, "fl2").Count);
    }

    /// <summary>
    /// A member the container rejected is KEPT in the tree for its width
    /// (ParseBarePartNameMembers) and is not a part name: the selection is positive, so
    /// <c>staff</c> is not handed back as one — it would otherwise be renamed, and reported
    /// as an undefined part under the "cannot contain" error that already explains it.
    /// </summary>
    [Fact]
    public void RejectedBareMemberIsNotAPartReference()
    {
        var src = """
            part fl1 { clef treble }
            section A { fl1 { c4 } }
            score s { condensedStaff { staff fl1 } }
            """;
        var root = Root(src);

        Assert.Empty(PartReferenceFinder.Occurrences(root, "staff"));
        Assert.Null(PartReferenceFinder.PartNameTokenAt(root, src.LastIndexOf("staff")));
        Assert.Equal(3, PartReferenceFinder.Occurrences(root, "fl1").Count);
    }

    // ── rows beside staves: the same two namespaces, in written order ──

    private const string AttachSheet = """
        part m { clef treble }
        section Main {
          m { c'4 d e f | }
          chords prog { C | }
          lyrics words { la la la la | }
        }
        form { Main }
        score x {
          chords prog as roman
          staff ~m "Melody"
          lyrics words on m
          chords prog
          tab m
        }
        """;

    /// <summary>
    /// <c>chords NAME</c> / <c>lyrics NAME</c> rows are track references, tagged
    /// by namespace — and nothing else on the row is: not the display selector,
    /// not the per-score display string, not the part.
    /// </summary>
    [Fact]
    public void RowTracksAreCollectedAndTagged()
    {
        var refs = PartReferenceFinder.Tracks(Root(AttachSheet)).References;

        Assert.Collection(refs,
            r => { Assert.Equal("prog", r.Token.Text); Assert.True(r.IsChord); },
            r => { Assert.Equal("words", r.Token.Text); Assert.False(r.IsChord); },
            r => { Assert.Equal("prog", r.Token.Text); Assert.True(r.IsChord); });
    }

    /// <summary>
    /// And they stay OUT of the part-rename set — the language server resolves
    /// those names itself, and more completely.
    /// </summary>
    [Fact]
    public void RowTracksBesideStaves_AreNotPartNames()
    {
        var root = Root(AttachSheet);
        Assert.Empty(PartReferenceFinder.Occurrences(root, "prog"));
        Assert.Empty(PartReferenceFinder.Occurrences(root, "words"));
        Assert.Empty(PartReferenceFinder.Occurrences(root, "roman"));
        Assert.Empty(PartReferenceFinder.Occurrences(root, "Melody"));
        // header, section block, staff render, tab render — and nothing from
        // the rows (a `sings` target is not a part-rename site either).
        Assert.Equal(4, PartReferenceFinder.Occurrences(root, "m").Count);
    }

    /// <summary>
    /// A bare <c>chords</c> row names the unnamed track (2026-10-09) by its keyword — the
    /// one token whose text is the unnamed track's name — so the reference is checked like
    /// any other, and never as a zero-width "Undefined chords part: ''".
    /// </summary>
    [Fact]
    public void ABareChordsRow_ReferencesTheUnnamedTrackByItsKeyword()
    {
        var refs = PartReferenceFinder.Tracks(Root("""
            part m { clef treble }
            section Main { m { c'4 } }
            form { Main }
            score x { staff m  chords }
            """)).References;
        var (token, isChord) = Assert.Single(refs);
        Assert.True(isChord);
        Assert.Equal(SyntaxFacts.UnnamedChordsName, token.Text);
    }

    [Fact]
    public void CaretOnDeclarationResolvesToTheName()
    {
        var src = "part rh { clef treble }\nsection A { rh { c'4 } }\nscore s { staff rh }";
        var root = Root(src);
        int caret = src.IndexOf("rh") + 1; // inside `part rh`'s name
        var tok = PartReferenceFinder.PartNameTokenAt(root, caret);
        Assert.NotNull(tok);
        Assert.Equal("rh", tok!.Text);
    }
}
