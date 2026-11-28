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
import { PlaybackNote } from '../src/webview/playbackCore';
import { OfflineSynth, RENDER_BLOCK, frameCount, renderNotes } from '../src/audioRenderCore';
import { Line, UNITY, mixBlock, stripGains } from '../src/mixCore';

const block = (...values: number[]) => Float32Array.from(values);
const line = (left: number[], right: number[]): Line => [block(...left), block(...right)];
// A float32's own rounding: the mixer multiplies and adds in doubles and stores floats.
const micro = (v: number) => Math.round(v * 1e6) / 1e6;
const near = (actual: Float32Array, expected: number[]) =>
    assert.deepEqual(Array.from(actual, micro), expected.map(micro));

describe('a strip', () => {
    it('at unity changes nothing', () => {
        assert.deepEqual(stripGains(UNITY), [1, 1]);
    });

    it('pans as a balance: the far channel falls, the near one stays', () => {
        assert.deepEqual(stripGains({ gain: 1, pan: 0.25 }), [0.75, 1]);
        assert.deepEqual(stripGains({ gain: 1, pan: -0.25 }), [1, 0.75]);
        assert.deepEqual(stripGains({ gain: 2, pan: 1 }), [0, 2]);
        assert.deepEqual(stripGains({ gain: 2, pan: -1 }), [2, 0]);
    });

    it('keeps a value it cannot read harmless', () => {
        assert.deepEqual(stripGains({ gain: -3, pan: 0 }), [0, 0]);
        assert.deepEqual(stripGains({ gain: NaN, pan: NaN }), [1, 1]);
        assert.deepEqual(stripGains({ gain: 1, pan: 7 }), [0, 1]);
    });
});

describe('the mixer', () => {
    it('at unity is the lines\' sum and the effects', () => {
        const left = new Float32Array(4), right = new Float32Array(4);
        mixBlock([line([0.5, 0.25], [0.125, 0]), line([0.25, 0.25], [0.5, 0.5])], [],
            line([0.0625, 0], [0, 0.0625]), 1, left, right, 1, 2);
        near(left, [0, 0.8125, 0.5, 0]);
        near(right, [0, 0.625, 0.5625, 0]);
    });

    it('puts each line through its own strip, and the effects through none', () => {
        const left = new Float32Array(1), right = new Float32Array(1);
        mixBlock([line([1], [1]), line([1], [1]), line([1], [1])],
            [{ gain: 0.5, pan: 0 }, undefined, { gain: 1, pan: -1 }],
            line([0.25], [0.25]), 1, left, right, 0, 1);
        near(left, [0.5 + 1 + 1 + 0.25]);
        near(right, [0.5 + 1 + 0 + 0.25]);
    });

    it('scales everything by the master', () => {
        const left = new Float32Array(1), right = new Float32Array(1);
        mixBlock([line([1], [0.5])], [], line([0.5], [0.5]), 0.5, left, right, 0, 1);
        near(left, [0.75]);
        near(right, [0.5]);
    });

    it('adds to what the output holds', () => {
        const left = block(0.25), right = block(0.25);
        mixBlock([line([0.5], [0.5])], [], null, 1, left, right, 0, 1);
        near(left, [0.75]);
        near(right, [0.75]);
    });
});

/** A synth of lines: channel c sounds a constant (c + 1) / 8 on the left and its negative on the
 *  right, the effects 1/64 on both; `process` is the sum, as a real synth's is. */
class LineSynth implements OfflineSynth {
    readonly midiChannels = { length: 3 };
    blocks = 0;
    noteOn() { /* a constant sound */ }
    noteOff() { /* a constant sound */ }
    programChange() { /* a constant sound */ }
    controllerChange() { /* a constant sound */ }
    pitchWheel() { /* a constant sound */ }
    process(left: Float32Array, right: Float32Array, start: number, count: number) {
        for (let i = start; i < start + count; i++) { left[i] += 6 / 8 + 1 / 64; right[i] += -6 / 8 + 1 / 64; }
    }
    processSplit(outputs: Float32Array[][], fxLeft: Float32Array, fxRight: Float32Array, start: number, count: number) {
        assert.equal(start, 0, 'the lines are rendered a block at a time, from the block\'s start');
        assert.ok(count <= RENDER_BLOCK);
        this.blocks++;
        outputs.forEach(([l, r], c) => {
            for (let i = 0; i < count; i++) { l[i] += (c + 1) / 8; r[i] += -(c + 1) / 8; }
        });
        for (let i = 0; i < count; i++) { fxLeft[i] += 1 / 64; fxRight[i] += 1 / 64; }
    }
}

describe('a render of a synth that gives lines', () => {
    const rate = 1000;
    const notes: PlaybackNote[] = [{ T: 0, D: 0.5, P: 60, V: 90, S: 0, O: 0, I: 0, C: 0, G: 0 }];

    it('with no mix is the synth\'s own mix', async () => {
        const whole = new LineSynth();
        const mixed = new Float32Array(frameCount(notes, rate)), mixedRight = new Float32Array(mixed.length);
        whole.process(mixed, mixedRight, 0, mixed.length);
        const synth = new LineSynth();
        const [left, right] = await renderNotes(synth, notes, rate);
        assert.equal(synth.blocks, Math.ceil(left.length / RENDER_BLOCK));
        // Every frame, the last short block's too: a line's block is cleared before it is filled.
        assert.deepEqual(Array.from(left), Array.from(mixed));
        assert.deepEqual(Array.from(right), Array.from(mixedRight));
    });

    it('puts each channel through its strip of the mix', async () => {
        const [left, right] = await renderNotes(new LineSynth(), notes, rate, undefined, undefined,
            { strips: [{ gain: 0, pan: 0 }, undefined, { gain: 2, pan: 1 }], master: 0.5 });
        // Channel 0 silent, 1 as it is, 2 doubled and hard right; the effects as they are; halved.
        near(left.subarray(0, 2), [(2 / 8 + 1 / 64) / 2, (2 / 8 + 1 / 64) / 2]);
        near(right.subarray(left.length - 2), [(-2 / 8 - 6 / 8 + 1 / 64) / 2, (-2 / 8 - 6 / 8 + 1 / 64) / 2]);
    });
});
