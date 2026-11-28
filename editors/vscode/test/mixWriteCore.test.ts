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
import * as assert from 'node:assert';
import * as fs from 'node:fs';
import * as path from 'node:path';
import { MixWrite, mixUndoStops, queueMixWrite, sameMixNumber } from '../src/mixWriteCore';

const step = (volume: number, more: Partial<MixWrite> = {}): MixWrite =>
    ({ action: 'set', live: true, kind: 'part', track: 'bass', volume, pan: null, mixName: null, ...more });

describe('the mixer\'s writes while a fader is dragged (owner\'s request 2026-11-28)', () => {
    it('keeps, of a drag\'s steps that wait, the last alone', () => {
        const waiting: MixWrite[] = [];
        queueMixWrite(waiting, step(-1));
        queueMixWrite(waiting, step(-2));
        queueMixWrite(waiting, step(-3));
        assert.deepStrictEqual(waiting, [step(-3)]);
    });
    it('lets the value the hand lets go at take the waiting step\'s place, and never drops it', () => {
        const waiting: MixWrite[] = [];
        queueMixWrite(waiting, step(-3));
        const letGo = step(-3.5, { live: false });
        queueMixWrite(waiting, letGo);
        assert.deepStrictEqual(waiting, [letGo]);
        // (a step of the next drag does not take the place of a value let go)
        queueMixWrite(waiting, step(-4));
        assert.deepStrictEqual(waiting, [letGo, step(-4)]);
    });
    it('keeps the steps of another number, and the buttons\' writes, each in its turn', () => {
        const waiting: MixWrite[] = [];
        queueMixWrite(waiting, step(-1));
        queueMixWrite(waiting, step(-1, { track: 'melody' }));              // another line
        queueMixWrite(waiting, step(-1, { track: 'melody', mixName: 'stage' }));   // another mix
        queueMixWrite(waiting, { action: 'set', live: true, kind: 'part', track: 'melody', volume: null, pan: 0.2, mixName: 'stage' });  // its pan
        queueMixWrite(waiting, { action: 'use', mixName: 'stage' });
        queueMixWrite(waiting, { action: 'save', mixName: 'stage' });
        assert.strictEqual(waiting.length, 6);
        // (a step waiting behind a button's write is not replaced by it, nor it by a step)
        queueMixWrite(waiting, step(-2, { track: 'melody', mixName: 'stage' }));
        assert.strictEqual(waiting.length, 7);
    });
    it('knows the same number: the line, the mix, volume or pan', () => {
        assert.ok(sameMixNumber(step(-1), step(-9, { live: false })));
        assert.ok(!sameMixNumber(step(-1), step(-1, { kind: 'voice' })));
        assert.ok(!sameMixNumber(step(-1), { action: 'set', kind: 'part', track: 'bass', volume: null, pan: 0, mixName: null }));
        // (a write of both a line's numbers is not a write of its volume alone)
        assert.ok(!sameMixNumber(step(-1), step(-1, { pan: 0.2 })));
        assert.ok(!sameMixNumber({ action: 'use', mixName: 'a' }, { action: 'use', mixName: 'a' }));
    });
    it('makes a drag one step of Undo: opened by its first step, closed by the value let go', () => {
        let open = false;
        const stops: [boolean, boolean][] = [];
        for (const live of [true, true, true, false]) {
            const s = mixUndoStops(open, live);
            stops.push([s.undoStopBefore, s.undoStopAfter]);
            open = s.dragOpen;
        }
        assert.deepStrictEqual(stops, [[true, false], [false, false], [false, false], [false, true]]);
        assert.strictEqual(open, false);
        // A write with no drag before it (a key, a double-click, a fader let go with no editor
        // shown while it moved) is a step of its own.
        assert.deepStrictEqual(mixUndoStops(false, false), { undoStopBefore: true, undoStopAfter: true, dragOpen: false });
    });
    it('is wired: the page sends each step, the extension writes one at a time into the editor', () => {
        const read = (f: string) => fs.readFileSync(path.join(__dirname, '..', '..', 'src', f), 'utf8').replace(/\r\n/g, '\n');
        const page = read('previewHtml.ts'), extension = read('extension.ts');
        // The page: every step of a fader and of a pan, live; the same number is not sent twice;
        // with no mix heard nothing is written.
        assert.match(page, /fader\.addEventListener\('input', \(\) => \{\s*shownDb = null;\s*const db = dbOfPercent\(Number\(fader\.value\)\);\s*setMixLive\(kind, track, gainOfDb\(db\), null\);\s*say\(\);\s*writeMixLive\(kind, track, db, null\);/);
        assert.match(page, /pan\.addEventListener\('input', \(\) => \{\s*const place = Number\(pan\.value\) \/ 100;\s*setMixLive\(kind, track, null, place\);\s*say\(\);\s*writeMixLive\(kind, track, null, place\);/);
        assert.match(page, /function writeMixLive\(kind, track, db, pan\) \{\s*mixHeld = true;\s*if \(mixless\(\)\) return;\s*const sent = \[kind, track, db, pan, mixChoice\]\.join\('\|'\);\s*if \(sent === mixLiveSent\) return;\s*mixLiveSent = sent;\s*vscode\.postMessage\(\{ type: 'mixEdit', action: 'set', live: true, kind: kind, track: track, volume: db, pan: pan, mixName: mixChoice \}\);/);
        // Let go: the hand is off (the text's word is taken again), also where no 'change' comes.
        assert.match(page, /function writeMix\(kind, track, db, pan\) \{\s*mixHeld = false; mixLiveSent = '';/);
        assert.match(page, /const done = \(\) => setTimeout\(\(\) => \{ if \(mixHeld\) write\(\); \}, 0\);\s*el\.addEventListener\('pointerup', done\);\s*el\.addEventListener\('pointercancel', done\);\s*el\.addEventListener\('blur', done\);/);
        assert.match(page, /case 'mixChanged':[^\n]*\n[^\n]*\n\s*if \(mixHeld\) break;/);
        // The extension: queued, one at a time; a step only into an editor that shows the file,
        // silently when it cannot be; with the undo stops; nothing written that stands already.
        assert.match(extension, /queueWriteMix\(panel, uri, message\);/);
        assert.match(extension, /queueMixWrite\(writes\.waiting, message\);\s*if \(writes\.busy\) \{ return; \}\s*writes\.busy = true;/);
        assert.match(extension, /for \(let next = writes\.waiting\.shift\(\); next; next = writes\.waiting\.shift\(\)\) \{ await writeMix\(panel, uri, next, writes\); \}\s*\} finally \{ writes\.busy = false; \}/);
        assert.match(extension, /const live = action === 'set' && message\.live === true;\s*const fail = \(error: string\) => \{ if \(!live\) \{/);
        assert.match(extension, /if \(live && !editor\) \{ return; \}/);
        assert.match(extension, /\.filter\(e => doc\.getText\(new vscode\.Range\(doc\.positionAt\(e\.Start\), doc\.positionAt\(e\.End\)\)\) !== e\.NewText\);/);
        assert.match(extension, /const stops = mixUndoStops\(state\.dragOpen, live\);/);
        assert.match(extension, /\{ undoStopBefore: stops\.undoStopBefore, undoStopAfter: stops\.undoStopAfter \}\)\) \{ fail\('the file could not be written'\); return; \}\s*state\.dragOpen = stops\.dragOpen;/);
        assert.match(extension, /\} else if \(!live\) \{[^\n]*\n[^\n]*\n\s*state\.dragOpen = false;/);
        assert.match(extension, /if \(!live\) \{ void panel\.webview\.postMessage\(\{ type: 'mixEdited'/);
    });
});
