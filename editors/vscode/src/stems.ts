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

// A .lys's sound one stem at a time, for another extension to mix (docs/stems-api-design.md; owner's
// decisions 2026-11-20: Shosa refers to the .lys and mixes its sound with a mixer of its own). The
// extension's exports carry renderStems, onDidChangeStems, writeAudio and setStemRenderer.
//
// The stems are what the WAV export sounds, taken apart: the server's notes as written
// (lilysharp/export, playbackOnly), the voices the engine sings for them (singJobs), each part through
// the preview's sound font on its own (renderPartSound), and the recording beside the chart as its own
// files. With a recording whose bars are placed, the parts and the voices are moved onto its seconds
// (practisedJobs and singJobs with the recording in the practice state, as an export with the
// recording does), and the recording is untouched. A part with a sound of its own (a VST3 `sound`) is drawn by
// the stem renderer set (setStemRenderer: Suonatore, offline) where it can, the sound font where it cannot.

import * as vscode from 'vscode';
import * as fs from 'fs';
import * as path from 'path';
import type { LanguageClient } from 'vscode-languageclient/node';
import { AudioFormat, AudioJob, renderPartSound, writeMixFile } from './audioRender';
import { WAV_SAMPLE_RATE } from './audioRenderCore';
import { practisedJobs, singJobs } from './exportPreview';
import { DecodeResult, decodedAudio, fileStamp } from './audio';
import { AUDIO_DEFAULTS, audioReader, parseSidecar, sidecarPathFor, resolveAudio, timeWarp } from './audioCore';
import { PREPARE_IDLE_MS } from './singerCore';
import { renderer } from './singing';
import { onVoiceSung } from './stemsEvents';
import { wavSoundFont } from './soundFont';
import { STEMS_VERSION, Stem, StemRendered, Stems, floatWav, inScoreOrder, mixProblem, notesByPart, partsToRender, stemFileName, takeRendered } from './stemsCore';
import { PlaybackNote, PracticeState } from './webview/playbackCore';

export interface StemsDeps {
    context: vscode.ExtensionContext;
    getClient: () => LanguageClient | undefined;
    /** Starts the language server if it is not, and resolves when it answers. */
    whenReady: () => Promise<void>;
    outputChannel: vscode.OutputChannel;
    decode: (input: string, output: string) => Promise<DecodeResult>;
}

export interface StemsOptions {
    /** Which score (`score NAME`); the first when absent, as the preview. */
    score?: string;
    /** Leave the recording beside the chart out. */
    withoutAudio?: boolean;
    /** The voices alone: no part is rendered through the sound font (a DAW's Suonatore plays the parts
     *  itself and takes the voices as audio — docs/daw-link-design.md §1). */
    voicesOnly?: boolean;
    signal?: AbortSignal;
    /** A stem made: how many of how many. With `text`, the stem renderer's own word (its sounds loading, the seconds it
     *  drew — its own done of its own total), `stem` the part it is on ('' for none). */
    onProgress?(p: { stem: string; done: number; total: number; text?: string }): void;
}

/** Draws parts in their own sound in Lily#'s place (setStemRenderer; Hanamichi's request 2026-12-13, the shape
 *  Suonatore's: its VST3 sounds, offline). docs/stems-api-design.md "A part in its VST3 sound". */
export interface StemRenderer {
    /** Its name, for the stems' notes ("Suonatore"). */
    name: string;
    /** The parts of this .lys's score it would draw (a part writes a `sound`, say): at once, from the text. */
    wants(lys: vscode.Uri, score: string | undefined): string[];
    /** Draws `parts`: for each, a WAV (32-bit float, sample 0 the score's quarter 0, the score's seconds; `at` 0) or why
     *  not. A part left out, or `why`, the sound font plays; a rejection, the sound font plays them all. */
    render(lys: vscode.Uri, options: { score: string | undefined; parts: string[]; signal?: AbortSignal;
        onProgress?(p: { done: number; total: number; part?: string; text: string }): void }): Promise<StemRendered[]>;
    /** A .lys whose drawn parts changed though its text did not (a sound's state, a sound now there): its stems are told changed. */
    onDidChange?: vscode.Event<vscode.Uri>;
}

/** What the extension's exports carry for the stems (docs/stems-api-design.md). */
export interface StemsApi {
    stemsVersion: number;
    renderStems(lys: vscode.Uri, options?: StemsOptions): Promise<Stems>;
    onDidChangeStems: vscode.Event<vscode.Uri>;
    writeAudio(mix: { left: Float32Array; right: Float32Array; sampleRate: number }, options: { format: AudioFormat; path: string }): Promise<void>;
    /** What draws the parts that have a sound of their own in Lily#'s place; undefined: none (the sound font draws every part). */
    setStemRenderer(renderer: StemRenderer | undefined): void;
}

let stemRenderer: StemRenderer | undefined;

const platform = process.platform;

/** How long after a voice was sung its stems' change is told: the voices of one text sung one after another are one change. */
export const VOICE_SUNG_SETTLE_MS = 200;

/** The exports' stems, and what keeps onDidChangeStems told; the listeners go with the context. */
export function stemsApi(deps: StemsDeps): StemsApi {
    const changed = new vscode.EventEmitter<vscode.Uri>();
    deps.context.subscriptions.push(changed);
    // A .lys's sound may change when its text rests after an edit (as the voices wait for it,
    // PREPARE_IDLE_MS), and when the file beside it changes (a bar line moved, the recording).
    const timers = new Map<string, NodeJS.Timeout>();
    const soon = (uri: vscode.Uri) => {
        const key = uri.toString();
        const t = timers.get(key);
        if (t) { clearTimeout(t); }
        timers.set(key, setTimeout(() => { timers.delete(key); changed.fire(uri); }, PREPARE_IDLE_MS));
    };
    deps.context.subscriptions.push(
        vscode.workspace.onDidChangeTextDocument(e => { if (e.document.languageId === 'lilysharp' && e.contentChanges.length > 0) { soon(e.document.uri); } }),
        vscode.workspace.onDidSaveTextDocument(d => { if (d.languageId === 'lilysharp') { soon(d.uri); } }),
        { dispose: () => { for (const t of timers.values()) { clearTimeout(t); } } });
    const watcher = vscode.workspace.createFileSystemWatcher('**/*.orecchiante.json');
    const beside = (u: vscode.Uri) => soon(vscode.Uri.file(u.fsPath.replace(/\.orecchiante\.json$/i, '.lys')));
    watcher.onDidChange(beside); watcher.onDidCreate(beside); watcher.onDidDelete(beside);
    deps.context.subscriptions.push(watcher);
    // A voice of the .lys sung for its preview: its stems have that voice now (Suonatore's request, 2026-12-02: with no word
    // of it, its own player asked renderStems again every few seconds, until the voice came — and for ever where none can).
    // Told a moment later, so that the voices of one text sung one after another are one change.
    const sungTimers = new Map<string, NodeJS.Timeout>();
    onVoiceSung(uri => {
        const key = uri.toString();
        const t = sungTimers.get(key);
        if (t) { clearTimeout(t); }
        sungTimers.set(key, setTimeout(() => { sungTimers.delete(key); changed.fire(uri); }, VOICE_SUNG_SETTLE_MS));
    });
    deps.context.subscriptions.push({ dispose: () => { for (const t of sungTimers.values()) { clearTimeout(t); } onVoiceSung(undefined); } });
    // The renderer's word that a .lys's drawn parts changed (a sound's state): told as the text's changes are.
    let rendererListener: vscode.Disposable | undefined;
    deps.context.subscriptions.push({ dispose: () => { rendererListener?.dispose(); stemRenderer = undefined; } });
    return {
        stemsVersion: STEMS_VERSION,
        renderStems: (lys, options) => renderStems(deps, lys, options ?? {}),
        onDidChangeStems: changed.event,
        writeAudio: async (mix, options) => {
            const problem = mixProblem(mix ?? {}, options?.format);
            if (problem) { throw new Error(`Lily# writeAudio: ${problem}`); }
            if (!options.path) { throw new Error('Lily# writeAudio: no path'); }
            await writeMixFile(mix.left, mix.right, mix.sampleRate, options.format, options.path);
        },
        setStemRenderer: renderer => {
            rendererListener?.dispose();
            rendererListener = renderer?.onDidChange?.(uri => soon(uri));
            stemRenderer = renderer;
        },
    };
}

/** The response of lilysharp/export with playbackOnly (only what the stems read). */
interface PlaybacksAnswer { Success: boolean; Error: string | null; Playbacks?: AudioJob[] | null }

async function renderStems(deps: StemsDeps, lys: vscode.Uri, options: StemsOptions): Promise<Stems> {
    const log = (what: string) => deps.outputChannel.appendLine(`stems: ${path.basename(lys.fsPath)}: ${what}`);
    const stopped = () => { if (options.signal?.aborted) { throw new Error('Lily# renderStems: aborted'); } };
    await deps.whenReady();
    const client = deps.getClient();
    if (!client) { throw new Error('Lily# renderStems: the language server is not running'); }
    // The open document as it stands (unsaved edits sound too), else the file on the disk.
    const open = vscode.workspace.textDocuments.find(d => d.uri.toString() === lys.toString());
    const source: { textDocument?: { uri: string }; path?: string } = open ? { textDocument: { uri: lys.toString() } } : { path: lys.fsPath };
    const storage = vscode.Uri.joinPath(deps.context.globalStorageUri, 'stems');
    await vscode.workspace.fs.createDirectory(storage);
    const answer = await client.sendRequest<PlaybacksAnswer>('lilysharp/export', {
        ...source, format: 'wav', outputPath: path.join(storage.fsPath, 'score.wav'), playbackOnly: true, renderName: options.score ?? null,
    });
    const job = answer.Success ? answer.Playbacks?.[0] : undefined;
    if (!job) { throw new Error(`Lily# renderStems: ${answer.Error ?? 'the score gave no sound'}`); }
    stopped();
    const notes: string[] = [];
    // The recording beside the chart, and the score's bars lined up with its own.
    const audio = options.withoutAudio || lys.scheme !== 'file' ? undefined : await audioOf(lys, deps, notes);
    stopped();
    const warp = audio && audio.bars.length > 0 ? timeWarp(job.Beats ?? null, job.BarEnd ?? null, { bars: audio.bars }) : null;
    if (audio && !warp) {
        notes.push(audio.bars.length === 0
            ? `${audio.name}: no bars are placed in it yet — the stems are on the score's seconds, without the recording`
            : `${audio.name}: its bars do not line up with the score's — the stems are on the score's seconds, without the recording`);
    }
    // As the WAV export with the recording does: a practice state that sounds the score as written
    // and the recording with it (speed 1, no count-in), so the notes and the voices go onto its seconds.
    const practice: PracticeState | undefined = warp && audio
        ? { speed: 1, muted: [], click: false, countIn: false, audio: { bars: audio.bars, sound: { ...AUDIO_DEFAULTS }, level: 1 } }
        : undefined;
    const [sung] = await singJobs(practisedJobs([job], practice), source, practice);
    stopped();
    // singJobs moves the whole file later when a first consonant would come before its start (Lead);
    // a stem says where it starts instead, so the timeline's 0 stays the score's or the recording's.
    const lead = sung.Lead ?? 0;
    const soundFont = options.voicesOnly ? undefined : await wavSoundFont(deps.context);
    if (!soundFont && !options.voicesOnly) { throw new Error('Lily# renderStems: no sound font to play the parts through'); }
    const fontStamp = !soundFont ? '' : (() => { try { const s = fs.statSync(soundFont); return `${soundFont}|${s.mtimeMs}|${s.size}`; } catch { return soundFont; } })();
    const parts = options.voicesOnly ? [] : notesByPart(sung.Notes, sung.Parts);
    const voices = sung.Voices ?? [];
    // Silent (its file's "silent", docs/accompaniment-design.md): the stems on its seconds, it not among them.
    const heard = !!(warp && audio && !audio.silent);
    if (warp && audio?.silent) {
        notes.push(`${audio.name} is silent (the score's own accompaniment plays): the stems are on its seconds, without it`);
    }
    const total = parts.length + voices.length + (heard && audio ? 1 + audio.parts.length : 0);
    let done = 0;
    const stems: Stem[] = [];
    const made = (stem: Stem) => { stems.push(stem); options.onProgress?.({ stem: stem.name, done: ++done, total }); };
    // The parts with a sound of their own, drawn by the stem renderer (Suonatore) while the sound font draws the rest.
    // On the score's seconds only: on a recording's (warp), its parts would have to move onto them — not yet.
    const drawer = stemRenderer;
    const wanted = drawer && parts.length > 0 ? partsToRender(parts.map(p => p.name), safeWants(drawer, lys, options.score, log)) : [];
    if (drawer && wanted.length > 0 && warp) {
        notes.push(`${wanted.join(', ')}: the sound font plays ${wanted.length === 1 ? 'it' : 'them'} — ${drawer.name} draws on the score's seconds, and these stems are on the recording's`);
    }
    const asked = warp ? [] : wanted;
    const rendering: Promise<StemRendered[] | Error> | undefined = drawer && asked.length > 0
        ? drawer.render(lys, {
            score: options.score, parts: asked, signal: options.signal,
            onProgress: p => options.onProgress?.({ stem: p.part ?? '', done: p.done, total: p.total, text: p.text }),
        }).then(r => Array.isArray(r) ? r : new Error('it answered no list'), (e: unknown) => e instanceof Error ? e : new Error(String(e)))
        : undefined;
    const byFont = async (part: { name: string; notes: PlaybackNote[] }) => {
        stopped();
        const file = path.join(storage.fsPath, stemFileName(part.notes, fontStamp));
        if (!fs.existsSync(file)) {
            const [left, right] = await renderPartSound(part.notes, soundFont!);
            fs.writeFileSync(file, floatWav(left, right, WAV_SAMPLE_RATE));
        }
        made({ kind: 'part', name: part.name, file, at: -lead });
    };
    for (const part of parts.filter(p => !asked.includes(p.name))) { await byFont(part); }
    if (drawer && rendering) {
        const taken = takeRendered(asked, await rendering, drawer.name, f => fs.existsSync(f));
        notes.push(...taken.notes);
        log(`${drawer.name} drew ${[...taken.drawn.keys()].join(', ') || 'nothing'}`);
        for (const part of parts.filter(p => asked.includes(p.name))) {
            stopped();
            const own = taken.drawn.get(part.name);
            if (own) { made({ kind: 'part', name: part.name, file: own.file, at: own.at }); } else { await byFont(part); }
        }
    }
    for (const v of voices) {
        made({ kind: 'voice', name: v.name ?? '', file: v.wav, at: v.at - lead });
    }
    // A part the score sings with no voice made for it: its instrument stood in (it is a part stem).
    const unsung = (sung.Sung ?? []).filter(name => !voices.some(v => (v.name ?? '') === name || (v.name ?? '').startsWith(name + '#')));
    if (unsung.length > 0) {
        const why = (await renderer()) ? 'no voice could be sung for it (the output channel says why)' : 'no singing engine is installed (Cantoria)';
        for (const name of unsung) { notes.push(`${name}: ${why} — its instrument plays it`); }
    }
    if (heard && audio) {
        made({ kind: 'audio', name: audio.name, file: audio.file, at: 0 });
        for (const p of audio.parts) { made({ kind: 'audioPart', name: p.name, file: p.file, at: 0 }); }
    }
    log(`${stems.length} stems on the ${warp ? 'audio' : 'score'}'s seconds${notes.length ? '; ' + notes.join('; ') : ''}`);
    // In the order the page stacks them (Shosa's request 5): the score's rows, a voice after its part.
    return { timeline: warp && audio ? 'audio' : 'score', stems: inScoreOrder(stems, job.Rows), notes };
}

/** The parts the renderer wants: none where it throws or answers no list (said in the output channel). */
function safeWants(renderer: StemRenderer, lys: vscode.Uri, score: string | undefined, log: (what: string) => void): string[] {
    try {
        const parts = renderer.wants(lys, score);
        return Array.isArray(parts) ? parts.filter(p => typeof p === 'string') : [];
    } catch (e) {
        log(`${renderer.name}'s wants failed: ${e instanceof Error ? e.message : String(e)}`);
        return [];
    }
}

/** The recording beside the chart as the stems hand it out: its file (an m4a as the WAV the server
 *  decoded, on Windows), its parts' files, and its bars; undefined with none, a reason in `notes`
 *  when it cannot be used. */
async function audioOf(lys: vscode.Uri, deps: StemsDeps, notes: string[]): Promise<{ name: string; file: string; bars: { start: number; end: number }[]; parts: { name: string; file: string }[]; silent: boolean } | undefined> {
    const beside = sidecarPathFor(lys.fsPath);
    let text: string;
    try { text = fs.readFileSync(beside, 'utf8'); } catch { return undefined; }
    const sidecar = parseSidecar(text);
    if ('error' in sidecar) { notes.push(`${path.basename(beside)}: ${sidecar.error}`); return undefined; }
    const audio = vscode.Uri.file(path.normalize(resolveAudio(beside, sidecar.audio)));
    const name = path.basename(audio.fsPath);
    const stamp = await fileStamp(audio);
    if (!stamp) { notes.push(`${name} cannot be found (${audio.fsPath})`); return undefined; }
    const how = audioReader(sidecar.audio, platform);
    if (typeof how === 'object') { notes.push(how.refused); return undefined; }
    let file = audio.fsPath;
    if (how === 'server') {
        const decoded = await decodedAudio(audio, stamp, vscode.Uri.joinPath(deps.context.globalStorageUri), deps.decode);
        if ('error' in decoded) { notes.push(`${name}: ${decoded.error}`); return undefined; }
        file = decoded.file.fsPath;
    }
    const parts: { name: string; file: string }[] = [];
    for (const p of sidecar.parts ?? []) {
        const f = path.normalize(resolveAudio(beside, p.file));
        if (!fs.existsSync(f)) { notes.push(`the recording's part ${p.name}: ${p.file} cannot be found`); continue; }
        if (audioReader(p.file, '') !== 'webview') { notes.push(`the recording's part ${p.name}: ${path.basename(f)} is not a wav, mp3, flac or ogg`); continue; }
        parts.push({ name: p.name, file: f });
    }
    return { name, file, bars: sidecar.bars.map(b => ({ start: b.start, end: b.end })), parts, silent: sidecar.silent === true };
}
