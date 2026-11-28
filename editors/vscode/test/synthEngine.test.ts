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
import * as fs from 'node:fs';
import * as path from 'node:path';
import { BankStore, EngineSynth, SynthEngine, SynthRequest, midi } from '../src/webview/synthEngine';

/** A synth that writes down what it is told, and renders channel c as the constant c + 1 on the
 *  left and its negative on the right (the effects: 0.5 on both), ADDING as the real one does. */
class FakeSynth implements EngineSynth {
    readonly said: string[] = [];
    readonly channels: { gain: number; pan: number; setSystemParameter(p: 'gain' | 'pan', v: number): void }[] = [];
    blocks: number[] = [];
    constructor(count = 2) { for (let i = 0; i < count; i++) { this.createMIDIChannel(); } this.said.length = 0; }
    get midiChannels() { return this.channels; }
    processMessage(message: Uint8Array, channelOffset = 0, options = { time: 0 }): void {
        this.said.push(`midi ${Array.from(message).join(' ')} +${channelOffset} @${options.time}`);
    }
    processSplit(outputs: Float32Array[][], effectsLeft: Float32Array, effectsRight: Float32Array, startIndex = 0, sampleCount = 0): void {
        assert.equal(outputs.length, this.channels.length, 'a line for every channel');
        this.blocks.push(sampleCount);
        for (let c = 0; c < outputs.length; c++) {
            for (let i = startIndex; i < startIndex + sampleCount; i++) { outputs[c][0][i] += c + 1; outputs[c][1][i] -= c + 1; }
        }
        for (let i = startIndex; i < startIndex + sampleCount; i++) { effectsLeft[i] += 0.5; effectsRight[i] += 0.5; }
    }
    createMIDIChannel(): void {
        const channel = { gain: 1, pan: 0, setSystemParameter(p: 'gain' | 'pan', v: number) { channel[p] = v; } };
        this.channels.push(channel);
        this.said.push('channel');
    }
    reset(): void { this.said.push('reset'); }
    stopAllChannels(force?: boolean): void { this.said.push('stop ' + force); }
}

const noBanks: BankStore = { add() { }, remove() { } };

describe('the bytes of an event', () => {
    it('are the MIDI message on a channel 0-15, the port in the offset', () => {
        assert.deepEqual(midi.noteOn(0, 60, 90), { bytes: Uint8Array.from([0x90, 60, 90]), offset: 0 });
        assert.deepEqual(midi.noteOff(9, 42), { bytes: Uint8Array.from([0x89, 42]), offset: 0 });
        assert.deepEqual(midi.program(15, 19), { bytes: Uint8Array.from([0xCF, 19]), offset: 0 });
        assert.deepEqual(midi.controller(3, 64, 127), { bytes: Uint8Array.from([0xB3, 64, 127]), offset: 0 });
    });

    it('put a line past the sixteenth on its own port', () => {
        // (line 18 is the third channel of the second port; a kit's line 41 the tenth of the third)
        assert.deepEqual(midi.noteOn(18, 60, 90), { bytes: Uint8Array.from([0x92, 60, 90]), offset: 16 });
        assert.deepEqual(midi.noteOn(41, 42, 110), { bytes: Uint8Array.from([0x99, 42, 110]), offset: 32 });
    });

    it('split the wheel into its two sevens, low first', () => {
        assert.deepEqual(midi.pitchWheel(1, 8192).bytes, Uint8Array.from([0xE1, 0, 64]));
        assert.deepEqual(midi.pitchWheel(1, 16383).bytes, Uint8Array.from([0xE1, 127, 127]));
        assert.deepEqual(midi.pitchWheel(1, 8192 + 5).bytes, Uint8Array.from([0xE1, 5, 64]));
    });

    it('hold a value at the ends of its range, and never touch the status byte', () => {
        assert.deepEqual(midi.noteOn(0, 200, -4).bytes, Uint8Array.from([0x90, 127, 0]));
        assert.deepEqual(midi.pitchWheel(0, 99999).bytes, Uint8Array.from([0xE0, 127, 127]));
        assert.deepEqual(midi.noteOn(0, 60.7, 90.2).bytes, Uint8Array.from([0x90, 60, 90]));
    });
});

describe('the engine takes the page\'s requests', () => {
    it('hands an event to the synth with its port and its time', () => {
        const synth = new FakeSynth();
        const engine = new SynthEngine(synth, noBanks);
        const e = midi.noteOn(18, 60, 90);
        assert.equal(engine.handle({ kind: 'midi', bytes: e.bytes, offset: e.offset, time: 1.25 }), null);
        assert.deepEqual(synth.said, ['midi 146 60 90 +16 @1.25']);
    });

    it('sets a line\'s gain and its place on the synth\'s channel', () => {
        const synth = new FakeSynth();
        const engine = new SynthEngine(synth, noBanks);
        engine.handle({ kind: 'gain', channel: 1, value: 0.5 });
        engine.handle({ kind: 'pan', channel: 0, value: -1 });
        assert.deepEqual(synth.channels.map(c => [c.gain, c.pan]), [[1, -1], [0.5, 0]]);
    });

    it('leaves a channel the synth does not have alone', () => {
        const synth = new FakeSynth();
        const engine = new SynthEngine(synth, noBanks);
        assert.equal(engine.handle({ kind: 'gain', channel: 7, value: 0.5 }), null);
        assert.deepEqual(synth.channels.map(c => c.gain), [1, 1]);
    });

    it('stops, makes a channel and resets as asked, in the order asked', () => {
        const synth = new FakeSynth();
        const engine = new SynthEngine(synth, noBanks);
        for (const r of [{ kind: 'stop', force: true }, { kind: 'channel' }, { kind: 'reset' }] as SynthRequest[]) { engine.handle(r); }
        assert.deepEqual(synth.said, ['stop true', 'channel', 'reset']);
        assert.equal(engine.lineCount, 3);
    });

    it('answers a sound font given and one taken away, by the number asked with', () => {
        const kept: string[] = [];
        const engine = new SynthEngine(new FakeSynth(), { add: (id, b) => { kept.push(id + ':' + b.byteLength); }, remove: id => { kept.push('-' + id); } });
        assert.deepEqual(engine.handle({ kind: 'bank', id: 'lys-1', bytes: new ArrayBuffer(8), ask: 3 }), { kind: 'done', ask: 3 });
        assert.deepEqual(engine.handle({ kind: 'unbank', id: 'lys-0', ask: 4 }), { kind: 'done', ask: 4 });
        assert.deepEqual(kept, ['lys-1:8', '-lys-0']);
    });

    it('answers with the synth\'s words when a file is no sound font', () => {
        const engine = new SynthEngine(new FakeSynth(), { add() { throw new Error('Invalid RIFF header'); }, remove() { throw 'gone'; } });
        assert.deepEqual(engine.handle({ kind: 'bank', id: 'x', bytes: new ArrayBuffer(1), ask: 1 }), { kind: 'done', ask: 1, error: 'Invalid RIFF header' });
        assert.deepEqual(engine.handle({ kind: 'unbank', id: 'x', ask: 2 }), { kind: 'done', ask: 2, error: 'gone' });
    });

    it('takes a message it cannot read without a word', () => {
        const synth = new FakeSynth();
        const engine = new SynthEngine(synth, noBanks);
        assert.equal(engine.handle({ kind: 'nothing' } as unknown as SynthRequest), null);
        assert.equal(engine.handle(null as unknown as SynthRequest), null);
        assert.deepEqual(synth.said, []);
    });
});

describe('the engine renders a block', () => {
    it('as the sum of every channel\'s line and the effects', () => {
        const engine = new SynthEngine(new FakeSynth(3), noBanks);
        const left = new Float32Array(4), right = new Float32Array(4);
        engine.render(left, right);
        // (1 + 2 + 3 and the effects' half; the right the lines' negatives)
        assert.deepEqual(Array.from(left), [6.5, 6.5, 6.5, 6.5]);
        assert.deepEqual(Array.from(right), [-5.5, -5.5, -5.5, -5.5]);
    });

    it('adds to what the output holds', () => {
        const engine = new SynthEngine(new FakeSynth(1), noBanks);
        const left = Float32Array.from([10, 20]), right = Float32Array.from([0, 0]);
        engine.render(left, right);
        assert.deepEqual(Array.from(left), [11.5, 21.5]);
    });

    it('starts every block from silence: nothing of the last one is left in a line', () => {
        const engine = new SynthEngine(new FakeSynth(2), noBanks);
        for (let n = 0; n < 3; n++) {
            const left = new Float32Array(8), right = new Float32Array(8);
            engine.render(left, right);
            assert.deepEqual(Array.from(left), new Array(8).fill(3.5), 'block ' + n);
            assert.deepEqual(Array.from(right), new Array(8).fill(-2.5), 'block ' + n);
        }
    });

    it('gives a channel made later its line at the next block', () => {
        const synth = new FakeSynth(2);
        const engine = new SynthEngine(synth, noBanks);
        engine.render(new Float32Array(4), new Float32Array(4));
        engine.handle({ kind: 'channel' });
        const left = new Float32Array(4), right = new Float32Array(4);
        engine.render(left, right);
        assert.deepEqual(Array.from(left), [6.5, 6.5, 6.5, 6.5]);
    });

    it('asks the synth for the output\'s length, whatever it becomes', () => {
        const synth = new FakeSynth(1);
        const engine = new SynthEngine(synth, noBanks);
        engine.render(new Float32Array(128), new Float32Array(128));
        const left = new Float32Array(64), right = new Float32Array(64);
        engine.render(left, right);
        engine.render(new Float32Array(128), new Float32Array(128));
        assert.deepEqual(synth.blocks, [128, 64, 128]);
        assert.deepEqual(Array.from(left), new Array(64).fill(1.5));
        // A longer block after a shorter first one: the lines are made again at its length.
        const grown = new SynthEngine(new FakeSynth(1), noBanks);
        grown.render(new Float32Array(64), new Float32Array(64));
        const long = new Float32Array(128);
        grown.render(long, new Float32Array(128));
        assert.deepEqual(Array.from(long), new Array(128).fill(1.5));
    });
});

describe('the preview\'s synth is Lily#\'s own worklet', () => {
    const root = path.resolve(__dirname, '..', '..');
    const read = (...p: string[]) => fs.readFileSync(path.join(root, ...p), 'utf8');

    it('is built into the file the page is given the address of', () => {
        const build = read('esbuild.js');
        assert.match(build, /entryPoints: \['src\/webview\/synthProcessor\.ts'\]/);
        assert.match(build, /outfile: 'out\/synth\/lys-synth-processor\.js'/);
        assert.match(read('src', 'soundFont.ts'), /processor: webview\.asWebviewUri\(vscode\.Uri\.joinPath\(root, 'lys-synth-processor\.js'\)\)/);
    });

    it('registers under the name the page makes its node by', () => {
        assert.match(read('src', 'webview', 'synthProcessor.ts'), /scope\.registerProcessor\(SYNTH_PROCESSOR, LysSynthProcessor\)/);
        assert.match(read('src', 'webview', 'synthLink.ts'), /new AudioWorkletNode\(ctx, SYNTH_PROCESSOR, /);
    });

    it('starts its clock at the audio context\'s, so an event\'s time is the page\'s', () => {
        assert.match(read('src', 'webview', 'synthProcessor.ts'), /initialTime: scope\.currentTime/);
    });

    it('is no longer spessasynth_lib', () => {
        assert.equal(JSON.parse(read('package.json')).dependencies.spessasynth_lib, undefined);
        for (const f of ['previewSynth.ts', 'synthLink.ts', 'synthProcessor.ts', 'synthEngine.ts']) {
            assert.doesNotMatch(read('src', 'webview', f), /from 'spessasynth_lib'/, f);
        }
    });
});
