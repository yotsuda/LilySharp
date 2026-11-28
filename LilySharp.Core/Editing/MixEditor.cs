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
/// that row; any other goes to the mix the item names. With NO mix heard — the preview's
/// <c>(Default)</c>, a score that names none — nothing is written: the faders are the
/// listener's then, until <see cref="Save"/> writes them as a mix of a name of its own (owner's
/// decision 2026-11-28: every mix has a name, and the default is not kept in the file).</para>
/// <para>WHERE IN THE BLOCK. The line's row that writes the setting has its value replaced (the
/// LAST such row: the one that takes effect); else the line's last row gets the setting after
/// its last word; else a row is added before the closing brace — on a line of its own in a
/// block that spans lines, at the indentation of the row above.</para>
/// </remarks>
public static class MixEditor
{
    /// <summary>One edit: <paramref name="NewText"/> in place of <c>[Start, End)</c>.</summary>
    public readonly record struct Edit(int Start, int End, string NewText);

    /// <summary>The edits, in source order and apart from one another — or why there are none.
    /// <paramref name="Name"/> is the mix <see cref="Save"/> wrote, <paramref name="Used"/> whether
    /// the score was made to name it.</summary>
    public sealed record Result(IReadOnlyList<Edit> Edits, string? Error = null, string? Name = null, bool Used = false);

    /// <summary>What is said when a fader is to be written with no mix heard.</summary>
    public const string NothingToWriteIn = "No mix is chosen: the faders are not kept until Save writes them as a mix.";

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
                return new Result([], NothingToWriteIn);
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

    /// <summary>
    /// The edits that make a score sound with the mix <paramref name="name"/> — the preview's
    /// "Use in This Score": its <c>mix</c> item names that mix (<c>mix stage</c>), written first
    /// in the score when it has none. <see cref="MixPlanReader.DefaultChoice"/> (or no name)
    /// takes the item away, the rows it writes with it (they were laid over the mix it named):
    /// the score sounds as written again. A file with no <c>score</c> block has nowhere to write it.
    /// </summary>
    public static Result Use(SyntaxTree tree, RenderDeclarationSyntax? score, RenderSpec? spec, string? name)
    {
        var root = tree.GetRoot();
        string text = root.ToFullString();
        bool toDefault = string.IsNullOrEmpty(name) || name == MixPlanReader.DefaultChoice;
        if (!toDefault && MixPlanReader.Named(root, name!) == null)
            return new Result([], $"No mix is named '{name}'.");
        return UseEdit(text, score, spec, toDefault ? null : name);
    }

    /// <summary><see cref="Use"/>'s edit, for a name not looked up (<see cref="Save"/> names a
    /// mix it is writing); null takes the item away.</summary>
    private static Result UseEdit(string text, RenderDeclarationSyntax? score, RenderSpec? spec, string? name)
    {
        bool toDefault = name == null;
        if (score == null)
            return new Result([], "This file has no score block to write the mix in: add one (score { … }) first.");
        if (spec?.MixRef is { } item)
        {
            if (!toDefault)
                return item.NameToken is { } named
                    ? new Result(named.Text == name ? [] : [new Edit(named.Span.Start, named.Span.End, name!)])
                    : new Result([new Edit(item.KeywordToken.Span.End, item.KeywordToken.Span.End, " " + name)]);
            // The item goes whole — its block too — with the blanks after it.
            int end = item.Span.End;
            while (end < text.Length && (text[end] == ' ' || text[end] == '\t'))
                end++;
            return new Result([new Edit(item.KeywordToken.Span.Start, end, "")]);
        }
        if (toDefault)
            return new Result([]);
        int open = text.IndexOf('{', score.RenderKeyword.Span.End);
        if (open < 0 || open >= score.Span.End)
            return new Result([], "The score has no block to write the mix in.");
        // First in the block: on the line the block opens on when its first item is there too,
        // else on a line of its own above the first item's, indented as it is.
        int first = open + 1;
        while (first < text.Length && (text[first] == ' ' || text[first] == '\t'))
            first++;
        bool breaks = first < text.Length && (text[first] == '\n' || text[first] == '\r');
        if (!breaks)
            return new Result([new Edit(open + 1, first, " mix " + name + "  ")]);
        int line = text.IndexOf('\n', first) + 1;
        string indent = IndentOf(text, line);
        if (line < text.Length && text[line + indent.Length] == '}')
            indent += "  ";     // (an empty block: one step in from its brace)
        return new Result([new Edit(line, line, indent + "mix " + name + NewLineOf(text))]);
    }

    /// <summary>
    /// The edits of the mixer's one button that writes a mix (owner's design 2026-11-28), under a
    /// name of its own no mix of the file has (<see cref="MixPlanReader.FreeName"/>;
    /// <see cref="Result.Name"/> says which):
    /// <list type="bullet">
    /// <item><b>Save</b> — no mix is heard (the preview's <c>(Default)</c>, or a score that names
    /// none): <paramref name="strips"/>, the faders as the listener left them, are written as
    /// <c>mix mix1 { … }</c>, and the score is made to name it (<see cref="Use"/>;
    /// <see cref="Result.Used"/>) — where the file has a <c>score</c> block to write that in.</item>
    /// <item><b>Duplicate</b> — a named mix is heard: its rows are written again as
    /// <c>mix stage2 { … }</c>, a mix to change without touching the one it was made from (which
    /// other scores may name). The score's text is not changed.</item>
    /// </list>
    /// The block goes after the file's last top-level mix, else above its first score.
    /// </summary>
    public static Result Save(SyntaxTree tree, RenderDeclarationSyntax? score, RenderSpec? spec, string? heard,
        IReadOnlyList<KeyValuePair<MixLine, MixStrip>>? strips = null)
    {
        var root = tree.GetRoot();
        string text = root.ToFullString();
        string nl = NewLineOf(text);
        var from = MixPlanReader.Heard(root, spec, heard);
        bool copy = from.Name != null;
        string name = MixPlanReader.FreeName(root, from.Name ?? MixPlanReader.Keyword);
        var rows = (copy ? from.Rows : strips ?? [])
            .Where(r => !r.Value.IsEmpty)
            .Select(r => "  " + Row(r.Key, SettingsOf(r.Value)) + nl);
        string block = "mix " + name + " {" + nl + string.Concat(rows) + "}" + nl;
        Edit written;
        var last = TopLevelNodes.OfRoot<MixDeclarationSyntax>(root).LastOrDefault(m => m.IsBlock);
        if (last?.CloseBraceToken is { } close)
        {
            int eol = text.IndexOf('\n', close.Span.End);
            written = eol < 0 ? new Edit(text.Length, text.Length, nl + block) : new Edit(eol + 1, eol + 1, block);
        }
        else
            written = Above(root, text, block);
        if (copy || score == null)
            return new Result([written], Name: name);
        // The score names it: Use's edit for a mix the tree does not hold yet. An item that lays
        // rows of its own over the mix it named is replaced whole: what was heard is the faders
        // alone, and they are all in the new mix.
        var use = spec?.MixRef is { IsBlock: true } item
            ? new Result([new Edit(item.KeywordToken.Span.Start, item.Span.End, MixPlanReader.Keyword + " " + name)])
            : UseEdit(text, score, spec, name);
        if (use.Error != null)
            return new Result([written], Name: name);
        var edits = new List<Edit>(use.Edits) { written };
        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        return new Result(edits, Name: name, Used: true);
    }

    private static IEnumerable<(string Key, string Value)> SettingsOf(MixStrip strip)
    {
        if (strip.VolumeDb is { } db)
            yield return (MixPlanReader.VolumeKey, MixPlanReader.SpellVolume(db));
        if (strip.Pan is { } pan)
            yield return (MixPlanReader.PanKey, MixPlanReader.SpellPan(pan));
    }

    private static string Settings(IEnumerable<(string Key, string Value)> settings) =>
        string.Join(" ", settings.Select(s => s.Key + " " + s.Value));

    private static string Row(MixLine line, IEnumerable<(string Key, string Value)> settings) =>
        line + " " + Settings(settings);

    /// <summary>The block a setting of <paramref name="line"/> is written in; null when the file
    /// has no mix to write it in (one is made).</summary>
    private static MixDeclarationSyntax? BlockFor(SyntaxNode root, RenderSpec? score, string? mixName, MixLine line, string key)
    {
        // (no mix chosen over the score's own: nothing to write in)
        if (mixName == MixPlanReader.DefaultChoice)
            return null;
        if (!string.IsNullOrEmpty(mixName)
            && MixPlanReader.NamedDeclarations(root).FirstOrDefault(d => d.NameToken!.Text == mixName) is { } chosen)
            return chosen;
        if (score?.MixRef is { } reference)
        {
            // (a name no mix has, and an item with no name: no mix is heard — rows the item
            // writes itself are laid over nothing, and are not a place to write in)
            if (reference.NameToken == null || !MixPlanReader.TryResolve(root, reference, out var named, out _))
                return null;
            // What the score's item writes itself is rewritten there.
            if (reference.IsBlock && MixPlanReader.Rows(reference, out _).Any(r => r.Line == line
                    && (key == MixPlanReader.VolumeKey ? r.VolumeValue : r.PanValue) != null))
                return reference;
            return named;
        }
        return null;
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

    /// <summary>A block written above the file's first score — or, with none, at its end.</summary>
    private static Edit Above(SyntaxNode root, string text, string block)
    {
        string nl = NewLineOf(text);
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
