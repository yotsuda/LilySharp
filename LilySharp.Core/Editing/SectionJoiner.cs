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
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LilySharp.Core.Midi;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

/// <summary>
/// "Join Sections": two or more sections declared one after another become ONE section — the
/// first's name, each part's, chord row's and lyrics track's music run on bar after bar — and every
/// form that played them in a row plays the one (owner's request 2026-11-17: a chart a
/// transcription cut into many short sections, made flat).
/// </summary>
/// <remarks>
/// <para>
/// The inverse of <see cref="SectionSplitter"/>, with the same care: a section boundary RESETS what
/// a section starts from (MeasureCollector.ProcessSectionPrologue), and joined, the later sections
/// would carry on from the earlier one instead. So at each join the reset is written out: the
/// meter and key the later section opened in (its header's, else the score's) where they differ
/// from what runs on; a first note with no length gets the 4 a section opens with; and the relative
/// frame — the later section's first pitch is re-marked to sound where it did (from the MIDI
/// before and after, note by note). A part a middle section does not write is given that
/// section's bars of rest (<c>R*N |</c>).
/// </para>
/// <para>
/// Sections written by part (<c>part p { section A { … } section B { … } }</c>, as a new score is
/// written; a chords or lyrics track's likewise) are joined in every part and track that writes
/// them, and a top-level <c>section</c> of the same names beside them (owner's decision 2026-11-30:
/// the preview's Join Sections, the counterpart of Split Section Here): what Split Section Here
/// restated at the head of the second half — a meter, key or clef the first half changed to, the
/// running note value — is taken back off where it is what runs on (<see cref="JoinTrack"/>).
/// </para>
/// <para>
/// Refused, with the reason, rather than guessed: a later section's
/// header with anything but <c>time</c> / <c>key</c> (a <c>partial</c>, a <c>tempo</c>), a cell
/// ending inside a bar, an inline clef / meter / key change before a join, a chord row or words
/// missing from a section before one that has them, a form that plays a later section other than
/// right after the first, or another reference to a later section. And the rewrite is checked
/// before it is offered: it parses, no error is new, and under every form every part sounds as it
/// did (pitch, time, length) and the words fall on the same notes.
/// </para>
/// </remarks>
public static partial class SectionJoiner
{
    /// <summary>The rewritten text and a one-line account, or the reason nothing was done.</summary>
    public sealed record Result(string? NewText, string? Plan, string? Error);

    private static Result Fail(string error) => new(null, null, error);

    /// <summary>The top-level sections that may be joined with the one declared after them: the
    /// names, in declaration order (the menu offers each run that starts at the caret's).</summary>
    public static IReadOnlyList<string> TopLevelSections(SyntaxTree tree)
        => [.. tree.GetRoot().ChildNodes().OfType<SectionDeclarationSyntax>().Select(s => s.SectionName)];

    /// <summary>The sections a caret or selection [<paramref name="start"/>, <paramref name="end"/>]
    /// picks for joining: every top-level section it touches — and, touching one, that one and the
    /// next; off them, the sections written by part it touches in one part or track, the same way.
    /// Null when it touches none, or touches one with none after it.</summary>
    public static IReadOnlyList<string>? SectionsAt(SyntaxTree tree, int start, int end)
    {
        var all = tree.GetRoot().ChildNodes().OfType<SectionDeclarationSyntax>().ToList();
        var touched = all.Select((s, i) => (s, i)).Where(x => InkStart(x.s) <= end && start <= InkEnd(x.s)).Select(x => x.i).ToList();
        if (touched.Count == 0)
        {
            // A section written by part: it and the next one in its part or track (or the run the
            // selection touches there).
            var tracks = SectionCutter.TrackSections(tree.GetRoot()).Select(t => t.Node).ToList();
            int at = tracks.FindIndex(s => InkStart(s) <= end && start <= InkEnd(s));
            if (at < 0)
                return null;
            var own = tracks.Where(s => s.Parent == tracks[at].Parent).ToList();
            var hit = own.Select((s, i) => (s, i)).Where(x => InkStart(x.s) <= end && start <= InkEnd(x.s)).Select(x => x.i).ToList();
            if (hit.Count == 1)
                return hit[0] + 1 < own.Count ? [own[hit[0]].SectionName, own[hit[0] + 1].SectionName] : null;
            return [.. own.Skip(hit[0]).Take(hit[^1] - hit[0] + 1).Select(s => s.SectionName)];
        }
        if (touched.Count == 1)
            return touched[0] + 1 < all.Count ? [all[touched[0]].SectionName, all[touched[0] + 1].SectionName] : null;
        return [.. all.Skip(touched[0]).Take(touched[^1] - touched[0] + 1).Select(s => s.SectionName)];
    }

    /// <summary>Whether <paramref name="offset"/> is on a section's head (from <c>section</c> to the end
    /// of its name): a top-level section's, or one written inside a part or a track.</summary>
    public static bool OnSectionHead(SyntaxTree tree, int offset)
        => tree.GetRoot().ChildNodes().OfType<SectionDeclarationSyntax>().Concat(SectionCutter.TrackSections(tree.GetRoot()).Select(t => t.Node))
            .Any(s => s.SectionKeyword.Span.Start <= offset && offset <= s.Name.Span.Start + s.Name.Span.Length);

    /// <summary>The menu's words for joining <paramref name="names"/>.</summary>
    public static string Title(IReadOnlyList<string> names)
        => names.Count == 2 ? $"Join section {names[0]} with {names[1]}" : $"Join sections {names[0]}–{names[^1]} into {names[0]}";

    /// <summary>Joins the sections <paramref name="names"/> (two or more, played one after another in
    /// this order) into the first: sections of the score declared one after another, or sections
    /// written by part — each part's, chords and lyrics track's own <c>section</c>s, one after
    /// another in it, and a top-level <c>section</c> of the same names beside them.</summary>
    public static Result Join(string source, IReadOnlyList<string> names)
    {
        if (names.Count < 2)
            return Fail("Join needs two or more sections.");
        var tree = SyntaxTree.Parse(source);
        if (tree.HasErrors)
            return Fail("The file has syntax errors — no changes made.");
        var root = tree.GetRoot();
        var all = root.ChildNodes().OfType<SectionDeclarationSyntax>().ToList();
        // Written by part (part p { section A { … } }, chords h { section A { … } }), as a new score
        // is written (owner's decision 2026-11-30: the preview's Join Sections on the New Score template).
        var tracks = SectionCutter.TrackSections(root).Where(t => names.Contains(t.Node.SectionName)).ToList();
        int first = all.FindIndex(s => s.SectionName == names[0]);
        if (tracks.Count == 0)
        {
            if (first < 0)
                return Fail($"There is no section {names[0]} written as a section of the score.");
            if (first + names.Count > all.Count || Enumerable.Range(0, names.Count).Any(i => all[first + i].SectionName != names[i]))
                return Fail($"{string.Join(", ", names)} are not declared one after another.");
        }
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Count)
            return Fail("A section is named twice.");
        foreach (var name in names)
            if (!all.Any(s => s.SectionName == name) && !tracks.Any(t => t.Node.SectionName == name))
                return Fail($"There is no section {name}.");
        foreach (var n in root.DescendantNodes<SectionDeclarationSyntax>())
            if (n.Parent is not CompilationUnitSyntax && names.Contains(n.SectionName) && !tracks.Any(t => t.Node == n))
                return Fail($"Section {n.SectionName} is written where join cannot reach it ({Where(source, n)}) — join works on sections written at the top level (`section {n.SectionName} {{ part {{ … }} }}`) or in a part or a track (`part p {{ section {n.SectionName} {{ … }} }}`).");

        string? scoreTime = root.ChildNodes().OfType<TimeSignatureSyntax>().Select(t => Short(source, t)).LastOrDefault();
        string? scoreKey = root.ChildNodes().OfType<KeySignatureSyntax>().Select(k => Short(source, k)).LastOrDefault();
        var canonical = Svg.Collector.SectionBarCounts.BuildSemanticIndex(root).Canonical;
        var edits = new List<Edit>();
        // (each later piece's first pitch: where its joined section's text starts in the source, its
        // offset in that text, and where it stood before)
        var pins = new List<(int ReplaceStart, int OffsetInText, int Was)>();
        if (tracks.Count == 0)
        {
            if (JoinTopLevel(source, all.Skip(first).Take(names.Count).ToList(), scoreTime, scoreKey, canonical, edits, pins) is { } error)
                return Fail(error);
        }
        else
        {
            // A top-level section beside them (its chord rows, say) joins with them: the first of the
            // names, declared one after another, as Split Section Here leaves them.
            var nameList = names.ToList();
            var tops = nameList.Where(n => all.Any(s => s.SectionName == n)).ToList();
            if (tops.Count > 0 && !tops.SequenceEqual(nameList.Take(tops.Count)))
            {
                string missing = nameList.First(n => !tops.Contains(n));
                string later = tops.First(n => nameList.IndexOf(n) > nameList.IndexOf(missing));
                return Fail($"Section {later} is written at the top level and {missing} before it is not — its cells cannot run on from {missing}'s. Write {missing} at the top level too, or join by hand.");
            }
            if (tops.Count >= 2)
            {
                if (first + tops.Count > all.Count || Enumerable.Range(0, tops.Count).Any(i => all[first + i].SectionName != tops[i]))
                    return Fail($"{string.Join(", ", tops)} are not declared one after another at the top level.");
                if (JoinTopLevel(source, all.Skip(first).Take(tops.Count).ToList(), scoreTime, scoreKey, canonical, edits, pins) is { } error)
                    return Fail(error);
            }
            string nl = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            foreach (var track in SectionCutter.TrackSections(root).GroupBy(t => t.Node.Parent))
                if (JoinTrack(source, track.ToList(), nameList, scoreTime, scoreKey, canonical, nl, edits, pins) is { } error)
                    return Fail(error);
        }

        // ---- the forms: each play of the first is a play of them all, in a row ----------
        if (JoinForms(source, root, names, edits, out int formRefs) is { } formError)
            return Fail(formError);
        string candidate = Apply(source, edits);

        // ---- the relative frame: each later piece's first pitch, where it sounded ---------------
        var pinned = new Dictionary<int, int>();   // candidate offset of an opener → its source offset
        foreach (var (start, offset, was) in pins)
            pinned[Shifted(edits, start) + offset] = was;
        candidate = Repin(source, candidate, pinned);

        // ---- the check ------------------------------------------------------------------------
        if (Verify(tree, candidate) is { } problem)
            return Fail($"Joining {string.Join(", ", names)} would change the piece, so nothing was done:\n{problem}");
        return new Result(candidate,
            $"Joined {string.Join(" + ", names)} into {names[0]}" + (formRefs > 0 ? $"; the forms play {names[0]} where they played them in a row." : "."),
            null);
    }

    /// <summary>Where <paramref name="at"/> in the source stands once <paramref name="edits"/> are
    /// made: moved by every edit wholly before it.</summary>
    private static int Shifted(List<Edit> edits, int at)
        => at + edits.Where(e => e.End <= at && e.Start < at).Sum(e => e.Text.Length - (e.End - e.Start));

    /// <summary>The top-level sections <paramref name="secs"/>, declared one after another, joined
    /// into the first: the edit that writes it, the edits that take the later ones out, and each later
    /// piece's first pitch to keep where it sounded — or the reason it cannot be done.</summary>
    private static string? JoinTopLevel(string source, List<SectionDeclarationSyntax> secs, string? scoreTime, string? scoreKey,
        Dictionary<string, int> canonical, List<Edit> edits, List<(int ReplaceStart, int OffsetInText, int Was)> pins)
    {
        // ---- each section: its header and its cells ------------------------------------
        var model = new List<(SectionDeclarationSyntax Node, List<SyntaxNode> Header, List<(string Key, string Label, SyntaxNode Cell)> Cells)>();
        foreach (var s in secs)
        {
            var header = new List<SyntaxNode>();
            var cells = new List<(string, string, SyntaxNode)>();
            foreach (var item in BodyItems(s))
            {
                switch (item)
                {
                    case SyntaxTokenNode:
                        continue;
                    case PartBlockSyntax p:
                        cells.Add(("part " + p.Name, p.Name, p)); break;
                    case ChordPartBlockSyntax { PartName: { } row } c:
                        cells.Add(("chords " + row, "chords " + row, c)); break;
                    case LyricsBlockSyntax l:
                        string label = WhitespaceRunRegex().Replace(source[InkStart(l)..OpenBraceStart(l)].Trim(), " ");
                        cells.Add(("lyrics " + label, label, l)); break;
                    case TimeSignatureSyntax or KeySignatureSyntax:
                        header.Add(item); break;
                    default:
                        if (s != secs[0])
                            return $"Section {s.SectionName} writes `{Short(source, item)}` in its header — only `time` and `key` can be carried into a joined section. Move it into the music first.";
                        header.Add(item); break;
                }
            }
            model.Add((s, header, cells));
        }

        // ---- what runs on at each join, and what the later section opened with ------------
        string? HeaderOf<T>(int i) where T : SyntaxNode => model[i].Header.OfType<T>().Select(h => Short(source, h)).LastOrDefault();

        // Inline meter / key / clef inside an earlier section's music: what runs on would be its.
        for (int i = 0; i < model.Count - 1; i++)
            foreach (var (_, label, cell) in model[i].Cells)
                if (cell.DescendantNodes().FirstOrDefault(n => n is TimeSignatureSyntax or KeySignatureSyntax or ClefDeclarationSyntax) is { } inline)
                    return $"{label} in section {model[i].Node.SectionName} changes `{Short(source, inline)}` inside its music — what runs on into {model[i + 1].Node.SectionName} would be that. Move it into the section's header, or join from there.";

        // ---- the joined cells -----------------------------------------------------------
        var keys = new List<(string Key, string Label, SyntaxNode Head)>();
        foreach (var (_, _, cells) in model)
            foreach (var (key, label, cell) in cells)
                if (!keys.Any(k => k.Key == key))
                    keys.Add((key, label, cell));
        var joined = new List<(string Head, List<string> Pieces, string Label, bool IsMusic)>();
        // (the first pitch of each later piece of music, to re-mark: its cell's key, the section, its offset in the source)
        var openers = new List<(string Key, int PieceIndex, int SourcePos, int OffsetInPiece)>();
        foreach (var (key, label, head) in keys)
        {
            bool music = head is PartBlockSyntax;
            var pieces = new List<string>();
            int lastWith = model.FindLastIndex(m => m.Cells.Any(c => c.Key == key));
            for (int i = 0; i <= lastWith; i++)
            {
                var cell = model[i].Cells.FirstOrDefault(c => c.Key == key).Cell;
                string prefix = "";
                if (i > 0 && music)
                {
                    // The meter and key the section opened in, where they are not what runs on.
                    string? openedTime = HeaderOf<TimeSignatureSyntax>(i) ?? scoreTime;
                    string? runTime = Enumerable.Range(0, i).Reverse().Select(HeaderOf<TimeSignatureSyntax>).FirstOrDefault(t => t != null) ?? scoreTime;
                    if (openedTime != runTime)
                        prefix += (openedTime ?? "time 4/4") + " ";
                    string? openedKey = HeaderOf<KeySignatureSyntax>(i) ?? scoreKey;
                    string? runKey = Enumerable.Range(0, i).Reverse().Select(HeaderOf<KeySignatureSyntax>).FirstOrDefault(k => k != null) ?? scoreKey;
                    if (openedKey != runKey)
                        prefix += (openedKey ?? "key c major") + " ";
                }
                if (cell == null)
                {
                    if (head is not PartBlockSyntax)
                        return $"{label} is not written in section {model[i].Node.SectionName}, but it is in a later one — the words or chords after it would move. Write that section's bars for it first.";
                    int bars = canonical.GetValueOrDefault(model[i].Node.SectionName);
                    if (bars <= 0)
                        return $"Section {model[i].Node.SectionName}'s length could not be read.";
                    pieces.Add(prefix + $"R*{bars} |");
                    continue;
                }
                var (from, to) = BodyRange(cell);
                string text = source[from..to].Trim();
                int contentStart = from + (source[from..to].Length - source[from..to].TrimStart().Length);
                if (i < lastWith && head is not LyricsBlockSyntax && !EndsOnABarLine(text))
                    return $"{label} in section {model[i].Node.SectionName} ends inside a bar (no `|` after its last note) — close the bar first.";
                if (i > 0 && music)
                {
                    // A first note with no length took the 4 a section opens with.
                    if (FirstTimedLeaf(cell) is { } leaf && LengthGap(leaf) is int gap && gap > contentStart)
                        text = source[contentStart..gap] + "4" + source[gap..to].TrimEnd();
                    // (the pitch stands before any length written for it: the "4" leaves its offset alone)
                    if (cell.DescendantNodes<PitchSyntax>().FirstOrDefault() is { } pitch && pitch.Span.Start >= contentStart)
                        openers.Add((key, pieces.Count, pitch.Span.Start, prefix.Length + pitch.Span.Start - contentStart));
                }
                pieces.Add(prefix + text);
            }
            joined.Add((source[InkStart(head)..OpenBraceEnd(head)], pieces, label, music));
        }

        // Two bar lines where the pieces meet are one (a later section opening with `|:`).
        for (int c = 0; c < joined.Count; c++)
        {
            var pieces = joined[c].Pieces;
            for (int p = 1; p < pieces.Count; p++)
            {
                var (prev, next, removed) = MergeSeam(pieces[p - 1], pieces[p]);
                if (removed == 0)
                    continue;
                pieces[p - 1] = prev;
                pieces[p] = next;
                string key = keys[c].Key;
                for (int o = 0; o < openers.Count; o++)
                    if (openers[o].Key == key && openers[o].PieceIndex == p)
                        openers[o] = openers[o] with { OffsetInPiece = openers[o].OffsetInPiece - removed };
            }
        }

        // ---- the text ----------------------------------------------------------------------
        var a = secs[0];
        var firstCell = model[0].Cells.Count > 0 ? model[0].Cells[0].Cell : null;
        string indent = firstCell != null ? IndentOf(source, InkStart(firstCell)) : "  ";
        var sb = new StringBuilder();
        // The first section's head and header, as written, up to its first cell.
        int headEnd = firstCell != null ? InkStart(firstCell) : BodyRange(a).End;
        sb.Append(source, InkStart(a), headEnd - InkStart(a));
        var pieceStarts = new Dictionary<(string Key, int Piece), int>();   // offset of each piece in sb
        // A section written on one line stays on one line where its joined cells are short.
        bool sectionOnOneLine = !source[InkStart(a)..InkEnd(a)].Contains('\n')
            && joined.All(j => j.Pieces.All(p => !p.Contains('\n') && !p.Contains("//", StringComparison.Ordinal)))
            && joined.Sum(j => j.Head.Length + j.Pieces.Sum(p => p.Length + 1) + 2) < 140;
        for (int c = 0; c < joined.Count; c++)
        {
            var (head, pieces, _, _) = joined[c];
            if (c > 0)
                sb.Append(sectionOnOneLine ? " " : "\n" + indent);
            bool oneLine = pieces.All(p => !p.Contains('\n') && !p.Contains("//", StringComparison.Ordinal)) && pieces.Sum(p => p.Length) < 100;
            sb.Append(head);
            for (int p = 0; p < pieces.Count; p++)
            {
                sb.Append(oneLine ? " " : "\n" + indent + "  ");
                pieceStarts[(keys[c].Key, p)] = sb.Length;
                sb.Append(pieces[p]);
            }
            sb.Append(oneLine ? " }" : "\n" + indent + "}");
        }
        sb.Append(sectionOnOneLine ? " }" : "\n" + IndentOf(source, InkStart(a)) + "}");

        edits.Add(new Edit(InkStart(a), InkEnd(a), sb.ToString()));
        for (int i = 1; i < secs.Count; i++)
            edits.Add(Removal(source, secs[i]));
        foreach (var (key, piece, pos, offsetInPiece) in openers)
            pins.Add((InkStart(a), pieceStarts[(key, piece)] + offsetInPiece, pos));
        return null;
    }

    /// <summary>Taking a later section out, with the blank lines before it: what stood between the
    /// sections goes with them.</summary>
    private static Edit Removal(string source, SectionDeclarationSyntax s)
    {
        int start = InkStart(s);
        while (start > 0 && source[start - 1] is ' ' or '\t' or '\r' or '\n') start--;
        return new Edit(start, InkEnd(s), "");
    }

    /// <summary>
    /// One part's (one chords or lyrics track's) own sections of <paramref name="names"/> joined into
    /// the first it writes, renamed the first of the names where it writes a later one only: each
    /// later one's music run on after the one before it, a section it skips given its bars of rest.
    /// Split Section Here's restatements are taken back off where what runs on is the same: a meter,
    /// key or clef the earlier music changed to, stated again at the head of the later one; the
    /// running note value written again on its first note; and its first pitch keeps where it
    /// sounded (<see cref="Repin"/>). A note value a later section's first note relied on (the 4 a
    /// section opens with) is written. Refused: the sections not written one after another in the
    /// part, an earlier section's change of meter, key or clef the later one does not state again,
    /// an earlier one ending inside a bar, words or chords missing before a section that has them.
    /// </summary>
    private static string? JoinTrack(string source, List<(SectionDeclarationSyntax Node, string Label, SectionCutter.CellKind Kind)> track,
        List<string> names, string? scoreTime, string? scoreKey, Dictionary<string, int> canonical, string nl,
        List<Edit> edits, List<(int ReplaceStart, int OffsetInText, int Was)> pins)
    {
        string label = track[0].Label;
        var kind = track[0].Kind;
        bool music = kind == SectionCutter.CellKind.Music;
        var at = names.Select(n => track.FindIndex(t => t.Node.SectionName == n)).ToList();
        var written = Enumerable.Range(0, names.Count).Where(i => at[i] >= 0).ToList();
        if (written.Count == 0)
            return null;
        foreach (int i in written)
            if (track.Count(t => t.Node.SectionName == names[i]) > 1)
                return $"{Whose(label, kind)} writes section {names[i]} twice — join cannot tell which.";
        for (int k = 1; k < written.Count; k++)
            if (at[written[k]] != at[written[0]] + k)
                return $"{Whose(label, kind)} does not write {string.Join(", ", written.Select(i => names[i]))} one after another — join works on sections written in a row.";
        int lastWith = written[^1];
        if (lastWith == 0)
            return null;   // the first alone: shorter than the joined section, it rests to its end as it did

        // What a section written by part opens with (MeasureCollector.ProcessSectionPrologue): the
        // part's own clef and the score's meter and key.
        var reset = new Dictionary<string, string?>
        {
            ["time"] = scoreTime,
            ["key"] = scoreKey,
            ["clef"] = track[0].Node.Parent is PartDeclarationSyntax part
                ? part.ChildNodes().Where(n => n is not SectionDeclarationSyntax && FirstToken(n)?.Kind == SyntaxKind.ClefKeyword)
                    .Select(c => Short(source, c)).LastOrDefault() : null,
        };
        static string? KindOf(SyntaxNode n) => n switch { TimeSignatureSyntax => "time", KeySignatureSyntax => "key", ClefDeclarationSyntax => "clef", _ => null };
        var running = new Dictionary<string, (string Text, string Section)>();
        string? runLength = null;   // the note value written last (null: the 4 a section opens with)

        var pieces = new List<string>();
        var openers = new List<(int Piece, int OffsetInPiece, int Was)>();
        SectionDeclarationSyntax? head = null;
        for (int i = 0; i <= lastWith; i++)
        {
            var cell = at[i] >= 0 ? track[at[i]].Node : null;
            var (from, to) = cell != null ? BodyRange(cell) : (0, 0);
            if (cell == null || source[from..to].Trim().Length == 0)
            {
                if (!music)
                    return $"{Whose(label, kind)} does not write section {names[i]}, but it writes a later one — the words or chords after it would move. Write that section's bars for it first.";
                int bars = canonical.GetValueOrDefault(names[i]);
                if (bars <= 0)
                    return $"Section {names[i]}'s length could not be read.";
                head ??= cell;
                pieces.Add($"R*{bars} |");
                continue;
            }
            head ??= cell;
            int contentStart = from + (source[from..to].Length - source[from..to].TrimStart().Length);
            int end = from + source[from..to].TrimEnd().Length;
            if (i < lastWith && kind != SectionCutter.CellKind.Lyrics && !EndsOnABarLine(source[contentStart..end]))
                return $"{Whose(label, kind)}'s section {names[i]} ends inside a bar (no `|` after its last note) — close the bar first.";
            var cuts = new List<Edit>();   // inside [contentStart, end)
            var leaf = music ? FirstTimedLeaf(cell) : null;
            if (music && pieces.Count > 0)
            {
                // A meter, key or clef the music before changed to and this section states again at its head.
                int headEnd = leaf != null ? InkStart(leaf) : end;
                var stated = cell.DescendantNodes().Where(n => KindOf(n) != null && InkStart(n) < headEnd).ToList();
                foreach (var (what, (text, where)) in running)
                {
                    if (text == reset[what])
                        continue;
                    var again = stated.FirstOrDefault(n => KindOf(n) == what);
                    if (again == null)
                        return $"{Whose(label, kind)}'s section {where} changes `{text}` inside its music — what runs on into {names[i]} would be that, and {names[i]} opens without it. State it at the head of {names[i]}, or join from there.";
                    if (Short(source, again) == text)
                    {
                        int stop = InkEnd(again);
                        while (stop < end && char.IsWhiteSpace(source[stop])) stop++;
                        cuts.Add(new Edit(InkStart(again), stop, ""));
                    }
                }
                // The note value: the 4 a section opens with, where the music before ran on with another;
                // the value written again on the first note, where it is what runs on and the notes after
                // it rely on the running value (as Split Section Here writes it: `c''2 d` back to `c d`) —
                // a writer who writes every note's value (`f1 | g1 |`) keeps it.
                if (leaf != null)
                {
                    var length = LengthOf(leaf);
                    if (length == null && LengthGap(leaf) is int gap && runLength is not (null or "4"))
                        cuts.Add(new Edit(gap, gap, "4"));
                    else if (length != null && runLength is not (null or "4") && source[InkStart(length)..InkEnd(length)] == runLength
                        && SectionCutter.FirstLeafAfter(cell, InkEnd(leaf)) is { } next && LengthOf(next) == null)
                        cuts.Add(new Edit(InkStart(length), InkEnd(length), ""));
                }
                if (leaf != null && cell.DescendantNodes<PitchSyntax>().FirstOrDefault(p => p.Span.Start >= InkStart(leaf)) is { } pitch)
                    openers.Add((pieces.Count, OffsetThrough(cuts, contentStart, pitch.Span.Start), pitch.Span.Start));
            }
            if (music)
            {
                foreach (var n in cell.DescendantNodes().Where(n => KindOf(n) != null))
                    running[KindOf(n)!] = (Short(source, n), names[i]);
                bool wrote4 = cuts.Any(c => c.Text == "4");
                runLength = SectionCutter.RunningLength(source, cell, to) ?? (wrote4 ? "4" : runLength);
            }
            pieces.Add(ApplyWithin(source, contentStart, end, cuts));
        }

        // Two bar lines where the pieces meet are one (a later section opening with `|:`).
        for (int p = 1; p < pieces.Count; p++)
        {
            var (prev, next, removed) = MergeSeam(pieces[p - 1], pieces[p]);
            if (removed == 0)
                continue;
            pieces[p - 1] = prev;
            pieces[p] = next;
            for (int o = 0; o < openers.Count; o++)
                if (openers[o].Piece == p)
                    openers[o] = openers[o] with { OffsetInPiece = openers[o].OffsetInPiece - removed };
        }

        // ---- the text: the first one's head, the pieces on its line or each on a line of its own ----
        var first = head!;
        string headText = source[InkStart(first)..OpenBraceEnd(first)];
        if (first.SectionName != names[0])
            headText = source[InkStart(first)..first.Name.Span.Start] + names[0] + source[first.Name.Span.End..OpenBraceEnd(first)];
        string secIndent = IndentOf(source, InkStart(first));
        bool oneLine = !source[InkStart(first)..InkEnd(first)].Contains('\n')
            && pieces.All(p => !p.Contains('\n') && !p.Contains("//", StringComparison.Ordinal));
        var sb = new StringBuilder(headText);
        var pieceStarts = new List<int>();
        string inner = secIndent + "  ";
        var (bodyFrom, bodyTo) = BodyRange(first);
        int firstContent = bodyFrom + (source[bodyFrom..bodyTo].Length - source[bodyFrom..bodyTo].TrimStart().Length);
        if (firstContent < bodyTo && source.LastIndexOf('\n', Math.Max(0, firstContent - 1)) + 1 + IndentOf(source, firstContent).Length == firstContent)
            inner = IndentOf(source, firstContent);
        foreach (var piece in pieces)
        {
            sb.Append(oneLine ? " " : nl + inner);
            pieceStarts.Add(sb.Length);
            sb.Append(piece);
        }
        sb.Append(oneLine ? " }" : nl + secIndent + "}");

        edits.Add(new Edit(InkStart(first), InkEnd(first), sb.ToString()));
        foreach (int i in written.Where(i => track[at[i]].Node != first))
            edits.Add(Removal(source, track[at[i]].Node));
        foreach (var (piece, offset, was) in openers)
            pins.Add((InkStart(first), pieceStarts[piece] + offset, was));
        return null;
    }

    private static DurationSyntax? LengthOf(SyntaxNode leaf)
        => leaf switch { NoteSyntax x => x.Duration, RestSyntax x => x.Duration, ChordSyntax x => x.Duration, _ => null };

    /// <summary>"Part melody" / "chords h" / "lyrics w": who writes a section by part, for a refusal.</summary>
    private static string Whose(string label, SectionCutter.CellKind kind)
        => kind == SectionCutter.CellKind.Music ? $"Part {label}" : char.ToUpperInvariant(label[0]) + label[1..];

    /// <summary>The source [<paramref name="from"/>, <paramref name="to"/>) with <paramref name="cuts"/> made in it.</summary>
    private static string ApplyWithin(string source, int from, int to, List<Edit> cuts)
    {
        var sb = new StringBuilder();
        int at = from;
        foreach (var c in cuts.OrderBy(c => c.Start))
        {
            if (c.Start < at)
                continue;
            sb.Append(source, at, c.Start - at).Append(c.Text);
            at = c.End;
        }
        sb.Append(source, at, to - at);
        return sb.ToString();
    }

    /// <summary>Where source offset <paramref name="pos"/> stands in the text [<paramref name="from"/>, …)
    /// once <paramref name="cuts"/> wholly before it are made.</summary>
    private static int OffsetThrough(List<Edit> cuts, int from, int pos)
        => pos - from + cuts.Where(c => c.End <= pos && c.Start < pos).Sum(c => c.Text.Length - (c.End - c.Start));

    /// <summary>The forms' edits for a join: each play of the first of <paramref name="names"/> is a
    /// play of them all, in a row — the later references taken out. Null, or why the sections cannot
    /// be joined: a form playing a later one other than right after the first, or another mention of
    /// a later one.</summary>
    private static string? JoinForms(string source, SyntaxNode root, IReadOnlyList<string> names, List<Edit> edits, out int formRefs)
    {
        var formEdits = new List<Edit>();
        formRefs = 0;
        var laterNames = names.Skip(1).ToHashSet(StringComparer.Ordinal);
        foreach (var form in root.DescendantNodes<FormDeclarationSyntax>())
        {
            foreach (var parent in new SyntaxNode[] { form }.Concat(form.DescendantNodes()).Where(n => n.ChildNodes().Any(IsReference)).ToList())
            {
                var kids = Enumerable.Range(0, parent.SlotCount).Select(parent.GetChild)
                    .Where(c => c != null && c.Width > 0).Select(c => c!).ToList();
                for (int i = 0; i < kids.Count; i++)
                {
                    if (!IsReference(kids[i]))
                        continue;
                    string name = RefName(kids[i]);
                    if (laterNames.Contains(name))
                    {
                        bool follows = i > 0 && Enumerable.Range(1, names.Count - 1).Any(k => i - k >= 0 && k < names.Count
                            && IsReference(kids[i - k]) && RefName(kids[i - k]) == names[0]
                            && Enumerable.Range(1, k).All(j => IsReference(kids[i - k + j]) && RefName(kids[i - k + j]) == names[j]));
                        if (!follows)
                            return $"A form plays {name} without {string.Join(" ", names.TakeWhile(x => x != name))} right before it ({Where(source, kids[i])}) — the sections can be joined only where they always play in a row.";
                        continue;
                    }
                    if (name != names[0])
                        continue;
                    for (int k = 1; k < names.Count; k++)
                    {
                        if (i + k >= kids.Count || !IsReference(kids[i + k]) || RefName(kids[i + k]) != names[k])
                            return $"A form plays {names[0]} without {names[k]} after it ({Where(source, kids[i])}) — the sections can be joined only where they always play in a row.";
                        if (!PlainReference(source, kids[i + k]))
                            return $"A form plays {names[k]} as `{Short(source, kids[i + k])}` — a label or octave marks on it would be lost. Write it plain first.";
                        formEdits.Add(new Edit(InkEnd(kids[i + k - 1]), InkEnd(kids[i + k]), ""));
                        formRefs++;
                    }
                }
            }
        }
        // Any other mention of a later section (a score's, a break's): not ours to rewrite.
        foreach (var later in laterNames)
        {
            var refs = SectionReferenceFinder.Occurrences(root, later);
            int declared = root.DescendantNodes<SectionDeclarationSyntax>().Count(s => s.SectionName == later);
            int expected = declared + formEdits.Count(e => source[e.Start..e.End].Contains(later, StringComparison.Ordinal));
            if (refs.Count > expected)
                return $"Section {later} is named elsewhere too ({Where(source, refs.First(r => r.Parent is not SectionDeclarationSyntax && !formEdits.Any(e => r.Span.Start >= e.Start && r.Span.Start < e.End)))}) — join works on sections only the forms play.";
        }
        edits.AddRange(formEdits);
        return null;
    }

    // --- the relative frame -----------------------------------------------------------------

    /// <summary>Each pinned pitch (candidate offset → source offset) re-marked by the octaves its
    /// note now sounds away from where it sounded — the rest of its run follows it in the frame.</summary>
    internal static string Repin(string source, string candidate, Dictionary<int, int> pinned)
    {
        if (pinned.Count == 0)
            return candidate;
        var before = PitchBySource(SyntaxTree.Parse(source));
        // One join at a time, first to last: re-marking one moves the frame of all that follows it,
        // the next join's first pitch included (MEASURED: My Life's 14 sections at once, fixed in one
        // round, left a later join an octave off).
        for (int round = 0; round <= pinned.Count; round++)
        {
            var tree = SyntaxTree.Parse(candidate);
            var now = PitchBySource(tree);
            var edits = new List<Edit>();
            foreach (var (at, was) in pinned.OrderBy(p => p.Key))
            {
                if (edits.Count > 0)
                    break;
                if (!before.TryGetValue(was, out int pitchWas) || !now.TryGetValue(at, out int pitchNow) || pitchWas == pitchNow)
                    continue;
                int octaves = (pitchWas - pitchNow) / 12;
                if (octaves == 0 || (pitchWas - pitchNow) % 12 != 0)
                    continue;
                if (tree.GetRoot().DescendantNodes<PitchSyntax>().FirstOrDefault(p => p.Span.Start == at) is not { } pitch)
                    continue;
                string text = candidate.Substring(pitch.Span.Start, pitch.Span.Length);
                var m = PitchPartsRegex().Match(text);
                if (!m.Success)
                    continue;
                int marks = m.Groups[2].Value.Count(ch => ch == '\'') - m.Groups[2].Value.Count(ch => ch == ',') + octaves;
                string newMarks = marks > 0 ? new string('\'', marks) : new string(',', -marks);
                edits.Add(new Edit(pitch.Span.Start, pitch.Span.Start + pitch.Span.Length, m.Groups[1].Value + newMarks + m.Groups[3].Value));
            }
            if (edits.Count == 0)
                break;
            // Re-marking changes lengths after it: carry the pins along.
            var moved = new Dictionary<int, int>();
            foreach (var (at, was) in pinned)
                moved[at + edits.Where(e => e.Start < at).Sum(e => e.Text.Length - (e.End - e.Start))] = was;
            candidate = Apply(candidate, edits);
            pinned = moved;
        }
        return candidate;
    }

    /// <summary>The first sounding pitch of each written note, by its source offset (every form's plays agree on a
    /// note's first pitch under the default form).</summary>
    internal static Dictionary<int, int> PitchBySource(SyntaxTree tree)
    {
        var result = new Dictionary<int, int>();
        foreach (var n in new MidiExporter().Export(tree).Tracks.SelectMany(t => t.Notes).OrderBy(n => n.StartTick))
        {
            int at = n.MemberPos >= 0 ? n.MemberPos : n.SourcePos;
            if (at >= 0)
                result.TryAdd(at, n.Pitch);
        }
        return result;
    }

    // --- the check ------------------------------------------------------------------------------

    internal static string? Verify(SyntaxTree original, string candidate)
    {
        var after = SyntaxTree.Parse(candidate);
        if (after.HasErrors)
            return "• it would not parse.";
        var problems = new List<string>();
        var oldErrors = Diagnostics(original).Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code + d.Message).ToList();
        foreach (var d in Diagnostics(after).Where(d => d.Severity == DiagnosticSeverity.Error))
            if (!oldErrors.Remove(d.Code + d.Message))
                problems.Add($"• a new error: {d.Code} {d.Message}");
        var formsBefore = original.GetRoot().DescendantNodes<FormDeclarationSyntax>().Where(f => !f.IsReference).ToList();
        var formsAfter = after.GetRoot().DescendantNodes<FormDeclarationSyntax>().Where(f => !f.IsReference).ToList();
        if (formsBefore.Count != formsAfter.Count)
            return "• the forms changed in number.";
        for (int f = 0; f < Math.Max(1, formsBefore.Count); f++)
        {
            var fb = formsBefore.Count > 0 ? formsBefore[f] : null;
            var fa = formsAfter.Count > 0 ? formsAfter[f] : null;
            string label = fb == null || fb.NameText.Length == 0 ? "" : $" (form {fb.NameText})";
            var sb = Sound(original, fb);
            var sa = Sound(after, fa);
            foreach (var part in sb.Keys.Union(sa.Keys).OrderBy(p => p, StringComparer.Ordinal))
            {
                var x = sb.GetValueOrDefault(part) ?? [];
                var y = sa.GetValueOrDefault(part) ?? [];
                int n = Math.Min(x.Count, y.Count), k = 0;
                while (k < n && x[k] == y[k]) k++;
                if (k < n)
                    problems.Add($"• {part}{label}: the note at tick {x[k].Start} (key {x[k].Key}, {x[k].Length} ticks) would become tick {y[k].Start} (key {y[k].Key}, {y[k].Length} ticks).");
                else if (x.Count != y.Count)
                    problems.Add($"• {part}{label}: {x.Count} notes would become {y.Count}.");
            }
            var lb = Lyrics(original, fb);
            var la = Lyrics(after, fa);
            foreach (var track in lb.Keys.Union(la.Keys))
                if (!(lb.GetValueOrDefault(track) ?? "").Equals(la.GetValueOrDefault(track) ?? "", StringComparison.Ordinal))
                    problems.Add($"• the words of {track}{label} would fall on other notes.");
        }
        return problems.Count == 0 ? null : string.Join("\n", problems.Take(6)) + (problems.Count > 6 ? $"\n• … and {problems.Count - 6} more" : "");
    }

    private static List<Diagnostic> Diagnostics(SyntaxTree tree)
    {
        var list = tree.Diagnostics.ToList();
        try { list.AddRange(SemanticValidation.Run(tree)); }
        catch { /* a validator that throws is compared as silent on both sides */ }
        return list;
    }

    private static Dictionary<string, List<(int Start, int Key, int Length, int Bend)>> Sound(SyntaxTree tree, FormDeclarationSyntax? form)
    {
        var result = new Dictionary<string, List<(int, int, int, int)>>(StringComparer.Ordinal);
        foreach (var n in new MidiExporter { Form = form }.Export(tree).Tracks.SelectMany(t => t.Notes))
        {
            string part = n.Part ?? "(no part)";
            if (!result.TryGetValue(part, out var list))
                result[part] = list = [];
            list.Add((n.StartTick, n.Pitch, n.DurationTicks, n.QuarterBend));
        }
        foreach (var list in result.Values)
            list.Sort();
        return result;
    }

    private static Dictionary<string, string> Lyrics(SyntaxTree tree, FormDeclarationSyntax? form)
        => new MidiExporter { Form = form }.Export(tree).Tracks.Where(t => t.Lyrics.Any(l => !l.Held))
            .GroupBy(t => t.Name)
            .ToDictionary(g => g.Key, g => string.Join("|", g.SelectMany(t => t.Lyrics).Where(l => !l.Held).OrderBy(l => l.Tick).Select(l => $"{l.Tick}:{l.Text}")),
                StringComparer.Ordinal);

    // --- helpers --------------------------------------------------------------------------------

    internal static bool IsReference(SyntaxNode n) => n.Kind is SyntaxKind.SectionReference or SyntaxKind.SilentSectionReference;

    internal static string RefName(SyntaxNode n)
        => n is SectionReferenceSyntax r ? r.SectionName
            : n.DescendantNodes().OfType<SyntaxTokenNode>().FirstOrDefault(t => t.Kind == SyntaxKind.Identifier)?.Text ?? "";

    /// <summary>A reference with nothing but its name (and a <c>~</c>): no label, no octave marks.</summary>
    internal static bool PlainReference(string source, SyntaxNode n)
        => PlainReferenceRegex().IsMatch(Short(source, n));

    internal static string Short(string source, SyntaxNode n)
    {
        string t = WhitespaceRunRegex().Replace(source[InkStart(n)..InkEnd(n)], " ");
        return t.Length > 60 ? t[..57] + "…" : t;
    }

    internal static string Where(string source, SyntaxNode n) => $"line {source[..InkStart(n)].Count(c => c == '\n') + 1}";

    /// <summary>
    /// Where one joined piece ends on a bar line and the next opens with one, the two are one bar
    /// line (owner's question 2026-11-30, a later section opening with <c>|:</c>): side by side they
    /// would close an empty bar between them. A plain <c>|</c> gives way to the line after it
    /// (<c>|:</c>, <c>||</c>, <c>|.</c>, <c>:|:</c>); <c>:|</c> then <c>|:</c> is <c>:|:</c>. A
    /// <c>break</c> after the first stays after the merged line. Returns the two pieces and how many
    /// characters went off the front of the second (0: nothing merged).
    /// </summary>
    internal static (string Prev, string Next, int Removed) MergeSeam(string prev, string next)
    {
        var end = ClosingBarLineRegex().Match(prev);
        var start = OpeningBarLineRegex().Match(next);
        if (!end.Success || !start.Success)
            return (prev, next, 0);
        string before = end.Groups[1].Value, after = start.Groups[1].Value;
        string? merged = before == "|" ? after : before == ":|" && after == "|:" ? ":|:" : null;
        if (merged == null)
            return (prev, next, 0);
        int drop = after.Length;
        while (drop < next.Length && next[drop] == ' ')
            drop++;
        return (prev[..end.Groups[1].Index] + merged + end.Groups[2].Value, next[drop..], drop);
    }

    private static bool EndsOnABarLine(string text)
    {
        string t = LineCommentRegex().Replace(text, "");
        t = LineBreakWordRegex().Replace(t, "").TrimEnd();
        return t.EndsWith('|');
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRunRegex();

    [GeneratedRegex(@"^([a-g][a-z]*)([',]*)(.*)$", RegexOptions.Singleline)]
    private static partial Regex PitchPartsRegex();

    [GeneratedRegex(@"^~?[A-Za-z_][A-Za-z0-9_\-]*$")]
    private static partial Regex PlainReferenceRegex();

    [GeneratedRegex(@"(:\|:|:\||\|\||\|\.|\|)(\s+(?:break|pageBreak|noBreak))?\s*$")]
    private static partial Regex ClosingBarLineRegex();

    [GeneratedRegex(@"^(:\|:|\|:|\|\||\|\.)")]
    private static partial Regex OpeningBarLineRegex();

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex LineCommentRegex();

    [GeneratedRegex(@"\b(break|pageBreak|noBreak)\b")]
    private static partial Regex LineBreakWordRegex();

    /// <summary>The first note, rest or chord of a cell's music (a bare multi-bar <c>R</c> moves no running length and is not one).</summary>
    internal static SyntaxNode? FirstTimedLeaf(SyntaxNode cell)
        => cell.DescendantNodes().FirstOrDefault(n => n is NoteSyntax or ChordSyntax || (n is RestSyntax r && !r.ToString().TrimStart().StartsWith('R')));

    /// <summary>Where a length would be written on a leaf that has none, or null when it has one.</summary>
    internal static int? LengthGap(SyntaxNode leaf)
    {
        switch (leaf)
        {
            case NoteSyntax note when note.Duration == null:
                return note.Pitch.Span.Start + note.Pitch.Span.Length;
            case RestSyntax rest when rest.Duration == null:
                return InkEnd(rest.GetChild(0)!);
            case ChordSyntax chord when chord.Duration == null:
                // After the '>' and any octave marks on it.
                int end = -1;
                for (int i = 0; i < chord.SlotCount; i++)
                    if (chord.GetChild(i) is SyntaxTokenNode t && t.Width > 0)
                    {
                        if (t.Text == ">") end = t.Span.Start + t.Span.Length;
                        else if (end >= 0 && t.Text is "'" or ",") end = t.Span.Start + t.Span.Length;
                        else if (end >= 0) break;
                    }
                return end >= 0 ? end : null;
            default:
                return null;
        }
    }

    internal static string IndentOf(string source, int at)
    {
        int lineStart = source.LastIndexOf('\n', Math.Max(0, at - 1)) + 1;
        int i = lineStart;
        while (i < at && source[i] is ' ' or '\t') i++;
        return source[lineStart..i];
    }

    internal static IEnumerable<SyntaxNode> BodyItems(SyntaxNode body)
    {
        bool inBody = false;
        for (int i = 0; i < body.SlotCount; i++)
        {
            var child = body.GetChild(i);
            if (child == null)
                continue;
            if (child is SyntaxTokenNode { Kind: SyntaxKind.OpenBrace } && !inBody) { inBody = true; continue; }
            if (child is SyntaxTokenNode { Kind: SyntaxKind.CloseBrace } && inBody) break;
            if (inBody)
                yield return child;
        }
    }

    /// <summary>[just after a cell's opening brace, its closing brace's start): the first '{' of the
    /// cell's text and its last token, a '}' (a part's block holds its braces in a child node).</summary>
    internal static (int Start, int End) BodyRange(SyntaxNode body)
        => (OpenBraceEnd(body), LastToken(body) is { Kind: SyntaxKind.CloseBrace } close ? close.Span.Start : -1);

    internal static SyntaxTokenNode? OpenBrace(SyntaxNode body)
        => body.DescendantNodes().OfType<SyntaxTokenNode>().FirstOrDefault(t => t.Kind == SyntaxKind.OpenBrace && t.Width > 0);

    internal static int OpenBraceEnd(SyntaxNode body) => OpenBrace(body) is { } open ? open.Span.Start + open.Span.Length : -1;

    internal static int OpenBraceStart(SyntaxNode body) => OpenBrace(body)?.Span.Start ?? -1;

    internal static SyntaxTokenNode? LastToken(SyntaxNode node)
    {
        if (node is SyntaxTokenNode t)
            return t.Width > 0 ? t : null;
        for (int i = node.SlotCount - 1; i >= 0; i--)
            if (node.GetChild(i) is { } child && LastToken(child) is { } last)
                return last;
        return null;
    }

    internal static SyntaxTokenNode? FirstToken(SyntaxNode node)
    {
        if (node is SyntaxTokenNode t)
            return t.Width > 0 ? t : null;
        for (int i = 0; i < node.SlotCount; i++)
            if (node.GetChild(i) is { } child && FirstToken(child) is { } first)
                return first;
        return null;
    }

    internal static int InkStart(SyntaxNode node) => FirstToken(node)?.Span.Start ?? node.Span.Start;

    internal static int InkEnd(SyntaxNode node) => LastToken(node) is { } t ? t.Span.Start + t.Span.Length : node.Span.Start + node.Span.Length;

    internal readonly record struct Edit(int Start, int End, string Text);

    internal static string Apply(string source, List<Edit> edits)
    {
        var sb = new StringBuilder(source.Length + 256);
        int at = 0;
        foreach (var e in edits.Select((e, i) => (e, i)).OrderBy(x => x.e.Start).ThenBy(x => x.i).Select(x => x.e))
        {
            if (e.Start < at)
                continue;
            sb.Append(source, at, e.Start - at).Append(e.Text);
            at = e.End;
        }
        sb.Append(source, at, source.Length - at);
        return sb.ToString();
    }
}
