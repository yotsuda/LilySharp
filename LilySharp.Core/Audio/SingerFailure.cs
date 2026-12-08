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
using System.Text.RegularExpressions;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Audio;

/// <summary>
/// What is said when a singing engine FAILS on a voice it agreed to sing (owner, 2026-11-13,
/// kaze.lys: "alt is not sung (Failed to load phrase data); its instrument plays" named no
/// line, no cause and no place, and the editor showed the engine's words for eight seconds in
/// the status bar): which voice and singer line, what happened in plain words where the
/// engine's message is one Lily# knows, where to look when Lily# can tell, and the engine's
/// own message, as it gave it, at the end. LILYSHARP-OWN.
/// </summary>
/// <remarks>
/// Read off Cantoria's data, never its wording (<see cref="EngineSaid"/>; <c>cantoria sing
/// --json</c>; docs/singing-design.md, "What the engine says, as data"). The editor says the same
/// causes (<c>editors/vscode/src/singerCore.ts</c>, <c>singerFailureCause</c>).
/// </remarks>
public static partial class SingerFailure
{
    /// <summary>
    /// The plain cause of <paramref name="problem"/> by its kind, or null for a kind Lily# has no
    /// words of its own for (its sentence is then shown as the engine said it). A syllable the
    /// voice has no sound for (owner's report 2026-11-19, Moon-on-the-River.lys) is named by the
    /// voice's own note; its phonemes written by the file (<c>병[/pp.yeo/]</c>, session 1375) have
    /// another remedy than other words. The editor's <c>singerFailureCause</c> says the same.
    /// </summary>
    public static string? Cause(EngineSaid? problem, Midi.SungVoice? voice = null)
    {
        switch (problem?.Kind)
        {
            case "phrase-failed":
                return "NEUTRINO could not make a phrase out of the notes it was given (seen when a phrase begins on a held note with no syllable, or a syllable is not one it has a sound for)";
            case "engine-not-started":
                return "the engine's program did not start";
            case "engine-timeout":
                return "the engine took too long and was given up";
            case "no-sound":
                string syllable = voice != null && NoteOf(problem.Notes, voice) is { } n && voice.Notes[n].Lyric is { } l
                    ? $"the syllable \"{l}\"" : "a syllable";
                return problem.Written != null && problem.Phoneme != null
                    ? $"the phonemes written on {syllable} are not all the voice's own: it has no \"{problem.Phoneme}\" - write its own symbols in the [/…/] there, or give the singer line another voice"
                    : $"the voice has no sound for {syllable} (its models were not taught a phoneme the syllable needs): write other words there, or give the singer line another voice";
            default:
                return null;
        }
    }

    /// <summary>The first of <paramref name="notes"/> (places in the score sent: the voice's own
    /// notes, one for one) that is the voice's, or null.</summary>
    private static int? NoteOf(IReadOnlyList<int> notes, Midi.SungVoice voice)
        => notes.Count > 0 && notes[0] >= 0 && notes[0] < voice.Notes.Count ? notes[0] : null;

    /// <summary>The source offset of the note under the syllable the voice has no sound for
    /// (<c>no-sound</c>), or null: another kind, or a note the voice does not have.</summary>
    public static int? UnsungAt(EngineSaid? problem, Midi.SungVoice voice)
        => problem?.Kind == "no-sound" && NoteOf(problem.Notes, voice) is { } n ? voice.Notes[n].SourcePos : null;

    /// <summary>The source offset of the first note a thing said is about (a syllable left silent,
    /// a setting out of range there), or null where it is about no note of the voice.</summary>
    public static int? FirstAt(EngineSaid said, Midi.SungVoice voice)
        => NoteOf(said.Notes, voice) is { } n ? voice.Notes[n].SourcePos : null;

    /// <summary>
    /// The sentence: <paramref name="who"/> (the voice, with its singer line where known) is not
    /// sung, why in plain words when the kind is known, where to look first
    /// (<paramref name="place"/>, or null), and the engine's sentence verbatim at the end.
    /// </summary>
    public static string Sentence(string who, EngineSaid? problem, string? place = null, Midi.SungVoice? voice = null)
    {
        string said = string.IsNullOrWhiteSpace(problem?.Message) ? "nothing" : problem.Message.Trim();
        string look = place == null ? "" : $" Look first at {place}.";
        return Cause(problem, voice) is { } cause
            ? $"{who} is not sung: {cause}. Its instrument plays instead.{look} The engine said: {said}"
            : $"{who} is not sung; its instrument plays instead.{look} The engine said: {said}";
    }

    /// <summary>
    /// Where a source offset is, for a reader of the file: its line, and the section and the bar
    /// of its block there, counted on the bar lines written (<c>R*4</c> is four) — "line 229
    /// (section Verse3, bar 11)". The bar is the WRITTEN one, not the page's number: a repeat
    /// and a pickup do not move it. Null for an offset outside <paramref name="text"/>.
    /// </summary>
    public static string? PlaceOf(SyntaxNode root, string text, int offset)
    {
        if (offset < 0 || offset >= text.Length)
            return null;
        int line = 1 + text.AsSpan(0, offset).Count('\n');
        var section = root.DescendantNodes<SectionDeclarationSyntax>()
            .Where(s => s.Span.Start <= offset && offset < s.Span.End)
            .OrderBy(s => s.Span.Length).FirstOrDefault();
        if (section == null)
            return $"line {line}";
        // The block the offset is in: back to the brace that opens it.
        int open = offset, depth = 0;
        while (open > section.Span.Start)
        {
            open--;
            if (text[open] == '}') depth++;
            else if (text[open] == '{' && depth-- == 0) break;
        }
        string before = LineCommentRegex().Replace(text[open..offset], "").TrimStart('{', ' ', '\t', '\r', '\n');
        // One bar line a run (`||`, `|.`, `:|:`); a `|:` that opens the block ends no bar.
        int bar = 1 + BarLineRegex().Matches(before).Count(m => m.Index > 0)
            + CountedRestRegex().Matches(before).Sum(m => Math.Max(0, int.Parse(m.Groups[1].Value) - 1));
        return $"line {line} (section {section.SectionName}, bar {bar})";
    }

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex LineCommentRegex();

    [GeneratedRegex(@":?\|[|.:]*")]
    private static partial Regex BarLineRegex();

    [GeneratedRegex(@"\bR\*(\d+)")]
    private static partial Regex CountedRestRegex();

    /// <summary>A voice's own warning (<see cref="Midi.SungVoice.Warnings"/>) with where its
    /// first syllable stands (<see cref="Midi.SungVoice.WarningAt"/>).</summary>
    public static string WithPlace(string warning, string? place)
        => place == null || warning.StartsWith(Midi.SungVoices.SungAsKana, StringComparison.Ordinal) ? warning : $"{warning} — the first at {place}";
}
