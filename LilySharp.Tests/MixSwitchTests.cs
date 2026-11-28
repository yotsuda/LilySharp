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
using LilySharp.Core.Editing;
using LilySharp.Core.Playback;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A mix row's <c>on</c> and <c>off</c> (owner's decision 2026-11-28: "mix {} には、各トラックの
/// オンオフ（ミュート）の状態も保存 … score {} に書いていないパートを鳴らすことも記録"): the words
/// read (<see cref="MixPlanReader"/>), what is refused, what the playback answers, and the mixer's
/// buttons written back (<see cref="MixEditor.Switch"/>).
/// </summary>
[Trait("Category", "Unit")]
public class MixSwitchTests
{
    private const string Body =
        "part melody { clef treble }\npart bass { clef bass }\npart extra { clef treble }\n"
        + "chords harmony { section A { C | } }\n"
        + "section A { melody { c'4 d e f | } bass { c1 | } extra { g'1 | } }\nform { A }\n";

    /// <summary>The unnamed score, sounding with the mix <c>m</c>: it leaves <c>extra</c> out.</summary>
    private const string Score = "score { mix m  chords harmony  staff melody  staff bass }\n";

    private static MixLine Part(string name) => new(MixLineKind.Part, name);

    private static RenderSpec? ScoreOf(SyntaxTree tree, string score = "") =>
        RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), score);

    private static MixPlan PlanOf(string source, string? mix = null)
    {
        var tree = SyntaxTree.Parse(source);
        return MixPlanReader.Heard(tree.GetRoot(), ScoreOf(tree), mix);
    }

    private static string[] Said(string source)
    {
        var tree = SyntaxTree.Parse(source);
        return [.. tree.Diagnostics.Concat(SemanticValidation.Run(tree)).Select(d => d.Code + " " + d.Message)];
    }

    private static string Mix(string rows) => $"mix m {{ {rows} }}\n" + Body + Score;

    // ------------------------------------------------------------------ the reading

    [Fact]
    public void OnAndOff_AreWordsWithNoValue_AmongARowsSettings()
    {
        var plan = PlanOf(Mix("melody volume -3dB off pan 20L  bass off  extra on  voice melody off  chords harmony on"));
        Assert.Equal(new MixStrip(-3, -0.2, false), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(On: false), plan.Of(Part("bass")));
        Assert.Equal(new MixStrip(On: true), plan.Of(Part("extra")));
        Assert.Equal(new MixStrip(On: false), plan.Of(new MixLine(MixLineKind.Voice, "melody")));
        Assert.Equal(new MixStrip(On: true), plan.Of(new MixLine(MixLineKind.Chords, "harmony")));
        Assert.Empty(Said(Mix("melody volume -3dB off pan 20L  bass off  extra on  chords harmony on")));
        // A row of a switch alone is a row (it sets something), and a line with none is as the score has it.
        Assert.Null(PlanOf(Mix("melody volume -3dB")).Of(Part("melody")).On);
        Assert.False(new MixStrip(On: false).IsEmpty);
        // The level is kept beside the switch: off is not the bottom of the fader.
        Assert.Equal(-3, plan.Of(Part("melody")).VolumeDb);
    }

    [Fact]
    public void ASwitchOpensNoRow_AndClosesNone()
    {
        // `on` / `off` cannot name a line: after a row's words they belong to it, wherever the line breaks.
        var plan = PlanOf(Mix("bass\n  off\n  volume -6dB\nmelody on"));
        Assert.Equal(new MixStrip(-6, null, false), plan.Of(Part("bass")));
        Assert.Equal(new MixStrip(On: true), plan.Of(Part("melody")));
        // With no line before it, it is refused where it stands.
        var said = Said(Mix("off melody volume -3dB"));
        Assert.Contains(said, s => s.StartsWith(DiagnosticCodes.MixRowBadWord) && s.Contains("'off' has no line before it"));
        // After `voice` / `chords` it is the row's word, not the name: the unnamed voice, the unnamed track.
        Assert.Equal(new MixStrip(On: false), PlanOf(Mix("voice off")).Of(new MixLine(MixLineKind.Voice, SyntaxFacts.UnnamedPartName)));
    }

    [Fact]
    public void TheLastSwitchTakesEffect_AndTheEarlierIsWarnedAbout()
    {
        Assert.Equal(true, PlanOf(Mix("bass off on")).Of(Part("bass")).On);
        Assert.Equal(false, PlanOf(Mix("bass on volume -3dB  bass off")).Of(Part("bass")).On);
        Assert.Contains(Said(Mix("bass off on")), s => s.StartsWith(DiagnosticCodes.DuplicateMixSetting) && s.Contains("turned on or off earlier"));
    }

    [Theory]
    [InlineData("recording off", "The recording is turned on in the preview's mixer")]
    [InlineData("master off", "The master is everything together")]
    [InlineData("master volume -2dB on", "'master' takes no 'on'")]
    public void TheRecordingAndTheMaster_TakeNoSwitch(string rows, string says)
    {
        Assert.Contains(Said(Mix(rows)), s => s.StartsWith(DiagnosticCodes.MixRowBadWord) && s.Contains(says));
        var plan = PlanOf(Mix(rows));
        Assert.Null(plan.Of(MixLine.Master).On);
        Assert.Null(plan.Of(MixLine.Recording).On);
    }

    [Fact]
    public void AScoresOwnRows_LayTheirSwitchOverTheMixs()
    {
        string source = "mix m { bass off volume -6dB  extra on }\n" + Body
            + "score { mix m { bass on }  chords harmony  staff melody  staff bass }\n";
        var plan = PlanOf(source);
        Assert.Equal(new MixStrip(-6, null, true), plan.Of(Part("bass")));
        Assert.Equal(true, plan.Of(Part("extra")).On);
        Assert.Empty(Said(source));
    }

    [Fact]
    public void ThePlaybackSaysEachLinesSwitch()
    {
        var tree = SyntaxTree.Parse(Mix("melody volume -3dB  bass off  extra on"));
        var mix = ScorePlayback.MixOf(tree, ScoreOf(tree), null);
        Assert.Equal(new bool?[] { null, false, true }, mix.Lines.Select(l => l.On));
        Assert.Equal(new[] { "melody", "bass", "extra" }, mix.Lines.Select(l => l.Track));
        // (a switch not written is not sent)
        Assert.False(mix.Lines[0].ShouldSerializeOn());
        Assert.True(mix.Lines[1].ShouldSerializeOn());
    }

    // ------------------------------------------------------------------ the mixer's buttons

    /// <summary>The text after <see cref="MixEditor.Switch"/> — which must read with no diagnostic
    /// the text did not have, and say of each line what was asked.</summary>
    private static string Switched(string source, params (MixLine Line, bool? On)[] switches)
    {
        var tree = SyntaxTree.Parse(source);
        var result = MixEditor.Switch(tree, ScoreOf(tree), null, [.. switches.Select(s => new KeyValuePair<MixLine, bool?>(s.Line, s.On))]);
        Assert.Null(result.Error);
        string text = source;
        int last = int.MaxValue;
        foreach (var e in result.Edits.Reverse())
        {
            Assert.True(e.End <= last, "the edits stand apart, in source order");
            last = e.Start;
            text = text[..e.Start] + e.NewText + text[e.End..];
        }
        var had = Said(source).Select(s => s.Split(' ')[0]);
        Assert.True(Said(text).Select(s => s.Split(' ')[0]).SequenceEqual(had), text + "\n" + string.Join(" | ", Said(text)));
        var plan = PlanOf(text);
        foreach (var (line, on) in switches)
            Assert.Equal(on, plan.Of(line).On);
        return text;
    }

    [Theory]
    // After the row's last word; a row of its own when the line has none.
    [InlineData("melody volume -3dB", "melody", false, "melody volume -3dB off")]
    [InlineData("melody volume -3dB", "bass", false, "melody volume -3dB   bass off")]
    [InlineData("melody volume -3dB", "extra", true, "melody volume -3dB   extra on")]
    // In place of the word the row has (the last one, when it has two).
    [InlineData("melody off volume -3dB", "melody", true, "melody on volume -3dB")]
    [InlineData("melody volume -3dB off  bass on", "bass", false, "melody volume -3dB off  bass off")]
    public void AButton_WritesItsWord(string rows, string part, bool on, string after)
        => Assert.Equal(Mix(after), Switched(Mix(rows), (Part(part), on)));

    [Theory]
    // The word goes, with the blanks before it; the row's other settings stay.
    [InlineData("melody volume -3dB off", "melody volume -3dB")]
    [InlineData("melody off volume -3dB  bass off", "melody volume -3dB  bass off")]
    // A row that said nothing else goes whole.
    [InlineData("melody off  bass volume -6dB", "bass volume -6dB")]
    [InlineData("bass volume -6dB  melody off", "bass volume -6dB")]
    [InlineData("melody off", "")]
    public void AButtonBackAsTheScoreHasIt_TakesTheWordAway(string rows, string after)
    {
        string expected = after.Length == 0 ? "mix m { }\n" + Body + Score : Mix(after);
        Assert.Equal(expected, Switched(Mix(rows), (Part("melody"), null)));
    }

    [Fact]
    public void InABlockThatSpansLines_ARowIsALine()
    {
        string Lines(string rows) => "mix m {\n" + rows + "}\n" + Body + Score;
        // Added: a line of its own above the brace, indented as the row above; two at once, two lines.
        Assert.Equal(Lines("  melody volume -3dB\n  bass off\n"), Switched(Lines("  melody volume -3dB\n"), (Part("bass"), false)));
        Assert.Equal(Lines("  melody volume -3dB\n  bass off\n  extra on\n"),
            Switched(Lines("  melody volume -3dB\n"), (Part("bass"), false), (Part("extra"), true)));
        // Taken away: a row alone on its line takes the line with it.
        Assert.Equal(Lines("  melody volume -3dB\n"), Switched(Lines("  melody volume -3dB\n  bass off\n"), (Part("bass"), null)));
        Assert.Equal(Lines("  melody volume -3dB\n  extra on\n"),
            Switched(Lines("  melody volume -3dB\n  bass off\n  extra on\n"), (Part("bass"), null)));
        // CRLF stays CRLF.
        string crlf = Lines("  melody volume -3dB\n").Replace("\n", "\r\n");
        Assert.Equal(Lines("  melody volume -3dB\n  bass off\n").Replace("\n", "\r\n"), Switched(crlf, (Part("bass"), false)));
        Assert.Equal(crlf, Switched(Lines("  melody volume -3dB\n  bass off\n").Replace("\n", "\r\n"), (Part("bass"), null)));
    }

    [Fact]
    public void ManyLinesAtOnce_AreOneEditList_AndALineAsItIsIsLeftAlone()
    {
        // Shift+click: every other line off, this one on — one answer.
        Assert.Equal(Mix("melody volume -3dB off  bass on   extra off"),
            Switched(Mix("melody volume -3dB  bass off"), (Part("melody"), false), (Part("bass"), true), (Part("extra"), false)));
        // Already so: no edit.
        var tree = SyntaxTree.Parse(Mix("bass off"));
        Assert.Empty(MixEditor.Switch(tree, ScoreOf(tree), null, [new(Part("bass"), false), new(Part("melody"), null)]).Edits);
    }

    [Fact]
    public void WhereTheButtonWrites_AndWhereItCannot()
    {
        // What the score's own item writes is rewritten there; any other line goes to the mix it names.
        string InScore(string own, string named) => $"mix m {{ {named} }}\n" + Body
            + $"score {{ mix m {{ {own} }}  chords harmony  staff melody  staff bass }}\n";
        Assert.Equal(InScore("bass on", "bass off"), Switched(InScore("bass off", "bass off"), (Part("bass"), true)));
        Assert.Equal(InScore("bass on", "bass off   melody off"), Switched(InScore("bass on", "bass off"), (Part("melody"), false)));

        // A mix chosen by name is the one written, whatever the score names.
        var two = SyntaxTree.Parse("mix m { melody volume -3dB }\nmix n { bass volume -6dB }\n" + Body + Score);
        var edit = Assert.Single(MixEditor.Switch(two, ScoreOf(two), "n", [new(Part("bass"), false)]).Edits);
        Assert.Equal(" off", edit.NewText);
        Assert.Equal("bass volume -6dB", two.GetRoot().ToFullString()[(edit.Start - 16)..edit.Start]);

        // No mix heard, a line that takes none: said, and nothing written.
        var plain = SyntaxTree.Parse("mix m { bass off }\n" + Body + "score { staff melody staff bass }\n");
        Assert.Equal(MixEditor.NothingToWriteIn, MixEditor.Switch(plain, ScoreOf(plain), null, [new(Part("bass"), true)]).Error);
        var named = SyntaxTree.Parse(Mix("bass off"));

        Assert.Equal("'master' takes no on or off.", MixEditor.Switch(named, ScoreOf(named), null, [new(MixLine.Master, false)]).Error);
    }

    [Fact]
    public void SaveAndDuplicate_KeepTheSwitches()
    {
        // Save: the listener's lines, their switches among their settings.
        var plain = SyntaxTree.Parse(Body + "score { staff melody staff bass }\n");
        var declared = RenderSpecParser.ChooseDeclared(plain, "");
        var saved = MixEditor.Save(plain, declared?.Declaration, declared?.Spec, MixPlanReader.DefaultChoice,
            [new(Part("melody"), new MixStrip(-3, null, false)), new(Part("extra"), new MixStrip(On: true))]);
        Assert.Contains(saved.Edits, e => e.NewText.Contains("  melody volume -3dB off\n") && e.NewText.Contains("  extra on\n"));
        // Duplicate: the mix heard, row for row.
        var named = SyntaxTree.Parse(Mix("melody volume -3dB off  extra on"));
        var from = RenderSpecParser.ChooseDeclared(named, "");
        var copy = MixEditor.Save(named, from?.Declaration, from?.Spec, null);
        Assert.Contains(copy.Edits, e => e.NewText.Contains("  melody volume -3dB off\n") && e.NewText.Contains("  extra on\n"));
    }
}
