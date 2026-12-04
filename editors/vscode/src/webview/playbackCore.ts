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

// The preview player's pure half: the server's note list (lilysharp/playback, seconds)
// turned into the MIDI events the SoundFont synth is sent, in order; a cursor that hands
// them out a little ahead of the clock; and the cursor the follow-along highlight reads.
// No DOM, no WebAudio — the node tests drive it (test/playbackCore.test.ts). The browser
// half is previewSynth.ts; docs/playback-design.md is the design.

/** One note as the server sends it (LilySharp.Core.Playback.PlaybackNote): seconds, a MIDI
 *  pitch (fractional for a quarter tone), velocity, the source position and the printed
 *  copy's ordinal for the highlight, the oscillator patches' timbre family, and the
 *  channel and General MIDI program the .mid export plays it with. */
export interface PlaybackNote {
    T: number; D: number; P: number; V: number;
    S: number; O?: number; I?: number; C?: number; G?: number;
    /** The note's track, an index into the response's Parts. */
    N?: number;
    /** Which stroke of its chord this is, in a chord row that plays a strokes part. */
    K?: number;
    /** A note of a sung part in a section none of its voices sings: its instrument plays it. */
    U?: boolean;
    /** Who sings the note's section, in a sung part with several singer lines: the voices' keys. */
    W?: string[] | null;
    /** The bar the note is printed in, from 0 (PlaybackNote.M): the A-B repeat picks its bars by it. */
    M?: number;
    /** Of a note a `%` sounds (S and O are the mark's): the source offset of the note it plays
     *  again (PlaybackNote.Q; not R, which marks a relayed candidate's notes) — what tells the bar's notes apart (playSpanWindow). */
    Q?: number | null;
    /** A note of a part the practice menu has off, kept only to measure a loop's round and the
     *  A-B window by (practiceNotes' keepSilent); never sounded or lit. Page-side, not the server's. */
    Z?: boolean;
    /** A light, not a note: a `%` lit for the bars it sounds (PlaybackNote.L; owner's request
     *  2026-11-16). Nothing sounds it (isLight); the follow-along lights it, a video too. */
    L?: boolean;
    /** A light for the editor only (PlaybackResponse.Lights): a rest, a form section's name, a
     *  syllable, lit in the text while it lasts — never sounded, nor lit on the score. */
    E?: number | boolean;
    /** The level of the note's line, 1 as it comes — set where the practice menu's faders are the
     *  lines' gains (practiceNotes' `lines`, docs/mix-engine-design.md §3) and sent to the synth as
     *  the channel's gain (toEvents). Page-side, not the server's. */
    A?: number;
    /** Where the note's line stands between the speakers, −1 left to 1 right — the file's mix
     *  (`pan`, practiceNotes' `mix`), set beside A and sent to the synth as the channel's pan
     *  (toEvents). Page-side, not the server's. */
    X?: number;
}

/** A metronome beat as the server sends it: seconds, and whether it opens a bar. */
export interface PlaybackBeat { T: number; A: boolean }

/** How the practice menu plays the score: its tempo (1 = as written), the parts silenced
 *  (by track name), whether the metronome clicks, the parts the score does not sound that it
 *  turned on (`extraOn`, by name; owner's request 2026-11-08), and the sung lyrics it turned
 *  off (`voicesOff`, by part; docs/singing-design.md §5). */
export interface Practice {
    speed: number; muted: readonly string[]; click: boolean;
    /** The metronome's level, a gain (owner's request 2026-12-04: its fader in the tempo panel) —
     *  the clicks of the metronome and of the count-in; 1 or absent as they come, 0 silent. */
    clickLevel?: number;
    extraOn?: readonly string[]; voicesOff?: readonly string[];
    /** The voices the score does not sing itself that the menu turned on (the file's other
     *  singable lyrics, by part; session 1163). */
    voicesOn?: readonly string[];
    /** The instruments the menu turned on for parts the score only sings (a singer's staff: its
     *  instrument is off by default, the voice sings; session 1165) — then both sound. */
    instrumentsOn?: readonly string[];
    /** The file's mix (docs/mix-engine-design.md §4): each line's gain and place — the one thing
     *  that sets a line's level (the mixer's faders write its rows, 2026-11-28): an instrument's
     *  gain scales its notes' velocity (one rule for the preview's synth, the MIDI output and the
     *  exports; 127 is the ceiling), a sung voice's is a gain on its WAV, and at 0 a line is
     *  silent. Null or absent: no mix is known (the notes carry no place); an empty one: the file
     *  sets nothing, and every line stands in the middle. */
    mix?: MixLevels | null;
}

/** What the file's mix sets of one line: its gain (1 as written, 0 silent) and its place between
 *  the speakers (−1 left, 0 the middle, 1 right). One not set is absent. */
export interface MixLine {
    gain?: number; pan?: number;
    /** The line's switch (`on` / `off`, owner's decision 2026-11-28): false — it does not sound,
     *  its level and place kept; true — it does, a part the score does not sound too. Absent: as
     *  the score has it. */
    on?: boolean;
}

/** The file's mix as the page and the exports apply it (mixLevels): the instruments' lines by
 *  track name (PlaybackResponse.Parts — a chord track's is `NAME (chords)`), the voices by the
 *  part they sing, the recording beside the file, and the score's sound as a whole — everything but
 *  the recording (the `score` row: the mixer's Score fader and knob). */
export interface MixLevels {
    parts?: Readonly<Record<string, MixLine>>;
    voices?: Readonly<Record<string, MixLine>>;
    audio?: MixLine;
    score?: MixLine;
}

/** The mix as the server answers it (LilySharp.Core.Playback.PlaybackMix). */
export interface PlaybackMix {
    Name?: string | null; Own?: string | null; Names?: readonly string[] | null;
    Lines?: readonly { Kind: string; Name?: string | null; Track?: string | null; Volume?: number | null; Gain?: number | null; Pan?: number | null; On?: boolean | null }[] | null;
}

/** The server's mix by line (MixLevels); null when it sets nothing — no `mix` in the file, or
 *  none of its rows names a line this score sounds. */
export function mixLevels(mix: PlaybackMix | null | undefined): MixLevels | null {
    const parts: Record<string, MixLine> = {}, voices: Record<string, MixLine> = {};
    const out: { parts?: Record<string, MixLine>; voices?: Record<string, MixLine>; audio?: MixLine; score?: MixLine } = {};
    for (const l of mix?.Lines ?? []) {
        const line: MixLine = {};
        if (typeof l.Gain === 'number' && Number.isFinite(l.Gain)) { line.gain = Math.max(0, l.Gain); }
        if (typeof l.Pan === 'number' && Number.isFinite(l.Pan)) { line.pan = Math.max(-1, Math.min(1, l.Pan)); }
        if (typeof l.On === 'boolean') { line.on = l.On; }
        if (line.gain === undefined && line.pan === undefined && line.on === undefined) { continue; }
        if ((l.Kind === 'part' || l.Kind === 'chords') && l.Track) { parts[l.Track] = line; out.parts = parts; }
        else if (l.Kind === 'voice' && l.Track) { voices[l.Track] = line; out.voices = voices; }
        else if (l.Kind === 'audio') { out.audio = line; }
        else if (l.Kind === 'score') { out.score = line; }
    }
    return out.parts || out.voices || out.audio || out.score ? out : null;
}

/** `mixLevels` read backwards: a mix by line as the server would answer it — the mixer's faders
 *  while no mix is heard (PracticeState.mixNow), for an export that sounds as the preview does. */
export function mixOfLevels(levels: MixLevels | null | undefined): PlaybackMix {
    const lines: { Kind: string; Track?: string | null; Gain?: number | null; Pan?: number | null; On?: boolean | null }[] = [];
    const add = (kind: string, track: string | null, line: MixLine | undefined) => {
        if (line && (typeof line.gain === 'number' || typeof line.pan === 'number' || typeof line.on === 'boolean')) {
            lines.push({ Kind: kind, Track: track, Gain: line.gain ?? null, Pan: line.pan ?? null,
                ...(typeof line.on === 'boolean' ? { On: line.on } : {}) });
        }
    };
    for (const [track, line] of Object.entries(levels?.parts ?? {})) { add('part', track, line); }
    for (const [track, line] of Object.entries(levels?.voices ?? {})) { add('voice', track, line); }
    add('audio', null, levels?.audio);
    add('score', null, levels?.score);
    return { Name: null, Lines: lines };
}

/** A mix line's gain: 1 where the mix sets none. */
export function mixGain(line: MixLine | null | undefined): number {
    const g = line?.gain;
    return typeof g === 'number' && Number.isFinite(g) ? Math.max(0, g) : 1;
}

/** A mix line's place: the middle (0) where the mix sets none. */
export function mixPan(line: MixLine | null | undefined): number {
    const p = line?.pan;
    return typeof p === 'number' && Number.isFinite(p) ? Math.max(-1, Math.min(1, p)) : 0;
}

/** The mix's row for a sung voice: its part's (a voice's key is its part, or `part#line` for one
 *  of several singer lines — singerCore.sungKey). */
export function voiceMix(mix: MixLevels | null | undefined, key: string): MixLine | undefined {
    const voices = mix?.voices;
    if (!voices) { return undefined; }
    const hash = key.indexOf('#');
    return voices[key] ?? (hash > 0 ? voices[key.slice(0, hash)] : undefined);
}

/** A sung voice of the file as the switches need it: its key (singerCore.sungKey) and whether
 *  the score shown sings it itself. */
export interface SwitchedVoice { key: string; inScore: boolean }

/**
 * The practice menu's lists with a mix's switches laid on them (owner's decision 2026-11-28:
 * a line's on / off is kept in the mix, a part the score does not sound turned on too) — ONE
 * reading for the preview's mixer (whose buttons then show the mix's word), the exports and
 * `lysc wav`:
 * - a line `off`: its part is muted (and not among the parts turned on); its voice is off;
 * - a line `on`: its part is not muted, and sounds where the score leaves it out (`extra`) or
 *   only sings it (the instrument beside the voice); its voice sings, also one the score does not.
 * A line with no switch is left as the lists have it. A voice's row is its part's (voiceMix).
 */
export function underMixSwitches<T extends Practice>(practice: T, mix: MixLevels | null | undefined,
    extra: readonly string[] | null = null, voices: readonly SwitchedVoice[] | null = null): T {
    const without = (names: readonly string[] | undefined, name: string) => (names ?? []).filter(n => n !== name);
    const withOne = (names: readonly string[] | undefined, name: string) => (names ?? []).includes(name) ? [...(names ?? [])] : [...(names ?? []), name];
    let out: T = practice;
    for (const [name, line] of Object.entries(mix?.parts ?? {})) {
        if (typeof line.on !== 'boolean') { continue; }
        out = line.on
            ? { ...out, muted: without(out.muted, name), instrumentsOn: withOne(out.instrumentsOn, name),
                extraOn: (extra ?? []).includes(name) ? withOne(out.extraOn, name) : out.extraOn }
            : { ...out, muted: withOne(out.muted, name), instrumentsOn: without(out.instrumentsOn, name), extraOn: without(out.extraOn, name) };
    }
    for (const voice of voices ?? []) {
        const on = voiceMix(mix, voice.key)?.on;
        if (typeof on !== 'boolean') { continue; }
        out = on
            ? { ...out, voicesOff: without(out.voicesOff, voice.key), voicesOn: voice.inScore ? out.voicesOn : withOne(out.voicesOn, voice.key) }
            : { ...out, voicesOff: withOne(out.voicesOff, voice.key), voicesOn: without(out.voicesOn, voice.key) };
    }
    return out;
}

/**
 * What a place between the speakers multiplies the left and the right channel by — ONE law for
 * every kind of line: the synth's own for a channel's `pan` (measured, spessasynth_core 4.3.22,
 * Lab sessions/p1414/gain/gain.mjs: the middle changes nothing, a side all the way has the other
 * silent and its own 3.01 dB up, half way +2.32 and −5.33 dB), which the voices, the recording,
 * the score as a whole and the listener's master are given here: constant power, the middle at 1.
 */
export function panGains(pan: number): [number, number] {
    const p = Number.isFinite(pan) ? Math.max(-1, Math.min(1, pan)) : 0;
    if (p === 0) { return [1, 1]; }
    if (p === -1) { return [Math.SQRT2, 0]; }
    if (p === 1) { return [0, Math.SQRT2]; }
    const a = (p + 1) * Math.PI / 4;
    return [Math.SQRT2 * Math.cos(a), Math.SQRT2 * Math.sin(a)];
}

/** A note's velocity at `level`: scaled and rounded, never below 1 while the level is above 0
 *  (a MIDI velocity of 0 is a note off) and never above 127. */
export function velocityAt(velocity: number, level: number): number {
    return level <= 0 ? 0 : Math.max(1, Math.min(127, Math.round(velocity * level)));
}

/** The metronome's sounds, GM drum keys: the high wood block on a bar's first beat, the low
 *  one on the others. */
export const CLICK_ACCENT = 76;
export const CLICK_BEAT = 77;

/**
 * A click of the metronome or the count-in at `level` (Practice.clickLevel): on lines (`lines`, the
 * faders are the lines' gains) the level is channel 9's gain — the clicks alone are on it (linesOf)
 * — and set at 1 too, so a level left by an earlier list does not stay; else it scales the velocity.
 */
export function clickNote(t: number, accent: boolean, level: number, lines: boolean): PlaybackNote {
    const v = accent ? 120 : 95;
    const n: PlaybackNote = { T: t, D: 0.08, P: accent ? CLICK_ACCENT : CLICK_BEAT, V: lines ? v : velocityAt(v, level),
        S: -1, O: 0, I: 9, C: DRUM_CHANNEL, G: 0, N: -1 };
    if (lines) { n.A = level; }
    return n;
}

/** Practice.clickLevel as a gain: 1 when not set. */
export function clickGain(practice: Pick<Practice, 'clickLevel'>): number {
    const g = practice.clickLevel;
    return typeof g === 'number' && Number.isFinite(g) ? Math.max(0, g) : 1;
}

/**
 * The notes the preview plays under the practice menu (owner's request 2026-10-25): the muted
 * parts' notes left out, every time stretched to the tempo (80% plays each second in 1.25),
 * and, with the metronome on, a wood-block click on every beat. The clicks carry no source
 * position, so nothing lights for them. `extra` names the parts the score does not sound
 * (PlaybackResponse.Extra): their notes are left out unless the menu turned them on. A part's
 * gain in the file's mix (`mix.parts`) scales its notes' velocity; at 0 the part is silent, as if
 * muted (a pedal change carries no velocity and is left as it is).
 */
export function practiceNotes(notes: readonly PlaybackNote[], parts: readonly string[] | null,
    beats: readonly PlaybackBeat[] | null, practice: Practice, extra: readonly string[] | null = null,
    keepSilent = false, lines = false): PlaybackNote[] {
    const silent = new Set([...practice.muted, ...(extra ?? [])]);
    for (const name of practice.extraOn ?? []) { if (!practice.muted.includes(name)) { silent.delete(name); } }
    // A line sounds at its gain in the file's mix (Practice.mix): at 0 it is silent.
    const mix = practice.mix ?? null;
    const lineLevel = (name: string) => mixGain(mix?.parts?.[name]);
    if (mix?.parts && parts) {
        for (const name of parts) { if (lineLevel(name) <= 0) { silent.add(name); } }
    }
    const k = 1 / (practice.speed > 0 ? practice.speed : 1);
    const faded = !!parts && !!mix?.parts && Object.keys(mix.parts).length > 0;
    // A part turned off is left out — or, with keepSilent, kept marked Z: what a loop's round and
    // the A-B window are measured on is every part, whatever sounds (owner's report 2026-11-17:
    // every part off but the recording, the round was 0 s and the recording never sounded).
    const isSilent = (n: PlaybackNote) => !!(parts && typeof n.N === 'number' && silent.has(parts[n.N]));
    const out = notes
        .filter(n => keepSilent || !isSilent(n))
        .map(n => {
            const z = keepSilent && isSilent(n);
            const name = parts && typeof n.N === 'number' && n.N >= 0 && n.N < parts.length ? parts[n.N] : null;
            const level = faded && name !== null && !isPedal(n) ? lineLevel(name) : 1;
            if (k === 1 && level === 1 && !z && !lines) { return n; }
            // On lines the fader is the line's gain (A: the synth of our own gives the track a channel
            // of its own, linesFor) and the note keeps its velocity — its timbre; else it scales the
            // velocity, the one thing a MIDI port and the plain tones take.
            const m: PlaybackNote = lines ? { ...n, T: n.T * k, D: n.D * k, A: level }
                : { ...n, T: n.T * k, D: n.D * k, V: level === 1 ? n.V : velocityAt(n.V, level) };
            // …and the line's place, where a mix is known (an empty one too: the middle is said, so
            // a line a mix placed before stands there no more). A port and the tones have no place.
            if (lines && mix) { m.X = name !== null ? mixPan(mix.parts?.[name]) : 0; }
            if (z) { m.Z = true; }
            return m;
        });
    const played = out;
    const clicks = clickGain(practice);
    if (practice.click && beats && clicks > 0) {
        for (const b of beats) { played.push(clickNote(b.T * k, b.A, clicks, lines)); }
        played.sort((a, b) => a.T - b.T);
    }
    return played;
}

/** The channel the auditions strike on (the step keys, Alt+P, the caret): no line takes it. */
export const AUDITION_CHANNEL = 15;

/** The line of each track (onLines): the channel its pitched notes play on, and its drum notes'. */
export interface Lines { pitched: ReadonlyMap<number, number>; kits: ReadonlyMap<number, number> }

/**
 * A LINE for every track of `notes` (docs/mix-engine-design.md §3): a channel no other track plays
 * on, so that a channel's gain is one part's fader. The server's channels are the `.mid`'s sixteen
 * — past fifteen pitched parts the parts of one program share, and every kit is channel 9 — which
 * a synth of our own need not keep to (it makes channels as asked).
 *
 * A track's pitched notes take the next channel from 0, stepping over each sixteen's tenth (a
 * kit's by General MIDI, here too) and the auditions' channel; its drum notes take a kit's channel
 * past the sixteen (25, 41, …). Channel 9 itself is left to what has no track — the metronome's
 * clicks and the count-in — so no part's fader moves them. The tracks are taken in the order of
 * their numbers, whatever the notes' order: the same tracks get the same lines from any offset.
 */
export function linesOf(notes: readonly PlaybackNote[]): Lines {
    const pitchedTracks = new Set<number>(), kitTracks = new Set<number>();
    for (const n of notes) {
        if (onATrack(n)) { (channelOf(n) === DRUM_CHANNEL ? kitTracks : pitchedTracks).add(n.N!); }
    }
    const pitched = new Map<number, number>(), kits = new Map<number, number>();
    let next = 0;
    for (const track of [...pitchedTracks].sort((a, b) => a - b)) {
        while (next % 16 === DRUM_CHANNEL || next === AUDITION_CHANNEL) { next++; }
        pitched.set(track, next++);
    }
    [...kitTracks].sort((a, b) => a - b).forEach((track, i) => kits.set(track, 16 * (i + 1) + DRUM_CHANNEL));
    return { pitched, kits };
}

const onATrack = (n: PlaybackNote) => typeof n.N === 'number' && n.N >= 0 && !isLight(n);

/**
 * The notes on their tracks' lines: each one's channel (C) its line's. `lines` is a playback's own
 * (linesOf of its whole list), so a part of that list — the notes a voice silences mid-play — lands
 * on the same channels. A note of no track, or of a track `lines` does not know, stays where it is.
 */
export function onLines(notes: readonly PlaybackNote[], lines: Lines = linesOf(notes)): PlaybackNote[] {
    return notes.map(n => {
        if (!onATrack(n)) { return n; }
        const c = (channelOf(n) === DRUM_CHANNEL ? lines.kits : lines.pitched).get(n.N!);
        return c === undefined ? n : { ...n, C: c };
    });
}

/** The lines of a list whose notes carry levels (PlaybackNote.A: the faders are the lines' gains),
 *  null for a list that carries none — it plays on the server's channels, as it always did. */
export function linesFor(notes: readonly PlaybackNote[]): Lines | null {
    return notes.some(n => typeof n.A === 'number') ? linesOf(notes) : null;
}

/** Whether a channel is a kit's: the tenth of each sixteen (General MIDI's, and a line's — onLines). */
export const isKitChannel = (c: number) => c % 16 === DRUM_CHANNEL;

export type MidiEvent =
    | { t: number; kind: 'gain'; c: number; value: number }
    | { t: number; kind: 'pan'; c: number; value: number }
    | { t: number; kind: 'program'; c: number; g: number }
    | { t: number; kind: 'bend'; c: number; value: number }
    | { t: number; kind: 'pedal'; c: number; v: number }
    | { t: number; kind: 'on'; c: number; p: number; v: number }
    | { t: number; kind: 'off'; c: number; p: number };

/** The General MIDI drum channel (0-based). */
export const DRUM_CHANNEL = 9;
/** The pitch wheel at rest, on its 14-bit scale. */
export const BEND_CENTRE = 8192;
/** One semitone of the wheel at the synth's default range (±2 semitones over 0..16383). */
export const BEND_PER_SEMITONE = 4096;
/** Below this, a fractional pitch is the integer one (floating-point dust, not a quarter tone). */
const BEND_EPSILON = 0.01;

/**
 * The program a timbre family sounds with when no part names one (the oscillator
 * patches' families, PlaybackNote.I / MidiNote.Timbre: 0 piano, 1 flute, 2 reed,
 * 3 strings, 4 guitar, 5 bass, 6 brass, 7 organ, 8 voice, 9 drums): the nearest GM voice.
 */
export const FAMILY_PROGRAM: readonly number[] = [0, 73, 71, 48, 24, 33, 61, 19, 52, 0];

/** The last channel a note may name: the server's are 0–15, a line's (onLines) may lie past them. */
export const MAX_CHANNEL = 255;

/** The channel a note plays on: the server's (or its line's), else the drum channel for the drum
 *  family, else the first. */
export function channelOf(note: { C?: number; I?: number }): number {
    if (typeof note.C === 'number' && note.C >= 0 && note.C <= MAX_CHANNEL) { return note.C; }
    return note.I === 9 ? DRUM_CHANNEL : 0;
}

/** The program a note (or an audition) sounds with: the server's when it named one
 *  (0-127), else the timbre family's. */
export function programOf(program: number | undefined, timbre: number | undefined): number {
    if (typeof program === 'number' && program >= 0 && program <= 127) { return program; }
    const t = typeof timbre === 'number' ? timbre : 0;
    return FAMILY_PROGRAM[t] ?? 0;
}

/** The order of events at one instant: a pedal's lift before anything, so the old notes end under
 *  it; a note's off before its own re-strike; the programs, the bends and a pedal's press before
 *  the notes they catch. */
const KIND_ORDER: Record<Exclude<MidiEvent['kind'], 'pedal'>, number> = { off: 0, gain: 1, pan: 1, program: 1, bend: 2, on: 3 };
const orderOf = (e: MidiEvent) => e.kind === 'pedal' ? (e.v === 0 ? -1 : 2) : KIND_ORDER[e.kind];

/** An entry of the note list that is the sustain pedal changing (LilySharp.Core.Playback.PlaybackNote.PedalPitch), not a note. */
export const isPedal = (n: { P: number }) => n.P < 0;
/** An entry of the note list that only lights a mark (PlaybackNote.L): no sound plays it. */
export const isLight = (n: { L?: boolean }) => n.L === true;

/**
 * The list from `offset` on, for a seek, a loop or a count-in: what starts before it is dropped,
 * and a pedal held down across it goes down at `offset`, or the music would start dry and a later
 * change would lift nothing. The list is in time order, as the server sends it.
 */
export function fromOffset(notes: readonly PlaybackNote[], offset: number): PlaybackNote[] {
    const held = new Map<number, PlaybackNote>();
    const lit: PlaybackNote[] = [];
    const out: PlaybackNote[] = [];
    for (const n of notes) {
        if (n.T >= offset - 0.001) { out.push(n); }
        else if (isPedal(n)) {
            if (n.V > 0) { held.set(channelOf(n), n); } else { held.delete(channelOf(n)); }
        }
        // A `%` lit across the offset stays lit for the rest of its bars.
        else if (isLight(n) && n.T + n.D > offset + 0.001) { lit.push({ ...n, T: offset, D: n.T + n.D - offset }); }
    }
    return [...[...held.values()].map(n => ({ ...n, T: offset })), ...lit, ...out];
}

/**
 * The events of `notes` from `offset` (seconds into the piece) on, timed from the
 * offset. Notes already past the offset are dropped whole (re-striking half a note reads
 * worse than starting cleanly at the next onset). Each pitched channel's program is set
 * at the start, and again where a note of another program starts (an instrument change in
 * the music); a quarter-tone note bends its channel's wheel for its duration and
 * centres it after (one wheel per channel: a quarter tone sounding against a plain note
 * on the same channel bends both — the .mid export has the same limit). A channel whose notes
 * carry a level (PlaybackNote.A: the notes are on lines) is given it as its gain at the start.
 */
export function toEvents(notes: readonly PlaybackNote[], offset = 0): MidiEvent[] {
    const events: MidiEvent[] = [];
    const programs = new Map<number, number>();
    const sounding = new Map<number, number>();
    const gains = new Map<number, number>(), level = new Map<number, number>();
    const pans = new Map<number, number>(), place = new Map<number, number>();
    for (const n of notes) {
        if (n.T < offset - 0.001 || isLight(n)) { continue; }
        const c = channelOf(n);
        // A line's level (PlaybackNote.A) is its channel's gain: the first at the start, and a
        // note of another level changes it where it starts.
        if (typeof n.A === 'number' && !isPedal(n)) {
            if (!gains.has(c)) { gains.set(c, n.A); }
            else if (level.get(c) !== n.A) { events.push({ t: micro(Math.max(0, n.T - offset)), kind: 'gain', c, value: n.A }); }
            level.set(c, n.A);
        }
        // …and its place (PlaybackNote.X) the channel's pan, the same way.
        if (typeof n.X === 'number' && !isPedal(n)) {
            if (!pans.has(c)) { pans.set(c, n.X); }
            else if (place.get(c) !== n.X) { events.push({ t: micro(Math.max(0, n.T - offset)), kind: 'pan', c, value: n.X }); }
            place.set(c, n.X);
        }
        if (isPedal(n)) {
            events.push({ t: micro(Math.max(0, n.T - offset)), kind: 'pedal', c, v: n.V });
            continue;
        }
        // To the microsecond: a note's end and the next one's start that are one instant can
        // differ in the last bit (a tempo the practice menu stretched, 2026-10-25), and the off
        // sorted after the re-strike silenced it — a repeated note went missing.
        const t = micro(Math.max(0, n.T - offset));
        if (!isKitChannel(c)) {
            // The channel's first program at the start; a later note of another — the part
            // changed instrument (`instrument piccolo`) — changes it where that note starts.
            const g = programOf(n.G, n.I);
            if (!programs.has(c)) { programs.set(c, g); }
            else if (sounding.get(c) !== g) { events.push({ t, kind: 'program', c, g }); }
            sounding.set(c, g);
        }
        const off = micro(t + Math.max(0.03, n.D));
        // The key below the pitch, bent UP by the fraction — the shape the .mid export
        // writes (a key and a positive wheel), not Math.round's coin toss at .5.
        const key = Math.floor(n.P + BEND_EPSILON);
        const p = Math.max(0, Math.min(127, key));
        const frac = n.P - key;
        const v = Math.max(1, Math.min(127, Math.round(n.V)));
        if (Math.abs(frac) >= BEND_EPSILON) {
            const value = Math.max(0, Math.min(16383, Math.round(BEND_CENTRE + frac * BEND_PER_SEMITONE)));
            events.push({ t, kind: 'bend', c, value });
            events.push({ t: off, kind: 'bend', c, value: BEND_CENTRE });
        }
        events.push({ t, kind: 'on', c, p, v });
        events.push({ t: off, kind: 'off', c, p });
    }
    for (const [c, g] of programs) { events.push({ t: 0, kind: 'program', c, g }); }
    for (const [c, value] of gains) { events.push({ t: 0, kind: 'gain', c, value }); }
    for (const [c, value] of pans) { events.push({ t: 0, kind: 'pan', c, value }); }
    // A stable sort keeps a note's bend before its on (pushed in that order) at equal t.
    return events
        .map((e, i) => ({ e, i }))
        .sort((a, b) => a.e.t - b.e.t || orderOf(a.e) - orderOf(b.e) || a.i - b.i)
        .map(x => x.e);
}

/** A time to the microsecond (toEvents). */
const micro = (t: number) => Math.round(t * 1e6) / 1e6;

/** A track's sound: its General MIDI program and timbre family (programOf's two). */
export interface TrackSound { G?: number; I?: number }

/**
 * Whether `after` — the notes of the text as edited while it plays — sounds as `before` but for the
 * instruments (owner's request 2026-11-27: a `midiInstrument` changed while it plays is heard at
 * once, nothing struck again). The same notes in the same order, at the same times, pitches,
 * strengths and channels, of the same tracks; only a note's program and timbre (G, I) may differ —
 * and the source positions (S, O, Q), which any edit that changes the text's length moves. Then each
 * track whose sound changed, with its one new sound: a track that sounds two instruments after the
 * edit (`instrument piccolo` in the music) is played again from where it is, not retuned, and so is
 * any other change (null). An empty map: nothing that sounds changed.
 */
export function instrumentsOnly(before: readonly PlaybackNote[], after: readonly PlaybackNote[]): Map<number, TrackSound> | null {
    if (before.length !== after.length) { return null; }
    const sound = (n: PlaybackNote) => `${n.G ?? ''}/${n.I ?? ''}`;
    const rest = (n: PlaybackNote) => {
        const { G, I, S, O, Q, ...others } = n;
        void G; void I; void S; void O; void Q;
        return JSON.stringify(others);
    };
    const changed = new Map<number, TrackSound>();
    const soundOf = new Map<number, string>();
    for (let i = 0; i < after.length; i++) {
        const b = before[i], a = after[i];
        if (rest(b) !== rest(a)) { return null; }
        if (a.N === undefined) {
            if (sound(a) !== sound(b)) { return null; }
            continue;
        }
        // (each track one sound after the edit, or it cannot be retuned as one)
        const was = soundOf.get(a.N);
        if (was !== undefined && was !== sound(a)) { return null; }
        soundOf.set(a.N, sound(a));
        if (sound(a) !== sound(b)) { changed.set(a.N, { G: a.G, I: a.I }); }
    }
    return changed;
}

/** `notes` with each listed track's sound put in (instrumentsOnly's answer). */
export function withTrackSounds(notes: readonly PlaybackNote[], sounds: ReadonlyMap<number, TrackSound>): PlaybackNote[] {
    return notes.map(n => n.N !== undefined && sounds.has(n.N) ? { ...n, G: sounds.get(n.N)!.G, I: sounds.get(n.N)!.I } : n);
}

/** When the last note from `offset` on ends, in seconds from the piece's start. */
export function endOf(notes: readonly PlaybackNote[], offset = 0): number {
    let end = offset;
    for (const n of notes) {
        if (n.T < offset - 0.001 || isPedal(n)) { continue; }
        end = Math.max(end, n.T + Math.max(0.03, n.D));
    }
    return end;
}

/**
 * The notes a Play of a stretch sounds, from 0 (owner's request 2026-10-25): the stretch the
 * score selection [lo, hi] covers (source offsets; null for the whole piece) where it FIRST
 * plays — every part sounding then, not only the selected staff's — and, with `once` (the
 * header's loop on), without the repeats inside it: a note playing a printed note again (its
 * S and O already sounded) is dropped and the time it took closed up, so the loop goes round
 * the music as written, once.
 */
export function playSpan(notes: readonly PlaybackNote[], lo: number | null, hi: number | null, once: boolean): PlaybackNote[] {
    return playSpanWindow(notes, lo, hi, once).notes;
}

/**
 * The A-B repeat's stretch (docs/ab-repeat-design.md): the printed bars `from` to `to` (PlaybackNote.M,
 * from 0, both included), where they first play, every part — and with `once`, as printed: the
 * bars a repeat inside them plays again, and the bars it jumps back to, are left out and their
 * time closed up, as a loop of a selection goes round (owner's decision 2026-11-17).
 */
export function playBarsWindow(notes: readonly PlaybackNote[], from: number, to: number, once: boolean,
    bars?: readonly number[]): { notes: PlaybackNote[]; length: number; start: number; pieces: [number, number][] } {
    return playSpanWindow(notes, null, null, once, bars, n => typeof n.M === 'number' && n.M >= from && n.M <= to);
}

/**
 * {@link playSpan}, and how long the stretch lasts — what a loop's round is. With `bars` (the
 * times the bars begin, ascending) the stretch runs from the start of the bar its first note
 * is in to the start of the bar after its last note's end, so a round is whole bars, a rest at
 * either end included (owner's report 2026-10-25); without, from its first note to the end of
 * its last.
 */
export function playSpanWindow(notes: readonly PlaybackNote[], lo: number | null, hi: number | null, once: boolean,
    bars?: readonly number[], within?: (n: PlaybackNote) => boolean): { notes: PlaybackNote[]; length: number; start: number; pieces: [number, number][] } {
    // A printed note is its place, its copy and its pitch: a chord row's chord sounds its members
    // from one place (owner's report 2026-10-25: taken for repeats, its second and third were
    // dropped and every note fell to 0 — the whole piece sounded at once, round after round).
    // And a row that plays strokes sounds them from that one place, each its own: taken for a
    // repeat, all but a chord's first stroke were dropped and the time closed up (owner's report
    // 2026-11-01, a bossa nova's four bars going round in two).
    // And a `%` sounds its bar's notes from the mark's place, each from its own (Q): taken for
    // repeats, all but each pitch's first note of the bar were dropped (owner's report 2026-11-17,
    // A-B over My Life's bars 5-8: the `%` bars sounded their first beat only).
    const key = (n: PlaybackNote) => n.S + ':' + (n.O ?? 0) + ':' + n.P + ':' + (n.K ?? 0) + ':' + (n.Q ?? '');
    const sorted = [...notes].sort((a, b) => a.T - b.T);
    // A printed note's first sounding; a later one is a repeat playing it again.
    const first = new Set<PlaybackNote>();
    const seen = new Set<string>();
    for (const n of sorted) {
        if (n.S < 0 || !seen.has(key(n))) { first.add(n); }
        if (n.S >= 0) { seen.add(key(n)); }
    }
    // `within` in place of the selection: the A-B repeat's printed bars (playBars). Once round, a note of a
    // printed bar outside it is no part of the stretch either — the bars a repeat inside it jumps back to.
    const inSpan = within ?? ((n: PlaybackNote) => lo === null || hi === null || (n.S >= lo && n.S <= hi));
    if (within && once) {
        for (const n of sorted) { if (typeof n.M === 'number' && n.M >= 0 && !within(n)) { first.delete(n); } }
    }
    let t0 = Infinity, t1 = -Infinity;
    // A light (E: a rest, a form section's name, a syllable) counts by where it begins — a section's
    // name lasts its whole section (owner's report 2026-11-17: A-B over the first two bars of a
    // section went round in the section's eight, the voice singing on past B). A bar of rests is
    // kept whole by the bar lines below.
    for (const n of sorted) {
        if (!first.has(n) || !inSpan(n)) { continue; }
        t0 = Math.min(t0, n.T);
        t1 = Math.max(t1, n.E ? n.T + Math.min(n.D, 1e-3) : n.T + n.D);
    }
    if (t0 === Infinity) { return { notes: [], length: 0, start: 0, pieces: [] }; }
    if (bars && bars.length > 0) {
        let start = -Infinity, end = Infinity;
        for (const b of bars) {
            if (b <= t0 + 1e-6) { start = b; }
            if (b >= t1 - 1e-6 && end === Infinity) { end = b; }
        }
        if (start > -Infinity) { t0 = start; }
        if (end < Infinity) { t1 = end; }
    }
    // A pedal held into the stretch goes down at its start; one held out of it lifts at its end, or
    // a loop's next round would ring on from the last.
    const window = fromOffset(sorted, t0).filter(n => n.T < t1 - 1e-6);
    // …and lasts no longer than the stretch (it would light on past the round's end).
    for (let i = 0; i < window.length; i++) {
        const n = window[i];
        if (n.E && n.T + n.D > t1 + 1e-6) { const c = { ...n, D: t1 - n.T }; if (first.has(n)) { first.add(c); } window[i] = c; }
    }
    const down = new Map<number, PlaybackNote>();
    for (const n of window) {
        if (isPedal(n)) { first.add(n); if (n.V > 0) { down.set(channelOf(n), n); } else { down.delete(channelOf(n)); } }
    }
    for (const n of down.values()) { const lift = { ...n, T: t1, V: 0 }; first.add(lift); window.push(lift); }
    if (!once) { return { notes: window.map(n => ({ ...n, T: n.T - t0 })), length: t1 - t0, start: t0, pieces: [[t0, t1]] }; }

    // The repeats' time: the merged spans the dropped notes sound in, less the time a kept note
    // sounds in — only a stretch nothing kept plays through is closed up, so a note taken for a
    // repeat by mistake can drop out but never pull the others onto one moment.
    const merge = (spans: [number, number][]) => {
        const out: [number, number][] = [];
        for (const [a, b] of spans.sort((x, y) => x[0] - y[0])) {
            const last = out[out.length - 1];
            if (last && a <= last[1] + 1e-6) { last[1] = Math.max(last[1], b); }
            else { out.push([a, b]); }
        }
        return out;
    };
    const dropped = merge(window.filter(n => !first.has(n)).map(n => [n.T, n.T + n.D] as [number, number]));
    const kept = merge(window.filter(n => first.has(n) && n.S >= 0).map(n => [n.T, n.T + n.D] as [number, number]));
    const gone: [number, number][] = [];
    for (const [a, b] of dropped) {
        let from = a;
        for (const [ka, kb] of kept) {
            if (kb <= from + 1e-6 || ka >= b - 1e-6) { continue; }
            if (ka > from + 1e-6) { gone.push([from, ka]); }
            from = Math.max(from, kb);
        }
        if (from < b - 1e-6) { gone.push([from, b]); }
    }
    const cut = (t: number) => {
        let s = 0;
        for (const [a, b] of gone) {
            if (b <= t + 1e-6) { s += b - a; }
            else if (a < t) { s += t - a; }
        }
        return s;
    };
    // A note of no printed place (a metronome click) goes with the time it falls in.
    const inGone = (t: number) => gone.some(([a, b]) => t >= a - 1e-6 && t < b - 1e-6);
    // The stretches of the score's time the list plays, in order: the window less what was closed
    // up — where a sung part's voice, a WAV in the score's time, is cut from (voiceCues).
    const pieces: [number, number][] = [];
    let at = t0;
    for (const [a, b] of gone) {
        if (a >= t1 - 1e-6) { break; }
        if (a > at + 1e-6) { pieces.push([at, a]); }
        at = Math.max(at, Math.min(b, t1));
    }
    if (at < t1 - 1e-6) { pieces.push([at, t1]); }
    return {
        notes: window.filter(n => first.has(n) && !(n.S < 0 && inGone(n.T)))
            .map(n => ({ ...n, T: n.T - t0 - cut(n.T) })),
        length: t1 - t0 - cut(t1),
        start: t0,
        pieces,
    };
}

/** Where a sung part's voice is started for a Play: `at` seconds after the list's time `listTime`
 *  sounds, the buffer from `offset` (the score's seconds), for `duration` seconds — none when it
 *  plays to the buffer's end. */
export interface VoiceCue { at: number; offset: number; duration?: number }

/**
 * Seconds the sung score is moved later before it goes to the engine, so the engine's WAV begins
 * this long before the score's 0 (docs/singing-design.md §3): the room for the first syllable's
 * consonant, which a singer places before the beat. Rendered from the score's 0 it was cut away —
 * NEUTRINO's さ at 0 had its s from −0.103 s to +0.011 s, and the 11 ms left sounded as た
 * (owner's report 2026-11-08). The WAV's time VOICE_LEAD_S is the score's 0.
 */
export const VOICE_LEAD_S = 0.3;

/** Where sound begins in `samples` within the first `within` seconds: the first sample past
 *  `threshold`, in seconds; null when nothing sounds that long. */
export function soundStart(samples: ArrayLike<number>, sampleRate: number, within: number, threshold = 0.02): number | null {
    const n = Math.min(samples.length, Math.ceil(within * sampleRate));
    for (let i = 0; i < n; i++) {
        if (Math.abs(samples[i]) > threshold) { return i / sampleRate; }
    }
    return null;
}

/**
 * The cues over a buffer that begins `lead` seconds before the score's 0 (VOICE_LEAD_S): every
 * offset moves by `lead`; a cue from the score's 0 — where the consonant before the beat lies in
 * the lead — starts `pull` seconds earlier and longer (what the voice's sound before the beat
 * needs, `pre`), as far as `at + room` allows (the instruments' own delay, `room`, when they wait
 * for it; a count-in gives the room itself). A cue from inside the score is not pulled: the
 * buffer before it is the previous syllable, not silence.
 */
export function withVoiceLead(cues: readonly VoiceCue[], lead: number, pull: number, room = 0): VoiceCue[] {
    const r6 = (x: number) => Math.round(x * 1e6) / 1e6;
    return cues.map(c => {
        const p = Math.abs(c.offset) < 1e-6 ? Math.max(0, Math.min(pull, lead, c.at + room)) : 0;
        return { at: r6(c.at - p), offset: r6(c.offset + lead - p), ...(c.duration === undefined ? {} : { duration: r6(c.duration + p) }) };
    });
}

/**
 * The voice's cues for a Play from the list's time `listTime` (docs/singing-design.md §5). The
 * voice is a WAV in the score's time; the list the instruments play is the score's time moved by
 * `lead` (a count-in's clicks before the music) and, for a stretch, cut to `pieces` — the
 * stretches of the score it plays, in order (playSpanWindow), laid out `rounds` times when the
 * loop is on, each round after a count-in of `gap` seconds (loopNotes' gap; the first round's is
 * `lead`). `pieces` null is the whole piece from its 0, to the buffer's end. A stretch stops at
 * its end, a repeat closed up in it is skipped in the voice too, and a round sings it again; a
 * buffer shorter than the music gives what it has.
 */
export function voiceCues(listTime: number, lead: number, pieces: readonly (readonly [number, number])[] | null,
    rounds: number, bufferSeconds: number, gap = 0): VoiceCue[] {
    const from = Math.max(listTime, lead);      // the list's time the music is heard from
    if (!pieces) {
        const offset = from - lead;
        return offset < bufferSeconds - 1e-6 ? [{ at: from - listTime, offset }] : [];
    }
    const length = pieces.reduce((s, [a, b]) => s + (b - a), 0);
    if (!(length > 0)) { return []; }
    const g = gap > 0 ? gap : 0;
    const cues: VoiceCue[] = [];
    for (let r = 0; r < Math.max(1, rounds); r++) {
        let t = lead + r * (length + g);        // the list's time this piece begins (after the round's count-in)
        for (const [a, b] of pieces) {
            const end = t + (b - a);
            if (end > from + 1e-6) {
                const start = Math.max(t, from);
                const offset = a + (start - t);
                const duration = Math.min(end - start, bufferSeconds - offset);
                if (duration > 1e-6) { cues.push({ at: start - listTime, offset, duration }); }
            }
            t = end;
        }
    }
    return cues;
}

/**
 * A count-in (owner's choice 2026-10-26, ROADMAP "Count-in"): one bar of the metronome's clicks
 * before `notes` play from `start` — the list's own seconds; `origin` is where the list's 0
 * stands in the score's time, and `beats` the score's beats in that time (the practice tempo
 * applied). The bar counted is the one from the first bar line at or after the start (else the
 * last bar), and the music is moved so that bar line falls where the count ends: a pickup sounds
 * over the count's last beats, and a start inside a bar comes in on its own beat — "1, 2", and
 * in on 3 — as a player counts in. `lead` is where the start now stands; null when there is no
 * bar to count (fewer than two bar lines). The clicks sound at `level`, the metronome's
 * (Practice.clickLevel; clickNote) — on lines when the music's notes are.
 */
export function countIn(notes: readonly PlaybackNote[], start: number, origin: number,
    beats: readonly PlaybackBeat[], level = 1): { notes: PlaybackNote[]; lead: number } | null {
    const lines = beats.filter(b => b.A).map(b => b.T);
    if (lines.length < 2) { return null; }
    const from = origin + start;
    const at = lines.findIndex(t => t >= from - 1e-6);
    // The bar counted, and the bar line the music's start is measured to.
    let barStart: number, barEnd: number, line: number;
    if (at >= 0 && at + 1 < lines.length) { barStart = lines[at]; barEnd = lines[at + 1]; line = lines[at]; }
    else if (at >= 1) { barStart = lines[at - 1]; barEnd = lines[at]; line = lines[at]; }
    else {
        // after the last bar line: the last whole bar, and the line its length past the last
        barStart = lines[lines.length - 2]; barEnd = lines[lines.length - 1];
        line = barEnd + (barEnd - barStart);
    }
    const length = barEnd - barStart;
    const lead = Math.max(0, length - (line - from));
    const onLines = notes.some(n => typeof n.A === 'number');
    const clicks: PlaybackNote[] = level <= 0 ? [] : beats
        .filter(b => b.T >= barStart - 1e-6 && b.T < barEnd - 1e-6)
        .map(b => clickNote(b.T - barStart, b.A, level, onLines));
    const music = fromOffset(notes, start).map(n => ({ ...n, T: n.T - start + lead }));
    return { notes: [...clicks, ...music].sort((a, b) => a.T - b.T), lead };
}

/** The practice menu as a preview holds it: the tempo, the parts silenced and the metronome
 *  (Practice), and the count-in. The loop is not here: an export plays the piece once. */
export interface PracticeState extends Practice {
    countIn: boolean;
    /** The mix the page hears in place of the score's own (its list's choice — a named mix, or
     *  `(Default)` for none); null or absent, the score's own. The exports ask the server for
     *  the notes under it. */
    mixName?: string | null;
    /** The mixer's faders and pans while NO mix is heard (`(Default)`, or a score that names
     *  none): the listener's own, kept by the page and written nowhere until Save (owner's
     *  decision 2026-11-28). An export of the score shown sounds with them (mixOfLevels). Null or
     *  absent while a named mix is heard — its rows are the text's. */
    mixNow?: MixLevels | null;
    /** The lists above are a page's that hears the file's mix: its lines' on / off are the mix's
     *  switches already (underMixSwitches), with the listener's solo, All and Play over them —
     *  an export does not lay the switches on again. */
    mixSwitched?: boolean;
    /** The recording beside the chart, while it sounds with the score (on and loaded; the
     *  practice menu's Recording line, docs/audio-design.md §1 7): the bars placed in it, how
     *  the panel plays it (AudioSettings with the chart's transpose) and its fader — the
     *  exports mix it in as Play sounds it (§7, owner's report 2026-11-16). */
    audio?: AudioAlong | null;
}

/** What a page says of the recording it sounds with the score (PracticeState.recording). */
export interface AudioAlong {
    bars: readonly { start: number; end: number }[];
    sound: { octave: number; tuning?: number; chart?: number };     // (audioCore's AudioSettings)
    level: number;
    /** The recording silent (its file's "silent", docs/accompaniment-design.md): its bars time the
     *  score and the voices, its sound is not mixed in. */
    silent?: boolean;
    /** The score's bar lines in quarter notes and the recording's second at each ([Q, T], the last the end of the last bar
     *  both have): what a player with no mixer of its own times the music by (LinkApi.recording). */
    barsQ?: [number, number][] | null;
    /** What the recording's render depends on (its octave, its parts' switches, levels and places): a player's copy of it is
     *  made again only when this changes. Null while it is not heard. */
    renderKey?: string | null;
}

/**
 * The notes a WAV, MP3 or MP4 export sounds (owner's request 2026-11-07: the export follows the
 * practice menu, the loop aside): the preview's Play of the whole piece under `practice` — the
 * same practiceNotes and countIn, in the same order and on the same beats, so the file is what
 * Play sounds. No practice (no preview open): the notes as written.
 */
export function exportNotes(notes: readonly PlaybackNote[], parts: readonly string[] | null,
    beats: readonly PlaybackBeat[] | null, practice: PracticeState | null | undefined,
    extra: readonly string[] | null = null): PlaybackNote[] {
    return exportPlan(notes, parts, beats, practice, extra).notes;
}

/**
 * {@link exportNotes} with the count-in's lead beside the notes: where the music's time 0
 * stands in the file (0 without a count-in), which a sung voice mixed into the file starts at.
 */
export function exportPlan(notes: readonly PlaybackNote[], parts: readonly string[] | null,
    beats: readonly PlaybackBeat[] | null, practice: PracticeState | null | undefined,
    extra: readonly string[] | null = null, mix: MixLevels | null = null): { notes: PlaybackNote[]; lead: number } {
    // No practice: the score as written — the parts it does not sound stay silent.
    const silentExtra = extra && extra.length > 0 && parts
        ? notes.filter(n => !(typeof n.N === 'number' && extra.includes(parts[n.N])))
        : [...notes];
    if (!practice && !mix) { return { notes: silentExtra, lead: 0 }; }
    // The file's mix (`mix`: the exported text's own, as the server read it) under the menu — or,
    // with no preview open, under a menu that changes nothing.
    const asked: PracticeState = practice ?? { speed: 1, muted: [], click: false, countIn: false };
    // The mix's switches (a part off, a part the score leaves out on): laid on the menu — unless
    // the menu is a page's that hears this mix, whose lists are the mix's already (mixSwitched;
    // its solo and its All stand over them and must not be undone here).
    const menu = mix && !asked.mixSwitched ? underMixSwitches(asked, mix, extra) : asked;
    const under: PracticeState = mix ? { ...menu, mix } : menu;
    // On lines: a file is rendered by the synth of our own, where a fader is its line's gain.
    const played = practiceNotes(notes, parts, beats, under, extra, false, true);
    if (!practice || !practice.countIn || !beats) { return { notes: played, lead: 0 }; }
    const k = 1 / (practice.speed > 0 ? practice.speed : 1);
    const counted = countIn(played, 0, 0, beats.map(b => ({ T: b.T * k, A: b.A })), clickGain(practice));
    return counted ? { notes: counted.notes, lead: counted.lead } : { notes: played, lead: 0 };
}

/** What the practice menu changes, in words for the export's message ("at 80%, with the
 *  metronome, …"); empty when it plays the score as written. */
export function practiceSummary(practice: PracticeState | null | undefined): string {
    if (!practice) { return ''; }
    const said: string[] = [];
    if (practice.speed > 0 && Math.abs(practice.speed - 1) > 1e-9) { said.push(`at ${Math.round(practice.speed * 100)}%`); }
    const clicks = clickGain(practice);
    if (practice.click && clicks > 0) {
        const db = Math.round(20 * Math.log10(clicks));
        said.push('with the metronome' + (db === 0 ? '' : ` at ${db > 0 ? '+' : ''}${db}dB`));
    }
    if (practice.countIn) { said.push('with a count-in'); }
    if (practice.muted.length > 0) { said.push(`without ${practice.muted.join(', ')}`); }
    if (practice.voicesOn && practice.voicesOn.length > 0) { said.push(`singing ${practice.voicesOn.join(', ')}`); }
    if (practice.instrumentsOn && practice.instrumentsOn.length > 0) { said.push(`with the instrument of ${practice.instrumentsOn.join(', ')}`); }
    return said.join(', ');
}

/**
 * A loop laid out ahead (owner's report 2026-10-25): `list` (from 0) one round after another,
 * each round as long as the list sounds, until `seconds` are filled — so the player's own clock
 * times every round. Restarting at a page timer's word went wrong on the MIDI output, where
 * the browser holds the page's timers to a second and a round lost or gained up to three beats.
 */
export function loopNotes(list: readonly PlaybackNote[], seconds: number, round?: number, gap?: LoopGap | null): PlaybackNote[] {
    // The round: as given (whole bars, playSpanWindow), else as long as the list sounds.
    let length = round ?? 0;
    if (!(length > 0)) { for (const n of list) { length = Math.max(length, n.T + n.D); } }
    if (length <= 0) { return [...list]; }
    // With a count-in each round (docs/transport-mixer-design.md §1 4): the clicks, then the music
    // `lead` after them — every round as the first, so a round is the count and the music.
    const lead = gap && gap.lead > 0 ? gap.lead : 0;
    const period = length + lead;
    const rounds = loopRounds(seconds, period);
    const out: PlaybackNote[] = [];
    for (let r = 0; r < rounds; r++) {
        if (lead > 0) { for (const c of gap!.clicks) { out.push({ ...c, T: c.T + r * period }); } }
        for (const n of list) { out.push(r === 0 && lead === 0 ? n : { ...n, T: n.T + r * period + lead }); }
    }
    return lead > 0 ? out.sort((a, b) => a.T - b.T) : out;
}

/** A count-in before every round of a loop (loopNotes): its clicks from the count's start, and
 *  where the music comes in after them — countIn's notes and lead for the round's first bar. */
export interface LoopGap { lead: number; clicks: readonly PlaybackNote[] }

/**
 * Where a loop's list is at its time `listTime` (docs/transport-mixer-design.md §1 4): the list
 * plays rounds of `round` seconds of music, each after a count-in of `gap` seconds (0: none), and
 * `countFix` is where the first round's music begins (the first count-in; `gap` or 0). `tau` is
 * the time into the round's music — 0 while a count-in sounds — and `counting` how far into that
 * count-in it is (null in the music).
 */
export function loopPlace(listTime: number, countFix: number, round: number, gap: number): { tau: number; counting: number | null } {
    const tau = listTime - countFix;
    if (tau < 0) { return { tau: 0, counting: countFix > 0 ? Math.max(0, listTime) : null }; }
    if (!(round > 0)) { return { tau, counting: null }; }
    const g = gap > 0 ? gap : 0;
    const m = tau % (round + g);
    if (g > 0 && m >= round - 1e-9) { return { tau: 0, counting: Math.max(0, m - round) }; }
    return { tau: Math.min(m, round), counting: null };
}

/** How many rounds of `length` seconds loopNotes lays out to cover `seconds`: at least one, at most 500. */
export function loopRounds(seconds: number, length: number): number {
    return Math.max(1, Math.min(500, Math.ceil(seconds / length)));
}

/** A sung voice's state in the preview: its text is new and the engine has not been asked yet
 *  (`waiting` — the text is resting, or the setting leaves it to Play), the host is having it
 *  sung (`preparing`), the page has decoded its WAV and a Play will use it (`ready`), or it
 *  will not be sung (`failed`, with the engine's sentence). The microphone pulses only in
 *  `preparing` (owner's report 2026-11-08, session 1148: it pulsed while nothing was being sung). */
export type VoiceState = 'waiting' | 'preparing' | 'ready' | 'failed';
export interface VoiceStatus { part: string; state: VoiceState; detail?: string }

/**
 * The toolbar's voice badge (owner's request 2026-11-08: the pane says whether the voice is
 * being prepared or ready): one sign for all the score's voices — `failed` if any is, else
 * `preparing` if any is, else `waiting` if any is, else `ready` — with a title that names the
 * parts; null with no voice (no engine, no sung part), when nothing is shown.
 */
export function voiceBadge(voices: readonly VoiceStatus[]): { state: VoiceState; title: string } | null {
    if (voices.length === 0) { return null; }
    const of = (state: VoiceState) => voices.filter(v => v.state === state);
    // A nameless entry is the placeholder the page keeps between one document's voices being
    // dropped and the next document's being named (the mic stays grey, not blue or gone).
    const names = (list: readonly VoiceStatus[]) => list.map(v => v.part).filter(Boolean).join(', ');
    const failed = of('failed'), preparing = of('preparing'), waiting = of('waiting'), ready = of('ready');
    const readyLine = ready.length > 0 ? [`ready: ${names(ready)}`] : [];
    const waitingLine = waiting.length > 0 ? [`not sung yet: ${names(waiting)}`] : [];
    if (failed.length > 0) {
        const lines = failed.map(v => `${v.part}: not sung${v.detail ? ` — ${v.detail}` : ''} (its instrument plays)`);
        const rest = [preparing.length > 0 ? `preparing: ${names(preparing)}` : '', ...waitingLine, ...readyLine].filter(Boolean);
        return { state: 'failed', title: [...lines, ...rest].join('\n') };
    }
    if (preparing.length > 0) {
        const who = names(preparing);
        return { state: 'preparing', title: [`singing${who ? ' ' + who : ''}… (the instrument plays until the voice is ready)`, ...waitingLine, ...readyLine].join('\n') };
    }
    if (waiting.length > 0) {
        const who = names(waiting);
        return { state: 'waiting', title: [`voice not sung yet${who ? ': ' + who : ''} (the instrument plays until it is)`, ...readyLine].join('\n') };
    }
    return { state: 'ready', title: `voice ready: ${names(ready)}` };
}

/** Whether the bar under Play shows: only while the engine is singing a voice (owner's request
 *  2026-11-09, session 1179), not for a voice waiting, read from the cache, or not named yet. */
export function voiceBarShown(parts: readonly { state: VoiceState; singing?: boolean }[]): boolean {
    return parts.some(p => p.state === 'preparing' && p.singing === true);
}

/** Whether a part is being sung once a state word has come: the word says so, or it only repeats
 *  `preparing` over a part the engine is already singing (owner's report 2026-11-09, session 1185: a
 *  Play pressed meanwhile asks the host for the voices again, and the bar went out). */
export function voiceStillSinging(wasSinging: boolean | undefined, state: VoiceState, singing: boolean | undefined): boolean {
    return singing === true || (state === 'preparing' && wasSinging === true);
}

/** A voice's weight in the bar when nothing is known of how long it takes. */
const VOICE_DEFAULT_ESTIMATE_MS = 3000;
/** How far the bar goes on a voice's estimate alone: only the engine's answer finishes it. */
const VOICE_ESTIMATE_CEILING = 0.95;

/**
 * How far the voices are, 0 to 1, for the bar under Play (owner's request 2026-11-09, session 1178).
 * The engine says nothing until a voice is done, and sings one at a time: so the voices ready count
 * whole, and the one being sung by `elapsedMs` (since the last one landed) against its estimate.
 * An estimate, each part weighed by how long it should take; a part that failed does not count.
 */
export function voiceProgress(parts: readonly { state: VoiceState; estimateMs?: number }[], elapsedMs: number): number {
    const weight = (p: { estimateMs?: number }) => p.estimateMs && p.estimateMs > 0 ? p.estimateMs : VOICE_DEFAULT_ESTIMATE_MS;
    const counted = parts.filter(p => p.state !== 'failed');
    const total = counted.reduce((sum, p) => sum + weight(p), 0);
    if (total === 0) { return 0; }
    const ready = counted.filter(p => p.state === 'ready').reduce((sum, p) => sum + weight(p), 0);
    const singing = counted.find(p => p.state === 'preparing');
    const running = singing ? Math.min(weight(singing) * VOICE_ESTIMATE_CEILING, Math.max(0, elapsedMs)) : 0;
    return Math.min(1, (ready + running) / total);
}

/**
 * What the engine said of a voice it is singing (singerCore's SingProgress): the seconds of music
 * it has to sing ANEW and how many are done, when it said so and when it first spoke of this
 * render (`at`, `firstAt`: the page's clock, ms), and how long a second of music takes it by the
 * host's reckoning (`msPerSecond`), for the time before the first phrase is in.
 */
export interface VoiceTold { toSing: number; sung: number; at: number; firstAt: number; msPerSecond: number }

/** A voice as the bars read it. */
export interface VoiceBarPart { part: string; state: VoiceState; singing?: boolean; estimateMs?: number; told?: VoiceTold }

/** How long a second of music takes the engine in this render: measured once a phrase is in, the host's guess before. */
function toldRate(t: VoiceTold): number {
    return t.sung > 0 && t.at > t.firstAt ? (t.at - t.firstAt) / t.sung : t.msPerSecond;
}

/**
 * How far one voice is by what the engine SAID, 0 to 1 (owner's request 2026-11-11: the bar was
 * counted on the whole score, though after an edit the engine sings only the phrases changed — it
 * stood a tenth full when the voice landed). The count is the engine's own: 0 before the first
 * phrase, 1 when the last is in. Between two phrases it creeps on at the engine's pace, short of
 * what is left, so a phrase of half a minute does not look stalled. Nothing to sing: full.
 */
export function voiceToldFraction(t: VoiceTold, now: number): number {
    if (t.toSing <= 0) { return 1; }
    const rate = toldRate(t);
    const creep = rate > 0 ? Math.max(0, now - t.at) / rate : 0;
    return Math.min(1, (t.sung + Math.min(creep, (t.toSing - t.sung) * VOICE_ESTIMATE_CEILING)) / t.toSing);
}

/**
 * The voices the bar counts: the ones being sung in THIS showing of it (owner's request
 * 2026-11-11). A voice that was ready before the bar came up is not in its count — it cost
 * nothing — so the bar begins empty; one that becomes ready while the bar shows stays in, done.
 * `showing`: the bar is already up, so `round` is kept and what is preparing now joins it.
 */
export function voiceRound(round: readonly string[], parts: readonly Pick<VoiceBarPart, 'part' | 'state'>[], showing: boolean): string[] {
    const preparing = parts.filter(p => p.state === 'preparing').map(p => p.part);
    if (!showing) { return preparing; }
    const known = new Set(parts.map(p => p.part));
    return [...new Set([...round.filter(r => known.has(r)), ...preparing])];
}

/**
 * How far the voices of the bar's round are, 0 to 1: each by what the engine said of it
 * (voiceToldFraction), or — an engine that has said nothing of it — the one being sung by
 * `elapsedMs` against its estimate (voiceProgress); each weighed by the work it is, which for a
 * voice the engine spoke of is the seconds to sing anew, not the score's.
 */
export function voiceBar(parts: readonly VoiceBarPart[], now: number, elapsedMs: number): number {
    const counted = parts.filter(p => p.state !== 'failed');
    const guessed = counted.find(p => p.state === 'preparing' && !p.told);
    let total = 0, done = 0;
    for (const p of counted) {
        const weight = p.told ? Math.max(1, p.told.toSing * toldRate(p.told))
            : p.estimateMs && p.estimateMs > 0 ? p.estimateMs : VOICE_DEFAULT_ESTIMATE_MS;
        const fraction = p.state === 'ready' ? 1
            : p.state !== 'preparing' ? 0
            : p.told ? voiceToldFraction(p.told, now)
            : p === guessed ? voiceProgress([p], elapsedMs) : 0;
        total += weight;
        done += weight * fraction;
    }
    return total === 0 ? 0 : Math.min(1, done / total);
}

/**
 * How far one voice is, 0 to 1, for the bar on its line in the practice menu; null while the engine
 * is not singing it. By what the engine said of it (`now`, the page's clock), else: the engine
 * sings one at a time, so `elapsedMs` (since the last one landed) is the first singing voice's;
 * another that is singing waits at 0.
 */
export function voiceRowProgress(parts: readonly VoiceBarPart[], part: string, elapsedMs: number, now = 0): number | null {
    const singing = parts.filter(p => p.state === 'preparing' && p.singing === true);
    const me = singing.find(p => p.part === part);
    if (!me) { return null; }
    if (me.told) { return voiceToldFraction(me.told, now); }
    return me === singing.find(p => !p.told) ? voiceProgress([me], elapsedMs) : 0;
}

/** The channels `events` touch — what a stop has to silence. */
export function channelsOf(events: readonly MidiEvent[]): number[] {
    const set = new Set<number>();
    for (const e of events) { set.add(e.c); }
    return [...set].sort((a, b) => a - b);
}

/**
 * Hands out the events whose time has come within a horizon: `take(upTo)` returns every
 * event not yet taken with t <= upTo, in order. The player calls it every few tens of
 * milliseconds with the clock plus a short lookahead, so the synth holds a few hundred
 * milliseconds of events and never the whole piece (the oscillator player built every
 * node of the piece up front, and a dense piece dropped out — owner's report 2026-10-11).
 */
export class Lookahead {
    private next = 0;
    constructor(private readonly events: readonly MidiEvent[]) { }

    take(upTo: number): MidiEvent[] {
        const out: MidiEvent[] = [];
        while (this.next < this.events.length && this.events[this.next].t <= upTo) {
            out.push(this.events[this.next++]);
        }
        return out;
    }

    get done(): boolean { return this.next >= this.events.length; }
    /** The time of the last event handed out so far (-1 before any). */
    get handedOutUntil(): number { return this.next === 0 ? -1 : this.events[this.next - 1].t; }
}

/** A note the follow-along highlight can light: its source position and printed copy, and the
 *  printed measure it is in (PlaybackNote.M, the bar boxes' data-m; absent when not known). */
export interface SoundingNote { t: number; d: number; s: number; o: number; m?: number }

export interface Sounding { pos: number; occ: number; t: number; key: string; m: number }

/**
 * The notes SOUNDING at a moment, newest onset first, one entry per printed note (a
 * quarter stays lit while the other hand's eighths change under it). Keeps a cursor into
 * the onset order, so a 50 ms tick costs the notes that started since the last one plus
 * the notes still ringing — not the whole piece, as scanning the list every tick did.
 */
export class SoundingCursor {
    private readonly notes: SoundingNote[];
    private next = 0;
    private active: SoundingNote[] = [];
    private lastKeys = '';

    constructor(notes: readonly SoundingNote[]) {
        this.notes = notes.filter(n => n.s >= 0).slice().sort((a, b) => a.t - b.t);
    }

    /** The sounding set at `elapsed`, and whether it differs from the last call's
     *  (`changed`) with an onset not lit before (`hadNew` — the scroll target). */
    at(elapsed: number): { sounding: Sounding[]; changed: boolean; hadNew: boolean } {
        while (this.next < this.notes.length && this.notes[this.next].t <= elapsed) {
            this.active.push(this.notes[this.next++]);
        }
        this.active = this.active.filter(n => elapsed < n.t + n.d);
        const sounding: Sounding[] = [];
        const seen = new Set<string>();
        for (const n of this.active) {
            const key = n.s + ':' + n.o;
            if (seen.has(key)) { continue; }
            seen.add(key);
            sounding.push({ pos: n.s, occ: n.o, t: n.t, key, m: typeof n.m === 'number' ? n.m : -1 });
        }
        sounding.sort((a, b) => b.t - a.t);
        const keys = sounding.map(x => x.key).sort().join(',');
        const changed = keys !== this.lastKeys;
        const hadNew = changed && sounding.some(x => this.lastKeys.split(',').indexOf(x.key) < 0);
        this.lastKeys = keys;
        return { sounding, changed, hadNew };
    }
}

/** A note a voice sings, in the score's seconds: where it starts, and how long the silence
 *  before it is (0 inside a phrase) — the room its consonant has before the beat. */
export interface VoiceEntry { at: number; room: number }

/** How long before the beat a voice is cut in where no rest gives it room: a consonant's worth,
 *  over the tail of the instrument's note before. */
export const VOICE_ENTRY_EARLY_S = 0.08;

/**
 * Where a voice may take over from its instrument in the middle of a Play (owner's request
 * 2026-11-11): at each note it sings — the next one, whether or not a rest comes before it
 * (the first build waited for a rest, and the owner's song has few: the voice came in bars
 * later than expected, the same day).
 */
export function voiceEntries(notes: readonly { T: number; D: number }[]): VoiceEntry[] {
    const sorted = [...notes].sort((a, b) => a.T - b.T);
    const out: VoiceEntry[] = [];
    let end = -Infinity;
    for (const n of sorted) {
        out.push({ at: n.T, room: end === -Infinity ? n.T : Math.max(0, n.T - end) });
        end = Math.max(end, n.T + n.D);
    }
    return out;
}

/** How long before an entry's beat the voice starts: the rest before it up to the WAV's lead,
 *  a consonant's worth where there is none, and never sooner than a tenth of a second from now. */
export function voiceEntryEarly(entry: VoiceEntry, lead: number, untilEntry: number): number {
    return Math.max(0, Math.min(lead, Math.max(entry.room, VOICE_ENTRY_EARLY_S), untilEntry - 0.1));
}

/** The earliest a voice can be brought in after it is asked for, in seconds: its WAV is decoded
 *  and the synth has its next strikes already (the player's look-ahead). */
export const VOICE_ENTRY_NOTICE_S = 0.4;

/**
 * The entry a voice that became ready takes: the first one at least VOICE_ENTRY_NOTICE_S after
 * `now` and after what the synth already holds (`handedOut`), both in the played list's time —
 * the score's time less `start`. Undefined when no sung note is left: the instrument plays to the end.
 */
export function nextVoiceEntry(entries: readonly VoiceEntry[], start: number, now: number, handedOut: number): VoiceEntry | undefined {
    return entries.find(e => e.at - start >= now + VOICE_ENTRY_NOTICE_S && e.at - start > handedOut + 1e-6);
}

/** A strike's name among a playback's events: its channel, key and time. */
export function strikeKey(e: { c: number; p: number; t: number }): string {
    return e.c + '|' + e.p + '|' + e.t;
}

/**
 * The strikes of `notes` as a playback from `offset` names them: what a player leaves out when a
 * part's voice takes over from its instrument in the middle of a Play (owner's request
 * 2026-11-11). The notes are ones of the list played, so their events are the list's own.
 */
export function strikeKeys(notes: readonly PlaybackNote[], offset = 0): string[] {
    const keys: string[] = [];
    for (const e of toEvents(notes, offset)) {
        if (e.kind === 'on') { keys.push(strikeKey(e)); }
    }
    return keys;
}