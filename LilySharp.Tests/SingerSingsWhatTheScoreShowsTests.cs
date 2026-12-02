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

using LilySharp.Core.Music;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// A singer line that says no words sings the words the score shows under its part (owner's decision 2026-12-02,
/// docs/lyrics-singer-design.md §8: a score that printed the English words under the melody sang the Japanese).
/// </summary>
public class SingerSingsWhatTheScoreShowsTests
{
    private const string Song = """
        octave absolute
        singer female on vn
        part vn { instrument alto  lyrics words  lyrics en }
        section A { vn { c'4 d'4 e'4 f'4 | } }
        lyrics words { section A { か え る の | } }
        lyrics en language english { section A { Hear the frogs sing | } }
        form { A }
        score { staff vn  lyrics words }
        score english { staff vn  lyrics en }
        score both { staff vn  lyrics words  lyrics en }
        score bare { staff vn }
        """;

    private static string TrackIn(string text, string? score, string part = "vn")
    {
        var tree = SyntaxTree.Parse(text.ReplaceLineEndings("\n"));
        var spec = score is null ? RenderSpecParser.FindFirst(tree) : RenderSpecParser.FindByName(tree, score);
        return Assert.Single(LyricSinger.LinesFor(tree.GetRoot(), spec), l => l.Part == part).Track;
    }

    [Fact]
    public void Each_score_sings_the_words_it_shows_under_the_part()
    {
        Assert.Equal("words", TrackIn(Song, null));
        Assert.Equal("en", TrackIn(Song, "english"));
        // Several rows under the part: the topmost; a score that shows none: the file's own choice (its language's).
        Assert.Equal("words", TrackIn(Song, "both"));
        Assert.Equal("words", TrackIn(Song, "bare"));
    }

    [Fact]
    public void A_line_that_says_its_language_or_its_words_is_as_written()
    {
        Assert.Equal("en", TrackIn(Song.Replace("singer female on vn", "singer female english on vn"), "both"));
        Assert.Equal("words", TrackIn(Song.Replace("singer female on vn", "singer female on vn sings words"), "english"));
    }

    [Fact]
    public void Several_sung_melodies_each_sing_the_row_under_their_own_staff()
    {
        const string two = """
            octave absolute
            singer female on sop
            singer male on bas
            part sop { instrument soprano  lyrics s1  lyrics s2 }
            part bas { instrument voice-bass  lyrics b1  lyrics b2 }
            section A { sop { e''1 | } bas { c1 | } }
            lyrics s1 { section A { la | } }
            lyrics s2 { section A { lo | } }
            lyrics b1 { section A { do | } }
            lyrics b2 { section A { di | } }
            form { A }
            score { staff sop  lyrics s2  staff bas  lyrics b2 }
            """;
        Assert.Equal("s2", TrackIn(two, null, "sop"));
        Assert.Equal("b2", TrackIn(two, null, "bas"));
    }
}
