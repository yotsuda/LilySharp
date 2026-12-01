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

/// <summary>Reports what is wrong inside a file's <c>expression "…" { }</c> blocks (<see cref="ExpressionMaps.Read"/>). Two maps for
/// the same target are not warned about: a book's own stands before a <c>using</c>'s and wins (owner's decision 2026-12-01).</summary>
internal sealed class ExpressionValidator : ISemanticValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    public void Validate(SyntaxTree tree)
    {
        foreach (var decl in tree.GetRoot().ChildNodes().OfType<ExpressionDeclarationSyntax>())
        {
            ExpressionMaps.Read(decl, out var problems);
            foreach (var p in problems)
            {
                if (p.Code == DiagnosticCodes.ExpressionRowTwice)
                    _diagnostics.Warning(p.Span, p.Code, p.Message);
                else
                    _diagnostics.Error(p.Span, p.Code, p.Message);
            }
        }
    }
}
