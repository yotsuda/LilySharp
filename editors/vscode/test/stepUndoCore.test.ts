// A held step key is one undo step (owner's request 2026-12-04): stepUndoCore.ts.
import { describe, it } from 'node:test';
import * as assert from 'node:assert/strict';
import { HELD_GAP_MS, opensUndoStep } from '../src/stepUndoCore';

describe('a held step key, one undo step', () => {
    const last = { uri: 'file:///a.lys', version: 7, pressedAt: 1000 };

    it('the first step opens one; a repeat of a held key carries on it', () => {
        assert.equal(opensUndoStep(undefined, last.uri, 7, 1000), true);
        assert.equal(opensUndoStep(last, last.uri, 7, 1033), false);
        assert.equal(opensUndoStep(last, last.uri, 7, 1000 + 500), false, 'the keyboard\'s first wait before it repeats');
    });

    it('a press after the key was let go, another file, or a text changed between: one of its own', () => {
        assert.equal(opensUndoStep(last, last.uri, 7, 1000 + HELD_GAP_MS + 1), true);
        assert.equal(opensUndoStep(last, 'file:///b.lys', 7, 1033), true);
        assert.equal(opensUndoStep(last, last.uri, 8, 1033), true, 'typed or undone since');
    });
});
