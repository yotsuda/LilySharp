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

using System.Collections.Generic;
using System.Linq;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Semantics;

/// <summary>
/// Warns when a note rendered on a tab staff falls outside the instrument's
/// playable range. A note below the lowest open string is silently clamped to
/// fret 0 (shown as a wrong open string), which otherwise hides the most common
/// authoring slip — a section whose relative octave reset landed an octave too low.
/// </summary>
/// <remarks>
/// Like <see cref="TabTieStringValidator"/>, this runs the collector (the same
/// multi-staff path the renderer uses, so the range check matches what is drawn)
/// and reads back the out-of-range notes it recorded as a side effect.
/// </remarks>
internal sealed class TabRangeValidator : ISemanticValidator
{
    private readonly DiagnosticBag _diagnostics = new();

    public IReadOnlyList<Diagnostic> Diagnostics => _diagnostics.ToList();

    public void Validate(SyntaxTree tree)
    {
        var seen = new HashSet<int>();
        var seenStrings = new HashSet<(int, int, int)>();
        var seenOneString = new HashSet<(int, int)>();
        var seenSlides = new HashSet<int>();
        var seenNoString = new HashSet<(int, int)>();
        var advised = new HashSet<int>();
        foreach (var spec in RenderSpecParser.FindAll(tree).Where(s => s.HasTab))
        {
            IReadOnlyList<TabRangeWarning> warnings;
            IReadOnlyList<TabStringUnplayableWarning> stringWarnings;
            IReadOnlyList<TabChordOneStringWarning> oneStringWarnings;
            IReadOnlyList<TabSlideAcrossStringsWarning> slideWarnings;
            IReadOnlyList<TabNoStringWarning> noStringWarnings;
            IReadOnlyList<TabFit> fits;
            try
            {
                var collector = new MeasureCollector();
                collector.CollectMultiStaff(tree, spec);
                warnings = collector.TabRangeWarnings;
                stringWarnings = collector.TabStringWarnings;
                oneStringWarnings = collector.TabChordOneStringWarnings;
                slideWarnings = collector.TabSlideWarnings;
                noStringWarnings = collector.TabNoStringWarnings;
                fits = collector.TabFits;
            }
            catch
            {
                // A malformed score surfaces its real error elsewhere; add nothing.
                continue;
            }

            foreach (var w in warnings)
            {
                if (!seen.Add(w.SourcePosition)) continue; // one note, one warning
                _diagnostics.Warning(new TextSpan(w.SourcePosition, 1),
                    DiagnosticCodes.TabOutOfRange,
                    // Under a capo the lowest note is the capo's, not the open string's (found
                    // 2026-11-13: an open low E under `capo 2` printed fret 0, behind the capo).
                    w.BelowRange && w.Capo > 0
                        ? $"{LilySharp.Core.Midi.PartRanges.SpelledFromPitch(w.Midi)} cannot be played with the capo on fret {w.Capo}: " +
                          "it is below the capo on every string, and was omitted from the tab " +
                          "(it shows only on the notation staff) - the notes are written as they sound"
                    : w.BelowRange
                        ? "note is below the tab's lowest string and was omitted from the tab " +
                          "(it shows only on the notation staff) — likely an octave too low"
                        : "note is above the tab's range (no fret 0-24 on any string) and was omitted from the tab " +
                          "(it shows only on the notation staff) — likely an octave too high");
            }

            AdviseOctaves(tree, fits, advised);

            // LYS5003 — one per member: a chord can ask two members for a string that cannot
            // play either (LilyPond warns once per pitch), and a repeated section plays the
            // same note twice (one warning, as for LYS5002). The fret tells the members apart.
            // ASCII only: these strings reach legacy-codepage consoles through the CLI.
            foreach (var w in stringWarnings)
            {
                if (!seenStrings.Add((w.SourcePosition, w.StringNumber, w.Fret))) continue;
                if (w.StringCount > 0)
                {
                    _diagnostics.Warning(new TextSpan(w.SourcePosition, 1),
                        DiagnosticCodes.TabStringUnplayable,
                        $"there is no string {w.StringNumber}: this tab's tuning has {w.StringCount} strings, "
                        + $"1 (the highest) to {w.StringCount} - the \\" + w.StringNumber
                        + " is ignored and the string chosen for the note");
                    continue;
                }
                _diagnostics.Warning(new TextSpan(w.SourcePosition, 1),
                    DiagnosticCodes.TabStringUnplayable,
                    $"string {w.StringNumber} cannot play this pitch (it would be fret {w.Fret}), "
                    + "so the string request is ignored and the string chosen again - "
                    + "check the \\" + w.StringNumber + " (LilyPond ignores it the same way)");
            }

            // LYS5005 — one a slide, however many times a repeat plays it (owner's decision
            // 2026-11-13: a slide stays on one string; this is the slide no string can hold).
            foreach (var w in slideWarnings)
            {
                if (!seenSlides.Add(w.SourcePosition)) continue;
                _diagnostics.Warning(new TextSpan(w.SourcePosition, 1),
                    DiagnosticCodes.TabSlideAcrossStrings,
                    "no one string plays both notes of this slide (frets 0-24), so the tab shows it from "
                    + $"string {w.FromString} to string {w.OntoString} - a slide runs along one string: "
                    + "move one of the notes an octave, or mark the shift another way");
            }

            // LYS1063 — one a chord and string, however many times a repeat plays it.
            foreach (var w in oneStringWarnings)
            {
                if (!seenOneString.Add((w.SourcePosition, w.StringNumber))) continue;
                _diagnostics.Warning(new TextSpan(w.SourcePosition, 1),
                    DiagnosticCodes.TabChordNotesOnOneString,
                    $"two notes of this chord are written on string {w.StringNumber}, and one string "
                    + "sounds one note - give one of them another string (a \\N after a chord numbers "
                    + "all its notes), or leave the strings to the tab");
            }

            // LYS5006 — one a chord member, however many times a repeat plays it (LilyPond:
            // "No string for pitch", and the note is killed; external review 2026-12-21, item 21).
            foreach (var w in noStringWarnings)
            {
                if (!seenNoString.Add((w.SourcePosition, w.Midi))) continue;
                _diagnostics.Warning(new TextSpan(w.SourcePosition, 1),
                    DiagnosticCodes.TabNoStringForPitch,
                    $"no string is left for {LilySharp.Core.Midi.PartRanges.SpelledFromPitch(w.Midi)} in this chord: "
                    + "every string that plays it already sounds another of its notes, so it was omitted "
                    + "from the tab (it shows only on the notation staff) - a chord sounds one note a string");
            }
        }
    }

    /// <summary>
    /// LYS5004: a tab whose item names its own tuning (<c>tab bass5 melody</c>) and leaves at
    /// least a quarter of its notes off the strings, where one or two octaves more would put
    /// every one on — said once on the item, with the octave word to write (owner's decision
    /// 2026-10-28). A few strays are the notes' own LYS5002 and no advice: an octave chosen for
    /// one low E♭ would move the whole tab the wrong way. The tab never moves by itself.
    /// </summary>
    private void AdviseOctaves(SyntaxTree tree, IReadOnlyList<TabFit> fits, HashSet<int> advised)
    {
        foreach (var tab in tree.GetRoot().DescendantNodes<TabRenderSyntax>())
        {
            if (tab.TuningToken is not { } tuningWord || tab.PartToken is not { } part)
                continue;
            var tuning = Tablature.Tunings.Parse(tuningWord.Text);
            // This score's tab of that part in that tuning (another score is another spec's).
            var sounding = fits.Where(f => f.Voice == part.Text && f.Tuning == tuning).SelectMany(f => f.Sounding).ToList();
            if (sounding.Count == 0 || !advised.Add(tab.SourceStart))
                continue;
            int[] open = Tablature.Tunings.GetTuning(tuning);
            int low = open.Min(), high = open.Max() + 24;
            int Off(int by) => sounding.Count(m => m + by < low || m + by > high);
            int off = Off(0);
            if (off * 4 < sounding.Count)
                continue;
            int current = TabRenderVocabularyValidator.OctaveSemitones(tab);
            foreach (int by in new[] { -12, 12, -24, 24 })
            {
                if (Off(by) != 0)
                    continue;
                if (OctaveWord(current + by) is not { } word)
                    break;
                _diagnostics.Info(part.Span, DiagnosticCodes.TabOctaveAdvice,
                    $"{off} of this tab's {sounding.Count} notes are off the strings of {tab.TuningToken.Text}; "
                    + $"every one is on them an octave {(by < 0 ? "lower" : "higher")}{(Math.Abs(by) == 24 ? " again" : "")} - write 'as {word}'.");
                break;
            }
        }
    }

    /// <summary>The tab octave word for a shift in semitones, or null (none, or past two octaves).</summary>
    internal static string? OctaveWord(int semitones) => semitones switch
    {
        -12 => "8vb", -24 => "15mb", 12 => "8va", 24 => "15ma", _ => null,
    };
}
