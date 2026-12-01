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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using LilySharp.Lsp;
using Xunit;
// Not a using for LilySharp.Lsp.Protocol: its Diagnostic / DiagnosticSeverity collide with
// Core's, which this file compiles against. The protocol types needed are spelled out.
using CompletionItem = LilySharp.Lsp.Protocol.CompletionItem;
using CompletionItemKind = LilySharp.Lsp.Protocol.CompletionItemKind;
using InsertTextFormat = LilySharp.Lsp.Protocol.InsertTextFormat;

namespace LilySharp.Tests;

/// <summary>
/// The rows the 2026-09-10 completion audit added (session 363 audited the popup against
/// GRAMMAR.md, the lexer and the reader tables; session 364 filled the gaps). Every row is
/// PUT THROUGH THE COMPILER in the position that offers it — the net is the parser and the
/// validators, not this file's idea of the grammar — and the contexts that route to the new
/// lists are pinned by caret.
/// </summary>
/// <remarks>
/// The gaps, each a construct the grammar takes and the popup never named: <c>time none</c>,
/// <c>tempo … shuffle</c>, <c>cue { }</c>, the navigation marks and <c>q</c> and a phrase
/// reference in music, a section's <c>lyrics</c> / <c>chords</c> cells, the top-level
/// <c>transpose</c> / <c>using</c> / <c>drummap</c>, a score header's
/// <c>transpose</c> / <c>pitch</c>, the clef before a <c>staff</c> part and the tuning before
/// a <c>tab</c> part, a bare MIDI-only part, a lyrics body's <c>[N. …]</c>,
/// <c>@feather(right|left)</c>, <c>@arpeggio(bracket)</c>, <c>@bend(N)</c>; and two
/// hand-written tables (the key modes, the override targets) that now read the compiler's
/// vocabulary.
/// </remarks>
[Trait("Category", "Unit")]
public class CompletionAuditTests
{
    private static LilySharpLanguageServer.CompletionContext Ctx(string text)
        => LilySharpLanguageServer.GetCompletionContext(text, text.Length);

    /// <summary>Errors from BOTH passes, as CompletionVocabularyTests reads them.</summary>
    private static List<Diagnostic> Errors(string source)
    {
        var tree = SyntaxTree.Parse(source);
        return [.. tree.Diagnostics.Concat(SemanticValidation.Run(tree))
            .Where(d => d.Severity == DiagnosticSeverity.Error)];
    }

    private static void AssertCompiles(string source, string what)
    {
        var errors = Errors(source);
        Assert.True(errors.Count == 0,
            $"{what} is refused: " + string.Join(" | ", errors.Select(d => $"{d.Code} {d.Message}")) + "\n" + source);
    }

    /// <summary>A snippet as the editor leaves it: <c>${1:x}</c> → <c>x</c>, <c>$0</c> →
    /// <paramref name="caret"/> (what the writer types at the caret), and an EMPTY stop
    /// (<c>$1</c> — a slot whose value the writer picks from the popup the item re-opens) →
    /// <paramref name="pick"/>.</summary>
    private static string Resolved(CompletionItem item, string caret = "", string pick = "")
    {
        string text = item.InsertText ?? item.Label ?? "";
        if (item.InsertTextFormat != InsertTextFormat.Snippet)
            return text;
        text = Regex.Replace(text, @"\$\{\d+:([^}]*)\}", "$1");
        text = text.Replace("$0", caret);
        return Regex.Replace(text, @"\$\{\d+\}|\$\d+", pick);
    }

    /// <summary>A whole book: <paramref name="top"/> ahead of a one-part by-section piece,
    /// <paramref name="music"/> as the part's bars, <paramref name="header"/> between the
    /// score's form name and its brace, <paramref name="items"/> as its body.</summary>
    private static string Book(string top = "", string music = "c4 d e f |", string header = "",
        string items = "staff m", string sectionExtra = "")
        => $"{top}\npart m {{ clef treble }}\nsection A {{ {sectionExtra} m {{ {music} }} }}\n"
         + $"form {{ A }}\nscore {header} {{ {items} }}\n";

    // ================= contexts =================

    [Theory]
    // The score header, before its brace — after the score's name, an option's value.
    [InlineData("score ", "AfterScoreHeader")]
    [InlineData("score out ", "AfterScoreHeader")]
    [InlineData("score transpose d ", "AfterScoreHeader")]
    [InlineData("score out pitch concert tr", "AfterScoreHeader")]
    // `transpose |` takes a pitch everywhere the word is a directive.
    [InlineData("score transpose ", "AfterTransposePitch")]
    [InlineData("transpose ", "AfterTransposePitch")]
    [InlineData("part sax { transpose ", "AfterTransposePitch")]
    // `transposition |` in a part header: the octave markers.
    [InlineData("part gtr { transposition ", "AfterTransposition")]
    [InlineData("part gtr { clef treble_8 transposition ", "AfterTransposition")]
    // `tab` — parts and tunings; after a tuning, the parts (and, the tuning word being a
    // legal part name, the style selector); after the part, the style selector.
    [InlineData("score { tab ", "AfterTabRef")]
    [InlineData("score { tab bass5 ", "AfterTabTuningRef")]
    [InlineData("score { tab bass ", "AfterTabTuningRef")]
    [InlineData("score { tab melody ", "AfterTabAttachName")]
    [InlineData("score { tab bass5 melody ", "AfterTabAttachName")]
    [InlineData("score { staff m  tab melody ", "AfterTabAttachName")]
    // `staff CLEF |` / `ossia CLEF |` — the part name comes next.
    [InlineData("score { staff bass ", "AfterStaffClefRef")]
    [InlineData("score { ossia treble ", "AfterStaffClefRef")]
    [InlineData("score { grandStaff { staff treble_8 ", "AfterStaffClefRef")]
    // …and a part NAME after `staff` keeps the selector list.
    [InlineData("score { staff melody ", "AfterStaffAttachName")]
    // The two bare-name groups.
    [InlineData("score { condensedStaff { ", "BarePartNameList")]
    [InlineData("score { combinedStaff { fl1 ", "BarePartNameList")]
    // Lyrics bodies, in every spelling: a by-section cell (named, bound, unnamed), a
    // by-part track's inner section, mid-verse.
    [InlineData("section A { lyrics w { ", "LyricsBody")]
    [InlineData("section A { lyrics w { ", "LyricsBody")]
    [InlineData("section A { melody { c } lyrics words { ", "LyricsBody")]
    [InlineData("lyrics w { section A { ", "LyricsBody")]
    [InlineData("lyrics w { section A { Twin- kle ", "LyricsBody")]
    [InlineData("section A { lyrics w { ゆ@", "LyricsBody")]               // the expressions (LyricsBody_AfterAnAt…)
    [InlineData("section A { lyrics w { verse 2@wh", "LyricsBody")]
    [InlineData("section A { lyrics@", "LyricsBody")]                       // a track block's, on its keyword
    [InlineData("lyrics@whisper@da", "LyricsBody")]
    [InlineData("section A { lyrics@whisper w { ", "LyricsBody")]           // …and its body is a lyrics body still
    [InlineData("lyrics@whisper w { ", "LyricsBlock")]
    [InlineData("lyrics@whisper w language ", "AfterLanguage")]
    // The top-level track itself keeps its section-scaffold list, and a music body its own.
    [InlineData("lyrics w { ", "LyricsBlock")]
    [InlineData("section A { m { c4 d ", "MusicBlock")]
    [InlineData("score { ", "ScoreBlock")]
    public void TheNewPositions_GetTheirOwnContext(string text, string expected)
        => Assert.Equal(expected, Ctx(text).ToString());

    // ================= the top level =================

    [Fact]
    public void TopLevel_OffersTransposeUsingAndDrummap_AndEachCompiles()
    {
        var items = LilySharpLanguageServer.GetTopLevelCompletions().Items;
        foreach (string label in new[] { "transpose", "using", "drummap" })
        {
            var item = Assert.Single(items, i => i.Label == label);
            Assert.False(string.IsNullOrEmpty(item.Detail), label + " has no help line");
            // `transpose` wants a number or a pitch, `using` a file name; the drummap snippet is whole.
            string caret = label switch { "transpose" => "+2", "using" => "other.lys", _ => "" };
            AssertCompiles(Book(top: Resolved(item, caret)), $"top-level `{label}`");
        }
        // `transpose` is a file singleton — dropped once written, as `octave` is.
        var after = LilySharpLanguageServer.GetTopLevelCompletions("transpose d\n").Items.Select(i => i.Label).ToList();
        Assert.DoesNotContain("transpose", after);
        Assert.Contains("using", after);
    }

    // ================= transpose / transposition (owner's request 2026-10-26) =================

    [Fact]
    public void TransposeTargets_CompileInEveryHome_AndSayTheirInterval()
    {
        // The numbers first (2026-11-16: TransposeNumberCompletionTests), then the pitches.
        var all = LilySharpLanguageServer.GetTransposePitchCompletions().Items;
        foreach (var number in all.Where(i => i.Label![0] is '+' or '-'))
            AssertCompiles(Book(top: $"transpose {number.Label}"), $"top-level `transpose {number.Label}`");
        var items = all.Where(i => i.Label![0] is not ('+' or '-')).ToArray();
        Assert.True(items.Length >= 24, "the targets up and down, a semitone to an octave");
        int[] stepSemitone = [0, 2, 4, 5, 7, 9, 11];
        int last = 0;
        foreach (var item in items)
        {
            string target = item.Label!;
            AssertCompiles(Book(top: $"transpose {target}"), $"top-level `transpose {target}`");
            AssertCompiles(Book(header: $"transpose {target}"), $"a score's `transpose {target}`");
            AssertCompiles($"part m {{ clef treble transpose {target} }}\nsection A {{ m {{ c4 d e f | }} }}\nform {{ A }}\nscore {{ staff m }}\n",
                $"a part's `transpose {target}`");
            // The interval c → target (PitchTransposer: a bare letter is up within the
            // octave, each mark an octave more) agrees with the help line's direction, and
            // the list runs nearest first.
            string letters = target.TrimEnd('\'', ',');
            Assert.True(PitchTransposer.TryParseTarget(letters, out int step, out int alteration), target);
            int marks = target.Count(ch => ch == '\'') - target.Count(ch => ch == ',');
            int semitones = stepSemitone[step] + alteration + 12 * marks;
            Assert.StartsWith(semitones > 0 ? "up " : "down ", item.Detail);
            Assert.True(Math.Abs(semitones) >= last, $"{target} is out of order");
            last = Math.Abs(semitones);
        }
        Assert.Equal(items.Length, items.Select(i => i.Label).Distinct().Count());
    }

    [Fact]
    public void TranspositionMarkers_AreTheCompilersAndCompile()
    {
        var items = LilySharpLanguageServer.GetTranspositionCompletions().Items;
        Assert.Equal(LanguageVocabulary.TranspositionMarkers, items.Select(i => i.Label));
        foreach (var item in items)
        {
            Assert.False(string.IsNullOrEmpty(item.Detail), item.Label + " has no help line");
            AssertCompiles($"part m {{ clef treble transposition {item.Label} }}\nsection A {{ m {{ c4 d e f | }} }}\nform {{ A }}\nscore {{ staff m }}\n",
                $"`transposition {item.Label}`");
        }
    }

    [Fact]
    public void TransposeAndTransposition_OpenTheirValuesOnceCompleted()
    {
        // The item writes the word and a space and re-opens the popup on the values above —
        // in a part header, at the top level and on a score header alike.
        var part = LilySharpLanguageServer.GetPartPropertyCompletions().Items;
        var top = LilySharpLanguageServer.GetTopLevelCompletions().Items;
        foreach (var item in new[]
        {
            part.Single(i => i.Label == "transpose"), part.Single(i => i.Label == "transposition"),
            top.Single(i => i.Label == "transpose"),
        })
        {
            Assert.Equal("editor.action.triggerSuggest", item.Command?.CommandIdentifier);
            Assert.Equal($"{item.Label} $0", item.InsertText);
            Assert.Equal(InsertTextFormat.Snippet, item.InsertTextFormat);
        }
    }

    // ================= time / tempo =================

    [Fact]
    public void EveryTimeSignatureOffered_Compiles_AtTheTopLevelAndInMusic()
    {
        var labels = LilySharpLanguageServer.GetTimeCompletions().Items.Select(i => i.Label!).ToList();
        Assert.Contains("none", labels);
        foreach (string time in labels)
        {
            // The bar is a bare `R |`, which lasts its bar in any meter (Music.BarRest) — a 4/4
            // bar of notes under `time 2/4` is two bars with the bar line between them left out
            // (LYS2017). Senza misura has no bar for an `R` to last, and counts none.
            string bar = time == "none" ? "c4 d e f |" : "R |";
            AssertCompiles(Book(top: $"time {time}", music: bar), $"top-level `time {time}`");
            // Senza misura counts no bars, so the bar is left unclosed for it.
            string music = time == "none" ? "time none c4 d e f g" : $"time {time} R |";
            var errors = Errors(Book(music: music))
                .Where(d => d.Code != DiagnosticCodes.MeasureOverflow && d.Code != DiagnosticCodes.MeasureIncomplete)
                .ToList();
            Assert.True(errors.Count == 0, $"in-music `time {time}` is refused: "
                + string.Join(" | ", errors.Select(d => $"{d.Code} {d.Message}")));
        }
    }

    [Fact]
    public void TempoForms_CarryEveryFeelWord_AndEachCompiles()
    {
        var items = LilySharpLanguageServer.GetTempoCompletions().Items;
        foreach (string feel in LanguageVocabulary.TempoFeelWords)
            Assert.Contains(items, i => i.Label!.EndsWith(" " + feel, StringComparison.Ordinal));
        foreach (var item in items)
            AssertCompiles(Book(top: "tempo " + Resolved(item)), $"`tempo {item.Label}`");
    }

    // ================= music =================

    [Fact]
    public void Music_OffersCue_Q_AndPhraseReferences_AndEachCompiles_AndNoNavigationMark()
    {
        var items = LilySharpLanguageServer.GetMusicCompletions("", 0, phraseNames: ["theme"]).Items;
        var labels = items.Select(i => i.Label!).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("cue", labels);
        Assert.Contains("q", labels);
        Assert.Contains("theme", labels);
        // The navigation marks are not in THIS list: the caller adds them with the repeat
        // signs, outside a phrase (WithRepeatSigns — the next fact).
        foreach (string mark in LanguageVocabulary.NavigationMarks)
            Assert.DoesNotContain(mark, labels);

        // The shape-chord items (owner's request 2026-10-31): the word, its parentheses open
        // on the chord symbols, and what they insert compiles with a symbol and shape in them.
        Assert.Equal("chord($0)", items.Single(i => i.Label == "chord").InsertText);
        Assert.Equal("diagram($0)", items.Single(i => i.Label == "diagram").InsertText);
        AssertCompiles(Book(music: Resolved(items.Single(i => i.Label == "chord"), "F 133211") + "4 d4 e f |"), "`chord(…)` in music");
        AssertCompiles(Book(music: Resolved(items.Single(i => i.Label == "diagram"), "F 133211") + "4 d4 e f |"), "`diagram(…)` in music");
        Assert.True(LilySharpLanguageServer.IsInsideChordAnnotation("section A { m { chord(", 22));

        var cue = items.Single(i => i.Label == "cue");
        AssertCompiles(Book(music: "c4 d " + Resolved(cue, "e4 f") + " g4 a |"), "`cue { }` in music");
        AssertCompiles(Book(music: "cue bass { c4 d } e4 f |"), "`cue bass { }` in music");
        AssertCompiles(Book(music: "<c e g>4 q q q |"), "`q` in music");
        AssertCompiles("phrase theme { c4 d e f | }\n" + Book(music: "theme g4 a b c' |"), "a phrase reference in music");
        // …and a phrase list absent (the parameterless callers) offers no reference row.
        Assert.DoesNotContain("theme",
            LilySharpLanguageServer.GetMusicCompletions("", 0).Items.Select(i => i.Label));
    }

    [Fact]
    public void NavigationMarks_AreTheCompilersList_InTheFormPopupAndTheMusicsSigns()
    {
        const string doc = "part m { section A { c'4 d e f | } }\nform { A }";
        var form = LilySharpLanguageServer.GetFormCompletions(doc).Items.Select(i => i.Label).ToHashSet();
        var signs = LilySharpLanguageServer.RepeatSignItems().Select(i => i.Label).ToHashSet();
        foreach (string mark in LanguageVocabulary.NavigationMarks)
        {
            Assert.Contains(mark, form);
            Assert.Contains(mark, signs);
            AssertCompiles(Book().Replace("form { A }", $"form {{ A {mark} A }}"), $"`{mark}` in a form");
        }
        // The list is the ten the grammar spells (GRAMMAR NavMark) — guard the guard.
        Assert.Equal(10, LanguageVocabulary.NavigationMarks.Count);
    }

    /// <summary>
    /// The repeat bars, the endings and the navigation marks are offered in a section's music
    /// and withheld in a phrase — the line LYS1034 draws since 2026-11-15, asked of the
    /// compiler: every sign the popup adds is refused in a phrase and not refused in a section.
    /// </summary>
    /// <remarks>Poison: drop the phrase test from <c>WithRepeatSigns</c> and the phrase half
    /// goes red; restore the form-only predicate in <c>RepeatStructureScopeValidator</c> and
    /// the section half does.</remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatSigns_AreOfferedInASectionsMusic_AndWithheldInAPhrase(bool drums)
    {
        const string head = "part m { clef treble }\nphrase T { c'4 d e f | ";
        const string doc = head + "}\nsection A { m { c'4 d e f | } }\nform { A }\nscore { staff m }\n";
        var tree = SyntaxTree.Parse(doc);
        var bare = drums
            ? LilySharpLanguageServer.GetDrumCompletions()
            : LilySharpLanguageServer.GetMusicCompletions("", 0);
        int inSection = doc.IndexOf("} }\nform", StringComparison.Ordinal);
        var section = LilySharpLanguageServer.WithRepeatSigns(bare, tree, doc, inSection).Items.Select(i => i.Label!).ToHashSet();
        var phrase = LilySharpLanguageServer.WithRepeatSigns(bare, tree, doc, head.Length).Items.Select(i => i.Label!).ToHashSet();

        var signs = LilySharpLanguageServer.RepeatSignItems();
        Assert.Contains(signs, i => i.Label == "|:");
        Assert.Contains(signs, i => i.Label == ":|");
        Assert.Contains(signs, i => i.Label == "segno");
        foreach (var sign in signs)
        {
            Assert.Contains(sign.Label!, section);
            Assert.DoesNotContain(sign.Label!, phrase);
            string written = Resolved(sign, "g4 a b c'");
            Assert.DoesNotContain(
                SemanticValidation.Run(SyntaxTree.Parse(Book(music: $"c4 d e f | {written} g4 a b c' |"))),
                d => d.Code == DiagnosticCodes.RepeatStructureInPhrase);
            Assert.Contains(
                SemanticValidation.Run(SyntaxTree.Parse(
                    $"phrase T {{ c4 d e f | {written} g4 a b c' | }}\n" + Book(music: "T"))),
                d => d.Code == DiagnosticCodes.RepeatStructureInPhrase);
        }
    }

    /// <summary>A sign the writer has started typing is replaced, not appended to (the form
    /// popup's rule): <c>|</c> then the <c>|:</c> item writes <c>|:</c>, not <c>||:</c>.</summary>
    [Fact]
    public void ARepeatBarTypedAsFarAsItsFirstCharacter_IsReplaced()
    {
        const string text = "part m { section A { c'4 d e f |";
        var bar = LilySharpLanguageServer.RepeatSignItems(text, text.Length, new LilySharp.Lsp.Protocol.Position(0, text.Length))
            .Single(i => i.Label == "|:");
        Assert.Equal("|:", bar.TextEdit!.NewText);
        Assert.Equal(text.Length - 1, bar.TextEdit.Range.Start.Character);
        Assert.Null(LilySharpLanguageServer.RepeatSignItems(text + " ", text.Length + 1, new LilySharp.Lsp.Protocol.Position(0, text.Length + 1))
            .Single(i => i.Label == "|:").TextEdit);
    }

    // ================= a section's track cells =================

    [Fact]
    public void GroupedBySectionSection_OffersLyricsAndChordsCells_AndEachCompiles()
    {
        var text = "part melody { }\npart bass { }\nsection A { ";
        var items = LilySharpLanguageServer.GetSectionBlockCompletions(text, text.Length).Items;
        var lyrics = items.Single(i => i.Label == "lyrics");
        var chords = items.Single(i => i.Label == "chords");
        // The scaffold writes the words alone: who sings them is the file's `singer` line.

        string book = $$"""
            part melody { clef treble }
            part bass { clef bass }
            section A { {{Resolved(lyrics, "Twin- kle twin- kle |", pick: "melody")}}
              {{Resolved(chords, "C G7 |")}}
              melody { c4 c g g | }
              bass { c2 g | }
            }
            form { A }
            score { staff melody  lyrics words  chords prog  staff bass }
            """;
        AssertCompiles(book, "the section's lyrics and chords cells");
    }

    // ================= the score =================

    [Fact]
    public void ScoreHeader_OffersTransposeAndPitch_AndEachCompiles()
    {
        var items = LilySharpLanguageServer.GetScoreHeaderCompletions().Items;
        Assert.Equal(new[] { "{ }", "transpose", "pitch" }, items.Select(i => i.Label).ToArray());
       AssertCompiles(Book(header: Resolved(items.Single(i => i.Label == "transpose"), "d")), "a score's transpose");
        AssertCompiles(Book(header: Resolved(items.Single(i => i.Label == "pitch"), "concert")), "a score's pitch");
        // The braces item opens the body where the render items are offered.
        Assert.Equal("editor.action.triggerSuggest", items.Single(i => i.Label == "{ }").Command?.CommandIdentifier);
        // …and `transpose` opens its targets (TransposeTargets_CompileInEveryHome_…).
        Assert.Equal("editor.action.triggerSuggest", items.Single(i => i.Label == "transpose").Command?.CommandIdentifier);
    }

    [Fact]
    public void StaffRef_OffersEveryMusicClefBeforeThePart_AndEachCompiles()
    {
        var text = Book();
        var items = LilySharpLanguageServer.GetStaffRefCompletions(text).Items;
        Assert.Equal("m", items[0].Label);                       // the parts first
        var clefs = items.Where(i => i.Kind == CompletionItemKind.EnumMember).Select(i => i.Label!).ToList();
        Assert.Equal(LanguageVocabulary.ClefNames.OrderBy(c => c, StringComparer.Ordinal),
            clefs.OrderBy(c => c, StringComparer.Ordinal));
        foreach (string clef in clefs)
        {
            AssertCompiles(Book(items: $"staff {clef} m"), $"`staff {clef} m`");
            AssertCompiles(Book(items: $"staff m  ossia {clef} m"), $"`ossia {clef} m`");
        }
        // After the clef: the parts — and the selectors ONLY where the clef word also names
        // a part of THIS book. ⚠️ They rode along after every clef until 2026-09-12 (user
        // report): "four of the five clef words are legal part names" is a fact about the
        // language, and the question is about the document.
        var after = LilySharpLanguageServer.GetStaffClefRefCompletions(text, "treble")
            .Items.Select(i => i.Label).ToList();
        Assert.Equal(["m"], after);

        string withBass = Book(items: "staff m  staff bass")
                        + "part bass { clef bass }\nsection A { bass { r1 | } }\n";
        var ambiguous = LilySharpLanguageServer.GetStaffClefRefCompletions(withBass, "bass")
            .Items.Select(i => i.Label).ToList();
        Assert.Contains("bass", ambiguous);
        Assert.Contains("as lines", ambiguous);
        AssertCompiles(withBass, "`staff bass` naming a part called bass");
    }

    [Fact]
    public void TabRef_OffersEveryTuningBeforeThePart_AndEachCompiles()
    {
        var text = Book();
        var items = LilySharpLanguageServer.GetTabRefCompletions(text).Items;
        Assert.Equal("m", items[0].Label);
        var tunings = items.Where(i => i.Kind == CompletionItemKind.EnumMember).Select(i => i.Label!).ToList();
        Assert.Equal(LanguageVocabulary.TuningNames.OrderBy(t => t, StringComparer.Ordinal),
            tunings.OrderBy(t => t, StringComparer.Ordinal));
        foreach (string tuning in tunings)
            AssertCompiles(Book(items: $"staff m  tab {tuning} m"), $"`tab {tuning} m`");
    }

    [Fact]
    public void ScoreBody_OffersTheDeclaredPartsAsMidiOnlyItems_AndOneCompiles()
    {
        string text = Book() + "part click { clef percussion }\n";
        var items = LilySharpLanguageServer.WithMidiOnlyParts(
            LilySharpLanguageServer.GetScoreBlockCompletions(), text).Items;
        var bare = items.Where(i => i.Kind == CompletionItemKind.Reference).Select(i => i.Label).ToArray();
        Assert.Equal(new[] { "m", "click" }, bare);
        // The bare item sorts after every render keyword.
        Assert.True(string.CompareOrdinal(items.Single(i => i.Label == "click").SortText,
            items.Single(i => i.Label == "staff").SortText) > 0);
        AssertCompiles(Book(items: "staff m  click") + "part click { clef percussion }\n"
                       + "section A { click { r4 r r r | } }\n", "a bare MIDI-only part");
    }

    // ================= a lyrics body =================

    [Fact]
    public void LyricsBody_OffersTheVerseHeaders_AndEachCompiles()
    {
        var items = LilySharpLanguageServer.GetLyricVerseCompletions().Items;
        Assert.Equal(new[] { "verse 1 { }", "verse 2 { }", "verse 1-2 { }", "verse ~1 { }" }, items.Select(i => i.Label).ToArray());
        foreach (var item in items)
        {
            string verse = Resolved(item, "la la la la |");
            AssertCompiles(Book(sectionExtra: $"lyrics w {{ {verse} }}", items: "staff m  lyrics w on m"),
                $"`{item.Label}` in a by-section lyrics cell");
            AssertCompiles($"part m {{ section A {{ c4 d e f | }} }}\nlyrics w {{ section A {{ {verse} }} }}\n"
                           + "form { A }\nscore { staff m  lyrics w on m }", $"`{item.Label}` in a by-part track");
        }
        // No pitch letters in a lyrics body.
        Assert.DoesNotContain(items, i => i.Label is "c" or "d");
    }

    [Fact]
    public void LyricsBody_AfterAnAtGluedOn_OffersTheExpressions_AndEachCompiles()
    {
        // Cantoria's request 4: `ゆ@breathy`, `verse 2@whisper { }` — an '@' with a space before it is no expression's place.
        Assert.True(LilySharpLanguageServer.IsAfterLyricAt("ゆ@", 2));
        Assert.True(LilySharpLanguageServer.IsAfterLyricAt("き@whisper@bre", 14));
        Assert.True(LilySharpLanguageServer.IsAfterLyricAt("verse 2@", 8));
        Assert.False(LilySharpLanguageServer.IsAfterLyricAt("ゆ @", 3));
        Assert.False(LilySharpLanguageServer.IsAfterLyricAt("ゆ き", 3));
        Assert.True(LilySharpLanguageServer.IsInTrackExpressions("lyrics@", 7));
        Assert.False(LilySharpLanguageServer.IsInTrackExpressions("mylyrics@", 9));
        Assert.Equal("lyrics" + new string(' ', "@whisper@dark ".Length) + "w {", LilySharpLanguageServer.WithoutTrackExpressions("lyrics@whisper@dark w {"));
        var items = LilySharpLanguageServer.GetLyricExpressionCompletions().Items;
        Assert.Equal(LilySharp.Core.Music.LyricExpressions.Vocabulary, items.Select(i => i.Label).ToArray());
        foreach (var item in items)
        {
            Assert.False(string.IsNullOrEmpty(item.Detail), item.Label + " has no help line");
            var cells = item.Label == "ord"
                ? new[] { "verse 1@whisper { la@ord la la la | }" }
                : new[] { $"verse 1@{item.Label} {{ la la la la | }}", $"la@{item.Label} la la la |" };
            foreach (var cell in cells)
                AssertCompiles(Book(sectionExtra: $"lyrics w {{ {cell} }}", items: "staff m  lyrics w on m"), $"`{cell}` in a lyrics cell");
        }
    }

    // ================= the two tables that now read the compiler =================

    [Fact]
    public void KeyModes_AreTheCompilersNine_InItsOrder_AndEachCompiles()
    {
        var offered = LilySharpLanguageServer.GetKeyModeCompletions().Items.Select(i => i.Label).ToList();
        Assert.Equal(LanguageVocabulary.KeyModes, offered);
        Assert.Equal(9, offered.Count);
        foreach (string mode in offered)
            AssertCompiles(Book(top: $"key c {mode}"), $"`key c {mode}`");
        // The vocabulary IS what the parser tests: every word lexes to a kind the parser's
        // predicate accepts, and the predicate accepts no kind the list has no word for.
        Assert.All(LanguageVocabulary.KeyModes,
            m => Assert.True(SyntaxFacts.IsKeyModeKeyword(LilySharp.Core.Parser.Lexer.GetKeywordKind(m)), m));
        Assert.Equal(9, Enum.GetValues<SyntaxKind>().Count(SyntaxFacts.IsKeyModeKeyword));
        // A wrong-case word is still refused, naming the nine.
        var wrong = Errors(Book(top: "key c Major"));
        Assert.Contains(wrong, d => d.Message.Contains("locrian", StringComparison.Ordinal));
    }

    [Fact]
    public void OverrideTargets_AreTheCompilersSupportedPairs_AndEachCompiles()
    {
        var offered = LilySharpLanguageServer.GetOverrideCompletions().Items.Select(i => i.Label!).ToList();
        Assert.Equal(LanguageVocabulary.GrobOverrideSpellings.OrderBy(s => s, StringComparer.Ordinal),
            offered.OrderBy(s => s, StringComparer.Ordinal));
        Assert.NotEmpty(offered);
        foreach (var item in LilySharpLanguageServer.GetOverrideCompletions().Items)
        {
            // The value is the property's kind; a property this test cannot value is a
            // property the editor grew a row for that nobody described — say so.
            string value = item.Label!.EndsWith(".color", StringComparison.Ordinal) ? "red"
                : item.Label.EndsWith(".transparent", StringComparison.Ordinal) ? "true"
                : throw new InvalidOperationException($"no value known for '{item.Label}'");
            Assert.False(string.IsNullOrEmpty(item.Detail), item.Label + " has no help line");
            Assert.NotNull(item.Command);   // colour and true/false enumerate
            AssertCompiles(Book(top: $"override {item.Label} = {value}"), $"`override {item.Label}`");
            AssertCompiles(Book(music: $"c4 d revert {item.Label} e f |"), $"`revert {item.Label}`");
        }
    }

    // ================= the annotation arguments =================

    [Theory]
    [InlineData("feather", "right")]
    [InlineData("feather", "left")]
    [InlineData("bend", "3")]
    public void TheWiderArgumentRows_AreOffered(string family, string argument)
        => Assert.Contains(LilySharpLanguageServer.GetAnnotationArgumentCompletions(family)!.Items,
            i => i.Label == argument);

    [Fact]
    public void ArpeggioBracket_IsOffered_AndCompiles()
    {
        Assert.Contains(LilySharpLanguageServer.GetArticulationCompletions().Items, i => i.Label == "arpeggio(bracket)");
        AssertCompiles(Book(music: "<c e g>4@arpeggio(bracket) d e f |"), "`@arpeggio(bracket)`");
    }

    // ================= session 365: the audit's pick-up box =================
    // (the rows session 364 named and left: the tab row's `as` continuation, the printed
    // ottava spellings, and the last three hand-written tables — the score items, the section
    // directives, the paper `size` key and the tonic signatures — now read from the compiler.)

    [Fact]
    public void TabRow_OffersTheStyleSelectorAfterThePart_AndEachCompiles()
    {
        var text = Book();
        var items = LilySharpLanguageServer.GetTabAttachNameCompletions().Items;
        // The selector rows first, one per compiler style, then the score's continuations.
        var selectors = items.TakeWhile(i => i.Label!.StartsWith("as ", StringComparison.Ordinal)).Select(i => i.Label!).ToList();
        // (…and hara-kiri after them, 2026-11-20: TabRemoveEmptyTests)
        Assert.Equal(LanguageVocabulary.TabStyles.Concat(LanguageVocabulary.TabOctaves).Select(s => "as " + s).Append("as removeEmpty"), selectors);
        Assert.Contains(items, i => i.Label == "staff");
        foreach (string label in selectors)
        {
            // (`as removeEmpty` re-opens the popup on its values, as a staff's: written with one)
            string selector = label == "as removeEmpty" ? label + " true" : label;
            AssertCompiles(Book(items: $"staff m  tab m {selector}"), $"`tab m {selector}`");
            AssertCompiles(Book(items: $"staff m  tab bass5 m {selector}"), $"`tab bass5 m {selector}`");
        }
        // After a tuning: the parts — and the same selectors only where the tuning word also
        // names a part of this book, the clef row's rule read off the same list.
        var afterTuning = LilySharpLanguageServer.GetTabTuningRefCompletions(text, "bass5")
            .Items.Select(i => i.Label).ToList();
        Assert.Equal(["m"], afterTuning);

        string withBass = Book(items: "staff m  tab bass")
                        + "part bass { instrument bass }\nsection A { bass { r1 | } }\n";
        var ambiguous = LilySharpLanguageServer.GetTabTuningRefCompletions(withBass, "bass")
            .Items.Select(i => i.Label).ToList();
        Assert.Contains("bass", ambiguous);
        foreach (string selector in selectors)
            Assert.Contains(selector, ambiguous);
        AssertCompiles(withBass, "`tab bass` naming a part called bass");
    }

    [Theory]
    [InlineData("8va")]
    [InlineData("8vb")]
    [InlineData("15ma")]
    [InlineData("15mb")]
    public void ThePrintedOttavaSpellings_AreOffered_AndEachCompiles(string spelling)
    {
        var item = Assert.Single(LilySharpLanguageServer.GetArticulationCompletions().Items, i => i.Label == spelling);
        Assert.False(string.IsNullOrEmpty(item.Detail), spelling + " has no help line");
        AssertCompiles(Book(music: $"c'4@{spelling} d' e' f'@!{spelling} |"), $"`@{spelling} … @!{spelling}`");
    }

    [Fact]
    public void ScoreBody_ReadsTheCompilersItemList()
    {
        var items = LilySharpLanguageServer.GetScoreBlockCompletions().Items;
        // The compiler's keywords, in its order — then `mix`, the one item whose word is not
        // reserved (MixEditorWordsTests holds it to the parser).
        Assert.Equal([.. LanguageVocabulary.ScoreItemKeywords, MixPlanReader.Keyword], items.Select(i => i.Label));
        Assert.True(items.Length >= 15, $"only {items.Length} score items");
        foreach (var item in items)
        {
            Assert.False(string.IsNullOrEmpty(item.Detail), item.Label + " has no help line");
            Assert.False(string.IsNullOrEmpty(item.InsertText), item.Label + " inserts nothing");
        }
        // The rows that take a part (or a name) re-open the popup; a braced group does not. The
        // two one-staff kinds re-open too, on their optional clef and brace (owner's request
        // 2026-10-24 — GetOneStaffHeadCompletions).
        foreach (string partTaking in new[] { "staff", "tab", "ossia", "chords", "lyrics", "condensedStaff", "combinedStaff" })
            Assert.NotNull(items.Single(i => i.Label == partTaking).Command);
        foreach (string braced in new[] { "grandStaff", "staffGroup", "choirStaff" })
            Assert.Null(items.Single(i => i.Label == braced).Command);
        // (DocKeywordListTests holds the vocabulary itself to ParseRenderItem.)
    }

    [Fact]
    public void SectionHeader_ReadsTheCompilersDirectiveList_AndEachCompiles()
    {
        // A by-part book: the top-level section is a HEADER and offers the directives alone.
        const string groupedByPart = "part m { clef treble section A { c4 d e f | } }\nsection A { ";
        var offered = LilySharpLanguageServer.GetSectionBlockCompletions(groupedByPart, groupedByPart.Length).Items
            .Select(i => i.Label).ToList();
        Assert.Equal(LanguageVocabulary.SectionSettings, offered);

        // …and the parser's own message for a stray item in a section names the same words.
        var stray = SyntaxTree.Parse("section A { \"oops\" m { c4 d e f | } }").Diagnostics
            .Single(d => d.Code == DiagnosticCodes.StrayItemToken);
        foreach (string directive in LanguageVocabulary.SectionSettings)
            Assert.Contains(directive, stray.Message, StringComparison.Ordinal);

        var value = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["partial"] = "4", ["key"] = "g major", ["time"] = "4/4", ["tempo"] = "120",
            ["override"] = "NoteHead.color = red",
        };
        foreach (string directive in LanguageVocabulary.SectionSettings)
        {
            string line = $"{directive} {value[directive]}";
            // A pickup shortens the bar, so the bar-length warnings are not the question here —
            // but the music writes its pickup bar: a full bar under `partial 4` is the pickup and
            // a bar with the bar line between them left out (LYS2017).
            static bool NotABarLength(Diagnostic d)
                => d.Code != DiagnosticCodes.MeasureOverflow && d.Code != DiagnosticCodes.MeasureIncomplete;
            string music = directive == "partial" ? "c4 | d e f g |" : "c4 d e f |";
            var header = Errors($"part m {{ clef treble section A {{ {music} }} }}\nsection A {{ {line} }}\n"
                                + "form { A }\nscore { staff m }").Where(NotABarLength).ToList();
            Assert.True(header.Count == 0, $"`{line}` in a by-part section header is refused: "
                + string.Join(" | ", header.Select(d => $"{d.Code} {d.Message}")));
            var beside = Errors(Book(sectionExtra: line, music: music)).Where(NotABarLength).ToList();
            Assert.True(beside.Count == 0, $"`{line}` beside a by-section part cell is refused: "
                + string.Join(" | ", beside.Select(d => $"{d.Code} {d.Message}")));
        }
    }

    [Fact]
    public void PaperSizeRow_IsTheReadersKey()
    {
        var first = LilySharpLanguageServer.GetPaperBlockCompletions().Items[0];
        Assert.Equal(LanguageVocabulary.PaperSizeKey, first.Label);
        Assert.Equal("size", LanguageVocabulary.PaperSizeKey);
        AssertCompiles(Book(top: "paper { size jisb5 }"), "`paper { size jisb5 }`");
    }

    [Fact]
    public void KeyTonics_DescribeTheCompilersSignature_AndEachCompiles()
    {
        var all = LilySharpLanguageServer.GetKeyTonicCompletions().Items;
        // The fifteen tonics, then `none` — no signature, which takes no mode (2026-11-15).
        Assert.Equal(KeySignatureSyntax.NoneWord, all[^1].Label);
        AssertCompiles(Book(top: $"key {all[^1].Label}"), $"`key {all[^1].Label}`");
        var items = all[..^1];
        Assert.Equal(15, items.Length);
        // The counts are KeySpelling's, pinned on the three the circle's ends and centre give.
        Assert.Contains("0 ♯/♭", items.Single(i => i.Label == "c").Detail);
        Assert.Contains("7 ♯", items.Single(i => i.Label == "cis").Detail);
        Assert.Contains("6 ♯", items.Single(i => i.Label == "fis").Detail);
        Assert.Contains("7 ♭", items.Single(i => i.Label == "ces").Detail);
        Assert.Contains("1 ♭", items.Single(i => i.Label == "f").Detail);
        foreach (var item in items)
            AssertCompiles(Book(top: $"key {item.Label} major"), $"`key {item.Label} major`");
    }
}
