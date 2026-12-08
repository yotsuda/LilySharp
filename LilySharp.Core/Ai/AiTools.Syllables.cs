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
using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Ai;

/// <summary>
/// The notes of a sung part that take a syllable, bar by bar (docs/ai-tools-design.md §5): what words written to its
/// melody must fit — a translation above all. Owner's request 2026-12-02: Copilot's chat translated a song's words into
/// English by counting the Japanese syllables of each bar in a script of its own, and saw neither which notes are long
/// nor which fall on the beat.
/// </summary>
public static partial class AiTools
{
    /// <summary>What a reading of the syllables says before them: how to read a note and the lines under it.</summary>
    public const string SyllablesReading =
        "Each bar lists the notes that take a syllable, as Lily# sings and prints the words: a note reached by a tie, or "
        + "inside a slur after its first, takes none — its syllable holds over it. Each note: its pitch as written, then "
        + "`@` where it starts, in quarter-note beats from 1, then `:` how long its syllable lasts, in quarter notes, the "
        + "notes it holds over included. Under the notes, each lyrics track this part sings: the syllable each note takes, "
        + "in order (`-` joins a word's syllables); `·` where a note takes none — there the voice rests. Words written to "
        + "this melody give each bar as many syllables as it has notes, put a word's stressed syllable where a note is "
        + "long or on the beat, and keep the key words (the title, the hook) on the notes the original gives them.";

    /// <summary>A note that takes a syllable: where it is written, its pitch, where it starts in its bar and how long
    /// its syllable lasts.</summary>
    private sealed record SyllableSlot(int Measure, int Position, string Pitch, Fraction At, Fraction Length);

    /// <summary>
    /// The part's syllable-taking notes in each section as written — the section's first time in the form — and under
    /// them the syllables of each lyrics track it sings. Read off the collected score (the notes a syllable takes are
    /// <see cref="LyricsCollector.BuildNoteIndices"/>'s, the syllables the collector placed), so it says what Lily#
    /// sings and prints. Null when the part has no music in a section or the score does not collect.
    /// </summary>
    public static string? SyllableSlots(string text, string part)
    {
        var blocks = ScoreBlocks(text);
        var header = blocks.FirstOrDefault(b => CompiledRegex.Get($@"^part\s+{Regex.Escape(part)}\b", RegexOptions.ECMAScript).IsMatch(b.Header));
        // The part's music: its block in each section, or its own sections (`part vn { section A { … } }` — owner's report
        // 2026-12-02: a score written by part was "not read note by note").
        var music = blocks.SelectMany(b => b.Inner.Where(i => i.Header == part)).Select(i => (i.Open, i.Close))
            .Concat(header?.Inner.Where(i => SectionWordRegex().IsMatch(i.Header)).Select(i => (i.Open, i.Close)) ?? [])
            .ToList();
        if (music.Count == 0)
            return null;
        var sections = SectionBlocks(text);
        // The lyrics tracks by where they are written: a top-level block, or one in a section.
        var tracks = new List<(string Name, int Open, int Close)>();
        foreach (var b in blocks)
        {
            if (LyricsName(b.Header) is { } top)
                tracks.Add((top, b.Open, b.Close));
            foreach (var i in b.Inner)
                if (LyricsName(i.Header) is { } inner)
                    tracks.Add((inner, i.Open, i.Close));
        }
        // The tracks the part sings: those its header names, else every one.
        var named = header is null ? [] : LyricsTrackRegex().Matches(text[header.Open..header.Close])
            .Select(m => m.Groups[1].Value).ToList();
        var sung = (named.Count > 0 ? named : tracks.Select(t => t.Name)).Distinct().ToList();

        var tree = SyntaxTree.Parse(text);
        var specs = RenderSpecParser.FindAll(tree).Select(s => (RenderSpec?)s).DefaultIfEmpty(null).ToList();
        List<SyllableSlot>? slots = null;
        IReadOnlyList<Measure>? measures = null;
        // A note's syllables by track, the note named by where it is written (a section sung twice keeps its first).
        var syllables = new Dictionary<(int Position, string Track), string>();
        foreach (var spec in specs)
        {
            if (SemanticValidation.TryCollect(tree, spec)?.Collected is not { } score)
                continue;
            var staff = score.StaffGroups.SelectMany(g => g.Staves).FirstOrDefault(s => s.Voices.Length > 0
                && s.Voices[0].Measures.Any(m => m.Items.Any(i => i is NoteItem or ChordItem && music.Any(r => i.SourcePosition > r.Open && i.SourcePosition < r.Close))));
            if (staff is null)
                continue;
            var own = Slots(staff.Voices[0].Measures);
            if (slots is null)
            {
                slots = own;
                measures = staff.Voices[0].Measures;
            }
            var at = new Dictionary<(int, Fraction), int>();
            foreach (var s in own)
                at.TryAdd((s.Measure, s.At), s.Position);
            foreach (var l in score.Lyrics)
            {
                var track = tracks.LastOrDefault(t => l.SourcePosition > t.Open && l.SourcePosition < t.Close);
                if (track.Name is null || !sung.Contains(track.Name) || !at.TryGetValue((l.MeasureIndex, l.Timing), out int note))
                    continue;
                syllables.TryAdd((note, track.Name), l.Text + (l.ConnectorType == LyricConnectorType.Hyphen ? "-" : ""));
            }
        }
        if (slots is null || measures is null)
            return null;

        // The bars of each section's first time, in the order the form plays them.
        var output = new StringBuilder();
        var done = new HashSet<string>();
        string? current = null;
        int bar = 0;
        var byMeasure = slots.ToLookup(s => s.Measure);
        // Bars with no note to sing, one after another, are said in one line.
        int silentFrom = 0;
        void Silent()
        {
            if (silentFrom > 0)
                output.Append(silentFrom == bar ? $"  bar {bar}: no note to sing\n" : $"  bars {silentFrom}-{bar}: no note to sing\n");
            silentFrom = 0;
        }
        for (int m = 0; m < measures.Count; m++)
        {
            int written = measures[m].SourceEnd;
            string? section = sections.LastOrDefault(s => written > s.Open && written < s.Close).Name;
            if (section != current)
            {
                if (current is not null && !done.Contains(current))
                    Silent();
                if (current is not null)
                    done.Add(current);
                current = section;
                bar = 0;
                if (section is not null && !done.Contains(section))
                    output.Append(output.Length == 0 ? "" : "\n").Append($"section {section}\n");
            }
            if (section is null || done.Contains(section))
                continue;
            // A bar a section's boundary splits is one bar: its second piece goes on under its number.
            bool continued = measures[m].ContinuesBar && bar > 0;
            var notes = byMeasure[m].ToList();
            if (notes.Count == 0)
            {
                if (!continued)
                {
                    bar++;
                    if (silentFrom == 0)
                        silentFrom = bar;
                }
                continue;
            }
            Silent();
            if (!continued)
                bar++;
            output.Append($"  bar {bar}{(continued ? ", continued" : "")} — {notes.Count} note{(notes.Count == 1 ? "" : "s")}: ")
                .Append(string.Join("  ", notes.Select(n => $"{n.Pitch}@{Beats(n.At + Fraction.Quarter)}:{Beats(n.Length)}"))).Append('\n');
            foreach (string track in sung)
            {
                var words = notes.Select(n => syllables.TryGetValue((n.Position, track), out var s) ? s : "·").ToList();
                if (words.Any(w => w != "·"))
                    output.Append($"    {track}: {string.Join(" ", words)}\n");
            }
        }
        if (current is not null && !done.Contains(current))
            Silent();
        return output.ToString().TrimEnd('\n');
    }

    /// <summary>A lyrics block's track name from its header (<c>lyrics words</c>, <c>lyrics en language english</c>), or
    /// null for another block.</summary>
    private static string? LyricsName(string header) =>
        LyricsHeaderRegex().Match(header) is { Success: true } m ? m.Groups[1].Value : null;

    [GeneratedRegex(@"^section\b", RegexOptions.ECMAScript)]
    private static partial Regex SectionWordRegex();

    [GeneratedRegex(@"\blyrics\s+([A-Za-z_][\w-]*)", RegexOptions.ECMAScript)]
    private static partial Regex LyricsTrackRegex();

    [GeneratedRegex(@"^lyrics\s+([A-Za-z_][\w-]*)", RegexOptions.ECMAScript)]
    private static partial Regex LyricsHeaderRegex();

    /// <summary>The notes of a voice that take a syllable, each with how long its syllable lasts: until the next note
    /// that takes one or a rest, the tied and slurred notes it holds over included.</summary>
    private static List<SyllableSlot> Slots(IReadOnlyList<Measure> measures)
    {
        var slots = new List<SyllableSlot>();
        var notes = LyricsCollector.BuildNoteIndices(measures);
        for (int k = 0; k < notes.Count; k++)
        {
            var (m, i, timing, busy, _) = notes[k];
            if (busy)
                continue;
            var item = measures[m].Items[i];
            var length = item.Duration;
            for (int j = k + 1; j < notes.Count && notes[j].Busy && Follows(measures, notes[j - 1], notes[j]); j++)
                length += measures[notes[j].MeasureIndex].Items[notes[j].ItemIndex].Duration;
            slots.Add(new SyllableSlot(m, item.SourcePosition, PitchName(item), timing, length));
        }
        return slots;
    }

    /// <summary>Whether a note comes straight after another, no rest between them.</summary>
    private static bool Follows(IReadOnlyList<Measure> measures,
        (int MeasureIndex, int ItemIndex, Fraction Timing, bool Busy, bool TieHeld) before,
        (int MeasureIndex, int ItemIndex, Fraction Timing, bool Busy, bool TieHeld) after)
    {
        var end = before.Timing + measures[before.MeasureIndex].Items[before.ItemIndex].Duration;
        if (after.MeasureIndex == before.MeasureIndex)
            return after.Timing == end;
        return after.MeasureIndex == before.MeasureIndex + 1 && after.Timing == Fraction.Zero
            && end >= measures[before.MeasureIndex].Items.Aggregate(Fraction.Zero, (sum, x) => sum + x.Duration);
    }

    /// <summary>A note's pitch as written (<c>Bb4</c>, middle C is C4); a chord by its top note.</summary>
    private static string PitchName(MusicItem item)
    {
        if (item is ChordItem c)
        {
            int top = c.Notes.Select(n => n.Midi).DefaultIfEmpty(0).Max();
            return top <= 0 ? "?" : $"{new[] { "C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B" }[top % 12]}{top / 12 - 1}";
        }
        int packed = item is NoteItem n ? n.WrittenPitch : 0;
        if (packed == 0)
            return "?";
        int alter = Svg.Model.WrittenPitch.Quarters(packed) / 2;
        string accidental = alter switch { -2 => "bb", -1 => "b", 1 => "#", 2 => "##", _ => "" };
        return $"{"CDEFGAB"[Svg.Model.WrittenPitch.Step(packed)]}{accidental}{Svg.Model.WrittenPitch.Octave(packed)}";
    }

    /// <summary>A length or a place in quarter notes: <c>1</c>, <c>2.5</c>, <c>0.75</c>.</summary>
    private static string Beats(Fraction f) =>
        Math.Round(4.0 * f.Numerator / f.Denominator, 3).ToString(CultureInfo.InvariantCulture);
}
