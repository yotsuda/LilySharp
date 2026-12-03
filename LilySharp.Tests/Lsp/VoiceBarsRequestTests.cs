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

using System;
using System.IO;
using System.Linq;
using LilySharp.Core.Editing;
using LilySharp.Lsp;
using LilySharp.Lsp.Protocol;
using Xunit;

namespace LilySharp.Tests.Lsp;

/// <summary>
/// lilysharp/voiceBars with <c>absolute</c> (Orecchiante's request 35): a relative chart's bars also
/// in absolute octaves, each settled by the bar alone, for the "Report to Orecchiante" seed.
/// </summary>
[Trait("Category", "Unit")]
public sealed class VoiceBarsRequestTests
{
    private const string Relative = """
        time 4/4
        octave relative
        part bass { clef bass }
        section A { bass { c4 e g c | d4 b, g, d | } }
        form { A }
        score { staff bass }
        """;

    private static LilySharpLanguageServer Open(string text, out Uri uri)
    {
        uri = new Uri(Path.Combine(Path.GetTempPath(), $"bars-{Guid.NewGuid():N}.lys"));
        var server = new LilySharpLanguageServer(Stream.Null, Stream.Null);
        server.DidOpen(new DidOpenTextDocumentParams
        {
            TextDocument = new TextDocumentItem { Uri = uri, Text = text, LanguageId = "lilysharp", Version = 1 },
        });
        return server;
    }

    [Fact]
    public void EachBar_ComesInAbsoluteOctavesToo_WhereAsked()
    {
        var server = Open(Relative, out var uri);
        var bass = server.VoiceBars(new VoiceBarsParams { TextDocument = new TextDocumentIdentifier { Uri = uri }, Absolute = true })
            .Voices!.Single(v => v.Voice == "part 'bass'");
        // (the same bars of the file converted whole: only the octave marks differ)
        string converted = OctaveModeConverter.Convert(Relative, OctaveMode.Absolute).NewText!;
        var expected = SameBarFinder.AllBars(LilySharp.Core.Syntax.SyntaxTree.Parse(converted)).Single(v => v.Voice == "part 'bass'")
            .Bars.Select(b => converted[b.Start..b.End].Trim()).ToArray();
        Assert.Equal(expected, bass.Bars.Select(b => b.Absolute));
        Assert.NotEqual(Relative[bass.Bars[1].Start..bass.Bars[1].End].Trim(), bass.Bars[1].Absolute);

        // (not asked — every code action asks for the bars — nothing is converted)
        var plain = server.VoiceBars(new VoiceBarsParams { TextDocument = new TextDocumentIdentifier { Uri = uri } })
            .Voices!.Single(v => v.Voice == "part 'bass'");
        Assert.All(plain.Bars, b => Assert.Null(b.Absolute));
    }
}
