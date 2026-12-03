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

// The WAV and MP3 exports' sound, as the preview plays it (owner's requests 2026-11-07: "the WAV
// exporter sounds as the preview does", then an MP3 export beside it). The preview turns the
// server's note list into MIDI events (playbackCore.toEvents) and hands them to spessasynth on
// the audio clock; this hands the SAME events to the same synth, offline, block by block. The
// synth and the MP3 encoder are given from outside (audioRender.ts builds spessasynth_core's
// processor and lamejs's encoder), so the scheduling and the framing are tested here without a
// sound font or an encoder.

import { MidiEvent, PlaybackNote, endOf, linesFor, onLines, panGains, toEvents } from './webview/playbackCore';
import { Line, Strip, mixBlock } from './mixCore';

/** Stereo at 44.1 kHz, as `lysc wav` writes (16-bit in a WAV). */
export const WAV_SAMPLE_RATE = 44100;
/** Seconds after the last note ends, so it rings out (`lysc wav` keeps two). */
export const WAV_TAIL_S = 2;
/** The synth's block: spessasynth's worklet renders 128 frames at a time and applies the events
 *  due at a block's start, so the offline render steps the same way. */
export const RENDER_BLOCK = 128;
/** Where the file's loudest sample is put: −1 dBFS, the usual headroom for a file a player or
 *  an encoder takes (an MP3's decoded peaks overshoot the PCM's a little). */
export const WAV_PEAK = Math.pow(10, -1 / 20);
/** The MP3's bit rate: constant, and well above where a piano's decay starts to swirl. */
export const MP3_KBPS = 192;
/** The frames an MP3 frame holds (MPEG-1 Layer III); the encoder is fed whole multiples. */
export const MP3_FRAME = 1152;
const SUSTAIN = 64;

/** What the render needs of a synth — spessasynth_core's SpessaSynthProcessor has these. */
export interface OfflineSynth {
    noteOn(channel: number, key: number, velocity: number): void;
    noteOff(channel: number, key: number): void;
    programChange(channel: number, program: number): void;
    controllerChange(channel: number, controller: number, value: number): void;
    pitchWheel(channel: number, value: number): void;
    process(left: Float32Array, right: Float32Array, startIndex: number, sampleCount: number): void;
    /** Every channel on a line of its own, and the effects (reverb, chorus) on one line for all of
     *  them, each ADDED to the buffers from `startIndex`: the lines' sum is what `process` renders.
     *  A synth without it is rendered whole, and has no mixer (renderNotes). */
    processSplit?(outputs: Float32Array[][], effectsLeft: Float32Array, effectsRight: Float32Array,
        startIndex: number, sampleCount: number): void;
    /** The synth's channels: how many lines `processSplit` fills, and each one's gain (a line's
     *  fader: it scales the channel's sound and what it sends to the effects alike). */
    readonly midiChannels?: ArrayLike<{ setSystemParameter?(parameter: 'gain' | 'pan', value: number): void }>;
    /** One more channel. ⚠️ A channel so made has every controller at 0 — its volume too: it is
     *  silent — and a kit's flag whatever its number, until `reset` (measured, spessasynth_core
     *  4.3.22: Lab sessions/p1414/gain/newch.mjs). */
    createMIDIChannel?(): void;
    reset?(): void;
}

/**
 * Gives the synth the channels `events` name (the notes' lines, playbackCore.onLines, may lie past
 * the sixteen it starts with), before any of them is sent: the channels made, then one reset, which
 * is what makes a made channel sound (OfflineSynth.createMIDIChannel). A synth that cannot make
 * channels is left as it is.
 */
export function ensureChannels(synth: OfflineSynth, events: readonly MidiEvent[]): void {
    if (!synth.midiChannels || !synth.createMIDIChannel) { return; }
    let last = -1;
    for (const e of events) { last = Math.max(last, e.c); }
    if (last < synth.midiChannels.length) { return; }
    while (synth.midiChannels.length <= last) { synth.createMIDIChannel(); }
    synth.reset?.();
}

/** How the synth's lines are mixed (docs/mix-engine-design.md §3): a strip per MIDI channel — one
 *  not given is at unity — and the master's gain. */
export interface ChannelMix {
    strips: readonly (Strip | undefined)[];
    master: number;
}

/** Hands one event to the synth, as the preview's Player.dispatch does on the audio clock. */
export function dispatch(synth: OfflineSynth, e: MidiEvent): void {
    switch (e.kind) {
        case 'gain': synth.midiChannels?.[e.c]?.setSystemParameter?.('gain', e.value); break;
        case 'pan': synth.midiChannels?.[e.c]?.setSystemParameter?.('pan', e.value); break;
        case 'program': synth.programChange(e.c, e.g); break;
        case 'bend': synth.pitchWheel(e.c, e.value); break;
        case 'pedal': synth.controllerChange(e.c, SUSTAIN, e.v); break;
        case 'on': synth.noteOn(e.c, e.p, e.v); break;
        case 'off': synth.noteOff(e.c, e.p); break;
    }
}

/** How many frames the file holds: the last note's end and the tail. */
export function frameCount(notes: readonly PlaybackNote[], sampleRate = WAV_SAMPLE_RATE): number {
    return Math.ceil((endOf(notes) + WAV_TAIL_S) * sampleRate);
}

/** A sung voice mixed into a file (docs/singing-design.md §5): its WAV, where in the file it
 *  starts (seconds — a count-in's lead), and its length. */
export interface VoiceTrack {
    wav: string; at: number; duration: number;
    /** The practice menu's fader for the voice (0–1); 1, or absent, as rendered. */
    gain?: number;
    /** Where the file's mix places the voice (−1 left to 1 right); 0, or absent, the middle. */
    pan?: number;
    /** Which voice it is (singerCore.sungKey): a stem's name (docs/stems-api-design.md). */
    name?: string;
}

/** How long the file runs with its voices: the notes' end or the last voice's, and the tail —
 *  or the recording's end, when one is mixed in (the preview plays on to it). */
export function fileSeconds(notes: readonly PlaybackNote[], voices: readonly VoiceTrack[] | null | undefined,
    sampleRate = WAV_SAMPLE_RATE, recording?: RecordingTrack | null): number {
    let seconds = frameCount(notes, sampleRate) / sampleRate;
    for (const v of voices ?? []) { seconds = Math.max(seconds, v.at + v.duration + WAV_TAIL_S); }
    if (recording) { seconds = Math.max(seconds, recording.at + recording.left.length / recording.sampleRate); }
    return seconds;
}

/**
 * The recording beside the chart, mixed into a file (docs/recording-design.md §7): its two
 * channels as the preview plays it — rendered by the preview's own player at the speed, pitch and
 * gain it sounds with (RecordingPlayer.render) — where its second 0 stands in the file (the
 * count-in's lead), and its gain against the synth's raw output.
 */
export interface RecordingTrack {
    left: Float32Array; right: Float32Array; sampleRate: number; at: number; gain: number;
    /** Where the file's mix places it (−1 left to 1 right); 0, or absent, as recorded. */
    pan?: number;
}

/** The preview synth's master gain (previewSynth.ts), which the exports leave out (fileLevel): a
 *  recording is mixed in at its fader over it, so the two stand as they do in the preview. */
export const PREVIEW_MASTER = 0.9;

/**
 * Adds the recording's two channels into the file's from `track.at` seconds, resampled to
 * `sampleRate` by linear interpolation when the rates differ. As {@link mixIn}: the channels grow
 * to hold it, and the two arrays returned are the ones to use from here on; a negative `at` leaves
 * that much of its head out.
 */
export function mixInStereo(left: Float32Array, right: Float32Array, track: RecordingTrack,
    sampleRate = WAV_SAMPLE_RATE): [Float32Array, Float32Array] {
    const start = Math.max(0, Math.round(track.at * sampleRate));
    const skip = track.at < 0 ? Math.min(track.left.length, Math.round(-track.at * track.sampleRate)) : 0;
    const ratio = track.sampleRate / sampleRate;
    const frames = Math.max(0, Math.floor((track.left.length - skip) / ratio));
    const needed = start + frames;
    if (needed > left.length) {
        const l = new Float32Array(needed), r = new Float32Array(needed);
        l.set(left); r.set(right);
        left = l; right = r;
    }
    const sl = track.left, sr = track.right;
    const [pl, pr] = panGains(track.pan ?? 0);
    const gl = track.gain * pl, gr = track.gain * pr;
    for (let i = 0; i < frames; i++) {
        const pos = skip + i * ratio;
        const i0 = Math.floor(pos), t = pos - i0;
        const i1 = i0 + 1 < sl.length ? i0 + 1 : i0;
        left[start + i] += (sl[i0] * (1 - t) + sl[i1] * t) * gl;
        right[start + i] += (sr[i0] * (1 - t) + sr[i1] * t) * gr;
    }
    return [left, right];
}

/** A volume and a place laid on the sound so far — the mix's `score` row on the score's sound,
 *  before the recording comes in: the two channels by the gain and panGains. */
export function setFile(left: Float32Array, right: Float32Array, gain: number, pan: number): void {
    const [pl, pr] = panGains(pan);
    const g = Number.isFinite(gain) ? Math.max(0, gain) : 1;
    const gl = g * pl, gr = g * pr;
    if (gl === 1 && gr === 1) { return; }
    for (let i = 0; i < left.length; i++) {
        left[i] *= gl;
        right[i] *= gr;
    }
}

/** A decoded WAV: one channel (several averaged), at the file's own rate. */
export interface DecodedWav { sampleRate: number; samples: Float32Array }

/**
 * Reads a RIFF WAVE file: 16-bit PCM (what the singing engine writes), 24- and 32-bit PCM and
 * 32-bit float, any channel count, averaged to one. Throws on anything else.
 */
export function decodeWav(bytes: Uint8Array): DecodedWav {
    const { sampleRate, channels } = decodeWavChannels(bytes);
    if (channels.length === 1) { return { sampleRate, samples: channels[0] }; }
    const samples = new Float32Array(channels[0].length);
    for (let f = 0; f < samples.length; f++) {
        let sum = 0;
        for (const c of channels) { sum += c[f]; }
        samples[f] = sum / channels.length;
    }
    return { sampleRate, samples };
}

/** A decoded WAV with its channels apart: a player's recording kept in stereo (exportPreview.ts, DawPlayer.capture). */
export interface DecodedWavChannels { sampleRate: number; channels: Float32Array[] }

/** Reads a RIFF WAVE file as decodeWav does, each channel on its own. */
export function decodeWavChannels(bytes: Uint8Array): DecodedWavChannels {
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const tag = (at: number) => String.fromCharCode(bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
    if (bytes.length < 12 || tag(0) !== 'RIFF' || tag(8) !== 'WAVE') { throw new Error('not a WAV file'); }
    let format = 0, channels = 0, sampleRate = 0, bits = 0;
    let data: { at: number; length: number } | undefined;
    for (let at = 12; at + 8 <= bytes.length; ) {
        const id = tag(at), size = view.getUint32(at + 4, true);
        if (id === 'fmt ') {
            format = view.getUint16(at + 8, true);
            channels = view.getUint16(at + 10, true);
            sampleRate = view.getUint32(at + 12, true);
            bits = view.getUint16(at + 22, true);
            if (format === 0xFFFE && size >= 26) { format = view.getUint16(at + 32, true); }   // WAVE_FORMAT_EXTENSIBLE: the sub-format's first word
        } else if (id === 'data') {
            data = { at: at + 8, length: Math.min(size, bytes.length - at - 8) };
            break;
        }
        at += 8 + size + (size & 1);
    }
    if (!data || channels === 0 || sampleRate === 0) { throw new Error('a WAV with no fmt or data chunk'); }
    const bytesPer = bits / 8;
    const frames = Math.floor(data.length / (bytesPer * channels));
    const read: (i: number) => number =
        format === 1 && bits === 16 ? i => view.getInt16(data!.at + i * 2, true) / 32768
        : format === 1 && bits === 24 ? i => { const b = data!.at + i * 3; return ((bytes[b] | (bytes[b + 1] << 8) | (bytes[b + 2] << 16)) << 8 >> 8) / 8388608; }
        : format === 1 && bits === 32 ? i => view.getInt32(data!.at + i * 4, true) / 2147483648
        : format === 3 && bits === 32 ? i => view.getFloat32(data!.at + i * 4, true)
        : (() => { throw new Error(`a WAV of format ${format}, ${bits} bits is not read`); })();
    const out = Array.from({ length: channels }, () => new Float32Array(frames));
    for (let f = 0; f < frames; f++) {
        for (let c = 0; c < channels; c++) { out[c][f] = read(f * channels + c); }
    }
    return { sampleRate, channels: out };
}

/**
 * Adds a mono voice into both channels from `at` seconds, resampled to `sampleRate` by linear
 * interpolation. A negative `at` is a voice that begins before the file does (the engine's WAV
 * starts VOICE_LEAD_S before the score's 0, docs/singing-design.md §3): that much of its head is
 * left out and the rest starts at 0 — until session 1153 it was moved to 0 whole, and sang
 * 0.3 s late in every export. The channels grow when the voice and its tail run past them; the
 * two arrays returned are the channels to use from here on.
 */
export function mixIn(left: Float32Array, right: Float32Array, voice: DecodedWav, at: number,
    sampleRate = WAV_SAMPLE_RATE, gain = 1, pan = 0): [Float32Array, Float32Array] {
    const start = Math.max(0, Math.round(at * sampleRate));
    const skip = at < 0 ? Math.min(voice.samples.length, Math.round(-at * voice.sampleRate)) : 0;
    const ratio = voice.sampleRate / sampleRate;
    const frames = Math.floor((voice.samples.length - skip) / ratio);
    const needed = start + frames + Math.ceil(WAV_TAIL_S * sampleRate);
    if (needed > left.length) {
        const l = new Float32Array(needed), r = new Float32Array(needed);
        l.set(left); r.set(right);
        left = l; right = r;
    }
    const src = voice.samples;
    // (its place between the speakers: the mix's `pan` of the voice — panGains, 1 and 1 in the middle)
    const [pl, pr] = panGains(pan);
    const gl = gain * pl, gr = gain * pr;
    for (let i = 0; i < frames; i++) {
        const pos = skip + i * ratio;
        const i0 = Math.floor(pos), t = pos - i0;
        const s = i0 + 1 < src.length ? src[i0] * (1 - t) + src[i0 + 1] * t : src[i0];
        left[start + i] += s * gl;
        right[start + i] += s * gr;
    }
    return [left, right];
}

/**
 * Plays `notes` through `synth` from the start and returns the two channels. Every event is
 * given to the synth before the block it falls in is rendered. `pause`, when given, is awaited
 * every `pauseEvery` frames, so a long piece does not hold the extension host for its whole
 * render.
 *
 * A synth that renders its channels apart (`processSplit`) is mixed HERE, by the one mixer
 * (mixCore.mixBlock): each channel's line through its strip of `mix`, then the effects line, into
 * the file. With no `mix` every strip is at unity and the sum is the synth's own mix (to a float's
 * rounding: −124 dB, Lab sessions/p1412/split), so the files sound as they did.
 */
export async function renderNotes(synth: OfflineSynth, notes: readonly PlaybackNote[],
    sampleRate = WAV_SAMPLE_RATE, pause?: () => Promise<void>, pauseEvery = sampleRate * 4,
    mix?: ChannelMix,
): Promise<[Float32Array, Float32Array]> {
    // Notes that carry levels (the faders, as the lines' gains) play each track on its own line.
    const events = toEvents(linesFor(notes) ? onLines(notes) : notes, 0);
    ensureChannels(synth, events);
    const total = frameCount(notes, sampleRate);
    const left = new Float32Array(total), right = new Float32Array(total);
    // The lines' blocks, when the synth gives lines: one per channel, and the effects'.
    const split = synth.processSplit && synth.midiChannels ? synth.midiChannels.length : 0;
    const lines: [Float32Array, Float32Array][] = [];
    for (let c = 0; c < split; c++) { lines.push([new Float32Array(RENDER_BLOCK), new Float32Array(RENDER_BLOCK)]); }
    const effects: Line = [new Float32Array(split ? RENDER_BLOCK : 0), new Float32Array(split ? RENDER_BLOCK : 0)];
    let next = 0, sincePause = 0;
    for (let filled = 0; filled < total; ) {
        while (next < events.length && Math.round(events[next].t * sampleRate) <= filled) {
            dispatch(synth, events[next++]);
        }
        const n = Math.min(RENDER_BLOCK, total - filled);
        if (split) {
            for (const [l, r] of lines) { l.fill(0); r.fill(0); }
            effects[0].fill(0); effects[1].fill(0);
            synth.processSplit!(lines, effects[0], effects[1], 0, n);
            mixBlock(lines, mix?.strips ?? [], effects, mix?.master ?? 1, left, right, filled, n);
        } else {
            synth.process(left, right, filled, n);
        }
        filled += n;
        sincePause += n;
        if (pause && sincePause >= pauseEvery) { sincePause = 0; await pause(); }
    }
    return [left, right];
}

/**
 * The file's level: the whole piece scaled as one, its loudest sample at {@link WAV_PEAK}, so the
 * sound and the balance of the parts are the preview's and only the volume is the file's own.
 * The synth's raw output is quiet (a piano piece peaks some 17 dB down), and the preview's level
 * is whatever the listener's volume makes it, so its master gain is not copied; nor is its soft
 * limiter (previewSynth.ts), which a piece scaled as one never needs. Returns the gain applied
 * (1 for silence).
 */
export function fileLevel(left: Float32Array, right: Float32Array): number {
    let peak = 0;
    for (let i = 0; i < left.length; i++) {
        peak = Math.max(peak, Math.abs(left[i]), Math.abs(right[i]));
    }
    if (peak === 0) { return 1; }
    const gain = WAV_PEAK / peak;
    for (let i = 0; i < left.length; i++) {
        left[i] *= gain;
        right[i] *= gain;
    }
    return gain;
}

/** One channel as 16-bit samples, what the MP3 encoder takes: −1..1 onto −32767..32767, past
 *  either end held there. */
export function toInt16(samples: Float32Array): Int16Array {
    const out = new Int16Array(samples.length);
    for (let i = 0; i < samples.length; i++) {
        const s = Math.max(-1, Math.min(1, samples[i]));
        out[i] = Math.round(s * 32767);
    }
    return out;
}

/** What the MP3 writing needs of an encoder — lamejs's Mp3Encoder has these. */
export interface Mp3Encoder {
    encodeBuffer(left: Int16Array, right?: Int16Array): Uint8Array;
    flush(): Uint8Array;
}

/**
 * The two channels encoded as one MP3 stream: fed to the encoder a stretch of whole MP3 frames at
 * a time, then flushed, the pieces joined. `pause`, when given, is awaited between stretches, as
 * the render does.
 */
export async function encodeMp3(encoder: Mp3Encoder, left: Float32Array, right: Float32Array,
    pause?: () => Promise<void>, framesPerStretch = MP3_FRAME * 64,
): Promise<Uint8Array> {
    const l = toInt16(left), r = toInt16(right);
    const pieces: Uint8Array[] = [];
    for (let at = 0; at < l.length; at += framesPerStretch) {
        const end = Math.min(l.length, at + framesPerStretch);
        const piece = encoder.encodeBuffer(l.subarray(at, end), r.subarray(at, end));
        if (piece.length > 0) { pieces.push(piece); }
        if (pause && end < l.length) { await pause(); }
    }
    const last = encoder.flush();
    if (last.length > 0) { pieces.push(last); }
    const out = new Uint8Array(pieces.reduce((n, p) => n + p.length, 0));
    let o = 0;
    for (const p of pieces) { out.set(p, o); o += p.length; }
    return withGaplessTag(out, l.length);
}

/** The samples the encoder puts before the music (LAME's ENCDELAY; lamejs is its port). A decoder
 *  adds 529 of its own: MEASURED 2026-11-20 (Lab sessions/p1339/align/lame.mjs) — a click at 1 s
 *  came out of ffmpeg 1105 samples (25.1 ms) late from lamejs's untagged file. */
export const MP3_ENCODER_DELAY = 576;

/**
 * The MP3 with an Info frame ahead of it carrying a LAME tag — the encoder's delay and the padding
 * after the last sample — so that a gapless decoder (ffmpeg, Chromium's decodeAudioData, the usual
 * players) gives back the samples exactly as they went in, the file's 0 at the music's 0. lamejs
 * writes no tag: every export was 25.1 ms late, an export with the recording beside the chart off
 * its seconds by that much (Shosa's request 3, 2026-11-20, measured 34 ms with the limiter's 6).
 * The Info frame is a silent frame of the stream's own header (decoders that read no tag play it as
 * 26 ms of silence, as for any LAME file). The stream as given when it is not frames this can read.
 *
 * Layout (LAME's own, "Mp3 Info Tag rev 1"): the frame header, the side information (zeros), then
 * "Info", the Xing flags (frames, bytes, TOC, quality) and their fields, then the 36-byte LAME tag,
 * whose last two bytes are the CRC-16 of the frame's first 190 bytes.
 */
export function withGaplessTag(stream: Uint8Array, inputSamples: number): Uint8Array {
    const frames = mp3Frames(stream);
    if (!frames || frames.count === 0) {
        return stream;
    }
    const padding = frames.count * MP3_FRAME - MP3_ENCODER_DELAY - inputSamples;
    if (padding < 0 || padding > 4095) {
        return stream;
    }
    // The first frame's header, unpadded: the same version, layer, rate and mode.
    const h = stream.subarray(0, 4);
    const header = [h[0], h[1], h[2] & ~0x02, h[3]];
    const mono = (h[3] >> 6) === 3;
    const length = Math.floor(144 * frames.kbps * 1000 / frames.sampleRate);
    const info = new Uint8Array(length);
    info.set(header, 0);
    let at = 4 + (mono ? 17 : 32);
    const put = (bytes: ArrayLike<number>) => { info.set(bytes, at); at += bytes.length; };
    const u32 = (v: number) => [(v >>> 24) & 255, (v >>> 16) & 255, (v >>> 8) & 255, v & 255];
    const total = length + stream.length;
    put([0x49, 0x6e, 0x66, 0x6f]);                  // "Info": a constant bit rate
    put(u32(0x0f));                                 // frames, bytes, TOC, quality follow
    put(u32(frames.count));
    put(u32(total));
    put(Array.from({ length: 100 }, (_, i) => Math.floor(i * 256 / 100)));   // CBR: an even TOC
    put(u32(0));                                    // quality
    put(Array.from('LAME3.100', c => c.charCodeAt(0)));
    put([0x01]);                                    // tag revision 0, constant bit rate
    put([0]);                                       // lowpass: not said
    put(u32(0)); put([0, 0, 0, 0]);                 // peak, the two replay gains: none
    put([0]);                                       // encoding flags, ATH
    put([Math.min(255, frames.kbps)]);              // the bit rate
    put([MP3_ENCODER_DELAY >> 4, ((MP3_ENCODER_DELAY & 15) << 4) | (padding >> 8), padding & 255]);
    put([0, 0]);                                    // misc, MP3 gain
    put([0, 0]);                                    // surround, preset
    put(u32(total));                                // music length: from this frame to the last
    const music = crc16(stream, 0, stream.length);
    put([music >> 8, music & 255]);                 // the music's CRC
    const crc = crc16(info, 0, 190);
    put([crc >> 8, crc & 255]);
    const out = new Uint8Array(total);
    out.set(info, 0);
    out.set(stream, length);
    return out;
}

/** The MPEG-1 Layer III frames of a stream that begins with one: how many, at what bit rate (the
 *  first frame's) and sample rate. Null when it is not such a stream. */
export function mp3Frames(stream: Uint8Array): { count: number; kbps: number; sampleRate: number } | null {
    const kbpsOf = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    const ratesOf = [44100, 48000, 32000];
    let at = 0, count = 0, kbps = 0, sampleRate = 0;
    while (at + 4 <= stream.length) {
        const b1 = stream[at + 1], b2 = stream[at + 2];
        // Sync, MPEG-1, Layer III.
        if (stream[at] !== 0xff || (b1 & 0xfe) !== 0xfa) {
            return null;
        }
        const k = kbpsOf[b2 >> 4], r = ratesOf[(b2 >> 2) & 3];
        if (!k || !r) {
            return null;
        }
        if (count === 0) { kbps = k; sampleRate = r; }
        at += Math.floor(144 * k * 1000 / r) + ((b2 >> 1) & 1);
        count++;
    }
    return at === stream.length ? { count, kbps, sampleRate } : null;
}

/** CRC-16 as LAME's tag computes it (polynomial 0x8005, reflected: CRC-16/ARC). */
export function crc16(bytes: Uint8Array, from: number, to: number): number {
    let crc = 0;
    for (let i = from; i < to; i++) {
        crc ^= bytes[i];
        for (let b = 0; b < 8; b++) {
            crc = crc & 1 ? (crc >>> 1) ^ 0xa001 : crc >>> 1;
        }
    }
    return crc & 0xffff;
}
