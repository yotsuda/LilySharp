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

// The preview's SoundFont synth — the browser half, bundled by esbuild.js into
// out/synth/preview-synth.js and loaded by the preview page as window.LysSynth beside
// the synth's worklet processor (out/synth/lys-synth-processor.js: synthProcessor.ts, with
// spessasynth_core in it; this file speaks to it through synthLink.ts). The page
// script in extension.ts (getPreviewHtml) owns the AudioContext, the Play button and the
// auditions; this file owns the synth, its sound font and the scheduling. The pure parts
// are playbackCore.ts. Design: docs/playback-design.md.
//
// The extension's tsconfig has no DOM lib (the host side runs in Node); this file alone
// runs in the page, so it pulls the DOM types in itself.
/// <reference lib="dom" />

import { SynthLink } from './synthLink';
import {
    BEND_CENTRE, DRUM_CHANNEL, Lines, Lookahead, MAX_CHANNEL, MidiEvent, PlaybackNote, SoundingCursor,
    channelsOf, countIn, endOf, fromOffset, instrumentsOnly, linesFor, onLines, loopNotes, loopPlace, loopRounds, playBarsWindow, playSpan, playSpanWindow, practiceNotes, underMixSwitches, programOf, toEvents,
    TrackSound, withTrackSounds,
    nextVoiceEntry, soundStart, strikeKey, strikeKeys, voiceBadge, voiceBar, voiceEntryEarly, voiceRound, voiceBarShown, voiceCues, voiceProgress, voiceRowProgress, voiceStillSinging, withVoiceLead,
} from './playbackCore';
import { masterBus, panStage, scoreBus } from './masterBus';
import { RecordingPlayer } from './recordingPlayer';
import { RECORDING_DEFAULTS, RECORDING_LIMITS, barAt, recordingPlan, recordingSecondAt, scoreBars, scoreTimeAt, timeWarp, unwarpTime, warpKey, warpBeats, warpNotes, warpTime } from '../recordingCore';

export type SynthState = 'loading' | 'ready' | 'failed' | 'none';
export interface SynthStatus { state: SynthState; detail?: string }

/** How far ahead of the clock events are handed to the synth. Short while the page is
 *  visible, so a Stop leaves little queued; longer while it is hidden, where the browser
 *  fires a timer about once a second. */
const HORIZON_VISIBLE_S = 0.25;
const HORIZON_HIDDEN_S = 1.5;
const PUMP_MS = 50;
/** The channel the auditions strike on (the step keys, Alt+P, the caret): the last one,
 *  which a score's parts take only past fourteen pitched sounds. */
const AUDITION_CHANNEL = 15;
/** The channels a synth starts with (spessasynth_core's sixteen). */
const SYNTH_CHANNELS = 16;
const ALL_SOUND_OFF = 120;
const SUSTAIN = 64;

/** The worklet module, from its URL; failing that (a host that will not hand a worklet a
 *  cross-origin module), from a blob of the same text. */
async function addProcessor(ctx: AudioContext, url: string): Promise<void> {
    try {
        await ctx.audioWorklet.addModule(url);
    } catch (first) {
        const text = await (await fetch(url)).text();
        const blob = URL.createObjectURL(new Blob([text], { type: 'text/javascript' }));
        try {
            await ctx.audioWorklet.addModule(blob);
        } catch {
            throw first;
        } finally {
            URL.revokeObjectURL(blob);
        }
    }
}


/** One playback: the events of a note list from an offset, pumped to the synth ahead
 *  of the clock, from the audio time t0. */
export class Player {
    /** Seconds into the piece at which the last note ends. */
    readonly end: number;
    private look: Lookahead;
    private readonly channels: number[];
    private notes: readonly PlaybackNote[];
    private timer: ReturnType<typeof setInterval> | null;
    private scheduledUntil = 0;   // audio time of the last event handed out
    private readonly silent = new Set<string>();   // the strikes left out from now on (silence)

    /** The audio time the piece's `offset` sounds at — the page's highlight clock. */
    constructor(private readonly synth: SynthLink, private readonly ctx: AudioContext,
                notes: readonly PlaybackNote[], private readonly offset: number, readonly t0: number,
                private readonly lines: Lines | null = null) {
        this.notes = notes;
        const events = toEvents(notes, offset);
        this.look = new Lookahead(events);
        this.channels = channelsOf(events);
        this.end = endOf(notes, offset);
        this.timer = setInterval(() => this.pump(), PUMP_MS);
        this.pump();
    }

    /** The same notes with other instruments for some tracks (instrumentsOnly; owner's request
     *  2026-11-27): the events from here on are the new sounds', and each channel takes its sound
     *  now — the notes ringing ring on, nothing is struck again, the clock does not move. */
    retune(sounds: ReadonlyMap<number, TrackSound>): void {
        if (sounds.size === 0) { return; }
        this.notes = withTrackSounds(this.notes, sounds);
        const look = new Lookahead(toEvents(this.notes, this.offset));
        // (on from what is already with the synth: what was handed out is taken again here, unsent)
        const now = new Map<number, number>();
        for (const e of look.take(this.look.handedOutUntil)) { if (e.kind === 'program') { now.set(e.c, e.g); } }
        this.look = look;
        const at = this.ctx.currentTime;
        for (const [c, g] of now) { this.synth.programChange(c, g, at); }
        if (!this.timer && !look.done) { this.timer = setInterval(() => this.pump(), PUMP_MS); }
    }

    private pump(): void {
        if (!this.timer) { return; }
        const hidden = typeof document !== 'undefined' && document.hidden;
        const upTo = this.ctx.currentTime - this.t0 + (hidden ? HORIZON_HIDDEN_S : HORIZON_VISIBLE_S);
        for (const e of this.look.take(upTo)) {
            if (e.kind === 'on' && this.silent.has(strikeKey(e))) { continue; }
            const time = this.t0 + e.t;
            this.scheduledUntil = Math.max(this.scheduledUntil, time);
            this.dispatch(e, time);
        }
        if (this.look.done) { clearInterval(this.timer); this.timer = null; }
    }

    private dispatch(e: MidiEvent, at: number): void {
        switch (e.kind) {
            // A line's fader (PlaybackNote.A). The synth takes it at once, not at `at`: a gain
            // stands at a playback's start, before its first note, with nothing of the last
            // playback left to hear it (PreviewSynth.play waits for the queue to drain).
            case 'gain': this.synth.setGain(e.c, e.value); break;
            // A line's place (PlaybackNote.X: the file's mix), at once as its gain is.
            case 'pan': this.synth.setPan(e.c, e.value); break;
            case 'program': this.synth.programChange(e.c, e.g, at); break;
            case 'bend': this.synth.pitchWheel(e.c, e.value, at); break;
            case 'pedal': this.synth.controllerChange(e.c, SUSTAIN, e.v, at); break;
            case 'on': this.synth.noteOn(e.c, e.p, e.v, at); break;
            case 'off': this.synth.noteOff(e.c, e.p, at); break;
        }
    }

    /** Whether the playback's tracks are on lines of their own (its notes carried levels): then a
     *  fader is a line's gain, and `setLevel` reaches it. */
    get lined(): boolean { return this.lines !== null; }

    /** A track's level NOW — its fader while it is dragged (owner's request 2026-11-28): the gain
     *  of the track's lines, which the synth takes at once and gives the notes sounding too. One
     *  small message a line; no note is planned again. False where the playback has no lines (its
     *  notes carry no levels: the faders are their velocities), and nothing is done. */
    setLevel(track: number, level: number): boolean {
        if (!this.lines) { return false; }
        const gain = Number.isFinite(level) ? Math.max(0, level) : 1;
        for (const c of [this.lines.pitched.get(track), this.lines.kits.get(track)]) {
            if (c !== undefined) { this.synth.setGain(c, gain); }
        }
        return true;
    }

    /** A track's place NOW (−1 left to 1 right) — the file's mix read again while it plays: the
     *  pan of the track's lines, as `setLevel` their gain. False where the playback has no lines. */
    setPlace(track: number, pan: number): boolean {
        if (!this.lines) { return false; }
        const place = Number.isFinite(pan) ? Math.max(-1, Math.min(1, pan)) : 0;
        for (const c of [this.lines.pitched.get(track), this.lines.kits.get(track)]) {
            if (c !== undefined) { this.synth.setPan(c, place); }
        }
        return true;
    }

    /** Seconds from t0 up to which the events are already with the synth (-1 before any): what
     *  `silence` can no longer take back. */
    get handedOutUntil(): number { return this.look.handedOutUntil; }

    /** Leaves `notes` (of the list played) unstruck from here on — a part whose voice comes in
     *  while it plays (owner's request 2026-11-11). Their ends still go out, and silence nothing
     *  that sounds; a strike already handed to the synth sounds. */
    silence(notes: readonly PlaybackNote[]): void {
        // (on the playback's own lines: the page hands the notes on the server's channels)
        for (const key of strikeKeys(this.lines ? onLines(notes, this.lines) : notes, this.offset)) { this.silent.add(key); }
    }

    /** Stops now, and silences what was already queued ahead of the clock: the synth
     *  keeps a time-ordered queue that stopAll does not empty, so an All Sound Off goes
     *  in behind the last queued event. Returns the audio time by which all is quiet. */
    stop(): number {
        if (this.timer) { clearInterval(this.timer); this.timer = null; }
        this.synth.stopAll(true);
        const quietAt = Math.max(this.ctx.currentTime, this.scheduledUntil) + 0.02;
        for (const c of this.channels) {
            // All Sound Off lifts no pedal: the next Play would ring from its first note.
            this.synth.controllerChange(c, SUSTAIN, 0, quietAt);
            this.synth.controllerChange(c, ALL_SOUND_OFF, 0, quietAt);
            this.synth.pitchWheel(c, BEND_CENTRE, quietAt);
        }
        return quietAt;
    }
}

/** The synth's output gain before its limiter, at the default font's level. */
const MASTER_GAIN = 0.9;

/**
 * The synth of one preview page: Lily#'s worklet (SynthLink) on the page's AudioContext, its
 * sound font fetched from the URL the extension gave, its output through a gain and a
 * soft limiter (many voices at once used to clip the oscillator player's sum). State
 * is reported through `onStatus`; `ready` says whether it can play.
 */
export class PreviewSynth {
    state: SynthState = 'loading';
    private synth: SynthLink | null = null;
    private readonly master: GainNode;
    private bankSerial = 0;
    private bankId: string | null = null;
    private quietAt = 0;
    private player: Player | null = null;
    /** A strum's strings still queued (`strike` with a gap): pitch → its audio-time onset. */
    private readonly onsets = new Map<number, number>();
    private readonly init: Promise<void>;

    constructor(readonly ctx: AudioContext, processorUrl: string, soundFontUrl: string,
                private readonly onStatus: (s: SynthStatus) => void) {
        this.master = ctx.createGain();
        this.master.gain.value = MASTER_GAIN;
        const limiter = ctx.createDynamicsCompressor();
        limiter.threshold.value = -10;
        limiter.knee.value = 12;
        limiter.ratio.value = 12;
        limiter.attack.value = 0.002;
        limiter.release.value = 0.12;
        this.master.connect(limiter);
        // (to the page's master, the listener's volume and place for everything — through the
        // score's bus, where the mix's `score` row sets the score's sound as one)
        limiter.connect(scoreBus(ctx).input);
        // `init` is the synth alone. setSoundFont awaits it, so it must not await
        // setSoundFont back: until session 901's third build start() did, and the two
        // waited on each other for ever — the log stopped at "the worklet answered",
        // no font was ever fetched, and every Play fell back to the oscillator patches.
        this.init = this.start(processorUrl);
        // Asked now, so a font asked after it — while the worklet starts — wins (setSoundFont).
        void this.setSoundFont(soundFontUrl);
    }

    get ready(): boolean { return this.state === 'ready' && this.synth !== null; }

    /** The sound font's level brought to the default font's (fontLevelCore.ts; the extension
     *  measures it and says it: 'synthLevel'): a factor on the synth's output, before its limiter
     *  and before the voices meet it — the band as loud whichever font plays it. */
    setLevel(gain: number): void {
        const g = Number.isFinite(gain) && gain > 0 ? gain : 1;
        this.master.gain.setTargetAtTime(MASTER_GAIN * g, this.ctx.currentTime, 0.01);
    }

    private readonly waiters: ((ready: boolean) => void)[] = [];

    /** Resolves true once the synth can play, false when it fails, is unloaded or
     *  `timeoutMs` passes first. The caller resumes the context (a gesture) before
     *  waiting: the worklet's processor is built, and the bank parsed, only once the
     *  audio thread runs — a page's context is suspended until its first click. */
    whenReady(timeoutMs: number): Promise<boolean> {
        if (this.ready) { return Promise.resolve(true); }
        if (this.state !== 'loading') { return Promise.resolve(false); }
        return new Promise<boolean>(resolve => {
            let done = false;
            const settle = (ok: boolean) => { if (!done) { done = true; resolve(ok); } };
            this.waiters.push(settle);
            setTimeout(() => settle(false), timeoutMs);
        });
    }

    private settle(state: SynthState, detail: string): void {
        this.state = state;
        this.onStatus({ state, detail });
        if (state !== 'loading') {
            const waiting = this.waiters.splice(0);
            for (const w of waiting) { w(state === 'ready'); }
        }
    }

    // Every stage is reported, because the stages that need the audio thread —
    // the processor's construction (SynthLink.ready) and the bank's parsing (addBank) —
    // do not complete while the context is suspended, and a log that stops at a stage
    // says which one is waiting (owner's report 2026-10-11: no synth line at all).
    private async start(processorUrl: string): Promise<void> {
        try {
            this.settle('loading', 'adding the worklet processor (context ' + this.ctx.state + ')');
            await addProcessor(this.ctx, processorUrl);
            const synth = new SynthLink(this.ctx);
            synth.connect(this.master);
            this.synth = synth;
            this.settle('loading', 'synth created (context ' + this.ctx.state + ')');
            void synth.ready.then(() => this.onStatus({ state: this.state, detail: 'the worklet answered' }));
        } catch (e) {
            this.settle('failed', 'the synth did not start: ' + String(e));
        }
    }

    /** Loads (or replaces) the sound font; an empty URL unloads it, and the page falls
     *  back to its oscillator patches. The latest asked wins, counted when it is ASKED, not
     *  when the worklet is ready: a page reloaded for a new font (its resource roots changed)
     *  starts with the font its HTML was written with, and the extension's message for the
     *  new one comes while the worklet starts. Counted after the wait, the page's own old font
     *  came second and won; the webview then refused it (HTTP 401: its folder is no longer a
     *  root) and nothing was loaded — the preview fell silent (owner's report 2026-11-27,
     *  MuseScore 4's MS Basic.sf3 set as the sound font). */
    async setSoundFont(url: string): Promise<void> {
        const serial = ++this.bankSerial;
        await this.init;   // never rejects: start() reports its own failure
        if (!this.synth || serial !== this.bankSerial) { return; }   // (another font asked meanwhile)
        if (!url) {
            this.settle('none', 'no sound font');
            return;
        }
        this.settle('loading', 'fetching ' + url);
        try {
            const started = Date.now();
            const response = await fetch(url);
            if (!response.ok) { throw new Error('HTTP ' + response.status); }
            const buffer = await response.arrayBuffer();
            if (serial !== this.bankSerial) { return; }   // another font was asked for meanwhile
            const mb = (buffer.byteLength / 1048576).toFixed(1);
            this.settle('loading', 'fetched ' + mb + ' MB in ' + (Date.now() - started)
                + ' ms; the synth parses it once the audio thread runs (context ' + this.ctx.state + ')');
            const id = 'lys-' + serial;
            await this.synth.addBank(buffer, id);
            if (this.bankId) { await this.synth.deleteBank(this.bankId); }
            this.bankId = id;
            if (serial !== this.bankSerial) { return; }
            this.settle('ready', mb + ' MB in ' + (Date.now() - started) + ' ms: ' + url);
        } catch (e) {
            if (serial !== this.bankSerial) { return; }
            this.settle('failed', 'the sound font did not load (' + String(e) + '): ' + url);
        }
    }

    /** Plays `notes` from `offset` seconds into the piece, starting at audio time t0 at
     *  the earliest (later if the previous playback's queue is still draining). */
    play(notes: readonly PlaybackNote[], offset: number, t0: number): Player {
        if (!this.synth) { throw new Error('the synth is not ready'); }
        this.stop();
        // Notes that carry levels (the practice menu's faders, as the lines' gains) play each
        // track on a line of its own; the others on the server's channels, as ever.
        const lines = linesFor(notes);
        const lined = lines ? onLines(notes, lines) : notes;
        this.ensureChannels(lined);
        const start = Math.max(t0, this.quietAt + 0.05);
        this.player = new Player(this.synth, this.ctx, lined, offset, start, lines);
        return this.player;
    }

    /** Gives the synth the channels the notes' lines name (playbackCore.onLines: past the sixteen
     *  it starts with), then resets it: a channel so made has every controller at 0 — its volume
     *  too — and a kit's flag whatever its number until a reset (audioRenderCore.ensureChannels has
     *  the measurement). Nothing sounds then: the last playback was stopped, and each playback and
     *  each audition sets its channel's program again. */
    private ensureChannels(notes: readonly PlaybackNote[]): void {
        if (!this.synth) { return; }
        let last = -1;
        for (const n of notes) { if (typeof n.C === 'number' && n.C <= MAX_CHANNEL) { last = Math.max(last, n.C); } }
        if (last < this.channels) { return; }
        while (this.channels <= last) { this.synth.addChannel(); this.channels++; }
        this.synth.reset();
    }

    /** The channels the synth in the worklet has: counted here, as they are asked for (the worklet
     *  makes each one asked, in order, before the events that follow). ⚠️ The count must not run
     *  ahead of the worklet: a note on a channel it does not have stops ALL its sound (measured in
     *  a browser with spessasynth_lib 4.3.14, whose own list counted an added channel twice: Lab
     *  sessions/p1414/browser — the second kit's line, 41, and everything after it, silent). */
    private channels = SYNTH_CHANNELS;

    /** Stops the playback, if one is on. */
    stop(): void {
        if (this.player) {
            this.quietAt = this.player.stop();
            this.player = null;
        }
    }

    /** Strikes an audition — pitches held until `release` — with a program (the part's,
     *  or -1 for the timbre family's); the drum family (timbre 9, which the server gives
     *  drum notes alone) strikes the drum channel. Returns the channel struck.
     *  `strumS` > 0: one after another in the order given, that many seconds apart, on the
     *  AUDIO clock — the page's timers, which a hidden preview fires about once a second, sent
     *  the strings after the first out together as a chord (owner's report 2026-10-24).
     *  `apart` (with a strum): each string stops as the next sounds — a bass's, whose low
     *  chord is muddy (owner's request, same day). */
    strike(pitches: readonly number[], timbre: number, program: number, velocity = 100, strumS = 0,
           apart = false): number {
        if (!this.synth) { return -1; }
        const drums = timbre === 9;
        const c = drums ? DRUM_CHANNEL : AUDITION_CHANNEL;
        if (!drums) { this.synth.programChange(c, programOf(program, timbre)); }
        const now = this.ctx.currentTime;
        const keys = pitches.map(p => Math.max(0, Math.min(127, Math.round(p))));
        keys.forEach((key, i) => {
            if (i === 0 || strumS <= 0) {
                this.synth!.noteOn(c, key, velocity);
                this.onsets.delete(key);
            } else {
                const at = now + i * strumS;
                // Apart: the string before goes off just as this one comes on.
                if (apart && keys[i - 1] !== key) { this.synth!.noteOff(c, keys[i - 1], at); }
                this.synth!.noteOn(c, key, velocity, at);
                this.onsets.set(key, at);
            }
        });
        return c;
    }

    /** Releases what `strike` held. A strum's string still queued is released at its own
     *  onset, behind it in the synth's time-ordered queue, so it never rings on. */
    release(channel: number, pitches: readonly number[]): void {
        if (!this.synth || channel < 0) { return; }
        const now = this.ctx.currentTime;
        for (const p of pitches) {
            const key = Math.max(0, Math.min(127, Math.round(p)));
            const onset = this.onsets.get(key);
            this.onsets.delete(key);
            if (onset !== undefined && onset > now) {
                this.synth.noteOff(channel, key, onset);
            } else {
                this.synth.noteOff(channel, key);
            }
        }
    }
}

/** What the page script reaches: window.LysSynth. */
const api = {
    create(ctx: AudioContext, processorUrl: string, soundFontUrl: string,
           onStatus: (s: SynthStatus) => void): PreviewSynth {
        return new PreviewSynth(ctx, processorUrl, soundFontUrl, onStatus);
    },
    SoundingCursor,
    programOf,
    instrumentsOnly,
    withTrackSounds,
    playSpan,
    practiceNotes, underMixSwitches,
    loopNotes,
    loopPlace,
    loopRounds,
    playSpanWindow,
    playBarsWindow,
    countIn,
    fromOffset,
    voiceCues,
    voiceBadge,
    voiceBarShown,
    voiceProgress,
    voiceBar,
    voiceRound,
    voiceRowProgress,
    voiceStillSinging,
    withVoiceLead,
    soundStart,
    nextVoiceEntry,
    voiceEntryEarly,
    // The file's mix (docs/mix-engine-design.md §4): the page's master (the listener's), and a line's place.
    masterBus,
    panStage,
    scoreBus,       // (the score's sound set as one: the mix's `score` row)
    // The recording beside a chart (docs/recording-design.md).
    RecordingPlayer,
    RECORDING_DEFAULTS,
    RECORDING_LIMITS,
    recordingPlan,
    scoreBars,
    barAt,
    recordingSecondAt,
    scoreTimeAt,
    timeWarp,
    warpKey,
    warpTime,
    unwarpTime,
    warpNotes,
    warpBeats,
};

declare global {
    interface Window { LysSynth: typeof api }
}
(window as Window).LysSynth = api;
