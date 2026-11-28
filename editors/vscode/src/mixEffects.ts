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

// What a line's strip and the mix's room do to sound, as plain arithmetic on blocks of samples
// (docs/mix-engine-design.md §8): a strip's tone and compressor, the send to the room, and the room.
// As mixCore.ts: no DOM and no Web Audio, so an export, `lysc wav` and (in its worklet) the preview
// run the same code, and node tests it as it stands. Every unit keeps its own state from block to
// block, and at its neutral setting leaves the samples exactly as they are.

/** The gain of a line's send to the room for `reverb N` (0–100): the square of N/100 — 100 as loud
 *  as the line, 50 at −12 dB, 25 at −24 dB, so the small amounts that are used most are the fine ones. */
export function sendGain(reverb: number): number {
    const n = Number.isFinite(reverb) ? Math.max(0, Math.min(100, reverb)) : 0;
    return (n / 100) * (n / 100);
}

// ── The tone ────────────────────────────────────────────────────────────────────────────────────

/** The tone's three bands: a shelf below, a bell in the middle, a shelf above. */
export const TONE_LOW_HZ = 200;
export const TONE_MID_HZ = 1000;
export const TONE_MID_Q = 0.7;
export const TONE_HIGH_HZ = 4000;
/** How far a band is turned, either way. */
export const TONE_MAX_DB = 12;

/** One second-order section (the Audio EQ Cookbook's, normalized: a0 is 1) and its state for two
 *  channels, in the transposed direct form II. */
class Biquad {
    private b0 = 1; private b1 = 0; private b2 = 0; private a1 = 0; private a2 = 0;
    private l1 = 0; private l2 = 0; private r1 = 0; private r2 = 0;

    /** A shelf (`kind` 'low' or 'high', slope 1) or a bell ('peak') of `db` at `hz`. */
    set(kind: 'low' | 'peak' | 'high', hz: number, db: number, rate: number, q = Math.SQRT1_2): void {
        const A = Math.pow(10, db / 40), w = 2 * Math.PI * hz / rate, cos = Math.cos(w), sin = Math.sin(w);
        let b0: number, b1: number, b2: number, a0: number, a1: number, a2: number;
        if (kind === 'peak') {
            const alpha = sin / (2 * q);
            b0 = 1 + alpha * A; b1 = -2 * cos; b2 = 1 - alpha * A;
            a0 = 1 + alpha / A; a1 = -2 * cos; a2 = 1 - alpha / A;
        } else {
            const alpha = sin / 2 * Math.SQRT2, k = 2 * Math.sqrt(A) * alpha, s = kind === 'low' ? 1 : -1;
            b0 = A * ((A + 1) - s * (A - 1) * cos + k);
            b1 = s * 2 * A * ((A - 1) - s * (A + 1) * cos);
            b2 = A * ((A + 1) - s * (A - 1) * cos - k);
            a0 = (A + 1) + s * (A - 1) * cos + k;
            a1 = -s * 2 * ((A - 1) + s * (A + 1) * cos);
            a2 = (A + 1) + s * (A - 1) * cos - k;
        }
        this.b0 = b0 / a0; this.b1 = b1 / a0; this.b2 = b2 / a0; this.a1 = a1 / a0; this.a2 = a2 / a0;
    }

    run(left: Float32Array, right: Float32Array, count: number): void {
        const { b0, b1, b2, a1, a2 } = this;
        let { l1, l2, r1, r2 } = this;
        for (let i = 0; i < count; i++) {
            let x = left[i], y = b0 * x + l1;
            l1 = b1 * x - a1 * y + l2; l2 = b2 * x - a2 * y; left[i] = y;
            x = right[i]; y = b0 * x + r1;
            r1 = b1 * x - a1 * y + r2; r2 = b2 * x - a2 * y; right[i] = y;
        }
        // (a state that has decayed to a denormal is nothing, and costs a great deal to carry)
        const tiny = (v: number) => Math.abs(v) < 1e-30 ? 0 : v;
        this.l1 = tiny(l1); this.l2 = tiny(l2); this.r1 = tiny(r1); this.r2 = tiny(r2);
    }
}

/** A strip's tone: `low`, `mid` and `high` in dB (±{@link TONE_MAX_DB}). A band at 0 is not run at
 *  all, so a flat tone is the identity to the bit. */
export class Tone {
    private readonly bands: (Biquad | null)[] = [null, null, null];

    constructor(private readonly rate: number) { }

    set(low: number, mid: number, high: number): void {
        const turn = (v: number) => Number.isFinite(v) ? Math.max(-TONE_MAX_DB, Math.min(TONE_MAX_DB, v)) : 0;
        const plan: ['low' | 'peak' | 'high', number, number, number][] = [
            ['low', TONE_LOW_HZ, turn(low), Math.SQRT1_2], ['peak', TONE_MID_HZ, turn(mid), TONE_MID_Q],
            ['high', TONE_HIGH_HZ, turn(high), Math.SQRT1_2]];
        plan.forEach(([kind, hz, db, q], n) => {
            if (db === 0) { this.bands[n] = null; return; }
            // (a band turned while it sounds keeps its state: no click)
            (this.bands[n] ??= new Biquad()).set(kind, hz, db, this.rate, q);
        });
    }

    /** Whether any band is turned. */
    get flat(): boolean { return this.bands.every(b => b === null); }

    /** The first `count` frames of the two channels, in place. */
    process(left: Float32Array, right: Float32Array, count: number): void {
        for (const band of this.bands) { band?.run(left, right, count); }
    }
}

// ── The compressor ──────────────────────────────────────────────────────────────────────────────

/** `comp 100`'s threshold; `comp N` is that share of it. */
export const COMP_FLOOR_DB = -40;
export const COMP_RATIO = 4;
export const COMP_KNEE_DB = 6;
export const COMP_ATTACK_S = 0.010;
export const COMP_RELEASE_S = 0.150;

/** What `comp N` (0–100) is: its threshold in dB, and the gain given back — half of what a sound at
 *  full scale loses. */
export function compPlan(amount: number): { threshold: number; makeup: number } {
    const n = Number.isFinite(amount) ? Math.max(0, Math.min(100, amount)) : 0;
    const threshold = COMP_FLOOR_DB * n / 100;
    return { threshold, makeup: -threshold * (1 - 1 / COMP_RATIO) / 2 };
}

/** The gain in dB a level (dB) is given under `threshold`, before the makeup: 0 below the knee,
 *  and above it the level is brought to threshold + (over / ratio). */
export function compGainDb(levelDb: number, threshold: number): number {
    const over = levelDb - threshold, slope = 1 / COMP_RATIO - 1;
    if (2 * over <= -COMP_KNEE_DB) { return 0; }
    if (2 * over >= COMP_KNEE_DB) { return slope * over; }
    const into = over + COMP_KNEE_DB / 2;
    return slope * into * into / (2 * COMP_KNEE_DB);
}

/** A strip's compressor, one knob (`comp N`): the louder of the two channels is followed (fast up,
 *  slow down) and both are turned down alike, so the sound does not lean. At 0 it is not run. */
export class Comp {
    private threshold = 0;
    private makeup = 0;
    private on = false;
    private env = 0;
    private readonly attack: number;
    private readonly release: number;

    constructor(rate: number) {
        this.attack = 1 - Math.exp(-1 / (COMP_ATTACK_S * rate));
        this.release = 1 - Math.exp(-1 / (COMP_RELEASE_S * rate));
    }

    set(amount: number): void {
        const plan = compPlan(amount);
        this.threshold = plan.threshold;
        this.makeup = plan.makeup;
        this.on = plan.threshold < 0;
        if (!this.on) { this.env = 0; }
    }

    get idle(): boolean { return !this.on; }

    process(left: Float32Array, right: Float32Array, count: number): void {
        if (!this.on) { return; }
        const { attack, release, threshold, makeup } = this;
        let env = this.env;
        for (let i = 0; i < count; i++) {
            const level = Math.max(Math.abs(left[i]), Math.abs(right[i]));
            env += (level > env ? attack : release) * (level - env);
            const db = env > 1e-9 ? 20 * Math.log10(env) : -180;
            const gain = Math.pow(10, (compGainDb(db, threshold) + makeup) / 20);
            left[i] *= gain; right[i] *= gain;
        }
        this.env = env < 1e-30 ? 0 : env;
    }
}

// ── The room ────────────────────────────────────────────────────────────────────────────────────

/** A room rings this long when a mix does not say (`room time`). */
export const ROOM_DEFAULT_S = 1.2;
export const ROOM_MIN_S = 0.2;
export const ROOM_MAX_S = 8;
/** The sample rate Dattorro's lengths are written for. */
const PLATE_RATE = 29761;
/** One half of the tank at full size, in seconds: its two delays and two allpasses. */
const PLATE_HALF_S = (672 + 4453 + 1800 + 3720) / PLATE_RATE;

class Delay {
    private readonly buf: Float32Array;
    private i = 0;
    constructor(readonly n: number) { this.buf = new Float32Array(n); }
    /** Writes `x`; returns what was written `n` steps ago. */
    step(x: number): number {
        const y = this.buf[this.i];
        this.buf[this.i] = x;
        this.i = this.i + 1 === this.n ? 0 : this.i + 1;
        return y;
    }
    /** What was written `k` steps ago (1…n). */
    at(k: number): number { return this.buf[(this.i - Math.min(k, this.n) + this.n) % this.n]; }
    clear(): void { this.buf.fill(0); }
}

class Allpass {
    private readonly d: Delay;
    constructor(n: number, private readonly g: number) { this.d = new Delay(n); }
    step(x: number): number {
        const z = this.d.at(this.d.n), v = x - this.g * z;
        this.d.step(v);
        return z + this.g * v;
    }
    at(k: number): number { return this.d.at(k); }
    clear(): void { this.d.clear(); }
}

/**
 * The mix's room: the plate reverb of Jon Dattorro's "Effect Design, Part 1" (J. Audio Eng. Soc.,
 * 1997), without its modulation. One channel in — the lines' sends, summed — and two out, which
 * have nothing in common (measured: their correlation is 0.000), so a line stands where its pan
 * puts it and the room is all around it.
 *
 * A room is made by the seconds it rings — the time its sound takes to fall 60 dB — and a short
 * one is a small plate too. One half of the tank is {@link PLATE_HALF_S} at full size and the
 * sound passes the decay twice in it, so 60 dB take T seconds at decay = 10^(−1.5 · half / T).
 * Measured from its impulse response (Lab sessions/p1422/reverb/rt60.mjs): asked 0.7 s, 0.70;
 * 1.2 s, 1.17; 2.2 s, 2.15; and the energy that comes out is the energy sent in to within 1 dB
 * across those, so a line's `reverb` means the same amount in any room.
 */
export class Room {
    private readonly decay: number;
    private readonly damping = 0.3;
    private readonly bandwidth = 0.9;
    private readonly pre: Delay;
    private readonly diffusers: Allpass[];
    private readonly apA1: Allpass; private readonly dA1: Delay; private readonly apA2: Allpass; private readonly dA2: Delay;
    private readonly apB1: Allpass; private readonly dB1: Delay; private readonly apB2: Allpass; private readonly dB2: Delay;
    private readonly taps: number[];
    private bw = 0; private lpA = 0; private lpB = 0; private outA = 0; private outB = 0;
    /** The seconds the room was made for, within its limits. */
    readonly seconds: number;

    constructor(rate: number, seconds = ROOM_DEFAULT_S) {
        const T = Number.isFinite(seconds) ? Math.max(ROOM_MIN_S, Math.min(ROOM_MAX_S, seconds)) : ROOM_DEFAULT_S;
        this.seconds = T;
        const size = Math.max(0.4, Math.min(1, 0.3 + 0.35 * T));
        this.decay = Math.pow(10, -1.5 * PLATE_HALF_S * size / T);
        const len = (n: number) => Math.max(1, Math.round(n * size * rate / PLATE_RATE));
        this.pre = new Delay(Math.max(1, Math.round((0.004 + 0.01 * size) * rate)));
        this.diffusers = [new Allpass(len(142), 0.75), new Allpass(len(107), 0.75), new Allpass(len(379), 0.625), new Allpass(len(277), 0.625)];
        this.apA1 = new Allpass(len(672), -0.7); this.dA1 = new Delay(len(4453)); this.apA2 = new Allpass(len(1800), 0.5); this.dA2 = new Delay(len(3720));
        this.apB1 = new Allpass(len(908), -0.7); this.dB1 = new Delay(len(4217)); this.apB2 = new Allpass(len(2656), 0.5); this.dB2 = new Delay(len(3163));
        this.taps = [266, 2974, 1913, 1996, 1990, 187, 1066, 353, 3627, 1228, 2673, 2111, 335, 121].map(len);
    }

    /** The first `count` samples of `input` through the room, ADDED to the output from `at`,
     *  scaled by `gain` (the room's own volume). */
    process(input: Float32Array, outLeft: Float32Array, outRight: Float32Array, at: number, count: number, gain = 1): void {
        const t = this.taps, d = this.decay, keep = 1 - this.damping, out = 0.6 * gain;
        let { bw, lpA, lpB, outA, outB } = this;
        for (let i = 0; i < count; i++) {
            let x = this.pre.step(input[i]);
            bw += this.bandwidth * (x - bw); x = bw;
            for (const ap of this.diffusers) { x = ap.step(x); }
            // The tank: two halves, each feeding the other.
            let a = this.dA1.step(this.apA1.step(x + d * outB));
            lpA += keep * (a - lpA);
            a = this.dA2.step(this.apA2.step(lpA * d));
            let b = this.dB1.step(this.apB1.step(x + d * outA));
            lpB += keep * (b - lpB);
            b = this.dB2.step(this.apB2.step(lpB * d));
            outA = a; outB = b;
            outLeft[at + i] += out * (this.dB1.at(t[0]) + this.dB1.at(t[1]) - this.apB2.at(t[2]) + this.dB2.at(t[3])
                - this.dA1.at(t[4]) - this.apA2.at(t[5]) - this.dA2.at(t[6]));
            outRight[at + i] += out * (this.dA1.at(t[7]) + this.dA1.at(t[8]) - this.apA2.at(t[9]) + this.dA2.at(t[10])
                - this.dB1.at(t[11]) - this.apB2.at(t[12]) - this.dB2.at(t[13]));
        }
        const tiny = (v: number) => Math.abs(v) < 1e-30 ? 0 : v;
        this.bw = tiny(bw); this.lpA = tiny(lpA); this.lpB = tiny(lpB); this.outA = tiny(outA); this.outB = tiny(outB);
    }

    /** The room emptied: nothing of what was sent rings on. */
    clear(): void {
        this.pre.clear();
        for (const part of [...this.diffusers, this.apA1, this.dA1, this.apA2, this.dA2, this.apB1, this.dB1, this.apB2, this.dB2]) { part.clear(); }
        this.bw = this.lpA = this.lpB = this.outA = this.outB = 0;
    }
}
