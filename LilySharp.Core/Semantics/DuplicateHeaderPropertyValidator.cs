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
/// Flags a header that sets the same property twice: a part header
/// (<c>part m { clef bass clef treble }</c>), a score header
/// (<c>score s transpose d transpose e { … }</c>), and the file's own <c>transpose</c> and
/// <c>pitch</c> at the top level. Each property holds one value, so one of the two is
/// discarded — and the language did not agree with itself about which.
/// </summary>
/// <remarks>
/// <para>
/// MEASURED, with same-length payloads so source offsets could not move the bytes:
/// <c>clef bass clef treble</c> engraved as TREBLE (the last), while
/// <c>lines 5 lines 3</c> engraved as five lines — byte-identical to <c>lines 5</c>
/// alone, i.e. the FIRST. Two properties, two opposite tie-break rules, and neither
/// said a word.
/// </para>
/// <para>
/// ⚠️ The fix is to refuse the duplicate rather than to pick a winner. Picking one would
/// have made the other property's behaviour change — output moving in a commit that was
/// supposed to be about diagnostics — and would have frozen an accident as a promise.
/// No book on disk writes a duplicate (measured across all 309), so nothing had to
/// choose. A rule can still be declared later: going from "refused" to "last wins" only
/// ever accepts more than before.
/// </para>
/// <para>
/// THE SCORE HEADER AND THE TOP LEVEL had the same silence (external review 2026-12-21,
/// item 16): a score's <c>transpose</c> / <c>pitch</c> and the file's were each read by a
/// first-match scan (<c>RenderDeclarationSyntax.HeaderOption</c>, <see cref="FileTranspose.Site"/>,
/// <see cref="ConcertPitch.FileIsConcert"/>), so the FIRST won — while every other top-level
/// setting lets the LAST win and says so (LYS4005). Same answer as the part header: refused,
/// so no reader's scan order is a promise. Only those two top-level properties are grouped:
/// <c>capo</c> has its own last-wins warning (ChordShapesDirective) and <c>check</c> lines add up.
/// </para>
/// <para>
/// Scope is ONE header. Two parts each setting <c>clef</c> is not a duplicate, and a
/// part-header or score-header property does not group with the top-level directive of the
/// same name (that is <c>DuplicateGlobalSettingValidator</c>, which excludes part headers for
/// the same reason: a per-part default is not a global one).
/// </para>
/// </remarks>
internal sealed class DuplicateHeaderPropertyValidator : ISemanticValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    public void Validate(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        foreach (var part in TopLevelNodes.OfRoot<PartDeclarationSyntax>(root))
            Check(part.ChildNodes().OfType<PropertyAssignmentSyntax>(), "this part header");
        foreach (var score in TopLevelNodes.OfRoot<RenderDeclarationSyntax>(root))
            Check(score.ChildNodes().OfType<PropertyAssignmentSyntax>(), "this score header");
        Check(TopLevelNodes.OfRoot<PropertyAssignmentSyntax>(root).Where(IsFileSetting), "this file");
    }

    /// <summary>The top-level properties that hold one value for the whole file.</summary>
    private static bool IsFileSetting(PropertyAssignmentSyntax prop)
        => TransposeValue.IsTranspose(prop)
           || string.Equals(prop.NameToken.Text, ConcertPitch.Property, System.StringComparison.OrdinalIgnoreCase);

    private void Check(IEnumerable<PropertyAssignmentSyntax> props, string where)
    {
        var seen = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (var prop in props)
        {
            string name = prop.NameToken.Text;
            if (!seen.Add(name))
                _diagnostics.Error(prop.Span, DiagnosticCodes.DuplicateHeaderProperty,
                    $"'{name}' is set twice in {where}, and only one value can "
                    + "take effect. Remove one of them.");
        }
    }
}
