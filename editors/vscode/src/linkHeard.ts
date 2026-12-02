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

// What the preview hears, for a player with no mixer of its own (docs/daw-link-design.md §4.1): the score's song says what
// the score says; this says what the listener set in the preview's mixer over it — read by the rule the preview and the
// exports read it by (playbackCore.underMixSwitches), so the three cannot hear one score three ways. No vscode here.

import { MixLevels, PlaybackMix, PracticeState, mixGain, mixLevels, mixPan, underMixSwitches, voiceMix } from './webview/playbackCore';

/** One line as the preview hears it: a part's instrument (a chord track's `NAME (chords)` too), a voice, the score whole. */
export interface HeardLine {
    Kind: 'part' | 'voice' | 'score';
    /** The part (for a voice, the part it sings); absent for the score. */
    Name?: string;
    /** Whether it sounds. */
    On: boolean;
    /** Its gain (1 as written, 0 silent) and that in dB (null where silent). */
    Gain: number; Volume: number | null;
    /** Its place, −1 left to 1 right. */
    Pan: number;
}

/** The preview's mixer over a song: every line, and the parts a voice sings whose instrument plays its sung notes too. */
export interface LinkHeard {
    Lines: HeardLine[];
    /** Parts a voice sings whose instrument the mixer turned on beside it: the instrument plays the sung notes too, which
     *  are otherwise the voice's alone (LinkNote.Sung). */
    InstrumentsWithVoices: string[];
}

/** What of a song's parts the heard lines are read for: the name, whether a voice sings it, whether the score sounds it. */
export interface HeardPart { Name: string; Sung: boolean; InScore: boolean }

/**
 * The lines the preview hears: the mix it hears (`mix`, the server's for the mix chosen — `lilysharp/mixHeard` — or the
 * mixer's own faders while none is, `practice.mixNow`) with the mixer's switches laid on it as the preview and the exports
 * lay them (underMixSwitches, unless the page's lists are the mix's already: `mixSwitched`). A part is on unless muted, a
 * part the score leaves out only when turned on; a voice unless turned off; a sung part's instrument plays its sung notes
 * only when turned on beside the voice.
 */
export function heardOf(parts: readonly HeardPart[], mix: PlaybackMix | null | undefined, practice: PracticeState): LinkHeard {
    const levels: MixLevels | null = practice.mixNow ?? mixLevels(mix);
    const sung = parts.filter(p => p.Sung).map(p => ({ key: p.Name, inScore: p.InScore }));
    const extra = parts.filter(p => !p.InScore).map(p => p.Name);
    const menu = practice.mixSwitched ? practice : underMixSwitches(practice, levels, extra, sung);
    const muted = new Set(menu.muted), extraOn = new Set(menu.extraOn ?? []), voicesOff = new Set(menu.voicesOff ?? []);
    const instrumentsOn = new Set(menu.instrumentsOn ?? []);
    const line = (kind: HeardLine['Kind'], name: string | undefined, on: boolean, gain: number, pan: number): HeardLine =>
        ({ Kind: kind, ...(name !== undefined ? { Name: name } : {}), On: on, Gain: gain, Volume: gain > 0 ? 20 * Math.log10(gain) : null, Pan: pan });
    const lines: HeardLine[] = [];
    const withVoices: string[] = [];
    for (const p of parts) {
        const row = levels?.parts?.[p.Name];
        const on = !muted.has(p.Name) && (p.InScore || extraOn.has(p.Name)) && row?.on !== false;
        lines.push(line('part', p.Name, on, mixGain(row), mixPan(row)));
        if (p.Sung) {
            const voice = voiceMix(levels, p.Name);
            lines.push(line('voice', p.Name, !voicesOff.has(p.Name) && voice?.on !== false, mixGain(voice), mixPan(voice)));
            if (on && instrumentsOn.has(p.Name)) { withVoices.push(p.Name); }
        }
    }
    lines.push(line('score', undefined, levels?.score?.on !== false, mixGain(levels?.score), mixPan(levels?.score)));
    return { Lines: lines, InstrumentsWithVoices: withVoices };
}
