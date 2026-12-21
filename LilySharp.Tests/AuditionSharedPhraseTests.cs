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
using LilySharp.Core.Editing;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The caret on a chord of a phrase two parts play, one of them moved by its own `transpose`:
/// the export files that note's position twice, once a part, and the audition merged the two
/// parts' pitches into one chord (external review 2026-12-21, item 26). It sounds the part
/// that plays it first, in that part's voice.
/// </summary>
[Trait("Category", "Unit")]
public class AuditionSharedPhraseTests
{
    private const string Book = """
        octave absolute
        part a { instrument flute }
        part b { instrument flute transpose d }
        phrase p { <c'' e''>4 d'' e'' f'' | }
        section A { a { p } b { p } }
        form { ~A }
        score { staff a staff b }
        """;

    [Fact]
    public void AChordOfASharedPhrase_SoundsOnePart()
    {
        var tree = SyntaxTree.Parse(Book);
        int at = Book.IndexOf("<c''", System.StringComparison.Ordinal);
        var audition = NoteStepper.AuditionAt(Book, tree, at);
        Assert.NotNull(audition);
        Assert.Equal([72, 76], audition!.Pitches.ToArray());   // part a's chord, not with b's d'' f-sharp''
        Assert.Equal("a", audition.Part);
    }
}
