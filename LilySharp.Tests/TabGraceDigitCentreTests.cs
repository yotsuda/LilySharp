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
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using LilySharp.Core.Svg;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A GRACE fret number stands under its grace head's centre
/// (<see cref="EngravingDefaults.TabGraceHeadCenterOffset"/>), as a full number stands under a
/// full head's (<see cref="EngravingDefaults.TabHeadCenterOffset"/>). Until session 1402 the
/// grace number was centred ON its column — 0.46 left of the small head of the staff above
/// (LilyPond 2.26.0: 0.471 right of the column, Lab sessions/p1402/m t2).
/// </summary>
/// <remarks>
/// Measured off the SVG (two decimals), as OwnGestureGeometryTests does: a head and its
/// number carry the same source position on the two staves.
/// </remarks>
[Trait("Category", "Unit")]
public sealed class TabGraceDigitCentreTests
{
    private const double Tolerance = 0.011;   // two decimals in the SVG, on both ends of a difference

    private static string RenderStaffAndTab(string sectionA) => LiveRender.SvgFromRenderSpec($$"""
        part gtr { tuning guitar }
        section A { gtr { {{sectionA}} } }
        form { A }
        score { staff gtr tab gtr }
        """);

    private static double D(Group g) => double.Parse(g.Value, CultureInfo.InvariantCulture);

    /// <summary>The heads' left edges, left to right.</summary>
    private static List<double> HeadLefts(string svg) => Regex.Matches(svg,
            "<text class=\"music\"(?: style=\"[^\"]*\")? x=\"([-\\d.]+)\" y=\"[-\\d.]+\" font-size=\"[\\d.]+\" data-pos=\"\\d+\">(.)</text>")
        .Where(m => m.Groups[2].Value[0] is EmmentalerGlyphs.NoteheadBlack)
        .Select(m => D(m.Groups[1])).OrderBy(x => x).ToList();

    /// <summary>The fret numbers' centres, left to right (a grace number carries its run's
    /// source position, not its note's, so the two staves are paired by order).</summary>
    private static List<double> DigitCentres(string svg) => Regex.Matches(svg,
            "<text(?: style=\"[^\"]*\")? x=\"([-\\d.]+)\" y=\"[-\\d.]+\" font-size=\"[\\d.]+\" text-anchor=\"middle\" data-pos=\"\\d+\">\\d+</text>")
        .Select(m => D(m.Groups[1])).OrderBy(x => x).ToList();

    [Theory]
    [InlineData("grace { c16 } d4 e f g |")]
    [InlineData("r4 grace { c16 d16 } e4 f g |")]
    [InlineData("c4 grace { d8 } e4 f g |")]
    public void AGraceNumber_StandsUnderItsGraceHeadsCentre_AsAFullNumberUnderAFullHeads(string music)
    {
        var svg = RenderStaffAndTab(music);
        var heads = HeadLefts(svg);
        var digits = DigitCentres(svg);
        Assert.NotEmpty(heads);
        Assert.Equal(heads.Count, digits.Count);

        // The grace heads are the ones written inside grace { }: the positions before the '}'.
        int graceCount = Regex.Match(music, @"grace \{([^}]*)\}").Groups[1].Value
            .Split(' ', System.StringSplitOptions.RemoveEmptyEntries).Length;
        int firstGrace = music.StartsWith("grace") ? 0 : 1;
        if (music.StartsWith("r4"))
            firstGrace = 0;   // the rest draws no head
        for (int i = 0; i < heads.Count; i++)
        {
            bool grace = i >= firstGrace && i < firstGrace + graceCount;
            double expected = grace
                ? EngravingDefaults.TabGraceHeadCenterOffset
                : EngravingDefaults.TabHeadCenterOffset;
            Assert.InRange(digits[i] - heads[i], expected - Tolerance, expected + Tolerance);
        }
    }

    [Fact]
    public void TheGraceOffset_IsTheGraceHeadsHalfWidth_NotTheFullHeads()
    {
        Assert.InRange(EngravingDefaults.TabGraceHeadCenterOffset, 0.40, 0.50);
        Assert.True(EngravingDefaults.TabGraceHeadCenterOffset < EngravingDefaults.TabHeadCenterOffset);
    }
}
