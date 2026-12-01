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
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>expression "TARGET" { … }</c> — an expression map (owner's decisions 2026-12-01; Suonatore docs/expression-design.md): what a
/// VST3 sound does with the score's marks. Read, checked, and handed to the part whose <c>sound</c> it is for (LinkSongTests).
/// </summary>
[Trait("Category", "Unit")]
public class ExpressionMapTests
{
    private const string Body = "part vn { clef treble }\nsection A { vn { c''1 | } }\nform { A }\nscore { staff vn }\n";

    private static (SyntaxTree Tree, string[] Codes) Check(string maps)
    {
        var tree = SyntaxTree.Parse(maps + Body);
        return (tree, [.. tree.Diagnostics.Concat(SemanticValidation.Run(tree)).Select(d => d.Code)]);
    }

    [Fact]
    public void AMap_IsRead_ItsTargetDynamicsAndKeyswitches()
    {
        var (tree, codes) = Check("expression \"HALion Sonic/Solo Violin\" {\n  dynamics cc 11\n  natural key 24\n  staccato key 26\n  harmonic key 30\n}\n");
        Assert.Empty(codes);
        var map = Assert.Single(ExpressionMaps.Of(tree.GetRoot()));
        Assert.Equal("HALion Sonic/Solo Violin", map.Target);
        Assert.Equal("cc 11", map.Dynamics);
        // '@harmonic' is the flageolet's other name: one technique.
        Assert.Equal([("natural", 24), ("staccato", 26), ("flageolet", 30)], map.Keys.Select(k => (k.Key, k.Value)));
        Assert.Equal("velocity", ExpressionMaps.Of(Check("expression \"X\" { natural key 0 }\n").Tree.GetRoot()).Single().Dynamics);
    }

    [Theory]
    [InlineData("expression { natural key 24 }\n", DiagnosticCodes.ExpressionNeedsATarget)]
    [InlineData("expression \"X\" { wobble key 24 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato key 128 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato 26 }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { dynamics loud }\n", DiagnosticCodes.ExpressionRowBadWord)]
    [InlineData("expression \"X\" { staccato key 26  staccato key 27 }\n", DiagnosticCodes.ExpressionRowTwice)]
    [InlineData("expression \"X\" { staccato key 26 { } }\n", DiagnosticCodes.ExpressionRowBadWord)]
    public void WhatIsWrongInAMap_IsReported(string maps, string code)
    {
        var (_, codes) = Check(maps);
        Assert.Contains(code, codes);
    }

    [Fact]
    public void TheMapForASound_IsTheSoundsOwn_ThenItsInstruments_TheFirstOfTwo()
    {
        var maps = ExpressionMaps.Of(Check(
            "expression \"HALion Sonic\" { natural key 1 }\nexpression \"HALion Sonic/Viola\" { natural key 2 }\nexpression \"HALion Sonic/Viola\" { natural key 3 }\n").Tree.GetRoot());
        Assert.Equal(2, ExpressionMaps.For(maps, "HALion Sonic/Viola")!.Keys.Single().Value);
        Assert.Equal(1, ExpressionMaps.For(maps, "HALion Sonic/Cello")!.Keys.Single().Value);
        Assert.Null(ExpressionMaps.For(maps, "Groove Agent SE/Kit"));
        Assert.Null(ExpressionMaps.For(maps, null));
    }
}
