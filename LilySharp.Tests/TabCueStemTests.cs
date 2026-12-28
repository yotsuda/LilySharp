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
/// An unbeamed stem written inside <c>cue { }</c> is a cue's on the tab, as on the staff: it is
/// bought at the cue's <c>length-fraction</c> (and the middle-line rule then reaches an outer
/// string's cue stem to the middle), it begins nearer the string by the cue's smaller number, and
/// its flag is a cue's size. Until session 1448 the tab drew all three at their ordinary sizes.
/// </summary>
/// <remarks>
/// LilyPond 2.26.0 (the cue in a TabVoice of <c>fontSize = #-4</c> and
/// <c>Stem.length-fraction = #(magstep -4)</c>, Lab sessions/p1448/stem s1): full quarters end
/// 5.25 from their string; cue quarters on the inner strings 3.3075 (7 × magstep(−4) half-spaces
/// of 0.75), on the low E at the middle; the near end 0.851 full, 0.536 cue (× magstep(−4)).
/// Lily#'s numbers are larger (an owner decision), so the near end is read as a RATIO. Measured
/// off the SVG (two decimals).
/// </remarks>
[Trait("Category", "Unit")]
public sealed class TabCueStemTests
{
    private const double Tolerance = 0.011;   // two decimals in the SVG, twice

    private static string Render(string music) => LiveRender.SvgFromRenderSpec($$"""
        octave absolute
        part gtr { instrument guitar }
        section A { gtr { {{music}} } }
        form { A }
        score { tab gtr }
        """);

    private static double D(Group g) => double.Parse(g.Value, CultureInfo.InvariantCulture);

    /// <summary>The stems, left to right: (x, near end, tip).</summary>
    private static List<(double X, double Near, double Tip)> Stems(string svg) => Regex.Matches(svg,
            "<line x1=\"([-\\d.]+)\" y1=\"([-\\d.]+)\" x2=\"\\1\" y2=\"([-\\d.]+)\" stroke=\"#000000\" stroke-width=\"0.130\"/>")
        .Select(m => (D(m.Groups[1]), D(m.Groups[2]), D(m.Groups[3])))
        .OrderBy(s => s.Item1).ToList();

    /// <summary>The string lines' y, top to bottom.</summary>
    private static List<double> Strings(string svg) => Regex.Matches(svg,
            "<line x1=\"[-\\d.]+\" y1=\"([-\\d.]+)\" x2=\"[-\\d.]+\" y2=\"\\1\" stroke=\"#000000\" stroke-width=\"0.100\"/>")
        .Select(m => D(m.Groups[1])).Distinct().OrderBy(y => y).ToList();

    [Fact]
    public void ACuesStem_IsBoughtAtTheCuesFraction_AndBeginsNearerTheString()
    {
        // e, a, d g = strings 6 5 4 3: three up-stems and a down one, full then cue.
        string svg = Render("e,4 a,4 d4 g4 | cue { e,4 a,4 d4 g4 } |");
        var stems = Stems(svg);
        var strings = Strings(svg);
        Assert.Equal(8, stems.Count);
        Assert.Equal(6, strings.Count);
        double space = strings[1] - strings[0];
        double middle = (strings[0] + strings[^1]) / 2;
        int[] stringOf = { 6, 5, 4, 3 };
        for (int i = 0; i < 4; i++)
        {
            double y = strings[stringOf[i] - 1];
            var full = stems[i];
            var cue = stems[i + 4];
            // The near end: a cue's number's far edge.
            Assert.InRange(System.Math.Abs(cue.Near - y),
                System.Math.Abs(full.Near - y) * EngravingDefaults.CueScale - Tolerance,
                System.Math.Abs(full.Near - y) * EngravingDefaults.CueScale + Tolerance);
            // The tip: seven half-spaces, at the cue's fraction for the cue …
            Assert.InRange(System.Math.Abs(full.Tip - y), 3.5 * space - Tolerance, 3.5 * space + Tolerance);
            double want = i == 0
                ? System.Math.Abs(middle - y)                       // … reaching the middle from the low E
                : 3.5 * space * EngravingDefaults.CueScale;
            Assert.InRange(System.Math.Abs(cue.Tip - y), want - Tolerance, want + Tolerance);
        }
    }

    [Fact]
    public void ABeamedCuesStem_AlsoBeginsNearerTheString()
    {
        // a, d = strings 5 4, beamed, full then cue.
        string svg = Render("a,8 d8 cue { a,8 d8 } r2 |");
        var stems = Stems(svg);
        var strings = Strings(svg);
        Assert.Equal(4, stems.Count);
        int[] stringOf = { 5, 4 };
        for (int i = 0; i < 2; i++)
        {
            double y = strings[stringOf[i] - 1];
            double want = System.Math.Abs(stems[i].Near - y) * EngravingDefaults.CueScale;
            Assert.InRange(System.Math.Abs(stems[i + 2].Near - y), want - Tolerance, want + Tolerance);
        }
    }

    [Fact]
    public void ACuesFlag_IsACuesSize()
    {
        string svg = Render("e,8 r8 cue { e,8 r8 } r2 |");
        // A flag is a music glyph with no source position (a rest has one) hung on a stem's
        // right edge (LayoutUtilities.FlagDrawX).
        var stemXs = Stems(svg).Select(s => s.X).ToList();
        var flags = Regex.Matches(svg,
                "<text class=\"music\"(?: style=\"[^\"]*\")? x=\"([-\\d.]+)\" y=\"[-\\d.]+\" font-size=\"([\\d.]+)\">")
            .Select(m => (X: D(m.Groups[1]), Size: D(m.Groups[2])))
            .Where(f => stemXs.Any(x => System.Math.Abs(f.X - x) < 0.15))
            .OrderBy(f => f.X).ToList();
        Assert.Equal(2, flags.Count);
        double want = flags[0].Size * EngravingDefaults.CueScale;
        Assert.InRange(flags[1].Size, want - Tolerance, want + Tolerance);
    }
}
