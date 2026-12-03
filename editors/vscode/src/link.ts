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

// The song a DAW plays from Lily#, for the extension that links them (docs/daw-link-design.md §4;
// owner's goal 2026-11-28, DAW-led playback). The extension's exports carry linkVersion, song and
// onDidChangeSong: every part of a score as its notes in quarter notes — the coordinate Lily# and a
// DAW share — with the tempo map the DAW is made to run by, from the language server
// (lilysharp/link/song, Core's LinkSong). The DAW side lives in an extension of its own.

import * as crypto from 'crypto';
import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import type { LanguageClient } from 'vscode-languageclient/node';
import { LinkHeard, heardOf } from './linkHeard';
import { LinkRecording, recordingHeard, wav16 } from './linkRecording';
import { PlaybackMix, PracticeState, mixLevels } from './webview/playbackCore';
export type { LinkHeard, HeardLine } from './linkHeard';
export type { LinkRecording } from './linkRecording';

/** The version of what the exports' link carries: a change a caller must know of counts it on. */
export const LINK_VERSION = 1;

/** How long after the last edit a song's change is told: long enough that a held key's repeats and
 *  a word being typed are one change, short enough that the DAW plays the edit at once. */
export const LINK_SETTLE_MS = 300;

/** Sung: a voice sings it (its part has a singer, in a section the singer sings) — Suonatore's own player leaves it to the
 *  voice, as the preview does (2026-12-01). */
export interface LinkNote { Q: number; Len: number; Key: number; Vel: number; Ch: number; Bend: number; Sung: boolean }
export interface LinkPart {
    /** InScore: the score sounds it. Muted: its track starts muted — not in the score (unless its mix
     *  turns it on), or its mix turns it off; every part goes, the DAW turns them on and off. */
    Name: string; Channel: number; Program: number | null; Sung: boolean; InScore: boolean; Muted: boolean;
    /** Sound: the part header's `sound "PLUGIN/SOUND"` (a VST3 sound Suonatore plays it with), null when none. */
    Sound: string | null;
    Notes: LinkNote[]; Pedals: { Q: number; Down: boolean }[];
}
export interface LinkSong {
    Parts: LinkPart[];
    Tempo: { Q: number; Bpm: number }[];
    Meters: { Q: number; Num: number; Den: number }[];
    Markers: { Q: number; Name: string }[];
    End: number;
    TempoKey: string;
    /** The score's mix, as the preview hears it (each line's kind, track, fader in dB, place, switch): a DAW's mixer is its
     *  own; Suonatore's own player plays by this (2026-12-01). */
    Mix: { Kind: string; Name: string; Track?: string | null; Volume?: number | null; Pan?: number | null; On?: boolean | null }[];
    Error: string | null;
}
export interface LinkSongOptions {
    /** Which score (`score NAME`); the first when absent, as the preview. */
    score?: string;
}

/** What the extension's exports carry for the link (docs/daw-link-design.md §4). */
export interface LinkApi {
    linkVersion: number;
    song(lys: vscode.Uri, options?: LinkSongOptions): Promise<LinkSong>;
    /** A .lys whose song may have changed: its text rested after an edit, or it was saved. */
    onDidChangeSong: vscode.Event<vscode.Uri>;
    /** What the preview of `lys` hears where it shows that score (§4.1; owner's decisions 2026-12-01 "it has to sound as the
     *  mixer is set" and 2026-12-02): every line on or off, its gain and its place, and the sung parts whose instrument the
     *  mixer turned on beside the voice — the preview mixer's own state, apart from the song (which says what the score
     *  says). For a player with no mixer of its own (Suonatore's); a DAW's mixer is the DAW's. Undefined with no preview of
     *  that score open. */
    heard(lys: vscode.Uri, options?: LinkSongOptions): Promise<LinkHeard | undefined>;
    /** A .lys whose preview's mixer changed what it hears (a line switched, a fader let go, another mix chosen). */
    onDidChangeHeard: vscode.Event<vscode.Uri>;
    /** The score the preview of `lys` shows — its name, '' for the first (unnamed) — or undefined with no preview open
     *  (owner's report 2026-12-02: the preview turned to `score english`, Suonatore's own player sang the first score's
     *  Japanese words, asking with no score). A player that plays as the preview does asks song, heard and the stems for it. */
    shownScore(lys: vscode.Uri): string | undefined;
    /** A .lys whose preview turned to another score (its Score picker), or opened. */
    onDidChangeShownScore: vscode.Event<vscode.Uri>;
    /** The recording beside the chart, where the preview of `lys` showing that score plays on its bars (owner's decision
     *  2026-12-03: "Suonatore plays to the recording" — a chart with a recording plays on the recording's bars, heard or
     *  not, unless Timing: Score is chosen): the bars that time the notes, the voices (renderStems with the recording gives
     *  them on its seconds) and the recording itself; whether it is heard, its fader, and a WAV of it as the preview sounds it.
     *  Undefined where the music is on the score's own tempo. Changes are told as onDidChangeHeard. */
    recording(lys: vscode.Uri, options?: LinkSongOptions): Promise<LinkRecording | undefined>;
    /** What wakes a player for a .lys that has none (owner's choice: "Play and choosing a sound wake the host"; report
     *  2026-12-02: the host not started, the preview's Play played the sound font in the VST3 sounds' place): the preview's
     *  Play asks it where `wants(lys)`, and plays in the player once it is set (setDawPlayer); undefined: none. */
    setPlayerStarter(starter: PlayerStarter | undefined): void;
    /** Where the DAW plays (§6): the .lys's preview lights the notes there, as when it plays itself —
     *  `q` in quarter notes from the start, `bpm` the DAW's tempo there; null or not playing ends it.
     *  Told again and again while the DAW plays (a few times a second); the preview runs on between.
     *  `at`: when the DAW was at `q` (the system clock's ms since 1970, as Date.now) — the preview
     *  places `q` then, not when the word reached it (owner's report 2026-11-29: the lit notes a little late).
     *  `cycleStart`/`cycleEnd`, when the DAW loops: the preview lights nothing past the end before the turn is told.
     *  `lead`: how far ahead of what is heard the DAW computes (ms) — the preview places `q` that much later
     *  (owner's report 2026-11-29: REAPER computing 0.2 s ahead, the first notes never lit). */
    follow(lys: vscode.Uri, at: { playing: boolean; q: number; bpm: number; at: number; lead: number; cycleStart?: number; cycleEnd?: number } | null): void;
    /** The sound font the preview plays (its file), so that a DAW plays the score with the same sound;
     *  undefined when it plays none. It changes with the setting lilysharp.playback.soundFont. */
    soundFont(): string | undefined;
    /** The DAW plays this .lys (owner's request 2026-11-29): while one is set, the preview's Play sounds nothing itself
     *  and asks the DAW to play from the A flag's bar (`play(q)`, in quarter notes from the start), and its Stop asks it
     *  to stop; with A-B on or the loop button in, where to stop or turn (`to`, `repeat`). The preview follows the DAW as ever (follow).
     *  undefined: the preview plays itself again. */
    setDawPlayer(lys: vscode.Uri, player: DawPlayer | undefined): void;
    /** What steps a part's `sound "PLUGIN/SOUND"` (owner's request 2026-12-01): the step keys on it ask this for the sound
     *  before or after and write it; undefined: none (they say Suonatore is needed). */
    setSoundStepper(stepper: SoundStepper | undefined): void;
    /** What sounds a note the caret lands on, a note typed or stepped, in its part's `sound "PLUGIN/SOUND"` (owner's
     *  decision 2026-12-02): asked first, the preview's sound font playing it when the answer is false. */
    setAuditioner(auditioner: Auditioner | undefined): void;
}

/** Sounds auditions in a part's VST3 sound (setAuditioner) — only where the instruments are up already: an audition never
 *  waits for them (owner's decision 2026-12-02), so the answers are at once. */
export interface Auditioner {
    /** Whether it may sound this .lys's auditions now (its instruments are up for it). */
    has(lys: vscode.Uri): boolean;
    /** Sounds `notes` — `key` a MIDI note, `atMs` after now, for `lengthMs` — in `part`'s instrument, whose `sound` the text
     *  writes as given; true when it does, false when it cannot now (that part not loaded with that sound). */
    audition(lys: vscode.Uri, part: string, sound: string, notes: readonly { key: number; atMs: number; lengthMs: number }[]): boolean;
    /** Sounds `part`'s instrument in what suits its sound (a bass low, a guitar's chord…), as choosing the sound does — the
     *  caret on its `sound "…"` (owner's request 2026-12-02); true when it does, false when it cannot now. */
    hearSound?(lys: vscode.Uri, part: string, sound: string): boolean;
}

let auditioner: Auditioner | undefined;
/** The auditioner set (setAuditioner), if any. */
export function auditionerOf(): Auditioner | undefined { return auditioner; }

/** Steps a part's `sound` (setSoundStepper): the VST3 sounds are Suonatore's — it knows the instruments and their saved
 *  sounds, and loads the one it gives. `current` is the value as written ("" for none); `semitone` the Up/Down pair,
 *  else the PageUp/PageDown pair. The answer: the value to write (null: none to go to) and words for the status bar. */
export interface SoundStepper {
    step(lys: vscode.Uri, part: string, current: string, direction: 1 | -1, semitone: boolean): Promise<{ value: string | null; message: string }>;
}

let soundStepper: SoundStepper | undefined;
/** The sound stepper set (setSoundStepper), if any. */
export function soundStepperOf(): SoundStepper | undefined { return soundStepper; }

/** What wakes a player for a .lys (setPlayerStarter): Suonatore's host, for a score whose parts have VST3 sounds. */
export interface PlayerStarter {
    /** Its name, said while it starts ("Suonatore"). */
    name: string;
    /** Whether it would play this .lys (a part of it writes a `sound`, say): asked as the preview draws it — at once. */
    wants(lys: vscode.Uri): boolean;
    /** Wakes the player for this .lys: resolves once it has set it (setDawPlayer), or rejects with words for the user.
     *  `progress`, where it can say it: how many of the sounds it loads are loaded — the bar over the preview's Play — and,
     *  with `part` and `state`, that part's sound: begun loading, ready (it answers), or failed — the part's line in the mixer
     *  (owner's decision 2026-12-02: each part goes over to its VST3 sound as it is ready; Suonatore's request 8). A part
     *  not told yet waits. The player may set itself (setDawPlayer) before every part is ready. */
    start(lys: vscode.Uri, progress?: (p: PlayerStartProgress) => void): Promise<void>;
}

/** How far a player's start is (PlayerStarter.start). */
export interface PlayerStartProgress {
    done: number;
    total: number;
    part?: string;
    state?: 'loading' | 'ready' | 'failed';
}

let playerStarter: PlayerStarter | undefined;
/** The starter set (setPlayerStarter), if any. */
export function playerStarterOf(): PlayerStarter | undefined { return playerStarter; }

/** What plays a .lys in a DAW for the preview's Play (setDawPlayer): its name ("REAPER"), to say on the button. */
export interface DawPlayer {
    name: string;
    /** It plays as the preview's mixer is set (`heard`) — a player with no mixer of its own, Suonatore's — and not by a
     *  DAW's mixer: the preview says so above its faders. */
    followsPreviewMixer?: boolean;
    /** Play from q (quarters from the start) to `to` (null: on to the end), and there stop — or, `repeat`, turn back to q
     *  round and round (the DAW's loop); its loop is off otherwise. As the preview plays itself: A-B, the loop button. */
    play(q: number, to?: number | null, repeat?: boolean): void;
    /** While it plays, where it now stops or turns (the loop button turned): its place untouched; q is the A flag's bar. */
    loop?(q: number, to: number | null, repeat: boolean): void;
    /** Pause where it plays, or go on from the pause (the preview's Pause). */
    pause?(): void;
    stop(): void;
    /** The DAW's own sound for an MP4 (owner's request 2026-11-30: Cubase connected, Export → MP4 has Cubase's sound under
     *  the lit notes): it plays the song from its start to its end and writes what is heard into `wav`, the WAV's first
     *  sample the score's quarter 0. `progress` says how far; `cancel` stops it. Rejects with words for the user (Cubase
     *  stopped, sent elsewhere, the recording effect not set up). A WAV or an MP3 export is that recording alone
     *  (Suonatore's request 15, 2026-12-03). */
    capture?(wav: string, progress: (text: string, fraction: number) => void, cancel: AbortSignal): Promise<void>;
}

const dawPlayers = new Map<string, DawPlayer>();
/** The DAW that plays this .lys (its URI as a string) for the preview's Play, if one is set. */
export function dawPlayerOf(lys: string): DawPlayer | undefined { return dawPlayers.get(lys); }

export interface LinkDeps {
    context: vscode.ExtensionContext;
    getClient: () => LanguageClient | undefined;
    /** Starts the language server if it is not, and resolves when it answers. */
    whenReady: () => Promise<void>;
    /** Posts to the .lys's preview, if one is open. */
    postToPreview: (lys: vscode.Uri, message: object) => void;
    /** The preview's sound font, as a path. */
    soundFont: () => string | undefined;
    /** The practice menu and mixer of the preview of `lys` that shows the score `score` ('' the first); undefined with none. */
    practiceFor: (lys: vscode.Uri, score: string) => PracticeState | undefined;
    /** A starter set or taken away: the previews are told again whether their Play can wake a player. */
    starterChanged?: () => void;
    /** The score the preview of `lys` shows ('' the first), undefined with none open. */
    shownScore: (lys: vscode.Uri) => string | undefined;
    /** The recording as the preview of `lys` sounds it, rendered whole at its own speed (recordingRenderOf). */
    renderRecording: (lys: vscode.Uri) => Promise<{ left: Float32Array; right: Float32Array; sampleRate: number } | { error: string }>;
}

/** The page's word of the player that plays the file `uri` (its name, null for none) and whether it plays as the preview's
 *  mixer is set — the instruments' lamp over Play lights by it. One message wherever it is told (set, the page loaded, the
 *  follower turned to the file: owner's report 2026-12-02, turned to a score with VST3 sounds the lamp did not show). */
export function dawPlayerMessage(uri: string): { type: 'dawPlayer'; name: string | null; followsMixer: boolean } {
    const player = dawPlayerOf(uri);
    return { type: 'dawPlayer', name: player?.name ?? null, followsMixer: player?.followsPreviewMixer === true };
}

/** Tells the link's listeners that the preview of `lys` shows another score (onDidChangeShownScore). */
let shownScoreChanged: ((lys: vscode.Uri) => void) | undefined;
export function tellShownScoreChanged(lys: vscode.Uri): void { shownScoreChanged?.(lys); }

/** Tells the link's listeners that the preview of `lys` hears otherwise (onDidChangeHeard): its mixer changed. */
let heardChanged: ((lys: vscode.Uri) => void) | undefined;
export function tellHeardChanged(lys: vscode.Uri): void { heardChanged?.(lys); }

/** The exports' link, and what keeps onDidChangeSong told; the listeners go with the context. */
export function linkApi(deps: LinkDeps): LinkApi {
    const changed = new vscode.EventEmitter<vscode.Uri>();
    deps.context.subscriptions.push(changed);
    const timers = new Map<string, NodeJS.Timeout>();
    const soon = (uri: vscode.Uri) => {
        const key = uri.toString();
        const t = timers.get(key);
        if (t) { clearTimeout(t); }
        timers.set(key, setTimeout(() => { timers.delete(key); changed.fire(uri); }, LINK_SETTLE_MS));
    };
    deps.context.subscriptions.push(
        vscode.workspace.onDidChangeTextDocument(e => { if (e.document.languageId === 'lilysharp' && e.contentChanges.length > 0) { soon(e.document.uri); } }),
        vscode.workspace.onDidSaveTextDocument(d => { if (d.languageId === 'lilysharp') { soon(d.uri); } }),
        { dispose: () => { for (const t of timers.values()) { clearTimeout(t); } } });
    // The mixer's changes, told as the text's are: a fader dragged is one change when it rests.
    const heardEmitter = new vscode.EventEmitter<vscode.Uri>();
    deps.context.subscriptions.push(heardEmitter);
    const heardTimers = new Map<string, NodeJS.Timeout>();
    heardChanged = uri => {
        const key = uri.toString();
        const t = heardTimers.get(key);
        if (t) { clearTimeout(t); }
        heardTimers.set(key, setTimeout(() => { heardTimers.delete(key); heardEmitter.fire(uri); }, LINK_SETTLE_MS));
    };
    deps.context.subscriptions.push({ dispose: () => { for (const t of heardTimers.values()) { clearTimeout(t); } heardChanged = undefined; } });
    const shownEmitter = new vscode.EventEmitter<vscode.Uri>();
    deps.context.subscriptions.push(shownEmitter, { dispose: () => { shownScoreChanged = undefined; } });
    shownScoreChanged = uri => shownEmitter.fire(uri);
    return {
        linkVersion: LINK_VERSION,
        song: (lys, options) => songOf(deps, lys, options ?? {}),
        onDidChangeSong: changed.event,
        heard: (lys, options) => heardIn(deps, lys, options ?? {}),
        onDidChangeHeard: heardEmitter.event,
        shownScore: lys => deps.shownScore(lys),
        recording: (lys, options) => recordingIn(deps, lys, options ?? {}),
        onDidChangeShownScore: shownEmitter.event,
        follow: (lys, at) => {
            const playing = !!at && at.playing && Number.isFinite(at.q) && Number.isFinite(at.bpm) && at.bpm > 0;
            const cs = at?.cycleStart, ce = at?.cycleEnd;
            const cycle = playing && typeof cs === 'number' && typeof ce === 'number' && Number.isFinite(cs) && Number.isFinite(ce) && ce > cs ? { cycleStart: cs, cycleEnd: ce } : {};
            deps.postToPreview(lys, playing ? { type: 'dawPosition', playing: true, q: at!.q, bpm: at!.bpm, at: at!.at, lead: Math.max(0, at!.lead), ...cycle } : { type: 'dawPosition', playing: false });
        },
        soundFont: () => deps.soundFont(),
        setDawPlayer: (lys, player) => {
            if (player) { dawPlayers.set(lys.toString(), player); } else { dawPlayers.delete(lys.toString()); }
            deps.postToPreview(lys, dawPlayerMessage(lys.toString()));
            deps.starterChanged?.();    // (a player there needs no waking; one gone may be woken again)
        },
        setPlayerStarter: starter => { playerStarter = starter; deps.starterChanged?.(); },
        setSoundStepper: stepper => { soundStepper = stepper; },
        setAuditioner: a => { auditioner = a; },
    };
}

async function songOf(deps: LinkDeps, lys: vscode.Uri, options: LinkSongOptions): Promise<LinkSong> {
    await deps.whenReady();
    const client = deps.getClient();
    if (!client) { throw new Error('Lily# song: the language server is not running'); }
    // The open document as it stands (unsaved edits play too), else the file on the disk.
    const open = vscode.workspace.textDocuments.some(d => d.uri.toString() === lys.toString());
    return client.sendRequest<LinkSong>('lilysharp/link/song', {
        ...(open ? { textDocument: { uri: lys.toString() } } : { path: lys.fsPath }),
        renderName: options.score ?? null,
    });
}

/** What the preview of `lys` hears in that score (LinkApi.heard): its practice state over the mix it hears — the server's
 *  lines of the mix chosen (`lilysharp/mixHeard`) — read by heardOf, for every part of the song. */
async function heardIn(deps: LinkDeps, lys: vscode.Uri, options: LinkSongOptions): Promise<LinkHeard | undefined> {
    const practice = deps.practiceFor(lys, options.score ?? '');
    if (!practice) { return undefined; }
    const song = await songOf(deps, lys, options);
    const client = deps.getClient();
    if (!client || song.Error) { return undefined; }
    const mix = await client.sendRequest<PlaybackMix | null>('lilysharp/mixHeard', {
        textDocument: { uri: lys.toString() }, renderName: options.score ?? null, mixName: practice.mixName ?? null,
    });
    return heardOf(song.Parts.map(p => ({ Name: p.Name, Sung: p.Sung, InScore: p.InScore })), mix, practice);
}

/** Each .lys's copy of its recording for a player (LinkApi.recording): the render key it was made for, its file, and the
 *  copy before it (kept one turn, a player may still be reading it). A render on its way is shared. */
const recordingCopies = new Map<string, { key: string; file: string; before?: string }>();
const recordingRendering = new Map<string, { key: string; done: Promise<string | null> }>();

/** The recording where the preview of `lys` plays on its bars (LinkApi.recording): the page's practice state over the mix it
 *  hears, as heardIn reads it; the WAV made from the page's player when it is heard and changed since the last. */
async function recordingIn(deps: LinkDeps, lys: vscode.Uri, options: LinkSongOptions): Promise<LinkRecording | undefined> {
    const practice = deps.practiceFor(lys, options.score ?? '');
    if (!practice?.recording?.barsQ) { return undefined; }
    let mix: PlaybackMix | null = null;
    if (!practice.mixNow) {
        await deps.whenReady();
        const client = deps.getClient();
        if (client) {
            mix = await client.sendRequest<PlaybackMix | null>('lilysharp/mixHeard', {
                textDocument: { uri: lys.toString() }, renderName: options.score ?? null, mixName: practice.mixName ?? null,
            });
        }
    }
    const heard = recordingHeard(practice, practice.mixNow ?? mixLevels(mix));
    if (!heard) { return undefined; }
    const { renderKey, ...line } = heard;
    return { ...line, File: renderKey ? await recordingCopy(deps, lys, renderKey) : null };
}

/** The WAV of the recording as the preview of `lys` sounds it for this render key: the last copy if made for it, else made
 *  anew (its own speed — the bars are its seconds). Null where the page cannot render it. */
function recordingCopy(deps: LinkDeps, lys: vscode.Uri, key: string): Promise<string | null> {
    const id = lys.toString();
    const had = recordingCopies.get(id);
    if (had && had.key === key && fs.existsSync(had.file)) { return Promise.resolve(had.file); }
    const going = recordingRendering.get(id);
    if (going && going.key === key) { return going.done; }
    const done = (async () => {
        const out = await deps.renderRecording(lys);
        if ('error' in out) { return null; }
        const dir = vscode.Uri.joinPath(deps.context.globalStorageUri, 'link-recording').fsPath;
        fs.mkdirSync(dir, { recursive: true });
        const name = crypto.createHash('sha1').update(id).digest('hex').slice(0, 12);
        const file = path.join(dir, `${name}-${Date.now()}.wav`);
        fs.writeFileSync(file, wav16(out.left, out.right, out.sampleRate));
        const last = recordingCopies.get(id);
        if (last?.before) { try { fs.unlinkSync(last.before); } catch { /* gone already */ } }
        recordingCopies.set(id, { key, file, before: last?.file });
        return file;
    })().finally(() => { if (recordingRendering.get(id)?.key === key) { recordingRendering.delete(id); } });
    recordingRendering.set(id, { key, done });
    return done;
}
