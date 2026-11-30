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
/// How the ends of a stroked line are shaped.
/// </summary>
public enum LineCap
{
    /// <summary>Squared off exactly at the endpoint (SVG default).</summary>
    Butt,
    /// <summary>Rounded end of radius = half the stroke width.</summary>
    Round,
}

/// <summary>
/// Backend-agnostic drawing surface for music notation. All coordinates,
/// thicknesses, and font sizes are expressed in <em>staff-spaces</em>
/// (the same unit Lily#'s layout engine uses). The implementation is
/// responsible for converting to its native output unit (SVG user units,
/// PDF points, etc.) at emit time.
/// </summary>
/// <remarks>
/// ⚠️ THIS TYPE CARRIES TWO Y FRAMES, and which one you are in depends on where you sit
/// relative to <see cref="YFlipDrawingContext"/>:
/// <list type="bullet">
/// <item><b>Before the flip</b> — everything the renderer draws through the context
/// <c>SharedRenderer</c> hands out (SharedRenderer.cs:99 wraps each page) is in <b>page
/// Y-up</b>: origin at the page's BOTTOM-left, Y growing upward, the frame the layout
/// engine works in.</item>
/// <item><b>After the flip</b> — what <c>YFlipDrawingContext</c> passes to the backend
/// (SVG, PDF, Skia) is <b>device Y-down</b>: origin top-left, Y growing downward, which is
/// what both SVG and PDF page coordinates want.</item>
/// </list>
/// One type spanning two frames is a sign-error smell, and it is deliberate rather than
/// accidental: the flip exists in exactly ONE place so that no other code has to know
/// about it (docs/COORDINATE_AUDIT.md §3.G, §4.4). An implementor of this interface is a
/// BACKEND and therefore lives after the flip; a caller of it is a renderer and lives
/// before it. Anything that both implements and calls — a decorator like
/// <c>UnscaledXDrawingContext</c> — stays in whichever frame it was handed and must not
/// convert.
///
/// X is unaffected: origin at the left edge, growing rightward, in both frames.
///
/// Color parameters accept <c>null</c> to mean "use renderer default"
/// (typically opaque black for fills, transparent for strokes).
/// </remarks>
public interface IDrawingContext
{
    /// <summary>Draws a straight (optionally dashed) line between two points.</summary>
    void DrawLine(
        double x1, double y1, double x2, double y2,
        Color? stroke = null, double strokeWidth = 0.1,
        (double On, double Off)? dash = null,
        LineCap cap = LineCap.Butt);

    /// <summary>Draws an axis-aligned rectangle with optional fill and stroke.</summary>
    void DrawRectangle(
        double x, double y, double width, double height,
        Color? fill = null, Color? stroke = null, double strokeWidth = 0);

    /// <summary>
    /// Fills an axis-aligned box whose corners are rounded with a radius of half
    /// <paramref name="blotDiameter"/> — LilyPond's <c>round_filled_box</c>, the shape of a
    /// lyric hyphen's dash and an extender. The blot never exceeds the box's width or height
    /// (lily/lookup.cc:152-157), so a box thinner than its blot is a capsule.
    /// LILYPOND-REF: scm/output-svg.scm:574-590 round-filled-box — a rect with ry = blot / 2.
    /// The default draws the square box, for a recorder that only wants "there is ink here";
    /// every backend and decorator overrides it.
    /// </summary>
    void DrawRoundedBox(
        double x, double y, double width, double height, double blotDiameter,
        Color? fill = null)
        => DrawRectangle(x, y, width, height, fill ?? Color.Black);

    /// <summary>The corner radius <see cref="DrawRoundedBox"/> draws: half the blot, the
    /// blot clamped to the box's width and height first.
    /// LILYPOND-REF: lily/lookup.cc:152-157 Lookup::round_filled_box.</summary>
    static double RoundedBoxRadius(double width, double height, double blotDiameter)
        => Math.Max(0, Math.Min(blotDiameter, Math.Min(width, height))) / 2;

    /// <summary>Fills the quadrilateral p0→p1→p2→p3 (four straight edges). Used for a
    /// beam, whose ends are VERTICAL even when the body slopes — a plain thick line
    /// would cap its ends perpendicular to the slope and leave triangles past the
    /// stems. LILYPOND-REF: lily/lookup.cc Lookup::beam.</summary>
    void DrawFilledQuad(
        (double X, double Y) p0, (double X, double Y) p1,
        (double X, double Y) p2, (double X, double Y) p3,
        Color fill);

    /// <summary>Draws an axis-aligned ellipse with optional fill and stroke.</summary>
    void DrawEllipse(
        double cx, double cy, double rx, double ry,
        Color? fill = null, Color? stroke = null, double strokeWidth = 0);

    /// <summary>Draws a filled circle of the given radius.</summary>
    void DrawCircle(
        double cx, double cy, double r,
        Color? fill = null);

    /// <summary>
    /// Closed cubic Bézier path (used for ties and slurs). The path goes
    /// outward from <paramref name="p0"/> through control points
    /// <paramref name="c1"/>, <paramref name="c2"/> to <paramref name="p1"/>,
    /// then back through <paramref name="c2Back"/>, <paramref name="c1Back"/>
    /// to close.
    /// </summary>
    /// <param name="strokeWidth">When &gt; 0, the filled path is also stroked with a
    /// ROUND cap/join pen of this width in the fill colour — LilyPond strokes its
    /// slur/tie stencil this way so the tapered ends read as rounded, not sharp
    /// points.</param>
    void DrawClosedBezier(
        (double X, double Y) p0,
        (double X, double Y) c1,
        (double X, double Y) c2,
        (double X, double Y) p1,
        (double X, double Y) c2Back,
        (double X, double Y) c1Back,
        Color? fill = null,
        double strokeWidth = 0);

    /// <summary>
    /// Open cubic Bézier from <paramref name="p0"/> through control points
    /// <paramref name="c1"/>, <paramref name="c2"/> to <paramref name="p1"/>, STROKED with a
    /// round-cap, round-join pen of <paramref name="strokeWidth"/> and not filled — LilyPond's
    /// <c>path</c> stencil command (a fall's <c>rcurveto</c>), whose cap and join styles are
    /// round unless told otherwise.
    /// LILYPOND-REF: scm/output-svg.scm:537-554 path — line-cap-styles and line-join-styles, round by default.
    /// The default walks the curve as eight round-capped <see cref="DrawLine"/> segments, for
    /// a recorder that only wants "there is ink here"; every backend and decorator overrides
    /// it with the curve itself.
    /// </summary>
    void DrawBezier(
        (double X, double Y) p0,
        (double X, double Y) c1,
        (double X, double Y) c2,
        (double X, double Y) p1,
        Color? stroke = null,
        double strokeWidth = 0.1)
    {
        const int segments = 8;
        var (px, py) = p0;
        for (int s = 1; s <= segments; s++)
        {
            double t = s / (double)segments, u = 1 - t;
            double b0 = u * u * u, b1 = 3 * u * u * t, b2 = 3 * u * t * t, b3 = t * t * t;
            double nx = b0 * p0.X + b1 * c1.X + b2 * c2.X + b3 * p1.X;
            double ny = b0 * p0.Y + b1 * c1.Y + b2 * c2.Y + b3 * p1.Y;
            DrawLine(px, py, nx, ny, stroke, strokeWidth, cap: LineCap.Round);
            (px, py) = (nx, ny);
        }
    }

    /// <summary>
    /// Draws a music-font glyph at the given baseline anchor.
    /// </summary>
    /// <param name="glyph">The character the score's music font draws the glyph with —
    /// <c>MusicFont.Current.Codepoint(MusicGlyph.GClef)</c>; for Emmentaler that is today's
    /// private-use slot (or ASCII for its fetaText digits and dynamic letters), not a SMuFL
    /// code point.</param>
    /// <param name="x">X position of the glyph anchor (staff-spaces).</param>
    /// <param name="y">Y position of the glyph anchor (staff-spaces).</param>
    /// <param name="fontSize">Font size in staff-spaces (typically 4.0).</param>
    /// <param name="fill">Glyph color; null uses the renderer default (opaque black).</param>
    void DrawGlyph(
        char glyph, double x, double y, double fontSize,
        Color? fill = null);

    /// <summary>
    /// Draws a music-font glyph TURNED a quarter turn counter-clockwise about its anchor, as
    /// seen on the page (whichever Y frame the caller is in).
    /// </summary>
    /// <remarks>
    /// For a glyph its font designs lying down: SMuFL's arpeggio wiggle
    /// (<c>wiggleArpeggiatoUp</c>) runs left to right with its arrow at the right end and is
    /// stood up to draw a vertical arpeggio (Emmentaler's <c>scripts.arpeggio</c> is designed
    /// standing). The default draws it untouched, which only a recorder that wants "there is
    /// ink here" may keep; every backend and decorator overrides it.
    /// </remarks>
    void DrawGlyphTurned(
        char glyph, double x, double y, double fontSize,
        Color? fill = null)
        => DrawGlyph(glyph, x, y, fontSize, fill);

    /// <summary>
    /// Draws a notehead glyph and, in interactive SVG output, a tight
    /// transparent click target the exact size of the notehead ink
    /// (<paramref name="inkWidth"/> × <paramref name="inkHeight"/> staff-spaces,
    /// centred vertically on <paramref name="y"/>) so only the head — not the
    /// whole glyph em-box — is clickable. The default (used by static SVG,
    /// PDF and PNG backends) just draws the glyph like <see cref="DrawGlyph"/>.
    /// </summary>
    void DrawNotehead(
        char glyph, double x, double y, double fontSize, Color? fill,
        double inkWidth, double inkHeight)
        => DrawGlyph(glyph, x, y, fontSize, fill);

    /// <summary>
    /// Draws a music glyph that is ATTACHED to a note and shares its
    /// <c>data-pos</c> — an accidental or its parentheses. In interactive SVG the
    /// glyph stays highlightable (keeps its data-pos) but is NOT clickable, so a
    /// note's only click target is its notehead hit rect (see
    /// <see cref="DrawNotehead"/>), not the accidental's loose glyph box. The
    /// default (static SVG, PDF, PNG) just draws the glyph like
    /// <see cref="DrawGlyph"/>.
    /// </summary>
    void DrawAttachedGlyph(
        char glyph, double x, double y, double fontSize, Color? fill = null)
        => DrawGlyph(glyph, x, y, fontSize, fill);

    /// <summary>Draws plain (non-music) text such as titles, dynamics, lyrics.</summary>
    /// <param name="text">The string to draw.</param>
    /// <param name="x">Anchor X in staff-spaces.</param>
    /// <param name="y">Baseline (or <paramref name="verticalAnchor"/>) Y in staff-spaces.</param>
    /// <param name="fontSize">Font size in staff-spaces.</param>
    /// <param name="role">WHAT this string is — a title, a lyric, a fret number. The
    /// backend turns it into a face through the score's
    /// <see cref="TextFontPlan"/>.</param>
    /// <param name="style">Weight and slant, which the engraving decides and a
    /// <c>font</c> directive does not.</param>
    /// <param name="anchor">Horizontal alignment about <paramref name="x"/>.</param>
    /// <param name="fill">Ink colour; null is the renderer default.</param>
    /// <param name="verticalAnchor">Vertical alignment about <paramref name="y"/>.</param>
    /// <remarks>
    /// ⚠️ A ROLE, NOT A FAMILY — changed 2026-08-18. Every caller but one passed the
    /// literal <c>"serif"</c>, so the page could say which of two bundled faces it wanted
    /// and could not say what the string WAS; a <c>fonts { }</c> directive that gives
    /// lyrics one face and chord symbols another had nothing to bind to, and a decorator
    /// that rewrote families after the fact could not tell a fret number from a title
    /// (it restyled both). The face is now decided in one place —
    /// <see cref="TextFontPlan.Resolve"/> — and this parameter is the question it answers.
    /// </remarks>
    void DrawText(
        string text, double x, double y, double fontSize,
        TextRole role, FontStyle style = FontStyle.Regular,
        TextAnchor anchor = TextAnchor.Start, Color? fill = null,
        VerticalAnchor verticalAnchor = VerticalAnchor.Baseline);

    /// <summary>
    /// Tags subsequent draw operations (until <see cref="IDisposable.Dispose"/>)
    /// with a source-text position for click-to-source mapping. SVG backends
    /// emit <c>data-pos</c> attributes; backends that don't support metadata
    /// may ignore the call.
    /// </summary>
    IDisposable Source(int sourcePosition);

    /// <summary>
    /// Like <see cref="Source(int)"/>, but the emitted elements ALSO carry the given
    /// alias offsets (interactive SVG: a <c>data-alt</c> list), so a caret on any of them
    /// highlights the element too — used where one drawn barline collapses several written
    /// ones (a phrase <c>:|</c> plus the section <c>|</c>/<c>:|:</c> that confirms it).
    /// The primary stays the click target. Non-interactive backends ignore the aliases.
    /// </summary>
    IDisposable Source(int sourcePosition, System.Collections.Generic.IReadOnlyList<int> aliases)
        => Source(sourcePosition);

    /// <summary>
    /// Tags subsequent draw operations (until <see cref="IDisposable.Dispose"/>) as the
    /// glyphs of an item marked <c>@todo</c>, <paramref name="key"/> being its key (<c>""</c>
    /// when it names none). SVG backends emit <c>data-todo</c>, which the preview colours and a
    /// tool finds the mark by; it draws nothing, so the default ignores it.
    /// </summary>
    IDisposable Todo(string key) => NullScope.Instance;

    /// <summary>
    /// Whether this backend shows the EDITOR'S marks — the preview's red ink over the page
    /// (the ring around a <c>@todo</c> head, the memo's callout; <c>SharedRenderer.DrawTodoMarks</c>).
    /// True for the interactive SVG alone; every export answers false, so nothing of them
    /// reaches a page. The default answers false; a decorating backend forwards it like
    /// <see cref="Todo"/>.
    /// </summary>
    bool DrawsEditorMarks => false;

    /// <summary>
    /// Names WHAT subsequent draw operations (until <see cref="IDisposable.Dispose"/>) are — a
    /// stem, a staff line, a tie — where the primitive cannot say it (a line is a line). Read
    /// by <c>lysc boxes</c> (BoxesDrawingContext: one box per symbol, by kind, for an OMR
    /// reader's training truth — LilySharp-Omr proposal of 2026-10-02, P5); a glyph's kind
    /// comes from the glyph and a text's from its <see cref="TextRole"/>, so those need no
    /// scope. It draws nothing, so the default ignores it.
    /// </summary>
    IDisposable Kind(string kind) => NullScope.Instance;

    /// <summary>
    /// Tags subsequent draw operations (until <see cref="IDisposable.Dispose"/>) with the
    /// staff they belong to — the score's <c>EnumerateStaves</c> index. Read by
    /// <c>lysc boxes</c> like <see cref="Kind"/>; the default ignores it.
    /// </summary>
    IDisposable Staff(int staffIndex) => NullScope.Instance;

    /// <summary>
    /// Draws subsequent MUSIC glyphs (until <see cref="IDisposable.Dispose"/>) from another
    /// Emmentaler DESIGN — <paramref name="rounded"/> is the size in the file name, 20 being
    /// the score's own. Text is unaffected.
    /// </summary>
    /// <remarks>
    /// Emmentaler is optically sized: a grace is not the 20 design drawn small, it is the 14
    /// design drawn at <c>magstep(-3)</c>, and its outlines differ (a head's right edge is
    /// 1.298161 of its own staff spaces against the 20's 1.304200). The glyph's FONT SIZE
    /// does not change with the face — every design's em is four of ITS OWN staff spaces, so
    /// the caller passes the same <c>fontSize</c> it already computed and only the file
    /// changes.
    /// <para>
    /// ⚠️ ONE DECISION, TWO READERS: the design opened here must be the one the LAYOUT
    /// measured with (<c>GlyphMetrics.AtFontSize</c> of the same font-size), or the box a
    /// column reserved stops being the box the glyph fills.
    /// </para>
    /// The default ignores the scope: a backend that has only the 20 face keeps drawing from
    /// it, which is what every caller got before this existed.
    /// </remarks>
    IDisposable MusicFace(int rounded) => NullScope.Instance;

    /// <summary>
    /// In interactive SVG, draws a transparent click target over the given
    /// rectangle, carrying the current <see cref="Source(int)"/> position — used to
    /// give thin ink (a barline) a comfortably clickable area. Static backends
    /// (exported SVG, PDF, PNG) draw nothing.
    /// </summary>
    void DrawHitRect(double x, double y, double width, double height) { }

    /// <summary>
    /// In interactive SVG, an invisible box over one bar of one system — from the bar's start
    /// to its end, from the system's top staff line to its bottom one — carrying the bar
    /// number the page prints (<c>data-bar</c>). A viewer finds a bar's place on the page by
    /// it (LilySharp-Omr proposal C2: the scan and the page side by side, bar by bar). Draws
    /// nothing; static backends emit nothing. <paramref name="section"/> is the label the bar
    /// opens, if any; <paramref name="played"/> the section the bar is played in (every bar of a
    /// score playing two or more sections).
    /// </summary>
    void DrawBarBox(int barNumber, double x, double y, double width, double height, int measureIndex = -1, string? section = null, string? played = null) { }

    /// <summary>
    /// In interactive SVG, an invisible box over one bar of one staff — the bar's X range, the
    /// staff's top line to its bottom one — carrying where that bar is written
    /// (<c>data-start</c>, the offset of its first note, rest or chord) and the stretch of text it
    /// is written in (<c>data-span</c>, <paramref name="from"/> and <paramref name="to"/>). A click
    /// on the bar in the preview takes the editor there; the editor's caret in the span lights the
    /// bar. Draws nothing; static backends emit nothing. <paramref name="row"/> marks a chords or
    /// lyrics ROW's box (<c>data-row</c>, round its symbols' ink): the playing bar is lit on the
    /// staves' boxes alone (owner's request 2026-11-16).
    /// </summary>
    void DrawBarStaffBox(int sourcePosition, int from, int to, double x, double y, double width, double height, bool row = false) { }

    /// <summary>
    /// Begins a transformed group scope. Subsequent draw operations have the
    /// transform applied (in document order, after any enclosing groups).
    /// Dispose the returned token to end the scope.
    /// </summary>
    IDisposable BeginGroup(DrawingTransform transform);

    /// <summary>
    /// Begins a LABELED group — no transform, a name a viewer can find the group by
    /// (<c>&lt;g class="system"&gt;</c> in SVG). Interactive SVG only; every other
    /// backend, and static SVG export, ignores it so their output is unchanged.
    /// Dispose the returned token to end the scope.
    /// </summary>
    /// <remarks>
    /// What it is for: the VS Code preview replaces the score on every keystroke, and
    /// re-parsing, laying out and painting the WHOLE page costs it more than the render
    /// did (measured 2026-09-04: a five-page song was half a second of the editor's
    /// own thread per keystroke). With each system and each page's overlay block in a
    /// group of its own, the preview swaps only the group the edit changed.
    /// </remarks>
    IDisposable BeginLabeledGroup(string label) => NullScope.Instance;
}
