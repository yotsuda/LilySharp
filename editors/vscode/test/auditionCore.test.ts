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

import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import {
    AuditionMemory, Debouncer, EDIT_SELECTION_WINDOW_MS, CHORD_MS, NOTE_MS, OCTAVE_DOWN_KEY, OCTAVE_UP_KEY,
    STEP_DOWN_KEY, STEP_UP_KEY, STRUM_MS,
    INSTRUMENT_CHANGE_MAX, auditionDurationMs, caretMoveMaySound, mayChangeATypedPitch, mayChangeAnInstrument,
    reselectAfterStep, stepFallbackCommand, strumGapMs, auditionNotes, APART_GAP_MS, SILENT_ON_CARET, SOUNDS_WHEN_CHANGED,
} from '../src/auditionCore';

// Owner's decision 2026-12-02: a note in a part whose header writes `sound "PLUGIN/SOUND"` auditions in that VST3
// instrument where Suonatore has the instruments up, as the preview's synth would play it.
describe('an audition in a part\'s VST3 instrument', () => {
    it('is the synth\'s audition as notes: together, strummed, or struck apart, as long as it rings', () => {
        assert.deepEqual(auditionNotes([60]), [{ key: 60, atMs: 0, lengthMs: NOTE_MS }]);
        assert.deepEqual(auditionNotes([60, 64, 67]), [60, 64, 67].map(key => ({ key, atMs: 0, lengthMs: CHORD_MS })));
        const strum = auditionNotes([40, 45, 50], true);
        assert.deepEqual(strum.map(n => n.atMs), [0, STRUM_MS, 2 * STRUM_MS]);
        assert.ok(strum.every(n => n.atMs + n.lengthMs === auditionDurationMs(3, true)), 'each string rings to the end');
        const apart = auditionNotes([28, 33, 38, 43], true, true);
        assert.deepEqual(apart.slice(0, 3).map(n => n.lengthMs), [1, 2, 3].map(() => STRUM_MS - APART_GAP_MS), 'each let go before the next');
        assert.equal(apart[3].atMs + apart[3].lengthMs, auditionDurationMs(4, true, true));
        assert.equal(auditionNotes([200])[0].key, 127);
    });

    it('is asked first at each audition, and the synth plays where it says no', () => {
        const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'stepAudition.ts'), 'utf8');
        assert.match(src, /&& !inInstrument\(uri, answer, answer\.Strum, answer\.Apart\)\) \{\s*play\(/);
        assert.match(src, /const first = auditionerOf\(\)\?\.has\(doc\.uri\) \? await askAt\(editor\) : undefined;/);
        const link = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'link.ts'), 'utf8');
        assert.match(link, /setAuditioner: a => \{ auditioner = a; \},/);
    });

    // Owner's request 2026-12-02: the caret on a midiInstrument or a `sound "…"` sounds what it is set to; a tuning and an
    // instrument preset still sound when they change alone.
    it('sounds a midiInstrument and a sound when the caret lands on them, a sound in its instrument where it can', () => {
        assert.deepEqual([...SILENT_ON_CARET].sort(), ['instrumentpreset', 'tuning']);
        assert.ok(SOUNDS_WHEN_CHANGED.has('instrument'), 'a midiInstrument still sounds when it changes too');
        const src = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'stepAudition.ts'), 'utf8');
        assert.match(src, /SILENT_ON_CARET\.has\(kind\)\) \{ return; \}/);
        // A sound is Suonatore's alone: nothing in its place where it cannot (the owner, the same day).
        assert.match(src, /if \(kind === 'sound'\) \{\s*if \(memory\.caretLandedOnSound\(uri, answer\.Key\)\) \{ hearsSound\(uri, answer\); \}\s*return;\s*\}/);
        assert.match(src, /play\(uri, answer\.Pitches, answer\.Timbre, answer\.Program, setting \? answer\.Strum : undefined, setting \? answer\.Apart : undefined\);/);
        // The sound line, which has no pitches, is new by its place alone.
        const memory = new AuditionMemory();
        assert.equal(memory.caretLandedOnSound(DOC, 40), true);
        assert.equal(memory.caretLandedOnSound(DOC, 40), false, 'staying on it');
        assert.equal(memory.caretLanded(DOC, { key: 7, pitches: [60] }), true);
        assert.equal(memory.caretLandedOnSound(DOC, 40), true, 'come back to it');
        assert.equal(memory.caretLandedOnSound(DOC, -1), false);
    });
});

describe('a stepped selection stays selected (owner\'s request 2026-10-24)', () => {
    it('selects the new text of each replaced selection, shifted by the edits before it', () => {
        // `c'16 d'16` with both lengths selected, each stepped to `8`.
        const again = reselectAfterStep(
            [{ Start: 2, End: 4 }, { Start: 7, End: 9 }],
            [{ Start: 2, End: 4, NewText: '8' }, { Start: 7, End: 9, NewText: '8' }]);
        assert.deepEqual(again, [{ Start: 2, End: 3 }, { Start: 6, End: 7 }]);
    });

    it('leaves a caret, or a selection the step did not replace exactly, to VS Code', () => {
        assert.equal(reselectAfterStep([{ Start: 3, End: 3 }], [{ Start: 3, End: 4, NewText: '2' }]), undefined);
        assert.equal(reselectAfterStep([{ Start: 0, End: 9 }], [{ Start: 2, End: 4, NewText: '8' }]), undefined);
    });
});

const DOC = 'file:///a.lys';

describe('the step keys (owner\'s decisions 2026-09-28 and 2026-10-15)', () => {
    it('are bound in package.json: semitone to Ctrl+Shift+Up / Down, octave to Ctrl+Shift+PageUp / PageDown', () => {
        const manifest = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8'));
        const bindings = manifest.contributes.keybindings as { command: string; key: string; when: string }[];
        const keysOf = (command: string) => bindings.filter(b => b.command === command);
        const pairs: [string, string][] = [
            ['lilysharp.stepSemitoneUp', STEP_UP_KEY], ['lilysharp.stepSemitoneDown', STEP_DOWN_KEY],
            ['lilysharp.stepUp', OCTAVE_UP_KEY], ['lilysharp.stepDown', OCTAVE_DOWN_KEY],
        ];
        for (const [command, key] of pairs) {
            const bound = keysOf(command);
            assert.deepEqual(bound.map(b => b.key), [key], command);
            assert.equal(bound[0].when, 'editorTextFocus && !editorReadonly && editorLangId == lilysharp');
        }
        assert.ok(!bindings.some(b => /ctrl\+alt\+(up|down)/.test(b.key)), 'no Ctrl+Alt+Up/Down left');
    });

    it('semitone keys fall back to Add Cursor Above / Below on Linux only (its second binding there)', () => {
        assert.equal(stepFallbackCommand(1, 'linux'), 'editor.action.insertCursorAbove');
        assert.equal(stepFallbackCommand(-1, 'linux'), 'editor.action.insertCursorBelow');
        for (const platform of ['win32', 'darwin']) {
            assert.equal(stepFallbackCommand(1, platform), undefined);
            assert.equal(stepFallbackCommand(-1, platform), undefined);
        }
    });

    it('octave keys fall back to Move Editor Left / Right in Group, except on macOS', () => {
        for (const platform of ['win32', 'linux']) {
            assert.equal(stepFallbackCommand(1, platform, false), 'workbench.action.moveEditorLeftInGroup');
            assert.equal(stepFallbackCommand(-1, platform, false), 'workbench.action.moveEditorRightInGroup');
        }
        assert.equal(stepFallbackCommand(1, 'darwin', false), undefined);
    });
});

describe('the caret audition: a different note sounds, the same one does not', () => {
    it('sounds the first note the caret lands on, and not again while it stays on it', () => {
        const m = new AuditionMemory();
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [60] }), true);
        // Arrowing through the letters of the same note: one key.
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [60] }), false);
        assert.equal(m.caretLanded(DOC, { key: 14, pitches: [62] }), true);
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [60] }), true);
    });

    it('stays silent on nothing that sounds, and leaving a note for nothing does not re-arm it', () => {
        const m = new AuditionMemory();
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [60] }), true);
        assert.equal(m.caretLanded(DOC, { key: -1, pitches: [] }), false);
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [60] }), false);
    });

    it('keeps each document to itself', () => {
        const m = new AuditionMemory();
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [60] }), true);
        assert.equal(m.caretLanded('file:///b.lys', { key: 10, pitches: [60] }), true);
        m.forget(DOC);
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [60] }), true);
    });

    it('does not repeat what a step or a typed note just sounded', () => {
        const m = new AuditionMemory();
        m.record(DOC, { key: 10, pitches: [72] });
        assert.equal(m.caretLanded(DOC, { key: 10, pitches: [72] }), false);
        assert.equal(m.typed(DOC, { key: 20, pitches: [64] }), true);
        assert.equal(m.caretLanded(DOC, { key: 20, pitches: [64] }), false);
    });
});

describe('the typing audition: a changed sound plays once', () => {
    it('sounds a new note, then only when its pitch changes', () => {
        const m = new AuditionMemory();
        assert.equal(m.typed(DOC, { key: 30, pitches: [61] }), true);    // cis
        assert.equal(m.typed(DOC, { key: 30, pitches: [61] }), false);   // cis4: the digit changed nothing
        assert.equal(m.typed(DOC, { key: 30, pitches: [73] }), true);    // cis': an octave mark
        assert.equal(m.typed(DOC, { key: -1, pitches: [] }), false);     // typing a keyword
    });

    it('asks only about a small change that can carry a pitch', () => {
        assert.equal(mayChangeATypedPitch([{ text: 'c', rangeLength: 0 }]), true);
        assert.equal(mayChangeATypedPitch([{ text: 's', rangeLength: 0 }]), true);
        assert.equal(mayChangeATypedPitch([{ text: "'", rangeLength: 0 }]), true);
        // Smart typing relocates an octave mark by replacing the note's tail.
        assert.equal(mayChangeATypedPitch([{ text: "'4", rangeLength: 1 }]), true);
        assert.equal(mayChangeATypedPitch([{ text: '4', rangeLength: 0 }]), false);
        assert.equal(mayChangeATypedPitch([{ text: '.', rangeLength: 0 }]), false);
        assert.equal(mayChangeATypedPitch([{ text: ' ', rangeLength: 0 }]), false);
        assert.equal(mayChangeATypedPitch([{ text: '', rangeLength: 1 }]), false);
        assert.equal(mayChangeATypedPitch([{ text: "c'4 d'4 e'4 f'4", rangeLength: 0 }]), false);  // a paste
        assert.equal(mayChangeATypedPitch([{ text: 'c', rangeLength: 0 }, { text: 'c', rangeLength: 0 }]), false);
    });

    it('rings a strum a chord\'s length after its last string (a tuning, owner\'s request 2026-10-24)', () => {
        assert.equal(auditionDurationMs(4, true), 3 * STRUM_MS + CHORD_MS);
        assert.equal(auditionDurationMs(4, false), CHORD_MS);
        assert.equal(auditionDurationMs(1, true), NOTE_MS);
    });

    it('strikes a bass\'s strings apart at the strum\'s own pace (owner\'s requests 2026-10-24)', () => {
        assert.equal(strumGapMs(true), STRUM_MS);
        assert.equal(strumGapMs(false), 0);
        // Only the last string still rings at the end: a note's length after it, not a chord's.
        assert.equal(auditionDurationMs(4, true, true), 3 * STRUM_MS + NOTE_MS);
    });

    it('sounds a midiInstrument changed to another program at the same pitch (owner\'s request 2026-10-24)', () => {
        const m = new AuditionMemory();
        assert.equal(m.typed(DOC, { key: 5, pitches: [60], program: 40 }), true);    // "violin"
        assert.equal(m.typed(DOC, { key: 5, pitches: [60], program: 41 }), true);    // "viola"
        assert.equal(m.typed(DOC, { key: 5, pitches: [60], program: 41 }), false);
    });

    it('asks about any keystroke, Backspace or completion on a midiInstrument line', () => {
        const line = 'part vl { midiInstrument "viola" }';
        assert.equal(mayChangeAnInstrument([{ text: 'a', rangeLength: 0 }], line), true);
        assert.equal(mayChangeAnInstrument([{ text: '', rangeLength: 1 }], line), true);
        assert.equal(mayChangeAnInstrument([{ text: 'electric guitar (clean)', rangeLength: 5 }], line), true);
        assert.equal(mayChangeAnInstrument([{ text: '5', rangeLength: 0 }], 'part b { tuning bass5 }'), true);
        assert.equal(mayChangeAnInstrument([{ text: 'e', rangeLength: 0 }], 'part f { instrument flute }'), true);
        assert.equal(mayChangeAnInstrument([{ text: 'a', rangeLength: 0 }], 'part vl { clef alto }'), false);
        assert.equal(mayChangeAnInstrument([{ text: 'x'.repeat(INSTRUMENT_CHANGE_MAX + 1), rangeLength: 0 }], line), false);
        assert.equal(mayChangeAnInstrument([{ text: 'a', rangeLength: 0 }, { text: 'a', rangeLength: 0 }], line), false);
    });
});

describe('which selection changes may sound', () => {
    it('a caret move, not a selection being extended nor an edit moving the caret', () => {
        assert.equal(caretMoveMaySound({ allEmpty: true, msSinceEdit: 5000 }), true);
        assert.equal(caretMoveMaySound({ allEmpty: false, msSinceEdit: 5000 }), false);
        assert.equal(caretMoveMaySound({ allEmpty: true, msSinceEdit: 0 }), false);
        assert.equal(caretMoveMaySound({ allEmpty: true, msSinceEdit: EDIT_SELECTION_WINDOW_MS }), true);
    });

    it('nothing a caret lands on sounds over the piece being played', () => {
        assert.equal(caretMoveMaySound({ allEmpty: true, msSinceEdit: 5000, playing: true }), false);
        assert.equal(caretMoveMaySound({ allEmpty: true, msSinceEdit: 5000, playing: false }), true);
    });

    it('rings a chord longer than a note', () => {
        assert.equal(auditionDurationMs(1), NOTE_MS);
        assert.equal(auditionDurationMs(5), CHORD_MS);
    });
});

describe('the debounce', () => {
    /** A hand-driven clock: timers run only when the test advances it. */
    function clock() {
        let now = 0;
        const timers = new Map<number, { at: number; fn: () => void }>();
        let next = 1;
        return {
            set: (fn: () => void, ms: number) => { timers.set(next, { at: now + ms, fn }); return next++; },
            clear: (h: unknown) => { timers.delete(h as number); },
            advance(ms: number) {
                now += ms;
                for (const [h, t] of [...timers]) {
                    if (t.at <= now) { timers.delete(h); t.fn(); }
                }
            },
        };
    }

    it('runs only the last of a burst, once the burst has rested', () => {
        const c = clock();
        const d = new Debouncer(80, c.set, c.clear);
        const ran: string[] = [];
        // An arrow key held down: a poke every 30 ms.
        for (const note of ['c', 'd', 'e', 'f']) {
            d.poke(() => ran.push(note));
            c.advance(30);
        }
        assert.deepEqual(ran, []);
        assert.equal(d.pending, true);
        c.advance(60);
        assert.deepEqual(ran, ['f']);
        assert.equal(d.pending, false);
    });

    it('drops a pending action when cancelled', () => {
        const c = clock();
        const d = new Debouncer(300, c.set, c.clear);
        const ran: string[] = [];
        d.poke(() => ran.push('x'));
        c.advance(100);
        d.cancel();
        c.advance(1000);
        assert.deepEqual(ran, []);
    });
});
