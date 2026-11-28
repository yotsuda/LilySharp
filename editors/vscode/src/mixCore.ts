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

// The mixer, as plain arithmetic on blocks of samples (docs/mix-engine-design.md §3): every source
// of sound is a LINE — two channels of one block — and a line goes through its STRIP into the
// output. No DOM and no Web Audio, so the same code mixes an export in the extension host and, later,
// the preview inside its worklet, and node tests it as it stands.
//
// Stage 1 (session 1413) is the strip's gain and balance and the master: with every strip at
// unity the output is the lines' plain sum, which is what the synth mixes itself (measured:
// −124 dB apart, Lab sessions/p1412/split).

/** One line's block: its left and right channel. */
export type Line = readonly [Float32Array, Float32Array];

/** A line's strip. `gain` is linear (1 as it comes); `pan` runs from −1 (left) to 1 (right). */
export interface Strip {
    gain: number;
    pan: number;
}

/** The strip that changes nothing. */
export const UNITY: Strip = Object.freeze({ gain: 1, pan: 0 });

/**
 * What a strip multiplies its line's two channels by. The pan is a BALANCE, a line being stereo
 * already: the centre leaves both channels as they are (so a strip at unity is the identity), and
 * a turn to one side lowers the other channel, to silence at the end. Nothing is moved across.
 */
export function stripGains(strip: Strip): [number, number] {
    const gain = Number.isFinite(strip.gain) ? Math.max(0, strip.gain) : 1;
    const pan = Number.isFinite(strip.pan) ? Math.max(-1, Math.min(1, strip.pan)) : 0;
    return [gain * (pan > 0 ? 1 - pan : 1), gain * (pan < 0 ? 1 + pan : 1)];
}

/**
 * Adds the first `count` frames of every line, through its strip, into the output from `at`, and
 * then the `effects` line as it is (the synth's reverb and chorus, one line for all its channels);
 * the whole is scaled by `master`. A line with no strip (`strips` shorter, or a hole in it) is at
 * unity. The output is ADDED to, so a caller mixing into a cleared buffer gets the mix, and one
 * mixing into a file's channels adds to what is there.
 */
export function mixBlock(lines: readonly Line[], strips: readonly (Strip | undefined)[], effects: Line | null,
    master: number, outLeft: Float32Array, outRight: Float32Array, at: number, count: number): void {
    for (let n = 0; n < lines.length; n++) {
        const [gl, gr] = stripGains(strips[n] ?? UNITY);
        const l = gl * master, r = gr * master;
        if (l === 0 && r === 0) { continue; }
        const [left, right] = lines[n];
        for (let i = 0; i < count; i++) {
            outLeft[at + i] += left[i] * l;
            outRight[at + i] += right[i] * r;
        }
    }
    if (effects && master !== 0) {
        const [left, right] = effects;
        for (let i = 0; i < count; i++) {
            outLeft[at + i] += left[i] * master;
            outRight[at + i] += right[i] * master;
        }
    }
}
