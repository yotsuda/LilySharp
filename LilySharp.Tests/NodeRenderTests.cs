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
using System.Text;
using LilySharp.Core.Audio;
using LilySharp.Core.Export;
using LilySharp.Core.Midi;
using LilySharp.Core.Playback;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>lysc wav</c> through the editor's renderer (docs/mix-engine-design.md §4.7): the request
/// the script is handed, where the script and a Node.js are looked for, the fonts read, and what
/// the export reshapes before the notes are listed. The render itself runs where this machine
/// has a Node.js and the script is built (<see cref="Through"/>); everything else needs neither.
/// </summary>
[Trait("Category", "Unit")]
public sealed class NodeRenderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lilysharp-node-" + Guid.NewGuid().ToString("N"));

    public NodeRenderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    // Two parts, and the score's mix sends one hard left and silences the other.
    private const string Book =
        "octave absolute\ntempo 4 = 120\ntime 4/4\npart p { instrument flute }\npart q { instrument violin }\n" +
        "section S { p { c''4 e''4 g''4 c'''4 | } q { c'1 | } }\nform { S }\n" +
        "mix main { p pan 100L  q volume -60dB }\nmix right { p pan 100R }\n" +
        "score { mix main  staff p  staff q }\n";

    private static (SyntaxTree Tree, (RenderDeclarationSyntax Declaration, RenderSpec Spec) Score) Parsed(string book)
    {
        var tree = SyntaxTree.Parse(book);
        Assert.False(tree.HasErrors, string.Join("\n", tree.Diagnostics));
        return (tree, RenderSpecParser.FindAllDeclared(tree).Single());
    }

    private string FakeFont(string name, string form)
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, [.. Encoding.ASCII.GetBytes("RIFF"), 0, 0, 0, 0, .. Encoding.ASCII.GetBytes(form), 0, 0, 0, 0]);
        return path;
    }

    [Fact]
    public void TheRequest_IsTheTypesOwnNames_AndLeavesOutWhatIsNotSet()
    {
        var request = new NodeRender.Request("font.sf2", "wav",
        [
            new NodeRender.Job("out.wav",
                [new PlaybackNote { T = 0.5, D = 0.25, P = 60, V = 90, S = 3, C = 1, G = 73, N = 0, M = 0 }],
                ["p"],
                new PlaybackMix { Lines = [new PlaybackMixLine { Kind = "part", Name = "p", Track = "p", Pan = -1 }] },
                [new NodeRender.Voice("v.wav", -0.3, "p")]),
        ]);
        Assert.Equal(
            "{\"SoundFont\":\"font.sf2\",\"Format\":\"wav\",\"Jobs\":[{\"OutputPath\":\"out.wav\"," +
            "\"Notes\":[{\"T\":0.5,\"D\":0.25,\"P\":60,\"V\":90,\"S\":3,\"O\":0,\"I\":0,\"C\":1,\"G\":73,\"N\":0,\"K\":0,\"U\":false,\"L\":false,\"E\":false,\"M\":0}]," +
            "\"Parts\":[\"p\"]," +
            "\"Mix\":{\"Names\":[],\"Lines\":[{\"Kind\":\"part\",\"Name\":\"p\",\"Track\":\"p\",\"Pan\":-1}]}," +
            "\"Voices\":[{\"Wav\":\"v.wav\",\"At\":-0.3,\"Key\":\"p\"}]}]}",
            NodeRender.RequestJson(request));
    }

    [Fact]
    public void TheScript_IsBesideLysc_OrInTheExtensionsOutFolder()
    {
        if (Environment.GetEnvironmentVariable(NodeRender.ScriptVariable) is { Length: > 0 })
            return;     // a machine that names the script: the places beside lysc are not asked
        string server = Path.Combine(_dir, "ext", "server"), outFolder = Path.Combine(_dir, "ext", "out");
        Directory.CreateDirectory(server);
        Directory.CreateDirectory(outFolder);
        Assert.Null(NodeRender.ScriptAt(server));
        string inOut = Path.Combine(outFolder, NodeRender.ScriptName);
        File.WriteAllText(inOut, "");
        Assert.Equal(inOut, NodeRender.ScriptAt(server));
        string beside = Path.Combine(server, NodeRender.ScriptName);
        File.WriteAllText(beside, "");
        Assert.Equal(beside, NodeRender.ScriptAt(server));
    }

    [Fact]
    public void ANamedNode_IsThatFileOrNone_NeverThePathsInstead()
    {
        string here = Path.Combine(_dir, "mynode.exe");
        File.WriteAllText(here, "");
        Assert.Equal(here, NodeRender.NodeAt(here, out string? missing));
        Assert.Null(missing);
        string gone = Path.Combine(_dir, "gone.exe");
        Assert.Null(NodeRender.NodeAt(gone, out missing));
        Assert.Equal(gone, missing);
    }

    [Fact]
    public void TheEditorsRenderer_ReadsSf3AndDls_WhichTheBuiltInSynthRefuses()
    {
        string sf2 = FakeFont("a.sf2", "sfbk"), sf3 = FakeFont("a.sf3", "sfbk"), dls = FakeFont("gm.dls", "DLS "), other = FakeFont("a.wav", "WAVE");
        Assert.Null(NodeRender.SoundFontProblem(sf2));
        Assert.Null(NodeRender.SoundFontProblem(sf3));
        Assert.Null(NodeRender.SoundFontProblem(dls));
        Assert.Contains("not a sound font", NodeRender.SoundFontProblem(other));
        Assert.Contains("not found", NodeRender.SoundFontProblem(Path.Combine(_dir, "none.sf2")));
        Assert.NotNull(WavRenderer.SoundFontProblem(sf3));
        Assert.NotNull(WavRenderer.SoundFontProblem(dls));
    }

    [Fact]
    public void AVoice_IsWrittenAsItsOwnSamples_AndAFilesLengthIsReadOffItsHeader()
    {
        var sound = new MonoAudio([0f, 0.25f, -0.5f, 1f], 4);
        string wav = Path.Combine(_dir, "voice.wav");
        NodeRender.WriteVoice(sound, wav);
        var bytes = File.ReadAllBytes(wav);
        Assert.Equal(3, BitConverter.ToInt16(bytes, 20));       // IEEE float
        Assert.Equal(1, BitConverter.ToInt16(bytes, 22));       // one channel
        Assert.Equal(4, BitConverter.ToInt32(bytes, 24));
        Assert.Equal(sound.Samples, Enumerable.Range(0, 4).Select(i => BitConverter.ToSingle(bytes, 44 + 4 * i)).ToArray());
        Assert.Equal(TimeSpan.FromSeconds(1), NodeRender.LengthOf(wav));
        File.WriteAllText(wav, "not a wav at all");
        Assert.Equal(TimeSpan.Zero, NodeRender.LengthOf(wav));
    }

    [Fact]
    public void TheListIsReadOffTheExportHandedIn()
    {
        // --tempo: the export is retimed before the notes are listed, so the list is on its seconds.
        var (tree, score) = Parsed(Book);
        var own = ScorePlayback.Of(tree, score.Spec, soundingOnly: true);
        var midi = new MidiExporter { Form = score.Spec.Form, Score = score.Spec }.Export(tree);
        SongReading.Retime(midi, 60);
        var slow = ScorePlayback.Of(tree, score.Spec, soundingOnly: true, played: midi);
        Assert.Null(slow.Error);
        Assert.Equal(own.Notes!.Length, slow.Notes!.Length);
        Assert.Equal(own.Notes.Max(n => n.T) * 2, slow.Notes.Max(n => n.T), 6);
        // A note taken out of the export (a part a voice sings) is out of the list.
        foreach (var track in midi.Tracks)
            track.Notes.RemoveAll(n => n.Part == "q");
        var without = ScorePlayback.Of(tree, score.Spec, soundingOnly: true, played: midi);
        Assert.Equal(own.Notes.Length - 1, without.Notes!.Length);
    }

    [Fact]
    public void AMixNoFileNames_IsRefused_AndAMixWithoutTheRendererToo()
    {
        var (tree, score) = Parsed(Book);
        string font = FakeFont("a.sf2", "sfbk"), wav = Path.Combine(_dir, "out.wav");
        var nowhere = new NodeRender(Path.Combine(_dir, "no-node"), Path.Combine(_dir, "no-script"));
        var unknown = Assert.Throws<ArgumentException>(() => ScoreExport.Write(tree, "wav", wav, score,
            new ExportOptions { SoundFont = font, Renderer = nowhere, MixName = "left" }));
        Assert.Contains("no mix is named 'left'", unknown.Message);
        Assert.Contains("right", unknown.Message);
        var simple = Assert.Throws<ArgumentException>(() => ScoreExport.Write(tree, "wav", wav, score,
            new ExportOptions { SoundFont = TinySoundFont.Write(Path.Combine(_dir, "sine.sf2")), MixName = "right" }));
        Assert.Contains("Node.js", simple.Message);
        Assert.False(File.Exists(wav));
    }

    [Fact]
    public void ARendererThatCannotStart_SaysSo()
    {
        var (tree, score) = Parsed(Book);
        string font = FakeFont("a.sf2", "sfbk"), wav = Path.Combine(_dir, "out.wav");
        var nowhere = new NodeRender(Path.Combine(_dir, "no-node"), Path.Combine(_dir, "no-script"));
        var failed = Assert.Throws<InvalidOperationException>(() => ScoreExport.Write(tree, "wav", wav, score,
            new ExportOptions { SoundFont = font, Renderer = nowhere }));
        Assert.Contains("could not start", failed.Message);
        Assert.False(File.Exists(wav));
        Assert.Empty(Directory.GetFiles(Path.GetTempPath(), "lysc-render-*.json").Where(f => File.ReadAllText(f).Contains(_dir.Replace("\\", "\\\\"), StringComparison.Ordinal)));
    }

    /// <summary>The Node.js and the built script of this machine, or null: the script is the
    /// extension's <c>out/lysc-render.js</c> (<c>npm run compile</c> in editors/vscode), which the
    /// C# legs of the CI do not build.</summary>
    private static NodeRender? Through()
    {
        string script = Path.Combine(CollectResumeTests.FindRepoRoot(), "editors", "vscode", "out", NodeRender.ScriptName);
        return File.Exists(script) && NodeRender.NodeAt(null, out _) is { } node ? new NodeRender(node, script) : null;
    }

    private static (double Left, double Right) Levels(string wav)
    {
        var bytes = File.ReadAllBytes(wav);
        Assert.Equal("data", Encoding.ASCII.GetString(bytes, 36, 4));
        double l = 0, r = 0;
        int frames = (bytes.Length - 44) / 4;
        for (int i = 0; i < frames; i++)
        {
            double a = BitConverter.ToInt16(bytes, 44 + i * 4) / 32768.0, b = BitConverter.ToInt16(bytes, 46 + i * 4) / 32768.0;
            l += a * a;
            r += b * b;
        }
        return (10 * Math.Log10(l / frames + 1e-12), 10 * Math.Log10(r / frames + 1e-12));
    }

    [Fact]
    public void WithNodeAndTheBuiltScript_TheFileCarriesTheMix()
    {
        if (Through() is not { } renderer)
            return;
        var (tree, score) = Parsed(Book);
        string font = TinySoundFont.Write(Path.Combine(_dir, "sine.sf2"));
        string own = Path.Combine(_dir, "own.wav"), right = Path.Combine(_dir, "right.wav");

        var result = ScoreExport.Write(tree, "wav", own, score, new ExportOptions { SoundFont = font, Renderer = renderer });
        Assert.Equal([own], result.Files);
        Assert.Contains(result.Notes, n => n.StartsWith("Length: 0:0", StringComparison.Ordinal));
        Assert.Contains("Mix: main (2 lines)", result.Notes);
        // The score's own mix: p hard left (q silent) — the right channel has the reverb's tail alone.
        var (l, r) = Levels(own);
        Assert.True(l - r > 12, $"left {l:0.0} dB, right {r:0.0} dB");

        // --mix right: the named mix alone — p hard right, and q sounds in the middle again.
        var named = ScoreExport.Write(tree, "wav", right, score, new ExportOptions { SoundFont = font, Renderer = renderer, MixName = "right" });
        Assert.Contains("Mix: right (1 line)", named.Notes);
        var (l2, r2) = Levels(right);
        Assert.True(r2 > l2, $"left {l2:0.0} dB, right {r2:0.0} dB");
    }

    private static readonly string Muxer = Path.Combine(
        Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..")),
        OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");

    /// <summary><c>lysc</c> as the other command-line nets run it (CliBatchTests: <c>dotnet
    /// lysc.dll</c>), with the renderer's script named — or, with null, no script anywhere: the
    /// tests' folder has none beside lysc — and no Node.js or font named by the machine.</summary>
    private static (int Exit, string Stdout, string Stderr) Lysc(string? script, params string[] args)
    {
        string dll = Path.Combine(AppContext.BaseDirectory, "lysc.dll");
        Assert.True(File.Exists(dll), $"lysc.dll not beside the tests: {dll}");
        Assert.Null(script == null && File.Exists(Path.Combine(AppContext.BaseDirectory, NodeRender.ScriptName)) ? "a script beside the tests' lysc" : null);
        var psi = new ProcessStartInfo(Muxer) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        psi.Environment.Remove(NodeRender.ScriptVariable);
        psi.Environment.Remove(NodeRender.NodeVariable);
        psi.Environment.Remove("LILYSHARP_SOUNDFONT");
        if (script != null)
            psi.Environment[NodeRender.ScriptVariable] = script;
        psi.ArgumentList.Add(dll);
        foreach (string a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var outText = p.StandardOutput.ReadToEndAsync();
        string errText = p.StandardError.ReadToEnd();
        p.WaitForExit(120_000);
        return (p.ExitCode, outText.Result, errText);
    }

    private string BookFile()
    {
        string book = Path.Combine(_dir, "book.lys");
        File.WriteAllText(book, Book);
        return book;
    }

    [Fact]
    public void TheCommand_WithNoRenderer_PlaysThroughTheBuiltInSynth_AndSaysSo()
    {
        string font = TinySoundFont.Write(Path.Combine(_dir, "sine.sf2")), book = BookFile();
        var plain = Lysc(null, "wav", "--soundfont", font, "-d", Path.Combine(_dir, "out"), book);
        Assert.Equal(0, plain.Exit);
        Assert.True(File.Exists(Path.Combine(_dir, "out", "book.wav")));
        Assert.Contains("lysc-render.js is not beside lysc", plain.Stderr);
        Assert.Contains("built-in synth", plain.Stderr);
        Assert.DoesNotContain("Mix:", plain.Stdout);

        // What only the editor's renderer does is refused there, with the reason.
        var mix = Lysc(null, "wav", "--soundfont", font, "--mix", "right", book);
        Assert.Equal(1, mix.Exit);
        Assert.Contains("--mix needs the editor's renderer: lysc-render.js is not beside lysc", mix.Stderr);
        var sf3 = Lysc(null, "wav", "--soundfont", FakeFont("a.sf3", "sfbk"), book);
        Assert.Equal(1, sf3.Exit);
        Assert.Contains("the editor's renderer reads it, but lysc-render.js is not beside lysc", sf3.Stderr);
    }

    [Fact]
    public void TheCommand_NeverPassesOverANodeItWasGiven()
    {
        string font = TinySoundFont.Write(Path.Combine(_dir, "sine.sf2")), gone = Path.Combine(_dir, "gone", "node.exe");
        var named = Lysc(null, "wav", "--soundfont", font, "--node", gone, BookFile());
        Assert.Equal(1, named.Exit);
        Assert.Contains($"Node.js not found: {gone}", named.Stderr);
    }

    [Fact]
    public void TheCommand_WithNodeAndTheBuiltScript_WritesTheMixAsked()
    {
        if (Through() is not { } renderer)
            return;
        string font = TinySoundFont.Write(Path.Combine(_dir, "sine.sf2")), book = BookFile();
        var named = Lysc(renderer.Script, "wav", "--soundfont", font, "-d", Path.Combine(_dir, "out"), "--mix", "right", book);
        Assert.Equal(0, named.Exit);
        Assert.Equal("", named.Stderr);
        Assert.Contains("Mix: right (1 line)", named.Stdout);
        var (l, r) = Levels(Path.Combine(_dir, "out", "book.wav"));
        Assert.True(r > l, $"left {l:0.0} dB, right {r:0.0} dB");
        var unknown = Lysc(renderer.Script, "wav", "--soundfont", font, "--mix", "left", book);
        Assert.Equal(1, unknown.Exit);
        Assert.Contains("no mix is named 'left' (the file's: main, right)", unknown.Stderr);
    }

    // One bar of 4/4 at 120, a syllable on each note (WavExportTests' book): the score sings the
    // part, and — `rows` — may play it on a second staff too.
    private static string SungBook(string rows = "staff melody  lyrics verse on melody", string more = "") =>
        "tempo 4 = 120\ntime 4/4\npart melody { clef treble  instrument soprano }\n" +
        "section A { melody { c'4 e4 g4 c4 | } lyrics verse { か き く け | } }\nsinger sings verse on melody\nform { A }\n" +
        more + $"score {{ {rows} }}\n";

    /// <summary>The request a WAV export hands the script, read back: the script here writes
    /// down what it was asked (with each voice's file size) and an empty file in the sound's place.</summary>
    private (System.Text.Json.JsonElement Job, ExportResult Result) Asked(string node, string book, SingingEngine singer)
    {
        string seen = Path.Combine(_dir, $"request-{Guid.NewGuid():N}.json"), script = Path.Combine(_dir, "capture.js");
        File.WriteAllText(script,
            "const fs = require('fs'); const r = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));\n" +
            "for (const v of r.Jobs[0].Voices) { v.Bytes = fs.statSync(v.Wav).size; }\n" +
            $"fs.writeFileSync({System.Text.Json.JsonSerializer.Serialize(seen)}, JSON.stringify(r)); fs.writeFileSync(r.Jobs[0].OutputPath, '');\n");
        var (tree, score) = Parsed(book);
        var result = ScoreExport.Write(tree, "wav", Path.Combine(_dir, "sung.wav"), score,
            new ExportOptions { SoundFont = FakeFont("a.sf3", "sfbk"), Singer = singer, Renderer = new NodeRender(node, script) });
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(seen));
        return (json.RootElement.GetProperty("Jobs")[0].Clone(), result);
    }

    private static double[] Onsets(System.Text.Json.JsonElement job) =>
        [.. job.GetProperty("Notes").EnumerateArray().Where(n => !n.GetProperty("L").GetBoolean() && n.GetProperty("P").GetDouble() >= 0).Select(n => n.GetProperty("T").GetDouble())];

    [Fact]
    public void WithNode_ASungPart_GoesAsItsVoice_InItsInstrumentsPlace()
    {
        if (NodeRender.NodeAt(null, out _) is not { } node)
            return;
        var singer = new FakeSinger { Seconds = 0.5, SampleRate = 48000, Amplitude = 0.5f };
        var (job, result) = Asked(node, SungBook(), singer);
        // The part the score only sings has left the notes; its voice stands the engine's lead before 0.
        Assert.Empty(Onsets(job));
        var voice = Assert.Single(job.GetProperty("Voices").EnumerateArray());
        Assert.Equal("melody", voice.GetProperty("Key").GetString());
        Assert.Equal(-SungScoreJson.Lead, voice.GetProperty("At").GetDouble(), 9);
        // The engine's samples as floats: its lead (0.3 s) and the half second, at its own 48 kHz.
        Assert.Equal(44 + 4 * 38400, voice.GetProperty("Bytes").GetInt32());
        Assert.Contains(result.Notes, n => n == "Voice: fake/voice sings melody (4 notes, 0.5 s)");
        // …and the voice's file is gone once the script has run.
        Assert.False(File.Exists(voice.GetProperty("Wav").GetString()));
    }

    [Fact]
    public void WithNode_AConsonantBeforeTheBeat_MovesTheNotesAndTheVoiceLaterTogether()
    {
        if (NodeRender.NodeAt(null, out _) is not { } node)
            return;
        var singer = new FakeSinger { Seconds = 0.5, SampleRate = 48000, Amplitude = 0.5f, Consonant = 0.1 };
        var (job, result) = Asked(node, SungBook("staff melody sounds voice  lyrics verse on melody  staff melody sounds instrument"), singer);
        Assert.Contains(result.Notes, n => n == "Voice lead: 0.10 s (the first consonant before the beat; the instruments start after it)");
        var onsets = Onsets(job);
        Assert.Equal(4, onsets.Length);
        Assert.Equal(0.1, onsets.Min(), 3);
        Assert.Equal(-SungScoreJson.Lead + 0.1, Assert.Single(job.GetProperty("Voices").EnumerateArray()).GetProperty("At").GetDouble(), 3);
    }

    [Fact]
    public void WithNode_AVoiceTheMixSilences_IsNotSung_AndItsInstrumentStays()
    {
        if (NodeRender.NodeAt(null, out _) is not { } node)
            return;
        var singer = new FakeSinger { Seconds = 0.5, SampleRate = 48000, Amplitude = 0.5f };
        var (job, result) = Asked(node, SungBook("mix m  staff melody  lyrics verse on melody", more: "mix m { voice melody volume -60dB }\n"), singer);
        Assert.Empty(job.GetProperty("Voices").EnumerateArray());
        Assert.Equal(4, Onsets(job).Length);
        Assert.Null(singer.ScoreJson);
        Assert.DoesNotContain(result.Notes, n => n.StartsWith("Voice:", StringComparison.Ordinal));
    }

    [Fact]
    public void WithNode_AScriptThatFails_LeavesNoFileAndSaysWhy()
    {
        if (NodeRender.NodeAt(null, out _) is not { } node)
            return;
        string script = Path.Combine(_dir, "fails.js"), wav = Path.Combine(_dir, "out.wav");
        File.WriteAllText(script, "require('fs').writeFileSync(JSON.parse(require('fs').readFileSync(process.argv[2], 'utf8')).Jobs[0].OutputPath, 'half');\n"
            + "process.stderr.write('lysc-render: the font is not a font\\n'); process.exit(1);\n");
        var failed = Assert.Throws<InvalidOperationException>(() => new NodeRender(node, script).Render(
            new NodeRender.Request("font.sf2", "wav", [new NodeRender.Job(wav, [], [], null, [])])));
        Assert.Equal("lysc-render: the font is not a font", failed.Message);
        Assert.False(File.Exists(wav));
    }
}
