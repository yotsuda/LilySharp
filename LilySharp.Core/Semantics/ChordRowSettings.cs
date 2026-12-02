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
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// A chord row's sound (owner's decision 2026-12-03): written at the head of a <c>chords</c> block as a part header
/// writes it — <c>chords prog { midiInstrument "string ensemble 1"  sound "HALion Sonic/Warm Pad" }</c>, once, a block
/// of them alone at the top level as the row's declaration. <c>midiInstrument</c> is the General MIDI sound its track
/// (<c>prog (chords)</c>) plays in the preview, the .mid and the exports — the default sound, acoustic grand, where none
/// is written; <c>sound</c> the VST3 sound Suonatore plays it with (LinkSong). The track's blocks are read together;
/// two that write different values are said (<see cref="ChordRowSettingsValidator"/>) and the first stands.
/// </summary>
public static class ChordRowSettings
{
    /// <summary>The name of the General MIDI sound property, as a part header spells it.</summary>
    public const string MidiInstrumentProperty = "midiInstrument";

    /// <summary>True when <paramref name="word"/> is one of the row's sound properties.</summary>
    public static bool IsSetting(string word) => word is MidiInstrumentProperty or PartHeaderDefaults.SoundProperty;

    /// <summary>The row's General MIDI name (quotes removed), or null.</summary>
    public static string? MidiInstrumentOf(SyntaxNode root, string row) => ValueOf(root, row, MidiInstrumentProperty);

    /// <summary>The row's General MIDI program (0-based), or null where it writes none (or an unknown name).</summary>
    public static int? MidiProgramOf(SyntaxNode root, string row)
        => MidiInstrumentOf(root, row) is { } name ? Midi.GeneralMidi.ProgramOf(name) : null;

    /// <summary>The row's <c>sound "PLUGIN/SOUND"</c> (quotes removed), or null.</summary>
    public static string? SoundOf(SyntaxNode root, string row) => ValueOf(root, row, PartHeaderDefaults.SoundProperty);

    /// <summary>Each value the track's blocks write for <paramref name="property"/>, in source order, with its property.</summary>
    internal static IEnumerable<(PropertyAssignmentSyntax Property, string Value)> Written(SyntaxNode root, string row, string property)
        => root.DescendantNodes<ChordPartBlockSyntax>()
            .Where(b => b.PartName == row)
            .SelectMany(b => b.Properties)
            .Where(p => p.NameToken.Text == property)
            .Select(p => (p, Value(p)))
            .Where(x => x.Item2 != null)
            .Select(x => (x.p, x.Item2!));

    private static string? ValueOf(SyntaxNode root, string row, string property)
        => Written(root, row, property).Select(x => x.Value).FirstOrDefault();

    private static string? Value(PropertyAssignmentSyntax p)
    {
        var token = p.Values.OfType<SyntaxTokenNode>().FirstOrDefault(v => v.Kind == SyntaxKind.StringLiteral);
        return token != null && StringLiteral.IsClosed(token.Text) ? StringLiteral.Value(token.Text) : null;
    }
}
