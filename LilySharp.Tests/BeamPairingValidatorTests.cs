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
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A manual beam bracket that pairs with nothing builds no group: <c>BeamDetector</c>
/// discards it and the notes fall back to AUTOMATIC beaming, so the engraved grouping is
/// not the written one. LYS4016 says so — the same shape as the slur's LYS4010, and for
/// the same reason (the score silently stops saying what the file said).
/// </summary>
[Trait("Category", "Unit")]
public class BeamPairingValidatorTests
{
    private static IReadOnlyList<Diagnostic> Warnings(string music)
    {
        var source = $"octave absolute\ntime 4/4\npart m {{ clef treble }}\n"
                     + $"section A {{ m {{ {music} }} }}\nform {{ ~A }}\nscore {{ staff m }}\n";
        var validator = new BeamPairingValidator();
        validator.Validate(SyntaxTree.Parse(source));
        return validator.Diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnpairedBeam
                        && d.Severity == DiagnosticSeverity.Warning)
            .ToList();
    }

    [Theory]
    [InlineData("c8[ d8 e8 f8 g8] a8 b8 c8 |")]                    // a five-note manual group
    [InlineData("c8[ d8] e8[ f8] g8 a8 b8 c8 |")]                  // two groups in a row
    [InlineData("c8 d8 e8 f8 g8 a8 b8 c8 |")]                      // no bracket at all
    [InlineData("c4 d4 e4 f4 |")]                                  // nothing beamable
    // A pair may span the barline — the detector matches across measures, so this is not
    // an unclosed bracket.
    [InlineData("c8[ d8 e8 f8 g8 a8 b8 c8 | d8 e8 f8] g8 a8 b8 c8 d8 |")]
    public void PairedBrackets_NoWarning(string music) =>
        Assert.Empty(Warnings(music));

    [Theory]
    [InlineData("c8[ d8 e8 f8 g8 a8 b8 c8 |")]                     // never closed
    [InlineData("c8 d8 e8 f8 g8] a8 b8 c8 |")]                     // nothing open
    public void UnpairedBracket_OneWarning(string music) =>
        Assert.Single(Warnings(music));

    [Fact]
    public void EachUnpairedBracketIsReported()
    {
        // A ']' with nothing open AND a '[' left open: two independent losses, two words.
        Assert.Equal(2, Warnings("c8] d8 e8 f8 g8[ a8 b8 c8 |").Count);
    }

    [Fact]
    public void TheMessageSaysTheGroupingIsLost_NotTheBeam()
    {
        // The distinction from the slur, and it is measured rather than assumed: dropping a
        // bracket does not leave the notes unbeamed, it leaves them beamed AUTOMATICALLY.
        // A message borrowed from the slur ("no beam is drawn") would be false.
        var d = Assert.Single(Warnings("c8[ d8 e8 f8 g8 a8 b8 c8 |"));
        Assert.Contains("grouping is discarded", d.Message);
        Assert.Contains("beamed automatically", d.Message);
        Assert.DoesNotContain("no beam is drawn", d.Message);
    }

    // --- Beams do not nest (external review 2026-12-21, item 19) ---
    // LilyPond drops a '[' while a beam runs ("already have a beam") and ends the running beam
    // at the next ']' (lily/beam-engraver.cc:120-143, :178-191; BeamPairing). The detector's
    // per-measure pass kept the inner pair and its cross-measure pass both pairs, and the
    // scan, a stack, said nothing.

    [Theory]
    [InlineData("c8[ d8[ e8] f8] g8 a8 b8 c8 |", 2)]          // the inner '[' and the extra ']'
    [InlineData("c8[ d8[] e8] f8 g8 a8 b8 c8 |", 2)]          // '[]' inside: its '[' dropped, its ']' ends the beam; e's ']' is extra
    [InlineData("c8[ d8 e8 f8 g8 a8 b8 c8 | d8[ e8] f8 g8 a8 b8 c8 d8 |", 1)]   // across the bar line
    public void ANestedBracket_IsReported(string music, int count)
    {
        var found = Warnings(music);
        Assert.Equal(count, found.Count);
        Assert.Contains(found, d => d.Message.Contains("do not nest"));
    }

    private static List<BeamGroup> Groups(string music)
    {
        var score = new MeasureCollector().Collect(SyntaxTree.Parse("octave absolute\n{ " + music + " }"), null);
        return new BeamDetector().DetectBeamGroups(score).ToList();
    }

    [Fact]
    public void ANestedBracket_TheOuterBeamRunsToTheFirstClose()
    {
        var groups = Groups("c'8[ d'8[ e'8] f'8] g'8 a'8 b'8 c''8 |");
        var manual = Assert.Single(groups, g => g.MeasureIndex == 0 && g.StartIndex == 0);
        Assert.Equal(3, manual.Count);                                         // c d e
        Assert.DoesNotContain(groups, g => g.MeasureIndex == 0 && g.StartIndex == 1);  // no d-e beam
    }

    [Fact]
    public void ANestedBracket_AcrossTheBarLine_MakesOneBeam()
    {
        var groups = Groups("c'8[ d'8 e'8 f'8 g'8 a'8 b'8 c''8 | d''8[ e''8] f''8 g''8 a''8 b''8 c'''8 d'''8 |");
        Assert.Contains(groups, g => g.Count == 10);                          // c' … e'' in one beam
        Assert.DoesNotContain(groups, g => g.MeasureIndex == 1 && g.StartIndex == 0 && g.Count == 2);
    }

    [Fact]
    public void AnOpenBracketDoesNotCarryIntoAnotherVoice()
    {
        // The detector matches per voice, so a '[' left open when a voice ends never pairs.
        // Both voices lose their bracket here, and both are reported.
        Assert.Equal(2, Warnings("voice { c8[ d8 e8 f8 g8 a8 b8 c8 | } { e8[ f8 g8 a8 b8 c8 d8 e8 | }").Count);
    }
}
