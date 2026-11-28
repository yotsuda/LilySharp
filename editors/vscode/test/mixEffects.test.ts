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

import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import { COMP_RATIO, Comp, Room, Tone, compGainDb, compPlan, sendGain } from '../src/mixEffects';

const RATE = 44100;
const BLOCK = 128;

/** A sine of `hz` at `peak`, `seconds` long, on both channels. */
function sine(hz: number, peak: number, seconds: number): [Float32Array, Float32Array] {
    const n = Math.round(seconds * RATE), left = new Float32Array(n);
    for (let i = 0; i < n; i++) { left[i] = peak * Math.sin(2 * Math.PI * hz * i / RATE); }
    return [left, Float32Array.from(left)];
}

/** Runs a unit over the two channels in blocks, as a mixer does. */
function inBlocks(unit: { process(l: Float32Array, r: Float32Array, n: number): void }, left: Float32Array, right: Float32Array): void {
    for (let at = 0; at < left.length; at += BLOCK) {
        const n = Math.min(BLOCK, left.length - at);
        unit.process(left.subarray(at, at + n), right.subarray(at, at + n), n);
    }
}

/** The level of the last half of a signal, in dB re a full-scale sine's RMS. */
function settledDb(samples: Float32Array): number {
    let e = 0;
    const from = Math.floor(samples.length / 2);
    for (let i = from; i < samples.length; i++) { e += samples[i] * samples[i]; }
    return 10 * Math.log10(2 * e / (samples.length - from));
}

const within = (actual: number, expected: number, tolerance: number, what: string) =>
    assert.ok(Math.abs(actual - expected) <= tolerance, `${what}: ${actual.toFixed(2)}, expected ${expected} ± ${tolerance}`);

describe('a line\'s send to the room', () => {
    it('is the square of reverb/100, between nothing and the line itself', () => {
        assert.equal(sendGain(0), 0);
        assert.equal(sendGain(100), 1);
        assert.equal(sendGain(50), 0.25);
        assert.equal(sendGain(-5), 0);
        assert.equal(sendGain(250), 1);
        assert.equal(sendGain(NaN), 0);
    });
});

describe('a strip\'s tone', () => {
    /** The gain in dB the tone gives a sine of `hz`. */
    const gainAt = (hz: number, low: number, mid: number, high: number): number => {
        const tone = new Tone(RATE);
        tone.set(low, mid, high);
        const [l, r] = sine(hz, 0.25, 0.5);
        inBlocks(tone, l, r);
        return settledDb(l) - 20 * Math.log10(0.25);
    };

    it('flat is the identity, to the bit', () => {
        const tone = new Tone(RATE);
        tone.set(0, 0, 0);
        assert.equal(tone.flat, true);
        const [l, r] = sine(440, 0.5, 0.05), before = Float32Array.from(l);
        inBlocks(tone, l, r);
        assert.deepEqual(l, before);
        assert.deepEqual(r, before);
    });

    it('low is a shelf below 200 Hz: all of it far below, none far above', () => {
        within(gainAt(40, 6, 0, 0), 6, 0.3, '40 Hz at low +6dB');
        within(gainAt(40, -9, 0, 0), -9, 0.3, '40 Hz at low -9dB');
        within(gainAt(200, 6, 0, 0), 3, 0.3, 'the corner, half way');
        within(gainAt(3000, 6, 0, 0), 0, 0.3, '3 kHz at low +6dB');
    });

    it('high is a shelf above 4 kHz', () => {
        within(gainAt(16000, 6, 0, 6) - gainAt(16000, 6, 0, 0), 6, 0.3, '16 kHz at high +6dB');
        within(gainAt(16000, 0, 0, -9), -9, 0.3, '16 kHz at high -9dB');
        within(gainAt(4000, 0, 0, 6), 3, 0.3, 'the corner, half way');
        within(gainAt(200, 0, 0, 6), 0, 0.3, '200 Hz at high +6dB');
    });

    it('mid is a bell at 1 kHz that leaves both ends alone', () => {
        within(gainAt(1000, 0, 6, 0), 6, 0.2, '1 kHz at mid +6dB');
        within(gainAt(1000, 0, -6, 0), -6, 0.2, '1 kHz at mid -6dB');
        within(gainAt(60, 0, 6, 0), 0, 0.3, '60 Hz at mid +6dB');
        within(gainAt(15000, 0, 6, 0), 0, 0.3, '15 kHz at mid +6dB');
    });

    it('turns no further than 12 dB, and the two channels alike', () => {
        within(gainAt(40, 40, 0, 0), 12, 0.3, 'low +40dB is +12dB');
        const tone = new Tone(RATE);
        tone.set(3, -4, 5);
        const [l, r] = sine(700, 0.3, 0.1);
        inBlocks(tone, l, r);
        assert.deepEqual(l, r);
    });
});

describe('a strip\'s compressor', () => {
    it('comp N: the threshold is N % of -40 dB, and half of what full scale loses is given back', () => {
        assert.deepEqual(compPlan(0), { threshold: -0, makeup: 0 });
        assert.deepEqual(compPlan(50), { threshold: -20, makeup: 7.5 });
        assert.deepEqual(compPlan(100), { threshold: -40, makeup: 15 });
        assert.deepEqual(compPlan(300), compPlan(100));
    });

    it('the curve: nothing below the knee, four to one above it, and no step between', () => {
        assert.equal(compGainDb(-40, -20), 0);
        assert.equal(compGainDb(-23, -20), 0);
        within(compGainDb(-8, -20), -12 * (1 - 1 / COMP_RATIO), 1e-9, '12 dB over');
        within(compGainDb(-17, -20), -3 * (1 - 1 / COMP_RATIO), 1e-9, 'the knee\'s upper end');
        assert.ok(compGainDb(-20, -20) < 0 && compGainDb(-20, -20) > -1, 'inside the knee');
    });

    it('at 0 is the identity, to the bit', () => {
        const comp = new Comp(RATE);
        comp.set(0);
        assert.equal(comp.idle, true);
        const [l, r] = sine(440, 0.9, 0.05), before = Float32Array.from(l);
        inBlocks(comp, l, r);
        assert.deepEqual(l, before);
    });

    it('brings a loud sound down and a quiet one up, by the curve', () => {
        const through = (peak: number): number => {
            const comp = new Comp(RATE);
            comp.set(50);
            const [l, r] = sine(1000, peak, 1.5);
            inBlocks(comp, l, r);
            return settledDb(l) - 20 * Math.log10(peak);
        };
        // -6.02 dB at its peaks; the follower (fast up, slow down) rides some 0.9 dB under a sine's
        // peaks: 13.1 over the threshold, 9.8 taken, 7.5 given back.
        within(through(0.5), -2.3, 0.3, 'a sine at -6 dB');
        // -40 dB is below the knee: only the makeup.
        within(through(0.01), 7.5, 0.1, 'a sine at -40 dB');
    });

    it('turns both channels down alike: a loud left takes the right with it', () => {
        const comp = new Comp(RATE);
        comp.set(50);
        const [l] = sine(1000, 0.8, 1), [r] = sine(1000, 0.08, 1);
        inBlocks(comp, l, r);
        within(settledDb(l) - settledDb(r), 20, 0.01, 'the 20 dB between them');
        // …and a loud right the left: each alone is turned down as the pair is.
        const other = new Comp(RATE);
        other.set(50);
        const [l2] = sine(1000, 0.08, 1), [r2] = sine(1000, 0.8, 1);
        inBlocks(other, l2, r2);
        within(settledDb(r2) - settledDb(l), 0, 0.01, 'the loud one, whichever side it is on');
        within(settledDb(l2) - settledDb(r), 0, 0.01, 'the quiet one');
    });
});

describe('the room', () => {
    /** The room's answer to one sample of 1, `seconds` long. */
    const impulse = (room: Room, seconds: number): [Float32Array, Float32Array] => {
        const n = Math.round(seconds * RATE), x = new Float32Array(n), l = new Float32Array(n), r = new Float32Array(n);
        x[0] = 1;
        for (let at = 0; at < n; at += BLOCK) {
            const count = Math.min(BLOCK, n - at);
            room.process(x.subarray(at, at + count), l, r, at, count);
        }
        return [l, r];
    };
    /** RT60 by Schroeder's integral: the time from -5 to -35 dB of what is still to come, doubled. */
    const rt60 = (l: Float32Array, r: Float32Array): { seconds: number; energy: number } => {
        const tail = new Float64Array(l.length + 1);
        for (let i = l.length - 1; i >= 0; i--) { tail[i] = tail[i + 1] + l[i] * l[i] + r[i] * r[i]; }
        const at = (db: number) => { for (let i = 0; i < l.length; i++) { if (10 * Math.log10(tail[i] / tail[0]) <= db) { return i / RATE; } } return NaN; };
        return { seconds: (at(-35) - at(-5)) * 2, energy: tail[0] };
    };

    it('rings as long as it was asked to', () => {
        for (const seconds of [0.4, 0.7, 1.2, 2.2]) {
            const [l, r] = impulse(new Room(RATE, seconds), seconds * 3 + 1);
            within(rt60(l, r).seconds, seconds, seconds * 0.1, `a room of ${seconds} s`);
        }
    });

    it('gives back the energy it is sent, in any room: a reverb amount means the same', () => {
        for (const seconds of [0.4, 1.2, 2.2]) {
            const [l, r] = impulse(new Room(RATE, seconds), seconds * 3 + 1);
            within(10 * Math.log10(rt60(l, r).energy / 2), 0, 1.5, `a channel's energy in a room of ${seconds} s (dB)`);
        }
    });

    it('answers with two channels that have nothing in common', () => {
        const [l, r] = impulse(new Room(RATE, 1.2), 4);
        let cross = 0, el = 0, er = 0;
        for (let i = 0; i < l.length; i++) { cross += l[i] * r[i]; el += l[i] * l[i]; er += r[i] * r[i]; }
        within(cross / Math.sqrt(el * er), 0, 0.05, 'the correlation of left and right');
        within(10 * Math.log10(el / er), 0, 1, 'left re right (dB)');
    });

    it('adds to the output, by its gain; silence in is silence out; and it can be emptied', () => {
        const room = new Room(RATE, 0.7);
        const x = new Float32Array(BLOCK), l = new Float32Array(BLOCK).fill(0.25), r = new Float32Array(BLOCK).fill(0.25);
        room.process(x, l, r, 0, BLOCK);
        assert.ok(l.every(v => v === 0.25) && r.every(v => v === 0.25), 'silence in');
        const [full] = impulse(new Room(RATE, 0.7), 0.5);
        const halfRoom = new Room(RATE, 0.7), hx = new Float32Array(full.length), hl = new Float32Array(full.length), hr = new Float32Array(full.length);
        hx[0] = 1;
        halfRoom.process(hx, hl, hr, 0, full.length, 0.5);
        let peak = 0, at = 0;
        for (let i = 0; i < full.length; i++) { if (Math.abs(full[i]) > peak) { peak = Math.abs(full[i]); at = i; } }
        assert.ok(peak > 0.001, 'the room answers');
        within(hl[at] / full[at], 0.5, 1e-6, 'a gain of one half');
        halfRoom.clear();
        const after = new Float32Array(BLOCK), al = new Float32Array(BLOCK), ar = new Float32Array(BLOCK);
        halfRoom.process(after, al, ar, 0, BLOCK);
        assert.ok(al.every(v => v === 0) && ar.every(v => v === 0), 'emptied');
    });

    it('keeps to its limits: a time out of range is the nearest one, none is the default', () => {
        assert.equal(new Room(RATE, 0.01).seconds, 0.2);
        assert.equal(new Room(RATE, 60).seconds, 8);
        assert.equal(new Room(RATE, NaN).seconds, 1.2);
        assert.equal(new Room(RATE).seconds, 1.2);
    });

    it('is the same room at another sample rate', () => {
        const n = 48000 * 5, x = new Float32Array(n), l = new Float32Array(n), r = new Float32Array(n);
        x[0] = 1;
        new Room(48000, 1.2).process(x, l, r, 0, n);
        const tail = new Float64Array(n + 1);
        for (let i = n - 1; i >= 0; i--) { tail[i] = tail[i + 1] + l[i] * l[i] + r[i] * r[i]; }
        const at = (db: number) => { for (let i = 0; i < n; i++) { if (10 * Math.log10(tail[i] / tail[0]) <= db) { return i / 48000; } } return NaN; };
        within((at(-35) - at(-5)) * 2, 1.2, 0.12, 'a room of 1.2 s at 48 kHz');
    });
});
