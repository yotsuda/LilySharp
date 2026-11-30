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
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using LilySharp.Lsp;
using LilySharp.Lsp.Protocol;
using Xunit;
using CompletionParams = LilySharp.Lsp.Protocol.CompletionParams;
using DidOpenTextDocumentParams = LilySharp.Lsp.Protocol.DidOpenTextDocumentParams;
using Position = LilySharp.Lsp.Protocol.Position;
using TextDocumentIdentifier = LilySharp.Lsp.Protocol.TextDocumentIdentifier;
using TextDocumentItem = LilySharp.Lsp.Protocol.TextDocumentItem;

namespace LilySharp.Tests.Lsp;

/// <summary>
/// The editor's words for <c>mix { }</c> (docs/mix-engine-design.md §6, step 3-4): what the
/// popup offers at each place of a mix, what a word says under the pointer, and how the block
/// is painted — by the language server's tokens and by the grammar. What a mix MEANS is
/// <c>MixBlockTests</c>'; every list here is held to that reading (what is offered parses clean).
/// </summary>
[Trait("Category", "Unit")]
public class MixEditorWordsTests
{
    private const string Body =
        "part melody { clef treble }\npart bass { clef bass }\n"
        + "chords harmony { section A { C | } }\n"
        + "lyrics words { section A { la la la la } }\n"
        + "section A { melody { c'4 d e f | } bass { c1 | } }\nform { A }\n";

    private const string Score = "score { chords harmony  staff melody  staff bass }\n";

    private static readonly Uri DocUri = new("file:///mix-words.lys");

    private static LilySharpLanguageServer Open(string text)
    {
        var server = new LilySharpLanguageServer(Stream.Null, Stream.Null);
        server.DidOpen(new DidOpenTextDocumentParams
        {
            TextDocument = new TextDocumentItem { Uri = DocUri, Text = text, LanguageId = "lilysharp", Version = 1 },
        });
        return server;
    }

    /// <summary>The items offered at ‸, in the order the editor lists them.</summary>
    private static CompletionItem[] Items(string marked)
    {
        int offset = marked.IndexOf('‸');
        string text = marked.Remove(offset, 1);
        var (line, character) = LilySharpLanguageServer.GetLineAndCharacter(text, offset);
        return [.. (Open(text).Completion(new CompletionParams
        {
            TextDocument = new TextDocumentIdentifier { Uri = DocUri },
            Position = new Position(line, character),
        })?.Items ?? [])
            .OrderBy(i => i.SortText ?? i.Label!, StringComparer.Ordinal)];
    }

    private static string[] Offered(string marked) => [.. Items(marked).Select(i => i.Label!)];

    private static string[] Codes(string source)
    {
        var tree = SyntaxTree.Parse(source);
        return [.. tree.Diagnostics.Concat(SemanticValidation.Run(tree)).Select(d => d.Code + " " + d.Message)];
    }

    private static void Clean(string source) => Assert.True(Codes(source).Length == 0, string.Join(" | ", Codes(source)));

    // ================================================================================
    // Where the caret is
    // ================================================================================

    [Theory]
    [InlineData("mix ", "AfterMixKeyword")]
    [InlineData("tempo 120\nmix ", "AfterMixKeyword")]
    [InlineData("mix st", "AfterMixKeyword")]
    [InlineData("score { mix ", "AfterMixBlockRef")]
    [InlineData("score { staff m  mix st", "AfterMixBlockRef")]
    [InlineData("score live {\n  mix ", "AfterMixBlockRef")]
    [InlineData("mix { ", "MixBlock")]
    [InlineData("mix {\n  mel", "MixBlock")]
    [InlineData("mix stage { melody ", "MixBlock")]
    [InlineData("mix { melody volume -3dB ", "MixBlock")]
    [InlineData("mix { melody volume -3dB\n  ", "MixBlock")]
    [InlineData("mix { chords harmony ", "MixBlock")]
    [InlineData("mix { voice melody ", "MixBlock")]
    [InlineData("score { mix stage { bass ", "MixBlock")]
    [InlineData("score { staff m  mix { ", "MixBlock")]
    [InlineData("mix { melody volume ", "AfterMixVolume")]
    [InlineData("mix { melody volume -3", "AfterMixVolume")]
    [InlineData("mix { melody volume +", "AfterMixVolume")]
    [InlineData("mix { melody pan ", "AfterMixPan")]
    [InlineData("mix { melody volume -3dB pan 2", "AfterMixPan")]
    [InlineData("mix { voice ", "AfterMixVoice")]
    [InlineData("mix { voice mel", "AfterMixVoice")]
    [InlineData("mix { chords ", "AfterMixChords")]
    public void TheCaretsPlaceInAMix(string text, string context)
        => Assert.Equal(context, LilySharpLanguageServer.GetCompletionContext(text, text.Length).ToString());

    /// <summary><c>mix</c> is no reserved word: a part of that name keeps its header, its music
    /// and its rows in a score, and a singer's setting keeps its spelling.</summary>
    [Theory]
    [InlineData("part mix { ")]
    [InlineData("part mix \"Mixer\" { ")]
    [InlineData("section A { mix { ")]
    [InlineData("score { staff mix ")]
    [InlineData("score { tab mix ")]
    [InlineData("title \"the mix ")]
    [InlineData("section A { m { c4 d mix ")]
    public void APartNamedMix_IsNotTheBlock(string text)
        => Assert.DoesNotContain("Mix", LilySharpLanguageServer.GetCompletionContext(text, text.Length).ToString());

    // ================================================================================
    // What is offered
    // ================================================================================

    [Fact]
    public void AnEmptyBlock_OffersTheFilesLines()
    {
        Assert.Equal(["melody", "bass", "chords", "voice", "audio", "score"], Offered("mix m { ‸ }\n" + Body + Score));
        // No chord track, nothing sung: neither word.
        Assert.Equal(["m", "audio", "score"],
            Offered("mix x { ‸ }\npart m\nsection A { m { c'1 | } }\nform { A }\nscore { staff m }\n"));
        // The file's one part has no name: its row is `part`.
        Assert.Equal(["part", "audio", "score"], Offered("mix m { ‸ }\nsection A { c'1 | }\nform { A }\n"));
    }

    [Fact]
    public void AfterALine_ItsSettingsComeFirst_ThenTheLinesNotWrittenYet()
    {
        Assert.Equal(["volume", "pan", "off", "on", "bass", "chords", "voice", "audio", "score"],
            Offered("mix m { melody ‸ }\n" + Body + Score));
        Assert.Equal(["pan", "off", "on", "bass", "chords", "voice", "audio", "score"],
            Offered("mix m { melody volume -3dB ‸ }\n" + Body + Score));
        // Its switch once (owner's decision 2026-11-28), and not the score's or the recording's.
        Assert.Equal(["volume", "pan", "bass", "chords", "voice", "audio", "score"],
            Offered("mix m { melody off ‸ }\n" + Body + Score));
        Assert.Equal(["volume", "pan", "melody", "bass", "chords", "voice", "audio"],
            Offered("mix m { score ‸ }\n" + Body + Score));
        // …in a score's own block too, `score` the keyword notwithstanding.
        Assert.Equal(["volume", "pan", "melody", "bass", "chords", "voice", "audio"],
            Offered("mix m { melody volume -3dB }\n" + Body + "score { mix m { score ‸ }  chords harmony  staff melody  staff bass }\n"));
        Assert.Equal(["bass", "chords", "voice", "audio"],
            Offered("mix m { melody volume -3dB pan 20L  score volume 0dB pan C ‸ }\n" + Body + Score));
        // A row further down is the same row's: a mix is cut by its words, not by its lines.
        Assert.Equal(["pan", "off", "on", "bass", "chords", "voice", "audio", "score"],
            Offered("mix m {\n  melody volume -3dB\n  ‸\n}\n" + Body + Score));
        // The named track and the part a voice sings are lines like a part.
        Assert.Equal("volume", Offered("mix m { chords harmony ‸ }\n" + Body + Score)[0]);
        Assert.Equal("volume", Offered("mix m { voice melody ‸ }\n" + Body + Score)[0]);
    }

    [Fact]
    public void AfterVoiceAndChords_TheNamesTheyTake()
    {
        Assert.Equal(["melody", "bass"], Offered("mix m { voice ‸ }\n" + Body + Score));
        Assert.Equal(["bass"], Offered("mix m { voice melody volume 0dB  voice ‸ }\n" + Body + Score));
        Assert.Equal(["harmony"], Offered("mix m { chords ‸ }\n" + Body + Score));
        // The unnamed track's row is `chords` alone: its settings follow the word.
        Assert.Equal(["volume", "pan", "off", "on"],
            Offered("mix m { chords ‸ }\nchords { section A { C | } }\nsection A { c'1 | }\nform { A }\n"));
        // …and the unnamed part's voice is `voice` alone.
        Assert.Equal(["volume", "pan", "off", "on"],
            Offered("mix m { voice ‸ }\nlyrics { section A { la } }\nsection A { c'1 | }\nform { A }\n"));
    }

    [Fact]
    public void EveryWordOfferedInABlock_IsOneTheReaderTakes()
    {
        string doc = Body + Score;
        foreach (string line in Offered("mix m { ‸ }\n" + doc))
        {
            string row = line switch
            {
                "voice" => "voice " + Offered("mix m { voice ‸ }\n" + doc)[0],
                "chords" => "chords " + Offered("mix m { chords ‸ }\n" + doc)[0],
                _ => line,
            };
            foreach (string volume in Offered($"mix m {{ {row} volume ‸ }}\n" + doc))
                Clean($"mix m {{ {row} volume {volume} }}\n" + doc);
            foreach (string pan in Offered($"mix m {{ {row} pan ‸ }}\n" + doc))
                Clean($"mix m {{ {row} pan {pan} }}\n" + doc);
        }
        Assert.Contains("0dB", Offered("mix m { melody volume ‸ }\n" + doc));
        Assert.Contains("C", Offered("mix m { melody pan ‸ }\n" + doc));
    }

    /// <summary>A level starts with a sign, which the editor's word does not hold: the item
    /// names the run it replaces, or <c>-3</c> would be completed to <c>--3dB</c>.</summary>
    [Fact]
    public void ALevel_ReplacesTheWholeRunBeingTyped()
    {
        string marked = "mix m { melody volume -3‸ }\n" + Body + Score;
        var item = Items(marked).Single(i => i.Label == "-3dB");
        Assert.Equal("-3dB", item.TextEdit!.NewText);
        Assert.Equal("-3dB", item.FilterText);
        int caret = marked.IndexOf('‸');
        static (int, int) At(Position p) => (p.Line, p.Character);
        Assert.Equal((0, caret - 2), At(item.TextEdit.Range.Start));
        Assert.Equal((0, caret), At(item.TextEdit.Range.End));
        // With nothing typed the run is empty, at the caret.
        var fresh = Items("mix m { melody volume ‸ }\n" + Body + Score).First();
        Assert.Equal("0dB", fresh.Label);
        Assert.Equal((0, caret - 2), At(fresh.TextEdit!.Range.Start));
        Assert.Equal((0, caret - 2), At(fresh.TextEdit.Range.End));
        Assert.Contains("%", Items(marked).Single(i => i.Label == "-6dB").Detail);
        Assert.Contains("Silent", Items(marked).Single(i => i.Label == "-60dB").Detail);
    }

    [Fact]
    public void AfterTheTopLevelsWord_TheBlockForms_AndEachParses()
    {
        // Every mix has a name (owner's decision 2026-11-28): no form writes a block without one.
        var items = Items("mix ‸\n" + Body + Score);
        Assert.Equal(["NAME { }", "NAME { … }"], items.Select(i => i.Label));
        Assert.All(items, i => Assert.Equal(InsertTextFormat.Snippet, i.InsertTextFormat));
        // Each form's first stop is the name — one no mix of the file has, to keep or type over…
        Assert.Equal("${1:mix1} {\n  $0\n}", items[0].InsertText);
        Assert.StartsWith("${1:mix1} {\n", items[1].InsertText);
        // …and the rows' stops count on from it.
        Assert.Contains("\n  melody volume ${2:0dB}", items[1].InsertText);
        Assert.Contains("\n  bass volume ${3:0dB}", items[1].InsertText);
        Assert.Contains("\n  chords harmony volume ${4:0dB}", items[1].InsertText);
        Assert.DoesNotContain("${5:", items[1].InsertText);
        static string Accepted(string snippet, string rows = "")
            => Regex.Replace(snippet, @"\$\{\d+:([^}]*)\}", "$1").Replace("$0", rows);
        // The filled form writes every part and chord track at the written level.
        string filled = Accepted(items[1].InsertText!);
        Assert.StartsWith("mix1 {", filled);
        Assert.Contains("melody volume 0dB", filled);
        Assert.Contains("bass volume 0dB", filled);
        Assert.Contains("chords harmony volume 0dB", filled);
        Clean("mix " + filled + "\n" + Body + Score);
        var plan = MixPlanReader.Named(SyntaxTree.Parse("mix " + filled + "\n" + Body + Score).GetRoot(), "mix1")!;
        Assert.Equal(3, plan.Rows.Count);
        Assert.All(plan.Rows, r => Assert.Equal(1.0, r.Value.Gain));
        Clean("mix " + Accepted(items[0].InsertText!, "melody volume 0dB") + "\n" + Body + Score);
        // …and a score sounds with what was accepted by the name it was given.
        Clean("mix " + filled + "\n" + Body + "score { mix mix1  chords harmony  staff melody  staff bass }\n");
        // The name offered is the next one free.
        Assert.All(Items("mix ‸\nmix mix1 { melody volume 0dB }\n" + Body + Score),
            i => Assert.StartsWith("${1:mix2} {", i.InsertText));
        // A file with no part to fill in offers no filled form.
        Assert.Equal(["NAME { }"], Offered("mix ‸\n"));
        // Before a block already written the word typed is its name: no form writes a second one.
        Assert.Empty(Offered("mix ‸ { melody volume 0dB }\n" + Body + Score));
    }

    [Fact]
    public void InAScore_AfterTheWord_TheFilesNamedMixes_AndNoBlock()
    {
        string mixes = "mix stage { melody volume 0dB }\nmix quiet { bass volume -6dB }\n";
        // (no `{ }` form: a score's item with no name is refused as a top-level block is)
        Assert.Equal(["stage", "quiet"],
            Offered(mixes + Body + "score { mix ‸  staff melody }\n"));
        foreach (string name in new[] { "stage", "quiet" })
            Clean(mixes + Body + $"score {{ mix {name}  staff melody }}\n");
        Clean(mixes + Body + "score { mix stage { bass volume +3dB }  staff melody }\n");
        // Before rows already written, the names all the same: the name is what the item lacks.
        Assert.Equal(["stage", "quiet"],
            Offered(mixes + Body + "score { mix ‸ { bass volume +3dB }  staff melody }\n"));
        // A top-level block with no name is none of the file's mixes: there is nothing to call it by.
        Assert.Equal(["stage", "quiet"],
            Offered("mix { melody volume -1dB }\n" + mixes + Body + "score { mix ‸  staff melody }\n"));
        Assert.Empty(Offered("mix { melody volume -1dB }\n" + Body + "score { mix ‸  staff melody }\n"));
    }

    [Fact]
    public void TheWordItself_IsOfferedAtTheTopLevelAndAmongAScoresItems()
    {
        var top = Items("‸\n" + Body + Score).Single(i => i.Label == "mix");
        Assert.NotNull(top.Command);
        Assert.False(string.IsNullOrEmpty(top.Detail));
        var inScore = Items(Body + "score { staff melody ‸ }\n").Single(i => i.Label == "mix");
        Assert.NotNull(inScore.Command);
        // …and the popup it re-opens is the one of its place.
        Assert.Equal("AfterMixKeyword", LilySharpLanguageServer.GetCompletionContext("mix ", 4).ToString());
        // The score item is one the parser takes where the list offers it.
        Assert.Equal(MixPlanReader.Keyword, LilySharpLanguageServer.GetScoreBlockCompletions().Items[^1].Label);
        Clean("mix stage { melody volume 0dB }\n" + Body + "score { staff melody  mix stage }\n");
    }

    // ================================================================================
    // Hover
    // ================================================================================

    private static string? HoverAt(string doc, string needle, int into = 0)
    {
        int at = doc.IndexOf(needle, StringComparison.Ordinal) + into;
        int line = doc[..at].Count(ch => ch == '\n');
        int col = at - (doc.LastIndexOf('\n', Math.Max(0, at - 1)) + 1);
        return Open(doc).Hover(new TextDocumentPositionParams
        {
            TextDocument = new TextDocumentIdentifier { Uri = DocUri },
            Position = new Position(line, col),
        })?.Contents.Value;
    }

    private const string Mixed =
        "mix room { melody volume -6dB pan 20L  score volume 0dB }\n"
        + "mix stage { melody volume -60dB  chords harmony pan C  voice melody volume +6dB  audio pan 100R }\n"
        + Body
        + "score { mix room  chords harmony  staff melody  staff bass }\n"
        + "score live { mix stage  staff melody }\n"
        + "score lesson { mix stage { bass volume +3dB }  staff bass }\n";

    [Fact]
    public void Hover_TheBlocksWord_SaysWhichMixItIs()
    {
        Clean(Mixed);
        string? room = HoverAt(Mixed, "mix room {", 1);
        Assert.StartsWith("**Mix** `room` — a named mix", room);
        Assert.Contains("`volume`", room);
        Assert.Contains("Used by the unnamed score.", room);

        string? named = HoverAt(Mixed, "mix stage {", 1);
        Assert.StartsWith("**Mix** `stage` — a named mix", named);
        Assert.Contains("Used by `live`, `lesson`.", named);
        // The name answers as the word does.
        Assert.Equal(named, HoverAt(Mixed, "stage {", 2));
        Assert.Contains("No score names it yet.",
            HoverAt("mix spare { melody volume 0dB }\n" + Body + Score, "mix spare", 1));

        string? live = HoverAt(Mixed, "mix stage  staff", 1);
        Assert.StartsWith("**Mix** — this score sounds with the mix `stage`.", live);
        Assert.Contains("`melody volume -60dB`", live);
        Assert.Contains("`chords harmony pan C`", live);

        string? lesson = HoverAt(Mixed, "mix stage { bass", 1);
        Assert.Contains("the rows written here laid over it", lesson);
        Assert.Contains("`bass volume +3dB`", lesson);
        Assert.Contains("`melody volume -60dB`", lesson);
    }

    /// <summary>A block with no name (refused, LYS9211) says so under the pointer, at the top
    /// level and in a score alike — and says of no score that it sounds with it.</summary>
    [Fact]
    public void Hover_TheWordOfABlockWithNoName_SaysItHasNone()
    {
        string top = "mix { melody volume -6dB pan 20L }\n" + Body + Score;
        string? file = HoverAt(top, "mix {", 1);
        Assert.StartsWith("**Mix** — a mix has a name", file);
        Assert.Contains("This block has none, so no score sounds with it", file);
        Assert.Contains("a score that names no mix sounds as written", file);
        Assert.DoesNotContain("the file's mix", file);
        Assert.DoesNotContain("It sounds with", file);

        string item = "mix stage { melody volume 0dB }\n" + Body + "score loud { mix { bass volume +3dB }  staff melody  staff bass }\n";
        Assert.Equal(file, HoverAt(item, "mix { bass", 1));
        // Its rows answer as any block's do.
        Assert.Contains("**Line** `melody`", HoverAt(top, "melody volume -6dB"));
        Assert.StartsWith("**volume** `+3dB`", HoverAt(item, "+3dB", 1));
    }

    [Fact]
    public void Hover_ARowsWords_SayTheLineTheSettingAndTheLevel()
    {
        Assert.Contains("**Line** `melody`", HoverAt(Mixed, "melody volume -6dB"));
        Assert.Contains("**Line** `chords harmony`", HoverAt(Mixed, "chords harmony pan", 1));
        Assert.Contains("**Line** `chords harmony`", HoverAt(Mixed, "harmony pan C", 1));
        Assert.Contains("**Line** `voice melody`", HoverAt(Mixed, "voice melody", 1));
        Assert.Contains("**Line** `audio`", HoverAt(Mixed, "audio pan", 1));
        Assert.Contains("**Line** `score`", HoverAt(Mixed, "score volume", 1));
        Assert.Contains("everything but the recording", HoverAt(Mixed, "score volume", 1));

        Assert.StartsWith("**volume** — the line's fader", HoverAt(Mixed, "volume -6dB", 1));
        Assert.StartsWith("**pan** — where the line stands", HoverAt(Mixed, "pan 20L", 1));

        Assert.Equal("**volume** `-6dB` — 50% of the written level (`0dB` is as written, `+6dB` the top of the fader).",
            HoverAt(Mixed, "-6dB", 1));
        Assert.Contains("100% of the written level", HoverAt(Mixed, "0dB }", 1));
        Assert.Contains("200% of the written level", HoverAt(Mixed, "+6dB", 1));
        Assert.Contains("silent", HoverAt(Mixed, "-60dB", 1));
        Assert.Equal("**pan** `20L` — 20 of 100 toward the left speaker.", HoverAt(Mixed, "20L", 1));
        Assert.Equal("**pan** `100R` — 100 of 100 toward the right speaker.", HoverAt(Mixed, "100R", 1));
        Assert.Equal("**pan** `C` — the middle.", HoverAt(Mixed, "pan C", 4));
        // A value the reader refuses says what the setting takes.
        Assert.StartsWith("**volume** — the line's fader",
            HoverAt("mix m { melody volume loud }\n" + Body + Score, "loud", 1));
    }

    // ================================================================================
    // Colours: the language server's tokens
    // ================================================================================

    private const int Keyword = 0, Number = 2, Pitch = 6, Part = 9, Section = 10;

    private static (string Text, int Type)[] Tokens(string source, string within)
    {
        int from = source.IndexOf(within, StringComparison.Ordinal), to = from + within.Length;
        var lineStarts = new[] { 0 }.Concat(Regex.Matches(source, "\n").Select(m => m.Index + 1)).ToArray();
        return [.. LilySharpLanguageServer.CollectSemanticTokens(SyntaxTree.Parse(source).GetRoot(), source)
            .Select(t => (Start: lineStarts[t.Line] + t.Character, t.Length, t.TokenType))
            .Where(t => t.Start >= from && t.Start < to)
            .Select(t => (source.Substring(t.Start, t.Length), t.TokenType))];
    }

    [Fact]
    public void Tokens_ABlockIsPaintedByItsWords()
    {
        string block = "mix stage { melody volume -3.5dB pan 20L  chords harmony pan C  voice bass volume +6dB  audio volume 0dB  score pan 100R }";
        string source = block + "\n" + Body + "score { mix stage  staff melody }\n";
        Clean(source);
        Assert.Equal(
        [
            ("mix", Keyword), ("stage", Section),
            ("melody", Part), ("volume", Keyword), ("-3.5dB", Number), ("pan", Keyword), ("20L", Number),
            ("chords", Keyword), ("harmony", Part), ("pan", Keyword), ("C", Number),
            ("voice", Keyword), ("bass", Part), ("volume", Keyword), ("+6dB", Number),
            ("audio", Keyword), ("volume", Keyword), ("0dB", Number),
            ("score", Keyword), ("pan", Keyword), ("100R", Number),
        ], Tokens(source, block));
        // A score's reference is painted as the name it resolves to.
        Assert.Equal([("mix", Keyword), ("stage", Section)], Tokens(source, "mix stage  staff").Take(2));
    }

    /// <summary>What does not resolve, or does not read, stays plain beside its squiggle — and
    /// nothing of the music's is painted inside the block (a part named <c>c</c> is no pitch).</summary>
    [Fact]
    public void Tokens_WhatTheFileDoesNotHave_StaysPlain()
    {
        string block = "mix m { nobody volume -3dB  melody volume loud pan 300L  chords nothing pan C }";
        string source = block + "\n" + Body + "score { mix absent  staff melody }\n";
        Assert.Equal(
        [
            ("mix", Keyword), ("m", Section),
            ("volume", Keyword), ("-3dB", Number),
            ("melody", Part), ("volume", Keyword), ("pan", Keyword),
            ("chords", Keyword), ("pan", Keyword), ("C", Number),
        ], Tokens(source, block));
        Assert.Equal([("mix", Keyword)], Tokens(source, "mix absent"));

        string pitched = "mix m { c volume -3dB  d pan C }";
        string named = pitched + "\npart c\npart d\nsection A { c { c'1 | } d { d'1 | } }\nform { A }\nscore { staff c  staff d }\n";
        Clean(named);
        Assert.DoesNotContain(Tokens(named, pitched), t => t.Type == Pitch);
        Assert.Equal(["c", "d"], Tokens(named, pitched).Where(t => t.Type == Part).Select(t => t.Text));
    }

    /// <summary>A block with no name is refused (LYS9211) and painted all the same, at the top
    /// level and as a score's item: its rows are read as any block's.</summary>
    [Fact]
    public void Tokens_ABlockWithNoName_IsStillPaintedByItsWords()
    {
        string top = "mix { melody volume -3.5dB pan 20L  chords harmony pan C  nobody volume 0dB  score pan 100R }";
        string item = "mix { bass volume +6dB  voice melody pan loud }";
        string source = top + "\n" + Body + "score { " + item + "  staff melody  staff bass }\n";
        Assert.Equal(
        [
            ("mix", Keyword),
            ("melody", Part), ("volume", Keyword), ("-3.5dB", Number), ("pan", Keyword), ("20L", Number),
            ("chords", Keyword), ("harmony", Part), ("pan", Keyword), ("C", Number),
            ("volume", Keyword), ("0dB", Number),
            ("score", Keyword), ("pan", Keyword), ("100R", Number),
        ], Tokens(source, top));
        Assert.Equal(
        [
            ("mix", Keyword),
            ("bass", Part), ("volume", Keyword), ("+6dB", Number),
            ("voice", Keyword), ("melody", Part), ("pan", Keyword),
        ], Tokens(source, item));
    }

    [Fact]
    public void Tokens_APartNamedMix_IsStillAPart()
    {
        string source = "part mix\nsection A { mix { c'1 | } }\nform { A }\nscore { staff mix }\n";
        Clean(source);
        var tokens = Tokens(source, source);
        Assert.DoesNotContain(tokens, t => t.Text == "mix" && t.Type == Keyword);
        Assert.Equal(3, tokens.Count(t => t.Text == "mix" && t.Type == Part));
    }

    // ================================================================================
    // Colours: the grammar
    // ================================================================================

    private static string GrammarPath => Path.Combine(CollectResumeTests.FindRepoRoot(),
        "editors", "vscode", "syntaxes", "lilysharp.tmLanguage.json");

    /// <summary>The grammar's <c>mix-block</c> is a region of its own among the top-level
    /// patterns, and its words are the reader's: the settings, the lines that are words of the
    /// language, and values the reader takes.</summary>
    [Fact]
    public void TheGrammarsMixBlock_ColoursTheReadersWords()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(GrammarPath));
        var repository = doc.RootElement.GetProperty("repository");
        Assert.Contains("#mix-block", doc.RootElement.GetProperty("patterns").EnumerateArray()
            .Select(p => p.TryGetProperty("include", out var i) ? i.GetString() : null));

        var region = repository.GetProperty("mix-block");
        string begin = region.GetProperty("begin").GetString()!;
        Assert.Equal("\\}", region.GetProperty("end").GetString());
        foreach (string opener in new[] { "mix {", "mix stage {", "score live { mix stage { bass volume +6dB }", "mix{" })
            Assert.Matches(begin, opener);
        Assert.Equal("stage", Regex.Match("mix stage {", begin).Groups[2].Value);
        // A part named mix keeps its header; a singer's setting and a bare reference open nothing.
        foreach (string other in new[] { "part mix {", "part\tmix {", "mix.Sweet 3", "score { mix stage  staff melody }", "remix {" })
            Assert.DoesNotMatch(begin, other);

        var rules = region.GetProperty("patterns").EnumerateArray()
            .Where(p => p.TryGetProperty("match", out _))
            .Select(p => p.GetProperty("match").GetString()!).ToList();
        static string[] Words(string rule) => Regex.Match(rule, @"\(([a-z|]+)\)").Groups[1].Value.Split('|');

        // The bare-setting rule names exactly the reader's settings…
        string settings = Assert.Single(rules, r => r.Contains("(volume|", StringComparison.Ordinal));
        Assert.Equal(MixPlanReader.Settings.OrderBy(s => s, StringComparer.Ordinal), Words(settings).OrderBy(s => s, StringComparer.Ordinal));
        // …the line rule exactly the lines that are words (a part's name is the writer's)…
        string lines = Assert.Single(rules, r => r.Contains("(voice|", StringComparison.Ordinal));
        Assert.Equal(
            new[] { MixPlanReader.VoiceWord, MixPlanReader.ChordsWord, MixPlanReader.RecordingWord, MixPlanReader.ScoreWord }
                .OrderBy(s => s, StringComparer.Ordinal),
            Words(lines).OrderBy(s => s, StringComparer.Ordinal));
        // …and each setting's own rule takes the values the reader takes, and no other.
        string volume = Assert.Single(rules, r => r.Contains("(volume)", StringComparison.Ordinal));
        string pan = Assert.Single(rules, r => r.Contains("(pan)", StringComparison.Ordinal));
        string file = Body + Score;
        foreach (string value in new[] { "0dB", "-3dB", "+2.5dB", "-60dB", "6dB", "-3db", "-3", "3dBs", "loud", "-.5dB", "1e1dB" })
            Assert.Equal(Codes($"mix m {{ melody volume {value} }}\n" + file).Length == 0 || value is "-61dB",
                Regex.Match($"volume {value}", volume) is { Success: true } m && m.Groups[2].Value == value);
        foreach (string value in new[] { "C", "20L", "100R", "1L", "c", "L20", "20", "20l", "center" })
            Assert.Equal(Codes($"mix m {{ melody pan {value} }}\n" + file).Length == 0,
                Regex.Match($"pan {value}", pan) is { Success: true } m && m.Groups[2].Value == value);
        // None of these words is reserved: only a rule that knows it is inside the block may paint them.
        foreach (string word in MixPlanReader.Settings.Append(MixPlanReader.RecordingWord)
                     .Append(MixPlanReader.Keyword))
            Assert.Equal(SyntaxKind.Identifier, new LilySharp.Core.Parser.Lexer(word).ScanAllTokens().First().Kind);
    }
}
