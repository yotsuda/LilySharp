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

using LilySharp.Core.Ai;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Lily#'s tools for a language model, one definition for every host (<see cref="AiTools"/>,
/// docs/ai-tools-design.md): Copilot's chat through the language server, other LLMs through <c>lysc mcp</c>.
/// </summary>
public class AiToolsTests
{
    private const string Song = """
        octave relative
        part gtr { instrument guitar }
        section A { gtr { c'4 e g c | f, a c f | g, b d g | c,1 | } }
        score { A }
        """;

    private static string Call(string tool, string input, AiScore? score = null, bool hasEditor = true) =>
        AiTools.Invoke(new AiCall { Tool = tool, Input = input, Score = score, HasEditor = hasEditor });

    [Fact]
    public void ReadChords_names_the_score_and_where_it_stands_and_reads_it_in_absolute_octaves()
    {
        string said = Call("readChords", """{"parts":["gtr",""]}""", new AiScore(@"C:\music\Song.lys", Song, "as it stands in the editor"));
        // The chords it lists as a part writes them are in the absolute octaves the score is read in.
        Assert.Equal("Song.lys, as it stands in the editor. "
            + Core.Harmony.ChordHarmonizer.DescribeProgression(AiTools.AbsoluteForAi(Song), null, ["gtr"]), said);
    }

    [Fact]
    public void A_score_is_read_in_absolute_octaves_unless_it_is_empty()
    {
        Assert.Contains("octave absolute", AiTools.AbsoluteForAi(Song));
        const string empty = "// Composed\noctave absolute\npitch concert\n";
        Assert.True(AiTools.IsEmptyScore(empty));
        Assert.Equal(empty, AiTools.AbsoluteForAi(empty));
        Assert.False(AiTools.IsEmptyScore(Song));
    }

    [Fact]
    public void A_tool_that_finds_no_score_says_what_to_give_as_its_host_can()
    {
        Assert.Equal("No chords read: no score C:\\x.lys is open in the editor or on the disk.",
            Call("readChords", """{"file":"C:\\x.lys"}"""));
        Assert.Equal("No chords read: no score C:\\x.lys is on the disk.",
            Call("readChords", """{"file":"C:\\x.lys"}""", hasEditor: false));
        Assert.Equal("Nothing reviewed: no score is open in the editor. Give `file` (the .lys file's absolute path).",
            Call("reviewScore", "{}"));
        Assert.Equal("Nothing reviewed: give `file` (the .lys file's absolute path).",
            Call("reviewScore", "{}", hasEditor: false));
    }

    // Owner's proposal 2026-10-30 (docs/review-tool-design.md §3): the report, how to read it in front.
    [Fact]
    public void ReviewScore_puts_how_to_read_its_report_in_front()
    {
        string said = Call("reviewScore", """{"audience":"advanced"}""", new AiScore(@"C:\music\Song.lys", Song, "as saved"));
        Assert.StartsWith(AiTools.ReviewReading + "\n\nThe report on Song.lys, as saved:\n", said);
        Assert.Contains("\"advanced\"", said);
        Assert.Contains("Start with what works (`strengths`)", AiTools.ReviewReading);
        // …spoken to the reader the report names, not to a beginner whatever it says (evaluation 5's D4).
        Assert.Contains("Speak to the reader the report names (`audience`)", AiTools.ReviewReading);
        Assert.DoesNotContain("may be a beginner", AiTools.ReviewReading);
        Assert.Contains("at most five points, mistakes first", AiTools.ReviewReading);
        Assert.Contains("Check `fine_when` against the piece", AiTools.ReviewReading);
        Assert.Contains("Do not change the score", AiTools.ReviewReading);
        Assert.Contains("If `compiles` is false", AiTools.ReviewReading);
    }

    [Fact]
    public void ChordVoicings_asks_for_a_chord_and_answers_one_or_a_progression()
    {
        Assert.Equal("Nothing found: give `chord`, a chord symbol (Cm7, G7/B …), or `chords`, the symbols of a progression.",
            Call("chordVoicings", """{"chord":"  "}"""));
        Assert.Equal(Core.Editing.ChordVoicingFinder.Describe("G7", "guitar", null, null, 3),
            Call("chordVoicings", """{"chord":"G7","count":3.7}"""));
        Assert.Equal(Core.Editing.ChordVoicingFinder.DescribeProgression(["C", "Am", "F", "G"], "guitar", null, null, onStrings: "1-4"),
            Call("chordVoicings", """{"chords":["C","Am","","F","G"],"strings":"1-4"}"""));
    }

    [Fact]
    public void An_unknown_tool_or_an_input_that_is_no_object_is_said_so()
    {
        Assert.Equal("No such tool: composeEverything.", Call("composeEverything", "{}"));
        Assert.Equal("Nothing done: the input is not a JSON object.", Call("readChords", "[1]"));
        Assert.Equal("Nothing done: the input is not a JSON object.", Call("readChords", "{"));
    }
}
