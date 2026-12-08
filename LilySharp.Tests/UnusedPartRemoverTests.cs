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
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Remove Unused Parts (owner's report and decision 2026-12-06): <see cref="UnusedPartRemover"/>
/// takes the parts no score shows — their header, their music in every section, the singer lines
/// on them and their mix rows — and leaves every other byte as it was.
/// </summary>
[Trait("Category", "Unit")]
public class UnusedPartRemoverTests
{
    private const string Head =
        "part melody { instrument alto  lyrics words }\nsinger female on melody\n";
    private const string Score = "form { A }\nscore { staff melody  lyrics words }\n";

    private static UnusedPartRemover.Result Removed(string source)
    {
        var result = UnusedPartRemover.Remove(source);
        Assert.Null(result.Error);
        // What is left reads as cleanly as the file did.
        var before = SemanticValidation.Run(SyntaxTree.Parse(source)).Select(d => d.Code).ToHashSet();
        var after = SyntaxTree.Parse(result.NewText);
        Assert.All(after.Diagnostics.Concat(SemanticValidation.Run(after)), d => Assert.Contains(d.Code, before));
        return result;
    }

    [Fact]
    public void AnEmptyPart_GoesWithItsLineAndTheCommentAboveIt()
    {
        // The owner's file: `part hoge {}` between the header and the part that is used.
        string section = "section A { melody { c'4 d e f | } lyrics words { la la la la | } }\n";
        var result = Removed("time 4/4\n\n// a trial\npart hoge {}\n\n" + Head + section + Score);
        Assert.Equal(["hoge"], result.Removed);
        Assert.Equal("time 4/4\n\n" + Head + section + Score, result.NewText);
    }

    [Fact]
    public void APartWithMusic_GoesWithItsMusic_ItsSinger_AndItsMixRows()
    {
        // As Orecchiante writes a song: every line its own part, the score showing some.
        string source =
            "part melody { instrument alto  lyrics words }\npart guitar { instrument guitar }\npart bass { clef bass }\n"
            + "singer female on melody\nsinger male on guitar\n"
            + "mix room {\n  melody volume -3dB\n  guitar volume -6dB pan 20L\n  bass pan 10R\n}\n\n"
            + "section A {\n  melody { c'4 d e f | }\n  guitar { e2 g | }\n  bass { c,1 | }\n  lyrics words { la la la la | }\n}\n"
            + "section B {\n  melody { g'1 | }\n  guitar { c1 | }\n  bass { g,1 | }\n  lyrics words { la | }\n}\n"
            + "form { A B }\nscore { mix room  staff melody  lyrics words  staff bass }\n";
        var result = Removed(source);
        Assert.Equal(["guitar"], result.Removed);
        Assert.Equal(
            "part melody { instrument alto  lyrics words }\npart bass { clef bass }\n"
            + "singer female on melody\n"
            + "mix room {\n  melody volume -3dB\n  bass pan 10R\n}\n\n"
            + "section A {\n  melody { c'4 d e f | }\n  bass { c,1 | }\n  lyrics words { la la la la | }\n}\n"
            + "section B {\n  melody { g'1 | }\n  bass { g,1 | }\n  lyrics words { la | }\n}\n"
            + "form { A B }\nscore { mix room  staff melody  lyrics words  staff bass }\n",
            result.NewText);
    }

    [Fact]
    public void ARowSharingItsMixLine_GoesAlone()
    {
        string source = "part melody {}\npart extra {}\nmix room { extra volume -6dB  melody pan 10L }\n"
            + "section A { melody { c'1 | } extra { e'1 | } }\nform { A }\nscore { mix room  staff melody }\n";
        var result = Removed(source);
        Assert.Equal(["extra"], result.Removed);
        Assert.Equal("part melody {}\nmix room { melody pan 10L }\nsection A { melody { c'1 | } }\nform { A }\nscore { mix room  staff melody }\n",
            result.NewText);
    }

    [Fact]
    public void APartAScoreShows_OrThatIsNamedElsewhere_IsKept()
    {
        string[] kept =
        [
            // a score row, the score's lyrics row following it
            "part melody { lyrics words }\npart alt {}\nsection A { melody { c'1 | } alt { e'1 | } lyrics words { la | } }\nform { A }\nscore { staff melody  lyrics words on alt }\n",
            // a score showing its words, though not its staff
            "part melody {}\npart alt { lyrics words }\nsection A { melody { c'1 | } alt { e'1 | } lyrics words { la | } }\nform { A }\nscore { staff melody  lyrics words }\n",
            // a voice-leading check naming it
            "part melody {}\npart alt {}\ncheck voiceLeading melody alt\nsection A { melody { c'1 | } alt { e'1 | } }\nform { A }\nscore { staff melody }\n",
        ];
        foreach (string source in kept)
        {
            var result = UnusedPartRemover.Remove(source);
            Assert.Null(result.Error);
            Assert.DoesNotContain("alt", result.Removed);
        }
    }

    [Fact]
    public void AFileWithNoScore_TheUnnamedPart_AndAnUnclosedBlock_AreLeftAlone()
    {
        string library = "part hoge {}\npart melody {}\nsection A { melody { c1 | } }\n";
        var refused = UnusedPartRemover.Remove(library);
        Assert.Contains("using", refused.Error);
        Assert.Equal(library, refused.NewText);

        string unnamed = "part { instrument piano }\npart melody {}\nsection A { c'1 | }\nform { A }\nscore { staff melody }\n";
        Assert.Empty(UnusedPartRemover.Remove(unnamed).Removed);

        string unclosed = "part melody {}\nsection A { melody { c'1 | } }\nform { A }\nscore { staff melody }\npart hoge { clef bass\n";
        var open = UnusedPartRemover.Remove(unclosed);
        Assert.Empty(open.Removed);
        Assert.Equal(unclosed, open.NewText);
    }

    /// <summary>A part in a file the document reads with <c>using</c> is never removed; a part
    /// here that a score there shows stays.</summary>
    [Fact]
    public void OnTheExpandedTree_OnlyTheDocumentsOwnUnusedPartsGo()
    {
        string document = "part spare {}\npart shared {}\nsection A { spare { c'1 | } shared { c'1 | } }\nform { A }\nscore { staff lib }\n";
        string expanded = document + "part lib {}\nsection L { lib { c1 | } }\nscore other { staff shared }\n";
        var result = UnusedPartRemover.Remove(SyntaxTree.Parse(expanded), document.Length);
        Assert.Null(result.Error);
        Assert.Equal(["spare"], result.Removed);
        Assert.Equal("part shared {}\nsection A { shared { c'1 | } }\nform { A }\nscore { staff lib }\n", result.NewText);
    }
}
