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

using LilySharp.Core.Syntax;

namespace LilySharp.Core.Playback;

/// <summary>
/// What is written on each note and chord that an expression map can play (owner's decisions 2026-12-01): its articulations, by
/// their canonical names (<see cref="Semantics.ExpressionMaps.TechniqueOf"/>), a tremolo (<c>c2:32</c>), and whether a slur holds
/// it. Looked up by a sounding note's source position (<c>MidiNote.SourcePos</c>: the note's, or a chord member's inside the chord).
/// </summary>
/// <remarks>A slur is followed in source order through each section's music: from the note its <c>(</c> follows to the one its
/// <c>)</c> follows, both in. A section starts with none open.</remarks>
internal sealed class NoteTechniques
{
    /// <summary>The marks of one written note or chord.</summary>
    public readonly record struct Marks(IReadOnlyList<string> Written, bool Tremolo, bool Legato);

    private static readonly Marks None = new([], false, false);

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

    public static NoteTechniques Of(SyntaxNode root)
    {
        var result = new NoteTechniques();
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
                    var written = node.ChildNodes().OfType<ArticulationSyntax>()
                        .Select(a => Semantics.ExpressionMaps.TechniqueOf(a.Type)).OfType<string>().Distinct().ToList();
                    bool tremolo = node is NoteSyntax n ? n.Tremolo != null : ((ChordSyntax)node).Tremolo != null;
                    result._sites.Add((node.Span.Start, node.Span.End, new Marks(written, tremolo, open > 0)));
                    last = result._sites.Count - 1;
                    break;
                // The slur marks stand beside the note in its music (a chord member's own, inside the chord, are not followed).
                case SlurSyntax slur when slur.Parent is not ChordSyntax:
                    if (slur.IsOpen)
                    {
                        open++;
                        if (last >= 0)
                            result._sites[last] = result._sites[last] with { Marks = result._sites[last].Marks with { Legato = true } };
                    }
                    else if (open > 0)
                        open--;
                    break;
            }
        }
        result._sites.Sort((a, b) => a.Start.CompareTo(b.Start));
        return result;
    }
}
