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
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Renderer;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The <c>mix { }</c> block (docs/mix-engine-design.md §4): its rows' reading, its refusals,
/// the name layer and what each score resolves to. What the mix does to the SOUND is the
/// playback's tests'.
/// </summary>
[Trait("Category", "Unit")]
public class MixBlockTests
{
    private const string Body =
        "part melody { clef treble }\npart bass { clef bass }\n"
        + "chords harmony { section A { C | } }\n"
        + "section A { melody { c'4 d e f | } bass { c1 | } }\nform { A }\n";

    private const string Score = "score { chords harmony  staff melody  staff bass }\n";

    private static Diagnostic[] All(string source)
    {
        var tree = SyntaxTree.Parse(source);
        return [.. tree.Diagnostics.Concat(SemanticValidation.Run(tree))];
    }

    private static string[] Codes(string source) => [.. All(source).Select(d => d.Code)];

    private static void Clean(string source)
        => Assert.True(All(source).Length == 0, string.Join(" | ", All(source).Select(d => d.Code + " " + d.Message)));

    /// <summary>The plan the score named <paramref name="score"/> (empty: the unnamed one) sounds with.</summary>
    private static MixPlan PlanOf(string source, string score = "")
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join(" | ", tree.Diagnostics.Select(d => d.Message)));
        var spec = RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), score);
        return MixPlanReader.ResolveFor(tree.GetRoot(), spec);
    }

    private static MixLine Part(string name) => new(MixLineKind.Part, name);

    // ================================================================================
    // Reading
    // ================================================================================

    [Fact]
    public void ARowIsALineAndItsSettings()
    {
        string source = "mix {\n  melody volume -3dB pan 20L\n  bass volume +2.5dB\n  chords harmony pan 100R\n"
            + "  voice melody volume 0dB\n  recording volume -60dB\n  master pan C volume 6dB\n}\n" + Body + Score;
        Clean(source);
        var plan = PlanOf(source);
        Assert.Null(plan.Name);
        Assert.Equal(new MixStrip(-3, -0.2), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(2.5, null), plan.Of(Part("bass")));
        Assert.Equal(new MixStrip(null, 1), plan.Of(new MixLine(MixLineKind.Chords, "harmony")));
        Assert.Equal(new MixStrip(0, null), plan.Of(new MixLine(MixLineKind.Voice, "melody")));
        Assert.Equal(new MixStrip(-60, null), plan.Of(MixLine.Recording));
        Assert.Equal(new MixStrip(6, 0), plan.Of(MixLine.Master));
        Assert.Equal(["melody", "bass", "chords harmony", "voice melody", "recording", "master"],
            plan.Rows.Select(r => r.Key.ToString()));
    }

    [Fact]
    public void RowsAreCutByTheirWords_NotByLines()
    {
        var plan = PlanOf("mix { melody volume -3dB bass pan 20R volume -1dB }\n" + Body + Score);
        Assert.Equal(new MixStrip(-3, null), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(-1, 0.2), plan.Of(Part("bass")));
    }

    [Fact]
    public void ALineWithNoRow_SoundsAsWritten()
    {
        var plan = PlanOf("mix { melody volume -6dB }\n" + Body + Score);
        Assert.True(plan.Of(Part("bass")).IsEmpty);
        Assert.Equal(1, plan.Of(Part("bass")).Gain);
        Assert.Same(MixPlan.Empty, PlanOf(Body + Score));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-6, 0.5011872336272722)]
    [InlineData(6, 1.9952623149688795)]
    [InlineData(-20, 0.1)]
    [InlineData(-60, 0)]    // the bottom of the fader is silence, not a thousandth
    public void ALevelIsItsGain(double db, double gain)
        => Assert.Equal(gain, MixPlan.GainOf(db), 12);

    [Theory]
    [InlineData(-3, "-3dB")]
    [InlineData(2.5, "+2.5dB")]
    [InlineData(0, "0dB")]
    [InlineData(-0.04, "0dB")]
    [InlineData(6.02, "+6dB")]
    [InlineData(-200, "-60dB")]
    public void ALevelIsSpelledAsARowReadsIt(double db, string text)
    {
        Assert.Equal(text, MixPlanReader.SpellVolume(db));
        Assert.Equal(Math.Round(Math.Clamp(db, MixPlan.MinDb, MixPlan.MaxDb), 1) + 0.0,
            PlanOf($"mix {{ melody volume {text} }}\n" + Body + Score).Of(Part("melody")).VolumeDb);
    }

    [Theory]
    [InlineData(-0.2, "20L")]
    [InlineData(1, "100R")]
    [InlineData(0, "C")]
    [InlineData(0.004, "C")]
    public void APlaceIsSpelledAsARowReadsIt(double pan, string text)
    {
        Assert.Equal(text, MixPlanReader.SpellPan(pan));
        Assert.Equal(Math.Round(pan, 2) + 0.0, PlanOf($"mix {{ melody pan {text} }}\n" + Body + Score).Of(Part("melody")).Pan);
    }

    [Fact]
    public void TheUnnamedPartAndTrack_AreTheirKeywords()
    {
        string source = "mix { part volume -3dB  chords volume -6dB  voice pan 10L }\n"
            + "chords { section A { C | } }\nsection A { c'4 d e f | }\nform { A }\nscore { chords staff }\n";
        Clean(source);
        var plan = PlanOf(source);
        Assert.Equal(-3, plan.Of(Part(SyntaxFacts.UnnamedPartName)).VolumeDb);
        Assert.Equal(-6, plan.Of(new MixLine(MixLineKind.Chords, SyntaxFacts.UnnamedChordsName)).VolumeDb);
        Assert.Equal(-0.1, plan.Of(new MixLine(MixLineKind.Voice, SyntaxFacts.UnnamedPartName)).Pan);
        Assert.Equal(["part", "chords", "voice"], plan.Rows.Select(r => r.Key.ToString()));
    }

    [Fact]
    public void MixIsNotAReservedWord()
    {
        // A part may be named mix, and a singer's setting is spelled mix.NAME.
        Clean("part mix { clef treble }\nsection A { mix { c'4 d e f | } }\nform { A }\nscore { staff mix }\n"
            + "mix { mix volume -3dB }\n");
    }

    // ================================================================================
    // The name layer: what each score sounds with
    // ================================================================================

    private const string Three =
        "mix { melody volume -3dB pan 20L  bass volume +2dB }\n"
        + "mix stage { melody volume 0dB  bass volume -4dB pan 10R }\n" + Body
        + "score { staff melody  staff bass }\n"
        + "score live { mix stage  staff melody  staff bass }\n"
        + "score lesson { mix stage { bass volume +6dB }  staff bass }\n"
        + "score loud { mix { melody volume +3dB }  staff melody }\n";

    [Fact]
    public void AScoreWithNoMixItem_SoundsWithTheFilesDefault()
    {
        Clean(Three);
        var plan = PlanOf(Three);
        Assert.Null(plan.Name);
        Assert.Equal(new MixStrip(-3, -0.2), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(2, null), plan.Of(Part("bass")));
    }

    [Fact]
    public void ANamedReference_IsTheNamedMixAlone()
    {
        var plan = PlanOf(Three, "live");
        Assert.Equal("stage", plan.Name);
        // …not laid over the file's default: melody's pan is not the default's 20L.
        Assert.Equal(new MixStrip(0, null), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(-4, 0.1), plan.Of(Part("bass")));
        Assert.Equal(plan.Rows, MixPlanReader.Named(SyntaxTree.Parse(Three).GetRoot(), "stage")!.Rows);
    }

    [Fact]
    public void AReferencesBlock_ChangesTheSettingsItWrites()
    {
        var plan = PlanOf(Three, "lesson");
        Assert.Equal("stage", plan.Name);
        Assert.Equal(new MixStrip(6, 0.1), plan.Of(Part("bass")));     // the pan stays stage's
        Assert.Equal(new MixStrip(0, null), plan.Of(Part("melody")));
    }

    [Fact]
    public void ABareBlockInAScore_IsLaidOverTheFilesDefault()
    {
        var plan = PlanOf(Three, "loud");
        Assert.Null(plan.Name);
        Assert.Equal(new MixStrip(3, -0.2), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(2, null), plan.Of(Part("bass")));
    }

    [Fact]
    public void TheNamesAreListedInDocumentOrder()
    {
        var root = SyntaxTree.Parse("mix b { }\nmix { }\nmix a { }\n" + Body + Score).GetRoot();
        Assert.Equal(["b", "a"], MixPlanReader.Names(root));
        Assert.Null(MixPlanReader.Named(root, "c"));
    }

    // ================================================================================
    // The playback's answer (lilysharp/playback): what the editor mixes by
    // ================================================================================

    private static LilySharp.Core.Playback.PlaybackResponse Playback(string doc, string? score, string? mix = null)
    {
        var server = new LilySharp.Lsp.LilySharpLanguageServer(System.IO.Stream.Null, System.IO.Stream.Null);
        var uri = new Uri("file:///mix.lys");
        server.DidOpen(new LilySharp.Lsp.Protocol.DidOpenTextDocumentParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentItem { Uri = uri, Text = doc, Version = 1, LanguageId = "lilysharp" },
        });
        var answer = server.GetPlayback(new LilySharp.Lsp.PlaybackParams
        {
            TextDocument = new LilySharp.Lsp.Protocol.TextDocumentIdentifier { Uri = uri },
            RenderName = score,
            MixName = mix,
        });
        Assert.Null(answer.Error);
        return answer;
    }

    [Fact]
    public void ThePlaybackSaysTheMixTheScoreSoundsWith()
    {
        string doc = "mix { melody volume -6dB pan 20L  chords harmony volume -60dB  voice melody pan 10R  master volume +6dB }\n"
            + "mix stage { bass volume -20dB }\n" + Body
            + "score { chords harmony  staff melody  staff bass }\nscore live { mix stage  staff melody  staff bass }\n";
        var mix = Playback(doc, null).Mix!;
        Assert.Null(mix.Name);
        Assert.Null(mix.Own);
        Assert.Equal(["stage"], mix.Names);
        Assert.Equal(["part", "chords", "voice", "master"], mix.Lines.Select(l => l.Kind));
        Assert.Equal(["melody", "harmony", "melody", ""], mix.Lines.Select(l => l.Name));
        // …and the tracks of the answer's Parts the lines are.
        Assert.Equal(["melody", "harmony (chords)", "melody", null], mix.Lines.Select(l => l.Track));
        Assert.Contains("harmony (chords)", Playback(doc, null).Parts!);
        Assert.Equal([-6.0, -60.0, null, 6.0], mix.Lines.Select(l => l.Volume));
        Assert.Equal(0.5011872336272722, mix.Lines[0].Gain!.Value, 12);
        Assert.Equal(0, mix.Lines[1].Gain);     // the bottom of the fader: silent
        Assert.Null(mix.Lines[2].Gain);
        Assert.Equal([-0.2, null, 0.1, null], mix.Lines.Select(l => l.Pan));

        var live = Playback(doc, "live").Mix!;
        Assert.Equal("stage", live.Name);
        Assert.Equal("stage", live.Own);
        Assert.Equal(0.1, Assert.Single(live.Lines).Gain!.Value, 12);
    }

    [Fact]
    public void AMixAskedFor_IsHeardInPlaceOfTheScoresOwn()
    {
        string doc = "mix { melody volume -6dB }\nmix stage { bass volume -20dB }\n" + Body + Score;
        var heard = Playback(doc, null, "stage").Mix!;
        Assert.Equal("stage", heard.Name);
        Assert.Null(heard.Own);     // the score itself names none
        Assert.Equal("bass", Assert.Single(heard.Lines).Name);
        // A name no mix has: the score's own.
        Assert.Equal("melody", Assert.Single(Playback(doc, null, "hall").Mix!.Lines).Name);
    }

    [Fact]
    public void AFileWithNoMix_AnswersAnEmptyOne()
    {
        var mix = Playback(Body + Score, null).Mix!;
        Assert.Null(mix.Name);
        Assert.Empty(mix.Names);
        Assert.Empty(mix.Lines);
    }

    [Fact]
    public void AMixDoesNotMoveThePage()
    {
        var opt = new SvgRenderOptions { EmbedFont = false };
        string with = SvgGenerator.Generate(SyntaxTree.Parse(Body + Score + "mix { melody volume -3dB }\n"), opt);
        string without = SvgGenerator.Generate(SyntaxTree.Parse(Body + Score), opt);
        Assert.Equal(without, with);
    }

    // ================================================================================
    // Refusals
    // ================================================================================

    [Theory]
    [InlineData("mix { flute volume -3dB }", DiagnosticCodes.UnknownMixLine)]            // no such part
    [InlineData("mix { voice flute volume -3dB }", DiagnosticCodes.UnknownMixLine)]
    [InlineData("mix { chords riff volume -3dB }", DiagnosticCodes.UnknownMixLine)]      // no such chord track
    [InlineData("mix { chords volume -3dB }", DiagnosticCodes.UnknownMixLine)]           // …and no unnamed one
    [InlineData("mix { part volume -3dB }", DiagnosticCodes.UnknownMixLine)]             // the parts are named
    [InlineData("mix { volume -3dB }", DiagnosticCodes.MixRowBadWord)]                   // a setting with no line
    [InlineData("mix { -3dB }", DiagnosticCodes.MixRowBadWord)]
    [InlineData("mix { melody volume }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody volume pan 20L }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody volume -3 }", DiagnosticCodes.MixSettingBadValue)]         // no unit
    [InlineData("mix { melody volume -3db }", DiagnosticCodes.MixSettingBadValue)]       // dB is spelled dB
    [InlineData("mix { melody volume 80% }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody volume +7dB }", DiagnosticCodes.MixSettingBadValue)]       // off the fader
    [InlineData("mix { melody volume -61dB }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody pan 20 }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody pan 0L }", DiagnosticCodes.MixSettingBadValue)]            // the middle is C
    [InlineData("mix { melody pan 101R }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody pan 20l }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody pan left }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix { melody { volume -3dB } }", DiagnosticCodes.MixRowBadWord)]        // no row opens a block
    [InlineData("mix", DiagnosticCodes.MixNeedsABlock)]
    [InlineData("mix stage", DiagnosticCodes.NamedMixNeedsABlock)]
    [InlineData("mix stage { }\nmix stage { }", DiagnosticCodes.DuplicateMixName)]
    public void ABlockIsRefused(string block, string code)
        => Assert.Contains(code, Codes(block + "\n" + Body + Score));

    [Theory]
    [InlineData("mix { melody volume -3dB volume -4dB }", DiagnosticCodes.DuplicateMixSetting)]
    [InlineData("mix { melody volume -3dB  bass pan C  melody volume -4dB }", DiagnosticCodes.DuplicateMixSetting)]
    [InlineData("mix { melody }", DiagnosticCodes.MixRowBadWord)]                        // a row that sets nothing
    [InlineData("mix { }\nmix { }", DiagnosticCodes.DuplicateGlobalSetting)]
    public void ABlockIsWarnedAbout(string block, string code)
    {
        var found = All(block + "\n" + Body + Score);
        Assert.Contains(found, d => d.Code == code && d.Severity == DiagnosticSeverity.Warning);
        Assert.DoesNotContain(found, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void ARepeatedSetting_TakesTheLast()
    {
        var plan = PlanOf("mix { melody volume -3dB  bass pan C  melody volume -4dB pan 5L }\n" + Body + Score);
        Assert.Equal(new MixStrip(-4, -0.05), plan.Of(Part("melody")));
    }

    [Theory]
    [InlineData("score { mix  staff melody }", DiagnosticCodes.UnknownMixName)]          // `staff` read as the name
    [InlineData("score { mix }", DiagnosticCodes.ScoreMixNeedsAName)]
    [InlineData("score { mix hall  staff melody }", DiagnosticCodes.UnknownMixName)]
    [InlineData("score { mix { flute volume -3dB }  staff melody }", DiagnosticCodes.UnknownMixLine)]
    public void AScoresItemIsRefused(string score, string code)
        => Assert.Contains(code, Codes("mix stage { melody volume -3dB }\n" + Body + score + "\n"));

    [Fact]
    public void TwoMixItemsInOneScore_TheLastWins()
    {
        string source = "mix stage { melody volume -3dB }\nmix hall { melody volume -9dB }\n" + Body
            + "score { mix stage  mix hall  staff melody }\n";
        var found = All(source);
        Assert.Equal([DiagnosticCodes.DuplicateMixReference], found.Select(d => d.Code));
        Assert.Equal("hall", PlanOf(source).Name);
    }

    [Fact]
    public void ARowOfAPartTheScoreDoesNotSound_IsNothing()
    {
        // A mix is shared by the file's scores: each takes the rows of the lines it has.
        Clean("mix stage { melody volume -3dB  bass volume -4dB }\n" + Body + "score { mix stage  staff bass }\n");
    }

    [Fact]
    public void ANamedMixNoScoreReferences_IsNotWarnedAbout()
        => Clean("mix stage { melody volume -3dB }\n" + Body + Score);

    [Fact]
    public void AnUnknownLine_NamesTheFilesParts()
    {
        var d = Assert.Single(All("mix { flute volume -3dB }\n" + Body + Score));
        Assert.Equal(DiagnosticCodes.UnknownMixLine, d.Code);
        Assert.Contains("No part is named 'flute'", d.Message);
        Assert.Contains("bass, melody", d.Message);
        Assert.Equal("flute", ("mix { flute volume -3dB }\n" + Body + Score).Substring(d.Span.Start, d.Span.Length));
    }
}
