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
using LilySharp.Lsp;
using LilySharp.Lsp.Protocol;
using Newtonsoft.Json.Linq;
using Xunit;

namespace LilySharp.Tests.Lsp;

/// <summary>
/// The server counts positions in UTF-16 code units, as .NET strings do, and says so
/// (`positionEncoding`, LSP 3.17) rather than leaving it to the default: a client that would
/// rather have UTF-8 then knows it is not given it (external review 2026-12-21, item 29).
/// </summary>
[Trait("Category", "Unit")]
public class PositionEncodingTests
{
    [Fact]
    public void TheServerSaysItCountsUtf16()
    {
        var server = new LilySharpLanguageServer(Stream.Null, Stream.Null);
        var result = server.Initialize(new InitializeParams());
        Assert.Equal("utf-16", result.Capabilities.PositionEncoding);
        // …on the wire, under the name the protocol gives it.
        Assert.Equal("utf-16", (string?)JObject.FromObject(result)["capabilities"]?["positionEncoding"]);
    }
}
