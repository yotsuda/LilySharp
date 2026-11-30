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
using LilySharp.Core.Editing;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A line's volume and place written back into the mix a score sounds with
/// (docs/mix-engine-design.md §4.2: the preview's fader rewrites the block of the mix chosen) —
/// <see cref="MixEditor"/>: which block, where in it, and that the text written reads back as
/// what was asked, with every other line as it was. And the mixes the mixer writes itself: Save
/// and Duplicate (owner's decision 2026-11-28: every mix has a name; with none heard the faders
/// are not kept until Save).
/// </summary>
[Trait("Category", "Unit")]
public class MixEditorTests
{
    private const string Body =
        "part melody { clef treble }\npart bass { clef bass }\n"
        + "chords harmony { section A { C | } }\n"
        + "section A { melody { c'4 d e f | } bass { c1 | } }\nform { A }\n";

    /// <summary>The unnamed score, sounding with the mix <c>m</c>.</summary>
    private const string Score = "score { mix m  chords harmony  staff melody  staff bass }\n";

    /// <summary>The unnamed score naming no mix: it sounds as written.</summary>
    private const string Plain = "score { chords harmony  staff melody  staff bass }\n";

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
        string doc = "mix m { melody volume -3dB pan 20L  bass volume +2dB }\n" + Body + Score;
        Assert.StartsWith("mix m { melody volume -7.5dB pan 20L  bass volume +2dB }\n", Write(doc, Part("melody"), -7.5, null));
        Assert.StartsWith("mix m { melody volume -3dB pan 35R  bass volume +2dB }\n", Write(doc, Part("melody"), null, 0.35));
        Assert.StartsWith("mix m { melody volume 0dB pan C  bass volume +2dB }\n", Write(doc, Part("melody"), 0, 0));
        // A level is written to a tenth, a place to a hundredth; the ends of the fader as they are spelled.
        Assert.StartsWith("mix m { melody volume -3dB pan 20L  bass volume -60dB }\n", Write(doc, Part("bass"), -60, null));
        Assert.StartsWith("mix m { melody volume -3dB pan 20L  bass volume +6dB }\n", Write(doc, Part("bass"), 6, null));
        Assert.StartsWith("mix m { melody volume -3.3dB pan 100L  bass volume +2dB }\n", Write(doc, Part("melody"), -3.26, -1));
    }

    [Fact]
    public void ASettingTheRowDoesNotWrite_GoesAfterItsLastWord()
    {
        string doc = "mix m {\n  melody volume -3dB\n  bass pan 10R\n}\n" + Body + Score;
        Assert.StartsWith("mix m {\n  melody volume -3dB pan 40L\n  bass pan 10R\n}\n", Write(doc, Part("melody"), null, -0.4));
        // …but a volume goes before a pan, so a row reads `volume … pan …` whichever fader moved first
        // (owner's request 2026-12-01).
        Assert.StartsWith("mix m {\n  melody volume -3dB\n  bass volume +1dB pan 10R\n}\n", Write(doc, Part("bass"), 1, null));
        string audio = "mix m {\n  audio pan 27R\n}\n" + Body + Score;
        Assert.StartsWith("mix m {\n  audio volume -6dB pan 27R\n}\n", Write(audio, new MixLine(MixLineKind.Recording, ""), -6, null));
        // (a row written by hand in the other order keeps it: values are rewritten where they stand)
        string byHand = "mix m {\n  bass pan 10R volume +1dB\n}\n" + Body + Score;
        Assert.StartsWith("mix m {\n  bass pan 20R volume -2dB\n}\n", Write(byHand, Part("bass"), -2, 0.2));
        // Both at once: the one written is replaced, the other added.
        Assert.StartsWith("mix m {\n  melody volume -9dB pan 5R\n  bass pan 10R\n}\n", Write(doc, Part("melody"), -9, 0.05));
    }

    [Fact]
    public void ALineWithNoRow_GetsOne_OnALineOfItsOwnWhereTheBlockSpansLines()
    {
        string lines = "mix m {\n    melody volume -3dB\n}\n" + Body + Score;
        Assert.StartsWith("mix m {\n    melody volume -3dB\n    bass volume -6dB pan 30R\n}\n", Write(lines, Part("bass"), -6, 0.3));
        // An empty block: one step in from the line it opens on.
        string empty = "  mix m {\n  }\n" + Body + Score;
        Assert.StartsWith("  mix m {\n    bass pan 30R\n  }\n", Write(empty, Part("bass"), null, 0.3));
        // On one line: before the brace, two blanks from the row before it.
        string one = "mix m { melody volume -3dB }\n" + Body + Score;
        Assert.StartsWith("mix m { melody volume -3dB   bass volume -6dB }\n", Write(one, Part("bass"), -6, null));
        Assert.StartsWith("mix m { bass volume -6dB }\n", Write("mix m { }\n" + Body + Score, Part("bass"), -6, null));
        Assert.StartsWith("mix m { bass volume -6dB }\n", Write("mix m {}\n" + Body + Score, Part("bass"), -6, null));
        // The brace after a row on the last line: the row goes before it there.
        string tail = "mix m {\n  melody volume -3dB }\n" + Body + Score;
        Assert.StartsWith("mix m {\n  melody volume -3dB   bass volume -6dB }\n", Write(tail, Part("bass"), -6, null));
    }

    [Fact]
    public void EveryKindOfLine_IsSpelledAsARowSpellsIt()
    {
        string doc = "mix m {\n  melody volume -3dB\n}\n" + Body + Score;
        Assert.Contains("\n  chords harmony volume -6dB\n}", Write(doc, new MixLine(MixLineKind.Chords, "harmony"), -6, null));
        Assert.Contains("\n  voice melody pan 10L\n}", Write(doc, new MixLine(MixLineKind.Voice, "melody"), null, -0.1));
        // (the recording's row is written `audio`; its kind in a strip is "recording")
        Assert.Contains("\n  audio volume +3dB\n}", Write(doc, MixLine.Recording, 3, null));
        Assert.Contains("\n  score volume -1.5dB pan 2R\n}", Write(doc, MixLine.Score, -1.5, 0.02));
        // …and a preview's strip names its line by kind and track (the playback's own spelling).
        Assert.Equal(new MixLine(MixLineKind.Chords, "harmony"), MixPlanReader.LineOf("part", "harmony (chords)"));
        Assert.Equal(Part("melody"), MixPlanReader.LineOf("part", "melody"));
        Assert.Equal(new MixLine(MixLineKind.Voice, "melody"), MixPlanReader.LineOf("voice", "melody"));
        Assert.Equal(MixLine.Recording, MixPlanReader.LineOf("recording", null));
        Assert.Equal(MixLine.Score, MixPlanReader.LineOf("score", ""));
        Assert.Null(MixPlanReader.LineOf("reverb", "melody"));
        foreach (var line in new[] { Part("melody"), new MixLine(MixLineKind.Chords, "harmony"), new MixLine(MixLineKind.Voice, "bass"), MixLine.Recording, MixLine.Score })
            Assert.Equal(line, MixPlanReader.LineOf(line.Kind.ToString().ToLowerInvariant(), MixPlanReader.TrackOf(line)));
    }

    // The mixer's Score fader and knob write the row `score` (owner's decision 2026-12-01).
    [Fact]
    public void TheScoresRow_IsRewrittenInPlace_AndGivenWhatItLacks()
    {
        string doc = "mix m {\n  melody volume -3dB\n  score volume -2dB\n}\n" + Body + Score;
        Assert.StartsWith("mix m {\n  melody volume -3dB\n  score volume -6dB\n}\n", Write(doc, MixLine.Score, -6, null));
        Assert.StartsWith("mix m {\n  melody volume -3dB\n  score volume -2dB pan 15L\n}\n", Write(doc, MixLine.Score, null, -0.15));
    }

    [Fact]
    public void ALineWrittenTwice_IsRewrittenWhereItTakesEffect()
    {
        // (the later row wins: MixPlanReader.Read — so that is the one a fader moves)
        string doc = "mix m {\n  melody volume -3dB\n  bass volume +2dB\n  melody volume -9dB\n}\n" + Body + Score;
        var tree = SyntaxTree.Parse(doc);
        var edit = Assert.Single(MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), -1, null).Edits);
        Assert.Equal("-9dB", doc[edit.Start..edit.End]);
        Assert.Equal("-1dB", edit.NewText);
        // A setting neither row writes goes to the later one.
        Assert.Contains("\n  melody volume -9dB pan 15L\n}", Write(doc, Part("melody"), null, -0.15));
    }

    [Fact]
    public void AValueThatCouldNotBeRead_IsReplaced_AndAKeyWithNone_IsGivenOne()
    {
        const string wanted = "mix m { melody volume -4dB }\n";
        string bad = "mix m { melody volume loud }\n" + Body + Score;
        var tree = SyntaxTree.Parse(bad);
        var edit = Assert.Single(MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), -4, null).Edits);
        Assert.StartsWith(wanted, bad[..edit.Start] + edit.NewText + bad[edit.End..]);
        string bare = "mix m { melody volume }\n" + Body + Score;
        tree = SyntaxTree.Parse(bare);
        edit = Assert.Single(MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), -4, null).Edits);
        Assert.StartsWith(wanted, bare[..edit.Start] + edit.NewText + bare[edit.End..]);
    }

    // ================================================================================
    // Which block
    // ================================================================================

    // Every mix has a name, and none is the file's own (owner's decision 2026-11-28): with no
    // mix heard there is no block a fader could be written in, and none is made — the faders are
    // the listener's until Save.
    [Fact]
    public void WithNoMixHeard_NothingIsWritten()
    {
        // A score that names no mix.
        var tree = SyntaxTree.Parse("mix m { melody volume -3dB }\n" + Body + Plain);
        var none = MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("bass"), -6, null);
        Assert.Empty(none.Edits);
        Assert.Equal(MixEditor.NothingToWriteIn, none.Error);
        // A file with no score block at all.
        tree = SyntaxTree.Parse(Body);
        Assert.Equal(MixEditor.NothingToWriteIn, MixEditor.Set(tree, null, null, Part("bass"), null, -0.2).Error);
        // (Default) chosen over the score's own mix.
        tree = SyntaxTree.Parse("mix m { melody volume -3dB }\n" + Body + Score);
        var chosen = MixEditor.Set(tree, ScoreOf(tree, ""), MixPlanReader.DefaultChoice, Part("melody"), -8, null);
        Assert.Empty(chosen.Edits);
        Assert.Equal(MixEditor.NothingToWriteIn, chosen.Error);
        // A score that names a mix nobody declared (an error the validator says), rows of its own or not.
        tree = SyntaxTree.Parse(Body + "score x { mix nowhere { bass volume +1dB }  staff melody  staff bass }\n");
        Assert.Equal(MixEditor.NothingToWriteIn, MixEditor.Set(tree, ScoreOf(tree, "x"), null, Part("melody"), -5, null).Error);
        // A block with no name (refused, LYS9211) is no mix either: nothing is written into it.
        tree = SyntaxTree.Parse("mix { melody volume -3dB }\n" + Body + Plain);
        Assert.Equal(MixEditor.NothingToWriteIn, MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), -5, null).Error);
        tree = SyntaxTree.Parse(Body + "score loud { mix { melody volume +3dB }  staff melody  staff bass }\n");
        Assert.Equal(MixEditor.NothingToWriteIn, MixEditor.Set(tree, ScoreOf(tree, "loud"), null, Part("melody"), -5, null).Error);
    }

    [Fact]
    public void AScoreThatNamesAMix_WritesThatMix_AndTheOthersStandAsTheyWere()
    {
        string doc = "mix m { melody volume -3dB }\nmix stage { melody volume -1dB }\n" + Body
            + "score { mix m  staff melody  staff bass }\nscore live { mix stage  staff melody  staff bass }\n";
        string text = Write(doc, Part("melody"), -12, null, score: "live");
        Assert.StartsWith("mix m { melody volume -3dB }\nmix stage { melody volume -12dB }\n", text);
        // The unnamed score's fader moves ITS mix.
        Assert.StartsWith("mix m { melody volume -12dB }\nmix stage { melody volume -1dB }\n", Write(doc, Part("melody"), -12, null));
        // A mix stands by itself: a line it has no row for gets one THERE.
        Assert.StartsWith("mix m { melody volume -3dB }\nmix stage { melody volume -1dB   bass pan 50L }\n", Write(doc, Part("bass"), null, -0.5, score: "live"));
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
    public void AMixChosenToBeHeard_IsTheOneWritten()
    {
        string doc = "mix m { melody volume -3dB }\nmix stage { bass volume -2dB }\n" + Body + Score;
        Assert.StartsWith("mix m { melody volume -3dB }\nmix stage { bass volume -2dB   melody pan 10L }\n", Write(doc, Part("melody"), null, -0.1, mix: "stage"));
        // A name no mix has is the score's own, as the playback hears it.
        Assert.StartsWith("mix m { melody volume -3dB pan 10L }\n", Write(doc, Part("melody"), null, -0.1, mix: "hall"));
    }

    [Fact]
    public void NothingAsked_IsNothingWritten_AndAnOpenBlockIsRefused()
    {
        var tree = SyntaxTree.Parse("mix m { melody volume -3dB }\n" + Body + Score);
        var none = MixEditor.Set(tree, ScoreOf(tree, ""), null, Part("melody"), null, null);
        Assert.Empty(none.Edits);
        Assert.Null(none.Error);
        // A block being typed, its brace not there yet: said, and nothing written into it.
        var open = SyntaxTree.Parse(Body + "mix m { melody volume -3dB\n");
        var refused = MixEditor.Set(open, null, "m", Part("bass"), -6, null);
        Assert.Empty(refused.Edits);
        Assert.Contains("not closed", refused.Error);
    }

    // ================================================================================
    // Choosing among the file's mixes (the preview's list, Use in This Score)
    // ================================================================================

    private static string Apply(string source, MixEditor.Result result)
    {
        Assert.Null(result.Error);
        string text = source;
        int last = int.MaxValue;
        foreach (var e in result.Edits.Reverse())
        {
            Assert.True(e.End <= last, "the edits stand apart, in source order");
            last = e.Start;
            text = text[..e.Start] + e.NewText + text[e.End..];
        }
        return text;
    }

    private static void AssertClean(string text)
    {
        var after = SyntaxTree.Parse(text);
        var problems = after.Diagnostics.Concat(SemanticValidation.Run(after)).ToArray();
        Assert.True(problems.Length == 0, text + "\n" + string.Join(" | ", problems.Select(d => d.Code + " " + d.Message)));
    }

    /// <summary>The text after "Use in This Score" — clean, and the score then sounds with the mix asked for.</summary>
    private static string Use(string source, string score, string? name)
    {
        var tree = SyntaxTree.Parse(source);
        var declared = RenderSpecParser.ChooseDeclared(tree, score);
        string text = Apply(source, MixEditor.Use(tree, declared?.Declaration, declared?.Spec, name));
        AssertClean(text);
        var after = SyntaxTree.Parse(text);
        string? own = MixPlanReader.ResolveFor(after.GetRoot(), ScoreOf(after, score)).Name;
        Assert.Equal(name is null or MixPlanReader.DefaultChoice ? null : name, own);
        return text;
    }

    private const string Mixes = "mix stage { melody volume -1dB }\nmix hall { bass pan 20L }\n";

    [Fact]
    public void NoMix_CanBeChosenOverTheScoresOwn()
    {
        string doc = Mixes + Body + "score live { mix stage  staff melody  staff bass }\n";
        var tree = SyntaxTree.Parse(doc);
        var live = ScoreOf(tree, "live");
        Assert.Equal(-1.0, MixPlanReader.Heard(tree.GetRoot(), live, null).Of(Part("melody")).VolumeDb);
        var none = MixPlanReader.Heard(tree.GetRoot(), live, MixPlanReader.DefaultChoice);
        Assert.Null(none.Name);
        Assert.Empty(none.Rows);
        // A score that names no mix sounds with none: there is no mix of the file's own.
        var plain = SyntaxTree.Parse(Mixes + Body + Plain);
        Assert.Empty(MixPlanReader.ResolveFor(plain.GetRoot(), ScoreOf(plain, "")).Rows);
    }

    [Fact]
    public void UseInThisScore_WritesTheScoresMixItem()
    {
        // A score with no item: first in its block.
        string plain = Mixes + Body + "score { staff melody  staff bass }\n";
        Assert.EndsWith("score { mix stage  staff melody  staff bass }\n", Use(plain, "", "stage"));
        // …on a line of its own where the block's items are on theirs.
        string lines = Mixes + Body + "score {\n    staff melody\n    staff bass\n}\n";
        Assert.EndsWith("score {\n    mix stage\n    staff melody\n    staff bass\n}\n", Use(lines, "", "stage"));
        // An item that names another mix: the name alone changes, its own rows kept.
        string named = Mixes + Body + "score live { mix stage { bass volume +6dB }  staff melody  staff bass }\n";
        Assert.EndsWith("score live { mix hall { bass volume +6dB }  staff melody  staff bass }\n", Use(named, "live", "hall"));
        // An item with no name (refused as it stands): the name goes after its word.
        string over = Mixes + Body + "score live { mix { bass volume +6dB }  staff melody  staff bass }\n";
        Assert.EndsWith("score live { mix hall { bass volume +6dB }  staff melody  staff bass }\n", Use(over, "live", "hall"));
        // The mix it names already: nothing to write.
        var tree = SyntaxTree.Parse(named);
        var declared = RenderSpecParser.ChooseDeclared(tree, "live");
        Assert.Empty(MixEditor.Use(tree, declared?.Declaration, declared?.Spec, "stage").Edits);
    }

    [Fact]
    public void UseInThisScore_BackToNoMix_TakesTheItemAway()
    {
        string bare = Mixes + Body + "score live { mix stage  staff melody  staff bass }\n";
        Assert.EndsWith("score live { staff melody  staff bass }\n", Use(bare, "live", MixPlanReader.DefaultChoice));
        // The rows the item lays over the mix it names go with it: left behind they would be a
        // block with no name.
        string rows = Mixes + Body + "score live { mix stage { bass volume +6dB }  staff melody  staff bass }\n";
        Assert.EndsWith("score live { staff melody  staff bass }\n", Use(rows, "live", MixPlanReader.DefaultChoice));
        // Already none: nothing.
        string plain = Mixes + Body + "score { staff melody  staff bass }\n";
        Assert.Equal(plain, Use(plain, "", null));
    }

    [Fact]
    public void UseInThisScore_SaysWhatItCannotWrite()
    {
        var tree = SyntaxTree.Parse(Mixes + Body);
        Assert.Contains("no score block", MixEditor.Use(tree, null, null, "stage").Error);
        string doc = Mixes + Body + Plain;
        tree = SyntaxTree.Parse(doc);
        var declared = RenderSpecParser.ChooseDeclared(tree, "");
        Assert.Contains("No mix is named 'cellar'", MixEditor.Use(tree, declared?.Declaration, declared?.Spec, "cellar").Error);
    }

    // ================================================================================
    // The mixer's one button that writes a mix: Save (none heard) and Duplicate (one heard)
    // ================================================================================

    private static MixEditor.Result Save(string source, string score, string? heard, params (MixLine Line, double? Volume, double? Pan)[] faders)
    {
        var tree = SyntaxTree.Parse(source);
        var declared = RenderSpecParser.ChooseDeclared(tree, score);
        var strips = faders.Select(f => new KeyValuePair<MixLine, MixStrip>(f.Line, new MixStrip(f.Volume, f.Pan))).ToList();
        return MixEditor.Save(tree, declared?.Declaration, declared?.Spec ?? ScoreOf(tree, score), heard, strips);
    }

    [Fact]
    public void Save_WritesTheFadersAsAMixOfANewName_AndTheScoreNamesIt()
    {
        string doc = Body + Plain;
        var saved = Save(doc, "", null, (Part("bass"), -6, null), (Part("melody"), null, 0.2), (MixLine.Score, null, null));
        Assert.Equal("mix1", saved.Name);
        Assert.True(saved.Used);
        string text = Apply(doc, saved);
        // (a fader the listener never moved writes no row)
        Assert.Equal(Body + "mix mix1 {\n  bass volume -6dB\n  melody pan 20R\n}\n\n"
            + "score { mix mix1  chords harmony  staff melody  staff bass }\n", text);
        AssertClean(text);
        var after = SyntaxTree.Parse(text);
        var own = MixPlanReader.ResolveFor(after.GetRoot(), ScoreOf(after, ""));
        Assert.Equal("mix1", own.Name);
        Assert.Equal(-6.0, own.Of(Part("bass")).VolumeDb);
        Assert.Equal(0.2, own.Of(Part("melody")).Pan);
        // The file's own line ends are kept.
        string crlf = doc.Replace("\n", "\r\n");
        Assert.DoesNotContain("\n", Apply(crlf, Save(crlf, "", null, (Part("bass"), -6, null))).Replace("\r\n", ""));
    }

    [Fact]
    public void Save_TakesANameNoMixHas_AndGoesAfterTheFilesLastMix()
    {
        string doc = "mix mix1 { melody volume -3dB }\nmix mix2 { bass pan 5L }\n" + Body + "score a { staff melody }\nscore b {\n    staff bass\n}\n";
        var saved = Save(doc, "b", null, (Part("bass"), 2, null));
        Assert.Equal("mix3", saved.Name);
        string text = Apply(doc, saved);
        Assert.StartsWith("mix mix1 { melody volume -3dB }\nmix mix2 { bass pan 5L }\nmix mix3 {\n  bass volume +2dB\n}\n" + Body, text);
        // The score SHOWN names it, on a line of its own as its items are; the other is left alone.
        Assert.EndsWith("score a { staff melody }\nscore b {\n    mix mix3\n    staff bass\n}\n", text);
        AssertClean(text);
    }

    [Fact]
    public void Save_WithNoMixChosenOverTheScoresOwn_MakesTheScoreNameTheNewOne()
    {
        // (Default) heard on a score that names a mix: the faders are written, and the score's
        // item names the new mix — whole: rows it laid over the old one were not heard.
        string doc = Mixes + Body + "score live { mix stage { bass volume +6dB }  staff melody  staff bass }\n";
        var saved = Save(doc, "live", MixPlanReader.DefaultChoice, (Part("melody"), -9, null));
        Assert.Equal("mix1", saved.Name);
        Assert.True(saved.Used);
        string text = Apply(doc, saved);
        Assert.Equal(Mixes + "mix mix1 {\n  melody volume -9dB\n}\n" + Body + "score live { mix mix1  staff melody  staff bass }\n", text);
        AssertClean(text);
        // An item that is the name alone: the name changes.
        string bare = Mixes + Body + "score live { mix stage  staff melody  staff bass }\n";
        Assert.EndsWith("score live { mix mix1  staff melody  staff bass }\n", Apply(bare, Save(bare, "live", MixPlanReader.DefaultChoice, (Part("melody"), -9, null))));
    }

    [Fact]
    public void Save_InAFileWithNoScoreBlock_WritesTheMixAlone()
    {
        var saved = Save(Body, "", null, (Part("bass"), null, -0.2));
        Assert.Equal("mix1", saved.Name);
        Assert.False(saved.Used);
        Assert.Equal(Body + "\nmix mix1 {\n  bass pan 20L\n}\n", Apply(Body, saved));
    }

    [Fact]
    public void Duplicate_CopiesTheMixHeard_UnderItsNameCountedOn_AndLeavesTheScoreAlone()
    {
        string doc = Mixes + Body + "score { staff melody  staff bass }\nscore live { mix stage { bass volume +6dB pan 30R }  staff melody  staff bass }\n";
        // The live score's own: stage with the score's row over it. The faders handed in are not read.
        var copy = Save(doc, "live", null, (Part("melody"), -40, null));
        Assert.Equal("stage2", copy.Name);
        Assert.False(copy.Used);
        string text = Apply(doc, copy);
        Assert.Equal(Mixes + "mix stage2 {\n  melody volume -1dB\n  bass volume +6dB pan 30R\n}\n" + doc[Mixes.Length..], text);
        AssertClean(text);
        var tree = SyntaxTree.Parse(doc);
        var after = SyntaxTree.Parse(text);
        Assert.Equal(MixPlanReader.ResolveFor(tree.GetRoot(), ScoreOf(tree, "live")).Rows, MixPlanReader.Named(after.GetRoot(), "stage2")!.Rows);
        // A mix chosen to be heard: that one is copied.
        var hall = Save(doc, "live", "hall");
        Assert.Equal("hall2", hall.Name);
        Assert.StartsWith(Mixes + "mix hall2 {\n  bass pan 20L\n}\n", Apply(doc, hall));
        // A copy of a copy counts on, past the names taken.
        Assert.Equal("stage3", Save(text, "live", "stage2").Name);
        Assert.Equal("stage3", Save(text, "live", "stage").Name);
    }

    [Theory]
    [InlineData("", "mix", "mix1")]
    [InlineData("mix mix1 { }\n", "mix", "mix2")]
    [InlineData("mix mix1 { }\nmix mix3 { }\n", "mix", "mix2")]
    [InlineData("mix stage { }\n", "stage", "stage2")]
    [InlineData("mix stage { }\nmix stage2 { }\n", "stage", "stage3")]
    [InlineData("mix stage2 { }\n", "stage2", "stage3")]
    [InlineData("mix take9 { }\n", "take9", "take10")]
    [InlineData("mix m7 { }\nmix m8 { }\n", "m7", "m9")]
    public void AFreeName_CountsOnFromTheNameItIsLike(string mixes, string like, string expected)
    {
        var root = SyntaxTree.Parse(mixes + Body).GetRoot();
        string name = MixPlanReader.FreeName(root, like);
        Assert.Equal(expected, name);
        Assert.DoesNotContain(name, MixPlanReader.Names(root));
    }

    // ================================================================================
    // The request (lilysharp/mixEdit)
    // ================================================================================

    [Fact]
    public void TheRequest_WritesTheScoresItem_AndSavesAMix()
    {
        string doc = Mixes + Body + "score { staff melody  staff bass }\nscore live { mix stage  staff melody  staff bass }\n";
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
        // A named mix heard: a copy, and the score's text is not touched.
        var copy = server.MixEdit(new LilySharp.Lsp.MixEditParams { TextDocument = id, RenderName = "live", Action = "save" });
        Assert.Equal("mix stage2 {\n  melody volume -1dB\n}\n", Assert.Single(copy.Edits).NewText);
        Assert.Equal(("stage2", false), (copy.Name, copy.Used));
        // None heard (the unnamed score names no mix): the faders sent, and the score names the new mix.
        var saved = server.MixEdit(new LilySharp.Lsp.MixEditParams
        {
            TextDocument = id, Action = "save",
            Strips =
            [
                new LilySharp.Lsp.MixEditStrip { Kind = "part", Track = "bass", Volume = -6 },
                new LilySharp.Lsp.MixEditStrip { Kind = "score", Pan = 0.1 },
                new LilySharp.Lsp.MixEditStrip { Kind = "reverb", Volume = -1 },
            ],
        });
        Assert.Equal(("mix1", true), (saved.Name, saved.Used));
        Assert.Equal(["mix mix1 {\n  bass volume -6dB\n  score pan 10R\n}\n", " mix mix1  "], saved.Edits.Select(e => e.NewText));
        // The playback hears no mix when (Default) is the one chosen, and says which is the score's own.
        var heard = server.GetPlayback(new LilySharp.Lsp.PlaybackParams { TextDocument = id, RenderName = "live", MixName = MixPlanReader.DefaultChoice }).Mix!;
        Assert.Null(heard.Name);
        Assert.Equal("stage", heard.Own);
        Assert.Empty(heard.Lines);
        Assert.Equal(["stage", "hall"], heard.Names);
        // A fader moved then is not written.
        Assert.Equal(MixEditor.NothingToWriteIn, server.MixEdit(new LilySharp.Lsp.MixEditParams
        {
            TextDocument = id, RenderName = "live", MixName = MixPlanReader.DefaultChoice, Kind = "part", Track = "melody", Volume = -3,
        }).Error);
    }

    [Fact]
    public void TheRequest_AnswersTheDocumentsEdits_ByTheStripsKindAndTrack()
    {
        string doc = "mix m { melody volume -3dB }\n" + Body + Score;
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
        Assert.Equal("  score volume -3dB pan 10R ", Assert.Single(Ask("score", null, -3, 0.1).Edits).NewText);
        Assert.Contains("no line", Ask("master", null, -3, null).Error);
        Assert.Contains("not found", server.MixEdit(new LilySharp.Lsp.MixEditParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = new Uri("file:///nowhere.lys") }, Kind = "score", Volume = -1,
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
            string text = "using \"band.lys\"\nmix room { m pan 10L }\nsection A { m { e'4 f g a | } }\nform { A }\n"
                + "score { mix room  staff m }\nscore live { mix stage  staff m }\n";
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
            // (before the row's pan: `m volume -9dB pan 10L`)
            Assert.Equal("volume -9dB ", edit.NewText);
            Assert.Equal(text.IndexOf("pan 10L", StringComparison.Ordinal), edit.Start);
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, recursive: true); } catch (System.IO.IOException) { /* the temp folder's own cleaning takes it */ }
        }
    }
}
