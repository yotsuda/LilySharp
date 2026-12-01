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
using LilySharp.Core.LilyPond;
using LilySharp.Core.MusicXml;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The playing-technique words — <c>@pizz … @arco</c>, <c>@conSord</c> — and <c>@tech("…")</c> (owner's decision 2026-12-01,
/// option C; Semantics.PlayingTechniques): a word prints as <c>@text("pizz.").up</c> does, on the page and in the exports;
/// <c>@tech</c> prints nothing. What they play is an expression map's (LinkSongTests).
/// </summary>
[Trait("Category", "Unit")]
public class PlayingTechniqueTests
{
    private const string Book =
        "part vn { instrument violin }\n"
        + "section A { vn { c''4@pizz d e@arco f@tech(\"Leg Agile\") | g1@conSord@!tech | } }\nform { A }\nscore { staff vn }\n";

    [Fact]
    public void TheWords_AreKnown_AndTechTakesAString()
    {
        var tree = SyntaxTree.Parse(Book);
        var diagnostics = tree.Diagnostics.Concat(SemanticValidation.Run(tree)).Where(d => d.Severity != DiagnosticSeverity.Hidden).ToList();
        Assert.True(diagnostics.Count == 0, string.Join("\n", diagnostics));
    }

    [Fact]
    public void AWord_PrintsAboveTheStaff_AndTechPrintsNothing()
    {
        var svg = SvgGenerator.Generate(SyntaxTree.Parse(Book));
        Assert.Contains("pizz.", svg);
        Assert.Contains("arco", svg);
        Assert.Contains("con sord.", svg);
        Assert.DoesNotContain("Leg Agile", svg);
        var ly = new LilyPondExporter().Export(SyntaxTree.Parse(Book));
        Assert.Contains("^\\markup { \\italic \"pizz.\" }", ly);
        Assert.DoesNotContain("Leg Agile", ly);
        var xml = new MusicXmlExporter().Export(SyntaxTree.Parse(Book)).ToXml().ToString();
        Assert.Contains("pizz.", xml);
        Assert.DoesNotContain("Leg Agile", xml);
    }
}
