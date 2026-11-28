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

// The page's end of the preview's synth: the AudioWorkletNode whose processor is
// synthProcessor.ts, and the few things the preview asks of it (docs/mix-engine-design.md §8.6,
// step 6a). One stereo output: the lines are mixed inside the worklet (synthEngine.ts).
/// <reference lib="dom" />

import { MidiBytes, SYNTH_PROCESSOR, SynthAnswer, SynthRequest, midi } from './synthEngine';

/** The synth in its worklet, as the preview's player and auditions speak to it. A `time` is the
 *  audio context's (seconds); 0, or none, is "now". */
export class SynthLink {
    private readonly node: AudioWorkletNode;
    /** Resolves once the worklet's synth is built — which needs the audio thread running: a
     *  page's context is suspended until its first gesture. */
    readonly ready: Promise<void>;
    private readonly asks = new Map<number, { resolve: () => void; reject: (e: Error) => void }>();
    private asked = 0;

    /** The processor's module must be with the context already (audioWorklet.addModule). */
    constructor(ctx: AudioContext) {
        this.node = new AudioWorkletNode(ctx, SYNTH_PROCESSOR, { numberOfInputs: 0, numberOfOutputs: 1, outputChannelCount: [2] });
        let answered = () => { };
        this.ready = new Promise<void>(resolve => { answered = resolve; });
        this.node.port.onmessage = (e: MessageEvent<SynthAnswer>) => {
            const m = e.data;
            if (m.kind === 'ready') { answered(); return; }
            const ask = this.asks.get(m.ask);
            if (!ask) { return; }
            this.asks.delete(m.ask);
            if (m.error === undefined) { ask.resolve(); } else { ask.reject(new Error(m.error)); }
        };
    }

    connect(destination: AudioNode): void { this.node.connect(destination); }

    private post(request: SynthRequest, transfer: Transferable[] = []): void { this.node.port.postMessage(request, transfer); }
    private send(event: MidiBytes, time: number): void { this.post({ kind: 'midi', bytes: event.bytes, offset: event.offset, time }); }

    noteOn(channel: number, key: number, velocity: number, time = 0): void { this.send(midi.noteOn(channel, key, velocity), time); }
    noteOff(channel: number, key: number, time = 0): void { this.send(midi.noteOff(channel, key), time); }
    programChange(channel: number, program: number, time = 0): void { this.send(midi.program(channel, program), time); }
    controllerChange(channel: number, controller: number, value: number, time = 0): void { this.send(midi.controller(channel, controller, value), time); }
    pitchWheel(channel: number, value: number, time = 0): void { this.send(midi.pitchWheel(channel, value), time); }

    /** A line's fader (1 as it comes) and its place (−1 left to 1 right), taken at once and given
     *  the notes sounding too. A channel the synth does not have is left alone. */
    setGain(channel: number, gain: number): void { this.post({ kind: 'gain', channel, value: gain }); }
    setPan(channel: number, pan: number): void { this.post({ kind: 'pan', channel, value: pan }); }

    /** Stops what sounds now. ⚠️ Not what is queued for later: the synth's time-ordered queue is
     *  not emptied (Player.stop sends an All Sound Off in behind it). */
    stopAll(force: boolean): void { this.post({ kind: 'stop', force }); }

    /** One more channel — silent, and a kit's whatever its number, until `reset`. */
    addChannel(): void { this.post({ kind: 'channel' }); }
    reset(): void { this.post({ kind: 'reset' }); }

    private asking(request: (ask: number) => SynthRequest, transfer: Transferable[] = []): Promise<void> {
        const ask = ++this.asked;
        return new Promise<void>((resolve, reject) => {
            this.asks.set(ask, { resolve, reject });
            this.post(request(ask), transfer);
        });
    }

    /** Gives the synth a sound font (.sf2, .sf3, DLS) under a name; its bytes go with the message.
     *  Rejects with the synth's words when it cannot read them. */
    addBank(bytes: ArrayBuffer, id: string): Promise<void> { return this.asking(ask => ({ kind: 'bank', id, bytes, ask }), [bytes]); }
    deleteBank(id: string): Promise<void> { return this.asking(ask => ({ kind: 'unbank', id, ask })); }
}
