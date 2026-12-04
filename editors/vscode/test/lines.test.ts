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

// A part's mix gain as its line's gain (docs/mix-engine-design.md §3, stage 2): the notes carry the
// level (practiceNotes' `lines`; the levels themselves are playbackCore.test's mix tests), each
// track takes a channel of its own (linesOf / onLines), and the channel is given the level as its
// gain (toEvents, then the synth).

import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import {
    AUDITION_CHANNEL, DRUM_CHANNEL, MidiEvent, PlaybackNote, Practice, linesFor, linesOf, onLines, practiceNotes, toEvents,
} from '../src/webview/playbackCore';
import { OfflineSynth, ensureChannels, renderNotes } from '../src/audioRenderCore';

const note = (t: number, p: number, extra: Partial<PlaybackNote> = {}): PlaybackNote =>
    ({ T: t, D: 0.5, P: p, V: 90, S: 10 * t, O: 0, I: 0, C: 0, G: 0, ...extra });
describe('the metronome, where the synth is our own', () => {
    const parts = ['melody', 'bass'];
    const tune = [note(0, 72, { N: 0 }), note(0, 40, { N: 1, C: 1, G: 33 })];

    it('gives its click its own level, not a part\'s, on the kit\'s own channel', () => {
        const clicking: Practice = { speed: 1, muted: [], click: true, mix: { parts: { bass: { gain: 0.5 } } } };
        const out = practiceNotes(tune, parts, [{ T: 0, A: true }], clicking, null, false, true);
        const click = out.find(n => n.S < 0)!;
        assert.equal(click.A, 1, 'set at 1 too: a level an earlier list left on the channel does not stay');
        assert.equal(click.V, 120);
        assert.equal(onLines(out).find(n => n.S < 0)!.C, DRUM_CHANNEL);
    });

    it('sounds its click at the metronome\'s fader: the channel\'s gain on lines, the velocity off them', () => {
        const quiet: Practice = { speed: 1, muted: [], click: true, clickLevel: 0.5 };
        const onLine = practiceNotes(tune, parts, [{ T: 0, A: true }], quiet, null, false, true).find(n => n.S < 0)!;
        assert.equal(onLine.A, 0.5);
        assert.equal(onLine.V, 120);
        const plain = practiceNotes(tune, parts, [{ T: 0, A: true }], quiet).find(n => n.S < 0)!;
        assert.equal(plain.A, undefined);
        assert.equal(plain.V, 60);
        const silent = practiceNotes(tune, parts, [{ T: 0, A: true }], { ...quiet, clickLevel: 0 }, null, false, true);
        assert.equal(silent.filter(n => n.S < 0).length, 0);
    });
});

describe('a track\'s line', () => {
    it('is a channel of its own: the pitched ones from 0, past each kit\'s and the auditions\'', () => {
        // Sixteen pitched tracks, all on the server's channel 0 (parts of one program share).
        const notes = Array.from({ length: 16 }, (_, n) => note(0, 60, { N: n }));
        const channels = onLines(notes).map(n => n.C);
        assert.deepEqual(channels, [0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 16, 17]);
        assert.ok(!channels.includes(AUDITION_CHANNEL));
    });

    it('gives each track\'s drum notes a kit\'s channel past the sixteen, and leaves 9 to the clicks', () => {
        const notes = [
            note(0, 36, { N: 2, C: 9, I: 9 }), note(0, 38, { N: 5, C: 9, I: 9 }),
            note(0, 60, { N: 5, C: 3 }),                    // a track of both: its pitched notes apart
            note(0, 76, { N: -1, C: 9, I: 9, S: -1 }),      // the metronome
        ];
        assert.deepEqual(onLines(notes).map(n => n.C), [25, 41, 0, 9]);
    });

    it('is the same from any offset, and for a part of the list on the playback\'s own lines', () => {
        const notes = [note(0, 60, { N: 3 }), note(1, 62, { N: 1 }), note(2, 64, { N: 3 })];
        const lines = linesOf(notes);
        assert.deepEqual([lines.pitched.get(1), lines.pitched.get(3)], [0, 1]);
        assert.deepEqual(linesOf(notes.slice(1)).pitched, lines.pitched);
        // Track 3 alone would be line 0; on the playback's lines it stays 1.
        assert.deepEqual(onLines([notes[2]]).map(n => n.C), [0]);
        assert.deepEqual(onLines([notes[2]], lines).map(n => n.C), [1]);
    });

    it('is asked for only by notes that carry levels', () => {
        assert.equal(linesFor([note(0, 60, { N: 0 })]), null);
        assert.ok(linesFor([note(0, 60, { N: 0, A: 1 })]));
    });
});

describe('a line\'s level', () => {
    const gains = (events: MidiEvent[]) => events.filter(e => e.kind === 'gain').map(e => e.kind === 'gain' ? `${e.t} ${e.c} ${e.value}` : '');

    it('is the channel\'s gain at the start, at 1 too (the last playback\'s may stand)', () => {
        const events = toEvents([note(0, 60, { C: 0, A: 1 }), note(1, 40, { C: 1, A: 0.5 }), note(2, 62, { C: 0, A: 1 })]);
        assert.deepEqual(gains(events), ['0 0 1', '0 1 0.5']);
        // …before the first note of its channel.
        assert.ok(events.findIndex(e => e.kind === 'gain' && e.c === 0) < events.findIndex(e => e.kind === 'on' && e.c === 0));
    });

    it('is not sent for notes that carry none', () => {
        assert.deepEqual(gains(toEvents([note(0, 60), note(1, 62, { C: 9, I: 9 })])), []);
    });

    it('sends no program to a kit\'s line', () => {
        const events = toEvents([note(0, 36, { C: 25, I: 9, A: 1 }), note(0, 60, { C: 16, G: 40, A: 1 })]);
        assert.deepEqual(events.filter(e => e.kind === 'program').map(e => e.c), [16]);
    });
});

/** A synth of sixteen channels that makes more, and writes down what it is told. */
class ChannelSynth implements OfflineSynth {
    readonly calls: string[] = [];
    readonly midiChannels: { setSystemParameter(parameter: 'gain', value: number): void }[] = [];
    constructor() { for (let c = 0; c < 16; c++) { this.add(); } }
    private add() { const c = this.midiChannels.length; this.midiChannels.push({ setSystemParameter: (p, v) => this.calls.push(`${p} ${c} ${v}`) }); }
    createMIDIChannel() { this.add(); this.calls.push('create'); }
    reset() { this.calls.push('reset'); }
    noteOn(c: number) { this.calls.push(`on ${c}`); }
    noteOff() { /* not looked at */ }
    programChange() { /* not looked at */ }
    controllerChange() { /* not looked at */ }
    pitchWheel() { /* not looked at */ }
    process() { /* silence */ }
}

describe('a render of notes on lines', () => {
    it('makes the channels the lines need, resets once, and only then plays', async () => {
        const synth = new ChannelSynth();
        // A kit's track: its line is channel 25.
        await renderNotes(synth, [note(0, 36, { N: 0, C: 9, I: 9, A: 0.5 }), note(0, 60, { N: 1, C: 0, A: 2 })], 1000);
        assert.equal(synth.midiChannels.length, 26);
        assert.deepEqual(synth.calls.filter(c => c !== 'create'), ['reset', 'gain 25 0.5', 'gain 0 2', 'on 25', 'on 0']);
        assert.equal(synth.calls.filter(c => c === 'create').length, 10);
        assert.equal(synth.calls.indexOf('reset'), 10, 'the reset follows the last channel made');
    });

    it('leaves a synth that has the channels alone', () => {
        const synth = new ChannelSynth();
        ensureChannels(synth, toEvents([note(0, 60, { C: 14, A: 1 })]));
        assert.deepEqual(synth.calls, []);
    });

    it('plays notes that carry no level on the server\'s channels', async () => {
        const synth = new ChannelSynth();
        await renderNotes(synth, [note(0, 36, { N: 0, C: 9, I: 9 }), note(0, 60, { N: 1, C: 3 })], 1000);
        assert.deepEqual(synth.calls, ['on 9', 'on 3']);
    });
});
