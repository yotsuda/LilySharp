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

namespace LilySharp.Core.Semantics;

/// <summary>
/// The playing techniques a score writes as words — <c>@pizz … @arco</c>, <c>@conSord … @senzaSord</c> (owner's decision
/// 2026-12-01, option C: Lily#'s own vocabulary, after Dorico's; Suonatore docs/expression-design.md §5.5). Each prints its
/// word above the staff, as <c>@text("pizz.").up</c> does, and holds from its note on until another of its line or the one that
/// ends the line (<c>@arco</c> ends pizz., col legno, sul pont., sul tasto and flautando; <c>@ordinario</c> (printed "ord.") ends those and the
/// flutter-tongue; <c>@senzaSord</c> the mute). An expression map plays them; a technique no word here names is written
/// <c>@tech("…")</c>, which prints nothing (<see cref="TechName"/>).
/// </summary>
public static class PlayingTechniques
{
    /// <summary>A technique word: what it prints, the line it is on, whether it ENDS the line (back to the natural playing), and
    /// the names an expression map may call it by (Dorico's and Cubase 15's <c>pt.</c> id first, then the words libraries use).</summary>
    public sealed record Technique(string Name, string Printed, string Line, bool Ends, IReadOnlyList<string> MapNames);

    /// <summary>The line of the bow (or the plucking hand): pizz., col legno, sul pont., sul tasto, flautando.</summary>
    public const string BowLine = "bow";
    /// <summary>The line of the mute.</summary>
    public const string MuteLine = "mute";
    /// <summary>The line of the tone of a wind (flutter-tongue).</summary>
    public const string ToneLine = "tone";

    private static readonly Technique[] Table =
    [
        new("pizz", "pizz.", BowLine, false, ["pt.pizzicato", "pizzicato", "pizz"]),
        new("colLegno", "col legno", BowLine, false, ["pt.colLegno", "col legno", "legno"]),
        new("sulPont", "sul pont.", BowLine, false, ["pt.sulPonticello", "sul ponticello", "sul pont", "ponticello"]),
        new("sulTasto", "sul tasto", BowLine, false, ["pt.sulTasto", "sul tasto", "tasto"]),
        new("flautando", "flautando", BowLine, false, ["pt.flautando", "flautando", "flaut"]),
        new("arco", "arco", BowLine, true, ["pt.arco", "arco"]),
        new("conSord", "con sord.", MuteLine, false, ["pt.conSordino", "con sordino", "con sord", "sordino", "mute"]),
        new("senzaSord", "senza sord.", MuteLine, true, ["pt.senzaSordino", "senza sordino", "senza sord"]),
        new("flz", "flz.", ToneLine, false, ["pt.flutterTongue", "flutter", "flz"]),
        new("ordinario", "ord.", "", true, ["pt.ordinario", "ordinario", "ord"]),
    ];

    private static readonly Dictionary<string, Technique> ByName = Table.ToDictionary(t => t.Name, StringComparer.Ordinal);

    /// <summary>Every technique word, as written after the <c>@</c>.</summary>
    public static IReadOnlyCollection<string> Names => ByName.Keys;

    /// <summary>The technique a word names, or null.</summary>
    public static Technique? Of(string name) => ByName.GetValueOrDefault(name);

    /// <summary>What a technique word prints (<c>pizz</c> → "pizz."), or null when the name is none.</summary>
    public static string? Printed(string name) => Of(name)?.Printed;

    /// <summary>The lines an ending word ends: <c>@arco</c> the bow's, <c>@senzaSord</c> the mute's, <c>@ordinario</c> the bow's and
    /// the tone's.</summary>
    public static IReadOnlyList<string> LinesEndedBy(Technique t) =>
        !t.Ends ? [] : t.Line.Length > 0 ? [t.Line] : [BowLine, ToneLine];

    /// <summary>The annotation of a technique a library names and no word here does: <c>@tech("Leg Agile")</c> — played by an
    /// expression map, printed nowhere — held until another <c>@tech</c> or <c>@!tech</c>.</summary>
    public const string TechName = "tech";
}
