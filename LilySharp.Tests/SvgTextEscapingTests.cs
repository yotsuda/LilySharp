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
using System.Xml.Linq;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Renderer;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The preview puts the server's SVG into its page as markup. What a file writes as text —
/// a title, a part's name, words, a text mark, a chord's name — must come out as text, never as
/// an element or an attribute (external review 2026-12-21, item 28: the page's CSP keeps a
/// script from running, and this keeps the markup from being made at all). Every SVG of the book
/// is parsed and searched for what the writing would have made.
/// </summary>
[Trait("Category", "Unit")]
public class SvgTextEscapingTests
{
    private const string Evil = "<script>x()</script>\" onload=\"x()\" & </text><g a='";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the preview's: interactive, with the editor's marks
    public void TextAFileWrites_IsText_InTheSvg(bool preview)
    {
        string quoted = Evil.Replace("\\", "\\\\").Replace("\"", "\\\"");
        string book = $$"""
            octave absolute
            title "{{quoted}}"
            composer "{{quoted}}"
            part m { clef treble instrument "{{quoted}}" }
            section A { m { c'4@text("{{quoted}}") d' e' f' | } }
            lyrics words { "{{quoted}}" la la la }
            form { ~A }
            score { staff m with lyrics words }
            """;
        var tree = SyntaxTree.Parse(book);
        string svg = SvgGenerator.Generate(tree, new SvgRenderOptions { EmbedFont = false, Interactive = preview, EditorMarks = preview });

        var doc = XDocument.Parse(svg);   // well-formed: nothing the text wrote broke it open
        Assert.Empty(doc.Descendants().Where(e => e.Name.LocalName == "script"));
        Assert.Empty(doc.Descendants().SelectMany(e => e.Attributes()).Where(a => a.Name.LocalName.StartsWith("on")));
        // …and the text is there, as text.
        Assert.True(doc.Descendants().Count(e => !e.HasElements && e.Value.Contains("<script>x()</script>")) >= 3,
            "the title, the words and the text mark each draw it");
    }
}
