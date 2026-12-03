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
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using LilySharp.Core.Midi;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Export;

/// <summary>
/// The words of a score as a timed lyrics file, <c>.lrc</c> (owner's request 2026-12-03): a line
/// of the file a line of the <c>lyrics</c> block as written — and at most about four bars, a
/// section the form plays beginning a line — stamped with the second its first syllable is sung;
/// asked for, each syllable stamped too (the enhanced LRC karaoke players light word by word:
/// <c>[00:12.34]&lt;00:12.34&gt;Hap&lt;00:12.80&gt;py</c>). The words as printed (a reading's kanji,
/// not its kana), in the order the form sings them, a verse on its own pass; Japanese and Chinese
/// without spaces but a half-width one where the voice rests.
/// </summary>
/// <remarks>
/// The seconds are the score's own (its tempo, a <c>rit.</c>, a fermata) unless a
/// <see cref="Timeline"/> moves them — the editor's, for a chart played on its recording's bars
/// or at the preview's speed (exportPreview.ts).
/// </remarks>
public static class Lrc
{
    /// <summary>One syllable: when it is sung, its printed text, whether the next is of the same word,
    /// and whether the voice rests before it (an eighth or more since the notes before it ended).</summary>
    public sealed record Syllable(double Seconds, string Text, bool Hyphen, bool RestBefore = false);

    /// <summary>One line, as the lyrics block writes it: its syllables in the order sung — or, with none,
    /// a blank line at <paramref name="Blank"/>: the voice rests two bars or more there (an interlude, an
    /// outro), and a player's lyrics go blank until the next line.</summary>
    public sealed record Line(IReadOnlyList<Syllable> Syllables, double? Blank = null)
    {
        public double Seconds => Blank ?? Syllables[0].Seconds;
    }

    /// <summary>The words one part sings from one lyrics track: what a file holds. <see cref="Key"/>
    /// names it to choose by (<c>PART</c>, or <c>PART/TRACK</c> where the part sings several).</summary>
    public sealed record Words(string Key, string Part, string? Track, string? Language, IReadOnlyList<Line> Lines)
    {
        /// <summary>For a list to choose from: the part, the track, the first words.</summary>
        public string Label => Track is { } t && t != Part ? $"{Part} — {t}" : Part;
    }

    /// <summary>
    /// The words a score sings or prints under its staves, each part and track one <see cref="Words"/>,
    /// in the order their first syllable comes. Empty when the score has no words.
    /// </summary>
    public static IReadOnlyList<Words> Of(SyntaxTree tree, Svg.Collector.RenderSpec? spec, FormDeclarationSyntax? form)
    {
        var midi = new MidiExporter { Form = form, Score = spec }.Export(tree);
        var seconds = MidiClock.SecondsOf(midi);
        string text = tree.Text;
        var events = midi.Tracks.SelectMany(t => t.Lyrics)
            .Where(e => !e.Held && e.Part != null && !string.IsNullOrWhiteSpace(e.Text))
            .ToList();
        var bars = midi.BarTicks.ToArray();
        var sections = midi.SectionStarts.Keys.ToArray();
        int BarOf(int tick) => UpperBound(bars, tick);
        // The length of the bar before the one `tick` stands in (a whole 4/4 bar before the first).
        int BarBefore(int tick)
        {
            int b = UpperBound(bars, tick);
            return b >= 2 ? bars[b - 1] - bars[b - 2] : midi.TicksPerQuarterNote * 4;
        }
        var groups = events.GroupBy(e => (e.Part!, e.Track)).ToList();
        var partsWithSeveral = groups.GroupBy(g => g.Key.Item1).Where(p => p.Count() > 1).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var all = new List<Words>();
        // A rest is an eighth or more between the end of a part's notes and its next syllable.
        int restTicks = midi.TicksPerQuarterNote / 2;
        foreach (var g in groups)
        {
            var sung = g.OrderBy(e => e.Tick).ThenBy(e => e.SourcePos).ToList();
            var notes = midi.Tracks.SelectMany(t => t.Notes).Where(n => n.Part == g.Key.Item1)
                .Select(n => (Start: n.StartTick, End: n.StartTick + n.DurationTicks)).OrderBy(n => n.Start).ToArray();
            // Whether the voice is silent an eighth or more before `next`, after singing at `from`.
            bool RestsBetween(int from, int next)
            {
                int end = from;
                foreach (var (start, stop) in notes)
                {
                    if (start >= next) break;
                    if (start >= from) end = Math.Max(end, stop);
                }
                return next - end >= restTicks;
            }
            var lines = new List<Line>();
            var spans = new List<(int First, int Last)>();   // each line's first and last syllable's tick
            var line = new List<Syllable>();
            var ticks = new List<int>();     // the line's syllables' ticks
            int previous = -1, previousTick = -1, lineBar = 0;
            bool previousHyphen = false;
            foreach (var e in sung)
            {
                // (the song's first syllable comes out of silence)
                bool rest = previousTick < 0 || RestsBetween(previousTick, e.Tick);
                // A line ends where the text breaks one, before a section the form plays, and
                // after about four bars — at the next bar line a word does not run over (owner's
                // decision 2026-12-03: words written on one line of the text made one line).
                bool breaks = line.Count > 0 && (NewLine(text, previous, e.SourcePos)
                    || sections.Any(s => s > previousTick && s <= e.Tick)
                    || (!previousHyphen && BarOf(e.Tick) - lineBar >= BarsALine));
                if (breaks)
                {
                    // …at the breath before it, where the voice rests within the bar before: a
                    // pickup goes with the phrase it leads into, and a word sung across the break
                    // stays whole (the same day: `たいせつで す` → `す` begins the next line, stamped
                    // with its own second). A rest before the line itself joins it to the next.
                    int at = rest ? line.Count : LastBreath(line, ticks, e.Tick - BarBefore(e.Tick));
                    if (at < 0)
                        at = line.Count;    // (no breath near: the break where it falls)
                    if (at > 0)
                    {
                        lines.Add(new Line(line.Take(at).ToList()));
                        spans.Add((ticks[0], ticks[at - 1]));
                        line = line.Skip(at).ToList();
                        ticks = ticks.Skip(at).ToList();
                    }
                    // (the four bars counted from where the break fell, not from a pickup carried
                    // back into the line: it stays as long as the text's line)
                    lineBar = BarOf(e.Tick);
                }
                if (line.Count == 0)
                    lineBar = BarOf(e.Tick);
                line.Add(new Syllable(seconds(e.Tick), Unjoined(e.Text.Trim()), e.Hyphen, rest));
                ticks.Add(e.Tick);
                previous = e.SourcePos;
                previousTick = e.Tick;
                previousHyphen = e.Hyphen;
            }
            if (line.Count > 0)
            {
                lines.Add(new Line(line));
                spans.Add((ticks[0], ticks[^1]));
            }
            // A blank line where the voice rests two bars or more after a line — an interlude, an
            // outro — so a player's lyrics go blank until the words come back (owner's decision
            // 2026-12-03); after the last line only where the music plays on that long.
            int SoundsUntil(int from, int next)
            {
                int end = from;
                foreach (var (start, stop) in notes)
                {
                    if (start >= next) break;
                    if (start >= from) end = Math.Max(end, stop);
                }
                return end;
            }
            int TwoBars(int tick)
            {
                int b = UpperBound(bars, tick);
                return 2 * (b >= 1 && b < bars.Length ? bars[b] - bars[b - 1] : BarBefore(tick));
            }
            int musicEnd = midi.Tracks.SelectMany(t => t.Notes).Select(n => n.StartTick + n.DurationTicks).DefaultIfEmpty(0).Max();
            var withBlanks = new List<Line>();
            for (int i = 0; i < lines.Count; i++)
            {
                withBlanks.Add(lines[i]);
                int next = i + 1 < lines.Count ? spans[i + 1].First : musicEnd;
                int end = SoundsUntil(spans[i].Last, next);
                if (next - end >= TwoBars(end))
                    withBlanks.Add(new Line([], seconds(end)));
            }
            lines = withBlanks;
            var (part, track) = g.Key;
            string key = partsWithSeveral.Contains(part) && track != null ? $"{part}/{track}" : part;
            all.Add(new Words(key, part, track, g.First().Language, lines));
        }
        return all.OrderBy(w => w.Lines[0].Seconds).ToList();
    }

    /// <summary>Where to break a line that must break: the last syllable the voice rests before, after
    /// <paramref name="from"/>, and not inside a word; -1 where there is none. 0 is the line's own
    /// start — a line inside the bar before, a pickup: it goes on into the next.</summary>
    private static int LastBreath(List<Syllable> line, List<int> ticks, int from)
    {
        for (int j = line.Count - 1; j >= 0 && ticks[j] > from; j--)
            if (line[j].RestBefore && (j == 0 || !line[j - 1].Hyphen))
                return j;
        return -1;
    }

    /// <summary>How many bars a line holds at most where the text writes longer ones.</summary>
    public const int BarsALine = 4;

    /// <summary>How many of the sorted <paramref name="ticks"/> stand at or before <paramref name="tick"/>.</summary>
    private static int UpperBound(int[] ticks, int tick)
    {
        int lo = 0, hi = ticks.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (ticks[mid] <= tick) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    /// <summary>Two syllables on one note (<c>く~て</c>, printed with the tie <c>‿</c>) as words are
    /// written: side by side in Japanese or Chinese, a space between in other words.</summary>
    private static string Unjoined(string text)
    {
        if (!text.Contains('‿'))
            return text;
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '‿') { sb.Append(text[i]); continue; }
            bool tight = i > 0 && i + 1 < text.Length && Unspaced(text[i - 1]) && Unspaced(text[i + 1]);
            if (!tight) sb.Append(' ');
        }
        return sb.ToString();
    }

    /// <summary>Whether the syllable at <paramref name="at"/> begins a line after the one at
    /// <paramref name="previous"/>: the text between them breaks a line, or the words go back (a
    /// repeat, the next verse) — a syllable from no place in the text goes on the line.</summary>
    private static bool NewLine(string text, int previous, int at)
    {
        if (previous < 0 || at < 0 || previous >= text.Length || at > text.Length)
            return false;
        if (at <= previous)
            return true;
        return text.AsSpan(previous, at - previous).Contains('\n');
    }

    /// <summary>
    /// A move from the score's seconds to the file's: points (score second, file second) joined by
    /// straight lines, and before the first and after the last at the pace of the first and the
    /// last stretch — the recording's bars, and the preview's speed and count-in, are all such a
    /// line. One point is a shift; none, the score's own seconds.
    /// </summary>
    public sealed class Timeline
    {
        private readonly (double Score, double File)[] points;

        public Timeline(IEnumerable<(double Score, double File)> points)
            => this.points = points.OrderBy(p => p.Score).ToArray();

        public double this[double t]
        {
            get
            {
                if (points.Length == 0) return t;
                if (points.Length == 1) return t - points[0].Score + points[0].File;
                int i = 1;
                while (i < points.Length - 1 && t > points[i].Score) i++;
                var (s0, f0) = points[i - 1];
                var (s1, f1) = points[i];
                return s1 > s0 ? f0 + (t - s0) * (f1 - f0) / (s1 - s0) : f0;
            }
        }
    }

    /// <summary>
    /// The text of the file: a title tag where the file has a title of its own, then a stamped line
    /// for each line of <paramref name="words"/> (with each syllable stamped where
    /// <paramref name="eachSyllable"/>), the times through <paramref name="timeline"/>.
    /// </summary>
    public static string Write(Words words, bool eachSyllable, Timeline? timeline = null, string? title = null)
    {
        var sb = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(title))
            sb.Append("[ti:").Append(title).Append("]\n");
        double At(double t) => Math.Max(0, timeline?[t] ?? t);
        foreach (var line in words.Lines)
        {
            sb.Append('[').Append(Stamp(At(line.Seconds))).Append(']');
            if (line.Syllables.Count == 0) { sb.Append('\n'); continue; }    // (a blank line: the lyrics go blank)
            for (int i = 0; i < line.Syllables.Count; i++)
            {
                var s = line.Syllables[i];
                if (eachSyllable)
                    sb.Append('<').Append(Stamp(At(s.Seconds))).Append('>');
                sb.Append(s.Text);
                if (i + 1 < line.Syllables.Count && Spaced(s, line.Syllables[i + 1]))
                    sb.Append(' ');
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>Whether a space stands between two syllables: not inside a word (a hyphen); between
    /// two of Japanese or Chinese, written without spaces, only where the voice rests — a breath, as a
    /// lyrics card spaces its phrases (owner's decision 2026-12-03: a half-width space).</summary>
    private static bool Spaced(Syllable a, Syllable b)
        => !a.Hyphen && (!(Unspaced(a.Text[^1]) && Unspaced(b.Text[0])) || b.RestBefore);

    private static bool Unspaced(char c)
        => c is >= '぀' and <= 'ヿ'     // hiragana, katakana
            or >= '㐀' and <= '鿿'      // CJK ideographs
            or >= '豈' and <= '﫿'
            or >= '＀' and <= '￯'      // full-width forms
            or >= '　' and <= '〿';     // CJK punctuation

    /// <summary>An LRC time: minutes, seconds and hundredths, <c>mm:ss.xx</c>.</summary>
    public static string Stamp(double seconds)
    {
        long hundredths = (long)Math.Round(Math.Max(0, seconds) * 100, MidpointRounding.AwayFromZero);
        return string.Create(CultureInfo.InvariantCulture, $"{hundredths / 6000:00}:{hundredths / 100 % 60:00}.{hundredths % 100:00}");
    }
}
