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

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LilySharp.Core.Ai;

/// <summary>
/// <c>lysc mcp</c>: Lily#'s tools for a language model (<see cref="AiTools"/>, docs/ai-tools-design.md) as
/// an MCP server on stdio — Claude Code, Codex, Gemini CLI, the desktop chats. JSON-RPC 2.0, one message a
/// line. A score is read from the disk, and a proposal let through is written there; the session (the
/// starting point drawn for a piece, drafts, what was said of each new piece) lives as long as the process.
/// </summary>
internal static class McpServer
{
    /// <summary>The protocol versions this server speaks; a client asking another is answered the newest.</summary>
    private static readonly string[] Versions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    /// <summary>What a client puts before the model: what Lily# is, and where to begin.</summary>
    internal const string Instructions =
        "Lily# is a music notation language (.lys files) that engraves, plays and checks scores; it is NOT LilyPond. "
        + "When music is to be composed or written out as a score and no other format is named, write it in Lily#. "
        + "Before writing or changing a .lys file, read the guide with lilysharp_readGuide: topic \"composing\" for a new piece, "
        + "\"grammar\" for how Lily# is written (its first part says which parts a change needs), \"learn\" to teach it. "
        + "Read a .lys file with lilysharp_readScore, which says what Lily# finds in it, and write one with lilysharp_proposeScore "
        + "(a part's music with lilysharp_writePart), which checks it and writes it only when its players can play it. "
        + "Ask lilysharp_readChords for a score's harmony and lilysharp_chordVoicings before writing a guitar's or a string player's chords, "
        + "ask lilysharp_listVoices before naming a singer, "
        + "and use lilysharp_reviewScore when asked to review a piece.";

    internal static int ShowHelp()
    {
        Console.WriteLine("""
            Usage: lysc mcp

            Serves Lily#'s tools for a language model — its guides, reading a score and its chords, the
            voicings a player can hold, the review, a new piece's name and draft, writing a score,
            checked first, and the singing voices Cantoria has here — as an MCP server on standard
            input and output. Register it with an AI app as a stdio server, for example:

              claude mcp add --scope user lilysharp -- <path of lysc> mcp
            """);
        return 0;
    }

    internal static int Run(Stream input, Stream output)
    {
        var reader = new StreamReader(input, new UTF8Encoding(false));
        var writer = new StreamWriter(output, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        var server = new Session();
        while (reader.ReadLine() is { } line)
        {
            if (line.Trim().Length == 0)
                continue;
            if (server.Answer(line) is { } answer)
                writer.WriteLine(answer);
        }
        return 0;
    }

    /// <summary>One client's conversation: what it is called, and what is remembered between its calls.</summary>
    internal sealed class Session
    {
        private readonly AiSession _ai = new();
        private string _host = "an AI app";

        /// <summary>The answer to one message, or null for a notification.</summary>
        internal string? Answer(string line)
        {
            JsonNode? message;
            try
            {
                message = JsonNode.Parse(line);
            }
            catch (JsonException)
            {
                return Error(null, -32700, "Parse error");
            }
            if (message is not JsonObject request)
                return Error(null, -32600, "Invalid Request");
            JsonNode? id = request["id"]?.DeepClone();
            if (id is null)
                return null;   // a notification: notifications/initialized, notifications/cancelled
            try
            {
                string method = request["method"]?.GetValue<string>() ?? "";
                JsonObject @params = request["params"] as JsonObject ?? [];
                return method switch
                {
                    "initialize" => Result(id, Initialize(@params)),
                    "ping" => Result(id, new JsonObject()),
                    "tools/list" => Result(id, ToolsList()),
                    "tools/call" => Result(id, ToolsCall(@params)),
                    _ => Error(id, -32601, $"Method not found: {method}"),
                };
            }
            catch (Exception e)
            {
                return Error(id, -32603, e.Message);
            }
        }

        private JsonObject Initialize(JsonObject @params)
        {
            string asked = @params["protocolVersion"]?.GetValue<string>() ?? Versions[0];
            if (@params["clientInfo"] is JsonObject client && (client["title"] ?? client["name"])?.GetValue<string>() is { Length: > 0 } name)
                _host = name;
            return new JsonObject
            {
                ["protocolVersion"] = Versions.Contains(asked) ? asked : Versions[0],
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                ["serverInfo"] = new JsonObject { ["name"] = "lilysharp", ["version"] = typeof(McpServer).Assembly.GetName().Version?.ToString(3) ?? "0" },
                ["instructions"] = Instructions,
            };
        }

        private static JsonObject ToolsList() => new()
        {
            ["tools"] = new JsonArray([.. AiTools.Definitions().Select(d => (JsonNode)new JsonObject
            {
                ["name"] = d.Name,
                ["description"] = d.Description,
                ["inputSchema"] = JsonNode.Parse(d.InputSchema),
            })]),
        };

        private JsonObject ToolsCall(JsonObject @params)
        {
            string name = @params["name"]?.GetValue<string>() ?? "";
            string tool = name.StartsWith("lilysharp_", StringComparison.Ordinal) ? name["lilysharp_".Length..] : name;
            JsonObject arguments = @params["arguments"] as JsonObject ?? [];
            bool known = AiTools.Names.Contains(tool);
            string? file = arguments["file"] is JsonValue f && f.TryGetValue<string>(out var path) ? path : null;
            if (known && file is not null && !IsScoreFile(file))
                return new JsonObject
                {
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = NotAScore(file) }),
                    ["isError"] = true,
                };
            string text = known
                ? Carried(AiTools.Invoke(new AiCall
                {
                    Tool = tool,
                    Input = arguments.ToJsonString(),
                    Score = FromDisk(file),
                    HasEditor = false,
                    Session = _ai,
                    Host = _host,
                    Lysc = Environment.ProcessPath,
                }))
                : $"No such tool: {name}.";
            return new JsonObject
            {
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
                ["isError"] = !known,
            };
        }

        /// <summary>An answer carried out: a proposal let through is written into its file, as a model with no panel
        /// writes one (docs/ai-tools-design.md §1), and the model told so.</summary>
        private static string Carried(AiAnswer answer)
        {
            foreach (string line in answer.Log)
                Console.Error.WriteLine(line);
            if (answer.Show is not { } show)
                return answer.Text;
            if (!IsScoreFile(show.File))
                return NotAScore(show.File);
            try
            {
                File.WriteAllText(show.File, show.Text, new UTF8Encoding(false));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return $"Not written: {show.File} could not be written ({e.Message}).";
            }
            return show.Written;
        }

        /// <summary>
        /// Whether a path is one these tools may read or write: a .lys file. Nothing stands between this server and
        /// the disk — no editor, no musician deciding — so a model told to (a prompt injected into what it reads)
        /// could otherwise have read any file whole, or written a score over a settings file or a script (review
        /// 2026-12-21, item 10).
        /// </summary>
        internal static bool IsScoreFile(string file)
            => string.Equals(Path.GetExtension(file), ".lys", StringComparison.OrdinalIgnoreCase);

        private static string NotAScore(string file)
            => $"Nothing done: {file} is not a .lys file. Lily#'s tools read and write .lys files only.";

        /// <summary>The score a call names, as saved; null when there is none.</summary>
        private static AiScore? FromDisk(string? file)
        {
            if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
                return null;
            return new AiScore(Path.GetFullPath(file), File.ReadAllText(file));
        }

        /// <summary>Written as it reads: a guide's words and notes unescaped.</summary>
        private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        private static string Result(JsonNode id, JsonNode result) =>
            new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result }.ToJsonString(Json);

        private static string Error(JsonNode? id, int code, string text) =>
            new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["error"] = new JsonObject { ["code"] = code, ["message"] = text } }.ToJsonString(Json);
    }
}
