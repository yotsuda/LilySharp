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

using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// LYS2025 — a chord row's sound (<see cref="ChordRowSettings"/>) written twice with two values: a row sounds one way;
/// the first stands. The values themselves are checked as a part header's are (<see cref="SymbolCaseValidator"/>).
/// </summary>
internal sealed class ChordRowSettingsValidator : ISemanticValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    public void Validate(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        var rows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in root.DescendantNodes<ChordPartBlockSyntax>())
            if (block.PartName is { } row && block.Properties.Any())
                rows.Add(row);
        foreach (var row in rows)
            foreach (var property in new[] { ChordRowSettings.MidiInstrumentProperty, PartHeaderDefaults.SoundProperty })
            {
                string? first = null;
                foreach (var (prop, value) in ChordRowSettings.Written(root, row, property))
                {
                    if (first == null) { first = value; continue; }
                    if (value != first)
                        _diagnostics.Error(prop.Span, DiagnosticCodes.ChordRowSettingConflict,
                            $"The chord row '{row}' already plays {property} \"{first}\" — a row sounds one way. Write its sound "
                            + $"once, in a block of its own at the top level: 'chords {row} {{ {property} \"…\" }}'.");
                }
            }
    }
}
