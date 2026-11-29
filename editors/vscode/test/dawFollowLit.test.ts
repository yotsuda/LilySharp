import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';

const page = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'previewHtml.ts'), 'utf8');

// Following the DAW, the parts this page's mixer turns off light nowhere, as when the page plays
// itself (owner's decision 2026-11-29): one rule for which notes light.
describe('the notes the DAW\'s place lights', () => {
    it('are the page\'s own list: the parts turned off kept, marked Z, at the score\'s pace', () => {
        assert.match(page, /function dawNotes\(\) \{[\s\S]*?practiceNotes\(rawNotes, rawParts, rawBeats, Object\.assign\(\{\}, eff\(\), \{ speed: 1, click: false, mix: rawMix \}\), rawExtra, true, false\)/);
        assert.doesNotMatch(page, /followAlong\(rawNotes, 0, dawClock/);
    });
    it('change at once when a part is turned on or off', () => {
        assert.match(page, /function postPracticeState\(\) \{[\s\S]{0,900}if \(dawFollow && rawNotes\) followAlong\(dawNotes\(\), 0, dawClock, true\);/);
    });
    it('start at the DAW\'s first word with the notes in hand, the ones asked for taking their place', () => {
        // (owner's report 2026-11-29: Cubase from the start, a sung score — the first bar went unlit while the
        // follow waited for the notes it asked for)
        assert.match(page, /if \(!dawFollow\) \{[\s\S]{0,700}if \(rawNotes && rawBeats && rawBeats\.length >= 2 && typeof rawBeats\[0\]\.Q === 'number'\) dawFollowStart\(\);\s*pendingDawFollow = true;\s*requestPlay\(\);/);
    });
    it('are lit by a worker\'s tick too, which a busy extension host or a page behind another window does not stop', () => {
        assert.match(page, /playheadTimer = setInterval\(tick, 50\);\s*workerTicks\(true\);/);
        assert.match(page, /followTick = null;\s*workerTicks\(false\);/);
        assert.match(page, /tickWorker\.onmessage = \(\) => \{ if \(followTick\) followTick\(\); \};/);
        assert.match(page, /var tickWorker = null;/);
    });
});
