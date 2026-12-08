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
/// Removes the parts no score shows, with their music (owner's report and decision 2026-12-06:
/// "part hoge はどの score でも使っていないのに、hoge を削除するメニューが右クリックで出ない" —
/// "音符があるパートでも、score から参照していなければ削除して良い … Audio から Orecchiante で
/// 作成した楽譜であれば不要なパートを削除したいこともある").
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>What goes with a part: its <c>part NAME { … }</c> header, its music in every section
/// (<c>NAME { … }</c>), the <c>singer … on NAME</c> lines and its rows in every mix. A part with
/// no header (its music alone declares it) goes the same way.</item>
/// <item>A part stays when any other token of the piece spells its name (Claude's choice): a
/// score's row first of all, but also a <c>check voiceLeading</c>, a chord track's <c>for</c>, a
/// row's <c>plays</c> — what this does not know how to take away along with the part is never
/// left pointing at nothing. A part also stays when a score row or a singer line that is not
/// taken with it names a lyrics track the part lists (<c>lyrics words</c>): the track is shown
/// on the part.</item>
/// <item>The unnamed <c>part { … }</c> is never removed.</item>
/// <item>The tree is the one the piece is played from — its <c>using</c>s read, the document its
/// prefix (<c>documentLength</c>): a part written in a file this one reads is never removed, and a
/// part here named there stays.</item>
/// <item>A document with no score of its own is refused: its parts may be shown by files that read
/// it with <c>using</c>, which this one cannot see.</item>
/// <item>A part with a block the writer has not closed is left alone (its end is not known).</item>
/// <item>What goes with each block or line: <see cref="BlockCutter"/>. Undo puts it all back.</item>
/// </list>
/// </remarks>
public static class UnusedPartRemover
{
    /// <summary>The document's text without its unused parts and their names, in document order;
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
            return new Result(source, [], "this file has no score, so no part of it is shown here - files that read it with using may show them.");

        // The parts the document declares, by a header or by music, in document order.
        var names = new List<string>();
        foreach (var node in root.DescendantNodes())
            if (PartReferenceFinder.DeclaredName(node) is { } name && node.Span.Start < source.Length
                && !(node is PartDeclarationSyntax { IsUnnamed: true }) && name.Text.Length > 0
                && !names.Contains(name.Text))
                names.Add(name.Text);

        var tokens = root.DescendantNodes().OfType<SyntaxTokenNode>().ToList();
        var mixes = root.DescendantNodes().OfType<MixDeclarationSyntax>().ToList();
        var removed = new List<string>();
        var cuts = new List<(int Start, int End)>();
        foreach (string name in names)
        {
            if (PartCuts(root, mixes, name) is not { } spans || spans.Any(s => s.End > source.Length))
                continue;
            // Any other token of that spelling is something this cannot take with the part.
            if (tokens.Any(t => t.Text == name && !spans.Any(s => s.Start <= t.Span.Start && t.Span.End <= s.End)))
                continue;
            if (ShowsItsLyrics(root, name, spans))
                continue;
            removed.Add(name);
            cuts.AddRange(spans);
        }
        if (removed.Count == 0)
            return new Result(source, []);
        return new Result(BlockCutter.Cut(source, cuts), removed);
    }

    /// <summary>The spans that go with the part <paramref name="name"/>; null when one of its
    /// blocks is not closed.</summary>
    private static List<(int Start, int End)>? PartCuts(SyntaxNode root, List<MixDeclarationSyntax> mixes, string name)
    {
        var spans = new List<(int Start, int End)>();
        foreach (var node in root.DescendantNodes())
        {
            switch (node)
            {
                case PartDeclarationSyntax { IsUnnamed: false } p when p.Name.Text == name:
                case PartBlockSyntax b when b.Name == name:
                    if (Closed(node) is not { } end)
                        return null;
                    spans.Add((node.Span.Start, end));
                    break;
                case SingerDeclarationSyntax s when s.OnToken?.Text == name:
                    spans.Add((s.Span.Start, LastToken(s).Span.End));
                    break;
            }
        }
        foreach (var mix in mixes)
            foreach (var row in MixPlanReader.Rows(mix, out _))
                if (row.Line.Kind == MixLineKind.Part && row.Line.Name == name)
                    spans.Add((row.Start, row.End));
        // A row inside a block that goes anyway is not cut twice.
        return spans.Where(s => !spans.Any(o => o != s && o.Start <= s.Start && s.End <= o.End)).ToList();
    }

    /// <summary>Where a declaration ends, or null when it opened a body it has not closed.</summary>
    private static int? Closed(SyntaxNode node)
    {
        var last = LastToken(node);
        bool opened = node.ChildNodes().OfType<SyntaxTokenNode>().Any(t => t.Kind == SyntaxKind.OpenBrace);
        if (opened && (last.Kind != SyntaxKind.CloseBrace || last.Span.Length == 0))
            return null;
        return last.Span.End;
    }

    private static SyntaxTokenNode LastToken(SyntaxNode node)
        => node.DescendantNodes().OfType<SyntaxTokenNode>().Last(t => t.Span.Length > 0);

    /// <summary>A score row or a singer line not taken with the part names a lyrics track the
    /// part's header lists.</summary>
    private static bool ShowsItsLyrics(SyntaxNode root, string name, List<(int Start, int End)> spans)
    {
        var listed = root.ChildNodes().OfType<PartDeclarationSyntax>()
            .Where(p => !p.IsUnnamed && p.Name.Text == name)
            .SelectMany(p => p.DescendantNodes().OfType<PartLyricsDeclarationSyntax>())
            .Select(l => l.NameToken.Text)
            .Where(n => n.Length > 0)
            .ToHashSet(System.StringComparer.Ordinal);
        if (listed.Count == 0)
            return false;
        foreach (var node in root.DescendantNodes())
            if (node is LyricsRowRenderSyntax or SingerDeclarationSyntax
                && !spans.Any(s => s.Start <= node.Span.Start && node.Span.End <= s.End)
                && PartReferenceFinder.ReferencedTrackName(node) is { IsChord: false } track
                && listed.Contains(track.Token.Text))
                return true;
        return false;
    }
}
