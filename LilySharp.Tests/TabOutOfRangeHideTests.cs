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
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A note below the tab's lowest string can't be fretted; instead of clamping it
/// to a wrong open string (fret 0), the tab hides it (<see cref="NoteItem.TabOutOfRange"/>).
/// The flag is per tab staff — the companion notation staff shows the true pitch.
/// </summary>
[Trait("Category", "Unit")]
public sealed class TabOutOfRangeHideTests
{
    private static MultiStaffScore Collect(string body)
    {
        var tree = SyntaxTree.Parse(
            "time 4/4\nkey c major\npart m { instrument bass section A { " + body + " } }\n"
            + "form { A }\nscore { staff m  tab m }");
        var spec = RenderSpecParser.FindAll(tree).First(s => s.HasTab);
        return new MeasureCollector().CollectMultiStaff(tree, spec);
    }

    private static NoteItem[] TabNotes(MultiStaffScore score, int measureIndex) =>
        score.EnumerateStaves().First(s => s.Staff.IsTab).Staff
            .PrimaryVoice.Measures[measureIndex].Items.OfType<NoteItem>().ToArray();

    [Fact]
    public void BelowLowestString_FlaggedHiddenOnTab()
    {
        // Measure 2 (c, …) sits an octave below the bass's low E; measure 1 is playable.
        var score = Collect("e,8 f g a e f g a | c,8 d, e, f, c, d, e, f, |");
        Assert.All(TabNotes(score, 1), n => Assert.True(n.TabOutOfRange));
        Assert.All(TabNotes(score, 0), n => Assert.False(n.TabOutOfRange));
    }

    /// <summary>
    /// A slash note on a tab staff has no digit but keeps its stem and beam — it is rhythm,
    /// not a note too low to fret (owner's decision 2026-10-01; the beam used to run over
    /// slashes that drew no stem). A TAB-only staff: four slashes draw four more lines (stems)
    /// than an empty bar, and no digit.
    /// </summary>
    [Fact]
    public void ASlashNote_OnATabStaff_DrawsItsStemButNoDigit()
    {
        static (int Lines, int Texts) Ink(string body)
        {
            var svg = LilySharp.Core.Svg.SvgGenerator.Generate(SyntaxTree.Parse(
                "octave absolute\ntime 4/4\npart gt { clef treble_8  tuning guitar }\n"
                + $"section A {{ gt {{ {body} }} }}\nform {{ A }}\nscore {{ tab gt }}"));
            return (System.Text.RegularExpressions.Regex.Matches(svg, "<line\\b").Count,
                System.Text.RegularExpressions.Regex.Matches(svg, "<text\\b").Count);
        }
        var empty = Ink("s1 |");
        var slashes = Ink("/4 4 4 4 |");
        Assert.Equal(empty.Lines + 4, slashes.Lines);
        Assert.Equal(empty.Texts, slashes.Texts);
    }

    /// <summary>
    /// A slash's stem starts at the tab staff's middle string (TabStaffGeometry.SlashString),
    /// as the slash stands on a notation staff's middle line — its Midi 0 used to clamp to the
    /// lowest string, and the stem ran up the whole staff from there.
    /// </summary>
    [Fact]
    public void ASlashNotesStem_StartsAtTheMiddleString()
    {
        var svg = LilySharp.Core.Svg.SvgGenerator.Generate(SyntaxTree.Parse(
            "octave absolute\ntime 4/4\npart gt { clef treble_8  tuning guitar }\n"
            + "section A { gt { /4 4 4 4 | } }\nform { A }\nscore { tab gt }"));
        static double Attr(System.Text.RegularExpressions.Match m, string name) => double.Parse(
            System.Text.RegularExpressions.Regex.Match(m.Value, name + "=\"([^\"]+)\"").Groups[1].Value,
            System.Globalization.CultureInfo.InvariantCulture);
        var lines = System.Text.RegularExpressions.Regex.Matches(svg, "<line[^>]*>").ToList();
        var staffYs = lines.Where(l => Attr(l, "y1") == Attr(l, "y2")).Select(l => Attr(l, "y1")).Distinct().Order().ToList();
        var stems = lines.Where(l => Attr(l, "x1") == Attr(l, "x2")).ToList();
        Assert.Equal(6, staffYs.Count);
        Assert.Equal(4, stems.Count);
        double middle = (staffYs[0] + staffYs[^1]) / 2, bottom = staffYs[^1];
        foreach (var stem in stems)
        {
            // The renderer draws a tab stem from its head to its tip: y1 is the near end.
            double near = Attr(stem, "y1");
            Assert.True(System.Math.Abs(near - middle) < System.Math.Abs(near - bottom),
                $"stem starts at {near}: middle {middle}, bottom line {bottom}");
        }
    }

    /// <summary>
    /// A grace note below the lowest string is left out of the tab as a main note there is,
    /// and as LYS5002 says of it ("was omitted from the tab"); a grace chord keeps the members
    /// a string gives. Until session 1445 the page drew each such head as fret 0 of the lowest
    /// string (SharedRenderer.TabGraceDigits asked CalculateFret, which clamps): `grace { d,16 }`
    /// printed a 0 on the low E, and `<d, a,>16` a 0 on the A and a 0 on the E.
    /// </summary>
    [Theory]
    [InlineData("grace { d,16 } e,4 r2. |", "0")]
    [InlineData("grace { c,16 d,16 } e,4 r2. |", "0")]
    [InlineData("grace { <d, a,>16 } e,4 r2. |", "0 0")]
    [InlineData("grace { <c, d,>16 } e,4 r2. |", "0")]
    // The control: a grace the low E gives is drawn — the test sees grace digits at all.
    // (The page writes the main notes' digits before the grace runs'.)
    [InlineData("grace { f,16 } e,4 r2. |", "0 1")]
    public void AGraceBelowTheLowestString_DrawsNoDigit(string body, string digits)
    {
        var svg = LilySharp.Core.Svg.SvgGenerator.Generate(SyntaxTree.Parse(
            "octave absolute\ntime 4/4\npart gt { instrument guitar }\n"
            + $"section A {{ gt {{ {body} }} }}\nform {{ A }}\nscore {{ tab gt }}"));
        var drawn = System.Text.RegularExpressions.Regex.Matches(svg, "<text\\b[^>]*>(\\d+)</text>")
            .Select(m => m.Groups[1].Value);
        Assert.Equal(digits, string.Join(" ", drawn));
    }

    /// <summary>
    /// Above the 24th fret of the highest string no string gives the pitch either, and the tab
    /// leaves it out as it does below: a main note, a grace note, a chord's member. Until session
    /// 1446 each was clamped to the lowest string (Tunings.CalculateFret): on a guitar an f'''
    /// printed 49 on the low E and a grace g''' 51, and `<c''' f'''>` printed the f''' at fret
    /// 25 of the first string and dropped the c''' (LYS5006) the string really gives.
    /// </summary>
    [Theory]
    [InlineData("e'''4 f'''4 r2 |", "24")]
    [InlineData("grace { g'''16 } e'''4 r2. |", "24")]
    [InlineData("<c''' f'''>4 r2. |", "20")]
    // The control: a grace the first string gives is drawn (main digits come first).
    [InlineData("grace { d'''16 } e'''4 r2. |", "24 22")]
    public void ANoteAboveTheTopFret_DrawsNoDigit(string body, string digits)
    {
        var svg = LilySharp.Core.Svg.SvgGenerator.Generate(SyntaxTree.Parse(
            "octave absolute\ntime 4/4\npart gt { instrument guitar }\n"
            + $"section A {{ gt {{ {body} }} }}\nform {{ A }}\nscore {{ tab gt }}"));
        var drawn = System.Text.RegularExpressions.Regex.Matches(svg, "<text\\b[^>]*>(\\d+)</text>")
            .Select(m => m.Groups[1].Value);
        Assert.Equal(digits, string.Join(" ", drawn));
    }

    [Fact]
    public void NotationStaff_NeverFlagged()
    {
        // The flag is tab-only, so the notation staff still renders the note.
        var score = Collect("c,8 d, e, f, c, d, e, f, | r1 |");
        var notation = score.EnumerateStaves().First(s => !s.Staff.IsTab).Staff;
        Assert.All(notation.PrimaryVoice.Measures[0].Items.OfType<NoteItem>(),
            n => Assert.False(n.TabOutOfRange));
    }
}
