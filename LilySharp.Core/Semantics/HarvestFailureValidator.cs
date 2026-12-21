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
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// Says when the collect could not read the score-level structure of the parts its score does
/// not show (<see cref="Svg.Collector.MeasureCollector.HarvestFailure"/>): the score is drawn
/// without their rehearsal marks, tempos, navigation marks, repeats and voltas, and nothing
/// said so (external review 2026-12-21, item 20).
/// </summary>
/// <remarks>
/// The warning stands on the first such part's name, the place the missing marks were written.
/// Like the other collect-backed validators it reads what the shared collect recorded rather
/// than collecting again.
/// </remarks>
internal sealed class HarvestFailureValidator : ISharedCollectValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    public void Validate(SyntaxTree tree) =>
        ValidateWith(tree, new System.Lazy<Svg.Collector.MeasureCollector?>(
            () => SemanticValidation.TryCollect(tree)));

    public void ValidateWith(SyntaxTree tree, System.Lazy<Svg.Collector.MeasureCollector?> sharedCollect)
    {
        if (sharedCollect.Value?.HarvestFailure is not { } failure || failure.Parts.IsDefaultOrEmpty)
            return;
        var part = TopLevelNodes.OfRoot<PartDeclarationSyntax>(tree.GetRoot())
            .FirstOrDefault(p => p.Name.Text == failure.Parts[0]);
        var span = part?.Name.Span ?? new TextSpan(0, 0);
        // ASCII punctuation only: these strings reach legacy-codepage consoles via the CLI.
        _diagnostics.Warning(span, DiagnosticCodes.StructureHarvestFailed,
            $"Lily# could not read the parts this score does not show ({string.Join(", ", failure.Parts)}), "
            + "so the score lacks the rehearsal marks, tempos, repeats and voltas they write - "
            + $"an error in Lily#, not in the file: {failure.Reason}");
    }
}
