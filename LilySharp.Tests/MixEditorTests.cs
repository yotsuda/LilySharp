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
using System.Linq;
using LilySharp.Core.Editing;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A line's volume and place written back into the file's <c>mix</c>
/// (docs/mix-engine-design.md §4.2: the preview's fader rewrites the block of the mix chosen) —
/// <see cref="MixEditor"/>: which block, where in it, and that the text written reads back as
/// what was asked, with every other line as it was.
/// </summary>
[Trait("Category", "Unit")]
public class MixEditorTests
{
    private const string Body =
        "part melody { clef treble }\npart bass { clef bass }\n"
        + "chords harmony { section A { C | } }\n"
        + "section A { melody { c'4 d e f | } bass { c1 | } }\nform { A }\n";

    private const string Score = "score { chords harmony  staff melody  staff bass }\n";

    private static MixLine Part(string name) => new(MixLineKind.Part, name);

    private static RenderSpec? ScoreOf(SyntaxTree tree, string score) =>
        RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), score);

    /// <summary>The text after the edit — which must then read cleanly, say what was asked of
    /// <paramref name="line"/> in the mix heard, and leave every other line of it as it was.</summary>
    private static string Write(string source, MixLine line, double? volume, double? pan, string score = "", string? mix = null)
    {
        var tree = SyntaxTree.Parse(source);
        var before = MixPlanReader.Heard(tree.GetRoot(), ScoreOf(tree, score), mix);
        var result = MixEditor.Set(tree, ScoreOf(tree, score), mix, line, volume, pan);
        Assert.Null(result.Error);
        string text = source;
        int last = int.MaxValue;
        foreach (var e in result.Edits.Reverse())
        {
            Assert.True(e.End <= last, "the edits stand apart, in source order");
            last = e.Start;
            text = text[..e.Start] + e.NewText + text[e.End..];
        }
        // (it brings no diagnostic the text did not have: a book with no score still says so)
        var after = SyntaxTree.Parse(text);
        var had = tree.Diagnostics.Concat(SemanticValidation.Run(tree)).Select(d => d.Code).ToArray();
        var problems = after.Diagnostics.Concat(SemanticValidation.Run(after)).ToArray();
        Assert.True(problems.Select(d => d.Code).SequenceEqual(had), text + "\n" + string.Join(" | ", problems.Select(d => d.Code + " " + d.Message)));
        var heard = MixPlanReader.Heard(after.GetRoot(), ScoreOf(after, score), mix);
        var strip = heard.Of(line);
        if (volume is { } db)
            Assert.Equal(Math.Round(db, 1), strip.VolumeDb);
        else
            Assert.Equal(before.Of(line).VolumeDb, strip.VolumeDb);
        if (pan is { } place)
            Assert.Equal(Math.Round(place, 2), strip.Pan!.Value, 9);
        else
            Assert.Equal(before.Of(line).Pan, strip.Pan);
        foreach (var row in before.Rows.Where(r => r.Key != line))
            Assert.Equal(row.Value, heard.Of(row.Key));
        Assert.Equal(before.Rows.Count + (before.Rows.Any(r => r.Key == line) ? 0 : 1), heard.Rows.Count);
        return text;
    }

    // ================================================================================
    // Where in the block
    // ================================================================================

    [Fact]
    public void AValueWritten_IsReplacedWhereItStands()
    {
        string doc = "mix { melody volume -3dB pan 20L  bass volume +2dB }\n" + Body + Score;
        Assert.StartsWith("mix { melody volume -7.5dB pan 20L  bass volume +2dB }\n", Write(doc, Part("melody"), -7.5, null));
        Assert.StartsWith("mix { melody volume -3dB pan 35R  bass volume +2dB }\n", Write(doc, Part("melody"), null, 0.35));
        Assert.StartsWith("mix { melody volume 0dB pan C  bass volume +2dB }\n", Write(doc, Part("melody"), 0, 0));
        // A level is written to a tenth, a place to a hundredth; the ends of the fader as they are spelled.
        Assert.StartsWith("mix { melody volume -3dB pan 20L  bass volume -60dB }\n", Write(doc, Part("bass"), -60, null));
        Assert.StartsWith("mix { melody volume -3dB pan 20L  bass volume +6dB }\n", Write(doc, Part("bass"), 6, null));
        Assert.StartsWith("mix { melody volume -3.3dB pan 100L  bass volume +2dB }\n", Write(doc, Part("melody"), -3.26, -1));
    }

    [Fact]
    public void ASettingTheRowDoesNotWrite_GoesAfterItsLastWord()
    {
        string doc = "mix {\n  melody volume -3dB\n  bass pan 10R\n}\n" + Body + Score;
        Assert.StartsWith("mix {\n  melody volume -3dB pan 40L\n  bass pan 10R\n}\n", Write(doc, Part("melody"), null, -0.4));
        Assert.StartsWith("mix {\n  melody volume -3dB\n  bass pan 10R volume +1dB\n}\n", Write(doc, Part("bass"), 1, null));
        // Both at once: the one written is replaced, the other added.
        Assert.StartsWith("mix {\n  melody volume -9dB pan 5R\n  bass pan 10R\n}\n", Write(doc, Part("melody"), -9, 0.05));
    }

    [Fact]
    public void ALineWithNoRow_GetsOne_OnALineOfItsOwnWhereTheBlockSpansLines()
    {
        string lines = "mix {\n    melody volume -3dB\n}\n" + Body + Score;
        Assert.StartsWith("mix {\n    melody volume -3dB\n    bass volume -6dB pan 30R\n}\n", Write(lines, Part("bass"), -6, 0.3));
        // An empty block: one step in from the line it opens on.
        string empty = "  mix {\n  }\n" + Body + Score;
        Assert.StartsWith("  mix {\n    bass pan 30R\n  }\n", Write(empty, Part("bass"), null, 0.3));
        // On one line: before the brace, two blanks from the row before it.
        string one = "mix { melody volume -3dB }\n" + Body + Score;
        Assert.StartsWith("mix { melody volume -3dB   bass volume -6dB }\n", Write(one, Part("bass"), -6, null));
        Assert.StartsWith("mix { bass volume -6dB }\n", Write("mix { }\n" + Body + Score, Part("bass"), -6, null));
        Assert.StartsWith("mix { bass volume -6dB }\n", Write("mix {}\n" + Body + Score, Part("bass"), -6, null));
        // The brace after a row on the last line: the row goes before it there.
        string tail = "mix {\n  melody volume -3dB }\n" + Body + Score;
        Assert.StartsWith("mix {\n  melody volume -3dB   bass volume -6dB }\n", Write(tail, Part("bass"), -6, null));
    }

    [Fact]
    public void EveryKindOfLine_IsSpelledAsARowSpellsIt()
    {
        string doc = "mix {\n  melody volume -3dB\n}\n" + Body + Score;
        Assert.Contains("\n  chords harmony volume -6dB\n}", Write(doc, new MixLine(MixLineKind.Chords, "harmony"), -6, null));
        Assert.Contains("\n  voice melody pan 10L\n}", Write(doc, new MixLine(MixLineKind.Voice, "melody"), null, -0.1));
        Assert.Contains("\n  recording volume +3dB\n}", Write(doc, MixLine.Recording, 3, null));
        Assert.Contains("\n  master volume -1.5dB pan 2R\n}", Write(doc, MixLine.Master, -1.5, 0.02));
        // …and a preview's strip names its line by kind and track (the playback's own spelling).
        Assert.Equal(new MixLine(MixLineKind.Chords, "harmony"), MixPlanReader.LineOf("part", "harmony (chords)"));
        Assert.Equal(Part("melody"), MixPlanReader.LineOf("part", "melody"));
        Assert.Equal(new MixLine(MixLineKind.Voice, "melody"), MixPlanReader.LineOf("voice", "melody"));
        Assert.Equal(MixLine.Recording, MixPlanReader.LineOf("recording", null));
        Assert.Equal(MixLine.Master, MixPlanReader.LineOf("master", ""));
        Assert.Null(MixPlanReader.LineOf("reverb", "melody"));
        foreach (var line in new[] { Part("melody"), new MixLine(MixLineKind.Chords, "harmony"), new MixLine(MixLineKind.Voice, "bass"), MixLine.Recording, MixLine.Master })
            Assert.Equal(line, MixPlanReader.LineOf(line.Kind.ToString().ToLowerInvariant(), MixPlanReader.TrackOf(line)));
    }

    [Fact]
    public void ALineWrittenTwice_IsRewrittenWhereItTakesEffect()
    {
        // (the later row wins: MixPlanReader.Read — so that is the one a fader moves)
        string doc = "mix {\n  melody volume -3dB\n  bass volume +2dB\n  melody volume -9dB\n}\n" + Body + Score;
        var tree = SyntaxTree.Parse(doc);
        var edit = Assert.Single(MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), -1, null).Edits);
        Assert.Equal("-9dB", doc[edit.Start..edit.End]);
        Assert.Equal("-1dB", edit.NewText);
        // A setting neither row writes goes to the later one.
        Assert.Contains("\n  melody volume -9dB pan 15L\n}", Write(doc, Part("melody"), null, -0.15));
    }

    // A score that names a mix nobody declared (an error the validator says) and writes rows of
    // its own: those rows are the mix there is, and a line is written among them — not into a
    // default the score does not sound with.
    [Fact]
    public void AScoreNamingNoDeclaredMix_IsWrittenInItsOwnBlock()
    {
        string doc = "mix { melody volume -3dB }\n" + Body + "score x { mix nowhere { bass volume +1dB }  staff melody  staff bass }\n";
        var tree = SyntaxTree.Parse(doc);
        var edit = Assert.Single(MixEditor.Set(tree, ScoreOf(tree, "x"), null, Part("melody"), -5, null).Edits);
        Assert.Equal("  melody volume -5dB ", edit.NewText);
        Assert.Equal(doc.IndexOf("}  staff melody", StringComparison.Ordinal), edit.Start);
    }

    [Fact]
    public void AValueThatCouldNotBeRead_IsReplaced_AndAKeyWithNone_IsGivenOne()
    {
        string bad = "mix { melody volume loud }\n" + Body + Score;
        var tree = SyntaxTree.Parse(bad);
        var edit = Assert.Single(MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), -4, null).Edits);
        Assert.Equal("mix { melody volume -4dB }\n", (bad[..edit.Start] + edit.NewText + bad[edit.End..])[..27]);
        string bare = "mix { melody volume }\n" + Body + Score;
        tree = SyntaxTree.Parse(bare);
        edit = Assert.Single(MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), -4, null).Edits);
        Assert.Equal("mix { melody volume -4dB }\n", (bare[..edit.Start] + edit.NewText + bare[edit.End..])[..27]);
    }

    // ================================================================================
    // Which block
    // ================================================================================

    [Fact]
    public void AFileWithNoMix_GetsAnUnnamedOne_AboveItsFirstScore()
    {
        string text = Write(Body + Score, Part("bass"), -6, null);
        Assert.Equal(Body + "mix {\n  bass volume -6dB\n}\n\n" + Score, text);
        // No score block at all: at the file's end, after a blank line.
        Assert.Equal(Body + "\nmix {\n  bass pan 20L\n}\n", Write(Body, Part("bass"), null, -0.2));
        // The file's own line ends are kept.
        string crlf = (Body + Score).Replace("\n", "\r\n");
        Assert.Contains("\r\nmix {\r\n  bass volume -6dB\r\n}\r\n\r\nscore {", Write(crlf, Part("bass"), -6, null));
        Assert.DoesNotContain("\n", Write(crlf, Part("bass"), -6, null).Replace("\r\n", ""));
    }

    [Fact]
    public void AScoreThatNamesAMix_WritesThatMix_AndTheOthersStandAsTheyWere()
    {
        string doc = "mix { melody volume -3dB }\nmix stage { melody volume -1dB }\n" + Body
            + "score { staff melody  staff bass }\nscore live { mix stage  staff melody  staff bass }\n";
        string text = Write(doc, Part("melody"), -12, null, score: "live");
        Assert.StartsWith("mix { melody volume -3dB }\nmix stage { melody volume -12dB }\n", text);
        // The unnamed score's fader moves the file's default.
        Assert.StartsWith("mix { melody volume -12dB }\nmix stage { melody volume -1dB }\n", Write(doc, Part("melody"), -12, null));
        // A named mix stands by itself: a line it has no row for gets one THERE, not in the default.
        Assert.StartsWith("mix { melody volume -3dB }\nmix stage { melody volume -1dB   bass pan 50L }\n", Write(doc, Part("bass"), null, -0.5, score: "live"));
    }

    [Fact]
    public void WhatTheScoresOwnItemWrites_IsRewrittenThere_AndTheRestInTheMixItNames()
    {
        string doc = "mix stage { melody volume -1dB  bass volume -2dB }\n" + Body
            + "score lesson { mix stage { bass volume +6dB }  staff melody  staff bass }\n";
        // The bass's volume comes from the score's row: that row moves.
        string bass = Write(doc, Part("bass"), 3, null, score: "lesson");
        Assert.StartsWith("mix stage { melody volume -1dB  bass volume -2dB }\n", bass);
        Assert.Contains("score lesson { mix stage { bass volume +3dB }  staff", bass);
        // The melody's comes from the mix named: it moves there (and every score that uses it hears it).
        string melody = Write(doc, Part("melody"), -8, null, score: "lesson");
        Assert.StartsWith("mix stage { melody volume -8dB  bass volume -2dB }\n", melody);
        Assert.Contains("{ mix stage { bass volume +6dB }  staff", melody);
        // The bass's PLACE the score does not write: it goes to the mix named, its volume's row there.
        string pan = Write(doc, Part("bass"), null, 0.25, score: "lesson");
        Assert.StartsWith("mix stage { melody volume -1dB  bass volume -2dB pan 25R }\n", pan);
        // Both at once: one edit in each block.
        var tree = SyntaxTree.Parse(doc);
        Assert.Equal(2, MixEditor.Set(tree, ScoreOf(tree, "lesson"), null, Part("bass"), 3, 0.25).Edits.Count);
        Write(doc, Part("bass"), 3, 0.25, score: "lesson");
    }

    [Fact]
    public void AScoresUnnamedItem_IsOverTheFilesDefault()
    {
        string doc = "mix { melody volume -3dB }\n" + Body + "score loud { mix { melody volume +3dB }  staff melody  staff bass }\n";
        // What the item writes: there.
        Assert.Contains("score loud { mix { melody volume +5dB }  staff", Write(doc, Part("melody"), 5, null, score: "loud"));
        // What it does not: the file's default.
        Assert.StartsWith("mix { melody volume -3dB   bass volume -5dB }\n", Write(doc, Part("bass"), -5, null, score: "loud"));
        // …and with no default in the file, the item's own block is the mix there is.
        string alone = Body + "score loud { mix { melody volume +3dB }  staff melody  staff bass }\n";
        Assert.Contains("score loud { mix { melody volume +3dB   bass volume -5dB }  staff", Write(alone, Part("bass"), -5, null, score: "loud"));
    }

    [Fact]
    public void AMixChosenToBeHeard_IsTheOneWritten()
    {
        string doc = "mix { melody volume -3dB }\nmix stage { bass volume -2dB }\n" + Body + Score;
        Assert.StartsWith("mix { melody volume -3dB }\nmix stage { bass volume -2dB   melody pan 10L }\n", Write(doc, Part("melody"), null, -0.1, mix: "stage"));
        // A name no mix has is the score's own, as the playback hears it.
        Assert.StartsWith("mix { melody volume -3dB pan 10L }\n", Write(doc, Part("melody"), null, -0.1, mix: "hall"));
    }

    [Fact]
    public void NothingAsked_IsNothingWritten_AndAnOpenBlockIsRefused()
    {
        var tree = SyntaxTree.Parse("mix { melody volume -3dB }\n" + Body + Score);
        var none = MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), null, null);
        Assert.Empty(none.Edits);
        Assert.Null(none.Error);
        // A block being typed, its brace not there yet: said, and nothing written into it.
        var open = SyntaxTree.Parse(Body + "mix { melody volume -3dB\n");
        var refused = MixEditor.Set(open, null, null, Part("bass"), -6, null);
        Assert.Empty(refused.Edits);
        Assert.Contains("not closed", refused.Error);
    }

    // ================================================================================
    // Choosing among the file's mixes (the preview's list, Use in This Score, New…)
    // ================================================================================

    private static string Apply(string source, MixEditor.Result result)
    {
        Assert.Null(result.Error);
        string text = source;
        foreach (var e in result.Edits.Reverse())
            text = text[..e.Start] + e.NewText + text[e.End..];
        return text;
    }

    /// <summary>The text after "Use in This Score" — clean, and the score then sounds with the mix asked for.</summary>
    private static string Use(string source, string score, string? name)
    {
        var tree = SyntaxTree.Parse(source);
        var declared = RenderSpecParser.ChooseDeclared(tree, score);
        string text = Apply(source, MixEditor.Use(tree, declared?.Declaration, declared?.Spec, name));
        var after = SyntaxTree.Parse(text);
        var problems = after.Diagnostics.Concat(SemanticValidation.Run(after)).ToArray();
        Assert.True(problems.Length == 0, text + "\n" + string.Join(" | ", problems.Select(d => d.Code + " " + d.Message)));
        string? own = MixPlanReader.ResolveFor(after.GetRoot(), ScoreOf(after, score)).Name;
        Assert.Equal(name is null or MixPlanReader.DefaultChoice ? null : name, own);
        return text;
    }

    private const string TwoMixes = "mix { melody volume -3dB }\nmix stage { melody volume -1dB }\nmix hall { bass pan 20L }\n";

    [Fact]
    public void TheFilesUnnamedMix_CanBeChosenOverTheScoresOwn()
    {
        string doc = TwoMixes + Body + "score live { mix stage  staff melody  staff bass }\n";
        var tree = SyntaxTree.Parse(doc);
        var live = ScoreOf(tree, "live");
        Assert.Equal(-1.0, MixPlanReader.Heard(tree.GetRoot(), live, null).Of(Part("melody")).VolumeDb);
        Assert.Equal(-3.0, MixPlanReader.Heard(tree.GetRoot(), live, MixPlanReader.DefaultChoice).Of(Part("melody")).VolumeDb);
        Assert.Null(MixPlanReader.Heard(tree.GetRoot(), live, MixPlanReader.DefaultChoice).Name);
        // …and a fader moved while it is heard writes IT.
        Assert.StartsWith("mix { melody volume -8dB }\nmix stage { melody volume -1dB }\n", Write(doc, Part("melody"), -8, null, score: "live", mix: MixPlanReader.DefaultChoice));
        // A file with no unnamed mix gets one, as for a score that names none.
        string none = "mix stage { melody volume -1dB }\n" + Body + "score live { mix stage  staff melody  staff bass }\n";
        Assert.Contains("form { A }\nmix {\n  bass pan 10R\n}\n\nscore live", Write(none, Part("bass"), null, 0.1, score: "live", mix: MixPlanReader.DefaultChoice));
    }

    [Fact]
    public void UseInThisScore_WritesTheScoresMixItem()
    {
        // A score with no item: first in its block.
        string plain = TwoMixes + Body + "score { staff melody  staff bass }\n";
        Assert.EndsWith("score { mix stage  staff melody  staff bass }\n", Use(plain, "", "stage"));
        // …on a line of its own where the block's items are on theirs.
        string lines = TwoMixes + Body + "score {\n    staff melody\n    staff bass\n}\n";
        Assert.EndsWith("score {\n    mix stage\n    staff melody\n    staff bass\n}\n", Use(lines, "", "stage"));
        // An item that names another mix: the name alone changes, its own rows kept.
        string named = TwoMixes + Body + "score live { mix stage { bass volume +6dB }  staff melody  staff bass }\n";
        Assert.EndsWith("score live { mix hall { bass volume +6dB }  staff melody  staff bass }\n", Use(named, "live", "hall"));
        // An unnamed item: the name goes after its word.
        string over = TwoMixes + Body + "score live { mix { bass volume +6dB }  staff melody  staff bass }\n";
        Assert.EndsWith("score live { mix hall { bass volume +6dB }  staff melody  staff bass }\n", Use(over, "live", "hall"));
        // The mix it names already: nothing to write.
        var tree = SyntaxTree.Parse(named);
        var declared = RenderSpecParser.ChooseDeclared(tree, "live");
        Assert.Empty(MixEditor.Use(tree, declared?.Declaration, declared?.Spec, "stage").Edits);
    }

    [Fact]
    public void UseInThisScore_BackToTheFilesDefault_TakesTheNameAway()
    {
        string bare = TwoMixes + Body + "score live { mix stage  staff melody  staff bass }\n";
        Assert.EndsWith("score live { staff melody  staff bass }\n", Use(bare, "live", MixPlanReader.DefaultChoice));
        string rows = TwoMixes + Body + "score live { mix stage { bass volume +6dB }  staff melody  staff bass }\n";
        Assert.EndsWith("score live { mix { bass volume +6dB }  staff melody  staff bass }\n", Use(rows, "live", MixPlanReader.DefaultChoice));
        // Already the default: nothing.
        string plain = TwoMixes + Body + "score { staff melody  staff bass }\n";
        Assert.Equal(plain, Use(plain, "", null));
    }

    [Fact]
    public void UseInThisScore_SaysWhatItCannotWrite()
    {
        var tree = SyntaxTree.Parse(TwoMixes + Body);
        Assert.Contains("no score block", MixEditor.Use(tree, null, null, "stage").Error);
        string doc = TwoMixes + Body + Score;
        tree = SyntaxTree.Parse(doc);
        var declared = RenderSpecParser.ChooseDeclared(tree, "");
        Assert.Contains("No mix is named 'cellar'", MixEditor.Use(tree, declared?.Declaration, declared?.Spec, "cellar").Error);
    }

    [Fact]
    public void ANewMix_HoldsWhatIsHeard_AfterTheFilesLastMix()
    {
        string doc = TwoMixes + Body + "score { staff melody  staff bass }\nscore live { mix stage { bass volume +6dB pan 30R }  staff melody  staff bass }\n";
        var tree = SyntaxTree.Parse(doc);
        // The live score's own: stage with its row over it.
        string text = Apply(doc, MixEditor.New(tree, ScoreOf(tree, "live"), null, "club"));
        Assert.StartsWith(TwoMixes + "mix club {\n  melody volume -1dB\n  bass volume +6dB pan 30R\n}\n" + Body, text);
        var after = SyntaxTree.Parse(text);
        Assert.Empty(after.Diagnostics.Concat(SemanticValidation.Run(after)));
        Assert.Equal(MixPlanReader.ResolveFor(tree.GetRoot(), ScoreOf(tree, "live")).Rows, MixPlanReader.Named(after.GetRoot(), "club")!.Rows);
        // A mix chosen to be heard: that one is copied.
        Assert.StartsWith(TwoMixes + "mix club {\n  bass pan 20L\n}\n", Apply(doc, MixEditor.New(tree, ScoreOf(tree, "live"), "hall", "club")));
        // A file with no mix: an empty one above its first score.
        string none = Body + Score;
        Assert.Equal(Body + "mix club {\n}\n\n" + Score, Apply(none, MixEditor.New(SyntaxTree.Parse(none), null, null, "club")));
    }

    [Theory]
    [InlineData("stage", "already")]
    [InlineData("2nd", "not a name")]
    [InlineData("my mix", "not a name")]
    [InlineData("", "not a name")]
    [InlineData("volume", "setting")]
    public void ANewMix_RefusesANameItCannotHave(string name, string says)
    {
        var tree = SyntaxTree.Parse(TwoMixes + Body + Score);
        var result = MixEditor.New(tree, ScoreOf(tree, ""), null, name);
        Assert.Empty(result.Edits);
        Assert.Contains(says, result.Error);
    }

    // ================================================================================
    // The request (lilysharp/mixEdit)
    // ================================================================================

    [Fact]
    public void TheRequest_WritesTheScoresItem_AndANewMix()
    {
        string doc = TwoMixes + Body + "score { staff melody  staff bass }\nscore live { mix stage  staff melody  staff bass }\n";
        var server = new LilySharp.Lsp.LilySharpLanguageServer(System.IO.Stream.Null, System.IO.Stream.Null);
        var uri = new Uri("file:///mixuse.lys");
        server.DidOpen(new LilySharp.Lsp.Protocol.DidOpenTextDocumentParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentItem { Uri = uri, Text = doc, Version = 3, LanguageId = "lilysharp" },
        });
        var id = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = uri };
        var use = server.MixEdit(new LilySharp.Lsp.MixEditParams { TextDocument = id, RenderName = "live", Action = "use", MixName = "hall" });
        Assert.Null(use.Error);
        var edit = Assert.Single(use.Edits);
        Assert.Equal(("stage", "hall"), (doc[edit.Start..edit.End], edit.NewText));
        var made = server.MixEdit(new LilySharp.Lsp.MixEditParams { TextDocument = id, RenderName = "live", Action = "new", NewName = "club" });
        Assert.Equal("mix club {\n  melody volume -1dB\n}\n", Assert.Single(made.Edits).NewText);
        Assert.Contains("already", server.MixEdit(new LilySharp.Lsp.MixEditParams { TextDocument = id, Action = "new", NewName = "hall" }).Error);
        // The playback hears the default when it is the one chosen.
        var heard = server.GetPlayback(new LilySharp.Lsp.PlaybackParams { TextDocument = id, RenderName = "live", MixName = MixPlanReader.DefaultChoice }).Mix!;
        Assert.Null(heard.Name);
        Assert.Equal("stage", heard.Own);
        Assert.Equal(-3.0, Assert.Single(heard.Lines).Volume);
    }

    [Fact]
    public void TheRequest_AnswersTheDocumentsEdits_ByTheStripsKindAndTrack()
    {
        string doc = "mix { melody volume -3dB }\n" + Body + Score;
        var server = new LilySharp.Lsp.LilySharpLanguageServer(System.IO.Stream.Null, System.IO.Stream.Null);
        var uri = new Uri("file:///mixedit.lys");
        server.DidOpen(new LilySharp.Lsp.Protocol.DidOpenTextDocumentParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentItem { Uri = uri, Text = doc, Version = 7, LanguageId = "lilysharp" },
        });
        LilySharp.Lsp.MixEditResponse Ask(string kind, string? track, double? volume, double? pan) => server.MixEdit(new LilySharp.Lsp.MixEditParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = uri }, Kind = kind, Track = track, Volume = volume, Pan = pan,
        });

        var chords = Ask("part", "harmony (chords)", -6, null);
        Assert.Null(chords.Error);
        Assert.Equal(7, chords.Version);
        var edit = Assert.Single(chords.Edits);
        Assert.Equal("  chords harmony volume -6dB ", edit.NewText);
        Assert.Equal(doc.IndexOf('}'), edit.Start);
        Assert.Equal("-9dB", Assert.Single(Ask("part", "melody", -9, null).Edits).NewText);
        Assert.Contains("no line", Ask("reverb", "melody", -9, null).Error);
        Assert.Contains("not found", server.MixEdit(new LilySharp.Lsp.MixEditParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = new Uri("file:///nowhere.lys") }, Kind = "master", Volume = -1,
        }).Error, StringComparison.OrdinalIgnoreCase);
    }

    // A mix written in a file the document includes is that file's to change: the request says
    // so rather than answer offsets past the document's end. What the document writes itself is
    // edited at its own offsets, the include read or not.
    [Fact]
    public void TheRequest_RefusesAMixWrittenInAnIncludedFile_AndEditsTheDocumentsOwn()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lys-mixedit-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "band.lys"),
                "part m { clef treble }\nmix stage { m volume -3dB }\n");
            string text = "using \"band.lys\"\nmix { m pan 10L }\nsection A { m { e'4 f g a | } }\nform { A }\n"
                + "score { staff m }\nscore live { mix stage  staff m }\n";
            var uri = new Uri(System.IO.Path.Combine(dir, "main.lys"));
            var server = new LilySharp.Lsp.LilySharpLanguageServer(System.IO.Stream.Null, System.IO.Stream.Null);
            server.DidOpen(new LilySharp.Lsp.Protocol.DidOpenTextDocumentParams
            {
                TextDocument = new LilySharp.Lsp.Protocol.TextDocumentItem { Uri = uri, Text = text, Version = 1, LanguageId = "lilysharp" },
            });
            LilySharp.Lsp.MixEditResponse Ask(string? score) => server.MixEdit(new LilySharp.Lsp.MixEditParams
            {
                TextDocument = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = uri }, RenderName = score, Kind = "part", Track = "m", Volume = -9,
            });

            var included = Ask("live");
            Assert.Empty(included.Edits);
            Assert.Contains("includes", included.Error);

            var own = Ask(null);
            Assert.Null(own.Error);
            var edit = Assert.Single(own.Edits);
            Assert.Equal(" volume -9dB", edit.NewText);
            Assert.Equal(text.IndexOf("10L", StringComparison.Ordinal) + 3, edit.Start);
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, recursive: true); } catch (System.IO.IOException) { /* the temp folder's own cleaning takes it */ }
        }
    }
}
