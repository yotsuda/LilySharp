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
/// Remove Unused Mixes (owner's request 2026-11-28, docs/mix-engine-design.md §4.13):
/// <see cref="UnusedMixRemover"/> takes the named mixes no score names, with their lines and the
/// comments right above them, and leaves every other byte as it was.
/// </summary>
[Trait("Category", "Unit")]
public class UnusedMixRemoverTests
{
    private const string Body =
        "part melody { clef treble }\npart bass { clef bass }\n"
        + "section A { melody { c'4 d e f | } bass { c1 | } }\nform { A }\n";

    private static UnusedMixRemover.Result Removed(string source)
    {
        var result = UnusedMixRemover.Remove(source);
        Assert.Null(result.Error);
        // What is left reads as cleanly as the file did (or more: a duplicate name went).
        var before = SemanticValidation.Run(SyntaxTree.Parse(source)).Select(d => d.Code).ToHashSet();
        var after = SyntaxTree.Parse(result.NewText);
        Assert.All(after.Diagnostics.Concat(SemanticValidation.Run(after)), d => Assert.Contains(d.Code, before));
        return result;
    }

    [Fact]
    public void AMixNoScoreNames_GoesWithItsLinesAndTheCommentAboveIt()
    {
        string source = "mix room { melody volume -3dB }\n\n// a trial\nmix spare {\n  melody pan 20L\n}\n\nmix stage { bass volume +2dB }\n\n"
            + Body + "score { mix room  staff melody  staff bass }\nscore live { mix stage { bass pan 10R }  staff bass }\n";
        var result = Removed(source);
        Assert.Equal(["spare"], result.Removed);
        Assert.Equal("mix room { melody volume -3dB }\n\nmix stage { bass volume +2dB }\n\n"
            + Body + "score { mix room  staff melody  staff bass }\nscore live { mix stage { bass pan 10R }  staff bass }\n", result.NewText);
    }

    [Fact]
    public void SeveralInARow_AndAtTheFilesEnds_LeaveNoGapDoubled()
    {
        string score = "score { mix room  staff melody }\n";
        var first = Removed("mix a { melody volume -1dB }\nmix b { melody volume -2dB }\n\n" + Body + "mix room { melody volume -3dB }\n" + score);
        Assert.Equal(["a", "b"], first.Removed);
        Assert.Equal(Body + "mix room { melody volume -3dB }\n" + score, first.NewText);

        var last = Removed(Body + "mix room { melody volume -3dB }\n" + score + "\nmix z { melody volume -4dB }\n");
        Assert.Equal(["z"], last.Removed);
        Assert.Equal(Body + "mix room { melody volume -3dB }\n" + score, last.NewText);

        // Windows line ends are kept as they were.
        var crlf = Removed(("mix a { melody volume -1dB }\n\n" + Body + "mix room { melody volume -3dB }\n" + score).Replace("\n", "\r\n"));
        Assert.Equal((Body + "mix room { melody volume -3dB }\n" + score).Replace("\n", "\r\n"), crlf.NewText);
    }

    [Fact]
    public void WhatAScoreWrites_IsUsed_EvenWhenOverwritten_AndTheFirstOfADuplicateName()
    {
        string source = "mix room { melody volume -3dB }\nmix old { melody volume -9dB }\nmix room { melody volume -1dB }\n"
            + Body + "score { mix old  mix room  staff melody }\n";
        var result = UnusedMixRemover.Remove(source);
        Assert.Null(result.Error);
        // (the second `room` is never bound: a reference binds to the first)
        Assert.Equal(["room"], result.Removed);
        Assert.Equal("mix room { melody volume -3dB }\nmix old { melody volume -9dB }\n" + Body + "score { mix old  mix room  staff melody }\n", result.NewText);
    }

    [Fact]
    public void NothingToRemove_AFileWithNoScore_AndAnUnclosedBlock_LeaveTheTextAsItWas()
    {
        string used = "mix room { melody volume -3dB }\n" + Body + "score { mix room  staff melody }\n";
        var none = UnusedMixRemover.Remove(used);
        Assert.Null(none.Error);
        Assert.Empty(none.Removed);
        Assert.Equal(used, none.NewText);

        string library = "mix room { melody volume -3dB }\n" + Body;
        var refused = UnusedMixRemover.Remove(library);
        Assert.NotNull(refused.Error);
        Assert.Contains("using", refused.Error);
        Assert.Empty(refused.Removed);
        Assert.Equal(library, refused.NewText);

        string unclosed = Body + "score { staff melody }\nmix spare { melody volume -3dB\n";
        var open = UnusedMixRemover.Remove(unclosed);
        Assert.Empty(open.Removed);
        Assert.Equal(unclosed, open.NewText);
    }

    [Fact]
    public void ABlockSharingItsLine_GoesAlone()
    {
        string source = "mix room { melody volume -3dB }  mix spare { bass volume +1dB }\n" + Body + "score { mix room  staff melody }\n";
        var result = Removed(source);
        Assert.Equal("mix room { melody volume -3dB }\n" + Body + "score { mix room  staff melody }\n", result.NewText);
    }

    /// <summary>A mix in a file the document reads with <c>using</c> is neither removed nor
    /// counted; a mix here that a score here names is used.</summary>
    [Fact]
    public void OnTheExpandedTree_OnlyTheDocumentsOwnMixesGo()
    {
        string document = "mix spare { melody volume -2dB }\n" + Body + "score { mix lib  staff melody }\n";
        string expanded = document + "mix lib { melody volume -3dB }\nmix other { melody volume -4dB }\n";
        var result = UnusedMixRemover.Remove(SyntaxTree.Parse(expanded), document.Length);
        Assert.Null(result.Error);
        Assert.Equal(["spare"], result.Removed);
        Assert.Equal(Body + "score { mix lib  staff melody }\n", result.NewText);
    }
}
