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
using System.IO;
using System.Linq;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// SixLabors.ImageSharp is in the graph (PdfSharpCore asks for it) and in no output:
/// Directory.Build.props references it with ExcludeAssets="runtime", and the advisories it
/// carries are suppressed for that reason alone. The release checks its publish folders for it
/// (release.yml); this checks the build's own outputs, so a change that lets it back in is red
/// here before any tag (external review 2026-12-21, item 31: the reason for the suppression
/// was written down, and nothing checked it).
/// </summary>
[Trait("Category", "Unit")]
public class ImageSharpNotShippedTests
{
    [Fact]
    public void NoOutputCarriesImageSharp()
    {
        // This test's own output holds every project it references: Core, Cli and Lsp.
        string here = AppContext.BaseDirectory;
        Assert.True(File.Exists(Path.Combine(here, "LilySharp.Core.dll")), here);
        Assert.True(File.Exists(Path.Combine(here, "PdfSharpCore.dll")), "the PDF library is here, so its dependencies would be");
        Assert.Empty(Directory.EnumerateFiles(here, "SixLabors.ImageSharp*", SearchOption.AllDirectories));
    }
}
