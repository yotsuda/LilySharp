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
using LilySharp.Core.LilyPond;
using LilySharp.Core.Midi;
using LilySharp.Core.MusicXml;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg;
using LilySharp.Core.Svg.Layout;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Svg.Renderer;
using LilySharp.Core.Syntax;
using LilySharp.Tests.LpFidelity;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>layout { clefStyle default | old }</c> and <c>lysc --set clefStyle=old</c> (Calamo request
/// #34, 2026-11-30): which G and F clefs a score draws. <c>old</c> is a 19th-century engraver's —
/// the G clef's lower curl smaller, the F clef's dots close together, the change F clef the same made
/// smaller, as dark — Lily#'s own outlines (<see cref="OwnGlyphs"/>). Only the ink changes: each old clef
/// stands in the modern clef's box, so nothing on the page moves.
/// </summary>
/// <remarks>LILYSHARP-OWN: LilyPond has no such clefs; the twin writes nothing.</remarks>
[Trait("Category", "Unit")]
public class ClefStyleTests
{
    // Every clef the style touches — G and F at the line start and as change clefs, an octave
    // clef — and an alto clef it does not.
    private static string Book(string layout) => $$"""
        octave absolute
        time 4/4
        {{layout}}
        part rh { clef treble }
        part lh { clef bass }
        part va { clef alto }
        section A {
          rh { c''2 clef bass c2 | clef treble_8 c'1 | }
          lh { c2 clef treble c''2 | clef bass c1 | }
          va { c'2 clef treble c''2 | clef alto c'1 | }
        }
        form { A }
        score { staff rh staff lh staff va }
        """;

    private static string Layout(string word) => word.Length == 0 ? "" : "layout { clefStyle " + word + " }";

    private static char Char(MusicGlyph glyph) => MusicFont.Current.Codepoint(glyph);

    private static string Svg(string book, params string[] settings) =>
        SvgGenerator.Generate(SyntaxTree.Parse(book), new SvgRenderOptions
        {
            EmbedFont = false,
            PaperOverrides = settings.Length == 0 ? null : PaperOverrides.Parse(settings, out _),
        });

    private static string Picture(string svg) => Regex.Replace(svg, "data-pos=\"[^\"]*\"", "");

    private static int OwnPaths(string svg) => Regex.Matches(svg, "<path class=\"music\"").Count;

    private static readonly (MusicGlyph Modern, MusicGlyph Old)[] Pairs =
    [
        (MusicGlyph.GClef, MusicGlyph.GClefOld),
        (MusicGlyph.GClefChange, MusicGlyph.GClefChangeOld),
        (MusicGlyph.FClef, MusicGlyph.FClefOld),
        (MusicGlyph.FClefChange, MusicGlyph.FClefChangeOld),
    ];

    // ---- the key ----

    [Theory]
    [InlineData("default", ClefStyle.Default)]
    [InlineData("old", ClefStyle.Old)]
    public void TheKey_IsRead(string word, ClefStyle expected)
    {
        var tree = SyntaxTree.Parse(Layout(word));
        var plan = LayoutPlanReader.Read(tree.GetRoot().DescendantNodes().OfType<LayoutDeclarationSyntax>().Single(), out var found);
        Assert.Empty(found);
        Assert.Equal(expected, plan.EngravingStyle.ClefStyle);
        Assert.Equal(ClefStyleKey.Words, LayoutPlanReader.ValueWords("clefStyle"));
    }

    [Fact]
    public void AnotherWord_IsAProblemInTheBlock()
    {
        var tree = SyntaxTree.Parse("layout { clefStyle mensural }");
        LayoutPlanReader.Read(tree.GetRoot().DescendantNodes().OfType<LayoutDeclarationSyntax>().Single(), out var found);
        var problem = Assert.Single(found);
        Assert.True(problem.IsError);
        Assert.Contains("default or old", problem.Message);
    }

    // ---- the glyphs ----

    [Fact]
    public void TheGAndFClefs_AreTheStylesGlyphs_AndNoOtherClefChanges()
    {
        using (EngravingStyle.Use(EngravingStyle.Default with { ClefStyle = ClefStyle.Old }))
        {
            foreach (var (modern, old) in Pairs)
                Assert.Equal(old, MusicGlyphs.StyledClef(modern));
            Assert.Equal(MusicGlyph.GClefOld, MusicGlyphs.Clef(ClefType.Treble));
            Assert.Equal(MusicGlyph.GClefOld, MusicGlyphs.Clef(ClefType.Treble8Below));
            Assert.Equal(MusicGlyph.FClefOld, MusicGlyphs.Clef(ClefType.Bass));
            Assert.Equal(MusicGlyph.CClef, MusicGlyphs.Clef(ClefType.Alto));
            Assert.Equal(MusicGlyph.CClefChange, MusicGlyphs.StyledClef(MusicGlyph.CClefChange));
            Assert.Equal(MusicGlyph.UnpitchedPercussionClef1, MusicGlyphs.Clef(ClefType.Percussion));
        }
        foreach (var (modern, _) in Pairs)
            Assert.Equal(modern, MusicGlyphs.StyledClef(modern));
        Assert.Equal("clefs.G.old", MusicGlyphs.Of(MusicGlyph.GClefOld).FetaName);
        Assert.Equal("clefs.F_change.old", MusicGlyphs.Of(MusicGlyph.FClefChangeOld).FetaName);
        Assert.All(Pairs, p => Assert.True(OwnGlyphs.IsOwn(p.Old)));
    }

    /// <summary>Each old clef measures as the modern one it stands for, and the readers of a
    /// clef's box ask the chosen glyph.</summary>
    [Fact]
    public void EachOldClefsBox_IsTheModernOnes()
    {
        var font = MusicFont.Current.FullSize;
        foreach (var (modern, old) in Pairs)
        {
            Assert.Equal(font.Box(modern), font.Box(old));
            Assert.Equal(font.Advance(modern), font.Advance(old));
        }
        using (EngravingStyle.Use(EngravingStyle.Default with { ClefStyle = ClefStyle.Old }))
        {
            Assert.Equal(font.Box(MusicGlyph.FClefChangeOld), GlyphMetrics.ClefChangeBBox(ClefType.Bass));
            Assert.Equal(font.Box(MusicGlyph.GClefOld), font.Box(MusicGlyphs.Clef(ClefType.Treble)));
        }
    }

    /// <summary>The outlines' ink stays near the modern boxes: no old clef reaches more than a
    /// little past the box it stands in.</summary>
    [Fact]
    public void TheOutlines_StayInTheModernBoxes()
    {
        var font = MusicFont.Current.FullSize;
        foreach (var (modern, old) in Pairs)
        {
            var box = font.Outline(modern);
            // At font size 4 a staff space is one unit; the backend frame's Y runs down.
            var points = OwnGlyphs.Contours(old, 0, 0, 4).SelectMany(c => c).ToList();
            Assert.True(points.Min(p => p.X) > box.Left - 0.15, old.ToString());
            Assert.True(points.Max(p => p.X) < box.Right + 0.15, old.ToString());
            Assert.True(-points.Max(p => p.Y) > box.Bottom - 0.15, old.ToString());
            Assert.True(-points.Min(p => p.Y) < box.Top + 0.15, old.ToString());
        }
    }

    /// <summary>Every G and F clef of the page is the old one, at the modern one's place; the C
    /// clefs, the digit of the octave clef and everything else are drawn as by default.</summary>
    [Fact]
    public void OnlyTheGAndFClefs_Differ_AndNothingMoves()
    {
        var plain = RenderedGeometry.RenderProduct(Book(""));
        var old = RenderedGeometry.RenderProduct(Book(Layout("old")));
        var swap = Pairs.ToDictionary(p => Char(p.Old), p => Char(p.Modern));
        foreach (var (modern, _) in Pairs)
            Assert.Contains(plain.Glyphs, x => x.Glyph == Char(modern));
        foreach (var (modern, _) in Pairs)
            Assert.DoesNotContain(old.Glyphs, x => x.Glyph == Char(modern));
        Assert.Contains(old.Glyphs, x => x.Glyph == Char(MusicGlyph.CClef));
        static string Places(RenderedGeometry g, System.Collections.Generic.Dictionary<char, char> swap)
            => string.Join("\n", g.Glyphs.Select(x =>
                $"{(int)(swap.TryGetValue(x.Glyph, out var m) ? m : x.Glyph):X4} {x.X:F4} {x.Y:F4} {x.FontSize:F3}"));
        Assert.Equal(Places(plain, swap), Places(old, swap));
        int clefs = plain.Glyphs.Count(x => Pairs.Any(p => x.Glyph == Char(p.Modern)));
        Assert.Equal(clefs, OwnPaths(Svg(Book(Layout("old")))));
        Assert.Equal(0, OwnPaths(Svg(Book(""))));
    }

    /// <summary>Each old clef's path names its glyph, as <c>lysc boxes</c> does (Calamo's note on
    /// request #34: the OMR's truth reads a path by it).</summary>
    [Fact]
    public void EachPath_NamesItsGlyph()
    {
        var names = Regex.Matches(Svg(Book(Layout("old"))), "<path class=\"music\" data-glyph=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["clefs.F.old", "clefs.F_change.old", "clefs.G.old", "clefs.G_change.old"], names);
    }

    /// <summary>Under a SMuFL font the old clefs are still Lily#'s outlines.</summary>
    [Fact]
    public void ASmuflFont_DrawsTheOwnOutlinesToo()
    {
        int plain = RenderedGeometry.RenderProduct(Book("")).Glyphs.Count(x => Pairs.Any(p => x.Glyph == Char(p.Modern)));
        Assert.Equal(plain, OwnPaths(Svg("fonts { music \"Bravura\" }\n" + Book(Layout("old")))));
    }

    // ---- the default does not move ----

    [Fact]
    public void TheDefault_IsThePictureOfABookThatWritesNoStyle()
    {
        string plain = Svg(Book(""));
        Assert.Equal(Picture(plain), Picture(Svg(Book(Layout("default")))));
        Assert.Equal(plain, Svg(Book(""), "clefStyle=default"));
        Assert.NotEqual(plain, Svg(Book(""), "clefStyle=old"));
        Assert.Equal(plain, Svg(Book("")));
        Assert.Equal(EngravingStyle.Default, PaperOverrides.Parse(["clefStyle=default"], out _)!
            .ApplyLayout(LayoutPlan.Default).EngravingStyle);
    }

    // ---- --set ----

    [Fact]
    public void TheSetting_IsTheLayoutKey()
    {
        var parsed = PaperOverrides.Parse(["clefStyle=old"], out var error);
        Assert.Null(error);
        Assert.Equal(ClefStyle.Old, parsed!.ApplyLayout(LayoutPlan.Default).EngravingStyle.ClefStyle);
        Assert.Equal(Picture(Svg(Book(Layout("old")))), Picture(Svg(Book(""), "clefStyle=old")));
        Assert.Equal(Picture(Svg(Book(Layout("default")))), Picture(Svg(Book(Layout("old")), "clefStyle=default")));
        // The two keys are independent.
        var both = PaperOverrides.Parse(["clefStyle=old", "headStyle=old"], out _)!.ApplyLayout(LayoutPlan.Default).EngravingStyle;
        Assert.Equal((ClefStyle.Old, HeadStyle.Old), (both.ClefStyle, both.HeadStyle));
    }

    [Theory]
    [InlineData("clefStyle=Old")]
    [InlineData("clefStyle=mensural")]
    [InlineData("clefStyle=")]
    [InlineData("clefstyle=old")]
    public void AWordThatIsNotAStyle_IsRefused(string setting)
    {
        Assert.Null(PaperOverrides.Parse([setting], out var error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    // ---- the twin, MusicXML, MIDI ----

    [Fact]
    public void TheTwin_WritesNothing()
        => Assert.Equal(new LilyPondExporter().Export(SyntaxTree.Parse(Book(""))),
            new LilyPondExporter().Export(SyntaxTree.Parse(Book(Layout("old")))));

    [Fact]
    public void MusicXmlAndMidi_AreTheDefaults()
    {
        static string Xml(string book) => new MusicXmlExporter().Export(SyntaxTree.Parse(book)).ToXml().ToString();
        static byte[] Midi(string book)
        {
            using var stream = new MemoryStream();
            new MidiExporter().Export(SyntaxTree.Parse(book)).WriteTo(stream);
            return stream.ToArray();
        }
        Assert.Equal(Xml(Book("")), Xml(Book(Layout("old"))));
        Assert.Equal(Midi(Book("")), Midi(Book(Layout("old"))));
    }
}
