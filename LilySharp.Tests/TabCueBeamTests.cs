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
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A beam on the tab where LilyPond draws it: a cue group is quanted with the cue's stem
/// fraction, beam fraction and thin beam; the edge range is LilyPond's, whose head and half
/// space are times the string gap; and the stacked lines stand at the tab's translation.
/// Until session 1449 a cue group was quanted as a full one, the range was read at a unit
/// space, and every tab beam was stacked at the notation staff's 0.81.
/// </summary>
/// <remarks>
/// LilyPond 2.26.0 on the twin of <see cref="Music"/> (Lab sessions/p1449/q s5, strings
/// written so both programs fret alike), beam centre lines below the staff's middle:
/// <code>
///   full  a,16 d g b    5.810 / 3.190, second line 0.721 nearer
///   cue   a,16 d g b    5.875 / 3.125, second line 0.802 nearer
///   full  e16 a d' g'   4.310 / 1.690
///   cue   e16 a d' g'   3.750 / 1.500
/// </code>
/// Read off the SVG (two decimals).
/// </remarks>
[Trait("Category", "Unit")]
public sealed class TabCueBeamTests
{
    private const double Tolerance = 0.011;   // two decimals in the SVG, twice

    private const string Music =
        "a,16\\5 d16\\4 g16\\3 b16\\2 cue { a,16\\5 d16\\4 g16\\3 b16\\2 } "
        + "e16\\4 a16\\3 d'16\\2 g'16\\1 cue { e16\\4 a16\\3 d'16\\2 g'16\\1 } |";

    private static string Render(string music) => LiveRender.SvgFromRenderSpec($$"""
        octave absolute
        part gtr { instrument guitar }
        section A { gtr { {{music}} } }
        form { A }
        score { tab gtr }
        """);

    private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>Each beam's lines, left to right, the outer (primary) first: the centre line's
    /// two ends below the staff's middle.</summary>
    private static List<List<(double Left, double Right)>> Beams(string svg)
    {
        var strings = Regex.Matches(svg,
                "<line x1=\"[-\\d.]+\" y1=\"([-\\d.]+)\" x2=\"[-\\d.]+\" y2=\"\\1\" stroke=\"#000000\" stroke-width=\"0.100\"/>")
            .Select(m => D(m.Groups[1].Value)).Distinct().OrderBy(y => y).ToList();
        double middle = (strings[0] + strings[^1]) / 2;
        return Regex.Matches(svg, "<polygon points=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value.Split(' ', ',').Select(D).ToArray())
            .Select(p => (X: p[0], Left: (p[1] + p[7]) / 2 - middle, Right: (p[3] + p[5]) / 2 - middle))
            .GroupBy(b => b.X)
            .OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(b => b.Left).Select(b => (b.Left, b.Right)).ToList())
            .ToList();
    }

    private static void Near(double want, double actual) =>
        Assert.InRange(actual, want - Tolerance, want + Tolerance);

    [Fact]
    public void ACueBeam_IsQuantedWhereLilyPondPutsIt()
    {
        var beams = Beams(Render(Music));
        Assert.Equal(4, beams.Count);
        Near(5.810, beams[0][0].Left);
        Near(3.190, beams[0][0].Right);
        // The cue from the A string: LilyPond's range keeps its left end at least −3.651
        // tab spaces from the middle, so it lands on −3.917 (× 1.5 = 5.875).
        Near(5.875, beams[1][0].Left);
        Near(3.125, beams[1][0].Right);
        Near(4.310, beams[2][0].Left);
        Near(1.690, beams[2][0].Right);
        Near(3.750, beams[3][0].Left);
        Near(1.500, beams[3][0].Right);
    }

    [Fact]
    public void ATabBeamsLines_StackAtTheTabsTranslation()
    {
        var beams = Beams(Render(Music));
        Assert.All(beams, b => Assert.Equal(2, b.Count));
        // (2·1.5·0.62 + 0.1·0.62 − 0.48)/2 and (2·1.5·0.63 + 0.1·0.63 − 0.35)/2, magstep(−4) = 0.63.
        foreach (int i in new[] { 0, 2 })
            Near(0.721, beams[i][0].Left - beams[i][1].Left);
        foreach (int i in new[] { 1, 3 })
            Near(0.8015, beams[i][0].Left - beams[i][1].Left);
    }
}
