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

namespace LilySharp.Core.Svg;

/// <summary>
/// The music glyphs no font holds — Lily#'s own outlines, drawn as filled paths by every backend
/// where a font's glyph would be drawn as a character.
/// </summary>
/// <remarks>
/// LILYSHARP-OWN: no LilyPond counterpart. Such a glyph is still a <see cref="MusicGlyph"/> with
/// a row and a character (<see cref="EmmentalerGlyphs.NoteheadHalfOld"/>), so the layout measures
/// it, the renderer hands it out and <c>lysc boxes</c> names it like any other; only the backends'
/// last step, putting ink down, asks <see cref="Of"/> and draws <see cref="Contours"/> instead of
/// the character. Each one's box, advance and stem anchors are the modern glyph's it stands for
/// (<c>EmmentalerMusicFont.MetricsOf</c>), so choosing it moves nothing on the page.
/// <para>The outlines are drawn here, not copied from any font: ellipses of the engraver's shape,
/// each turned into four cubic arcs, and pen strokes — a centre line through knots, each with the
/// pen's half-width there, widened to a band (<see cref="Stroke"/>). Every contour of ink runs
/// counter-clockwise (Y up) and a hole clockwise, so the backends fill them non-zero: a stroke
/// that crosses itself (the G clef's) stays ink where it overlaps.</para>
/// </remarks>
internal static class OwnGlyphs
{
    /// <summary>Whether <paramref name="glyph"/> is drawn from an outline here.</summary>
    public static bool IsOwn(MusicGlyph glyph) => Outlines.ContainsKey(glyph);

    /// <summary>The own glyph the character <paramref name="glyph"/> (as the score's music font
    /// handed it out) stands for, or null for a font's glyph.</summary>
    public static MusicGlyph? Of(char glyph)
        => Layout.MusicFont.Current.GlyphOf(glyph) is { } g && IsOwn(g) ? g : null;

    /// <summary>
    /// The outline of <paramref name="glyph"/> drawn at the anchor (<paramref name="x"/>,
    /// <paramref name="y"/>) — the point a font glyph's baseline origin would be — in the
    /// backend's Y-down frame: one array per closed contour, a start point and then three points
    /// (two controls and the end) for each cubic. Fill it NON-ZERO: a hole's contour runs the
    /// other way, and a stroke's overlap with itself stays ink.
    /// </summary>
    /// <param name="fontSize">The music font size the glyph would be drawn at; its em is four
    /// staff spaces (<see cref="Rendering.IDrawingContext.DrawGlyph"/>).</param>
    public static IEnumerable<(double X, double Y)[]> Contours(MusicGlyph glyph, double x, double y, double fontSize)
    {
        double s = fontSize / 4;
        foreach (var contour in Outlines[glyph])
        {
            var placed = new (double X, double Y)[contour.Length];
            for (int i = 0; i < contour.Length; i++)
                placed[i] = (x + s * contour[i].X, y - s * contour[i].Y);
            yield return placed;
        }
    }

    // Staff spaces, Y up, from the glyph's anchor (its left edge, on the line the glyph names).
    private static readonly Dictionary<MusicGlyph, (double X, double Y)[][]> Outlines = new()
    {
        [MusicGlyph.NoteheadHalfOld] = BuildHalfOld(),
        [MusicGlyph.GClefOld] = BuildGClefOld(1, 1),
        // The change clef is the same pen drawing at the modern change clef's proportion of the
        // full one (clefs.G_change against clefs.G: 0.80 wide, 0.82 tall).
        [MusicGlyph.GClefChangeOld] = BuildGClefOld(0.80, 0.82),
        [MusicGlyph.FClefOld] = BuildFClefOld(),
        [MusicGlyph.FClefChangeOld] = BuildFClefChangeOld(),
    };

    // ---- the old half head (layout { headStyle old }; Calamo request #34, 2026-11-30) ----
    // The 1879 Schirmer print's white head: a thick, steeply tilted oval whose hole is only a thin
    // slit along its length. The oval fills the modern half head's box exactly, so the head stands
    // where noteheads.s1 stands and the stem meets it at the same anchors.

    /// <summary>The outer oval's tilt, degrees counter-clockwise (Emmentaler's s1 hole leans
    /// far less).</summary>
    private const double OuterTilt = 28;

    /// <summary>The slit's tilt — a little steeper than the oval's, as the engraver cut it.</summary>
    private const double SlitTilt = 38;

    /// <summary>The slit's half-length and half-width as fractions of the oval's semi-axes.</summary>
    private const double SlitLength = 0.6, SlitWidth = 0.15;

    private static (double X, double Y)[][] BuildHalfOld()
    {
        var box = Layout.GlyphMetrics.NoteheadHalf;
        double cx = (box.Left + box.Right) / 2, cy = (box.Bottom + box.Top) / 2;
        double w = (box.Right - box.Left) / 2, h = (box.Top - box.Bottom) / 2;
        // The semi-axes (a, b) of the oval turned by θ whose half-extents are (w, h):
        // w² = a²c² + b²s², h² = a²s² + b²c².
        double t = OuterTilt * Math.PI / 180, c2 = Math.Cos(t) * Math.Cos(t), s2 = Math.Sin(t) * Math.Sin(t);
        double det = c2 * c2 - s2 * s2;
        double a = Math.Sqrt((w * w * c2 - h * h * s2) / det);
        double b = Math.Sqrt((h * h * c2 - w * w * s2) / det);
        return
        [
            Ellipse(cx, cy, a, b, OuterTilt, reverse: false),
            Ellipse(cx, cy, a * SlitLength, b * SlitWidth, SlitTilt, reverse: true),
        ];
    }

    // ---- the old clefs (layout { clefStyle old }; Calamo request #34, 2026-11-30) ----
    // The same print's clefs, drawn as an engraver's pen would: one stroke each, thick where the
    // pen turns broad, with a ball where the stroke ends in one. The knots are (x, y, half-width)
    // in staff spaces, Y up, from the glyph's anchor on the line the clef names.

    /// <summary>The old G clef: the modern clef's figure, but the lower curl — the tail's ball
    /// below the staff — is smaller and sits higher, and the loop round the G line is rounder.
    /// <paramref name="sx"/>, <paramref name="sy"/> scale it (the change clef).</summary>
    private static (double X, double Y)[][] BuildGClefOld(double sx, double sy)
    {
        (double X, double Y, double W)[] spine =
        [
            // the inner end of the loop round the G line, out round it clockwise
            (1.19, -0.38, 0.12), (0.90, -0.04, 0.08), (1.04, 0.60, 0.06), (1.62, 0.88, 0.08),
            (2.18, 0.30, 0.17), (2.08, -0.62, 0.15), (1.35, -1.02, 0.08), (0.52, -0.72, 0.12),
            // up the thick left side and the diagonal to the flame
            (0.12, 0.28, 0.20), (0.42, 1.32, 0.20), (1.18, 2.30, 0.19), (1.74, 3.20, 0.20),
            (1.72, 4.10, 0.13), (1.45, 4.66, 0.05), (1.08, 4.22, 0.06), (0.93, 3.25, 0.06),
            // the thin stem down through it all
            (1.10, 2.05, 0.065), (1.37, 1.00, 0.065), (1.55, -0.10, 0.07), (1.63, -1.25, 0.07),
            // the small lower curl
            (1.52, -1.90, 0.075), (1.24, -2.20, 0.07), (1.00, -2.06, 0.08),
        ];
        var pen = Scale(spine, sx, sy);
        return
        [
            Stroke(pen),
            // the lower curl's ball, and a round end to the loop's inner end
            Ellipse(0.98 * sx, -1.80 * sy, 0.30 * sx, 0.30 * sy, 0, reverse: false),
            Ellipse(1.17 * sx, -0.40 * sy, 0.13 * sx, 0.13 * sy, 0, reverse: false),
        ];
    }

    /// <summary>The old F clef: the modern figure, its two dots closer together and nearer the
    /// body.</summary>
    private static (double X, double Y)[][] BuildFClefOld()
    {
        (double X, double Y, double W)[] spine =
        [
            (0.40, 0.28, 0.08), (0.72, 0.82, 0.10), (1.25, 0.98, 0.12), (1.74, 0.62, 0.19),
            (1.86, -0.12, 0.22), (1.62, -0.88, 0.16), (1.12, -1.52, 0.08), (0.36, -2.00, 0.02),
        ];
        return
        [
            Stroke(spine),
            Ellipse(0.38, 0.0, 0.33, 0.31, 0, reverse: false),
            Ellipse(2.28, 0.33, 0.15, 0.15, 0, reverse: false),
            Ellipse(2.28, -0.33, 0.15, 0.15, 0, reverse: false),
        ];
    }

    /// <summary>The old change F clef — the print's small clef mid-bar: narrow and tall, like a
    /// dagger, a slim hook with a thin tail, its two dots close together just right of it.</summary>
    private static (double X, double Y)[][] BuildFClefChangeOld()
    {
        (double X, double Y, double W)[] spine =
        [
            (0.34, 0.22, 0.06), (0.60, 0.62, 0.08), (0.95, 0.72, 0.09), (1.22, 0.42, 0.13),
            (1.25, -0.18, 0.15), (1.04, -0.84, 0.10), (0.66, -1.40, 0.05), (0.32, -1.68, 0.015),
        ];
        return
        [
            Stroke(spine),
            Ellipse(0.32, 0.0, 0.25, 0.24, 0, reverse: false),
            Ellipse(1.52, 0.21, 0.11, 0.11, 0, reverse: false),
            Ellipse(1.52, -0.21, 0.11, 0.11, 0, reverse: false),
        ];
    }

    private static (double X, double Y, double W)[] Scale((double X, double Y, double W)[] knots, double sx, double sy)
        => knots.Select(k => (k.X * sx, k.Y * sy, k.W * Math.Sqrt(sx * sy))).ToArray();

    /// <summary>
    /// A pen stroke as one closed contour: a Catmull-Rom centre line through the knots, widened by
    /// each knot's half-width (interpolated between), down its right side and back up its left —
    /// counter-clockwise with Y up. Written as cubics whose controls lie on the chord, at a step
    /// fine enough to read as a curve at any size the score draws.
    /// </summary>
    private static (double X, double Y)[] Stroke((double X, double Y, double W)[] knots)
    {
        const int steps = 16;
        var centre = new List<(double X, double Y, double W)>();
        for (int i = 0; i + 1 < knots.Length; i++)
        {
            var p0 = knots[Math.Max(i - 1, 0)];
            var p1 = knots[i];
            var p2 = knots[i + 1];
            var p3 = knots[Math.Min(i + 2, knots.Length - 1)];
            for (int s = 0; s < steps || (i + 2 == knots.Length && s == steps); s++)
            {
                double t = s / (double)steps, t2 = t * t, t3 = t2 * t;
                double Cr(double a, double b, double c, double d)
                    => 0.5 * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t2 + (-a + 3 * b - 3 * c + d) * t3);
                centre.Add((Cr(p0.X, p1.X, p2.X, p3.X), Cr(p0.Y, p1.Y, p2.Y, p3.Y), p1.W + (p2.W - p1.W) * t));
            }
        }
        int n = centre.Count;
        var right = new (double X, double Y)[n];
        var left = new (double X, double Y)[n];
        for (int i = 0; i < n; i++)
        {
            var a = centre[Math.Max(i - 1, 0)];
            var b = centre[Math.Min(i + 1, n - 1)];
            double tx = b.X - a.X, ty = b.Y - a.Y, len = Math.Sqrt(tx * tx + ty * ty);
            (tx, ty) = (tx / len, ty / len);
            var c = centre[i];
            right[i] = (c.X + ty * c.W, c.Y - tx * c.W);
            left[i] = (c.X - ty * c.W, c.Y + tx * c.W);
        }
        var ring = right.Concat(left.Reverse()).ToList();
        ring.Add(ring[0]);
        var points = new List<(double X, double Y)> { ring[0] };
        for (int i = 1; i < ring.Count; i++)
        {
            var (px, py) = ring[i - 1];
            var (qx, qy) = ring[i];
            points.Add((px + (qx - px) / 3, py + (qy - py) / 3));
            points.Add((px + 2 * (qx - px) / 3, py + 2 * (qy - py) / 3));
            points.Add((qx, qy));
        }
        return points.ToArray();
    }

    /// <summary>An ellipse as four cubic arcs: the start point and three points per arc.</summary>
    private static (double X, double Y)[] Ellipse(double cx, double cy, double a, double b, double tiltDegrees, bool reverse)
    {
        const double k = 0.5522847498;   // a quarter circle's control distance
        // The unit circle's quarter arcs, counter-clockwise from (1, 0).
        (double U, double V)[] unit =
        [
            (1, 0),
            (1, k), (k, 1), (0, 1),
            (-k, 1), (-1, k), (-1, 0),
            (-1, -k), (-k, -1), (0, -1),
            (k, -1), (1, -k), (1, 0),
        ];
        if (reverse)
            Array.Reverse(unit);
        double t = tiltDegrees * Math.PI / 180, cos = Math.Cos(t), sin = Math.Sin(t);
        var points = new (double X, double Y)[unit.Length];
        for (int i = 0; i < unit.Length; i++)
        {
            double u = a * unit[i].U, v = b * unit[i].V;
            points[i] = (cx + u * cos - v * sin, cy + u * sin + v * cos);
        }
        return points;
    }
}
