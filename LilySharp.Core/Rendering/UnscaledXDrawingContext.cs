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

namespace LilySharp.Core.Rendering;

/// <summary>
/// Pre-divides every horizontal coordinate by <c>scaleX</c> so that an
/// ENCLOSING uniform scale group leaves X positions unchanged: glyphs and
/// vertical geometry come out scaled (the group's transform), while X lands
/// exactly where the caller said.
/// </summary>
/// <remarks>
/// This is how an ossia/magnified staff stays aligned with the score's shared
/// spacing columns: in LilyPond one paper column per moment spans EVERY staff
/// and the spacing is solved score-wide, so a magnified staff's notes sit at
/// the same X as the full-size staff below — only the notation shrinks.
/// LILYPOND-REF: lily/paper-column.cc, lily/spacing-spanner.cc (score-wide
/// columns); ly/music-functions-init.ly magnifyStaff (fontSize + staff-space —
/// per-staff SIZE, not per-staff horizontal spacing).
/// </remarks>
internal sealed class UnscaledXDrawingContext : IDrawingContext
{
    private readonly IDrawingContext _inner;
    private readonly double _invScaleX;

    public UnscaledXDrawingContext(IDrawingContext inner, double scaleX)
    {
        _inner = inner;
        _invScaleX = 1.0 / scaleX;
    }

    private double X(double x) => x * _invScaleX;
    private (double X, double Y) P((double X, double Y) p) => (p.X * _invScaleX, p.Y);

    public void DrawLine(
        double x1, double y1, double x2, double y2,
        Color? stroke = null, double strokeWidth = 0.1,
        (double On, double Off)? dash = null,
        LineCap cap = LineCap.Butt)
        => _inner.DrawLine(X(x1), y1, X(x2), y2, stroke, strokeWidth, dash, cap);

    public void DrawRectangle(
        double x, double y, double width, double height,
        Color? fill = null, Color? stroke = null, double strokeWidth = 0)
        => _inner.DrawRectangle(X(x), y, width * _invScaleX, height, fill, stroke, strokeWidth);

    // The blot stays as given, like a circle's radius below.
    public void DrawRoundedBox(double x, double y, double width, double height,
        double blotDiameter, Color? fill = null)
        => _inner.DrawRoundedBox(X(x), y, width * _invScaleX, height, blotDiameter, fill);

    public void DrawFilledQuad((double X, double Y) p0, (double X, double Y) p1,
        (double X, double Y) p2, (double X, double Y) p3, Color fill)
        => _inner.DrawFilledQuad(P(p0), P(p1), P(p2), P(p3), fill);

    public void DrawEllipse(
        double cx, double cy, double rx, double ry,
        Color? fill = null, Color? stroke = null, double strokeWidth = 0)
        => _inner.DrawEllipse(X(cx), cy, rx * _invScaleX, ry, fill, stroke, strokeWidth);

    // A circle's RADIUS stays as given (the enclosing uniform scale shrinks it
    // like a glyph); only its centre X is position-compensated.
    public void DrawCircle(double cx, double cy, double r, Color? fill = null)
        => _inner.DrawCircle(X(cx), cy, r, fill);

    public void DrawClosedBezier(
        (double X, double Y) p0,
        (double X, double Y) c1,
        (double X, double Y) c2,
        (double X, double Y) p1,
        (double X, double Y) c2Back,
        (double X, double Y) c1Back,
        Color? fill = null,
        double strokeWidth = 0)
        => _inner.DrawClosedBezier(P(p0), P(c1), P(c2), P(p1), P(c2Back), P(c1Back), fill, strokeWidth);

    public void DrawBezier(
        (double X, double Y) p0, (double X, double Y) c1, (double X, double Y) c2,
        (double X, double Y) p1, Color? stroke = null, double strokeWidth = 0.1)
        => _inner.DrawBezier(P(p0), P(c1), P(c2), P(p1), stroke, strokeWidth);

    public void DrawGlyph(char glyph, double x, double y, double fontSize, Color? fill = null)
        => _inner.DrawGlyph(glyph, X(x), y, fontSize, fill);

    public void DrawGlyphTurned(char glyph, double x, double y, double fontSize, Color? fill = null)
        => _inner.DrawGlyphTurned(glyph, X(x), y, fontSize, fill);

    // Forwarded, NOT left to the interface defaults (DrawGlyph / nothing): the
    // interactive backend's tight notehead hit rect, the non-clickable accidental and
    // the barline hit rect must reach it from an ossia staff too — until session 395
    // this decorator dropped all three, so an ossia's preview had loose em-box click
    // targets and no clickable barlines. The hit rect is a POSITION plus a WIDTH along
    // X, both compensated; the ink width is a size the enclosing scale shrinks like the
    // glyph, so it passes through as DrawEllipse's ry does.
    public void DrawNotehead(char glyph, double x, double y, double fontSize, Color? fill,
        double inkWidth, double inkHeight)
        => _inner.DrawNotehead(glyph, X(x), y, fontSize, fill, inkWidth * _invScaleX, inkHeight);

    public void DrawAttachedGlyph(char glyph, double x, double y, double fontSize, Color? fill = null)
        => _inner.DrawAttachedGlyph(glyph, X(x), y, fontSize, fill);

    public void DrawHitRect(double x, double y, double width, double height)
        => _inner.DrawHitRect(X(x), y, width * _invScaleX, height);

    public void DrawBarBox(int barNumber, double x, double y, double width, double height, int measureIndex = -1, string? section = null, string? played = null)
        => _inner.DrawBarBox(barNumber, X(x), y, width * _invScaleX, height, measureIndex, section, played);

    public void DrawBarStaffBox(int sourcePosition, int from, int to, double x, double y, double width, double height, bool row = false)
        => _inner.DrawBarStaffBox(sourcePosition, from, to, X(x), y, width * _invScaleX, height, row);

    public void DrawText(
        string text, double x, double y, double fontSize,
        TextRole role, FontStyle style = FontStyle.Regular,
        TextAnchor anchor = TextAnchor.Start, Color? fill = null,
        VerticalAnchor verticalAnchor = VerticalAnchor.Baseline)
        => _inner.DrawText(text, X(x), y, fontSize, role, style, anchor, fill, verticalAnchor);

    public IDisposable Source(int sourcePosition) => _inner.Source(sourcePosition);

    // Forwarded so the data-alt aliases reach the interactive backend (the default
    // drops them and calls Source(int)).
    public IDisposable Source(int sourcePosition, System.Collections.Generic.IReadOnlyList<int> aliases)
        => _inner.Source(sourcePosition, aliases);

    // Forwarded, NOT left to the interface default (a no-op), or no data-todo is written.
    public IDisposable Todo(string key) => _inner.Todo(key);

    // Forwarded like Todo: the default answers false, and a decorated backend would
    // otherwise never draw the preview's @todo marks.
    public bool DrawsEditorMarks => _inner.DrawsEditorMarks;

    // Forwarded like Todo: the interface default is a no-op, so a decorated backend would
    // otherwise never hear what a primitive is or which staff it is on (lysc boxes).
    public IDisposable Kind(string kind) => _inner.Kind(kind);

    public IDisposable Staff(int staffIndex) => _inner.Staff(staffIndex);

    // Forwarded, NOT left to the interface default (which is a no-op): this decorator
    // compensates X only, and the music face has to reach the real backend.
    public IDisposable MusicFace(int rounded) => _inner.MusicFace(rounded);

    // A nested group's X translation is a POSITION and gets the same
    // compensation; its own scale factors pass through untouched.
    public IDisposable BeginGroup(DrawingTransform transform)
        => _inner.BeginGroup(transform with { TranslateX = X(transform.TranslateX) });

    public IDisposable BeginLabeledGroup(string label) => _inner.BeginLabeledGroup(label);
}
