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

using System.IO;
using System.Linq;
using LilySharp.Core.Playback;
using Xunit;

namespace LilySharp.Tests.Lsp;

/// <summary>
/// The playback answer's types live in the core (session 1421: <c>lysc wav</c> renders the same
/// list, docs/mix-engine-design.md §4.7), which references no Newtonsoft — and the JSON the
/// language server sends is what it was while they carried Newtonsoft's attributes: the members
/// an answer leaves out are left out, by each type's <c>ShouldSerializeX</c>. Read through the
/// serializer the server's transport uses (StreamJsonRpc's formatter), not a serializer of the
/// test's own.
/// </summary>
public class PlaybackWireTests
{
    private static string Wire(object value)
    {
        using var formatter = new StreamJsonRpc.JsonMessageFormatter();
        using var text = new StringWriter();
        formatter.JsonSerializer.Serialize(text, value);
        return text.ToString();
    }

    [Fact]
    public void ANoteSendsItsLettersAndNothingItLeavesOut()
    {
        // The whole of a plain note, in the order the page has always been sent it.
        var note = new PlaybackNote { T = 1.5, D = 0.25, P = 60, V = 90, S = 12, C = 3, G = 40, N = 1, M = 2 };
        const string Letters = "{\"T\":1.5,\"D\":0.25,\"P\":60.0,\"V\":90,\"S\":12,\"O\":0,\"I\":0,\"C\":3,\"G\":40,\"N\":1,\"K\":0,\"U\":false,\"L\":false,\"M\":2}";
        Assert.Equal(Letters, Wire(note));
        // …and by the types' own tests, with a serializer that would send a null.
        Assert.Equal(Letters, Newtonsoft.Json.JsonConvert.SerializeObject(note));
    }

    [Fact]
    public void ANoteSendsWhatItSets()
    {
        string wire = Wire(new PlaybackNote { E = true, Q = 7, W = ["a", "b"] });
        Assert.Contains("\"E\":true", wire);
        Assert.Contains("\"Q\":7", wire);
        Assert.Contains("\"W\":[\"a\",\"b\"]", wire);
    }

    [Fact]
    public void AMixLineSendsOnlyTheSettingsWritten()
    {
        Assert.Equal("{\"Kind\":\"master\",\"Name\":\"\"}", Wire(new PlaybackMixLine { Kind = "master" }));
        Assert.Equal("{\"Kind\":\"master\",\"Name\":\"\"}", Newtonsoft.Json.JsonConvert.SerializeObject(new PlaybackMixLine { Kind = "master" }));
        Assert.Equal(
            "{\"Kind\":\"part\",\"Name\":\"vn\",\"Track\":\"vn\",\"Volume\":-6.0,\"Gain\":0.5,\"Pan\":-0.2}",
            Wire(new PlaybackMixLine { Kind = "part", Name = "vn", Track = "vn", Volume = -6, Gain = 0.5, Pan = -0.2 }));
    }

    [Fact]
    public void AnAnswerWithNoLightsSendsNone()
    {
        // The transport sends no null at all (its serializer's own setting), so an answer that is
        // only an error is this small — the types' null tests are for a serializer without it
        // (JsonConvert, as SungRequestTests reads a note's W).
        Assert.Equal("{\"BarEnd\":0.0,\"Error\":\"x\"}", Wire(new PlaybackResponse { Error = "x" }));
        Assert.Contains("\"Lights\":[]", Wire(new PlaybackResponse { Lights = [] }));
        string plain = Newtonsoft.Json.JsonConvert.SerializeObject(new PlaybackResponse { Error = "x" });
        Assert.DoesNotContain("\"Lights\"", plain);
        Assert.Contains("\"Notes\":null", plain);
    }

    [Fact]
    public void TheCoreReferencesNoNewtonsoft()
    {
        Assert.DoesNotContain(typeof(PlaybackNote).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Newtonsoft", System.StringComparison.Ordinal));
        Assert.Equal("LilySharp.Core", typeof(ScorePlayback).Assembly.GetName().Name);
    }
}
