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
using System.Text.RegularExpressions;
using LilySharp.Core;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// Every regular expression of the product is compiled (owner's decision 2026-12-08): a pattern the
/// build can compile is a <see cref="GeneratedRegexAttribute"/>, one made at run time goes through
/// <see cref="CompiledRegex"/>. Regex's static methods (which interpret the pattern) and
/// <c>new Regex(…)</c> are not used outside <see cref="CompiledRegex"/>.
/// </summary>
public partial class CompiledRegexTests
{
    [Fact]
    public void ProductCodeUsesNoInterpretedRegex()
    {
        string root = CollectResumeTests.FindRepoRoot();
        var found = new[] { "LilySharp.Core", "LilySharp.Lsp", "LilySharp.Cli" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && Path.GetFileName(path) != "CompiledRegex.cs")
            .SelectMany(path => File.ReadLines(path).Select((line, i) => (path, line, i)))
            .Where(l => InterpretedRegex().IsMatch(l.line))
            .Select(l => $"{Path.GetRelativePath(root, l.path)}:{l.i + 1}: {l.line.Trim()}")
            .ToList();
        Assert.Empty(found);
    }

    [Fact]
    public void ARunTimePatternIsCompiledOnce()
    {
        string name = "violin" + System.Environment.TickCount;
        var regex = CompiledRegex.Get($@"^part\s+{Regex.Escape(name)}\b", RegexOptions.Multiline);
        Assert.True(regex.Options.HasFlag(RegexOptions.Compiled));
        Assert.True(regex.Options.HasFlag(RegexOptions.Multiline));
        Assert.Matches(regex, $"x\npart {name} {{");
        Assert.Same(regex, CompiledRegex.Get($@"^part\s+{Regex.Escape(name)}\b", RegexOptions.Multiline));
    }

    // Regex's static matching methods, `new Regex(`, and a target-typed `Regex X = new(` field.
    [GeneratedRegex(@"\bRegex\.(IsMatch|Match|Matches|Replace|Split|Count|EnumerateMatches|EnumerateSplits)\(|\bnew\s+(System\.Text\.RegularExpressions\.)?Regex\s*\(|\bRegex\s+\w+\s*=\s*new\s*\(|\bRegex\s+\w+\s*=\s*$")]
    private static partial Regex InterpretedRegex();
}
