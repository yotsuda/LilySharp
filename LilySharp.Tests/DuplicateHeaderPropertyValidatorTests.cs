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
/// One part header setting the same property twice. Both values used to be accepted in
/// silence, and the language did not agree with itself about which one survived:
/// MEASURED, <c>clef bass clef treble</c> engraved as treble (the LAST) while
/// <c>lines 5 lines 3</c> engraved as five lines (the FIRST — byte-identical to
/// <c>lines 5</c> alone). LYS7003 refuses the duplicate rather than freezing either
/// accident as the rule — and since the external review of 2026-12-21 (item 16), in a score
/// header and for the file's own <c>transpose</c> / <c>pitch</c> too, where the first had won.
/// </summary>
[Trait("Category", "Unit")]
public class DuplicateHeaderPropertyValidatorTests
{
    private static IReadOnlyList<Diagnostic> Errors(string parts, string top = "", string scoreOpts = "")
    {
        var source = $"octave absolute\n{top}\n{parts}\nsection Main {{ m {{ c4 d4 e4 f4 | }} }}\n"
                     + $"form {{ ~Main }}\nscore{scoreOpts} {{ staff m }}\n";
        var validator = new DuplicateHeaderPropertyValidator();
        validator.Validate(SyntaxTree.Parse(source));
        return validator.Diagnostics
            .Where(d => d.Code == DiagnosticCodes.DuplicateHeaderProperty
                        && d.Severity == DiagnosticSeverity.Error)
            .ToList();
    }

    [Theory]
    [InlineData("transpose d\ntranspose e")]
    [InlineData("transpose +2\ntranspose d")]
    [InlineData("pitch concert\npitch written")]
    [InlineData("pitch concert\npitch concert")]
    public void TheFilesOwnSettingTwiceIsReported(string top)
    {
        var d = Assert.Single(Errors("part m { }", top: top));
        Assert.Contains("this file", d.Message);
        // The SECOND is the one marked, as in a part header.
        Assert.Equal("octave absolute\n".Length + top.IndexOf('\n') + 1, d.Span.Start);
    }

    [Theory]
    [InlineData(" transpose d transpose e")]
    [InlineData(" pitch concert pitch transposed")]
    [InlineData(" transpose d pitch concert transpose e")]
    public void AScoreHeaderSettingTwiceIsReported(string scoreOpts)
        => Assert.Contains("this score header", Assert.Single(Errors("part m { }", scoreOpts: scoreOpts)).Message);

    [Theory]
    // One of each, wherever it stands: the file, a part, a score each hold their own.
    [InlineData("part m { transpose d pitch concert }", "transpose e\npitch concert", " transpose f pitch concert")]
    // `check` lines add up, and `capo` has its own last-wins warning (LYS4005).
    [InlineData("part m { }", "check voiceLeading m\ncheck voiceLeading m", "")]
    [InlineData("part m { }", "capo 2\ncapo 3", "")]
    public void OnePerPlaceIsFine(string parts, string top, string scoreOpts)
        => Assert.Empty(Errors(parts, top, scoreOpts));

    [Theory]
    [InlineData("part m { clef bass clef treble }")]     // measured: last won
    [InlineData("part m { clef bass clef bass }")]       // same value, still two settings
    [InlineData("part m { lines 5 lines 3 }")]           // measured: FIRST won
    [InlineData("part m { instrument \"A\" instrument \"B\" }")]
    [InlineData("part m { transpose 2 transpose 5 }")]
    public void ADuplicateIsReported(string parts) =>
        Assert.Single(Errors(parts));

    [Theory]
    [InlineData("part m { clef bass }")]
    [InlineData("part m { clef bass instrument \"Violin\" }")]
    [InlineData("part m { }")]
    // Two parts each setting clef is not a duplicate — the scope is ONE header.
    [InlineData("part m { clef bass } part n { clef treble }")]
    public void DistinctPropertiesAreFine(string parts) =>
        Assert.Empty(Errors(parts));

    [Fact]
    public void ThreeOfTheSamePropertyReportTwice()
    {
        // Every setting after the first is refused, so the count says how many to remove.
        Assert.Equal(2, Errors("part m { clef bass clef treble clef alto }").Count);
    }

    [Fact]
    public void TheMessageNamesTheProperty()
    {
        var d = Assert.Single(Errors("part m { octave 5 octave 3 }"));
        Assert.Contains("'octave'", d.Message);
        Assert.Contains("twice", d.Message);
    }
}
