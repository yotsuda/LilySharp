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
/// Completion inside a part { } header offers the part PROPERTY names (a part
/// body holds properties and inner sections, never notes), and completion
/// right after a value-taking property offers its values. (<c>removeEmpty</c>'s
/// values are served on the SCORE item since 2026-09-08 — StaffLinesCompletionTests.)
/// </summary>
[Trait("Category", "Unit")]
public class PartPropertyCompletionTests
{
    private static LilySharpLanguageServer.CompletionContext ContextOf(string text)
        => LilySharpLanguageServer.GetCompletionContext(text, text.Length);

    [Theory]
    [InlineData("part m { ")]              // bare part header
    [InlineData("part m { clef bass ")]    // after a completed property pair
    public void InsideAPartHeader_OffersPartProperties(string text)
    {
        Assert.Equal(LilySharpLanguageServer.CompletionContext.PartBlock, ContextOf(text));
    }

    [Theory]
    [InlineData("part m { removeEmpty ")]
    [InlineData("part m { clef bass removeEmpty a")]
    public void RemoveEmptyInAHeader_IsNotAValueContextAnyMore(string text)
    {
        // The word is a score selector now; in a header it is an unknown property, so the
        // popup must not help finish it (it offers the property list, as after any word).
        Assert.Equal(LilySharpLanguageServer.CompletionContext.PartBlock, ContextOf(text));
    }

    [Theory]
    [InlineData("part m { pitch ")]
    [InlineData("part m { pitch w")]
    [InlineData("part m { instrument alto-sax pitch c")]
    public void AfterPitch_OffersItsModes(string text)
    {
        Assert.Equal(LilySharpLanguageServer.CompletionContext.AfterPitch, ContextOf(text));
    }

    [Fact]
    public void PitchProperty_AutoTriggersTheModeList()
    {
        // Picking `pitch` from the property list inserts the keyword and re-opens the popup
        // so written / concert appear at once, without a second Ctrl+Space — the same motion
        // as `removeEmpty` (reported 2026-09-03: the item inserted the bare word and stopped).
        var pitch = LilySharpLanguageServer.GetPartPropertyCompletions().Items
            .Single(i => i.Label == "pitch");
        Assert.Equal("pitch $0", pitch.InsertText);
        Assert.Equal("editor.action.triggerSuggest", pitch.Command?.CommandIdentifier);
    }

    /// <summary>Picking <c>midiInstrument</c> writes the quotes, parks the caret between them
    /// and re-opens the popup, where the 128 names appear (owner's request 2026-10-11; the
    /// item used to insert the bare word and stop).</summary>
    [Fact]
    public void MidiInstrumentProperty_WritesItsQuotes_AndTriggersTheNames()
    {
        var item = LilySharpLanguageServer.GetPartPropertyCompletions().Items
            .Single(i => i.Label == "midiInstrument");
        Assert.Equal("midiInstrument \"$0\"", item.InsertText);
        Assert.Equal(InsertTextFormat.Snippet, item.InsertTextFormat);
        Assert.Equal("editor.action.triggerSuggest", item.Command?.CommandIdentifier);
    }

    [Theory]
    [InlineData("part m { midiInstrument \"", true)]                 // the snippet's caret
    [InlineData("part m { midiInstrument \"electric gui", true)]     // mid-name, with a space
    [InlineData("part m { midiInstrument ", true)]                   // typed by hand, no quotes yet
    [InlineData("part m { instrument flute midiInstrument \"", true)]
    [InlineData("part m { midiInstrument \"flute\" ", false)]        // the value is written: back to the properties
    [InlineData("lyrics words { midiInstrument \"", false)]                // not a part header
    [InlineData("title \"midiInstrument ", false)]                   // a title holding the word
    [InlineData("section S { m { midiInstrument \"", false)]         // a part REFERENCE body
    public void MidiInstrumentContext_FiresInsideAPartHeader(string text, bool expected)
    {
        Assert.Equal(expected,
            ContextOf(text) == LilySharpLanguageServer.CompletionContext.AfterMidiInstrument);
    }

    /// <summary><c>tuning |</c> in a part header offers the tuning words (owner's request
    /// 2026-10-24: Ctrl+Space right after <c>tuning</c>).</summary>
    [Theory]
    [InlineData("part b { tuning ", true)]
    [InlineData("part b { tuning ba", true)]                    // mid-word
    [InlineData("part b { clef bass tuning ", true)]
    [InlineData("part b { tuning bass ", false)]                 // the value is written
    [InlineData("lyrics words { tuning ", false)]                      // not a part header
    [InlineData("title \"tuning ", false)]                       // a title holding the word
    [InlineData("section S { b { tuning ", false)]               // a part REFERENCE body
    public void TuningContext_FiresInsideAPartHeader(string text, bool expected)
    {
        Assert.Equal(expected,
            ContextOf(text) == LilySharpLanguageServer.CompletionContext.AfterTuning);
    }

    [Fact]
    public void TheTuningWords_AreTheCompilers_FamiliesTogether_WithTheirOpenStrings()
    {
        var all = LilySharpLanguageServer.GetTuningCompletions().Items;
        // The last row writes a tuning out (2026-11-13): the open strings, quoted — not a word.
        var custom = all.OrderBy(i => i.SortText, System.StringComparer.Ordinal).Last();
        Assert.Equal(LilySharpLanguageServer.CustomTuningLabel, custom.Label);
        Assert.Equal("\"${1:e, a, d g b e'}\"", custom.InsertText);
        Assert.True(LilySharp.Core.Tablature.Tunings.IsTuning(custom.Label));
        var items = all.Where(i => i != custom).ToArray();
        var labels = items.OrderBy(i => i.SortText, System.StringComparer.Ordinal).Select(i => i.Label).ToList();
        Assert.Equal(LilySharp.Core.Tablature.Tunings.Names.OrderBy(n => n), labels.OrderBy(n => n));
        Assert.Equal("guitar", labels[0]);
        Assert.True(labels.IndexOf("bass") < labels.IndexOf("bass4"));
        Assert.True(labels.IndexOf("bass6") < labels.IndexOf("violin"));
        Assert.Equal("E1 A1 D2 G2", items.Single(i => i.Label == "bass").Detail);
        Assert.Equal("E1 A1 D2 G2 - the same strings as bass", items.Single(i => i.Label == "doubleBass").Detail);
        // Picking `tuning` from the property list re-opens the popup on them.
        var tuning = LilySharpLanguageServer.GetPartPropertyCompletions().Items.Single(i => i.Label == "tuning");
        Assert.Equal("tuning $0", tuning.InsertText);
        Assert.Equal("editor.action.triggerSuggest", tuning.Command?.CommandIdentifier);
    }

    [Fact]
    public void Sound_WritesItsQuotes_AndReopensThePopup_WhereSuonatoreListsTheSounds()
    {
        // Owner's request 2026-12-01: the sounds at hand as soon as `sound` is chosen, without the CodeLens. The server offers
        // nothing inside the quotes (not the property list): Suonatore's own completion lists the sounds.
        var item = LilySharpLanguageServer.GetPartPropertyCompletions().Items.Single(i => i.Label == "sound");
        Assert.Equal("sound \"$0\"", item.InsertText);
        Assert.Equal("editor.action.triggerSuggest", item.Command?.CommandIdentifier);
        Assert.Equal(LilySharpLanguageServer.CompletionContext.AfterSound, ContextOf("part vn { clef treble  sound \""));
        Assert.Equal(LilySharpLanguageServer.CompletionContext.AfterSound, ContextOf("part vn { sound \"HALion So"));
        Assert.NotEqual(LilySharpLanguageServer.CompletionContext.AfterSound, ContextOf("title \"sound \""));
    }

    [Theory]
    [InlineData("part m { clef ", "AfterClef")]
    [InlineData("part m { instrument ", "AfterInstrument")]
    [InlineData("part m { midiInstrument \"", "AfterMidiInstrument")]
    [InlineData("section S { m { ", "MusicBlock")] // part REFERENCE, not a header
    public void ValueContexts_TakePriorityOverThePropertyList(string text, string expected)
    {
        Assert.Equal(expected, ContextOf(text).ToString());
    }

    [Fact]
    public void PartPropertyCompletions_AreTheProperties_AndNoNotes()
    {
        var labels = LilySharpLanguageServer.GetPartPropertyCompletions().Items
            .Select(i => i.Label).ToArray();

        // `removeEmpty` and `lines` are score selectors, not properties.
        Assert.DoesNotContain("removeEmpty", labels);
        Assert.DoesNotContain("lines", labels);
        Assert.Contains("pedal", labels);
        Assert.Contains("clef", labels);
        Assert.Contains("instrument", labels);
        // `key` is NOT a parseable part property (ParsePartProperty accepts
        // time/tempo plus the identifier pairs) — offering it would insert
        // unparseable text.
        Assert.DoesNotContain("key", labels);
        foreach (var note in new[] { "c", "d", "e", "f", "g", "a", "b" })
            Assert.DoesNotContain(note, labels);
    }

    // RemoveEmptyCompletions_AreExactlyTheAcceptedValues lived here and asserted the literal
    // { "true", "all", "false" } -- a fourth private copy of the very list it was guarding,
    // so it would have stayed green through any drift between the editor and the compiler.
    // It moved to CompletionVocabularyTests on 2026-08-19 and now reads the compiler's list.
}
