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
using LilySharp.Lsp;
using LilySharp.Lsp.Protocol;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// After <c>section </c> inside a by-part <c>part { }</c> body the editor offers the
/// document's section names this part does NOT yet declare, so a part can be filled in
/// with the sections it is still missing.
/// </summary>
[Trait("Category", "Unit")]
public class SectionNameCompletionTests
{
    private static string[] Missing(string text)
        => LilySharpLanguageServer.GetMissingSectionNameCompletions(text, text.Length)
            .Items.Select(i => i.Label).ToArray();

    [Fact]
    public void AfterSection_InPartBlock_IsItsOwnContext()
    {
        var text = "part bass { section ";
        Assert.Equal(LilySharpLanguageServer.CompletionContext.AfterSection,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void OffersOnlyKnownSectionsNotYetInThisPart()
    {
        // melody declares A and B; bass already has A, so only B is still missing here.
        var text =
            "part melody { section A { c' } section B { d' } }\n" +
            "part bass { section A { e } section ";
        Assert.Equal(new[] { "B" }, Missing(text));
    }

    [Fact]
    public void WhenEverySectionIsPresent_OffersNothing()
    {
        var text =
            "part melody { section A { c' } }\n" +
            "part bass { section A { e } section ";
        Assert.Empty(Missing(text));
    }

    [Fact]
    public void PartialNameBeingTyped_IsNotCountedAsAlreadyDeclared()
    {
        // `section B|` (no brace yet) must keep offering B; the editor filters to it.
        var text =
            "part melody { section A { c' } section B { d' } }\n" +
            "part bass { section A { e } section B";
        Assert.Contains("B", Missing(text));
    }

    [Fact]
    public void EditingAnExistingDeclarationInPlace_StillOffersThatName()
    {
        // Cursor sits inside `section B| {` — B is the declaration being edited, so it is
        // NOT filtered out of its own list.
        const string text = "part melody { section A { c' } section B { d' } }\n" +
                            "part bass { section B { f' } }";
        int offset = text.LastIndexOf("section B", System.StringComparison.Ordinal) + "section B".Length;
        var labels = LilySharpLanguageServer.GetMissingSectionNameCompletions(text, offset)
            .Items.Select(i => i.Label).ToArray();
        Assert.Contains("B", labels);
    }

    [Fact]
    public void AfterSection_InLyricsBlock_IsItsOwnContext()
    {
        var text = "lyrics words { section ";
        Assert.Equal(LilySharpLanguageServer.CompletionContext.AfterSection,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void LyricsBlock_OffersKnownSectionsNotYetInThisTrack()
    {
        // The lyrics track is filled in the same way: melody has A and B, the lyrics
        // track already has A, so only B is offered.
        var text =
            "part melody { section A { c' } section B { d' } }\n" +
            "lyrics words { section A { la la } section ";
        Assert.Equal(new[] { "B" }, Missing(text));
    }

    [Fact]
    public void CompletingASectionName_OpensTheBodyWithCaretInside()
    {
        var text =
            "part melody { section A { c' } section B { d' } }\n" +
            "part bass { section A { e } section ";
        var b = LilySharpLanguageServer.GetMissingSectionNameCompletions(text, text.Length)
            .Items.Single(i => i.Label == "B");
        Assert.Equal("B {\n\t$0\n}", b.InsertText);
        Assert.Equal(InsertTextFormat.Snippet, b.InsertTextFormat);
    }

    [Fact]
    public void AfterSection_AtTopLevel_IsItsOwnContext()
    {
        // By-section top-level `section |` is a declaration site too — it fills in
        // from the form's references.
        var text = "section ";
        Assert.Equal(LilySharpLanguageServer.CompletionContext.AfterSection,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void GroupedBySection_OffersFormReferencedSectionsNotYetDeclared()
    {
        // The form names A and B; only A is written, so `section ` at the top level
        // offers B — the section the piece expects but that has not been declared.
        var text =
            "section A { melody { c' d } }\n" +
            "form { A B A }\n" +
            "section ";
        Assert.Equal(new[] { "B" }, Missing(text));
    }

    [Fact]
    public void GroupedBySection_WithoutAForm_OffersNothing()
    {
        // No form means no known-but-unwritten section, so nothing is suggested.
        var text =
            "section A { melody { c' d } }\n" +
            "section ";
        Assert.Empty(Missing(text));
    }

    [Fact]
    public void GroupedBySection_DoesNotReofferAnAlreadyDeclaredSection()
    {
        // A is declared and the form references it; it must not be offered again.
        var text =
            "section A { melody { c' d } }\n" +
            "section B { melody { e' f } }\n" +
            "form { A B }\n" +
            "section ";
        Assert.Empty(Missing(text));
    }

    [Fact]
    public void SectionInsideAMusicBody_DoesNotTriggerTheContext()
    {
        // `section` is not a declaration site inside a section's music body.
        var text = "section A { melody { c d section ";
        Assert.NotEqual(LilySharpLanguageServer.CompletionContext.AfterSection,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void AfterSection_InALyricsTrackWithExpressions_IsItsOwnContext()
    {
        // `lyrics@whisper words { … }`: the track's expressions on its keyword are blanked out
        // before the frame is read, so the context still fires.
        var text = "lyrics@whisper words { section ";
        Assert.Equal(LilySharpLanguageServer.CompletionContext.AfterSection,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void ALyricsTrack_OffersKnownSectionsNotYetInThisTrack()
    {
        var text =
            "part melody { section A { c' } section B { d' } }\n" +
            "lyrics words { section A { la la } section ";
        Assert.Equal(new[] { "B" }, Missing(text));
    }

    [Fact]
    public void WhenABraceAlreadyFollows_InsertsJustTheNameNoBody()
    {
        // A body already exists (`section ▮{ e }`), so completing B inserts only the
        // name, not a second `{ }`.
        var text = "part melody { section A { c' } section B { d' } }\n" +
                   "part bass { section { e } }";
        int offset = text.LastIndexOf("section ", System.StringComparison.Ordinal) + "section ".Length;
        var b = LilySharpLanguageServer.GetMissingSectionNameCompletions(text, offset)
            .Items.Single(i => i.Label == "B");
        Assert.Equal("B", b.InsertText);
        Assert.NotEqual(InsertTextFormat.Snippet, b.InsertTextFormat);
    }

    [Fact]
    public void WhenABraceFollowsAPartialName_StillInsertsJustTheName()
    {
        // `section B▮ { … }` — editing the name of an already-braced section.
        var text = "part melody { section A { c' } section B { d' } }\n" +
                   "part bass { section B { e' } }";
        int offset = text.LastIndexOf("section B", System.StringComparison.Ordinal) + "section B".Length;
        var b = LilySharpLanguageServer.GetMissingSectionNameCompletions(text, offset)
            .Items.Single(i => i.Label == "B");
        Assert.Equal("B", b.InsertText);
    }

    [Fact]
    public void WithNoFollowingBrace_TheContainerCloseIsNotMistakenForABody()
    {
        // The next non-whitespace char is the part's own `}`, not a section body, so the
        // snippet still opens the braces.
        var text = "part melody { section A { c' } section B { d' } }\n" +
                   "part bass { section A { e } section }";
        int offset = text.LastIndexOf("section ", System.StringComparison.Ordinal) + "section ".Length;
        var b = LilySharpLanguageServer.GetMissingSectionNameCompletions(text, offset)
            .Items.Single(i => i.Label == "B");
        Assert.Equal("B {\n\t$0\n}", b.InsertText);
        Assert.Equal(InsertTextFormat.Snippet, b.InsertTextFormat);
    }

    [Fact]
    public void SectionPartProperty_RetriggersToOfferTheMissingSections()
    {
        var section = LilySharpLanguageServer.GetPartPropertyCompletions().Items
            .Single(i => i.Label == "section");
        Assert.Equal("section $0", section.InsertText);
        Assert.Equal("editor.action.triggerSuggest", section.Command?.CommandIdentifier);
    }

    // ----- directly inside a top-level lyrics words { } track (before typing `section`) -----

    [Fact]
    public void DirectlyInsideTopLevelLyricsBlock_IsLyricsBlockContext_NotMusic()
    {
        foreach (var text in new[] { "lyrics words { ", "lyrics@whisper words { " })
            Assert.Equal(LilySharpLanguageServer.CompletionContext.LyricsBlock,
                LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void DirectlyInsideTopLevelLyricsBlock_OffersSectionScaffolds_AndANewSectionItem()
    {
        var text =
            "part melody { section A { c' } section B { d' } }\n" +
            "lyrics words { ";   // caret after `{ ` on the SAME line (not a fresh line)
        var items = LilySharpLanguageServer.GetLyricsSectionCompletions(text, text.Length).Items;
        var labels = items.Select(i => i.Label).ToArray();
        // Named scaffolds (label reads `section A`, matching what is inserted) …
        Assert.Contains("section A", labels);
        Assert.Contains("section B", labels);
        // … plus the brand-NEW-section item (bare `section`).
        Assert.Contains("section", labels);
        // Not on a fresh line → forced onto its own new, one-level-deeper line.
        Assert.Equal("\n\tsection A {\n\t\t$0\n\t}",
            items.Single(i => i.Label == "section A").InsertText);
        // The new-section item puts the caret between `section` and `{` (the $1 name stop).
        Assert.Equal("\n\tsection $1 {\n\t\t$0\n\t}",
            items.Single(i => i.Label == "section").InsertText);
        Assert.All(items, i => Assert.Equal(InsertTextFormat.Snippet, i.InsertTextFormat));
    }

    [Fact]
    public void OnAFreshIndentedLineInsideTheTrack_TheSectionSnippetIsPlain()
    {
        // Caret on its own already-indented line → the plain snippet (VS Code inherits that
        // line's indent), with no forced leading newline.
        var text =
            "part melody { section A { c' } }\n" +
            "lyrics words {\n  ";
        var items = LilySharpLanguageServer.GetLyricsSectionCompletions(text, text.Length).Items;
        Assert.Equal("section A {\n\t$0\n}", items.Single(i => i.Label == "section A").InsertText);
        Assert.Equal("section $1 {\n\t$0\n}", items.Single(i => i.Label == "section").InsertText);
    }

    [Fact]
    public void DirectlyInsideTopLevelLyricsBlock_DropsSectionsAlreadyInThisTrack()
    {
        var text =
            "part melody { section A { c' } section B { d' } }\n" +
            "lyrics words { section A { la } ";   // A already present → only B (plus the new-section item)
        var labels = LilySharpLanguageServer.GetLyricsSectionCompletions(text, text.Length)
            .Items.Select(i => i.Label).ToArray();
        Assert.Contains("section B", labels);
        Assert.DoesNotContain("section A", labels);
        Assert.Contains("section", labels);
    }

    [Fact]
    public void NoteBoundSectionCellLyrics_IsNotLyricsBlockContext()
    {
        // `section A { melody {} lyrics words { ` is a note-bound cell (its body is syllables),
        // NOT a top-level track — it must not get the section-scaffold list.
        var text = "section A { melody { c } lyrics words { ";
        Assert.NotEqual(LilySharpLanguageServer.CompletionContext.LyricsBlock,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void InsideAnInnerSectionOfALyricsTrack_IsNotLyricsBlockContext()
    {
        // `lyrics words { section A { ` — the innermost open block is the section body
        // (syllables), not the lyrics-track level.
        var text = "lyrics words { section A { ";
        Assert.NotEqual(LilySharpLanguageServer.CompletionContext.LyricsBlock,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    // ----- a top-level section body in a doc WITH parts holds part cells, not notes -----

    [Fact]
    public void InsideTopLevelSectionBody_GroupedBySection_OffersPartCellScaffolds_NotNotes()
    {
        // Parts declared but not yet carrying inner sections (undetermined / by-section
        // intent) → the top-level section body holds one cell per part. Offer part names.
        var text = "part melody { }\npart bass { }\nsection A { ";
        Assert.Equal(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
        var items = LilySharpLanguageServer.GetSectionBlockCompletions(text, text.Length).Items;
        // The part cells first, then the two TRACK cells a section also holds (lyrics /
        // chords — added 2026-09-10, the completion audit), then the section-wide directives
        // the header position takes (2026-09-02: a by-section section is a header too —
        // `partial` is writable HERE and nowhere in the music, and this list had no row for
        // it).
        Assert.Equal(new[] { "melody", "bass", "lyrics", "chords", "partial", "key", "time", "tempo", "override" },
            items.Select(i => i.Label).ToArray());
        Assert.Equal(items.Select(i => i.Label).ToArray(),
            items.OrderBy(i => i.SortText, System.StringComparer.Ordinal).Select(i => i.Label).ToArray());
        // Not a fresh line (caret after `section A { `) → the cell nests one level in.
        Assert.Equal("\n\tmelody {\n\t\t$0\n\t}", items.Single(i => i.Label == "melody").InsertText);
        // No note letters: the body holds cells and directives, not notes.
        Assert.DoesNotContain("c", items.Select(i => i.Label));
    }

    /// <summary>
    /// Every directive the by-section list offers compiles at the head of a by-section
    /// section, beside a real part cell — parser and validators both silent. This is the net
    /// the music list has (MusicCompletionFlatSpellingTests), for the other side of the
    /// `partial` rule: the row is offered exactly where the compiler accepts it.
    /// </summary>
    [Fact]
    public void EveryGroupedBySectionHeaderDirective_CompilesWhereItIsOffered()
    {
        var text = "part melody { }\npart bass { }\nsection A { ";
        var directives = LilySharpLanguageServer.GetSectionBlockCompletions(text, text.Length).Items
            .Where(i => i.Kind == LilySharp.Lsp.Protocol.CompletionItemKind.Keyword).ToArray();
        Assert.NotEmpty(directives);
        foreach (var item in directives)
        {
            string head = item.Label switch
            {
                "partial" => "partial 4",
                "key" => "key g major",
                "time" => "time 3/4",
                "tempo" => "tempo 4 = 100",
                "override" => "override Stem.transparent = true",
                _ => throw new System.InvalidOperationException($"unmapped directive '{item.Label}'"),
            };
            // A 3/4 first bar is legal under every directive: a plain bar, a `time 3/4` bar,
            // and a `partial 4` pickup (the first bar shorter than 4/4, which is what the
            // pickup declares).
            string body = item.Label == "partial" ? "c4 | d4 e f g |" : "c4 d e | f4 g a |";
            var tree = LilySharp.Core.Syntax.SyntaxTree.Parse($$"""
                time 4/4
                part melody { clef treble }
                part bass { clef bass }
                section A { {{head}}
                  melody { {{body}} }
                  bass { {{body}} }
                }
                form { A }
                score { staff melody  staff bass }
                """);
            Assert.False(tree.HasErrors,
                $"'{item.Label}' → {head} does not parse: " + string.Join(" | ", tree.Diagnostics.Select(d => d.Message)));
            var errors = LilySharp.Core.Semantics.SemanticValidation.Run(tree)
                .Where(d => d.Severity == LilySharp.Core.Syntax.DiagnosticSeverity.Error).ToList();
            Assert.True(errors.Count == 0,
                $"'{item.Label}' → {head} is refused: " + string.Join(" | ", errors.Select(d => d.Message)));
        }
    }

    [Fact]
    public void InsideTopLevelSectionBody_GroupedByPart_OffersHeaderDirectives_NotPartNames()
    {
        // by-part (parts carry their own inner sections) → a top-level section is a HEADER:
        // it holds section-wide directives (a pickup, key, time), never part cells. So the
        // part names must NOT be offered there.
        var text = "part melody { section A { c } }\npart bass { section A { d } }\nsection A { ";
        Assert.Equal(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
        var labels = LilySharpLanguageServer.GetSectionBlockCompletions(text, text.Length)
            .Items.Select(i => i.Label).ToArray();
        Assert.Contains("partial", labels);
        Assert.Contains("key", labels);
        Assert.DoesNotContain("melody", labels);
        Assert.DoesNotContain("bass", labels);
    }

    /// <summary>A chord chart (no parts: a `chords` track's cells in each section, as Orecchiante
    /// writes one) — the caret after a section's chords cell is beside the cells, not in a
    /// single voice's music (owner's report 2026-11-16: the list offered pitch letters there).
    /// The section takes another track cell — the file's own track names first — and the
    /// section directives.</summary>
    [Fact]
    public void InsideASectionOfTrackCells_NoParts_OffersTrackCellsAndDirectives_NotNotes()
    {
        var text = "title \"x\"\ntime 4/4\nsection A {\n  chords harmony {\n    D | D |\n  }\n}\n"
            + "section C {\n  chords harmony {\n    D | D/F# | G | G break |\n    A | A break |\n  }\n  ";
        int caret = text.Length;
        text += "\n}\nform { A C }\nscore { chords harmony }\n";
        Assert.Equal(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text, caret));
        var labels = LilySharpLanguageServer.GetSectionBlockCompletions(text, caret).Items.Select(i => i.Label).ToArray();
        Assert.Equal("chords harmony", labels[0]);
        Assert.Contains("lyrics", labels);
        Assert.Contains("chords", labels);
        Assert.Contains("key", labels);
        Assert.DoesNotContain("c", labels);
        // A word begun there is still that context (`ch|`), and the caret before the cell too.
        Assert.Equal(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text.Insert(caret, "ch"), caret + 2));
        int before = text.IndexOf("section C {", System.StringComparison.Ordinal) + "section C {".Length;
        Assert.Equal(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text, before));
    }

    [Fact]
    public void ASectionWithNotesBesideATrackCell_NoParts_StaysAMusicContext()
    {
        // A single voice's notes written in the section: music, whatever cell stands beside it.
        var text = "section A {\n  c4 d e f |\n  chords x { C | }\n  ";
        Assert.NotEqual(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void InsideTopLevelSectionBody_NoParts_StaysAMusicContext()
    {
        // A single-voice section (no parts declared) keeps its note completions.
        var text = "section A { ";
        Assert.NotEqual(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    [Fact]
    public void GroupedByPartCellBody_IsNotASectionBlock()
    {
        // `part melody { section A { ` — a by-part cell body is that part's music (notes),
        // not part blocks.
        var text = "part melody { section A { ";
        Assert.NotEqual(LilySharpLanguageServer.CompletionContext.SectionBlock,
            LilySharpLanguageServer.GetCompletionContext(text, text.Length));
    }

    // ----- directly inside a part { } body: properties + section scaffolds -----

    [Fact]
    public void DirectlyInsidePartBlock_OffersSectionScaffoldsAlongsideProperties()
    {
        var text = "part melody { section A { c } section B { d } }\npart bass { ";
        var items = LilySharpLanguageServer.GetPartBlockCompletions(text, text.Length).Items;
        // The part properties are still there…
        Assert.Contains(items, i => i.Label == "clef");
        // …plus one-step `section A` / `section B` scaffolds (label carries the keyword)…
        var scaffolds = items.Where(i => i.Label!.StartsWith("section ", System.StringComparison.Ordinal))
            .Select(i => i.Label).ToArray();
        Assert.Equal(new[] { "section A", "section B" }, scaffolds);
        // …and the new-section item. The redundant bare `section` PROPERTY is dropped.
        Assert.Single(items.Where(i => i.Label == "section"));
        // Not a fresh line (caret after `part bass { `) → forced onto its own indented line.
        Assert.Equal("\n\tsection A {\n\t\t$0\n\t}",
            items.Single(i => i.Label == "section A").InsertText);
    }
}
