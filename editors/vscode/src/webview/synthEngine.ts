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

// The preview's synth as Lily# runs it inside its own AudioWorklet (docs/mix-engine-design.md
// §8.6, step 6a): spessasynth_core's processor renders every MIDI channel on a line of its own,
// and the one mixer (mixCore) sums the lines into the node's output — where an export sums them
// (audioRenderCore.renderNotes), so the preview and the files are mixed by the same code.
//
// This file is the part with no DOM, no worklet scope and no synth in it: what the page and the
// worklet say to each other, the MIDI bytes of an event, and the engine that takes the page's
// requests and renders a block. The worklet's shell is synthProcessor.ts, the page's end
// synthLink.ts; node tests this file as it stands (test/synthEngine.test.ts).

import { Line, Strip, mixBlock } from '../mixCore';

/** The name the worklet's processor is registered by. */
export const SYNTH_PROCESSOR = 'lilysharp-synth';

/** What the page asks of the worklet. A `time` is the audio context's, in seconds: at or before
 *  the worklet's own clock the event is taken at once, later it waits its turn in the synth. */
export type SynthRequest =
    | { kind: 'midi'; bytes: Uint8Array; offset: number; time: number }
    /** A line's fader and place: the synth's own channel gain and pan, taken at once. */
    | { kind: 'gain' | 'pan'; channel: number; value: number }
    | { kind: 'stop'; force: boolean }
    /** One more channel (silent, and a kit's, until a `reset`: audioRenderCore.ensureChannels). */
    | { kind: 'channel' }
    | { kind: 'reset' }
    /** A sound font's bytes under a name, and a name taken away; each is answered (`ask`). */
    | { kind: 'bank'; id: string; bytes: ArrayBuffer; ask: number }
    | { kind: 'unbank'; id: string; ask: number };

/** What the worklet tells the page: that its synth is built, and how a `bank`/`unbank` went. */
export type SynthAnswer =
    | { kind: 'ready' }
    | { kind: 'done'; ask: number; error?: string };

/** What the engine needs of a synth — spessasynth_core's SpessaSynthProcessor has these. */
export interface EngineSynth {
    processMessage(message: Uint8Array, channelOffset?: number, options?: { time: number }): void;
    /** Every channel ADDED to its own pair of `outputs`, the effects (reverb, chorus) to theirs. */
    processSplit(outputs: Float32Array[][], effectsLeft: Float32Array, effectsRight: Float32Array,
        startIndex?: number, sampleCount?: number): void;
    readonly midiChannels: ArrayLike<{ setSystemParameter(parameter: 'gain' | 'pan', value: number): void }>;
    createMIDIChannel(): void;
    reset(): void;
    stopAllChannels(force?: boolean): void;
}

/** The synth's sound fonts, by name; either may throw (a file that is no sound font). */
export interface BankStore {
    add(id: string, bytes: ArrayBuffer): void;
    remove(id: string): void;
}

const NOTE_OFF = 0x80, NOTE_ON = 0x90, CONTROLLER = 0xB0, PROGRAM = 0xC0, PITCH_WHEEL = 0xE0;

/** A channel event as the synth takes it: the MIDI bytes on a channel 0–15, and `offset`, the
 *  sixteen-channel port the channel lies in (a line past the first sixteen: playbackCore.onLines). */
export interface MidiBytes { bytes: Uint8Array; offset: number }

function channelEvent(status: number, channel: number, ...data: number[]): MidiBytes {
    const c = Math.max(0, Math.floor(channel));
    const low = c % 16;
    return { bytes: Uint8Array.from([status | low, ...data.map(d => Math.max(0, Math.min(127, Math.floor(d))))]), offset: c - low };
}

/** The bytes of each event the preview sends. Values past a data byte's range are held at its ends. */
export const midi = {
    noteOn: (channel: number, key: number, velocity: number) => channelEvent(NOTE_ON, channel, key, velocity),
    noteOff: (channel: number, key: number) => channelEvent(NOTE_OFF, channel, key),
    controller: (channel: number, controller: number, value: number) => channelEvent(CONTROLLER, channel, controller, value),
    program: (channel: number, program: number) => channelEvent(PROGRAM, channel, program),
    /** `value` is the wheel's fourteen bits (0–16383, the centre 8192): low seven first. */
    pitchWheel: (channel: number, value: number) => {
        const v = Math.max(0, Math.min(16383, Math.floor(value)));
        return channelEvent(PITCH_WHEEL, channel, v & 127, v >> 7);
    },
};

/**
 * The worklet's work, apart from the worklet: the page's requests handed to the synth, and each
 * block rendered — every channel on its line, the lines through the mixer into the output.
 *
 * Every strip is at unity as yet, so the output is the lines' plain sum: what the synth mixes
 * itself (−124 dB apart, Lab sessions/p1412/split), a line's fader and place still being the
 * synth's own channel gain and pan. A strip's tone, its compressor and what it sends to the room
 * (mixEffects.ts) come in HERE (design §8.6, 6b–6d).
 */
export class SynthEngine {
    private lines: [Float32Array, Float32Array][] = [];
    private effects: Line = [new Float32Array(0), new Float32Array(0)];
    private readonly strips: (Strip | undefined)[] = [];

    constructor(private readonly synth: EngineSynth, private readonly banks: BankStore) { }

    /** Takes one request; the answer to post back, where the request has one. Never throws: a
     *  message the audio thread cannot read must not stop the sound. */
    handle(request: SynthRequest): SynthAnswer | null {
        switch (request?.kind) {
            case 'midi': this.synth.processMessage(request.bytes, request.offset, { time: request.time }); return null;
            case 'gain': case 'pan':
                // (a channel the synth does not have is left alone: a note sent to one stopped ALL
                // the sound — previewSynth's channel count has the measurement)
                this.synth.midiChannels[request.channel]?.setSystemParameter(request.kind, request.value);
                return null;
            case 'stop': this.synth.stopAllChannels(request.force); return null;
            case 'channel': this.synth.createMIDIChannel(); return null;
            case 'reset': this.synth.reset(); return null;
            case 'bank': return this.answered(request.ask, () => this.banks.add(request.id, request.bytes));
            case 'unbank': return this.answered(request.ask, () => this.banks.remove(request.id));
            default: return null;
        }
    }

    private answered(ask: number, work: () => void): SynthAnswer {
        try {
            work();
            return { kind: 'done', ask };
        } catch (e) {
            return { kind: 'done', ask, error: String((e as { message?: unknown })?.message ?? e) };
        }
    }

    /** How many lines the synth renders: its channels. */
    get lineCount(): number { return this.synth.midiChannels.length; }

    /** Renders the next block — as long as `left` — and ADDS it to the two channels (a worklet's
     *  output comes cleared). The lines' buffers are kept from block to block, and made again only
     *  when the block's length changes or the synth has more channels. */
    render(left: Float32Array, right: Float32Array): void {
        const count = left.length;
        if (this.effects[0].length !== count) {
            this.lines = [];
            this.effects = [new Float32Array(count), new Float32Array(count)];
        }
        const channels = this.synth.midiChannels.length;
        while (this.lines.length < channels) { this.lines.push([new Float32Array(count), new Float32Array(count)]); }
        for (const [l, r] of this.lines) { l.fill(0); r.fill(0); }
        this.effects[0].fill(0);
        this.effects[1].fill(0);
        this.synth.processSplit(this.lines, this.effects[0], this.effects[1], 0, count);
        mixBlock(this.lines, this.strips, this.effects, 1, left, right, 0, count);
    }
}
