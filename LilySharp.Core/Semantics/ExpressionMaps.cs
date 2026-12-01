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

using System.Globalization;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>An expression map read (<see cref="ExpressionMaps.Read"/>): the sound it is for, how the dynamics are played, and the
/// keyswitch (a MIDI note number) each playing technique is called up by.</summary>
/// <param name="Target">What it is for, as written: <c>"HALion Sonic/Solo Violin"</c> (one sound) or <c>"HALion Sonic"</c> (all
/// of an instrument's).</param>
/// <param name="Dynamics"><c>velocity</c> (the default: the notes' velocities alone) or <c>cc N</c> — the dynamics as a curve on
/// that controller (CC1 and CC11 are the usual ones), the velocities kept.</param>
/// <param name="Keys">Each technique's keyswitch, by its name (<see cref="ExpressionMaps.Techniques"/>), in the order written.</param>
public sealed record ExpressionMap(string Target, string Dynamics, IReadOnlyList<KeyValuePair<string, int>> Keys);

/// <summary>
/// The <c>expression "TARGET" { … }</c> blocks (owner's decisions 2026-12-01; Suonatore docs/expression-design.md): what a VST3
/// sound does with the score's marks. Rows: <c>dynamics velocity</c> | <c>dynamics cc N</c>, and <c>TECHNIQUE key N</c> — a
/// technique a note can carry (<see cref="Techniques"/>), its keyswitch a MIDI note number (0–127: no C3/C4 naming to mix up).
/// Lily# reads and checks them and hands each part the one for its <c>sound</c> (<see cref="For"/>); Suonatore plays them.
/// </summary>
public static class ExpressionMaps
{
    /// <summary>The word that opens an expression map.</summary>
    public const string Keyword = "expression";

    /// <summary>The technique of a note no other technique is written on.</summary>
    public const string Natural = "natural";
    /// <summary>The technique of a note under a slur.</summary>
    public const string Legato = "legato";
    /// <summary>The technique of a tremolo note (<c>c2:32</c>).</summary>
    public const string Tremolo = "tremolo";

    /// <summary>The techniques a row can name: <c>natural</c>, <c>legato</c>, <c>tremolo</c>, and each articulation's canonical name
    /// (<see cref="ArticulationRegistry"/>: staccato, accent, …). pizz., arco and the like come later (owner, 2026-12-01).</summary>
    public static IReadOnlyList<string> Techniques { get; } =
        [Natural, Legato, Tremolo, .. ArticulationRegistry.Names.GroupBy(ArticulationRegistry.Resolve).Select(g => g.First())];

    /// <summary>An articulation's name as a technique: the canonical one of its kind (<c>@harmonic</c> is <c>flageolet</c>).</summary>
    public static string? TechniqueOf(ArticulationType type) => type == ArticulationType.None ? null : CanonicalByType.GetValueOrDefault(type);

    private static readonly Dictionary<ArticulationType, string> CanonicalByType =
        ArticulationRegistry.Names.GroupBy(ArticulationRegistry.Resolve).ToDictionary(g => g.Key, g => g.First());

    /// <summary>One thing wrong in a block, where it stands.</summary>
    public readonly record struct Problem(TextSpan Span, string Code, string Message);

    /// <summary>The map a block writes (null with no target), and what is wrong in it.</summary>
    public static ExpressionMap? Read(ExpressionDeclarationSyntax decl, out List<Problem> problems)
    {
        problems = [];
        var words = decl.Words;
        string dynamics = "velocity";
        var keys = new List<KeyValuePair<string, int>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < words.Count; i++)
        {
            var w = words[i];
            if (w.Text == "dynamics")
            {
                if (i + 1 < words.Count && words[i + 1].Text == "velocity")
                {
                    dynamics = "velocity";
                    i++;
                }
                else if (i + 2 < words.Count && words[i + 1].Text == "cc" && Number(words[i + 2].Text) is int cc && cc is >= 0 and <= 127)
                {
                    dynamics = "cc " + cc.ToString(CultureInfo.InvariantCulture);
                    i += 2;
                }
                else
                {
                    problems.Add(new(w.Span, DiagnosticCodes.ExpressionRowBadWord,
                        "'dynamics' is followed by how they are played: dynamics cc 11 (a controller, 0-127) or dynamics velocity."));
                    i += i + 1 < words.Count && words[i + 1].Text == "cc" ? 2 : 1;
                }
                if (!seen.Add("dynamics"))
                    problems.Add(new(w.Span, DiagnosticCodes.ExpressionRowTwice, "The dynamics are written twice in this map; the last one is read."));
                continue;
            }
            // An articulation by any of its names (@harmonic is the flageolet), kept by its canonical one.
            string? technique = Techniques.Contains(w.Text) ? w.Text : TechniqueOf(ArticulationRegistry.Resolve(w.Text));
            if (technique != null)
            {
                if (i + 2 < words.Count && words[i + 1].Text == "key" && Number(words[i + 2].Text) is int key && key is >= 0 and <= 127)
                {
                    keys.RemoveAll(k => k.Key == technique);
                    keys.Add(new(technique, key));
                    if (!seen.Add(technique))
                        problems.Add(new(w.Span, DiagnosticCodes.ExpressionRowTwice, $"'{w.Text}' is written twice in this map; the last one is read."));
                    i += 2;
                }
                else
                {
                    problems.Add(new(w.Span, DiagnosticCodes.ExpressionRowBadWord,
                        $"'{w.Text}' is followed by its keyswitch, a MIDI note number: {w.Text} key 26 (0-127)."));
                    if (i + 1 < words.Count && words[i + 1].Text == "key")
                        i += i + 2 < words.Count && Number(words[i + 2].Text) != null ? 2 : 1;
                }
                continue;
            }
            problems.Add(new(w.Span, DiagnosticCodes.ExpressionRowBadWord,
                $"'{w.Text}' is no row of an expression map: dynamics cc 11, or a technique and its keyswitch - "
                + "natural key 24, legato key 25, staccato key 26, tremolo key 29 (the techniques: natural, legato, tremolo and the articulations)."));
        }
        return decl.Target is { } target ? new ExpressionMap(target, dynamics, keys) : null;
    }

    private static int? Number(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>The file's maps, in the order they stand (a book's own before those its <c>using</c>s bring: they are appended).</summary>
    public static IReadOnlyList<ExpressionMap> Of(SyntaxNode root)
    {
        var maps = new List<ExpressionMap>();
        foreach (var decl in root.ChildNodes().OfType<ExpressionDeclarationSyntax>())
            if (Read(decl, out _) is { } map)
                maps.Add(map);
        return maps;
    }

    /// <summary>The map for a part whose <c>sound</c> is <paramref name="sound"/> (<c>"PLUGIN/SOUND"</c>): one written for that
    /// sound before one for its instrument alone (<c>"PLUGIN"</c>); of two for the same, the first (the book's own wins over a
    /// <c>using</c>'s). Null with no sound or no map for it. Names are matched as written, case and all.</summary>
    public static ExpressionMap? For(IReadOnlyList<ExpressionMap> maps, string? sound)
    {
        if (string.IsNullOrEmpty(sound))
            return null;
        int slash = sound.IndexOf('/');
        string plugin = slash < 0 ? sound : sound[..slash];
        return maps.FirstOrDefault(m => m.Target == sound) ?? maps.FirstOrDefault(m => m.Target == plugin);
    }
}
