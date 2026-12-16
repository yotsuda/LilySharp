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
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LilySharp.Core.Ai;

/// <summary>A singing voice as Cantoria lists it (<c>cantoria voices --json</c>): <see cref="Id"/> is <c>engine/name</c>,
/// what a score's <c>singer</c> names.</summary>
public sealed record AiVoice(string Id, string Engine, string Name, string? Label = null, string? Language = null,
    IReadOnlyList<string>? Languages = null, string? Gender = null, string? Licence = null);

/// <summary>The voices a score can name here (docs/ai-tools-design.md §2, step 4).</summary>
public static partial class AiTools
{
    /// <summary>A language's name as a request may give it, by its tag.</summary>
    private static readonly Dictionary<string, string> LanguageCodes = new() { ["japanese"] = "ja", ["english"] = "en", ["chinese"] = "zh", ["korean"] = "ko", ["latin"] = "la" };

    private const string NoSingerNeeded = " A score can still be written without a singer.";

    /// <summary>
    /// The voices a score can name here (owner's request 2026-11-09, session 1202), as Cantoria's own program lists
    /// them — the same for Copilot's chat and another AI app, the program reading the folders the Cantoria extension
    /// writes into its <c>cantoria.json</c> — narrowed by provider, gender and language.
    /// </summary>
    private static string ListVoices(JsonElement input)
    {
        var (voices, problem) = InstalledVoices(CantoriaProgram());
        return problem is not null ? $"No voice can be listed: {problem}{NoSingerNeeded}"
            : VoiceListText(voices!, Str(input, "provider"), Str(input, "gender"), Str(input, "language"));
    }

    /// <summary>Cantoria's program: <c>cantoria</c> on the PATH, else the one the newest Cantoria extension in VS Code
    /// carries for this machine; null when there is none.</summary>
    public static string? CantoriaProgram() => CantoriaProgram(
        (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries),
        [.. new[] { ".vscode", ".vscode-insiders" }.Select(d => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), d, "extensions"))]);

    /// <summary><see cref="CantoriaProgram()"/> among these folders.</summary>
    public static string? CantoriaProgram(IEnumerable<string> path, IEnumerable<string> extensionRoots)
    {
        string exe = OperatingSystem.IsWindows() ? "cantoria.exe" : "cantoria";
        foreach (string dir in path)
        {
            string candidate = Path.Combine(dir.Trim('"'), exe);
            if (File.Exists(candidate))
                return candidate;
        }
        string rid = $"{(OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux")}-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";
        return extensionRoots.Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateDirectories(root, "yotsuda.cantoria-*"))
            .Select(dir => (Version: Version.TryParse(Path.GetFileName(dir)["yotsuda.cantoria-".Length..].Split('-')[0], out var v) ? v : new Version(0, 0),
                Program: Path.Combine(dir, "bin", rid, exe)))
            .Where(c => File.Exists(c.Program))
            .OrderByDescending(c => c.Version)
            .Select(c => c.Program)
            .FirstOrDefault();
    }

    /// <summary>The voices the program lists, or why there are none to read: no program, or one that failed.
    /// The program says it has no voice installed by failing; that is an empty list.</summary>
    private static (IReadOnlyList<AiVoice>? Voices, string? Problem) InstalledVoices(string? program)
    {
        if (program is null)
            return (null, "Cantoria, which sings, is not installed (its program `cantoria` is neither on the PATH nor in a Cantoria extension of VS Code).");
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, ["voices", "--json"])
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
            })!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30_000))
            {
                process.Kill(entireProcessTree: true);
                return (null, "Cantoria's program did not answer within 30 seconds.");
            }
            string said = stderr.Result.Trim();
            if (process.ExitCode != 0)
                return said.Contains("no voice installed", StringComparison.Ordinal) ? ([], null)
                    : (null, said.Length > 0 ? said.Split('\n')[0].Trim() : $"Cantoria's program failed (exit code {process.ExitCode}).");
            return (ReadVoices(stdout.Result), null);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or JsonException or IOException)
        {
            return (null, $"Cantoria's program could not be asked ({e.Message}).");
        }
    }

    /// <summary>The voices of <c>cantoria voices --json</c>'s answer.</summary>
    public static IReadOnlyList<AiVoice> ReadVoices(string json)
    {
        using var doc = JsonDocument.Parse(json);
        static string? S(JsonElement v, string name) => v.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        return [.. doc.RootElement.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.Object && S(v, "id") is not null).Select(v => new AiVoice(
            S(v, "id")!, S(v, "engine") ?? "", S(v, "name") ?? "", S(v, "label"), S(v, "language"),
            v.TryGetProperty("languages", out var l) && l.ValueKind == JsonValueKind.Array ? [.. l.EnumerateArray().Select(x => x.GetString() ?? "")] : null,
            S(v, "gender"), S(v, "licence")))];
    }

    /// <summary>
    /// The voice list's answer: the names a score can write, narrowed by provider, gender and language. As in the
    /// editor's completion, a voice that does not state its gender stays when a gender is asked for, and is marked so.
    /// </summary>
    public static string VoiceListText(IReadOnlyList<AiVoice> voices, string? provider, string? gender, string? language)
    {
        string p = (provider ?? "").Trim().ToLowerInvariant(), g = (gender ?? "").Trim().ToLowerInvariant(), written = (language ?? "").Trim().ToLowerInvariant();
        string lang = LanguageCodes.GetValueOrDefault(written, written);
        if (g.Length > 0 && g is not ("male" or "female"))
            return $"\"{gender}\" is no gender of a voice: ask for male or female.";
        if (voices.Count == 0)
            return "No singing voice is available on this machine." + NoSingerNeeded;
        var providers = voices.Select(v => v.Engine).Distinct().Order(StringComparer.Ordinal).ToList();
        if (p.Length > 0 && !providers.Contains(p))
            return $"No provider named \"{provider}\" has voices here. There are: {string.Join(", ", providers)}.";
        bool Sings(AiVoice v) => v.Languages is { } all ? all.Contains(lang) : v.Language == lang;
        var found = voices.Where(v => (p.Length == 0 || v.Engine == p) && (g.Length == 0 || v.Gender is null || v.Gender == g) && (lang.Length == 0 || Sings(v)))
            .OrderBy(v => v.Id, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("en"), false)).ToList();
        string asked = string.Join(", ", new[] { p, g, lang }.Where(s => s.Length > 0));
        if (found.Count == 0)
            return $"No voice matches ({asked}). {voices.Count} voices are available with no condition.";
        var lines = found.Select(v =>
        {
            var languages = v.Languages ?? (v.Language is { } one ? [one] : []);
            var said = new[] { v.Label is { } l && l != v.Name ? l : null, v.Gender ?? "gender not stated",
                languages.Count > 0 ? $"sings {string.Join(", ", languages)}" : "languages not stated", v.Licence }.Where(s => !string.IsNullOrEmpty(s));
            return $"{v.Id}: {string.Join(" · ", said)}";
        });
        return string.Join("\n", [$"{found.Count} voice{(found.Count == 1 ? "" : "s")}{(asked.Length > 0 ? $" ({asked})" : "")}:", .. lines, "",
            "Write a name after singer, on a line of its own at the top level: singer \"diffsinger/Qixuan\" on melody. Two lines with the same words on one part sing it together. A voice sings only the languages it lists."]);
    }
}
