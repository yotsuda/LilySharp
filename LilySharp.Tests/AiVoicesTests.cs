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

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using LilySharp.Core.Ai;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// The voices a score can name here (<see cref="AiTools"/>, the tool <c>listVoices</c>), as Cantoria's own program
/// lists them, for Copilot's chat and another AI app alike (docs/ai-tools-design.md §2, step 4).
/// </summary>
public class AiVoicesTests
{
    // Owner's request 2026-11-09, session 1202: the names a score can write, narrowed as asked.
    [Fact]
    public void The_voices_are_listed_narrowed_as_asked()
    {
        AiVoice[] all =
        [
            new("neutrino/A", "neutrino", "A", "Ann", "ja", Gender: "female"),
            new("neutrino/B", "neutrino", "B", "B", "ja", Gender: "male"),
            new("diffsinger/T", "diffsinger", "T", "Tiger", "ja", ["ja", "en"]),
            new("voicevox/Z", "voicevox", "Z", "Zed", "ja", Licence: "Credit it"),
        ];
        static string[] Names(string text) => [.. Regex.Matches(text, @"^([a-z]+/\w+):", RegexOptions.Multiline).Select(m => m.Groups[1].Value)];
        string List(string? provider = null, string? gender = null, string? language = null) => AiTools.VoiceListText(all, provider, gender, language);
        Assert.Equal(["diffsinger/T", "neutrino/A", "neutrino/B", "voicevox/Z"], Names(List()));
        Assert.Equal(["neutrino/A", "neutrino/B"], Names(List("Neutrino")));
        // A voice that does not state its gender stays.
        Assert.Equal(["diffsinger/T", "neutrino/B", "voicevox/Z"], Names(List(gender: "male")));
        Assert.Equal(["neutrino/A"], Names(List("neutrino", "female")));
        Assert.Equal(["diffsinger/T"], Names(List(language: "english")));
        Assert.Equal(["diffsinger/T"], Names(List(language: "en")));
        string one = List("diffsinger");
        Assert.Matches(@"(?m)^1 voice \(diffsinger\):\ndiffsinger/T: Tiger · gender not stated · sings ja, en$", one);
        Assert.Contains("Two lines with the same words on one part sing it together", one);
        Assert.Contains("Credit it", List("voicevox"));
        Assert.Contains("There are: diffsinger, neutrino, voicevox.", List("nope"));
        Assert.Contains("male or female", List(gender: "robot"));
        Assert.Contains("No voice matches (neutrino, en). 4 voices", List("neutrino", language: "en"));
        Assert.StartsWith("No singing voice is available on this machine.", AiTools.VoiceListText([], null, null, null));
    }

    [Fact]
    public void The_programs_answer_is_read_as_it_writes_it()
    {
        var voices = AiTools.ReadVoices("""
            [{"id":"sinsy/nitech_jp_song070_f001","engine":"sinsy","name":"nitech_jp_song070_f001","label":"nitech_jp_song070_f001","language":"ja","gender":"female","credit":"HTS Voice"},
             {"id":"diffsinger/T","engine":"diffsinger","name":"T","languages":["ja","en"],"licence":"CC BY"}]
            """);
        Assert.Equal(new AiVoice("sinsy/nitech_jp_song070_f001", "sinsy", "nitech_jp_song070_f001", "nitech_jp_song070_f001", "ja", null, "female"), voices[0]);
        Assert.Equal(["ja", "en"], voices[1].Languages);
        Assert.Equal("CC BY", voices[1].Licence);
    }

    // Lily#'s tools for another AI app find the program the Cantoria extension carries, the newest, when none is on the PATH.
    [Fact]
    public void The_program_is_the_one_on_the_PATH_else_the_newest_Cantoria_extensions()
    {
        string root = Path.Combine(Path.GetTempPath(), "lys-cantoria-" + Guid.NewGuid().ToString("N"));
        try
        {
            string exe = OperatingSystem.IsWindows() ? "cantoria.exe" : "cantoria";
            string rid = $"{(OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux")}-{RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";
            string Program(string extension)
            {
                string folder = Path.Combine(root, "extensions", extension, "bin", rid);
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, exe), "");
                return Path.Combine(folder, exe);
            }
            Program("yotsuda.cantoria-0.5.2");
            string newest = Program("yotsuda.cantoria-0.10.0");
            Directory.CreateDirectory(Path.Combine(root, "extensions", "yotsuda.cantoria-0.11.0"));   // no program for this machine
            string empty = Path.Combine(root, "empty");
            Directory.CreateDirectory(empty);
            Assert.Equal(newest, AiTools.CantoriaProgram([empty], [Path.Combine(root, "extensions"), Path.Combine(root, "nowhere")]));
            string onPath = Path.Combine(root, "path");
            Directory.CreateDirectory(onPath);
            File.WriteAllText(Path.Combine(onPath, exe), "");
            Assert.Equal(Path.Combine(onPath, exe), AiTools.CantoriaProgram([empty, onPath], [Path.Combine(root, "extensions")]));
            Assert.Null(AiTools.CantoriaProgram([empty], [Path.Combine(root, "nowhere")]));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
