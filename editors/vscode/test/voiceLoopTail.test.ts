import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';

const page = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'previewHtml.ts'), 'utf8');

// A loop's round, or the A-B bars, cut the voice before it ends: the next syllable's consonant, sung before its beat,
// came before the next round's first syllable (owner's report 2026-11-29: bars 1-3 looped, レ sung as セ).
describe('a stretch of the voice cut before it ends', () => {
    it('ends VOICE_TAIL_S early (at most a quarter of it), faded in 20 ms', () => {
        assert.match(page, /const VOICE_TAIL_S = 0\.12;/);
        assert.match(page, /const cut = cue\.duration !== undefined && cue\.offset \+ cue\.duration < v\.buffer\.duration - 0\.01;\s*const duration = cut \? Math\.max\(0\.02, cue\.duration - Math\.min\(VOICE_TAIL_S, cue\.duration \* 0\.25\)\) : cue\.duration;/);
        assert.match(page, /fade\.gain\.setValueAtTime\(1, Math\.max\(when \+ cue\.at, end - 0\.02\)\);\s*fade\.gain\.linearRampToValueAtTime\(0, end\);/);
        assert.match(page, /else \{ src\.start\(when \+ cue\.at, cue\.offset, duration\); \}/);
    });
});
