// This file is part of Lily#.
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// Lily# is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// Lily# is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Svg.Collector;

/// <summary>
/// The percent marks a shared staff cannot draw as a sign: those of one part of a
/// <c>condensedStaff</c> (or a <c>combinedStaff</c>) in a bar where another of its parts
/// writes music of its own.
/// </summary>
/// <remarks>
/// A percent sign stands for the whole bar of its STAFF: the page draws it at the bar's middle
/// and leaves out everything else the staff holds there. With one part's <c>%</c> beside the
/// other's notes on a condensed staff, the other part's notes were left out too — its slur and
/// its tuplet bracket drawn over an empty bar (grammar evaluation 3, 2026-11-13, a string
/// quartet's two violins). LILYSHARP-OWN: such a mark is written out — the bars it repeats,
/// drawn again as notes — and the sign is kept for the bars EVERY part of the staff that plays
/// the section marks.
/// <para>
/// Read off the syntax, by bar: a part's marks stand in the bars <see cref="MeasureModel.Split"/>
/// puts them in, counted from its section's start. A mark inside a phrase body the part plays
/// is the part's mark at that reference (its text is no bar of one part, so it is known by the
/// references it is played through); until session 1409 it was not looked at and stood as a
/// sign over the other part's bar (Lab sessions/p1409/ph c1).
/// </para>
/// </remarks>
internal static class CondensedPercents
{
    /// <summary>The source starts of the marks to write out under <paramref name="spec"/>;
    /// empty when the score shares no staff or no shared part writes a mark.</summary>
    /// <param name="inPhrases">The marks to write out that stand inside a phrase body a part
    /// plays, by the references they are played through and their source start (the address
    /// <see cref="MeasureModel.Split"/> gives them); null when there are none.</param>
    public static HashSet<int> WrittenOut(SyntaxNode root, RenderSpec spec,
        out HashSet<(string Chain, int Start)>? inPhrases)
    {
        inPhrases = null;
        var writtenOut = new HashSet<int>();
        var staves = new List<IReadOnlyList<string>>();
        void Gather(IEnumerable<RenderItemSpec> items)
        {
            foreach (var item in items)
                switch (item)
                {
                    case CondensedStaffSpec c when c.PartNames.Length > 1: staves.Add(c.PartNames); break;
                    case CombinedStaffSpec c when c.PartNames.Length > 1: staves.Add(c.PartNames); break;
                    case GrandStaffRenderSpec g: Gather(g.GrandStaff.Members); break;
                }
        }
        Gather(spec.Items);
        if (staves.Count == 0 || !root.DescendantNodesOfKinds(SyntaxKind.PercentMarkItem).Any())
            return writtenOut;

        // Each part's marks, by section: the bars of the section each mark covers.
        var phrases = SectionBarCounts.PhraseBodies(root);
        var marked = new Dictionary<(string Section, string Part), List<(string Chain, int Start, int First, int Last)>>();
        foreach (var voice in SectionBarCounts.SemanticVoices(root, phrases))
        {
            string? part = voice.Container switch
            {
                PartBlockSyntax block => block.Name,
                SectionDeclarationSyntax { Parent: PartDeclarationSyntax owner } => owner.Name.Text,
                _ => null,
            };
            if (voice.IsChords || part == null || !staves.Any(s => s.Contains(part)))
                continue;
            if (!marked.TryGetValue((voice.SectionName, part), out var marks))
                marked[(voice.SectionName, part)] = marks = new();
            // (The walk reports each mark with the bars it covers — a phrase's too, at the
            // reference the part plays it through; a beat repeat's marks cover no bar.)
            MeasureModel.Split(voice.Container, phrases, marks: marks);
        }

        HashSet<(string Chain, int Start)>? phraseMarks = null;
        bool IsOut((string Chain, int Start, int First, int Last) mark)
            => mark.Chain.Length == 0
                ? writtenOut.Contains(mark.Start)
                : phraseMarks?.Contains((mark.Chain, mark.Start)) == true;
        // To a fixed point, as a span's voices are (below): a mark written out is notes, music
        // of its own, to the other parts — `%2` beside `f'1 | %` writes the `%2` out for the
        // f', and its second bar then writes out the `%`, whose sign would hide it (until
        // session 1410 the `%` stood, over the g'' of the bar written out: Lab sessions/p1410/px k1).
        for (bool grew = true; grew;)
        {
            grew = false;
            foreach (var staff in staves)
                foreach (var ((section, part), marks) in marked)
                {
                    if (!staff.Contains(part))
                        continue;
                    foreach (string other in staff)
                    {
                        if (other == part || !marked.TryGetValue((section, other), out var theirs))
                            continue;
                        foreach (var mark in marks)
                        {
                            if (IsOut(mark))
                                continue;
                            for (int bar = mark.First; bar <= mark.Last; bar++)
                                if (!theirs.Any(t => bar >= t.First && bar <= t.Last && !IsOut(t)))
                                {
                                    // (Another turn only for a mark that is new to its set.)
                                    grew |= mark.Chain.Length == 0
                                        ? writtenOut.Add(mark.Start)
                                        : (phraseMarks ??= new()).Add((mark.Chain, mark.Start));
                                    break;
                                }
                        }
                    }
                }
        }
        inPhrases = phraseMarks;
        return writtenOut;
    }

    /// <summary>
    /// Adds the marks one voice of a <c>voice { } { }</c> span writes in a bar where another
    /// of its voices writes music of its own: the same staff, shared the same way, so the same
    /// rule — the mark is written out, and the sign is kept for the bars every voice marks.
    /// </summary>
    /// <remarks>
    /// Until session 1408 the sign stood and the other voice's notes were left out with the
    /// rest of the staff's bar (<c>voice { c''1 | % | } { c'2 d'2 | e'1 | }</c> drew no e'),
    /// while the sound and the exports had them. LilyPond 2.26.0 draws the sign at the bar's
    /// middle AND the other voice's notes, the one over the other (Lab sessions/p1408/pc/ly
    /// v1, v2) — LILYSHARP-OWN, as on a condensed staff. A drum chart's lines are merged by
    /// limb and are left alone: the chart already draws one line's mark as notes beside
    /// another's music (pc/d1), so the test for it below has NO OBSERVER (session 1408's poison
    /// V6).
    /// <para>
    /// A mark inside a phrase body a voice plays is that voice's mark too, at the bars the
    /// phrase lands in (<c>voice { riff } { c'2 d'2 | e'1 | }</c> with <c>phrase riff { c''1 | % | }</c>
    /// drew no e' until session 1409, Lab sessions/p1409/ph). The same text is another mark at
    /// another reference, so these are told apart by the references they are played through —
    /// <paramref name="inPhrases"/>, the address <see cref="MeasureModel.Split"/> gives them,
    /// counted from the span's voice — and the phrase keeps its sign wherever no other voice
    /// writes music beside it.
    /// </para>
    /// </remarks>
    public static HashSet<int>? AddVoiceSpanMarks(SyntaxNode root, HashSet<int>? writtenOut,
        ref HashSet<(string Chain, int Start)>? inPhrases)
    {
        HashSet<ParallelExpressionSyntax>? spans = null;
        bool markInAPhrase = false;
        // (Asked on every keystroke: the green finder, which builds no index of the book —
        // KeystrokeStaysRedFreeTests.)
        foreach (var mark in root.KindSites(SyntaxKind.PercentMarkItem))
            for (var up = mark.Parent; up != null; up = up.Parent)
                if (up is ParallelExpressionSyntax { IsDrums: false } span)
                    (spans ??= new()).Add(span);
                else if (up is PhraseDeclarationSyntax or VariableDeclarationSyntax)
                    markInAPhrase = true;
        // A phrase's mark is a mark of every span voice that plays the phrase: each span a
        // reference stands in is asked (the walk below finds the marks, or none).
        if (markInAPhrase)
            foreach (var reference in root.KindSites(SyntaxKind.VariableReference))
                for (var up = reference.Parent; up != null; up = up.Parent)
                    if (up is ParallelExpressionSyntax { IsDrums: false } span)
                        (spans ??= new()).Add(span);
        if (spans == null)
            return writtenOut;

        var phrases = SectionBarCounts.PhraseBodies(root);
        var phraseMarks = inPhrases;
        bool IsOut((string Chain, int Start, int First, int Last) mark)
            => mark.Chain.Length == 0
                ? writtenOut?.Contains(mark.Start) == true
                : phraseMarks?.Contains((mark.Chain, mark.Start)) == true;
        foreach (var span in spans)
        {
            // Each voice's bars, and the bars of the span each of its marks covers — the marks
            // of the phrases it plays too, each at the reference it is played through.
            var voices = new List<(int Bars, List<(string Chain, int Start, int First, int Last)> Marks, List<bool> Empty)>();
            foreach (var voice in span.Voices)
            {
                var marks = new List<(string Chain, int Start, int First, int Last)>();
                var bars = MeasureModel.Split(voice, phrases, marks: marks);
                voices.Add((bars.Count, marks, bars.ConvertAll(b => b.IsEmpty)));
            }
            // To a fixed point: a mark written out is notes, music of its own, to the others
            // (`%2` beside `f'1 | %`: the first bar writes the `%2` out, and its second bar
            // then writes out the `%`).
            for (bool grew = true; grew;)
            {
                grew = false;
                for (int v = 0; v < voices.Count; v++)
                    foreach (var mark in voices[v].Marks)
                    {
                        if (IsOut(mark))
                            continue;
                        for (int w = 0; w < voices.Count && !grew; w++)
                        {
                            if (w == v)
                                continue;
                            // (A bar the other voice does not reach, or leaves empty, is no music of its own.)
                            for (int bar = mark.First; bar <= mark.Last && bar < voices[w].Bars; bar++)
                                if (!voices[w].Empty[bar] && !voices[w].Marks.Any(t =>
                                        bar >= t.First && bar <= t.Last && !IsOut(t)))
                                {
                                    // (Another turn only for a mark that is new to its set.)
                                    grew = mark.Chain.Length == 0
                                        ? (writtenOut ??= new()).Add(mark.Start)
                                        : (phraseMarks ??= new()).Add((mark.Chain, mark.Start));
                                    break;
                                }
                        }
                    }
            }
        }
        inPhrases = phraseMarks;
        return writtenOut;
    }
}
