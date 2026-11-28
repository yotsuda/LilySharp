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
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

/// <summary>
/// Writes a line's volume and place into the file's <c>mix</c>, as edits for an editor: the
/// preview's fader and pan are the text's (owner's design 2026-11-28, docs/mix-engine-design.md
/// §4.2 — "the fader rewrites the block of the mix chosen"). The reading is
/// <see cref="MixPlanReader"/>'s; this is the same rows written back.
/// </summary>
/// <remarks>
/// <para>WHICH BLOCK. The mix heard is the one asked for by name (the preview's choice), else the
/// score's own. Of the score's own, a setting the score's item writes ITSELF
/// (<c>score x { mix stage { bass volume +6dB } }</c>) is rewritten there — the value comes from
/// that row; any other goes to the mix the item names, or, with no name, to the file's unnamed
/// mix (to the item's own block when the file has none). A file with no mix at all gets an
/// unnamed <c>mix { }</c>, above its first score.</para>
/// <para>WHERE IN THE BLOCK. The line's row that writes the setting has its value replaced (the
/// LAST such row: the one that takes effect); else the line's last row gets the setting after
/// its last word; else a row is added before the closing brace — on a line of its own in a
/// block that spans lines, at the indentation of the row above.</para>
/// </remarks>
public static class MixEditor
{
    /// <summary>One edit: <paramref name="NewText"/> in place of <c>[Start, End)</c>.</summary>
    public readonly record struct Edit(int Start, int End, string NewText);

    /// <summary>The edits, in source order and apart from one another — or why there are none.</summary>
    public sealed record Result(IReadOnlyList<Edit> Edits, string? Error = null);

    /// <summary>
    /// The edits that make <paramref name="line"/> sound at <paramref name="volumeDb"/> and stand
    /// at <paramref name="pan"/> (each written when not null) in the mix <paramref name="score"/>
    /// is heard with: the named <paramref name="mixName"/> when one is chosen, else its own.
    /// </summary>
    public static Result Set(SyntaxTree tree, RenderSpec? score, string? mixName, MixLine line, double? volumeDb, double? pan)
    {
        var root = tree.GetRoot();
        string text = root.ToFullString();
        var settings = new List<(string Key, string Value)>();
        if (volumeDb is { } db)
            settings.Add((MixPlanReader.VolumeKey, MixPlanReader.SpellVolume(db)));
        if (pan is { } place)
            settings.Add((MixPlanReader.PanKey, MixPlanReader.SpellPan(place)));
        if (settings.Count == 0)
            return new Result([]);

        // Each setting's block (they may differ: the score's item writes one of the two itself).
        var byBlock = new List<(MixDeclarationSyntax? Block, List<(string Key, string Value)> Settings)>();
        foreach (var setting in settings)
        {
            var block = BlockFor(root, score, mixName, line, setting.Key);
            int at = byBlock.FindIndex(b => ReferenceEquals(b.Block, block));
            if (at < 0)
                byBlock.Add((block, [setting]));
            else
                byBlock[at].Settings.Add(setting);
        }

        var edits = new List<Edit>();
        foreach (var (block, wanted) in byBlock)
        {
            if (block == null)
            {
                edits.Add(NewBlock(root, text, Row(line, wanted)));
                continue;
            }
            if (block.CloseBraceToken is not { } close)
                return new Result([], "The mix block is not closed yet: close it with } first.");
            var rows = MixPlanReader.Rows(block, out _).Where(r => r.Line == line).ToList();
            var pending = new List<(string Key, string Value)>();
            foreach (var (key, value) in wanted)
            {
                TextSpan? at = null;
                foreach (var row in rows)
                    if ((key == MixPlanReader.VolumeKey ? row.VolumeValue : row.PanValue) is { } span)
                        at = span;
                if (at is { } found)
                    edits.Add(new Edit(found.Start, found.End, (found.Length == 0 ? " " : "") + value));
                else
                    pending.Add((key, value));
            }
            if (pending.Count == 0)
                continue;
            if (rows.Count > 0)
                edits.Add(new Edit(rows[^1].End, rows[^1].End, " " + Settings(pending)));
            else
                edits.Add(NewRow(text, block, close, Row(line, pending)));
        }
        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        return new Result(edits);
    }

    private static string Settings(IEnumerable<(string Key, string Value)> settings) =>
        string.Join(" ", settings.Select(s => s.Key + " " + s.Value));

    private static string Row(MixLine line, IEnumerable<(string Key, string Value)> settings) =>
        line + " " + Settings(settings);

    /// <summary>The block a setting of <paramref name="line"/> is written in; null when the file
    /// has no mix to write it in (one is made).</summary>
    private static MixDeclarationSyntax? BlockFor(SyntaxNode root, RenderSpec? score, string? mixName, MixLine line, string key)
    {
        if (!string.IsNullOrEmpty(mixName)
            && MixPlanReader.NamedDeclarations(root).FirstOrDefault(d => d.NameToken!.Text == mixName) is { } chosen)
            return chosen;
        if (score?.MixRef is { } reference)
        {
            // What the score's item writes itself is rewritten there.
            if (reference.IsBlock && MixPlanReader.Rows(reference, out _).Any(r => r.Line == line
                    && (key == MixPlanReader.VolumeKey ? r.VolumeValue : r.PanValue) != null))
                return reference;
            if (reference.NameToken != null)
            {
                if (MixPlanReader.TryResolve(root, reference, out var named, out _))
                    return named;
                // (a name no mix has: the item's own block, if it has one, is all there is)
                return reference.IsBlock ? reference : MixPlanReader.FileDefault(root);
            }
            if (reference.IsBlock)
                return MixPlanReader.FileDefault(root) ?? reference;
        }
        return MixPlanReader.FileDefault(root);
    }

    private static string NewLineOf(string text) => text.Contains("\r\n") ? "\r\n" : "\n";

    /// <summary>The start of the line <paramref name="at"/> is on.</summary>
    private static int LineStart(string text, int at)
    {
        int i = at;
        while (i > 0 && text[i - 1] != '\n')
            i--;
        return i;
    }

    /// <summary>The blanks a line begins with.</summary>
    private static string IndentOf(string text, int lineStart)
    {
        int i = lineStart;
        while (i < text.Length && (text[i] == ' ' || text[i] == '\t'))
            i++;
        return text[lineStart..i];
    }

    /// <summary>A row added to a block: before its closing brace.</summary>
    private static Edit NewRow(string text, MixDeclarationSyntax block, SyntaxTokenNode close, string row)
    {
        int open = block.OpenBraceToken!.Span.End, shut = close.Span.Start;
        var words = block.Words;
        int braceLine = LineStart(text, shut);
        bool spansLines = text.AsSpan(open, shut - open).Contains('\n');
        bool braceAlone = string.IsNullOrWhiteSpace(text[braceLine..shut]);
        if (spansLines && braceAlone)
        {
            // A line of its own above the brace's, indented as the row above — or, in an empty
            // block, one step in from the line the block opens on.
            string indent = words.Count > 0
                ? IndentOf(text, LineStart(text, words[^1].Span.Start))
                : IndentOf(text, LineStart(text, block.KeywordToken.Span.Start)) + "  ";
            return new Edit(braceLine, braceLine, indent + row + NewLineOf(text));
        }
        // On the brace's own line: after what is there, two blanks apart from a row before it.
        bool blankBefore = shut > 0 && char.IsWhiteSpace(text[shut - 1]);
        string lead = words.Count > 0 ? (blankBefore ? "  " : "   ") : (blankBefore ? "" : " ");
        return new Edit(shut, shut, lead + row + " ");
    }

    /// <summary>An unnamed <c>mix { }</c> for a file that has none: above its first score, else at its end.</summary>
    private static Edit NewBlock(SyntaxNode root, string text, string row)
    {
        string nl = NewLineOf(text);
        string block = "mix {" + nl + "  " + row + nl + "}" + nl;
        var score = TopLevelNodes.OfRoot<RenderDeclarationSyntax>(root).FirstOrDefault();
        if (score != null)
        {
            int at = LineStart(text, score.Span.Start);
            // (a score that does not open its line — "…}  score { … }" — keeps the line: the block goes before the word)
            if (!string.IsNullOrWhiteSpace(text[at..score.Span.Start]))
                return new Edit(score.Span.Start, score.Span.Start, block);
            return new Edit(at, at, block + nl);
        }
        // (after a blank line, when there is text before it)
        string before = text.Length == 0 ? "" : text.EndsWith('\n') ? nl : nl + nl;
        return new Edit(text.Length, text.Length, before + block);
    }
}
