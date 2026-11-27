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


using LilySharp.Core.LilyPond;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The twin of a hairpin the page ends in ANOTHER voice of its staff (HairpinItem.EndVoiceIndex:
/// at that voice's level, or where its hairpin begins) ends it too — <c>\!</c> on the hairpin's
/// own voice's note at that moment, <c>\after</c> the time into a note sounding through it.
/// LilyPond pairs a hairpin in its own Voice: until session 1403 the twin wrote no end, and
/// LilyPond said "unterminated crescendo" and drew none where the page draws one
/// (Lab sessions/p1403/hp: 2.26.0 compiles each of these without a warning).
/// </summary>
[Trait("Category", "Unit")]
public sealed class HairpinVoiceTwinTests
{
    private static string Twin(string bars) => new LilyPondExporter().Export(SyntaxTree.Parse($$"""
        octave absolute
        time 4/4
        part m { clef treble }
        section A { m {
        {{bars}}
        } }
        form { A }
        score { staff m }
        """));

    [Theory]
    // The other voice's level ends it, on the own voice's note of that moment.
    [InlineData("voice { c''8 c'' c'' c''@cresc c''2 } { c'2 c'2@f } |", "c''\\< c''2\\! }")]
    // The other voice's hairpin does.
    [InlineData("voice { c''8 c'' c''@cresc c'' c''2 } { c'2 c'2@decresc } | voice { c''1 } { c'1@p } |", "c''\\< c'' c''2\\! }")]
    // The lower voice's hairpin, ended by the upper's.
    [InlineData("voice { c''2 c''2@decresc } { c'8 c' c'@cresc c' c'2 } | voice { c''1@p } { c'1 } |", "c'\\< c' c'2\\! }")]
    // A rest and a chord take the stop as a note does.
    [InlineData("voice { c''4@cresc c'' r2 } { c'2 c'2@f } |", "r2\\! }")]
    [InlineData("voice { c''4@cresc c''4 <c'' e''>2 } { c'2 c'2@f } |", "<c'' e''>2\\! }")]
    // The own voice sounding through the moment: that far into its note.
    [InlineData("voice { c''4@cresc c''2. } { c'2 c'2@f } |", "c''4\\< \\after 1*1/4 \\! c''2. }")]
    [InlineData("voice { c''4@cresc r2. } { c'2 c'2@f } |", "\\after 1*1/4 \\! r2. }")]
    // …in the bar after the hairpin's own.
    [InlineData("voice { c''2@cresc c''2 } { c'1 } | voice { c''1 } { c'2 c'2@f } |", "{ \\after 1*1/2 \\! c''1 }")]
    // …and inside a tuplet the time is written unscaled (LilyPond scales it with the music):
    // a twelfth of a whole into the second triplet quarter is an eighth written.
    [InlineData("voice { c''2@cresc tuplet 3/2 { c''4 c'' c'' } } { c'2 c'4 c'4@f } |", "{ c''4 \\after 1*1/8 \\! c'' c'' }")]
    public void AHairpinEndedInAnotherVoice_IsStoppedInItsOwn(string bars, string expected)
        => Assert.Contains(expected, Twin(bars));

    [Theory]
    // Ended in its own voice: nothing is added.
    [InlineData("voice { c''8 c'' c'' c''@cresc c''2@f } { c'2 c'2 } |")]
    [InlineData("c''4@cresc c'' c''@f c'' |")]
    // Ended by nothing (the page runs it to the bar line): LilyPond's warning to give.
    [InlineData("voice { c''2 c''2@cresc } { c'8 c' c' c' c'2 } |")]
    public void AHairpinEndedInItsOwnVoice_OrByNothing_TakesNoStop(string bars)
    {
        string ly = Twin(bars);
        Assert.DoesNotContain("\\!", ly);
        Assert.DoesNotContain("\\after", ly);
    }
}
