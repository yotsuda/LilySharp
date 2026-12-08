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

namespace LilySharp.Core.Editing;

/// <summary>
/// Cuts whole declarations out of a document's text, for the Clean Up removers
/// (<see cref="UnusedMixRemover"/>, <see cref="UnusedPartRemover"/>). What goes with each
/// declaration (Claude's choice): its whole lines when it stands alone on them, a comment on its
/// last line, the <c>//</c> comment lines right above it (they speak of it), and one blank line
/// when it stood between two — so no gap is left doubled.
/// </summary>
internal static class BlockCutter
{
    /// <summary><paramref name="source"/> without the declarations [Start, End).</summary>
    public static string Cut(string source, IEnumerable<(int Start, int End)> blocks)
    {
        // Each block's reach on the document's text, then merged where two touch.
        var cuts = blocks.Select(b => Reach(source, b.Start, b.End)).OrderBy(c => c.Start).ToList();
        var merged = new List<(int Start, int End)>();
        foreach (var c in cuts)
        {
            if (merged.Count > 0 && c.Start <= merged[^1].End)
                merged[^1] = (merged[^1].Start, System.Math.Max(merged[^1].End, c.End));
            else
                merged.Add(c);
        }
        var sb = new System.Text.StringBuilder(source);
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            var (start, end) = merged[i];
            // A gap left doubled: a blank line (or the file's start) above and below the cut.
            if (IsLineStart(source, start) && IsLineStart(source, end) && (start == 0 || IsBlankLineAbove(source, start)))
            {
                if (BlankLineAt(source, end) is int after)
                    end = after;
                else if (end == source.Length && start > 0)
                    start = PreviousLineStart(source, start);     // (the file's end: the blank line above goes)
            }
            sb.Remove(start, end - start);
        }
        return sb.ToString();
    }

    /// <summary>What goes with the block [<paramref name="start"/>, <paramref name="end"/>).</summary>
    private static (int Start, int End) Reach(string s, int start, int end)
    {
        int lineStart = s.LastIndexOf('\n', System.Math.Max(0, start - 1)) + 1;
        if (start == 0)
            lineStart = 0;
        bool aloneBefore = s.AsSpan(lineStart, start - lineStart).IsWhiteSpace();
        int e = end;
        while (e < s.Length && s[e] is ' ' or '\t')
            e++;
        if (e + 1 < s.Length && s[e] == '/' && s[e + 1] == '/')
            while (e < s.Length && s[e] is not ('\r' or '\n'))
                e++;
        bool aloneAfter = e >= s.Length || s[e] is '\r' or '\n';
        if (!(aloneBefore && aloneAfter))
        {
            // Within a line: the block and the spaces after it (or before it, at the line's end).
            int a = start, b = end;
            while (b < s.Length && s[b] is ' ' or '\t')
                b++;
            if (b >= s.Length || s[b] is '\r' or '\n')
                while (a > lineStart && s[a - 1] is ' ' or '\t')
                    a--;
            return (a, b);
        }
        if (e < s.Length && s[e] == '\r')
            e++;
        if (e < s.Length && s[e] == '\n')
            e++;
        // The comment lines right above.
        int top = lineStart;
        while (top > 0)
        {
            int prevStart = PreviousLineStart(s, top);
            if (!s[prevStart..(top - 1)].Trim().StartsWith("//", System.StringComparison.Ordinal))
                break;
            top = prevStart;
        }
        return (top, e);
    }

    private static bool IsLineStart(string s, int at) => at == 0 || (at <= s.Length && s[at - 1] == '\n');

    /// <summary>Where the line before the one starting at <paramref name="lineStart"/> (&gt; 0) starts.</summary>
    private static int PreviousLineStart(string s, int lineStart)
        => lineStart < 2 ? 0 : s.LastIndexOf('\n', lineStart - 2) + 1;

    /// <summary>The line before the one starting at <paramref name="lineStart"/> (&gt; 0) is blank.</summary>
    private static bool IsBlankLineAbove(string s, int lineStart)
    {
        int prevStart = PreviousLineStart(s, lineStart);
        return s.AsSpan(prevStart, lineStart - 1 - prevStart).IsWhiteSpace();
    }

    /// <summary>The end (past its newline) of the blank line starting at <paramref name="at"/>, or null.</summary>
    private static int? BlankLineAt(string s, int at)
    {
        int e = at;
        while (e < s.Length && s[e] is ' ' or '\t' or '\r')
            e++;
        if (e < s.Length && s[e] == '\n')
            return e + 1;
        return null;
    }
}
