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
using LilySharp.Core.Svg.Layout;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A fret number written inside <c>cue { }</c> is a cue's size on the tab, as its head is on the
/// staff: an ordinary number's at <see cref="EngravingDefaults.CueScale"/>, and a grace inside
/// the cue an ordinary grace number's at the same scale. Until session 1447 the tab drew both at
/// their ordinary sizes (Lab sessions/p1447/cue qa–qd).
/// </summary>
/// <remarks>
/// LilyPond 2.26.0 (the cue in a TabVoice of <c>fontSize = #-4</c>, Lab sessions/p1447/cue/lp
/// qa-fixed): the cue's "0" at 1.1000 against the full numbers' 1.7459, its grace "3" at 0.8729
/// against an ordinary grace number's 1.3862 — magstep(−4) both. Lily#'s numbers are larger (an
/// owner decision), so the net reads the RATIO. Measured off the SVG (two decimals).
/// </remarks>
[Trait("Category", "Unit")]
public sealed class TabCueDigitSizeTests
{
    private const double Tolerance = 0.006;   // two decimals in the SVG

    private static string Render(string sectionA, string score) => LiveRender.SvgFromRenderSpec($$"""
        part gtr { tuning guitar }
        section A { gtr { {{sectionA}} } }
        form { A }
        score { {{score}} }
        """);

    /// <summary>The fret numbers' sizes, left to right.</summary>
    private static List<double> DigitSizes(string svg) => Regex.Matches(svg,
            "<text(?: style=\"[^\"]*\")? x=\"([-\\d.]+)\" y=\"([-\\d.]+)\" font-size=\"([\\d.]+)\" text-anchor=\"middle\" data-pos=\"\\d+\">\\d+</text>")
        .Select(m => (X: double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                      Y: double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                      Size: double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)))
        .OrderBy(d => d.X).ThenBy(d => d.Y).Select(d => d.Size).ToList();

    // The kinds, left to right: F = an ordinary number, G = an ordinary grace number,
    // C = a cue's number, CG = a grace number inside a cue.
    [Theory]
    [InlineData("c2 cue { grace { d16 } e2 } |", "staff gtr tab gtr", "F CG C")]
    [InlineData("c2 cue { grace { d16 } e2 } |", "tab gtr", "F CG C")]
    [InlineData("c2 cue { e4 f4 } |", "staff gtr tab gtr", "F C C")]
    [InlineData("c2 cue { <e g>2 } |", "staff gtr tab gtr", "F C C")]
    [InlineData("c2 cue { grace { d16 e16 } f2 } |", "tab gtr", "F CG CG C")]
    [InlineData("c2 grace { d16 } e2 |", "staff gtr tab gtr", "F G F")]
    public void ACuesNumber_IsACuesSize_AndAGraceInsideTheCue_AGracesAtTheCuesScale(
        string music, string score, string kinds)
    {
        var sizes = DigitSizes(Render(music, score));
        var expected = kinds.Split(' ');
        Assert.Equal(expected.Length, sizes.Count);
        double full = sizes[0];
        for (int i = 0; i < sizes.Count; i++)
        {
            double want = full * expected[i] switch
            {
                "F" => 1,
                "G" => TabConstants.GraceFretScale,
                "C" => EngravingDefaults.CueScale,
                "CG" => TabConstants.GraceFretScale * EngravingDefaults.CueScale,
                _ => double.NaN,
            };
            Assert.InRange(sizes[i], want - Tolerance, want + Tolerance);
        }
    }

    /// <summary>The music glyphs drawn for notes (a clef carries no source position), left to
    /// right: their sizes.</summary>
    private static List<double> NoteGlyphSizes(string svg) => Regex.Matches(svg,
            "<text class=\"music\" x=\"([-\\d.]+)\" y=\"[-\\d.]+\" font-size=\"([\\d.]+)\" data-pos=\"\\d+\">")
        .Select(m => (X: double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                      Size: double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))
        .OrderBy(g => g.X).Select(g => g.Size).ToList();

    /// <summary>
    /// A dead note's cross inside <c>cue { }</c> is a cue's size, as its number would be: the
    /// ordinary cross at <see cref="EngravingDefaults.CueScale"/> (session 1447 gave it the scale;
    /// this row is the net it lacked until session 1450). A chord's dead member takes the chord's.
    /// </summary>
    [Theory]
    [InlineData("c2@dead cue { e4@dead f4 } |")]
    [InlineData("c2@dead cue { <e g@dead>2 } |")]
    public void ADeadNotesCrossInsideACue_IsACuesSize(string music)
    {
        // On a tab alone the only note glyphs are the two crosses: the ordinary one, then the cue's.
        var sizes = NoteGlyphSizes(Render(music, "tab gtr"));
        Assert.Equal(2, sizes.Count);
        double want = sizes[0] * EngravingDefaults.CueScale;
        Assert.InRange(sizes[1], want - Tolerance, want + Tolerance);
    }

    /// <summary>The bows round the fret numbers, left to right: each one's height.</summary>
    private static List<double> BowHeights(string svg) => Regex.Matches(svg,
            "<path d=\"M ([-\\d.]+),([-\\d.]+) C [^\"]* ([-\\d.]+),([-\\d.]+) C [^\"]*Z\"[^>]*data-pos=\"\\d+\"/>")
        .Select(m => (X: double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
                      H: System.Math.Abs(double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture)
                                         - double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))))
        .OrderBy(b => b.X).Select(b => b.H).ToList();

    /// <summary>
    /// A harmonic's brackets round a cue's number span the cue's number: their height is the
    /// ordinary brackets' at <see cref="EngravingDefaults.CueScale"/>, as LilyPond's (0.5900 and
    /// 0.3716 half-heights, Lab sessions/p1450/paren). Until session 1450 they kept an ordinary
    /// number's height round the smaller digit.
    /// </summary>
    [Theory]
    [InlineData("e'2@harmonic(12) cue { e2@harmonic(12) } |")]
    [InlineData("<c' f'@harmonic>2 cue { <c f@harmonic>2 } |")]
    public void AHarmonicsBracketsInsideACue_AreACuesHeight(string music)
    {
        var heights = BowHeights(Render(music, "tab gtr"));
        Assert.Equal(4, heights.Count);
        Assert.InRange(heights[1], heights[0] - Tolerance, heights[0] + Tolerance);
        double want = heights[0] * EngravingDefaults.CueScale;
        Assert.InRange(heights[2], want - 2 * Tolerance, want + 2 * Tolerance);
        Assert.InRange(heights[3], want - 2 * Tolerance, want + 2 * Tolerance);
    }
}
