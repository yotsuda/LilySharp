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

using System.Text.Json;
using LilySharp.Core.Ai;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>lysc mcp</c>: Lily#'s tools for any LLM as an MCP server on stdio (docs/ai-tools-design.md §1) —
/// the same tools, the same words, as Copilot's chat is given.
/// </summary>
public class McpServerTests
{
    private static JsonElement Ask(McpServer.Session session, string message) =>
        JsonDocument.Parse(session.Answer(message)!).RootElement.Clone();

    [Fact]
    public void It_says_what_Lily_sharp_is_and_speaks_the_clients_protocol_version_or_its_newest()
    {
        var answer = Ask(new McpServer.Session(), """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","clientInfo":{"name":"claude-code"}}}""");
        Assert.Equal(1, answer.GetProperty("id").GetInt32());
        var result = answer.GetProperty("result");
        Assert.Equal("2025-03-26", result.GetProperty("protocolVersion").GetString());
        Assert.Equal("lilysharp", result.GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.True(result.GetProperty("capabilities").TryGetProperty("tools", out _));
        Assert.StartsWith("Lily# is a music notation language (.lys files)", result.GetProperty("instructions").GetString());
        var unknown = Ask(new McpServer.Session(), """{"jsonrpc":"2.0","id":"a","method":"initialize","params":{"protocolVersion":"1999-01-01"}}""");
        Assert.Equal("2025-06-18", unknown.GetProperty("result").GetProperty("protocolVersion").GetString());
        Assert.Equal("a", unknown.GetProperty("id").GetString());
    }

    [Fact]
    public void It_lists_the_tools_answered_here_as_the_extension_describes_them()
    {
        var tools = Ask(new McpServer.Session(), """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""").GetProperty("result").GetProperty("tools");
        Assert.Equal(AiTools.Names.Select(n => "lilysharp_" + n).Order(StringComparer.Ordinal),
            tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()!).Order(StringComparer.Ordinal));
        var guide = tools.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "lilysharp_readGuide");
        Assert.StartsWith("Use this before composing music", guide.GetProperty("description").GetString());
        Assert.Equal(["topic"], guide.GetProperty("inputSchema").GetProperty("required").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public void A_call_is_answered_with_Lily_sharps_words_a_piece_named_for_the_client_that_composes_it()
    {
        var session = new McpServer.Session();
        session.Answer("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"clientInfo":{"name":"claude-code","title":"Claude Code"}}}""");
        var start = Ask(session, """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"lilysharp_readGuide","arguments":{"topic":"start"}}}""").GetProperty("result");
        Assert.False(start.GetProperty("isError").GetBoolean());
        string text = start.GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.StartsWith("Compose the new piece in Lily# as a NEW .lys file.", text);
        Assert.Contains("// Composed in Claude Code, ", text);
        // A score is read from the disk, and one not there is said so — there is no editor here.
        var missing = Ask(session, """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"lilysharp_reviewScore","arguments":{"file":"Z:\\nowhere\\x.lys"}}}""");
        Assert.Equal("Nothing reviewed: no score Z:\\nowhere\\x.lys is on the disk.", missing.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void A_tool_it_does_not_have_a_notification_and_a_broken_message_are_answered_as_MCP_says()
    {
        var session = new McpServer.Session();
        var voices = Ask(session, """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"lilysharp_readScan","arguments":{}}}""").GetProperty("result");
        Assert.True(voices.GetProperty("isError").GetBoolean());
        Assert.Equal("No such tool: lilysharp_readScan.", voices.GetProperty("content")[0].GetProperty("text").GetString());
        Assert.Null(session.Answer("""{"jsonrpc":"2.0","method":"notifications/initialized"}"""));
        Assert.Equal(-32601, Ask(session, """{"jsonrpc":"2.0","id":5,"method":"resources/list"}""").GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(-32700, Ask(session, "{not json").GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(JsonValueKind.Object, Ask(session, """{"jsonrpc":"2.0","id":6,"method":"ping"}""").GetProperty("result").ValueKind);
    }

    // docs/ai-tools-design.md §1: with no panel, what the proposing tool lets through is written into the file.
    [Fact]
    public void A_proposal_let_through_is_written_into_the_file_and_one_turned_down_changes_nothing()
    {
        string folder = Path.Combine(Path.GetTempPath(), "lys-mcp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string file = Path.Combine(folder, "Tune.lys");
            const string tune = "octave absolute\ntitle \"Tune\"\ntime 4/4\npart melody { instrument flute }\n"
                + "section A {\n  melody { c''4 d'' e'' f'' | g''1 | }\n}\nform { A }\nscore { staff melody }\n";
            System.IO.File.WriteAllText(file, tune);
            var session = new McpServer.Session();
            string Propose(string old, string neu) => Ask(session, JsonSerializer.Serialize(new
            {
                jsonrpc = "2.0", id = 7, method = "tools/call",
                @params = new { name = "lilysharp_proposeScore", arguments = new { file, edits = new[] { new { old, @new = neu } } } },
            })).GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
            Assert.StartsWith("Not written: its bars do not add up", Propose("g''1", "g''2"));
            Assert.Equal(tune, System.IO.File.ReadAllText(file));
            Assert.StartsWith("Written: the change is in Tune.lys, saved.", Propose("g''1", "a''1"));
            Assert.Equal(tune.Replace("g''1", "a''1"), System.IO.File.ReadAllText(file));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    /// Nothing stands between this server and the disk, so its tools read and write .lys files only: a file of
    /// any other kind is neither read nor written over, whatever the call (review 2026-12-21, item 10 — the score
    /// a new piece is would have been written over a settings file, and the reading tool returned any file whole).
    /// </summary>
    [Fact]
    public void A_file_that_is_not_a_score_is_neither_read_nor_written()
    {
        string folder = Path.Combine(Path.GetTempPath(), "lys-mcp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string settings = Path.Combine(folder, "settings.json");
            const string secret = "{ \"token\": \"do-not-read\" }";
            System.IO.File.WriteAllText(settings, secret);
            const string piece = "octave absolute\ntitle \"New\"\ntime 4/4\npart melody { instrument flute }\n"
                + "section A {\n  melody { c''1 | }\n}\nform { A }\nscore { staff melody }\n";
            var session = new McpServer.Session();
            JsonElement Call(string tool, object arguments) => Ask(session, JsonSerializer.Serialize(new
            {
                jsonrpc = "2.0", id = 8, method = "tools/call",
                @params = new { name = "lilysharp_" + tool, arguments },
            })).GetProperty("result");

            var proposed = Call("proposeScore", new { file = settings, text = piece });
            Assert.True(proposed.GetProperty("isError").GetBoolean());
            Assert.StartsWith("Nothing done: ", proposed.GetProperty("content")[0].GetProperty("text").GetString());
            Assert.Equal(secret, System.IO.File.ReadAllText(settings));

            var read = Call("readScore", new { file = settings });
            Assert.True(read.GetProperty("isError").GetBoolean());
            Assert.DoesNotContain("do-not-read", read.GetProperty("content")[0].GetProperty("text").GetString());

            // The control: the same piece in a .lys file is read.
            string tune = Path.Combine(folder, "New.lys");
            System.IO.File.WriteAllText(tune, piece);
            var score = Call("readScore", new { file = tune });
            Assert.False(score.GetProperty("isError").GetBoolean());
            Assert.Contains("title \"New\"", score.GetProperty("content")[0].GetProperty("text").GetString());
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
