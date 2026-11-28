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
using System.Linq;
using LilySharp.Core.Semantics;
using LilySharp.Core.Syntax;

namespace LilySharp.Core.Editing;

public static partial class NoteStepper
{
    /// <summary>What the semitone pair adds to or takes from a mix row's <c>volume</c>, in dB.</summary>
    public const double MixVolumeSmallStep = 1;

    /// <summary>…and the octave pair: 6 dB, twice or half the level — the fader's whole upper range
    /// (<see cref="MixPlan.MaxDb"/>).</summary>
    public const double MixVolumeBigStep = 6;

    /// <summary>The quietest level the step keys stop on before silence: the mixer's fader at 1 %
    /// (previewHtml.ts <c>dbOfPercent</c>; its next place down, 0 %, is <see cref="MixPlan.MinDb"/>).
    /// Owner 2026-11-28: the keys went "too far down" — a decibel at a time through -41 … -59,
    /// levels the fader never writes and no ear tells apart, sixty presses from the top.</summary>
    public const double MixVolumeQuietest = -40;

    /// <summary>What the semitone pair moves a mix row's <c>pan</c> by, of the 100 toward a speaker.</summary>
    public const int MixPanSmallStep = 1;

    /// <summary>…and the octave pair.</summary>
    public const int MixPanBigStep = 10;

    /// <summary>
    /// The step keys on a mix row's <c>volume</c> or <c>pan</c> (owner's request 2026-11-28: "volume
    /// と pan の数字の上で ctrl+shift+up/down で数字を増減"): Ctrl+Shift+Up / Down — the semitone
    /// pair — a decibel, or one of the pan's 100; Ctrl+Shift+PageUp / PageDown — the octave pair —
    /// <see cref="MixVolumeBigStep"/> dB, or <see cref="MixPanBigStep"/>. The small step on the small
    /// key, as a <c>tempo</c>'s number (NoteStepper.Tempo.cs).
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>The caret (or a selection) on the value, touching its end included, or on its key
    /// (<c>volume</c>, <c>pan</c>): a key has one value.</item>
    /// <item>A volume keeps what it has after the point (<c>-3.5dB</c> → <c>-2.5dB</c>) and stops at
    /// the fader's ends (<see cref="MixPlan.MinDb"/>, silent, and <see cref="MixPlan.MaxDb"/>): the
    /// large step stops ON an end, and then the keys say so. Below <see cref="MixVolumeQuietest"/>
    /// the next step down is silence, as the fader's 1 % → 0 % (<see cref="MixVolumeStep"/>).</item>
    /// <item>A pan moves as the mixer's slider does — Up toward the RIGHT speaker, Down toward the
    /// left, through <c>C</c>: <c>2L</c> → <c>1L</c> → <c>C</c> → <c>1R</c>. LILYSHARP-OWN: "the
    /// number grows" has no reading at <c>C</c>, and would turn round there.</item>
    /// <item>Wherever the block stands: a named mix, a score's own rows (<c>mix stage { … }</c>
    /// among its items).</item>
    /// <item>A value that cannot be read (<c>-3db</c>, <c>120R</c>) is on the key but steps
    /// nothing, and the status bar says what a value looks like.</item>
    /// </list>
    /// Null when the selection is on neither: the step goes on as before.
    /// </remarks>
    private static StepResult? MixStep(SyntaxTree tree, int start, int end, int dir, bool small)
    {
        foreach (var mix in tree.GetNodes<MixDeclarationSyntax>())
        {
            if (start < mix.Span.Start || end > mix.Span.End)
                continue;
            var words = MixPlanReader.WordsOf(mix);
            for (int i = 0; i < words.Count; i++)
            {
                var word = words[i];
                if (word.Key == null || start < word.Span.Start || end > word.Span.End)
                    continue;
                // On a line's switch: Up (either pair) is `on`, Down `off` — two ends, no turning round
                // (owner's request 2026-11-28: "上限と下限をつけて、ローテートしないように"); at its
                // end the keys say so and change nothing, as at a fader's.
                if (word.Role == MixWordRole.Switch)
                {
                    if (word.Value is not { } isOn)
                        return null;
                    bool want = dir > 0;
                    if ((isOn != 0) == want)
                        return LengthSays($"{word.Line} {word.Text}: already {(want ? "on" : "off")}");
                    string to = MixPlanReader.SpellSwitch(want);
                    return new StepResult(false, [new Edit(word.Span.Start, word.Span.End, to)], $"{word.Line} {word.Text} -> {to}", [], 0, Mix: true);
                }
                string says = (word.Line is { } line ? line + " " : "") + word.Key;
                if (word.Role == MixWordRole.Value)
                    return MixValueEdit(word, says, dir, small);
                // On the key: the value written after it.
                if (i + 1 < words.Count && words[i + 1] is { Role: MixWordRole.Value } value && value.Key == word.Key)
                    return MixValueEdit(value, says, dir, small);
                return LengthSays(word.Key == MixPlanReader.VolumeKey
                    ? $"{says}: write a level first (volume -3dB)"
                    : $"{says}: write a place first (pan 20L)");
            }
        }
        return null;
    }

    /// <summary>One step of a row's value <paramref name="word"/>, said as <paramref name="says"/>
    /// (<c>melody volume</c>).</summary>
    private static StepResult MixValueEdit(MixWord word, string says, int dir, bool small)
    {
        bool volume = word.Key == MixPlanReader.VolumeKey;
        if (word.Value is not { } now)
            return LengthSays(volume
                ? $"{says} {word.Text}: not a level - a number of dB glued to its unit (volume -3dB)"
                : $"{says} {word.Text}: not a place - 1-100 glued to L or R, or C (pan 20L)");
        string next;
        if (volume)
        {
            double to = MixVolumeStep(now, dir, small ? MixVolumeSmallStep : MixVolumeBigStep);
            next = MixPlanReader.SpellVolume(to);
            if (next == MixPlanReader.SpellVolume(now))
                return LengthSays($"{says} {word.Text}: already the {(dir > 0 ? "top of the fader" : "bottom of the fader (silent)")}");
        }
        else
        {
            int at = (int)Math.Round(now * 100);
            int to = Math.Clamp(at + dir * (small ? MixPanSmallStep : MixPanBigStep), -100, 100);
            if (to == at)
                return LengthSays($"{says} {word.Text}: already all the way to the {(dir > 0 ? "right" : "left")}");
            next = MixPlanReader.SpellPan(to / 100.0);
        }
        string said = $"{says} {word.Text} -> {next}";
        if (volume && next == MixPlanReader.SpellVolume(MixPlan.MinDb))
            said += " (silent)";
        else if (volume && dir < 0 && next == MixPlanReader.SpellVolume(MixVolumeQuietest))
            said += " (the quietest; next is silent)";
        return new StepResult(false, [new Edit(word.Span.Start, word.Span.End, next)], said, [], 0, Mix: true);
    }

    /// <summary>A level <paramref name="step"/> dB up or down, as the mixer's fader has them: down
    /// stops on <see cref="MixVolumeQuietest"/> and goes from there (or from a level written below it)
    /// to silence; up from silence comes back to <see cref="MixVolumeQuietest"/>. A level written
    /// between the two steps up as any other.</summary>
    private static double MixVolumeStep(double now, int dir, double step)
    {
        if (dir < 0)
            return now > MixVolumeQuietest ? Math.Max(now - step, MixVolumeQuietest) : MixPlan.MinDb;
        if (now <= MixPlan.MinDb)
            return MixVolumeQuietest;
        return Math.Min(now + step, MixPlan.MaxDb);
    }
}
