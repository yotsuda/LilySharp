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
using System.IO;
using System.Linq;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using LilySharp.Lsp.Protocol;

namespace LilySharp.Lsp;

public sealed partial class LilySharpLanguageServer
{
    /// <summary>
    /// "Write the map in Lily#" on an <c>expression "…" from "….expressionmap"</c> (owner's decision 2026-12-01: a Cubase map
    /// is brought into the book as rows of Lily#'s own — readable, changeable, the book whole in one file — rather than as its
    /// XML in a fence). The file's sounds and the block's own rows, as they play (<see cref="ExpressionMaps.WithFile"/>), are
    /// written over the whole declaration by <see cref="ExpressionMaps.Write"/>. None when the file is not found or not a map
    /// (its diagnostic says so).
    /// </summary>
    internal static CodeAction? InlineExpressionMapAction(Document doc, Uri uri, int offset)
    {
        var decl = doc.Tree.GetRoot().ChildNodes().OfType<ExpressionDeclarationSyntax>()
            .FirstOrDefault(d => d.Span.Start <= offset && offset <= d.Span.End);
        if (decl?.From is not { } from || ExpressionMaps.Read(decl, out _) is not { } map)
            return null;
        string? book = uri.IsFile ? FilePathOf(uri) : null;
        var whole = ExpressionMaps.WithFile(map, f =>
        {
            var path = book != null ? Core.Parser.UsingExpander.Resolve(f, book) : (Path.IsPathRooted(f) && File.Exists(f) ? f : null);
            try { return path != null ? File.ReadAllText(path) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }, out var problem);
        if (problem != null)
            return null;
        return new CodeAction
        {
            Title = $"Write the map in Lily# (the rows of \"{from}\")",
            Kind = CodeActionKind.RefactorRewrite,
            Edit = WorkspaceEditOf(uri, EditOf(doc.Text, decl.Span.Start, decl.Span.End, ExpressionMaps.Write(whole with { From = null }))),
        };
    }
}
