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

// The step keys (Ctrl+Shift+Up / Down by a semitone, Ctrl+Shift+PageUp / PageDown by an
// octave mark) and the automatic audition — the half that talks to VS Code. Owner's
// decisions, 2026-09-28 and 2026-10-15.
//
// WHAT a step does and WHAT sounds are the server's (lilysharp/step,
// lilysharp/auditionAt — LilySharp.Core's NoteStepper): it has the tree, the
// voicings and the pitches the compiler plays. This file applies the edits, falls
// back to the key's own command, and forwards pitches to the preview webview, which
// is the synth (as for Alt+P). WHEN something sounds is auditionCore.ts.
//
// ⚠️ The automatic auditions never open a preview: with none open they are silent.
// The step keys do not open one either. Alt+P / Alt+M keep their own behaviour.

import * as vscode from 'vscode';
import type { LanguageClient } from 'vscode-languageclient/node';
import {
    AuditionMemory, CARET_DEBOUNCE_MS, Debouncer, EDIT_SELECTION_WINDOW_MS, SILENT_ON_CARET, SOUNDS_WHEN_CHANGED, TYPING_SETTLE_MS,
    auditionDurationMs, auditionNotes, caretMoveMaySound, mayChangeATypedPitch, mayChangeAnInstrument, reselectAfterStep,
    stepFallbackCommand, strumGapMs,
} from './auditionCore';
import { auditionerOf, soundStepperOf } from './link';
import { stepUndo } from './stepUndo';
import { singerLineOf, singerWrittenAt } from './singerCore';

export interface StepAuditionDeps {
    getClient: () => LanguageClient | undefined;
    isReady: () => boolean;
    /** The open preview of a document, or undefined (then nothing sounds). */
    getPreview: (uri: string) => vscode.WebviewPanel | undefined;
    log: (msg: string) => void;
    /** A step on a `singer "…"`: true when the caret was on one (the voices are the editor's to list, not the server's). */
    stepSinger: (editor: vscode.TextEditor, direction: 1 | -1, byVoice: boolean, pressedAt: number) => Promise<boolean>;
    /** Lets what a `singer` writes be heard, in the voice it comes to here. */
    hearSinger: (written: string) => Promise<void>;
    /** True while the document's preview is playing the piece: the caret landing somewhere is then silent. */
    isPlaying: (uri: string) => boolean;
}

interface StepResponse {
    Fallback: boolean;
    Edits: { Start: number; End: number; NewText: string }[];
    Message?: string | null;
    Pitches: number[];
    Timbre: number;
    /** The part's General MIDI program for the preview's SoundFont synth; -1 when no part
     *  names one — the synth then voices the timbre. */
    Program: number;
    Version: number;
    Error?: string | null;
    /** "absolute" / "relative": the step was on an `octave absolute` / `octave relative`,
     *  and the editor runs Convert Octaves to Absolute / Relative instead of applying edits. */
    ConvertOctaves?: 'absolute' | 'relative' | null;
    /** A part's `sound "…"`: the editor asks Suonatore for the next and writes it at [Start, End) (link.ts SoundStepper). */
    Sound?: { Start: number; End: number; Value: string; Part: string; Direction: 1 | -1; Semitone: boolean } | null;
    /** Strike the pitches one after another in the order given (a tuning's open strings). */
    Strum?: boolean;
    /** With Strum: each stops as the next sounds, never a chord (a bass's strings). */
    Apart?: boolean;
    /** The velocity the pitches play at in the piece, -1 (or absent) for the audition's own. */
    Velocity?: number;
    /** The playback part whose fader goes on them (an @or rotation: "NAME (chords)"), or null. */
    Part?: string | null;
    /** Play the caret's bar once the edits are in (an @or turned by the octave pair): with the
     *  recording when one is beside the chart. */
    PlayBar?: boolean;
    /** The edit is a mix row's value: the preview's mixer is told at once (mixStepped). */
    Mix?: boolean;
}

interface AuditionAtResponse {
    Key: number;
    Kind?: string | null;
    Pitches: number[];
    Timbre: number;
    Program?: number;
    Version: number;
    Strum?: boolean;
    Apart?: boolean;
    /** The part whose note it is, and its `sound "PLUGIN/SOUND"` (null: none). */
    Part?: string | null;
    Sound?: string | null;
}

/** lilysharp.playback.audition: gates the three automatic auditions and the step's. */
function auditionEnabled(): boolean {
    return vscode.workspace.getConfiguration('lilysharp').get<boolean>('playback.audition', true);
}

export function registerStepAudition(context: vscode.ExtensionContext, deps: StepAuditionDeps) {
    const memory = new AuditionMemory();
    const caretWait = new Debouncer(CARET_DEBOUNCE_MS);
    const typingWait = new Debouncer(TYPING_SETTLE_MS);
    const singerWait = new Debouncer(CARET_DEBOUNCE_MS);
    // The `singer` each document's caret stands on: heard on arriving, not on every move inside it.
    const singerLanded = new Map<string, string>();
    // When each document last changed — a selection change right after one is the
    // edit's own caret movement, not a move to audition.
    const lastEdit = new Map<string, number>();

    /** Sends pitches to the document's preview synth; silent without a preview. */
    const play = (uri: string, pitches: readonly number[], timbre: number, program?: number, strum?: boolean,
        apart?: boolean, velocity?: number, part?: string | null) => {
        const panel = deps.getPreview(uri);
        if (!panel || pitches.length === 0) { return; }
        void panel.webview.postMessage({
            type: 'playPitches', pitches, timbre, program: program ?? -1,
            durationMs: auditionDurationMs(pitches.length, strum, apart),
            strumMs: strumGapMs(strum),
            apart: !!(strum && apart),
            velocity: velocity ?? -1, part: part ?? null,
        });
    };

    /** Sounds an answer in its part's VST3 instrument, where the part writes a `sound` and Suonatore has the instruments
     *  up for the document (link.ts Auditioner, owner's decision 2026-12-02: an audition never waits for them to start);
     *  false when it does not, and the preview's synth then plays it. */
    const inInstrument = (uri: string, answer: AuditionAtResponse, strum?: boolean, apart?: boolean): boolean => {
        const a = auditionerOf();
        if (!a || !answer.Part || !answer.Sound || answer.Pitches.length === 0) { return false; }
        return a.audition(vscode.Uri.parse(uri), answer.Part, answer.Sound, auditionNotes(answer.Pitches, strum, apart));
    };

    /** The caret on a part's `sound "…"`: Suonatore sounds the sound in what suits it, as choosing it does (link.ts
     *  Auditioner.hearSound); false when it cannot now, and the preview plays the part's own instrument. */
    const hearsSound = (uri: string, answer: AuditionAtResponse): boolean => {
        const a = auditionerOf();
        return !!a?.hearSound && !!answer.Part && !!answer.Sound && a.hearSound(vscode.Uri.parse(uri), answer.Part, answer.Sound);
    };

    /** Asks the server what the caret of `editor` is on, if the document is still at
     * the version the question was asked about when the answer comes back. */
    const askAt = async (editor: vscode.TextEditor): Promise<AuditionAtResponse | undefined> => {
        const client = deps.getClient();
        if (!client || !deps.isReady()) { return undefined; }
        const doc = editor.document;
        const version = doc.version;
        const offset = doc.offsetAt(editor.selection.active);
        try {
            const answer = await client.sendRequest<AuditionAtResponse>('lilysharp/auditionAt', {
                TextDocument: { uri: doc.uri.toString() }, Offset: offset,
            });
            // Moved on while the server thought: the answer is about a caret or a
            // text that no longer exists.
            if (doc.version !== version || answer.Version !== version
                || doc.offsetAt(editor.selection.active) !== offset) { return undefined; }
            return answer;
        } catch {
            return undefined;
        }
    };

    // ---- the step keys ----

    // One step at a time: a held key repeats the command faster than the server
    // answers, and each step must see the text the previous one left.
    let stepChain: Promise<void> = Promise.resolve();
    const step = (direction: 1 | -1, semitone: boolean) => {
        const pressedAt = Date.now();
        stepChain = stepChain.then(() => runStep(direction, semitone, pressedAt)).catch(err => deps.log(`step: ${err}`));
        return stepChain;
    };

    // Nothing steppable: the key's own command (stepFallbackCommand) — Add Cursor Above /
    // Below on Linux for the semitone keys, Move Editor Left / Right for the octave keys.
    const fallback = async (direction: 1 | -1, semitone: boolean) => {
        const command = stepFallbackCommand(direction, process.platform, semitone);
        if (command) { await vscode.commands.executeCommand(command); }
    };

    const runStep = async (direction: 1 | -1, semitone: boolean, pressedAt: number) => {
        const editor = vscode.window.activeTextEditor;
        const client = deps.getClient();
        if (!editor || editor.document.languageId !== 'lilysharp' || !client || !deps.isReady()) {
            await fallback(direction, semitone);
            return;
        }
        if (await deps.stepSinger(editor, direction, semitone, pressedAt)) { return; }
        const doc = editor.document;
        const version = doc.version;
        const response = await client.sendRequest<StepResponse>('lilysharp/step', {
            TextDocument: { uri: doc.uri.toString() },
            Selections: editor.selections.map(s => ({ Start: doc.offsetAt(s.start), End: doc.offsetAt(s.end) })),
            Direction: direction,
            Semitone: semitone,
        });
        if (response.Fallback) {
            if (response.Error) { deps.log(`step: ${response.Error}`); }
            await fallback(direction, semitone);
            return;
        }
        // Typed into while the server thought: the offsets are about another text.
        if (doc.version !== version || response.Version !== version) { return; }
        if (response.Sound) {
            // A VST3 sound (owner's request 2026-12-01): Suonatore knows the instrument's sounds and loads the one it
            // gives; the text then names it.
            const s = response.Sound;
            const stepper = soundStepperOf();
            if (!stepper) { vscode.window.setStatusBarMessage('Lily#: sound — Suonatore steps a VST3 instrument\'s sounds; it is not installed', 4000); return; }
            const answer = await stepper.step(doc.uri, s.Part, s.Value, s.Direction, s.Semitone);
            if (doc.version !== version) { return; }
            if (answer.value !== null) {
                const quoted = JSON.stringify(answer.value);
                if (await editor.edit(b => b.replace(new vscode.Range(doc.positionAt(s.Start), doc.positionAt(s.End)), s.Start === s.End ? ` ${quoted}` : quoted),
                    stepUndo.options(doc, pressedAt))) { stepUndo.edited(editor, pressedAt); }
            }
            vscode.window.setStatusBarMessage(`Lily#: ${answer.message}`, 4000);
            return;
        }
        if (response.ConvertOctaves) {
            // An `octave absolute` / `octave relative`: the whole file converts, every note
            // keeping its pitch — the Convert Octaves command, with its own messages.
            await vscode.commands.executeCommand(response.ConvertOctaves === 'absolute'
                ? 'lilysharp.convertOctavesToAbsolute' : 'lilysharp.convertOctavesToRelative');
            return;
        }
        if (response.Edits.length > 0) {
            // A selection the step replaced exactly — a length or a chord name it stepped (owner's
            // request 2026-10-24) — is selected again on the new text, so the next press steps it
            // again (reselectAfterStep).
            const before = editor.selections.map(s => ({ Start: doc.offsetAt(s.start), End: doc.offsetAt(s.end) }));
            // ONE undo step for every cursor's edit — and for a held key's every step (stepUndo.ts).
            const applied = await editor.edit(b => {
                for (const e of response.Edits) {
                    b.replace(new vscode.Range(doc.positionAt(e.Start), doc.positionAt(e.End)), e.NewText);
                }
            }, stepUndo.options(doc, pressedAt));
            if (!applied) { return; }
            stepUndo.edited(editor, pressedAt);
            const again = reselectAfterStep(before, response.Edits);
            if (again) {
                editor.selections = again.map(r => new vscode.Selection(doc.positionAt(r.Start), doc.positionAt(r.End)));
            }
        }
        if (response.Message) {
            vscode.window.setStatusBarMessage(`Lily#: ${response.Message}`, 4000);
        }
        // A mix row's value stepped (owner's request 2026-11-28: a held key spins the number, and
        // the mixer's fader must follow it, not jump when the key is let go): the preview reads the
        // mix heard again now (lilysharp/mixHeard, a walk of the tree — no render, no export), not
        // once the text rests as for any other edit (mixChanged).
        if (response.Mix && response.Edits.length > 0) {
            void deps.getPreview(doc.uri.toString())?.webview.postMessage({ type: 'mixStepped' });
        }
        // A step on a singer line's setting (`with transpose 3`, owner's request 2026-11-12): the
        // voice says its phrase as the line now has it, as a stepped note sounds.
        if (response.Edits.length > 0 && editor.selections.length === 1 && auditionEnabled()) {
            const uri = doc.uri.toString();
            const caret = editor.selection.active;
            const line = singerLineOf(doc.lineAt(caret.line).text);
            if (line && line.withAt >= 0 && caret.character >= line.withAt && deps.getPreview(uri) && !deps.isPlaying(uri)) {
                singerLanded.set(uri, `${caret.line}:with:${JSON.stringify(line.sing)}`);
                void deps.hearSinger(line.voice);
            }
        }
        // An @or turned by the octave pair: its bar, with the recording — Play Current Measure on the
        // text as it now is (fresh: the page's note list is of the text before the turn). Asked for
        // as Alt+M is, so the audition setting has no say.
        if (response.PlayBar && response.Edits.length > 0) {
            await vscode.commands.executeCommand('lilysharp.playMeasureAtCursor', { fresh: true });
            return;
        }
        if (auditionEnabled() && response.Pitches.length > 0) {
            const uri = doc.uri.toString();
            // Where Suonatore's instruments are up, the note stepped is asked after first: its part's VST3 sound plays it.
            const first = auditionerOf()?.has(doc.uri) ? await askAt(editor) : undefined;
            if (!first || !inInstrument(uri, { ...first, Pitches: response.Pitches }, response.Strum, response.Apart)) {
                play(uri, response.Pitches, response.Timbre, response.Program, response.Strum, response.Apart, response.Velocity, response.Part);
            }
            // The caret now rests on what just sounded: remember it, so the caret
            // audition does not repeat it. The key is asked for, not guessed.
            const here = first ?? await askAt(editor);
            if (here) { memory.record(uri, { key: here.Key, pitches: here.Pitches, program: here.Program }); }
        }
    };

    context.subscriptions.push(
        vscode.commands.registerCommand('lilysharp.stepSemitoneUp', () => step(1, true)),
        vscode.commands.registerCommand('lilysharp.stepSemitoneDown', () => step(-1, true)),
        vscode.commands.registerCommand('lilysharp.stepUp', () => step(1, false)),
        vscode.commands.registerCommand('lilysharp.stepDown', () => step(-1, false)),
    );

    // ---- the automatic auditions ----

    context.subscriptions.push(
        vscode.workspace.onDidChangeTextDocument(event => {
            const doc = event.document;
            if (doc.languageId !== 'lilysharp' || event.contentChanges.length === 0) { return; }
            const uri = doc.uri.toString();
            lastEdit.set(uri, Date.now());
            // An edit makes a waiting caret question moot.
            caretWait.cancel();
            if (event.reason === vscode.TextDocumentChangeReason.Undo
                || event.reason === vscode.TextDocumentChangeReason.Redo) { return; }
            if (!auditionEnabled() || !deps.getPreview(uri)) { return; }
            const editor = vscode.window.activeTextEditor;
            if (!editor || editor.document !== doc) { return; }
            const pitch = mayChangeATypedPitch(event.contentChanges);
            const instrument = mayChangeAnInstrument(event.contentChanges,
                doc.lineAt(event.contentChanges[0].range.start.line).text);
            if (!pitch && !instrument) {
                // A duration digit or a space after the note: nothing new to hear,
                // but a note still settling keeps settling.
                return;
            }
            typingWait.poke(async () => {
                if (vscode.window.activeTextEditor !== editor) { return; }
                const answer = await askAt(editor);
                if (!answer || !(SOUNDS_WHEN_CHANGED.has(answer.Kind ?? '') ? instrument : pitch)) { return; }
                if (memory.typed(uri, { key: answer.Key, pitches: answer.Pitches, program: answer.Program })
                    && !inInstrument(uri, answer, answer.Strum, answer.Apart)) {
                    play(uri, answer.Pitches, answer.Timbre, answer.Program, answer.Strum, answer.Apart);
                }
            });
        }),

        vscode.window.onDidChangeTextEditorSelection(event => {
            const editor = event.textEditor;
            const doc = editor.document;
            if (doc.languageId !== 'lilysharp') { return; }
            const uri = doc.uri.toString();
            const facts = {
                allEmpty: event.selections.every(s => s.isEmpty),
                msSinceEdit: Date.now() - (lastEdit.get(uri) ?? 0),
                // Owner's request 2026-11-10: a click during Play must not sound over the piece.
                playing: deps.isPlaying(uri),
            };
            // The caret or a selection coming to a `singer` (owner's request 2026-11-09, session
            // 1180): its voice says its phrase. A step or an edit landing there has its own say.
            const one = event.selections.length === 1 && event.selections[0].isSingleLine ? event.selections[0] : undefined;
            let written = one ? singerWrittenAt(doc.lineAt(one.start.line).text, one.start.character, one.end.character) : undefined;
            // …and coming to the line's settings (`with …`): the voice as the line has it
            // (owner's request 2026-11-12). One landing a line's settings, wherever in them.
            let landedOn = written;
            if (written === undefined && one) {
                const line = singerLineOf(doc.lineAt(one.start.line).text);
                if (line && line.withAt >= 0 && one.start.character >= line.withAt) {
                    written = line.voice;
                    landedOn = `with:${JSON.stringify(line.sing)}`;
                }
            }
            if (written === undefined) {
                singerLanded.delete(uri);
                singerWait.cancel();
            } else {
                const landed = `${one!.start.line}:${landedOn}`;
                if (singerLanded.get(uri) !== landed) {
                    singerLanded.set(uri, landed);
                    const byHand = event.kind === vscode.TextEditorSelectionChangeKind.Keyboard || event.kind === vscode.TextEditorSelectionChangeKind.Mouse;
                    if (byHand && !facts.playing && facts.msSinceEdit >= EDIT_SELECTION_WINDOW_MS && auditionEnabled() && deps.getPreview(uri)) {
                        singerWait.poke(() => {
                            if (vscode.window.activeTextEditor === editor && !deps.isPlaying(uri)) { void deps.hearSinger(written); }
                        });
                    } else if (facts.playing) {
                        singerWait.cancel();
                    }
                }
                caretWait.cancel();
                return;
            }
            if (!caretMoveMaySound(facts)) {
                caretWait.cancel();
                return;
            }
            if (!auditionEnabled() || !deps.getPreview(uri)) { return; }
            caretWait.poke(async () => {
                // A note still settling from typing speaks for itself.
                if (typingWait.pending || deps.isPlaying(uri)) { return; }
                const answer = await askAt(editor);
                // A tuning or an instrument preset sounds when it changes, not when the caret passes it; a midiInstrument and
                // a `sound "…"` sound what they are set to (owner's request 2026-12-02), a midiInstrument struck as when it
                // changes. A `sound` is the VST3 instrument's alone: Suonatore sounds it, or nothing does (the owner, the same
                // day: the midiInstrument in its place was unnatural).
                const kind = answer?.Kind ?? '';
                if (!answer || deps.isPlaying(uri) || SILENT_ON_CARET.has(kind)) { return; }
                if (kind === 'sound') {
                    if (memory.caretLandedOnSound(uri, answer.Key)) { hearsSound(uri, answer); }
                    return;
                }
                if (memory.caretLanded(uri, { key: answer.Key, pitches: answer.Pitches, program: answer.Program }) && !inInstrument(uri, answer)) {
                    const setting = kind === 'instrument';
                    play(uri, answer.Pitches, answer.Timbre, answer.Program, setting ? answer.Strum : undefined, setting ? answer.Apart : undefined);
                }
            });
        }),

        vscode.workspace.onDidCloseTextDocument(doc => {
            const uri = doc.uri.toString();
            memory.forget(uri);
            lastEdit.delete(uri);
            singerLanded.delete(uri);
        }),
    );
}
