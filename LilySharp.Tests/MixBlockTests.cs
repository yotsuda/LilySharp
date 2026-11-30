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
/// The <c>mix NAME { }</c> block (docs/mix-engine-design.md §4): its rows' reading, its refusals,
/// the name every mix has (owner's decision 2026-11-28: a block with no name is refused, and a
/// score that names no mix sounds as written) and what each score resolves to. What the mix does
/// to the SOUND is the playback's tests'.
/// </summary>
[Trait("Category", "Unit")]
public class MixBlockTests
{
    private const string Body =
        "part melody { clef treble }\npart bass { clef bass }\n"
        + "chords harmony { section A { C | } }\n"
        + "section A { melody { c'4 d e f | } bass { c1 | } }\nform { A }\n";

    /// <summary>The unnamed score, sounding with the mix <c>m</c>.</summary>
    private const string Score = "score { mix m  chords harmony  staff melody  staff bass }\n";

    /// <summary>The unnamed score naming no mix: it sounds as written.</summary>
    private const string Plain = "score { chords harmony  staff melody  staff bass }\n";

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
        string source = "mix m {\n  melody volume -3dB pan 20L\n  bass volume +2.5dB\n  chords harmony pan 100R\n"
            + "  voice melody volume 0dB\n  audio volume -60dB\n  score pan C volume 6dB\n}\n" + Body + Score;
        Clean(source);
        var plan = PlanOf(source);
        Assert.Equal("m", plan.Name);
        Assert.Equal(new MixStrip(-3, -0.2), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(2.5, null), plan.Of(Part("bass")));
        Assert.Equal(new MixStrip(null, 1), plan.Of(new MixLine(MixLineKind.Chords, "harmony")));
        Assert.Equal(new MixStrip(0, null), plan.Of(new MixLine(MixLineKind.Voice, "melody")));
        Assert.Equal(new MixStrip(-60, null), plan.Of(MixLine.Recording));
        Assert.Equal(new MixStrip(6, 0), plan.Of(MixLine.Score));
        Assert.Equal(["melody", "bass", "chords harmony", "voice melody", "audio", "score"],
            plan.Rows.Select(r => r.Key.ToString()));
    }

    [Fact]
    public void RowsAreCutByTheirWords_NotByLines()
    {
        var plan = PlanOf("mix m { melody volume -3dB bass pan 20R volume -1dB }\n" + Body + Score);
        Assert.Equal(new MixStrip(-3, null), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(-1, 0.2), plan.Of(Part("bass")));
    }

    [Fact]
    public void ALineWithNoRow_SoundsAsWritten()
    {
        var plan = PlanOf("mix m { melody volume -6dB }\n" + Body + Score);
        Assert.True(plan.Of(Part("bass")).IsEmpty);
        Assert.Equal(1, plan.Of(Part("bass")).Gain);
        Assert.Same(MixPlan.Empty, PlanOf(Body + Plain));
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
            PlanOf($"mix m {{ melody volume {text} }}\n" + Body + Score).Of(Part("melody")).VolumeDb);
    }

    [Theory]
    [InlineData(-0.2, "20L")]
    [InlineData(1, "100R")]
    [InlineData(0, "C")]
    [InlineData(0.004, "C")]
    public void APlaceIsSpelledAsARowReadsIt(double pan, string text)
    {
        Assert.Equal(text, MixPlanReader.SpellPan(pan));
        Assert.Equal(Math.Round(pan, 2) + 0.0, PlanOf($"mix m {{ melody pan {text} }}\n" + Body + Score).Of(Part("melody")).Pan);
    }

    [Fact]
    public void TheUnnamedPartAndTrack_AreTheirKeywords()
    {
        string source = "mix m { part volume -3dB  chords volume -6dB  voice pan 10L }\n"
            + "chords { section A { C | } }\nsection A { c'4 d e f | }\nform { A }\nscore { mix m  chords staff }\n";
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
        string source = "part mix { clef treble }\nsection A { mix { c'4 d e f | } }\nform { A }\nscore { mix m  staff mix }\n"
            + "mix m { mix volume -3dB }\n";
        Clean(source);
        Assert.Equal(-3, PlanOf(source).Of(Part("mix")).VolumeDb);
    }

    // ================================================================================
    // The name layer: what each score sounds with
    // ================================================================================

    private const string Three =
        "mix room { melody volume -3dB pan 20L  bass volume +2dB }\n"
        + "mix stage { melody volume 0dB  bass volume -4dB pan 10R }\n" + Body
        + "score { staff melody  staff bass }\n"
        + "score home { mix room  staff melody  staff bass }\n"
        + "score live { mix stage  staff melody  staff bass }\n"
        + "score lesson { mix stage { bass volume +6dB }  staff bass }\n";

    // There is no mix of the file's own (owner's decision 2026-11-28): the mixes the file
    // declares are heard by the scores that name them, and by no other.
    [Fact]
    public void AScoreWithNoMixItem_SoundsAsWritten_WhateverMixesTheFileDeclares()
    {
        Clean(Three);
        var tree = SyntaxTree.Parse(Three);
        Assert.Equal(["room", "stage"], MixPlanReader.Names(tree.GetRoot()));
        var plan = PlanOf(Three);
        Assert.Null(plan.Name);
        Assert.Empty(plan.Rows);
        Assert.Same(MixPlan.Empty, plan);
        Assert.True(plan.Of(Part("melody")).IsEmpty);
        Assert.Equal(1, plan.Of(Part("bass")).Gain);
        // …and a file with no score block at all has no score to name one.
        Assert.Empty(MixPlanReader.ResolveFor(tree.GetRoot(), null).Rows);
    }

    [Fact]
    public void ANamedReference_IsTheNamedMixAlone()
    {
        var plan = PlanOf(Three, "live");
        Assert.Equal("stage", plan.Name);
        // …not laid over another of the file's mixes: melody's pan is not room's 20L.
        Assert.Equal(new MixStrip(0, null), plan.Of(Part("melody")));
        Assert.Equal(new MixStrip(-4, 0.1), plan.Of(Part("bass")));
        Assert.Equal(plan.Rows, MixPlanReader.Named(SyntaxTree.Parse(Three).GetRoot(), "stage")!.Rows);

        var home = PlanOf(Three, "home");
        Assert.Equal("room", home.Name);
        Assert.Equal(new MixStrip(-3, -0.2), home.Of(Part("melody")));
        Assert.Equal(new MixStrip(2, null), home.Of(Part("bass")));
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
    public void TheNamesAreListedInDocumentOrder()
    {
        // (the block with no name between them is refused, and is none of the file's mixes)
        var root = SyntaxTree.Parse("mix b { }\nmix { }\nmix a { }\n" + Body + Plain).GetRoot();
        Assert.Equal(["b", "a"], MixPlanReader.Names(root));
        Assert.Null(MixPlanReader.Named(root, "c"));
    }

    // ================================================================================
    // Every mix has a name (LYS9211)
    // ================================================================================

    /// <summary>The source with <paramref name="block"/> written at the top level, or as the
    /// unnamed score's own item.</summary>
    private static string Nameless(bool inScore, string block) => inScore
        ? Body + "score { " + block + "  chords harmony  staff melody  staff bass }\n"
        : block + "\n" + Body + Plain;

    [Theory]
    [InlineData(false, "mix { melody volume -3dB }")]
    [InlineData(false, "mix { }")]
    [InlineData(false, "mix {\n  melody volume -3dB pan 20L\n  bass volume +2dB\n}")]
    [InlineData(true, "mix { melody volume -3dB }")]
    [InlineData(true, "mix { }")]
    [InlineData(true, "mix {\n  melody volume -3dB pan 20L\n  bass volume +2dB\n}")]
    public void ABlockWithNoName_IsRefusedOnce_AtItsWord(bool inScore, string block)
    {
        string source = Nameless(inScore, block);
        var d = Assert.Single(All(source));
        Assert.Equal(DiagnosticCodes.MixNeedsAName, d.Code);
        Assert.Equal("LYS9211", d.Code);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Equal(source.IndexOf("mix {", StringComparison.Ordinal), d.Span.Start);
        Assert.Equal("mix", source.Substring(d.Span.Start, d.Span.Length));
        // It is the parser's: the file does not compile.
        Assert.True(SyntaxTree.Parse(source).HasErrors);
    }

    // The block is refused and read all the same: what is wrong in its rows is said beside the
    // missing name, where it stands.
    [Theory]
    [InlineData(false, "mix { flute volume -3dB }", DiagnosticCodes.UnknownMixLine, "flute")]
    [InlineData(false, "mix { melody volume loud }", DiagnosticCodes.MixSettingBadValue, "loud")]
    [InlineData(false, "mix { melody pan 101R }", DiagnosticCodes.MixSettingBadValue, "101R")]
    [InlineData(false, "mix { volume -3dB }", DiagnosticCodes.MixRowBadWord, "volume")]
    [InlineData(true, "mix { flute volume -3dB }", DiagnosticCodes.UnknownMixLine, "flute")]
    [InlineData(true, "mix { melody volume loud }", DiagnosticCodes.MixSettingBadValue, "loud")]
    [InlineData(true, "mix { melody pan 101R }", DiagnosticCodes.MixSettingBadValue, "101R")]
    [InlineData(true, "mix { volume -3dB }", DiagnosticCodes.MixRowBadWord, "volume")]
    public void ABlockWithNoName_HasItsRowsCheckedAllTheSame(bool inScore, string block, string code, string at)
    {
        string source = Nameless(inScore, block);
        var found = All(source);
        Assert.Equal(2, found.Length);
        var name = Assert.Single(found, d => d.Code == DiagnosticCodes.MixNeedsAName);
        Assert.Equal("mix", source.Substring(name.Span.Start, name.Span.Length));
        var row = Assert.Single(found, d => d.Code == code);
        Assert.Equal(source.IndexOf(at, StringComparison.Ordinal), row.Span.Start);
    }

    [Fact]
    public void ABlockWithNoName_IsNoScoresMix()
    {
        // At the top level: it is not the file's mix — the score that names none sounds as written…
        var top = SyntaxTree.Parse("mix { melody volume -3dB pan 20L }\nmix stage { bass volume -4dB }\n" + Body + Plain
            + "score live { mix stage  staff melody  staff bass }\n");
        var specs = RenderSpecParser.FindAll(top);
        Assert.Same(MixPlan.Empty, MixPlanReader.ResolveFor(top.GetRoot(), RenderSpecParser.Choose(specs, "")));
        // …it is not among the file's mixes, and is laid under no named one.
        Assert.Equal(["stage"], MixPlanReader.Names(top.GetRoot()));
        var live = MixPlanReader.ResolveFor(top.GetRoot(), RenderSpecParser.Choose(specs, "live"));
        Assert.Equal("stage", live.Name);
        Assert.True(live.Of(Part("melody")).IsEmpty);
        Assert.Equal(new MixStrip(-4, null), live.Of(Part("bass")));
        // No choice hears it either: neither the score's own nor (Default).
        Assert.Empty(MixPlanReader.Heard(top.GetRoot(), RenderSpecParser.Choose(specs, ""), null).Rows);
        Assert.Empty(MixPlanReader.Heard(top.GetRoot(), RenderSpecParser.Choose(specs, ""), MixPlanReader.DefaultChoice).Rows);

        // As a score's item: its rows are laid over nothing, and the score sounds as written.
        var item = SyntaxTree.Parse("mix stage { bass volume -4dB }\n" + Body
            + "score loud { mix { melody volume +3dB }  staff melody  staff bass }\n");
        var loud = MixPlanReader.ResolveFor(item.GetRoot(), RenderSpecParser.Choose(RenderSpecParser.FindAll(item), "loud"));
        Assert.Null(loud.Name);
        Assert.Empty(loud.Rows);
    }

    // Until 2026-11-28 the last of several unnamed blocks was the file's and the others were
    // warned about (LYS9105). Now each is refused by itself, and there is nothing to overwrite.
    [Fact]
    public void TwoBlocksWithNoName_AreEachRefused_AndNeitherIsWarnedAbout()
    {
        string source = "mix { melody volume -3dB }\nmix { bass volume -4dB }\n" + Body + Plain;
        var found = All(source);
        Assert.Equal([DiagnosticCodes.MixNeedsAName, DiagnosticCodes.MixNeedsAName], found.Select(d => d.Code));
        Assert.Equal([0, source.IndexOf("mix { bass", StringComparison.Ordinal)], found.Select(d => d.Span.Start).Order());
        Assert.DoesNotContain(found, d => d.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public void TheRefusal_SaysHowAMixIsNamed_AtEachPlace()
    {
        var top = Assert.Single(All(Nameless(false, "mix { melody volume -3dB }")));
        Assert.Contains("A mix has a name", top.Message);
        Assert.Contains("mix stage {", top.Message);
        Assert.Contains("sounds as written", top.Message);
        var item = Assert.Single(All(Nameless(true, "mix { melody volume -3dB }")));
        Assert.Contains("A score's mix item names its mix", item.Message);
        Assert.Contains("mix NAME", item.Message);
        // The word alone is refused as it was, by its own codes, with the name in what is asked for.
        var bare = Assert.Single(All("mix\n" + Body + Plain));
        Assert.Equal(DiagnosticCodes.MixNeedsABlock, bare.Code);
        Assert.Contains("a name and a block", bare.Message);
        var bareItem = Assert.Single(All(Body + "score { mix }\n"), d => d.Code == DiagnosticCodes.ScoreMixNeedsAName);
        Assert.Contains("names its mix", bareItem.Message);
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
        string doc = "mix m { melody volume -6dB pan 20L  chords harmony volume -60dB  voice melody pan 10R  score volume +6dB }\n"
            + "mix stage { bass volume -20dB }\n" + Body
            + "score { mix m  chords harmony  staff melody  staff bass }\nscore live { mix stage  staff melody  staff bass }\n";
        var mix = Playback(doc, null).Mix!;
        Assert.Equal("m", mix.Name);
        Assert.Equal("m", mix.Own);
        Assert.Equal(["m", "stage"], mix.Names);
        Assert.Equal(["part", "chords", "voice", "score"], mix.Lines.Select(l => l.Kind));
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
        string mixes = "mix m { melody volume -6dB }\nmix stage { bass volume -20dB }\n";
        string doc = mixes + Body + Score;
        var heard = Playback(doc, null, "stage").Mix!;
        Assert.Equal("stage", heard.Name);
        Assert.Equal("m", heard.Own);       // the score's own is said beside the one heard
        Assert.Equal("bass", Assert.Single(heard.Lines).Name);
        // A name no mix has: the score's own.
        var own = Playback(doc, null, "hall").Mix!;
        Assert.Equal("m", own.Name);
        Assert.Equal("melody", Assert.Single(own.Lines).Name);
        // No mix chosen over the score's own: every line as written.
        var none = Playback(doc, null, MixPlanReader.DefaultChoice).Mix!;
        Assert.Null(none.Name);
        Assert.Equal("m", none.Own);
        Assert.Empty(none.Lines);

        // A score that names no mix: one asked for is heard all the same, and it has none of its own…
        string plain = mixes + Body + Plain;
        var tried = Playback(plain, null, "stage").Mix!;
        Assert.Equal("stage", tried.Name);
        Assert.Null(tried.Own);
        Assert.Equal("bass", Assert.Single(tried.Lines).Name);
        // …so a name no mix has leaves it as written.
        var written = Playback(plain, null, "hall").Mix!;
        Assert.Null(written.Name);
        Assert.Empty(written.Lines);
    }

    [Fact]
    public void AFileWithNoMix_AnswersAnEmptyOne()
    {
        var mix = Playback(Body + Plain, null).Mix!;
        Assert.Null(mix.Name);
        Assert.Empty(mix.Names);
        Assert.Empty(mix.Lines);
    }

    [Fact]
    public void AScoreThatNamesNoMix_AnswersAnEmptyOne_AndTheFilesNames()
    {
        var mix = Playback("mix m { melody volume -6dB }\nmix stage { bass volume -20dB }\n" + Body + Plain, null).Mix!;
        Assert.Null(mix.Name);
        Assert.Null(mix.Own);
        Assert.Equal(["m", "stage"], mix.Names);
        Assert.Empty(mix.Lines);
    }

    [Fact]
    public void AMixDoesNotMoveThePage()
    {
        var opt = new SvgRenderOptions { EmbedFont = false };
        string with = SvgGenerator.Generate(SyntaxTree.Parse(Body + Score + "mix m { melody volume -3dB }\n"), opt);
        string without = SvgGenerator.Generate(SyntaxTree.Parse(Body + Plain), opt);
        Assert.Equal(without, with);
    }

    // ================================================================================
    // Refusals
    // ================================================================================

    [Theory]
    [InlineData("mix m { flute volume -3dB }", DiagnosticCodes.UnknownMixLine)]            // no such part
    [InlineData("mix m { voice flute volume -3dB }", DiagnosticCodes.UnknownMixLine)]
    [InlineData("mix m { chords riff volume -3dB }", DiagnosticCodes.UnknownMixLine)]      // no such chord track
    [InlineData("mix m { chords volume -3dB }", DiagnosticCodes.UnknownMixLine)]           // …and no unnamed one
    [InlineData("mix m { part volume -3dB }", DiagnosticCodes.UnknownMixLine)]             // the parts are named
    [InlineData("mix m { volume -3dB }", DiagnosticCodes.MixRowBadWord)]                   // a setting with no line
    [InlineData("mix m { -3dB }", DiagnosticCodes.MixRowBadWord)]
    [InlineData("mix m { melody volume }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody volume pan 20L }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody volume -3 }", DiagnosticCodes.MixSettingBadValue)]         // no unit
    [InlineData("mix m { melody volume -3db }", DiagnosticCodes.MixSettingBadValue)]       // dB is spelled dB
    [InlineData("mix m { melody volume 80% }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody volume +7dB }", DiagnosticCodes.MixSettingBadValue)]       // off the fader
    [InlineData("mix m { melody volume -61dB }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody pan 20 }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody pan 0L }", DiagnosticCodes.MixSettingBadValue)]            // the middle is C
    [InlineData("mix m { melody pan 101R }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody pan 20l }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody pan left }", DiagnosticCodes.MixSettingBadValue)]
    [InlineData("mix m { melody { volume -3dB } }", DiagnosticCodes.MixRowBadWord)]        // no row opens a block
    [InlineData("mix", DiagnosticCodes.MixNeedsABlock)]
    [InlineData("mix stage", DiagnosticCodes.NamedMixNeedsABlock)]
    [InlineData("mix stage { }\nmix stage { }", DiagnosticCodes.DuplicateMixName)]
    [InlineData("mix { }", DiagnosticCodes.MixNeedsAName)]                                 // every mix has a name
    public void ABlockIsRefused(string block, string code)
    {
        var found = All(block + "\n" + Body + Plain);
        Assert.Contains(found, d => d.Code == code && d.Severity == DiagnosticSeverity.Error);
        // (a block that HAS its name is not asked for one)
        if (code != DiagnosticCodes.MixNeedsAName)
            Assert.DoesNotContain(found, d => d.Code == DiagnosticCodes.MixNeedsAName);
    }

    [Theory]
    [InlineData("mix m { melody volume -3dB volume -4dB }", DiagnosticCodes.DuplicateMixSetting)]
    [InlineData("mix m { melody volume -3dB  bass pan C  melody volume -4dB }", DiagnosticCodes.DuplicateMixSetting)]
    [InlineData("mix m { melody }", DiagnosticCodes.MixRowBadWord)]                        // a row that sets nothing
    public void ABlockIsWarnedAbout(string block, string code)
    {
        var found = All(block + "\n" + Body + Score);
        Assert.Contains(found, d => d.Code == code && d.Severity == DiagnosticSeverity.Warning);
        Assert.DoesNotContain(found, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void ARepeatedSetting_TakesTheLast()
    {
        var plan = PlanOf("mix m { melody volume -3dB  bass pan C  melody volume -4dB pan 5L }\n" + Body + Score);
        Assert.Equal(new MixStrip(-4, -0.05), plan.Of(Part("melody")));
    }

    [Theory]
    [InlineData("score { mix  staff melody }", DiagnosticCodes.UnknownMixName)]          // `staff` read as the name
    [InlineData("score { mix }", DiagnosticCodes.ScoreMixNeedsAName)]
    [InlineData("score { mix hall  staff melody }", DiagnosticCodes.UnknownMixName)]
    [InlineData("score { mix stage { flute volume -3dB }  staff melody }", DiagnosticCodes.UnknownMixLine)]
    [InlineData("score { mix { bass volume +3dB }  staff melody }", DiagnosticCodes.MixNeedsAName)]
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
        => Clean("mix stage { melody volume -3dB }\n" + Body + Plain);

    [Fact]
    public void AnUnknownLine_NamesTheFilesParts()
    {
        var d = Assert.Single(All("mix m { flute volume -3dB }\n" + Body + Score));
        Assert.Equal(DiagnosticCodes.UnknownMixLine, d.Code);
        Assert.Contains("No part is named 'flute'", d.Message);
        Assert.Contains("bass, melody", d.Message);
        Assert.Equal("flute", ("mix m { flute volume -3dB }\n" + Body + Score).Substring(d.Span.Start, d.Span.Length));
    }

    // The recording's row is `audio` (the mixer's AUDIO); an unknown line's message names it among the line words.
    [Fact]
    public void TheRecordingsRow_IsAudio()
    {
        Clean("mix m { audio volume -4dB pan 20R }\n" + Body + Score);
        var d = Assert.Single(All("mix m { flute volume -4dB }\n" + Body + Score));
        Assert.Contains("audio", d.Message);
    }

    // The score as a whole is the row `score` (owner's decision 2026-12-01: the mixer's SCORE group's
    // fader and knob): in a declaration and in a score's own block over it, `score` the keyword
    // notwithstanding; an unknown line's message names it among the line words.
    [Fact]
    public void TheScoresRow_IsScore()
    {
        Clean("mix m { score volume -3dB pan 10L }\n" + Body + Score);
        Assert.Equal(new MixStrip(-3, -0.1), PlanOf("mix m { score volume -3dB pan 10L }\n" + Body + Score).Of(MixLine.Score));
        string over = "mix m { score volume -3dB  melody pan 20L }\n" + Body
            + "score { mix m { score volume -6dB }  staff melody  staff bass }\n";
        Clean(over);
        var plan = PlanOf(over);
        Assert.Equal(new MixStrip(-6, null), plan.Of(MixLine.Score));
        Assert.Equal(new MixStrip(null, -0.2), plan.Of(Part("melody")));
        Assert.Contains("score", Assert.Single(All("mix m { flute volume -4dB }\n" + Body + Score)).Message);
    }

    // No `master` row: the word is a part's name like any other, and the file has no such part.
    [Fact]
    public void MasterIsNoRow()
    {
        var d = Assert.Single(All("mix m { master volume -3dB }\n" + Body + Score));
        Assert.Equal(DiagnosticCodes.UnknownMixLine, d.Code);
        Assert.Contains("No part is named 'master'", d.Message);
    }
}
