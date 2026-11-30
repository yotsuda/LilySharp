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

// The preview page's last stretch of sound (docs/mix-engine-design.md §4): everything the page
// sounds — the synth, the sung voices, the recording — goes to the speakers through ONE bus, whose
// volume and place are the listener's Master; the score's sound meets on a bus of its own before
// it, set by the mix's `score` row; and the stage that places one line between the speakers, which
// the voices and the recording stand behind (the synth places its own lines: a channel's pan).
// Browser-only, as previewSynth.ts.
/// <reference lib="dom" />

import { panGains } from './playbackCore';

/** A line's place between the speakers: what goes into `input` comes out with its two channels
 *  scaled by playbackCore.panGains — the synth's own law, so a voice at 30L stands where an
 *  instrument at 30L does. */
export interface PanStage {
    readonly input: AudioNode;
    /** −1 left to 1 right; 0 leaves the sound as it is. */
    set(pan: number): void;
}

/** The time a place or a volume takes to settle: short, and no click. */
const SETTLE_S = 0.01;

/**
 * A stage that places what it is given, in front of `out`. Its input is two channels whatever
 * comes in — a mono voice is on both, as the speakers would have it — so the two gains are the
 * law's on any source. In the middle both are 1: the sound passes untouched.
 */
export function panStage(ctx: BaseAudioContext, out: AudioNode): PanStage {
    const input = ctx.createGain();
    input.channelCount = 2;
    input.channelCountMode = 'explicit';
    input.channelInterpretation = 'speakers';
    const split = ctx.createChannelSplitter(2), merge = ctx.createChannelMerger(2);
    const left = ctx.createGain(), right = ctx.createGain();
    input.connect(split);
    split.connect(left, 0);
    split.connect(right, 1);
    left.connect(merge, 0, 0);
    right.connect(merge, 0, 1);
    merge.connect(out);
    let said = 0;
    return {
        input,
        set(pan: number): void {
            const [l, r] = panGains(pan);
            const place = Number.isFinite(pan) ? pan : 0;
            if (place === said) { return; }
            said = place;
            left.gain.setTargetAtTime(l, ctx.currentTime, SETTLE_S);
            right.gain.setTargetAtTime(r, ctx.currentTime, SETTLE_S);
        },
    };
}

/** A bus: where sounds meet, set to a volume and a place as one. */
export interface Bus {
    readonly input: AudioNode;
    /** Its gain (1 as it comes) and its place (−1 left to 1 right). */
    set(gain: number, pan: number): void;
}

const buses = new WeakMap<BaseAudioContext, Bus>();
const scoreBuses = new WeakMap<BaseAudioContext, Bus>();

/** A volume, then a place, in front of `out`. */
function bus(ctx: BaseAudioContext, out: AudioNode): Bus {
    const volume = ctx.createGain();
    const stage = panStage(ctx, out);
    volume.connect(stage.input);
    let said = 1;
    return {
        input: volume,
        set(gain: number, pan: number): void {
            const g = Number.isFinite(gain) ? Math.max(0, gain) : 1;
            if (g !== said) {
                said = g;
                volume.gain.setTargetAtTime(g, ctx.currentTime, SETTLE_S);
            }
            stage.set(pan);
        },
    };
}

/**
 * The score's bus of a context — the mix's `score` row, the mixer's Score fader and knob (owner's
 * decision 2026-12-01): the score's sound — the synth's lines and the sung voices — meets here
 * before the master, and is set as one. Its place scales the two channels (panGains), a balance:
 * each line keeps its own place in it, the left ones lean further left. The recording does not
 * come through it; it goes to the master beside it. At 1 and in the middle it passes the sound
 * untouched.
 */
export function scoreBus(ctx: BaseAudioContext): Bus {
    let b = scoreBuses.get(ctx);
    if (!b) {
        b = bus(ctx, masterBus(ctx).input);
        scoreBuses.set(ctx, b);
    }
    return b;
}

/** The master of a context — one a context, made when first asked for: every sound of the page
 *  connects to its `input` rather than to the context's destination. Set by the mixer's Master
 *  fader and knob, the listener's own (written in no mix). */
export function masterBus(ctx: BaseAudioContext): Bus {
    let b = buses.get(ctx);
    if (!b) {
        b = bus(ctx, ctx.destination);
        buses.set(ctx, b);
    }
    return b;
}
