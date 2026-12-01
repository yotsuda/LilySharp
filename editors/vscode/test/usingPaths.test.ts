// A `using`'s path, as the link on it covers it (src/usingPaths.ts; owner's request 2026-12-01: Ctrl+click shows the
// file in the file explorer).
import { test } from 'node:test';
import * as assert from 'node:assert/strict';
import { usingPaths } from '../src/usingPaths';

test('each using at a line\'s start: the path inside its quotes', () => {
    const text = 'using "maps/halion-sonic"\n  using "chords"   // shapes\ntitle "using \\"x\\""\n// using "commented"\nusing ""\n';
    const found = usingPaths(text);
    assert.deepEqual(found.map(u => u.path), ['maps/halion-sonic', 'chords', '']);
    for (const u of found) { assert.equal(text.slice(u.start, u.end), u.path); }
});
