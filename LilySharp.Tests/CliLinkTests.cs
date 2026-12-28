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
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using LilySharp.Core.Playback;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>lysc link</c> (Suonatore's request 20, 2026-12-28): the song the editor's exports give a companion
/// (<see cref="LinkSong"/>), for a program that plays it without the editor. Its JSON is the link song's
/// own — what <c>song()</c> returns for the file — with <c>LinkVersion</c> before it; <c>--order</c> and
/// <c>--tempo</c> mean what they mean to <c>lysc wav</c>.
/// </summary>
/// <remarks>Spawns the real CLI as <c>dotnet lysc.dll</c>, the harness of <c>CliSongReadingTests</c>.</remarks>
[Trait("Category", "Integration")]
public sealed class CliLinkTests : IDisposable
{
    private static readonly string Muxer = Path.Combine(
        Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..")),
        OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");

    // Two sections at 120, one part with a VST sound and one without, two scores.
    private const string Song = """
        tempo 120
        time 4/4
        part lead { instrument flute  sound "HALion Sonic/[GM 074] Flute" }
        part bass { instrument bass }
        section Opening {
          lead { c''4 d e f | g1 | }
          bass { c,1 | g,1 | }
        }
        section Eyecatch {
          lead { c'''1 | }
          bass { c,1 | }
        }
        form { Opening Eyecatch }
        score { staff lead  staff bass }
        score solo { staff lead }

        """;

    private readonly string _dir = Directory.CreateTempSubdirectory("lys-link-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private string Write(string name, string text)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, text.ReplaceLineEndings("\n"));
        return path;
    }

    private static (int Exit, string Out, string Err) Lysc(params string[] args)
    {
        string dll = Path.Combine(AppContext.BaseDirectory, "lysc.dll");
        Assert.True(File.Exists(dll), $"lysc.dll not beside the tests: {dll}");
        var psi = new ProcessStartInfo(Muxer)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        psi.ArgumentList.Add(dll);
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync();
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(120_000);
        return (p.ExitCode, output.TrimEnd(), err.GetAwaiter().GetResult());
    }

    [Fact]
    public void Link_IsTheEditorsSong_WithItsVersionBeforeIt()
    {
        string path = Write("song.lys", Song);
        var (exit, output, _) = Lysc("link", path);
        Assert.Equal(0, exit);
        using var json = JsonDocument.Parse(output);
        var root = json.RootElement;
        Assert.Equal(new[] { "LinkVersion", "Parts", "Tempo", "Meters", "Markers", "End", "TempoKey", "Mix", "Error" },
            root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(LinkSong.Version, root.GetProperty("LinkVersion").GetInt32());
        // The rest is song()'s answer for the file, as it serializes it.
        var tree = SyntaxTree.Parse(File.ReadAllText(path));
        var spec = LilySharp.Core.Svg.Collector.RenderSpecParser.Choose(LilySharp.Core.Svg.Collector.RenderSpecParser.FindAll(tree), null);
        string expected = JsonSerializer.Serialize(LinkSong.Of(tree, spec, path));
        Assert.Equal(expected, "{" + output[(output.IndexOf(',') + 1)..]);
        // Ascii only: a name is escaped, so no console's code page can garble it.
        Assert.DoesNotMatch("[^\\x00-\\x7F]", output);
        var lead = root.GetProperty("Parts").EnumerateArray().Single(p => p.GetProperty("Name").GetString() == "lead");
        Assert.Equal("HALion Sonic/[GM 074] Flute", lead.GetProperty("Sound").GetString());
    }

    [Fact]
    public void LinkOrderAndTempo_PlayThatSectionAtThatTempo()
    {
        var (exit, output, _) = Lysc("link", Write("song.lys", Song), "--order", "Eyecatch", "--tempo", "64");
        Assert.Equal(0, exit);
        using var json = JsonDocument.Parse(output);
        var root = json.RootElement;
        Assert.Equal(JsonValueKind.Null, root.GetProperty("Error").ValueKind);
        // One bar of Eyecatch: four quarters, its one note a part, from the start, at 64.
        Assert.Equal(4, root.GetProperty("End").GetDouble());
        var lead = root.GetProperty("Parts").EnumerateArray().Single(p => p.GetProperty("Name").GetString() == "lead");
        var note = Assert.Single(lead.GetProperty("Notes").EnumerateArray());
        Assert.Equal(0, note.GetProperty("Q").GetDouble());
        Assert.Equal(84, note.GetProperty("Key").GetInt32());
        var tempo = Assert.Single(root.GetProperty("Tempo").EnumerateArray());
        Assert.Equal(64, tempo.GetProperty("Bpm").GetDouble(), 3);
        Assert.Equal("Eyecatch", root.GetProperty("Markers")[0].GetProperty("Name").GetString());
    }

    [Fact]
    public void Link_AScore_IsItsParts_AndAnUnknownOneIsAnError()
    {
        string path = Write("song.lys", Song);
        using (var solo = JsonDocument.Parse(Lysc("link", path, "--score", "solo").Out))
        {
            var bass = solo.RootElement.GetProperty("Parts").EnumerateArray().Single(p => p.GetProperty("Name").GetString() == "bass");
            Assert.False(bass.GetProperty("InScore").GetBoolean());
            Assert.True(bass.GetProperty("Muted").GetBoolean());
        }
        var (exit, output, _) = Lysc("link", path, "--score", "nope");
        Assert.Equal(0, exit);
        using var json = JsonDocument.Parse(output);
        Assert.Equal("song.lys has no score named 'nope'. It has: (the unnamed one), solo.", json.RootElement.GetProperty("Error").GetString());
    }

    [Fact]
    public void Link_ASongThatCannotBeRead_SaysWhy_WithExitZero()
    {
        foreach (var (args, error) in new[]
        {
            (new[] { "link", Path.Combine(Path.GetTempPath(), "no-such-book-1449.lys") }, "There is no file no-such-book-1449.lys."),
            (new[] { "link", Write("song.lys", Song), "--order", "Nope" }, "None of the sections asked for is in song.lys. It has: Opening, Eyecatch."),
        })
        {
            var (exit, output, _) = Lysc(args);
            Assert.Equal(0, exit);
            using var json = JsonDocument.Parse(output);
            Assert.Equal(error, json.RootElement.GetProperty("Error").GetString());
        }
        using (var bad = JsonDocument.Parse(Lysc("link", Write("bad.lys", "part p { clef treble }\nsection A { p { c4 d e } \n")).Out))
            Assert.StartsWith("bad.lys has errors (line ", bad.RootElement.GetProperty("Error").GetString());
        // A command line that is wrong is exit 1.
        Assert.Equal(1, Lysc("link").Exit);
        Assert.Equal(1, Lysc("link", Write("song.lys", Song), "--tempo", "fast").Exit);
    }

    [Fact]
    public void LinkVersion_IsTheExtensionsLinkVersion()
    {
        // The editor's exports carry LINK_VERSION; the CLI and the exports describe one shape.
        string link = File.ReadAllText(Path.Combine(CollectResumeTests.FindRepoRoot(), "editors", "vscode", "src", "link.ts"));
        var m = Regex.Match(link, @"export const LINK_VERSION = (\d+);");
        Assert.True(m.Success, "LINK_VERSION not found in editors/vscode/src/link.ts");
        Assert.Equal(LinkSong.Version, int.Parse(m.Groups[1].Value));
    }
}
