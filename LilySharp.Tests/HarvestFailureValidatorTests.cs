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

using System.Collections.Immutable;
using System.Linq;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The pass that reads the structure of the parts a score does not show swallowed its failure,
/// so the score lost their marks, repeats and voltas without a word (external review
/// 2026-12-21, item 20). The failure is recorded on the collector and said as LYS4090.
/// </summary>
[Trait("Category", "Unit")]
public class HarvestFailureValidatorTests
{
    // A score that shows m and not n, where n writes the repeat: the harvest has work.
    private const string Book = """
        octave absolute
        part m { clef treble }
        part n { clef bass }
        section A { m { c'1 | } n { |: c1 :| } }
        form { ~A }
        score { staff m }
        """;

    [Fact]
    public void AHarvestThatRuns_RecordsNoFailure_AndSaysNothing()
    {
        var tree = SyntaxTree.Parse(Book);
        var collector = SemanticValidation.TryCollect(tree);
        Assert.NotNull(collector);
        Assert.Null(collector!.HarvestFailure);
        Assert.DoesNotContain(SemanticValidation.Run(tree), d => d.Code == DiagnosticCodes.StructureHarvestFailed);
    }

    [Fact]
    public void AFailedHarvest_IsSaid_OnTheFirstUnshownPart()
    {
        var tree = SyntaxTree.Parse(Book);
        var collector = SemanticValidation.TryCollect(tree)!;
        collector.HarvestFailure = new HarvestFailureWarning(ImmutableArray.Create("n"), "boom");

        var validator = new HarvestFailureValidator();
        validator.ValidateWith(tree, new System.Lazy<MeasureCollector?>(() => collector));

        var d = Assert.Single(validator.Diagnostics);
        Assert.Equal(DiagnosticCodes.StructureHarvestFailed, d.Code);
        Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
        Assert.Equal("n", Book.Substring(d.Span.Start, d.Span.Length));
        Assert.Contains("(n)", d.Message);
        Assert.Contains("boom", d.Message);
    }
}
