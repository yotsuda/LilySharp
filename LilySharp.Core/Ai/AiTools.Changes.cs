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

using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core.Semantics;
using LilySharp.Core.Svg.Collector;
using LilySharp.Core.Svg.Model;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Ai;

/// <summary>
/// What a change to a score changed, a place at a time (docs/ai-tools-design.md §6): for the host to name each place, play
/// it, and the model to be told. Owner's decision 2026-12-02: every change is written in at once and shown on the score.
/// </summary>
public static partial class AiTools
{
    /// <summary>
    /// The places <paramref name="after"/> changes in <paramref name="before"/>: bars whose notes, rests, chord names or
    /// words differ, in each score of the new text, compared bar by bar with the same score before (bars added or taken
    /// away are one place, from the first bar that differs to the last), bars a bar or less apart one place; and each
    /// score the change added. Named by section and bar as written, a place in a section played twice once.
    /// </summary>
    public static IReadOnlyList<AiChange> ScoreChanges(string before, string after)
    {
        var changes = new List<AiChange>();
        var treeBefore = SyntaxTree.Parse(before);
        var treeAfter = SyntaxTree.Parse(after);
        var declared = RenderSpecParser.FindAllDeclared(treeAfter);
        var scores = declared.Count > 0
            ? declared.Select(d => (Name: (string?)RenderSpecParser.NameOf(d.Declaration), Spec: (RenderSpec?)d.Spec)).ToList()
            : [(Name: null, Spec: null)];
        var sections = SectionBlocks(after);
        foreach (var (name, spec) in scores)
        {
            RenderSpec? old = null;
            if (name is not null)
            {
                if (RenderSpecParser.FindAllDeclared(treeBefore).FirstOrDefault(d => RenderSpecParser.NameOf(d.Declaration) == name) is { Spec: { } found })
                    old = found;
                else
                {
                    changes.Add(new AiChange(name.Length > 0 ? $"a new score `{name}`" : "a new score", [], name));
                    continue;
                }
            }
            if (SemanticValidation.TryCollect(treeAfter, spec)?.Collected is not { } now
                || SemanticValidation.TryCollect(treeBefore, old)?.Collected is not { } was)
                continue;
            var (notesNow, wordsNow) = BarSignatures(now);
            var (notesWas, wordsWas) = BarSignatures(was);
            var measures = FirstStaffMeasures(now);
            if (measures.Count == 0)
                continue;
            foreach (var (from, to) in ChangedRuns(notesWas, wordsWas, notesNow, wordsNow))
            {
                bool words = Enumerable.Range(from, to - from).All(m => m < notesWas.Length && notesWas[m] == notesNow[m]);
                string label = (words ? "words in " : "") + PlaceLabel(measures, sections, from, to - 1);
                if (changes.Any(c => c.Label == label))
                    continue;
                changes.Add(new AiChange(label, NotesIn(now, from, to)));
            }
        }
        return changes;
    }

    /// <summary>Each bar's notes (with rests and chord names) and its words, as text to compare, every staff's.</summary>
    private static (string[] Notes, string[] Words) BarSignatures(MultiStaffScore score)
    {
        var staves = score.StaffGroups.SelectMany(g => g.Staves).ToList();
        int count = staves.Count == 0 ? 0 : staves.Max(s => s.Voices.Length == 0 ? 0 : s.Voices[0].Measures.Length);
        var notes = new StringBuilder[count];
        var words = new StringBuilder[count];
        for (int m = 0; m < count; m++)
        {
            notes[m] = new StringBuilder();
            words[m] = new StringBuilder();
        }
        for (int s = 0; s < staves.Count; s++)
            foreach (var voice in staves[s].Voices)
                for (int m = 0; m < Math.Min(count, voice.Measures.Length); m++)
                {
                    notes[m].Append($"|{s}:");
                    foreach (var item in voice.Measures[m].Items)
                        notes[m].Append(item switch
                        {
                            NoteItem n => $"n{n.WrittenPitch}{(n.HasTieStart ? "~" : "")}/{n.Duration} ",
                            ChordItem c => $"c{string.Join(",", c.Notes.Select(x => x.Midi))}{(c.HasTieStart ? "~" : "")}/{c.Duration} ",
                            RestItem r => $"r/{r.Duration} ",
                            _ => $"{item.GetType().Name}/{item.Duration} ",
                        });
                }
        foreach (var c in score.ChordNames)
            if (c.MeasureIndex >= 0 && c.MeasureIndex < count)
                notes[c.MeasureIndex].Append($"[{c.ChordText}]");
        foreach (var l in score.Lyrics)
            if (l.MeasureIndex >= 0 && l.MeasureIndex < count)
                words[l.MeasureIndex].Append($"{l.StaffIndex}.{l.VerseNumber}:{l.Text} ");
        return ([.. notes.Select(b => b.ToString())], [.. words.Select(b => b.ToString())]);
    }

    /// <summary>The bars of the new score that changed, as runs [from, to): bar by bar where the two have as many bars,
    /// else one run from the first bar that differs to the last (at least one bar, where bars were taken away); runs a bar
    /// or less apart joined.</summary>
    private static List<(int From, int To)> ChangedRuns(string[] notesWas, string[] wordsWas, string[] notesNow, string[] wordsNow)
    {
        int n = notesNow.Length;
        var runs = new List<(int From, int To)>();
        if (notesWas.Length == n)
        {
            for (int m = 0; m < n; m++)
            {
                if (notesWas[m] == notesNow[m] && wordsWas[m] == wordsNow[m])
                    continue;
                if (runs.Count > 0 && m - runs[^1].To <= 1)
                    runs[^1] = (runs[^1].From, m + 1);
                else
                    runs.Add((m, m + 1));
            }
            return runs;
        }
        int p = 0;
        while (p < n && p < notesWas.Length && notesWas[p] == notesNow[p] && wordsWas[p] == wordsNow[p])
            p++;
        int q = 0;
        while (q < n - p && q < notesWas.Length - p
            && notesWas[^(q + 1)] == notesNow[^(q + 1)] && wordsWas[^(q + 1)] == wordsNow[^(q + 1)])
            q++;
        int to = Math.Max(n - q, Math.Min(p + 1, n));
        if (p < to)
            runs.Add((p, to));
        return runs;
    }

    /// <summary>The first staff's bars: the ones a place is named by.</summary>
    private static IReadOnlyList<Measure> FirstStaffMeasures(MultiStaffScore score) =>
        score.StaffGroups.SelectMany(g => g.Staves).FirstOrDefault(s => s.Voices.Length > 0 && !s.IsTextRow)?.Voices[0].Measures
        ?? score.StaffGroups.SelectMany(g => g.Staves).FirstOrDefault(s => s.Voices.Length > 0)?.Voices[0].Measures
        ?? (IReadOnlyList<Measure>)[];

    /// <summary>The sections of a text, by name and where each is written: a top-level <c>section A { … }</c>, and a part's own
    /// <c>part vn { section A { … } }</c> (owner's report 2026-12-02: a score written by part had no sections to name).</summary>
    private static List<(string Name, int Open, int Close)> SectionBlocks(string text)
    {
        static Match Section(string header) => SectionHeaderRegex().Match(header);
        var found = new List<(string Name, int Open, int Close)>();
        foreach (var b in ScoreBlocks(text))
        {
            if (Section(b.Header) is { Success: true } top)
                found.Add((top.Groups[1].Value, b.Open, b.Close));
            else if (PartHeaderRegex().IsMatch(b.Header))
                foreach (var i in b.Inner)
                    if (Section(i.Header) is { Success: true } own)
                        found.Add((own.Groups[1].Value, i.Open, i.Close));
        }
        return found;
    }

    [GeneratedRegex(@"^section\s+([A-Za-z_][\w-]*)", RegexOptions.ECMAScript)]
    private static partial Regex SectionHeaderRegex();

    [GeneratedRegex(@"^part\b", RegexOptions.ECMAScript)]
    private static partial Regex PartHeaderRegex();

    /// <summary>A bar's section, and its number in it — counted from where that section's run of bars begins.</summary>
    private static (string? Section, int Bar) SectionBar(IReadOnlyList<Measure> measures, List<(string Name, int Open, int Close)> sections, int m)
    {
        string? Of(int i)
        {
            if (i < 0 || i >= measures.Count)
                return null;
            int at = measures[i].SourceEnd;
            return sections.LastOrDefault(s => at > s.Open && at < s.Close).Name;
        }
        string? section = Of(m);
        int bar = 0;
        for (int i = m; i >= 0 && Of(i) == section; i--)
            if (!measures[i].ContinuesBar)
                bar++;
        return (section, Math.Max(bar, 1));
    }

    /// <summary>A place's name: <c>B bar 3</c>, <c>B bars 3–5</c>, <c>B bar 8 – C bar 2</c>; <c>bars 3–5</c> outside sections.</summary>
    private static string PlaceLabel(IReadOnlyList<Measure> measures, List<(string Name, int Open, int Close)> sections, int first, int last)
    {
        first = Math.Clamp(first, 0, measures.Count - 1);
        last = Math.Clamp(last, first, measures.Count - 1);
        var (s1, b1) = SectionBar(measures, sections, first);
        var (s2, b2) = SectionBar(measures, sections, last);
        string Name(string? s) => s is null ? "" : $"{s} ";
        if (s1 == s2)
            return b1 == b2 ? $"{Name(s1)}bar {b1}" : $"{Name(s1)}bars {b1}–{b2}";
        return $"{Name(s1)}bar {b1} – {Name(s2)}bar {b2}";
    }

    /// <summary>Where the notes of bars [from, to) are written, every staff's: what sounds there.</summary>
    private static List<int> NotesIn(MultiStaffScore score, int from, int to)
    {
        var at = new SortedSet<int>();
        foreach (var staff in score.StaffGroups.SelectMany(g => g.Staves))
            foreach (var voice in staff.Voices)
                for (int m = from; m < Math.Min(to, voice.Measures.Length); m++)
                    foreach (var item in voice.Measures[m].Items)
                        if (item is NoteItem or ChordItem && item.SourcePosition >= 0)
                            at.Add(item.SourcePosition);
        return [.. at];
    }
}
