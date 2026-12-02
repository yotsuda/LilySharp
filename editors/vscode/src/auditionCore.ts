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

// The editor-free half of the step keys and the automatic audition (stepAudition.ts
// holds the half that talks to VS Code): WHEN something should sound. What sounds
// is the server's answer (lilysharp/step, lilysharp/auditionAt) — the pitches come
// from the compiler, never from here. Nothing here imports vscode, so `npm test`
// runs it.
//
// Owner's decision, 2026-09-28: the caret landing on a DIFFERENT note sounds it
// (debounced, never while a selection is being extended), a note typed from the
// keyboard sounds once its token has settled, a step sounds what it stepped to.

/** The semitone step keys (owner's decision 2026-10-15). Ctrl+Shift+Up / Down stepped by an
 * octave mark from 2026-09-28 (moved then from Ctrl+Alt, which is Windows' Add Cursor
 * Above / Below) until the octave moved to Ctrl+Shift+PageUp / PageDown. */
export const STEP_UP_KEY = 'ctrl+shift+up';
export const STEP_DOWN_KEY = 'ctrl+shift+down';

/** The octave step keys (owner's decision 2026-10-15): beside the semitone pair, with the same
 * modifiers. VS Code binds them to Move Editor Left / Right in Group, which the extension
 * shadows in a .lys editor and falls back to off a note (stepFallbackCommand). */
export const OCTAVE_UP_KEY = 'ctrl+shift+pageup';
export const OCTAVE_DOWN_KEY = 'ctrl+shift+pagedown';

/** The command a step key falls back to when the caret is on nothing steppable, or
 * undefined for none — the command VS Code binds the key to, so the key keeps doing what it
 * did without the extension. `platform` is Node's process.platform.
 *
 * The semitone keys (Ctrl+Shift+Up / Down): VS Code's editor binds them to nothing on
 * Windows and macOS; on Linux they are the SECOND binding of Add Cursor Above / Below.
 * The octave keys (Ctrl+Shift+PageUp / PageDown): Move Editor Left / Right in Group on
 * Windows and Linux; macOS binds that command to other keys, so nothing there. */
export function stepFallbackCommand(direction: 1 | -1, platform: string, semitone = true): string | undefined {
    if (!semitone) {
        if (platform === 'darwin') { return undefined; }
        return direction > 0 ? 'workbench.action.moveEditorLeftInGroup' : 'workbench.action.moveEditorRightInGroup';
    }
    if (platform !== 'linux') { return undefined; }
    return direction > 0 ? 'editor.action.insertCursorAbove' : 'editor.action.insertCursorBelow';
}

/** A caret move sounds only after the caret has rested this long: an arrow key held
 * down repeats every ~30 ms, and a note per repeat would machine-gun. */
export const CARET_DEBOUNCE_MS = 80;

/** A typed note sounds once no keystroke has come for this long, so `cis'` typed at
 * an ordinary pace sounds once, as cis', not as c, then cis, then cis'. A slower
 * typist hears the intermediate notes — the price of not waiting longer on everyone. */
export const TYPING_SETTLE_MS = 300;

/** A selection change this soon after a document change is the edit's own caret
 * movement (typing, a step, an undo), not the user moving the caret. */
export const EDIT_SELECTION_WINDOW_MS = 60;

/** How long an audition rings: a single note, and a chord or a voicing (whose
 * strings deserve the time to be heard together). */
export const NOTE_MS = 450;
export const CHORD_MS = 900;

/** The time between two strings of a strum — a tuning's open strings struck lowest first, one
 * after another (owner's request 2026-10-24: "ポロロンと"). */
export const STRUM_MS = 90;

/** The gap between a strum's strings (0: not a strum). A bass's, struck APART — each stopping as
 * the next sounds (owner's request 2026-10-24: a low chord is muddy) — keep the same pace: a wider
 * gap (200 ms) was tried first and the owner found it slow, the same day. */
export function strumGapMs(strum = false): number {
    return strum ? STRUM_MS : 0;
}

/** The ring length for an answer of `pitchCount` pitches; a strum rings a chord's length after
 * its last string, one struck apart a single note's (only the last string is still ringing). */
export function auditionDurationMs(pitchCount: number, strum = false, apart = false): number {
    if (strum && pitchCount > 1) {
        return (pitchCount - 1) * strumGapMs(true) + (apart ? NOTE_MS : CHORD_MS);
    }
    return pitchCount > 1 ? CHORD_MS : NOTE_MS;
}

/** A VST3 instrument's legato takes a note let go just as the next comes for a slur, and strikes no head (Suonatore's
 *  measure, 2026-12-01): a string struck apart is let go this much before the next. */
export const APART_GAP_MS = 40;

/**
 * An audition as notes for a part's VST3 instrument (link.ts Auditioner, owner's decision 2026-12-02): what the preview's
 * synth plays (previewSynth.strike) — together, or a strum one string after another, each held to the end, or struck
 * apart, each let go before the next — and as long as it rings there (auditionDurationMs).
 */
export function auditionNotes(pitches: readonly number[], strum = false, apart = false): { key: number; atMs: number; lengthMs: number }[] {
    const total = auditionDurationMs(pitches.length, strum, apart);
    const gap = strumGapMs(strum);
    return pitches.map((p, i) => {
        const atMs = i * gap;
        const last = i === pitches.length - 1;
        const lengthMs = strum && apart && !last ? Math.max(gap - APART_GAP_MS, 10) : total - atMs;
        return { key: Math.max(0, Math.min(127, Math.round(p))), atMs, lengthMs };
    });
}

/** What the server says the caret (or a typed note) is on: its key (the start
 * offset of the note, member, chord or @chord; -1 for nothing that sounds) and the
 * pitches it sounds. */
export interface AuditionAnswer {
    readonly key: number;
    readonly pitches: readonly number[];
    /** The General MIDI program they sound in (-1 or absent: the timbre's). Part of the sound,
     * so a `midiInstrument` typed from "violin" to "viola" is news at the same pitch. */
    readonly program?: number;
}

/**
 * Remembers what sounded last in each document and decides whether an answer is
 * news. Two different questions, one memory:
 *
 * - a caret move sounds when it lands on a different THING than last time (the key)
 *   — arrowing through the letters of `cis'` is one note, and leaving a note and
 *   coming back to it with nothing sounded in between is not news either;
 * - a typed keystroke sounds when the thing's SOUND changed (key and pitches) — a
 *   duration digit typed after `cis'` leaves the pitch alone and stays silent, an
 *   octave mark changes it and sounds.
 *
 * Every audition that does sound (a step's included) is recorded, so the caret
 * resting on the note that was just stepped or typed does not sound it again.
 */
export class AuditionMemory {
    private readonly last = new Map<string, { key: number; signature: string }>();

    /** A caret landed and the server answered: sound it? Records it when so. */
    caretLanded(doc: string, answer: AuditionAnswer): boolean {
        if (answer.key < 0 || answer.pitches.length === 0) { return false; }
        const prev = this.last.get(doc);
        if (prev && prev.key === answer.key) { return false; }
        this.record(doc, answer);
        return true;
    }

    /** A keystroke settled and the server answered for the caret: sound it? */
    typed(doc: string, answer: AuditionAnswer): boolean {
        if (answer.key < 0 || answer.pitches.length === 0) { return false; }
        const prev = this.last.get(doc);
        if (prev && prev.signature === signatureOf(answer)) { return false; }
        this.record(doc, answer);
        return true;
    }

    /** A caret landed on a part's `sound "…"`, which the server gives no pitches (Suonatore sounds it, or nothing does):
     *  new by its place alone. Records it when so. */
    caretLandedOnSound(doc: string, key: number): boolean {
        if (key < 0) { return false; }
        const prev = this.last.get(doc);
        if (prev && prev.key === key) { return false; }
        this.last.set(doc, { key, signature: `sound@${key}` });
        return true;
    }

    /** Something sounded this answer (a step): remember it as the last one. */
    record(doc: string, answer: AuditionAnswer): void {
        this.last.set(doc, { key: answer.key, signature: signatureOf(answer) });
    }

    /** The document closed. */
    forget(doc: string): void {
        this.last.delete(doc);
    }
}

function signatureOf(answer: AuditionAnswer): string {
    return `${answer.key}:${answer.pitches.join(',')}:${answer.program ?? -1}`;
}

/** The facts of one selection change that decide whether it is a caret move worth
 * asking about. */
export interface SelectionFacts {
    /** Every selection is a bare caret (none is being extended). */
    readonly allEmpty: boolean;
    /** Milliseconds since this document last changed. */
    readonly msSinceEdit: number;
    /** The preview is playing the piece. */
    readonly playing?: boolean;
}

/** A selection change that may sound: carets only, not an edit's own caret move. */
export function caretMoveMaySound(f: SelectionFacts): boolean {
    return f.allEmpty && f.msSinceEdit >= EDIT_SELECTION_WINDOW_MS && !f.playing;
}

/** One content change as VS Code reports it (the fields read here). */
export interface ChangeLike {
    readonly text: string;
    readonly rangeLength: number;
}

/**
 * A document change that may have changed the pitch of the note it was typed into:
 * one small change whose new text holds a letter (a pitch name, an accidental) or
 * an octave mark. The shape is loose on purpose — smart typing relocates an octave
 * mark by REPLACING a span (`c4` + `'` → `c'4`), so the change is not always a bare
 * insertion — and AuditionMemory.typed() is what keeps an unchanged pitch silent.
 * A digit, a dot, a space or a bracket alone never asks; a paste (a long text) or a
 * multi-cursor edit never asks.
 */
export function mayChangeATypedPitch(changes: readonly ChangeLike[]): boolean {
    if (changes.length !== 1) { return false; }
    const c = changes[0];
    if (c.text.length === 0 || c.text.length > 8 || c.rangeLength > 8) { return false; }
    return /[A-Za-z',]/.test(c.text);
}

/** An offset range in a document, `[Start, End)`. */
export interface OffsetRange { readonly Start: number; readonly End: number }

/** One replacement a step made, against the text before it. */
export interface OffsetEdit extends OffsetRange { readonly NewText: string }

/**
 * The selections to put back after a step, or undefined to leave VS Code's own: when every
 * selection was non-empty and exactly the range of one of the step's edits — a selected length
 * or chord name the step replaced (owner's request 2026-10-24) — each is the replacement's new
 * text, in the text after ALL the edits (an earlier edit shifts it by its length change), so the
 * next press steps it again.
 */
export function reselectAfterStep(selections: readonly OffsetRange[], edits: readonly OffsetEdit[]): OffsetRange[] | undefined {
    if (selections.length === 0 || selections.some(s => s.Start === s.End)) { return undefined; }
    const sorted = [...edits].sort((a, b) => a.Start - b.Start);
    const result: OffsetRange[] = [];
    for (const s of selections) {
        const own = sorted.find(e => e.Start === s.Start && e.End === s.End);
        if (!own) { return undefined; }
        const shift = sorted.filter(e => e.End <= s.Start && e !== own)
            .reduce((sum, e) => sum + e.NewText.length - (e.End - e.Start), 0);
        result.push({ Start: s.Start + shift, End: s.Start + shift + own.NewText.length });
    }
    return result;
}

/** The longest change that may still be a rename of a `midiInstrument` or a `tuning`: a
 * completion writes the whole name ("electric guitar (clean)") in one change. */
export const INSTRUMENT_CHANGE_MAX = 64;

/**
 * A document change that may have changed a part's `midiInstrument` or `tuning` (owner's
 * requests 2026-10-24: hear the instrument when it changes, however it was changed): one change,
 * a keystroke, a Backspace or a completion, on a line that names one of them. The server's
 * answer then says whether the caret is on it (SOUNDS_WHEN_CHANGED), and AuditionMemory.typed()
 * keeps an unchanged one silent — a half-typed name is no instrument and sounds nothing.
 */
export function mayChangeAnInstrument(changes: readonly ChangeLike[], lineText: string): boolean {
    if (changes.length !== 1) { return false; }
    const c = changes[0];
    if (c.text.length > INSTRUMENT_CHANGE_MAX || c.rangeLength > INSTRUMENT_CHANGE_MAX) { return false; }
    return /\b(midiInstrument|instrument|tuning)\b/.test(lineText);
}

/** The kinds the server names a `midiInstrument`, a `tuning` and an `instrument` preset target
 * (NoteStepper.TargetKind.Instrument / Tuning / InstrumentPreset). They sound when they CHANGE. */
export const SOUNDS_WHEN_CHANGED: ReadonlySet<string> = new Set(['instrument', 'tuning', 'instrumentpreset']);

/** The kinds the caret landing on sounds nothing: a `tuning` and an `instrument` preset sound when they change alone. A
 * `midiInstrument` and a `sound "PLUGIN/SOUND"` sound what they are set to (owner's request 2026-12-02). */
export const SILENT_ON_CARET: ReadonlySet<string> = new Set(['tuning', 'instrumentpreset']);

/**
 * The trailing-edge debounce both automatic auditions use: each `poke` restarts the
 * wait, and only the last one's action runs. `cancel` drops a pending one (an edit
 * arrived while a caret move was waiting). The timer functions are injectable so
 * the tests can drive the clock.
 */
export class Debouncer {
    private handle: unknown;

    constructor(
        private readonly delayMs: number,
        private readonly setTimer: (fn: () => void, ms: number) => unknown = setTimeout,
        private readonly clearTimer: (h: unknown) => void = h => clearTimeout(h as ReturnType<typeof setTimeout>),
    ) { }

    poke(action: () => void): void {
        this.cancel();
        this.handle = this.setTimer(() => { this.handle = undefined; action(); }, this.delayMs);
    }

    cancel(): void {
        if (this.handle !== undefined) {
            this.clearTimer(this.handle);
            this.handle = undefined;
        }
    }

    get pending(): boolean {
        return this.handle !== undefined;
    }
}
