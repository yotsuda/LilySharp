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
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A number the readers cannot take is said, not read as its place's default (review
/// 2026-12-21, session 1433). Until then a full-width digit lexed as a number and read as the
/// default (<c>c４</c> a quarter), a number past a 32-bit integer did the same, and a written
/// 0 in a count or a ratio became one bar, two plays, no ratio or a length of zero.
/// </summary>
public class NumberTokenTests
{
    private static Diagnostic[] Diagnose(string music)
        => SyntaxTree.Parse(MusicSource.Wrap(music)).Diagnostics.ToArray();

    [Theory]
    [InlineData("R1*0 |", "R1*4")]
    [InlineData("|: c1 :|*0", ":|*3")]
    [InlineData("tuplet 0/2 { c8 d e } c2. |", "tuplet 3/2")]
    [InlineData("tuplet 3/0 { c8 d e } c2. |", "tuplet 3/2")]
    [InlineData("repeat unfold 0 { c1 | }", "repeat unfold 2")]
    [InlineData("time 4/0 c1 |", "time 3/4")]
    [InlineData("time 0/4 c1 |", "time 3/4")]
    [InlineData("time 3+0/8 c4. c4. c4 |", "time 3/4")]
    public void AWrittenZero_IsRefused(string music, string example)
    {
        var d = Assert.Single(Diagnose(music), d => d.Message.Contains("at least 1"));
        Assert.Equal(DiagnosticCodes.ExpectedToken, d.Code);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Contains(example, d.Message);
    }

    /// <summary>After the error, the rest of the compiler goes on: `time 4/0` threw "Denominator
    /// cannot be zero" out of `lysc check`, the drawing and the MIDI export (review item 24).</summary>
    [Theory]
    [InlineData("time 4/0 c1 |")]
    [InlineData("time 0/4 c1 |")]
    [InlineData("time 3+0/8 c4. c4. c4 |")]
    [InlineData("tuplet 3/0 { c8 d e } c2. |")]
    [InlineData("tuplet 0/2 { c8 d e } c2. |")]
    [InlineData("R1*0 | c1 |")]
    [InlineData("repeat unfold 0 { c1 | }")]
    [InlineData("c0 d e f |")]
    [InlineData("c4 d e f :|*0")]
    public void AfterAWrittenZero_TheRestOfTheCompilerGoesOn(string music)
    {
        var tree = SyntaxTree.Parse(MusicSource.Wrap(music));
        var validation = LilySharp.Core.Semantics.SemanticValidation.Run(tree).ToList();
        // Said: as a parse error, or (a note value of 0) by the validator.
        Assert.True(tree.HasErrors || validation.Any(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains("<svg", LilySharp.Core.Svg.SvgGenerator.Generate(tree));
        _ = new LilySharp.Core.Midi.MidiExporter().Export(tree);
    }

    [Theory]
    [InlineData("R1*2 |")]
    [InlineData("|: c1 :|*3")]
    [InlineData("tuplet 3/2 { c8 d e } c2. |")]
    [InlineData("time 3/4 c2. |")]
    public void TheSameShapesWithACount_SayNothingOfIt(string music)
        => Assert.DoesNotContain(Diagnose(music), d => d.Message.Contains("at least 1"));

    [Theory]
    [InlineData("c99999999999 |")]
    [InlineData("R1*99999999999 |")]
    [InlineData("tuplet 3/99999999999 { c8 d e } c2. |")]
    public void ANumberTooLargeToRead_IsAnError(string music)
    {
        var d = Assert.Single(Diagnose(music), d => d.Code == DiagnosticCodes.NumberTooLarge);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Contains("99999999999", d.Message);
    }

    [Fact]
    public void AFullWidthDigit_IsNotANumber()
    {
        var tree = SyntaxTree.Parse(MusicSource.Wrap("c４ d e f |"));
        Assert.True(tree.HasErrors);
        Assert.False(SyntaxTree.Parse(MusicSource.Wrap("c4 d e f |")).HasErrors);
    }
}
