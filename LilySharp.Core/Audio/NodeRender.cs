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

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LilySharp.Core.Playback;

namespace LilySharp.Core.Audio;

/// <summary>
/// The editor's WAV rendering, run as a program: <c>lysc-render.js</c> (the extension's
/// <c>audioRender.ts</c> bundled into one file — the preview's synth, spessasynth, its reading of
/// <c>.sf2</c>, <c>.sf3</c> and DLS alike, and the file's <c>mix</c>) under a Node.js
/// <see cref="Node"/> names. What <c>lysc wav</c> writes with it sounds as the editor's Export
/// does (owner's decision 2026-11-28, docs/mix-engine-design.md §4.7); <see cref="WavRenderer"/>
/// is the sound where no Node is found.
/// </summary>
/// <param name="Node">The Node.js executable — or VS Code's own, which runs as Node under
/// <c>ELECTRON_RUN_AS_NODE</c> (set for the child either way; Node itself does not read it).</param>
/// <param name="Script">The path of <c>lysc-render.js</c>.</param>
public sealed record NodeRender(string Node, string Script)
{
    /// <summary>The script's file name: beside lysc, or in the <c>out</c> folder next to an
    /// extension's <c>server</c> folder that holds lysc.</summary>
    public const string ScriptName = "lysc-render.js";

    /// <summary>The environment variable that names the Node.js executable, as <c>--node</c> does.</summary>
    public const string NodeVariable = "LILYSHARP_NODE";

    /// <summary>The environment variable that names the script, before the places beside lysc
    /// (a build tree, where the script is the extension's <c>out/lysc-render.js</c>).</summary>
    public const string ScriptVariable = "LILYSHARP_RENDER_SCRIPT";

    /// <summary>A voice already sung, as the script takes it: its WAV, where the WAV's first
    /// sample stands against the file's 0 (seconds), and which voice it is
    /// (<see cref="Midi.SungVoice.Key"/>, else its part) — the mix's <c>voice PART</c> row is
    /// found by it.</summary>
    public sealed record Voice(string Wav, double At, string Key);

    /// <summary>One file to write: where, the notes it sounds (<see cref="ScorePlayback"/>'s, the
    /// parts a voice sings in their instrument's place already out), the tracks' names the mix's
    /// rows go by, the mix, and the voices.</summary>
    public sealed record Job(string OutputPath, IReadOnlyList<PlaybackNote> Notes, IReadOnlyList<string> Parts,
        PlaybackMix? Mix, IReadOnlyList<Voice> Voices);

    /// <summary>What the script is asked: the sound font every file is played through, the
    /// format (<c>wav</c>), and the files.</summary>
    public sealed record Request(string SoundFont, string Format, IReadOnlyList<Job> Jobs);

    private static readonly JsonSerializerOptions Json = new()
    {
        // A member not set is not sent (a note's Q and W, a mix line's settings): the page's
        // readers take an absent member and a null alike, and the script is those readers.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The request as the script reads it (<c>lyscRenderCore.ts</c>'s LyscRequest): the
    /// names are the types' own.</summary>
    public static string RequestJson(Request request) => JsonSerializer.Serialize(request, Json);

    /// <summary>Where the script is: the one <see cref="ScriptVariable"/> names, else beside
    /// lysc (<paramref name="baseDirectory"/>), else in the <c>out</c> folder beside that folder
    /// (the VS Code extension: lysc in <c>server/</c>, the script in <c>out/</c>). Null: nowhere.</summary>
    public static string? ScriptAt(string baseDirectory)
    {
        if (Environment.GetEnvironmentVariable(ScriptVariable) is { Length: > 0 } named)
            return File.Exists(named) ? Path.GetFullPath(named) : null;
        string beside = Path.Combine(baseDirectory, ScriptName);
        if (File.Exists(beside))
            return beside;
        string inExtension = Path.GetFullPath(Path.Combine(baseDirectory, "..", "out", ScriptName));
        return File.Exists(inExtension) ? inExtension : null;
    }

    /// <summary>The Node.js to run: <paramref name="named"/> (<c>--node</c>), else the one
    /// <see cref="NodeVariable"/> names, else <c>node</c> on the PATH. Null: none — and
    /// <paramref name="missing"/> is the file a name pointed at that is not there (a name is
    /// never passed over for the PATH's node).</summary>
    public static string? NodeAt(string? named, out string? missing)
    {
        missing = null;
        string? asked = !string.IsNullOrWhiteSpace(named) ? named
            : Environment.GetEnvironmentVariable(NodeVariable) is { Length: > 0 } fromEnvironment ? fromEnvironment : null;
        if (asked != null)
        {
            if (File.Exists(asked))
                return Path.GetFullPath(asked);
            missing = asked;
            return null;
        }
        string[] names = OperatingSystem.IsWindows() ? ["node.exe"] : ["node"];
        foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            foreach (string name in names)
            {
                string candidate;
                try { candidate = Path.Combine(folder.Trim('"'), name); }
                catch (ArgumentException) { continue; }
                if (File.Exists(candidate))
                    return candidate;
            }
        return null;
    }

    /// <summary>Why the file at <paramref name="soundFontPath"/> cannot be played here, or null:
    /// a SoundFont (<c>.sf2</c>, or a compressed <c>.sf3</c>) or a DLS bank is read.</summary>
    public static string? SoundFontProblem(string soundFontPath)
    {
        if (!File.Exists(soundFontPath))
            return $"sound font not found: {soundFontPath}";
        var head = new byte[12];
        using (var f = File.OpenRead(soundFontPath))
            if (f.Read(head, 0, 12) < 12)
                return $"not a sound font: {soundFontPath}";
        string riff = Encoding.ASCII.GetString(head, 0, 4), form = Encoding.ASCII.GetString(head, 8, 4);
        return riff == "RIFF" && form is "sfbk" or "DLS " ? null : $"not a sound font: {soundFontPath}";
    }

    /// <summary>Renders the request's files. Throws with the script's own words when it fails,
    /// and leaves no file of a failed run where the user will look for the sound.</summary>
    /// <exception cref="InvalidOperationException">Node could not be started, or the script
    /// ended with an error.</exception>
    public void Render(Request request)
    {
        string file = Path.Combine(Path.GetTempPath(), $"lysc-render-{Guid.NewGuid():N}.json");
        File.WriteAllText(file, RequestJson(request), new UTF8Encoding(false));
        try
        {
            var start = new ProcessStartInfo(Node)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8,
            };
            start.ArgumentList.Add(Script);
            start.ArgumentList.Add(file);
            start.Environment["ELECTRON_RUN_AS_NODE"] = "1";
            Process process;
            try
            {
                process = Process.Start(start) ?? throw new InvalidOperationException($"could not start {Node}");
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
            {
                throw new InvalidOperationException($"could not start {Node}: {e.Message}", e);
            }
            using (process)
            {
                process.StandardInput.Close();
                var said = process.StandardError.ReadToEndAsync();
                var printed = process.StandardOutput.ReadToEndAsync();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    foreach (var job in request.Jobs)
                        File.Delete(job.OutputPath);
                    string words = said.Result.Trim();
                    if (words.Length == 0)
                        words = printed.Result.Trim();
                    throw new InvalidOperationException(words.Length > 0 ? words : $"{ScriptName} ended with exit code {process.ExitCode}");
                }
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>Writes a sung voice as the script reads it: one channel, 32-bit float, at the
    /// voice's own rate — the engine's samples as they are.</summary>
    public static void WriteVoice(MonoAudio sound, string path)
    {
        using var output = File.Create(path);
        using var w = new BinaryWriter(output, Encoding.ASCII);
        int data = sound.Samples.Length * 4;
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write((uint)(36 + data));
        w.Write(Encoding.ASCII.GetBytes("WAVE"));
        w.Write(Encoding.ASCII.GetBytes("fmt "));
        w.Write(16u);
        w.Write((short)3);                      // IEEE float
        w.Write((short)1);                      // one channel
        w.Write(sound.SampleRate);
        w.Write(sound.SampleRate * 4);          // byte rate
        w.Write((short)4);                      // block align
        w.Write((short)32);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write((uint)data);
        foreach (float sample in sound.Samples)
            w.Write(sample);
    }

    /// <summary>How long a WAV file plays, off its header: the data chunk's bytes over the
    /// format's byte rate. Zero for a file that is no WAV.</summary>
    public static TimeSpan LengthOf(string wavPath)
    {
        using var f = File.OpenRead(wavPath);
        using var r = new BinaryReader(f, Encoding.ASCII);
        if (f.Length < 12 || Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF")
            return TimeSpan.Zero;
        r.ReadUInt32();
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "WAVE")
            return TimeSpan.Zero;
        uint byteRate = 0;
        while (f.Position + 8 <= f.Length)
        {
            string id = Encoding.ASCII.GetString(r.ReadBytes(4));
            uint size = r.ReadUInt32();
            if (id == "fmt " && size >= 12)
            {
                r.ReadBytes(8);
                byteRate = r.ReadUInt32();
                f.Position += size - 12 + (size & 1);
            }
            else if (id == "data")
                return byteRate > 0 ? TimeSpan.FromSeconds((double)Math.Min(size, f.Length - f.Position) / byteRate) : TimeSpan.Zero;
            else
                f.Position += size + (size & 1);
        }
        return TimeSpan.Zero;
    }
}
