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

// A sound font's level (docs/playback-design.md, "A sound font's level"): how loud a font plays a
// fixed reference, and the gain that brings it to the default font's level, so the band sounds
// as loud whichever font plays it — and a sung voice keeps its place over it. Owner's decision
// 2026-12-01: the voices sank some 10 dB under the band when Timbres of Heaven, a font that plays
// about 12 dB hotter than MuseScore_General, was chosen. No synth and no `vscode` here: the
// render is fontLevel.ts's, and this file is tested under node as it stands.

import { PlaybackNote } from './webview/playbackCore';

/** Changed whenever the reference or the way it is measured changes: a level kept for a font is
 *  then measured again (fontLevelKey). */
export const FONT_LEVEL_VERSION = 1;

/** Where each passage of the reference starts, apart enough for the last one's reverb to die. */
const PASSAGE_EVERY_S = 3;
/** How long each passage sounds: the RMS is taken over this from its start. */
const PASSAGE_S = 1;
const VELOCITY = 90;
/** Where passage i starts, in seconds. */
const passageStart = (i: number) => 0.5 + i * PASSAGE_EVERY_S;

/** The reference: a few General MIDI sounds of a band, each alone for a second at velocity 90 in
 *  the middle register — acoustic grand (0), electric piano (4), strings (48), nylon guitar (24),
 *  finger bass (33) and the kit. Several, so no one preset a font happens to voice oddly decides
 *  its level. */
const PASSAGES: { program: number; channel: number; notes: { at: number; d: number; p: number }[] }[] = [
    { program: 0, channel: 0, notes: [60, 64, 67].map(p => ({ at: 0, d: PASSAGE_S, p })) },
    { program: 4, channel: 1, notes: [60, 64, 67].map(p => ({ at: 0, d: PASSAGE_S, p })) },
    { program: 48, channel: 2, notes: [55, 60, 64].map(p => ({ at: 0, d: PASSAGE_S, p })) },
    { program: 24, channel: 3, notes: [52, 55, 60].map(p => ({ at: 0, d: PASSAGE_S, p })) },
    { program: 33, channel: 4, notes: [{ at: 0, d: 0.5, p: 36 }, { at: 0.5, d: 0.5, p: 43 }] },
    // (the kit: a kick, a snare, eighth hi-hats)
    { program: 0, channel: 9, notes: [{ at: 0, d: 0.2, p: 36 }, { at: 0.5, d: 0.2, p: 38 },
        ...[0, 0.25, 0.5, 0.75].map(at => ({ at, d: 0.1, p: 42 }))] },
];

/** The reference as the renderer plays it (audioRenderCore.renderNotes). */
export function referenceNotes(): PlaybackNote[] {
    const notes: PlaybackNote[] = [];
    PASSAGES.forEach((passage, i) => {
        const start = passageStart(i);
        for (const n of passage.notes) {
            notes.push({ T: start + n.at, D: n.d, P: n.p, V: VELOCITY, S: 0, C: passage.channel, G: passage.program,
                I: passage.channel === 9 ? 9 : 0, N: i });
        }
    });
    return notes;
}

/** The level of a render of the reference, in dB: each passage's RMS over its second, both
 *  channels, averaged in dB. −Infinity for a font that plays none of it. */
export function referenceLevel(left: Float32Array, right: Float32Array, sampleRate: number): number {
    let sum = 0;
    for (let i = 0; i < PASSAGES.length; i++) {
        const from = Math.round(passageStart(i) * sampleRate);
        const to = Math.min(left.length, from + Math.round(PASSAGE_S * sampleRate));
        let e = 0;
        for (let k = from; k < to; k++) { e += left[k] * left[k] + right[k] * right[k]; }
        const rms = to > from ? Math.sqrt(e / (2 * (to - from))) : 0;
        if (!(rms > 0)) { return -Infinity; }
        sum += 20 * Math.log10(rms);
    }
    return sum / PASSAGES.length;
}

/**
 * The default font's level: MuseScore_General.sf3 (the Lily# Sound Font extension 1.0.1, 39 900 972
 * bytes) as fontLevel.measureFontLevel renders the reference — spessasynth_core 4.3.22 at
 * 44.1 kHz, its effects on: -29.589 dB, the same at every run (the render has nothing random).
 * Measured 2026-12-01 by calling measureFontLevel on that file from node; the factor for that
 * font comes out 0 dB, so the default sound is as it was. (The same day Timbres of Heaven (XGM)
 * 4.00(G) measured -17.975 dB, a gain of -11.6 dB, and Windows' gm.dls -32.097 dB, +2.5 dB.)
 * Measure it again, and raise FONT_LEVEL_VERSION, if the reference or the synth changes.
 */
export const DEFAULT_FONT_LEVEL_DB = -29.59;

/** The most a font is moved either way: a font that plays far off is still heard, not drowned. */
export const FONT_GAIN_LIMIT_DB = 18;

/** The gain, in dB to a tenth, that brings a font measured at `levelDb` to the default font's
 *  level, within ±FONT_GAIN_LIMIT_DB; 0 for a level that could not be measured. */
export function fontGainDb(levelDb: number): number {
    if (!Number.isFinite(levelDb)) { return 0; }
    const db = Math.round((DEFAULT_FONT_LEVEL_DB - levelDb) * 10) / 10;
    return Math.max(-FONT_GAIN_LIMIT_DB, Math.min(FONT_GAIN_LIMIT_DB, db)) || 0;
}

/** dB as a factor on the sound. */
export function gainOfDb(db: number): number {
    return Number.isFinite(db) ? Math.pow(10, db / 20) : 1;
}

/** What a font's measured gain is kept under: the file as it is on the disk (its path, size and
 *  time), and the reference's version. */
export function fontLevelKey(file: string, size: number, mtimeMs: number): string {
    return `${FONT_LEVEL_VERSION}|${file}|${size}|${Math.round(mtimeMs)}`;
}
