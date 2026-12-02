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

// The recording beside a chart, for a player with no mixer of its own (docs/daw-link-design.md §4.1; owner's decision
// 2026-12-03: "Suonatore plays to the recording" — a chart with a recording plays on the recording's bars, heard or not,
// in the preview and in the exports; so must Suonatore's own player). What the preview hears of it, read from the page's
// practice state as the exports read it (PracticeState.recording). No vscode here.

import { MixLevels, PracticeState, mixGain, mixPan } from './webview/playbackCore';

/** The recording as a player plays with it (LinkApi.recording). */
export interface LinkRecording {
    /** A WAV of the recording as the preview sounds it — its parts as switched and levelled in the mixer, its octave — at
     *  its own seconds (0 is the recording's start). Null while it is not heard (off, or silent): its bars still time the
     *  music. */
    File: string | null;
    /** Whether it sounds, and its fader (the mix's audio row): gain 1 as written, in dB (null silent), and its place. */
    On: boolean;
    Gain: number; Volume: number | null;
    Pan: number;
    /** The score's bar lines and the recording's second at each (the n-th bar of the score on the n-th of the recording;
     *  the last entry the end of the last bar both have): Q in quarter notes from the score's start, as LinkNote.Q. A note
     *  at Q sounds at the second between the two bar lines around it, in a straight line; before the first and past the
     *  last, at that bar's pace. */
    Bars: { Q: number; T: number }[];
}

/** What the page's practice state says of the recording (the File aside), and the key its render is kept by; undefined
 *  when the music is not on the recording's bars — no recording, its bars not lined up with the score's, or the timing
 *  chosen is the score's own (Timing: Score). */
export function recordingHeard(practice: PracticeState | null | undefined, levels: MixLevels | null | undefined):
    (Omit<LinkRecording, 'File'> & { renderKey: string | null }) | undefined {
    const rec = practice?.recording;
    if (!rec || !rec.barsQ || rec.barsQ.length < 2) { return undefined; }
    const row = levels?.recording;
    const on = !rec.silent && rec.level > 0 && row?.on !== false;
    const gain = mixGain(row);
    return {
        On: on, Gain: gain, Volume: gain > 0 ? 20 * Math.log10(gain) : null, Pan: mixPan(row),
        Bars: rec.barsQ.map(([q, t]) => ({ Q: q, T: t })),
        renderKey: on ? rec.renderKey ?? null : null,
    };
}

/** Two channels as a 16-bit PCM WAV (what every reader reads). */
export function wav16(left: Float32Array, right: Float32Array, sampleRate: number): Uint8Array {
    const frames = Math.min(left.length, right.length);
    const data = frames * 4;
    const out = new Uint8Array(44 + data);
    const v = new DataView(out.buffer);
    const text = (at: number, s: string) => { for (let i = 0; i < s.length; i++) { v.setUint8(at + i, s.charCodeAt(i)); } };
    text(0, 'RIFF'); v.setUint32(4, 36 + data, true); text(8, 'WAVE');
    text(12, 'fmt '); v.setUint32(16, 16, true); v.setUint16(20, 1, true); v.setUint16(22, 2, true);
    v.setUint32(24, sampleRate, true); v.setUint32(28, sampleRate * 4, true); v.setUint16(32, 4, true); v.setUint16(34, 16, true);
    text(36, 'data'); v.setUint32(40, data, true);
    const pcm = (x: number) => Math.max(-32768, Math.min(32767, Math.round(x * 32767)));
    for (let i = 0, at = 44; i < frames; i++, at += 4) {
        v.setInt16(at, pcm(left[i]), true);
        v.setInt16(at + 2, pcm(right[i]), true);
    }
    return out;
}
