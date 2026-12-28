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


using System.Text.RegularExpressions;
using LilySharp.Core.LilyPond;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The twin of a part a tab draws that writes a <c>cue { }</c>: its TabStaff reads a copy of the
/// part's music in which each cue is a <c>\new TabVoice</c> at the cue's size. Until session 1447
/// the TabStaff read the part's own music, and LilyPond 2.26.0 drew the <c>\new CueVoice</c> as
/// NOTE HEADS (and the cue clef) on the tab's lines (Lab sessions/p1447/cue/lp qa, qb).
/// </summary>
[Trait("Category", "Unit")]
public sealed class LilyPondTabCueTests
{
    private static string Twin(string music, string score, string layout = "") =>
        new LilyPondExporter().Export(SyntaxTree.Parse($$"""
            octave absolute
            {{layout}}
            part gt { instrument guitar }
            section A { gt { {{music}} } }
            form { A }
            score { {{score}} }
            """));

    /// <summary>The music variable a context reads: <c>\new Staff … { … \gt }</c>.</summary>
    private static string VariableOf(string ly, string context) =>
        Regex.Match(ly, "\\\\new " + context + "\\b[^\\n]*\\\\(\\w+) \\}\\n").Groups[1].Value;

    /// <summary>The text of a music variable, from its name to its closing brace.</summary>
    private static string Body(string ly, string var) =>
        Regex.Match(ly, "(?m)^" + var + " = .*?\\n\\}\\n", RegexOptions.Singleline).Value;

    [Theory]
    [InlineData("staff gt tab gt")]
    [InlineData("tab gt")]
    public void ATabStaff_ReadsTheCueAsATabVoiceAtTheCuesSize(string score)
    {
        string ly = Twin("c'2 cue { grace { d''16 } e''2 } |", score);
        string tabVar = VariableOf(ly, "TabStaff");
        string tab = Body(ly, tabVar);
        Assert.Contains("\\new TabVoice \\with { fontSize = #-4 \\override Stem.length-fraction = #(magstep -4)"
            + " \\override Beam.length-fraction = #(magstep -4)"
            + " \\override Beam.beam-thickness = #0.233333 } { \\grace { d''16 } e''2 }", tab);
        Assert.DoesNotContain("CueVoice", tab);
        if (score.StartsWith("staff"))
        {
            string staffVar = VariableOf(ly, "Staff");
            Assert.NotEqual(staffVar, tabVar);
            Assert.Contains("\\new CueVoice { \\grace { d''16 } e''2 }", Body(ly, staffVar));
        }
    }

    [Fact]
    public void TheTabCopy_WritesNoCueClef_TheStaffKeepsIt()
    {
        string ly = Twin("c'2 cue bass { c4 d4 } |", "staff gt tab gt");
        string staff = Body(ly, VariableOf(ly, "Staff"));
        string tab = Body(ly, VariableOf(ly, "TabStaff"));
        Assert.Contains("\\cueClef \"bass\" \\new CueVoice {", staff);
        Assert.Contains("\\cueClefUnset", staff);
        Assert.DoesNotContain("cueClef", tab);
        Assert.Contains("\\new TabVoice \\with { fontSize = #-4", tab);
    }

    [Fact]
    public void TheCuesSize_IsTheLayouts()
    {
        string ly = Twin("c'2 cue { e''2 } |", "staff gt tab gt", "layout { cueSize -2 }");
        Assert.Contains("\\new TabVoice \\with { fontSize = #-2 \\override Stem.length-fraction = #(magstep -2)",
            Body(ly, VariableOf(ly, "TabStaff")));
    }

    [Theory]
    [InlineData("c'2 e''2 |", "staff gt tab gt")]   // no cue: one variable for both
    [InlineData("c'2 cue { e''2 } |", "staff gt")]  // no tab: no copy
    public void WithoutACueOnATab_ThereIsNoCopy(string music, string score)
    {
        string ly = Twin(music, score);
        Assert.DoesNotContain("TabVoice", ly);
        Assert.DoesNotContain("gtTab", ly);
        if (score.Contains("tab"))
            Assert.Equal(VariableOf(ly, "Staff"), VariableOf(ly, "TabStaff"));
    }
}
