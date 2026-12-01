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

using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Playback;

/// <summary>
/// The techniques each written note or chord is played with, for an expression map (owner's decisions 2026-12-01): its
/// articulations (canonical names, <see cref="ExpressionMaps.TechniqueOf"/>), a tremolo (<c>c2:32</c>), a slur holding it, the
/// playing-technique words held (<see cref="PlayingTechniques"/>: <c>@pizz</c> until <c>@arco</c>) and the library's technique
/// held (<c>@tech("…")</c> until another or <c>@!tech</c>). Looked up by a sounding note's source position
/// (<c>MidiNote.SourcePos</c>: the note's, or a chord member's inside the chord).
/// </summary>
/// <remarks>Followed in the order the music is WRITTEN, part by part down the file (as ChordFingeringValidator reads a pizz.):
/// the played order of a piece written in order. A slur is followed through each section's music, from the note its <c>(</c>
/// follows to the one its <c>)</c> follows; a section starts with none open. The words and <c>@tech</c> hold across sections.</remarks>
internal sealed class NoteTechniques
{
    /// <summary>What one written note or chord is played with: the techniques on (natural aside) and the library's held.</summary>
    public readonly record struct Marks(IReadOnlySet<string> On, IReadOnlyList<string> Written, string? Tech);

    private static readonly Marks None = new(new HashSet<string>(), [], null);

    private readonly List<(int Start, int End, Marks Marks)> _sites = [];

    private NoteTechniques() { }

    /// <summary>The marks of the note or chord at <paramref name="sourcePos"/> (the innermost that holds it); none when nothing is.</summary>
    public Marks At(int sourcePos)
    {
        if (sourcePos < 0)
            return None;
        int lo = 0, hi = _sites.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (_sites[mid].Start <= sourcePos) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        for (int i = found; i >= 0 && i > found - 4; i--)
            if (sourcePos >= _sites[i].Start && sourcePos < _sites[i].End)
                return _sites[i].Marks;
        return None;
    }

    private sealed class Held
    {
        public readonly Dictionary<string, string> Lines = new(StringComparer.Ordinal);
        public string? Tech;
    }

    public static NoteTechniques Of(SyntaxNode root)
    {
        var result = new NoteTechniques();
        var held = new Dictionary<string, Held>(StringComparer.Ordinal);
        int open = 0;
        int last = -1;
        foreach (var node in root.DescendantNodesOfKinds(SyntaxKind.SectionDeclaration, SyntaxKind.Note, SyntaxKind.Chord, SyntaxKind.Slur))
        {
            switch (node)
            {
                case SectionDeclarationSyntax:
                    open = 0;
                    last = -1;
                    break;
                case NoteSyntax or ChordSyntax:
                {
                    string part = PartOf(node);
                    if (!held.TryGetValue(part, out var h))
                        held[part] = h = new Held();
                    var written = new List<string>();
                    foreach (var mark in node.ChildNodes())
                    {
                        switch (mark)
                        {
                            case ArticulationSyntax a when PlayingTechniques.Of(a.Name) is { } word:
                                foreach (var line in PlayingTechniques.LinesEndedBy(word))
                                    h.Lines.Remove(line);
                                if (!word.Ends)
                                    h.Lines[word.Line] = word.Name;
                                break;
                            case ArticulationSyntax a when ExpressionMaps.TechniqueOf(a.Type) is { } t:
                                if (!written.Contains(t))
                                    written.Add(t);
                                break;
                            case MusicMarkSyntax m when AnnotationValues.Tech(m) is { } tech:
                                h.Tech = tech;
                                break;
                            case MusicMarkSyntax m when AnnotationValues.IsTechEnd(m):
                                h.Tech = null;
                                break;
                        }
                    }
                    var on = new HashSet<string>(written, StringComparer.Ordinal);
                    on.UnionWith(h.Lines.Values);
                    if (node is NoteSyntax { Tremolo: not null } || node is ChordSyntax { Tremolo: not null })
                        on.Add(ExpressionMaps.Tremolo);
                    if (open > 0)
                        on.Add(ExpressionMaps.Legato);
                    result._sites.Add((node.Span.Start, node.Span.End, new Marks(on, written, h.Tech)));
                    last = result._sites.Count - 1;
                    break;
                }
                // The slur marks stand beside the note in its music (a chord member's own, inside the chord, are not followed).
                case SlurSyntax slur when slur.Parent is not ChordSyntax:
                    if (slur.IsOpen)
                    {
                        open++;
                        if (last >= 0 && result._sites[last].Marks.On is HashSet<string> set)
                            set.Add(ExpressionMaps.Legato);
                    }
                    else if (open > 0)
                        open--;
                    break;
            }
        }
        result._sites.Sort((a, b) => a.Start.CompareTo(b.Start));
        return result;
    }

    private static string PartOf(SyntaxNode node)
    {
        for (var up = node.Parent; up != null; up = up.Parent)
            if (up is PartBlockSyntax b)
                return b.Name ?? "";
        return "";
    }
}
