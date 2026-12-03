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
using LilySharp.Core.Music;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

/// <summary>
/// The scale step (Ctrl+Shift+Up / Ctrl+Shift+Down): a note, a chord member, or every member of
/// a chord moves to the next tone of the key in force, up or down. Until 2026-10-16 it moved a
/// semitone (owner's decision 2026-10-15); the owner then asked for the key's tones only
/// ("半音で動くのではなく、現在のkeyの上にある音だけにして") — the file and its names
/// (<c>semitone</c>, <c>stepSemitoneUp</c>) keep the old word.
/// </summary>
/// <remarks>
/// <para>
/// THE SCALE is the signature's: a <c>minor</c> key walks its natural minor — A minor the
/// notes of C major (owner's decision 2026-10-27, reversing the leading tone walked besides from
/// 2026-10-16: g is far commoner than gis in minor-key music, pop and classical alike, and a stop
/// off the signature cost a press at every step past it; gis is written). A church mode walks its
/// own signature, a <c>key custom …</c> the steps it writes. Each tone is spelled as
/// the signature spells it — in F major a steps up to <c>bes</c>, in G major e up to
/// <c>fis</c>. A note off the scale steps to the nearest tone of it in the direction asked
/// (<c>cis</c> in C major: Up <c>d</c>, Down <c>c</c>).
/// </para>
/// <para>
/// THE KEY IN FORCE is read from the source, not the collector (Lily#'s choice: the spelling
/// is the writer's, before any transpose): the last <c>key</c> written before the note in the
/// music around it, else its section's, else its part declaration's, else the file's; none
/// reads as C major.
/// </para>
/// <para>
/// THE PITCH IS KEPT (owner's decision 2026-10-15): the stepped note sounds exactly the scale
/// tone next to where it was. A new letter can change the octave a note resolves to —
/// <c>b'</c> → <c>c''</c> in absolute octaves; <c>f b</c> → <c>f c'</c> in relative ones, where
/// the nearest c is below the f — so each stepped pitch gets the marks that take it to the octave
/// it should sound in, read off one walk of the compiler (<see cref="SemitoneEdits"/>). The notes
/// after it follow as they will, as after an octave step. A note no score resolves keeps its marks.
/// </para>
/// <para>
/// A CHORD AS A WHOLE (the caret on its <c>&gt;</c> or its duration) INVERTS instead (owner's
/// decision 2026-10-16): Up raises its lowest-sounding member an octave, Down lowers its
/// highest, and the other members are held at their pitches by the same mark correction —
/// in relative octaves each hangs on the one before it. The notes after the chord follow as
/// they will.
/// </para>
/// <para>
/// Not stepped (handled, no edit, a status-bar word): a scale-degree member and a
/// quarter-tone pitch. An <c>@chord</c> or a <c>chords</c> row entry steps its shape as with
/// the octave keys.
/// </para>
/// </remarks>
public static partial class NoteStepper
{
    /// <summary>The status-bar word for a target the semitone step leaves alone.</summary>
    private const string SemitoneRefusal =
        "a scale degree or a quarter tone moves by octave only (Ctrl+Shift+PageUp / PageDown)";

    /// <summary>The pitches a semitone step of <paramref name="t"/> moves: a note's pitch, a
    /// member, or every pitch member of a chord or an arpeggio — never a scale degree or a
    /// quarter tone.</summary>
    private static List<PitchSyntax> SemitonePitches(Target t)
    {
        IEnumerable<SyntaxNode> nodes = t.Kind switch
        {
            TargetKind.Note => [((NoteSyntax)t.Node).Pitch],
            TargetKind.Member => [t.Node],
            _ => MembersOf(t.Node),
        };
        return [.. nodes.OfType<PitchSyntax>().Where(p => p.BaseName != '\0' && p.QuarterOffset == 0)];
    }

    /// <summary>
    /// The edits of a key step of <paramref name="pitches"/> and of the inversion of
    /// <paramref name="inverted"/>, merged with <paramref name="others"/> (sorted, not
    /// overlapping them), and a status-bar message (or null). Each pitch is respelled
    /// (<see cref="Respell"/>); each inverted chord's lowest member goes an octave up
    /// (<paramref name="dir"/> &gt; 0), or its highest an octave down (<see cref="Inversion"/>).
    /// Each then gets the octave marks that make it sound where it should — the stepped ones at
    /// their new tone, an inverted chord's other members where they were (the type's remarks).
    /// <paramref name="expand"/> is the step's.
    /// </summary>
    private static (List<Edit> Edits, string? Message) SemitoneEdits(string text, SyntaxTree tree,
        IReadOnlyList<Edit> others, IReadOnlyList<PitchSyntax> pitches, IReadOnlyList<SyntaxNode> inverted,
        int dir, Func<string, SyntaxTree>? expand)
    {
        bool longFlats = WritesLongFlats(tree);
        var before = WrittenOctaves(text, tree, expand);
        string? message = null;
        // Each moved pitch: its new name, and the octaves its new letter lies from the old one's (b up to c: 1).
        var moves = new List<(PitchSyntax P, string Name, int Octaves)>();
        foreach (var p in pitches)
        {
            var (name, _, octaves) = Respell(p, dir, longFlats);
            moves.Add((p, name, octaves));
        }
        foreach (var chord in inverted)
        {
            var members = MembersOf(chord).OfType<PitchSyntax>()
                .Where(m => m.BaseName != '\0' && !moves.Any(x => x.P.SourceStart == m.SourceStart)).ToList();
            if (Inversion(members, before, dir) is not { } pick)
            {
                message ??= "the chord's pitches are not known - step its members instead";
                continue;
            }
            foreach (var m in members)
            {
                bool moved = m.SourceStart == pick.SourceStart;
                moves.Add((m, text[m.SourceStart..NameEnd(m)], moved ? dir : 0));
            }
            message ??= $"{text[pick.SourceStart..NameEnd(pick)]}: an octave {(dir > 0 ? "up - the lowest" : "down - the highest")} of the chord";
        }
        var extra = new int[moves.Count];

        List<Edit> Build()
        {
            var list = new List<Edit>(others);
            for (int i = 0; i < moves.Count; i++)
            {
                var (p, name, _) = moves[i];
                int nameEnd = NameEnd(p);
                if (extra[i] == 0 && text[p.SourceStart..nameEnd] == name)
                    continue;
                list.Add(extra[i] == 0
                    ? new Edit(p.SourceStart, nameEnd, name)
                    : new Edit(p.SourceStart, MarksEnd(text, nameEnd), name + Marks(p.OctaveOffset + extra[i])));
            }
            list.Sort((a, b) => a.Start.CompareTo(b.Start));
            return list;
        }

        var edits = Build();
        if (before.Count == 0)
            return (edits, message);
        // ONE walk of the renamed text (owner's report 2026-12-04: a whole melody selected took seconds and came back
        // with thousands of '): each moved pitch is held at the octave it should sound in, and its marks become what
        // takes it there from the octave the walk resolved it to. In relative octaves each note hangs on the one
        // before, so the next one then reads the frame the finished text gives it. Until then every note was
        // corrected at once, round after round, from a walk where the ones before it were still wrong — and in a
        // relative line each round's corrections compounded.
        var at = new Dictionary<int, int>();
        for (int i = 0; i < moves.Count; i++)
            at.TryAdd(MapThrough(edits, moves[i].P.SourceStart), i);
        var settled = new bool[moves.Count];
        string renamedText = Apply(text, edits);
        var renamed = expand?.Invoke(renamedText) ?? SyntaxTree.Parse(renamedText);
        string source = renamed.Text;
        bool walked = OctaveModeConverter.Walk(renamed, (pos, octave) =>
        {
            if (!at.TryGetValue(SkipSpace(source, pos), out int i)
                || !before.TryGetValue(moves[i].P.SourceStart, out int was))
                return octave;
            int wanted = was + moves[i].Octaves;
            if (!settled[i])
            {
                // (a note played more than once — a phrase used again — keeps what its first play asks)
                extra[i] = wanted - octave;
                settled[i] = true;
            }
            return wanted;
        });
        return (walked ? Build() : edits, message);
    }

    /// <summary>The first character at or after <paramref name="p"/> that is not a space.</summary>
    private static int SkipSpace(string source, int p)
    {
        while (p < source.Length && char.IsWhiteSpace(source[p]))
            p++;
        return p;
    }

    /// <summary>The member an inversion moves: the lowest sounding (<paramref name="dir"/> &gt; 0)
    /// or the highest, the first written of equals; null when a member's octave is unknown.</summary>
    private static PitchSyntax? Inversion(List<PitchSyntax> members, Dictionary<int, int> octaves, int dir)
    {
        if (members.Count == 0 || members.Any(m => !octaves.ContainsKey(m.SourceStart)))
            return null;
        int Midi(PitchSyntax m) => RelativeOctave.StepToMidi(KeySpelling.StepOf(m.BaseName), m.AccidentalOffset, octaves[m.SourceStart]);
        return dir > 0 ? members.MinBy(Midi) : members.MaxBy(Midi);
    }

    /// <summary>The octave the walk resolves each written pitch to, at its first character — the
    /// writer's octave, before a part's transpose (what the collector's <c>OctaveOverride</c> sees),
    /// a note played more than once its first play's; empty when the text does not collect.</summary>
    private static Dictionary<int, int> WrittenOctaves(string text, SyntaxTree? tree, Func<string, SyntaxTree>? expand)
    {
        var map = new Dictionary<int, int>();
        try
        {
            var resolved = expand?.Invoke(text) ?? tree ?? SyntaxTree.Parse(text);
            string source = resolved.Text;
            if (!OctaveModeConverter.Walk(resolved, (pos, octave) => { map.TryAdd(SkipSpace(source, pos), octave); return octave; }))
                map.Clear();
        }
        catch (Exception)
        {
            // A text the step breaks keeps the marks it has.
        }
        return map;
    }

    /// <summary><paramref name="net"/> octave marks: that many <c>'</c>, or <c>,</c> below zero.</summary>
    private static string Marks(int net) => net >= 0 ? new string('\'', net) : new string(',', -net);

    /// <summary>Whether the file spells e-flat and a-flat <c>ees</c> / <c>aes</c> rather than
    /// LilyPond's contractions <c>es</c> / <c>as</c>: the step writes the file's way, the
    /// language's canonical <c>ees</c> / <c>aes</c> unless only the contractions are written.</summary>
    private static bool WritesLongFlats(SyntaxTree tree)
    {
        bool contracted = false;
        foreach (var p in tree.GetNodes<PitchSyntax>())
            switch (p.PitchToken.Text)
            {
                case "ees" or "aes" or "eeses" or "aeses":
                    return true;
                case "es" or "as" or "eses" or "ases":
                    contracted = true;
                    break;
            }
        return !contracted;
    }

    /// <summary>The scale tone <paramref name="p"/> steps to, up (<paramref name="dir"/> &gt; 0)
    /// or down, in the key in force (the type's remarks): its name, as the signature spells it,
    /// how many semitones it lies from <paramref name="p"/>, and the octaves its letter lies from
    /// <paramref name="p"/>'s (b up to c: 1; ces down from c: 0, the same letter's octave).</summary>
    private static (string Name, int Delta, int Octaves) Respell(PitchSyntax p, int dir, bool longFlats)
    {
        var tones = KeyInForce(p);
        // In semitones above the letter's C, so ces is -1 and bis 12.
        int was = RelativeOctave.StepSemitoneOf(KeySpelling.StepOf(p.BaseName)) + p.AccidentalOffset;
        (int Step, int Alter, int Value)? best = null;
        for (int octave = -1; octave <= 1; octave++)
            foreach (var (s, a) in tones)
            {
                int value = RelativeOctave.StepSemitoneOf(s) + a + 12 * octave;
                if (dir > 0 ? value <= was : value >= was)
                    continue;
                if (best is not { } b || (dir > 0 ? value < b.Value : value > b.Value))
                    best = (s, a, value);
            }
        var (step, alter, to) = best!.Value;
        return (NameOf(step, alter, longFlats), to - was, (to - RelativeOctave.StepSemitoneOf(step) - alter) / 12);
    }

    /// <summary>A pitch name in the language's Dutch names: <c>fis</c>, <c>bes</c>, <c>ees</c>
    /// (or <c>es</c> when <paramref name="longFlats"/> is false), <c>cisis</c>.</summary>
    private static string NameOf(int step, int alter, bool longFlats)
    {
        char letter = "cdefgab"[step];
        if (alter < 0 && !longFlats && letter is 'e' or 'a')
            return letter + (alter == -1 ? "s" : "ses");
        return letter + alter switch
        {
            2 => "isis",
            1 => "is",
            -1 => "es",
            -2 => "eses",
            _ => "",
        };
    }

    /// <summary>The tones the step walks at <paramref name="node"/> (the type's remarks), each a
    /// step (C to B) and its alteration: the signature's seven — a custom key's as written, the
    /// others' from their sharps (a <c>minor</c> key's natural minor).</summary>
    private static List<(int Step, int Alter)> KeyInForce(SyntaxNode node)
    {
        var alterations = new int[7];
        var key = WrittenKeyAt(node);
        if (key is { IsCustom: true })
        {
            foreach (var (step, alter) in key.CustomAlterations)
                if (step >= 0)
                    alterations[step] = alter;
        }
        else if (key != null && key.GetChild(2) is PitchSyntax { BaseName: not '\0' } tonic)
        {
            string mode = key.GetChild(3) is SyntaxTokenNode m && m.Text.Length > 0 ? m.Text.ToLowerInvariant() : "major";
            if (KeySpelling.SharpsFor(tonic.PitchName, mode) is int sharps)
                for (int s = 0; s < 7; s++)
                    alterations[s] = KeySpelling.Alteration(s, sharps);
        }
        var tones = new List<(int, int)>();
        for (int s = 0; s < 7; s++)
            tones.Add((s, alterations[s]));
        return tones;
    }

    /// <summary>The <c>key</c> written for <paramref name="node"/>: the last one before it among
    /// the children of each block around it, nearest block first; at the top, its part
    /// declaration's, then the file's.</summary>
    private static KeySignatureSyntax? WrittenKeyAt(SyntaxNode node)
    {
        var child = node;
        while (child.Parent is { } parent)
        {
            if (parent.Parent == null && PartOf(node) is { } part)
                foreach (var declaration in parent.DescendantNodes<PartDeclarationSyntax>())
                    if (declaration.Name.Text == part
                        && declaration.DescendantNodes<KeySignatureSyntax>().FirstOrDefault() is { } partKey)
                        return partKey;
            KeySignatureSyntax? last = null;
            foreach (var c in parent.ChildNodes())
            {
                if (c.SourceStart >= child.SourceStart)
                    break;
                if (c is KeySignatureSyntax k)
                    last = k;
            }
            if (last != null)
                return last;
            child = parent;
        }
        return null;
    }
}
