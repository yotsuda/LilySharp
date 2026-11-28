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

// The preview's AudioWorklet processor — bundled by esbuild.js, with spessasynth_core in it, into
// out/synth/lys-synth-processor.js, the file the page hands to audioWorklet.addModule. It is only
// the shell: the synth built on the audio thread's clock, the port, and `process`; what is done
// with a request and a block is synthEngine.ts (docs/mix-engine-design.md §8.6, step 6a).
//
// Until session 1423 this was spessasynth_lib's own processor, shipped as it came: seventeen
// outputs the browser summed, so nothing could stand between a line and the sum.
/// <reference lib="dom" />

import { SoundBankLoader, SpessaSynthProcessor } from 'spessasynth_core';
import { EngineSynth, SYNTH_PROCESSOR, SynthAnswer, SynthEngine, SynthRequest } from './synthEngine';

/** The worklet's global scope, which the DOM's types do not describe. */
const scope = globalThis as unknown as {
    sampleRate: number;
    currentTime: number;
    AudioWorkletProcessor: new () => { readonly port: MessagePort };
    registerProcessor(name: string, processor: unknown): void;
};

class LysSynthProcessor extends scope.AudioWorkletProcessor {
    private readonly engine: SynthEngine;

    constructor() {
        super();
        // The synth's clock starts at the context's, so an event's `time` is the page's audio time.
        // Its defaults otherwise, which are an export's too (audioRender.ts): the same voice cap,
        // its effects on.
        const synth = new SpessaSynthProcessor(scope.sampleRate, { eventsEnabled: false, initialTime: scope.currentTime });
        this.engine = new SynthEngine(synth as unknown as EngineSynth, {
            add: (id, bytes) => synth.soundBankManager.addSoundBank(SoundBankLoader.fromArrayBuffer(bytes), id),
            remove: id => synth.soundBankManager.deleteSoundBank(id),
        });
        // Requests are taken once the synth can take them (its .sf3 decoder is ready); what was
        // posted before then waits in the port, in order.
        void synth.processorInitialized.then(() => {
            this.port.onmessage = (e: MessageEvent<SynthRequest>) => {
                const answer = this.engine.handle(e.data);
                if (answer) { this.port.postMessage(answer); }
            };
            const ready: SynthAnswer = { kind: 'ready' };
            this.port.postMessage(ready);
        });
    }

    process(_inputs: Float32Array[][], outputs: Float32Array[][]): boolean {
        const out = outputs[0];
        if (out && out.length >= 2) { this.engine.render(out[0], out[1]); }
        return true;
    }
}

scope.registerProcessor(SYNTH_PROCESSOR, LysSynthProcessor);
