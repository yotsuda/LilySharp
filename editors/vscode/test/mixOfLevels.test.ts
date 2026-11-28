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
import { MixLevels, mixLevels, mixOfLevels } from '../src/webview/playbackCore';

// With no mix heard the mixer's strips are the page's own (PracticeState.mixNow; owner's decision
// 2026-11-28): an export of the score shown sounds with them, handed to the renderer in the shape
// the server answers a mix in.
describe('the strips of no mix, as a mix an export reads', () => {
    it('come back from mixLevels as they went in', () => {
        const strips: MixLevels = {
            parts: { bass: { gain: 0.5, pan: -0.2 }, 'harmony (chords)': { pan: 1 } },
            voices: { melody: { gain: 0.25 } },
            recording: { gain: 2 },
            master: { pan: 0.1 },
        };
        assert.deepEqual(mixLevels(mixOfLevels(strips)), strips);
    });

    it('name no mix, and leave out a line nothing was moved on', () => {
        const mix = mixOfLevels({ parts: { bass: {}, melody: { gain: 0 } }, master: {} });
        assert.equal(mix.Name, null);
        assert.deepEqual(mix.Lines, [{ Kind: 'part', Track: 'melody', Gain: 0, Pan: null }]);
        assert.deepEqual(mixOfLevels(null).Lines, []);
        assert.equal(mixLevels(mixOfLevels({})), null);
    });
});
