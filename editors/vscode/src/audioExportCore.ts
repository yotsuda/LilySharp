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

// The WAV, MP3 and MP4 exports with the recording beside the chart (docs/audio-design.md §7,
// owner's report 2026-11-16: the MP4 carried the score's sound alone while Play sounded the
// recording with it). The timing is the preview's practiced() (extension.ts): the score's notes
// and beats moved bar by bar onto the recording's seconds (timeWarp), and the list divided by the
// rate the recording plays at — the practice tempo alone (owner's decision 2026-11-20, Shosa's
// request 3: at 100 % the file is on the recording's own seconds) — so the recording's second 0
// stands at the list's 0, after the count-in's lead.
//
// No vscode here: the extension and the tests share it.

import { audioPlan, timeWarp, warpBeats, warpNotes } from './audioCore';
import { MixLevels, PlaybackBeat, PlaybackNote, PracticeState, AudioAlong, exportPlan } from './webview/playbackCore';

/** How the recording plays in an export: the tempo its player is handed (the practice tempo —
 *  AudioPlayer.play's `tempo`), its panel's settings, and its fader. */
export interface AudioPlay {
    tempo: number;
    sound: AudioAlong['sound'];
    level: number;
}

/**
 * {@link exportPlan} with the recording: when the page sounds a recording with the score and its
 * bars line up with this score's (timeWarp), the notes on the recording's seconds at the
 * recording's rate, and how the recording is to play; otherwise exportPlan as it is and no
 * recording.
 */
export function recordedExportPlan(notes: readonly PlaybackNote[], parts: readonly string[] | null,
    beats: readonly PlaybackBeat[] | null, barEnd: number | null | undefined,
    practice: PracticeState | null | undefined, extra: readonly string[] | null = null,
    mix: MixLevels | null = null,
): { notes: PlaybackNote[]; lead: number; audio: AudioPlay | null } {
    const audio = practice?.audio;
    const warp = practice && audio && beats ? timeWarp(beats, barEnd ?? null, { bars: audio.bars.map(b => ({ start: b.start, end: b.end })) }) : null;
    if (!practice || !audio || !beats || !warp) {
        return { ...exportPlan(notes, parts, beats, practice, extra, mix), audio: null };
    }
    const tempo = practice.speed;
    const speed = audioPlan(audio.sound, tempo).rate;
    const plan = exportPlan(warpNotes(notes, warp), parts, warpBeats(beats, warp), { ...practice, speed }, extra, mix);
    // Silent (docs/accompaniment-design.md): on the recording's seconds, the recording not mixed in.
    return { ...plan, audio: audio.silent ? null : { tempo, sound: audio.sound, level: audio.level } };
}
