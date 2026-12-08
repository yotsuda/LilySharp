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
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

/// <summary>
/// Removes the named mixes no score of the file names (owner's request 2026-11-28: "remove unused
/// mix みたいなメニュー"; docs/mix-engine-design.md §4.13)— the trials the mixer's New… and
/// Duplicate leave behind. The validators never warn about such a mix (the preview can still choose
/// it), so this is a clean-up the writer asks for, not a fix.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>USED is a name any score's mix item writes (<c>mix stage</c>, <c>mix stage { … }</c>),
/// an overwritten item's too: what a writer typed in a score is kept. The FIRST declaration of a
/// used name is the used one (a reference binds to the first, <see cref="MixPlanReader"/>); a later
/// one of the same name (LYS-refused) is removed.</item>
/// <item>The tree is the one the piece is played from — its <c>using</c>s read, the document its
/// prefix (<c>Remove</c>'s <c>documentLength</c>): a score here may name a mix written in a file it reads,
/// which is never removed (nor counted), and a mix here named only by a score here is used.</item>
/// <item>A document with no score of its own is refused: its mixes may be named by files that read
/// it with <c>using</c>, which this one cannot see.</item>
/// <item>A block the writer has not closed is left alone (its end is not known).</item>
/// <item>What goes with a block: <see cref="BlockCutter"/>.</item>
/// </list>
/// </remarks>
public static class UnusedMixRemover
{
    /// <summary>The document's text without its unused mixes and their names, in document order;
    /// or the text unchanged and why (<see cref="Error"/>).</summary>
    public sealed record Result(string NewText, IReadOnlyList<string> Removed, string? Error = null);

    public static Result Remove(string source) => Remove(SyntaxTree.Parse(source), source.Length);

    public static Result Remove(SyntaxTree tree, int documentLength)
    {
        string text = tree.Text;
        string source = text[..System.Math.Min(documentLength, text.Length)];
        var root = tree.GetRoot();
        bool ownScore = root.ChildNodes().OfType<RenderDeclarationSyntax>().Any(r => r.Span.Start < source.Length);
        if (!ownScore)
            return new Result(source, [], "this file has no score, so no mix of it is named here - files that read it with using may name them.");

        var named = new HashSet<string>(
            TopLevelNodes.OfRootOrScore<MixDeclarationSyntax>(root)
                .Where(FontPlanReader.IsInsideRender)
                .Select(m => m.NameToken?.Text)
                .OfType<string>(),
            System.StringComparer.Ordinal);

        var seen = new HashSet<string>(System.StringComparer.Ordinal);
        var unused = new List<MixDeclarationSyntax>();
        foreach (var d in MixPlanReader.NamedDeclarations(root))
        {
            string name = d.NameToken!.Text;
            bool first = seen.Add(name);
            if (first && named.Contains(name))
                continue;
            if (d.Span.End > source.Length || d.CloseBraceToken is null)
                continue;
            unused.Add(d);
        }
        if (unused.Count == 0)
            return new Result(source, []);

        string cut = BlockCutter.Cut(source, unused.Select(d => (d.Span.Start, d.CloseBraceToken!.Span.End)));
        return new Result(cut, unused.Select(d => d.NameToken!.Text).ToList());
    }
}
