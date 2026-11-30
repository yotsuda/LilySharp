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
using LilySharp.Core.Svg.Renderer;
using LilySharp.Core.Syntax;
using LilySharp.Tests.LpFidelity;
using Xunit;

namespace LilySharp.Tests;

/// <summary>
/// <c>layout { headStyle default | old }</c> and <c>lysc --set headStyle=old</c> (Calamo request
/// #34, 2026-11-30): which half-note head a score draws. <c>old</c> is a 19th-century engraver's —
/// a thick, steeply tilted oval with a thin slit, Lily#'s own outline (<see cref="OwnGlyphs"/>).
/// Only the ink changes: the head's box, advance and stem anchors are the modern head's, so
/// nothing on the page moves, and the value, the MIDI and the MusicXML are the default's.
/// </summary>
/// <remarks>LILYSHARP-OWN: LilyPond has no such head; the twin writes nothing.</remarks>
[Trait("Category", "Unit")]
public class HeadStyleTests
{
    // Halves (one alone, chords with seconds, a dotted one), a whole, a breve-free bar of quarters.
    private static string Book(string layout) => $$"""
        octave absolute
        time 4/4
        {{layout}}
        part m { clef treble }
        section A {
          m {
            b'2 <g' a' bes'>2 |
            <aes' d'' aes''>2. g''4 |
            c''1 |
            c''4 d''8 e''8 f''4 r4 |
          }
        }
        form { A }
        score { staff m }
        """;

    private static string Layout(string word) => word.Length == 0 ? "" : "layout { headStyle " + word + " }";

    private static char Char(MusicGlyph glyph) => MusicFont.Current.Codepoint(glyph);

    private static string Svg(string book, params string[] settings) =>
        SvgGenerator.Generate(SyntaxTree.Parse(book), new SvgRenderOptions
        {
            EmbedFont = false,
            PaperOverrides = settings.Length == 0 ? null : PaperOverrides.Parse(settings, out _),
        });

    private static string Picture(string svg) => Regex.Replace(svg, "data-pos=\"[^\"]*\"", "");

    private static int OwnPaths(string svg) => Regex.Matches(svg, "<path class=\"music\"").Count;

    // ---- the key ----

    [Theory]
    [InlineData("default", HeadStyle.Default)]
    [InlineData("old", HeadStyle.Old)]
    public void TheKey_IsRead(string word, HeadStyle expected)
    {
        var tree = SyntaxTree.Parse(Layout(word));
        var plan = LayoutPlanReader.Read(tree.GetRoot().DescendantNodes().OfType<LayoutDeclarationSyntax>().Single(), out var found);
        Assert.Empty(found);
        Assert.Equal(expected, plan.EngravingStyle.HeadStyle);
        Assert.Equal(HeadStyleKey.Words, LayoutPlanReader.ValueWords("headStyle"));
    }

    [Fact]
    public void AnotherWord_IsAProblemInTheBlock()
    {
        var tree = SyntaxTree.Parse("layout { headStyle baroque }");
        LayoutPlanReader.Read(tree.GetRoot().DescendantNodes().OfType<LayoutDeclarationSyntax>().Single(), out var found);
        var problem = Assert.Single(found);
        Assert.True(problem.IsError);
        Assert.Contains("default or old", problem.Message);
    }

    // ---- the glyph ----

    [Fact]
    public void TheHalfHead_IsTheStylesGlyph_AndNoOtherDurationChanges()
    {
        using (EngravingStyle.Use(EngravingStyle.Default with { HeadStyle = HeadStyle.Old }))
        {
            Assert.Equal(MusicGlyph.NoteheadHalfOld, MusicGlyphs.Notehead(2));
            Assert.Equal(MusicGlyph.NoteheadHalfOld, MusicGlyphs.Notehead(Core.Svg.Model.NoteheadStyle.Default, 2));
            Assert.Equal(MusicGlyph.NoteheadDoubleWhole, MusicGlyphs.Notehead(0));
            Assert.Equal(MusicGlyph.NoteheadWhole, MusicGlyphs.Notehead(1));
            Assert.Equal(MusicGlyph.NoteheadBlack, MusicGlyphs.Notehead(4));
            // A styled head keeps its own glyph.
            Assert.Equal(MusicGlyph.NoteheadDiamondHalf, MusicGlyphs.Notehead(Core.Svg.Model.NoteheadStyle.Diamond, 2));
        }
        Assert.Equal(MusicGlyph.NoteheadHalf, MusicGlyphs.Notehead(2));
        Assert.Equal("noteheads.s1old", MusicGlyphs.Of(MusicGlyph.NoteheadHalfOld).FetaName);
        Assert.True(OwnGlyphs.IsOwn(MusicGlyph.NoteheadHalfOld));
    }

    /// <summary>Every reader of a half head's box, advance and stem anchor asks the chosen glyph,
    /// and the old head measures as the modern one — so the layout does not move.</summary>
    [Fact]
    public void TheHalfHeadsBox_IsTheChosenGlyphs_AndTheModernOnes()
    {
        var font = MusicFont.Current.FullSize;
        Assert.Equal(font.Box(MusicGlyph.NoteheadHalf), font.Box(MusicGlyph.NoteheadHalfOld));
        Assert.Equal(font.Advance(MusicGlyph.NoteheadHalf), font.Advance(MusicGlyph.NoteheadHalfOld));
        Assert.Equal(font.StemUpAttachment(MusicGlyph.NoteheadHalf), font.StemUpAttachment(MusicGlyph.NoteheadHalfOld));
        Assert.Equal(font.StemDownAttachment(MusicGlyph.NoteheadHalf), font.StemDownAttachment(MusicGlyph.NoteheadHalfOld));
        using (EngravingStyle.Use(EngravingStyle.Default with { HeadStyle = HeadStyle.Old }))
        {
            Assert.Equal(font.Box(MusicGlyph.NoteheadHalfOld), GlyphMetrics.GetNoteheadBBox(font, 2));
            Assert.Equal(font.Advance(MusicGlyph.NoteheadHalfOld), GlyphMetrics.GetNoteheadAdvance(font, 2));
            Assert.Equal(font.StemUpAttachment(MusicGlyph.NoteheadHalfOld), GlyphMetrics.GetNoteheadStemAttachment(font, 2));
        }
    }

    /// <summary>The outline fills the modern head's box: it stands where noteheads.s1 stands.</summary>
    [Fact]
    public void TheOutline_FillsTheModernHeadsBox()
    {
        var box = GlyphMetrics.NoteheadHalf;
        // At font size 4 a staff space is one unit; the backend frame's Y runs down.
        var contours = OwnGlyphs.Contours(MusicGlyph.NoteheadHalfOld, 0, 0, 4).ToList();
        Assert.Equal(2, contours.Count);   // the oval and its slit
        var curve = Sample(contours[0]).ToList();
        Assert.Equal(box.Left, curve.Min(p => p.X), 0.005);
        Assert.Equal(box.Right, curve.Max(p => p.X), 0.005);
        Assert.Equal(box.Bottom, -curve.Max(p => p.Y), 0.005);
        Assert.Equal(box.Top, -curve.Min(p => p.Y), 0.005);
        // The slit is inside the oval, well clear of its edge.
        var slit = Sample(contours[1]).ToList();
        Assert.True(slit.Min(p => p.X) > box.Left + 0.2 && slit.Max(p => p.X) < box.Right - 0.2);
    }

    private static System.Collections.Generic.IEnumerable<(double X, double Y)> Sample((double X, double Y)[] c)
    {
        for (int i = 1; i < c.Length; i += 3)
            for (int s = 0; s <= 20; s++)
            {
                double t = s / 20.0, u = 1 - t;
                double b0 = u * u * u, b1 = 3 * u * u * t, b2 = 3 * u * t * t, b3 = t * t * t;
                yield return (b0 * c[i - 1].X + b1 * c[i].X + b2 * c[i + 1].X + b3 * c[i + 2].X,
                    b0 * c[i - 1].Y + b1 * c[i].Y + b2 * c[i + 1].Y + b3 * c[i + 2].Y);
            }
    }

    /// <summary>Every half head of the page is the old outline, and every other glyph is drawn as
    /// often, at the very same place, as by default.</summary>
    [Fact]
    public void OnlyTheHalfHeads_Differ_AndNothingMoves()
    {
        var plain = RenderedGeometry.RenderProduct(Book(""));
        var old = RenderedGeometry.RenderProduct(Book(Layout("old")));
        char half = Char(MusicGlyph.NoteheadHalf);
        int halves = plain.Glyphs.Count(x => x.Glyph == half);
        Assert.Equal(7, halves);
        Assert.DoesNotContain(old.Glyphs, x => x.Glyph == half);
        Assert.Equal(halves, OwnPaths(Svg(Book(Layout("old")))));
        Assert.Equal(0, OwnPaths(Svg(Book(""))));
        // The renderer hands the old head out as its own character, at the modern head's place.
        char own = Char(MusicGlyph.NoteheadHalfOld);
        Assert.Equal(halves, old.Glyphs.Count(x => x.Glyph == own));
        static string Places(RenderedGeometry g, char from, char to) => string.Join("\n", g.Glyphs
            .Select(x => $"{(int)(x.Glyph == from ? to : x.Glyph):X4} {x.X:F4} {x.Y:F4} {x.FontSize:F3}"));
        Assert.Equal(Places(plain, half, half), Places(old, own, half));
    }

    /// <summary>Under a SMuFL font the old head is still Lily#'s outline: no font has it, and the
    /// chain hands it out as a stand-in the backends know.</summary>
    [Fact]
    public void ASmuflFont_DrawsTheOwnOutlineToo()
    {
        string svg = Svg("fonts { music \"Bravura\" }\n" + Book(Layout("old")));
        Assert.Equal(7, OwnPaths(svg));
    }

    // ---- the default does not move ----

    [Fact]
    public void TheDefault_IsThePictureOfABookThatWritesNoStyle()
    {
        string plain = Svg(Book(""));
        Assert.Equal(Picture(plain), Picture(Svg(Book(Layout("default")))));
        Assert.Equal(plain, Svg(Book(""), "headStyle=default"));
        Assert.NotEqual(plain, Svg(Book(""), "headStyle=old"));
        Assert.Equal(plain, Svg(Book("")));
        Assert.Equal(EngravingStyle.Default, PaperOverrides.Parse(["headStyle=default"], out _)!
            .ApplyLayout(LayoutPlan.Default).EngravingStyle);
    }

    // ---- --set ----

    [Fact]
    public void TheSetting_IsTheLayoutKey()
    {
        var parsed = PaperOverrides.Parse(["headStyle=old"], out var error);
        Assert.Null(error);
        Assert.Equal(HeadStyle.Old, parsed!.ApplyLayout(LayoutPlan.Default).EngravingStyle.HeadStyle);
        Assert.Equal(Picture(Svg(Book(Layout("old")))), Picture(Svg(Book(""), "headStyle=old")));
        // ...and wins over the file's.
        Assert.Equal(Picture(Svg(Book(Layout("default")))), Picture(Svg(Book(Layout("old")), "headStyle=default")));
    }

    [Theory]
    [InlineData("headStyle=Old")]
    [InlineData("headStyle=baroque")]
    [InlineData("headStyle=")]
    [InlineData("headstyle=old")]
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
