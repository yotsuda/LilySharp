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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Parser;

/// <summary>
/// Resolves <c>using "file.lys"</c> directives into a single combined source,
/// giving a piece spread over many files (partial-class style: each file
/// contributes parts/sections that merge into one grid).
/// </summary>
/// <remarks>
/// The main text is kept as the PREFIX of the combined source so every position
/// in the file the user is editing is preserved exactly (editor &lt;-&gt; preview
/// sync). Each included file's text is appended once, depth-first, deduplicated by
/// full path; using cycles terminate. A path that cannot be read is skipped (its
/// directive simply stays inert), so a missing using never aborts the render — but
/// it no longer does so in silence: the skip is REPORTED as
/// <see cref="DiagnosticCodes.UsingFileUnreadable"/>, whose remarks carry the
/// measurement that made the case for naming it.
/// </remarks>
public static class UsingExpander
{
    /// <summary>True if the text contains at least one <c>using</c> directive.</summary>
    public static bool HasUsings(string text) => HasUsings(SyntaxTree.Parse(text));

    /// <summary>True if an ALREADY-PARSED tree contains at least one <c>using</c> directive.</summary>
    /// <remarks>
    /// <para>
    /// The overload exists so a caller holding the tree does not pay for a second full
    /// parse. That caller is the LSP, and it is ON THE KEYSTROKE PATH: the preview asks
    /// this on every refresh, and the Problems panel asks too.
    /// </para>
    /// <para>
    /// ⚠️ So it must not walk the tree. A <c>using</c> is reachable only from
    /// <c>Parser.ParseTopLevelItem</c> (<c>Parser.cs</c>'s <c>UsingKeyword =>
    /// ParseUsingDirective()</c> arm), so a directive is always a DIRECT CHILD of the
    /// compilation unit and the root's children are the whole search space — the same
    /// argument <see cref="Semantics.PartTranspose.Read(SyntaxNode, string)"/> makes about
    /// part declarations. <c>DescendantNodes().OfType&lt;T&gt;()</c> would materialize a
    /// red wrapper for EVERY descendant just to type-test it, which the tree's own remark
    /// prices at ~13 ms (plain1k) / ~76 ms (fingbeam1k) per enumeration — per keystroke,
    /// for a question whose answer lives in the first twenty nodes.
    /// </para>
    /// </remarks>
    public static bool HasUsings(SyntaxTree tree)
        => tree.GetRoot().ChildNodes().OfType<UsingDirectiveSyntax>().Any();

    /// <summary>
    /// Expand includes starting from <paramref name="mainText"/> (the in-memory
    /// content of <paramref name="mainPath"/>). <paramref name="readFile"/> returns
    /// the text of an included file, or null if it cannot be read.
    /// </summary>
    public static string Expand(string mainText, string mainPath, Func<string, string?> readFile)
        => Expand(mainText, mainPath, readFile, out _);

    /// <summary>
    /// Expand includes and also report the directives that resolved to nothing.
    /// </summary>
    /// <param name="diagnostics">
    /// One warning per <c>using</c> whose file could not be read (or whose path is empty).
    /// A directive whose file was already included is NOT reported — it resolved, and the
    /// dedupe is the point.
    /// </param>
    /// <remarks>
    /// Spans are in COMBINED-source coordinates, which is what every caller parses and
    /// what its diagnostics are already measured against. For the file the reader is
    /// editing that is the same as its own coordinates (it is the prefix); for a directive
    /// inside an INCLUDED file the span points into the appended region, exactly as a
    /// syntax error in that file already does. Attributing those to their own file is a
    /// property of the whole include design, not of this warning.
    /// </remarks>
    public static string Expand(string mainText, string mainPath, Func<string, string?> readFile,
        out IReadOnlyList<Diagnostic> diagnostics)
        => Expand(mainText, mainPath, readFile, out diagnostics, null);

    /// <summary>
    /// <see cref="Expand(string, string, Func{string, string?}, out IReadOnlyList{Diagnostic})"/>
    /// for a caller that knows the directives of some of the texts already — the tree of the
    /// main text it holds (<see cref="UsingsOf(SyntaxTree)"/>), an included file it read the
    /// same content of before — so that no text is parsed here only to find them.
    /// </summary>
    /// <param name="usingsOf">The <c>using</c> directives of a text the walk meets (the main
    /// text, then each included file's), or null to have it parsed here.</param>
    public static string Expand(string mainText, string mainPath, Func<string, string?> readFile,
        out IReadOnlyList<Diagnostic> diagnostics,
        Func<string, IReadOnlyList<(string Path, TextSpan Span)>?>? usingsOf)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        var bag = new DiagnosticBag();
        Walk(mainPath, mainText, visited, sb, readFile, bag, usingsOf);
        diagnostics = bag.ToList();
        return sb.ToString();
    }

    private static void Walk(string path, string? text, HashSet<string> visited,
        StringBuilder sb, Func<string, string?> readFile, DiagnosticBag bag,
        Func<string, IReadOnlyList<(string Path, TextSpan Span)>?>? usingsOf)
    {
        if (text == null)
            return;

        string full;
        try { full = Path.GetFullPath(path); }
        catch { full = path; }
        if (!visited.Add(full))
            return; // already included (dedupe / cycle break)

        // Where this text lands in the combined source, so a directive's span inside it
        // can be reported against the string the caller will parse.
        int baseOffset = sb.Length;
        sb.Append(text);
        if (text.Length > 0 && text[^1] != '\n')
            sb.Append('\n');

        var dir = Path.GetDirectoryName(full) ?? string.Empty;
        foreach (var (usingPath, span) in usingsOf?.Invoke(text) ?? FindUsings(text))
        {
            var combined = new TextSpan(baseOffset + span.Start, span.Length);

            // An empty path names nothing at all, and no state of the file system can make
            // it right — it is the same silence with a different cause, so it gets the same
            // name rather than a second one.
            if (usingPath.Length == 0)
            {
                bag.Warning(combined, DiagnosticCodes.UsingFileUnreadable,
                    "a `using` with an empty path includes nothing — name the file to include.");
                continue;
            }

            // Read here rather than inside Walk, so "unreadable" and "already included"
            // stay distinguishable: both make Walk return at once, and only the first is
            // a mistake. Beside the file first, then the library's folders (Candidates).
            string? resolved = null, included = null;
            foreach (var candidate in Candidates(usingPath, dir))
            {
                included = readFile(candidate);
                if (included != null) { resolved = candidate; break; }
            }
            if (included == null || resolved == null)
            {
                bag.Warning(combined, DiagnosticCodes.UsingFileUnreadable,
                    $"cannot read \"{usingPath}\" — looked for {string.Join(", ", Candidates(usingPath, dir).Select(c => $"'{c}'"))}. "
                    + "This `using` is ignored, so every part, section and setting it declares is absent.");
                continue;
            }

            Walk(resolved, included, visited, sb, readFile, bag, usingsOf);
        }
    }

    // Direct children only, for the same reason HasUsings gives: the parser can only
    // place a `using` at the top level, so this is the whole search space and the two
    // readers of that fact stay spelt the same way.
    private static IReadOnlyList<(string Path, TextSpan Span)> FindUsings(string text)
        => UsingsOf(SyntaxTree.Parse(text));

    /// <summary>The library: the folders a <c>using</c> is looked for in when its file is not
    /// beside the file that names it (owner's decision 2026-12-01, as C's <c>#include "…"</c> falls
    /// back to the include path): the folders the setting <c>lilysharp.library.folders</c> adds,
    /// then <see cref="DefaultLibrary"/>. A file shared by many books — an expression map for an
    /// instrument, a mix, chord shapes — stands there once.</summary>
    public static IReadOnlyList<string> LibraryFolders { get; set; } = [DefaultLibrary];

    /// <summary>Documents\Lily#\Library (the user's Documents, wherever Windows keeps them).</summary>
    public static string DefaultLibrary =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Lily#", "Library");

    /// <summary>Where a <c>using "…"</c> written in a file of <paramref name="dir"/> is looked for, in
    /// order: beside the file, then in each of the <see cref="LibraryFolders"/> — the path as written,
    /// its extension too (owner's decision 2026-12-01: a file's path is a string, written whole, so
    /// that what it names is plain; the completion lists the files, so it is not typed). A rooted path
    /// is that path alone.</summary>
    public static IEnumerable<string> Candidates(string usingPath, string dir)
    {
        if (Path.IsPathRooted(usingPath))
        {
            yield return usingPath;
            yield break;
        }
        yield return Path.Combine(dir, usingPath);
        foreach (var lib in LibraryFolders)
            yield return Path.Combine(lib, usingPath);
    }

    /// <summary>The <c>.lys</c> files a <c>using</c> written in <paramref name="fromFile"/> can name (the
    /// completion): those beside it and in its subfolders, then the library's, each by the path a
    /// <c>using</c> writes — relative to that folder, with <c>/</c> — the first of a path kept (beside wins,
    /// as <see cref="Candidates"/> reads), the file itself left out. At most <paramref name="most"/>.</summary>
    public static IReadOnlyList<(string Path, string Folder)> Offered(string fromFile, int most = 200)
    {
        var full = Path.GetFullPath(fromFile);
        var dir = Path.GetDirectoryName(full) ?? string.Empty;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<(string, string)>();
        foreach (var folder in new[] { dir }.Concat(LibraryFolders))
        {
            if (!Directory.Exists(folder))
                continue;
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(folder, "*.lys", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true });
            }
            catch (Exception) { continue; }
            foreach (var f in files)
            {
                if (string.Equals(Path.GetFullPath(f), full, StringComparison.OrdinalIgnoreCase))
                    continue;
                var rel = Path.GetRelativePath(folder, f).Replace('\\', '/');
                if (seen.Add(rel))
                    list.Add((rel, folder));
                if (list.Count >= most)
                    return list;
            }
        }
        return list;
    }

    /// <summary>The file a <c>using "…"</c> written in <paramref name="fromFile"/> reads (the first
    /// of <see cref="Candidates"/> there is), or null.</summary>
    public static string? Resolve(string usingPath, string fromFile, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var dir = Path.GetDirectoryName(Path.GetFullPath(fromFile)) ?? string.Empty;
        return usingPath.Length == 0 ? null : Candidates(usingPath, dir).FirstOrDefault(exists);
    }

    /// <summary>The <c>using</c> directives of an ALREADY-PARSED text, in order: each one's
    /// path and where the path is written.</summary>
    public static IReadOnlyList<(string Path, TextSpan Span)> UsingsOf(SyntaxTree tree)
        => tree.GetRoot().ChildNodes()
            .OfType<UsingDirectiveSyntax>()
            .Select(d => (d.Path, d.PathToken.Span))
            .ToList();
}
