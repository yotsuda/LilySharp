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

using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace LilySharp.Core;

/// <summary>
/// The regular expressions whose pattern is made at run time (a part's name, an escaped label put
/// into it), compiled before they are used (owner's decision 2026-12-08: every pattern the build can
/// compile is a <see cref="GeneratedRegexAttribute"/>; every other one is compiled, here). Each
/// pattern and options is compiled once and kept, so a pattern asked for again is not compiled again.
/// The kept ones are let go all at once past <see cref="Limit"/>: a pattern made from what is being
/// typed (the language server's) would otherwise keep them without end.
/// </summary>
public static class CompiledRegex
{
    private const int Limit = 512;
    private static readonly ConcurrentDictionary<(string Pattern, RegexOptions Options), Regex> Kept = new();

    /// <summary>The pattern compiled with these options (and <see cref="RegexOptions.Compiled"/>).</summary>
    public static Regex Get(string pattern, RegexOptions options = RegexOptions.None)
    {
        var key = (pattern, options | RegexOptions.Compiled);
        if (Kept.TryGetValue(key, out var regex)) { return regex; }
        if (Kept.Count >= Limit) { Kept.Clear(); }
        return Kept.GetOrAdd(key, k => new Regex(k.Pattern, k.Options));
    }
}
