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
using LilySharp.Core.Midi;
using LilySharp.Core.Playback;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A chord row's sound (owner's decision 2026-12-03): <c>midiInstrument</c> and <c>sound</c> at a <c>chords</c> block's head,
/// as a part header writes them — once, a block of them alone at the top level. The track <c>prog (chords)</c> plays the
/// General MIDI sound; Suonatore is given the VST3 sound with it.
/// </summary>
[Trait("Category", "Unit")]
public class ChordRowSoundTests
{
    private const string BySection =
        "time 4/4\npart mel { clef treble }\n"
        + "chords prog { midiInstrument \"string ensemble 1\"  sound \"HALion Sonic/Warm Pad\" }\n"
        + "section A { mel { c'1 | d'1 | }  chords prog { C | G7 | } }\n"
        + "form { A }\nscore { chords prog  staff mel }\n";

    private const string ByPart =
        "time 4/4\nchords prog { midiInstrument \"church organ\" }\n"
        + "part mel { clef treble  section A { c'1 | d'1 | } }\n"
        + "chords prog { section A { C | G7 | } }\n"
        + "form { A }\nscore { chords prog  staff mel }\n";

    private static SyntaxTree Parse(string source)
    {
        var tree = SyntaxTree.Parse(source);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        return tree;
    }

    [Fact]
    public void TheRowsSound_IsReadFromItsDeclaration_AndItsChordsAreItsItems()
    {
        var tree = Parse(BySection);
        var root = tree.GetRoot();
        Assert.Equal("string ensemble 1", ChordRowSettings.MidiInstrumentOf(root, "prog"));
        Assert.Equal(48, ChordRowSettings.MidiProgramOf(root, "prog"));
        Assert.Equal("HALion Sonic/Warm Pad", ChordRowSettings.SoundOf(root, "prog"));
        var blocks = root.DescendantNodes<ChordPartBlockSyntax>().ToList();
        Assert.True(blocks[0].IsSettingsOnly);
        Assert.Empty(blocks[0].Items);
        Assert.False(blocks[1].IsSettingsOnly);
        Assert.DoesNotContain(blocks[1].Items, i => i is PropertyAssignmentSyntax);
    }

    [Fact]
    public void TheRowsTrack_PlaysItsMidiInstrument_ElseTheDefaultSound()
    {
        var midi = new MidiExporter().Export(Parse(BySection));
        var row = midi.Tracks.Single(t => t.Name == "prog (chords)");
        Assert.Equal(48, row.Program);
        Assert.NotEmpty(row.Notes);
        // (no midiInstrument: the default sound, as before)
        var plain = new MidiExporter().Export(Parse(BySection.Replace("midiInstrument \"string ensemble 1\"  ", "")));
        Assert.Equal(0, plain.Tracks.Single(t => t.Name == "prog (chords)").Program);
    }

    [Fact]
    public void AFileGroupedByPart_TakesTheDeclarationAtTheTopLevel()
    {
        // (LYS2011 asks a flat top-level track for sections: the row's sound alone has no bars to anchor)
        var tree = Parse(ByPart);
        Assert.Equal(19, ChordRowSettings.MidiProgramOf(tree.GetRoot(), "prog"));
        Assert.Equal(19, new MidiExporter().Export(tree).Tracks.Single(t => t.Name == "prog (chords)").Program);
    }

    [Fact]
    public void Suonatore_IsGivenTheRowsSound_OnItsTrack()
    {
        var tree = Parse(BySection);
        var song = LinkSong.Of(tree, RenderSpecParser.Choose(RenderSpecParser.FindAll(tree), null));
        Assert.Null(song.Error);
        var row = song.Parts.Single(p => p.Name == "prog (chords)");
        Assert.Equal("HALion Sonic/Warm Pad", row.Sound);
        Assert.Equal(48, row.Program);
        Assert.Null(song.Parts.Single(p => p.Name == "mel").Sound);
    }

    [Fact]
    public void TheValues_AreCheckedAsAPartHeadersAre_AndARowSoundsOneWay()
    {
        Assert.Contains(Validate(BySection.Replace("string ensemble 1", "string machine")), d => d.Message.Contains("Unknown midiInstrument"));
        Assert.Contains(Validate(BySection.Replace("chords prog { C | G7 | }", "chords prog { midiInstrument \"church organ\" C | G7 | }")),
            d => d.Code == DiagnosticCodes.ChordRowSettingConflict);
        // (the same value again is no conflict; the file as written says nothing)
        Assert.DoesNotContain(Validate(BySection.Replace("chords prog { C | G7 | }", "chords prog { midiInstrument \"string ensemble 1\" C | G7 | }")),
            d => d.Code == DiagnosticCodes.ChordRowSettingConflict);
        Assert.DoesNotContain(Validate(BySection), d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(Validate(ByPart), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Theory]
    [InlineData("chords prog { ", true)]
    [InlineData("chords prog { mid", true)]
    [InlineData("chords prog { midiInstrument \"church organ\" ", true)]
    [InlineData("chords prog { midiInstrument \"church organ\"  sound \"HALion Sonic/Warm Pad\" ", true)]
    [InlineData("chords prog { C | ", false)]
    [InlineData("section A { chords prog { C ", false)]
    [InlineData("part p { ", false)]
    public void TheEditor_OffersTheSoundWords_AtABlocksHeadAlone(string text, bool head)
    {
        Assert.Equal(head, LilySharp.Lsp.LilySharpLanguageServer.AtChordsBlockHead(text, text.Length));
        var items = LilySharp.Lsp.LilySharpLanguageServer.ChordRowSettingCompletions();
        Assert.Equal(["midiInstrument", "sound"], items.Select(i => i.Label));
        Assert.All(items, i => Assert.Equal("editor.action.triggerSuggest", i.Command!.CommandIdentifier));
    }

    [Fact]
    public void ARowsSound_StepsAsTheRowsTrack()
    {
        // (the step keys on `sound "…"` ask Suonatore for the track the song names: `prog (chords)`)
        string text = BySection;
        int at = text.IndexOf("HALion", System.StringComparison.Ordinal);
        var step = LilySharp.Core.Editing.NoteStepper.Step(text, SyntaxTree.Parse(text), [(at, at)], +1);
        Assert.NotNull(step.Sound);
        Assert.Equal("prog (chords)", step.Sound!.Part);
    }

    private static System.Collections.Generic.IReadOnlyList<Diagnostic> Validate(string src) => SemanticValidation.Run(SyntaxTree.Parse(src));
}
