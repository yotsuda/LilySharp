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
using LilySharp.Core.Editing;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// Reports what is wrong with a file's mixes: inside a block, a word that is no line or
/// setting, a value a setting does not take, a setting written twice (all
/// <see cref="MixPlanReader.Rows"/>'s) and a row whose line the FILE does not have; and in the
/// name layer, mirroring <see cref="LayoutValidator"/>, an unknown reference, a duplicate name,
/// a score naming a mix twice.
/// </summary>
/// <remarks>
/// ⚠️ A ROW NAMING NO LINE OF THE FILE IS AN ERROR; a row naming a part THIS SCORE does not
/// sound is nothing — a mix is shared by the file's scores, and each takes the rows of the
/// lines it has (docs/mix-engine-design.md §4.1). A named mix no score references is not
/// warned about either, unlike a layout: the preview can choose it and <c>lysc --mix</c> name it.
/// </remarks>
internal sealed class MixValidator : ISemanticValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    public void Validate(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        var all = TopLevelNodes.OfRootOrScore<MixDeclarationSyntax>(root).ToList();
        if (all.Count == 0)
            return;

        HashSet<string>? parts = null, chordTracks = null;
        foreach (var mix in all)
        {
            var rows = MixPlanReader.Rows(mix, out var problems);
            foreach (var p in problems)
            {
                if (p.IsError)
                    _diagnostics.Error(p.Span, p.Code, p.Message);
                else
                    _diagnostics.Warning(p.Span, p.Code, p.Message);
            }
            foreach (var row in rows)
            {
                switch (row.Line.Kind)
                {
                    case MixLineKind.Part or MixLineKind.Voice:
                        parts ??= DeclaredParts(root);
                        if (!HasPart(parts, row.Line.Name))
                            _diagnostics.Error(row.Span, DiagnosticCodes.UnknownMixLine, NoSuchPart(row.Line, parts));
                        break;
                    case MixLineKind.Chords:
                        chordTracks ??= DeclaredChordTracks(root);
                        if (!chordTracks.Contains(row.Line.Name))
                            _diagnostics.Error(row.Span, DiagnosticCodes.UnknownMixLine,
                                row.Line.Name == SyntaxFacts.UnnamedChordsName
                                    ? "The file has no unnamed chord track for 'chords' to name."
                                      + Declared(" Its chord tracks: ", chordTracks, "chords ")
                                    : $"No chord track is named '{row.Line.Name}'."
                                      + Declared(" The file's chord tracks: ", chordTracks, "chords "));
                        break;
                }
            }
        }

        // The name layer.
        var declaredNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in MixPlanReader.NamedDeclarations(root))
        {
            string name = d.NameToken!.Text;
            if (!declaredNames.Add(name))
                _diagnostics.Error(d.NameToken.Span, DiagnosticCodes.DuplicateMixName,
                    $"A mix named '{name}' is already declared; a reference binds to the first, "
                    + "so names must be unique.");
        }

        var inScores = all.Where(FontPlanReader.IsInsideRender).ToList();
        foreach (var r in inScores)
            if (r.NameToken != null && !MixPlanReader.TryResolve(root, r, out _, out var problem) && problem is { } p)
                _diagnostics.Error(p.Span, p.Code, p.Message);

        // Two mix items in one score: the LAST wins, like every repeated single-value setting.
        foreach (var group in inScores.GroupBy(m => m.Parent))
        {
            var inOrder = group.OrderBy(r => r.Position).ToList();
            for (int i = 0; i < inOrder.Count - 1; i++)
                _diagnostics.Warning(inOrder[i].KeywordToken.Span, DiagnosticCodes.DuplicateMixReference,
                    "This mix is overwritten by a later one in the same score; only the last one takes effect.");
        }

        // Two unnamed top-level blocks: the LAST is the file's default (MixPlanReader.FileDefault).
        var defaults = TopLevelNodes.OfRoot<MixDeclarationSyntax>(root)
            .Where(m => m.NameToken == null && m.IsBlock).ToList();
        for (int i = 0; i < defaults.Count - 1; i++)
            _diagnostics.Warning(defaults[i].KeywordToken.Span, DiagnosticCodes.DuplicateGlobalSetting,
                "This 'mix' is overwritten by a later unnamed 'mix'; only the last one takes effect. "
                + "Name the others (mix stage { ... }) for a score to reference them.");
    }

    /// <summary>The parts the file declares, by header or by a section's block.</summary>
    private static HashSet<string> DeclaredParts(SyntaxNode root)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in root.DescendantNodesOfKinds(PartReferenceFinder.DeclaringKinds))
            if (PartReferenceFinder.DeclaredName(node) is { Text.Length: > 0 } name)
                names.Add(name.Text);
        return names;
    }

    /// <summary>The unnamed part is the file's one part: there when declared so, and when no
    /// part is declared at all (the sections' own music).</summary>
    private static bool HasPart(HashSet<string> parts, string name) =>
        parts.Contains(name) || (name == SyntaxFacts.UnnamedPartName && parts.Count == 0);

    private static HashSet<string> DeclaredChordTracks(SyntaxNode root)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in root.DescendantNodes<ChordPartBlockSyntax>())
            if (c.Parent is not ChordPartBlockSyntax)
                names.Add(c.NameToken?.Text ?? SyntaxFacts.UnnamedChordsName);
        return names;
    }

    private static string NoSuchPart(MixLine line, HashSet<string> parts)
    {
        string list = Declared(" The file's parts: ", parts, "");
        if (line.Name == SyntaxFacts.UnnamedPartName)
            return (line.Kind == MixLineKind.Voice
                    ? "'voice' alone is the voice of the file's unnamed part, and its parts are named: write voice NAME."
                    : "'part' is the file's unnamed part, and its parts are named: write the part's name.")
                + list;
        return $"No part is named '{line.Name}'" + (line.Kind == MixLineKind.Voice ? " for a voice to sing." : ".")
            + " A row of a mix is a line - a part's name, chords NAME, voice PART, recording, master - and its settings "
            + $"({string.Join(", ", MixPlanReader.Settings)})." + list;
    }

    private static string Declared(string lead, HashSet<string> names, string prefix)
    {
        var shown = names.Where(n => n != SyntaxFacts.UnnamedPartName && n != SyntaxFacts.UnnamedChordsName)
            .OrderBy(n => n, StringComparer.Ordinal).Take(12).ToList();
        return shown.Count == 0 ? "" : lead + string.Join(", ", shown.Select(n => prefix + n)) + ".";
    }
}
