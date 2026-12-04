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
import * as fs from 'fs';
import * as path from 'path';
import { lrcTimeline, practiceChangesTime } from '../src/lrcCore';
import { PracticeState } from '../src/webview/playbackCore';

// A timed lyrics file (owner's request 2026-12-03): where the score's seconds fall in the file.
const menu = (speed: number, countIn = false) => ({ speed, muted: [], click: false, countIn }) as PracticeState;
const beats = [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5, 4].map(T => ({ T, A: T % 2 === 0 }));

describe('an LRC\'s seconds', () => {
    it('are the score\'s own with nothing to move them', () => {
        assert.equal(lrcTimeline(null, undefined, null, false), null);
        assert.equal(lrcTimeline(null, menu(0.5), beats, false), null);     // the score's tempo asked for
    });

    it('follow the preview\'s speed and count-in, where asked', () => {
        assert.deepEqual(lrcTimeline(null, menu(0.5), beats, true), [[0, 0], [1, 2]]);
        // (a count-in is a bar before the music: 2 s at the written tempo)
        assert.deepEqual(lrcTimeline(null, menu(1, true), beats, true), [[0, 2], [1, 3]]);
    });

    it('are the recording\'s on a chart played on its bars', () => {
        const warp = { score: [[0, 2], [2, 4]] as [number, number][], audio: [[1, 3], [3, 6]] as [number, number][] };
        assert.deepEqual(lrcTimeline(warp, menu(1), beats, false), [[0, 1], [2, 3], [4, 6]]);
        assert.deepEqual(lrcTimeline(warp, menu(0.5), beats, true), [[0, 2], [2, 6], [4, 12]]);
    });

    it('ask which tempo only where the preview changes the time', () => {
        assert.equal(practiceChangesTime(undefined), false);
        assert.equal(practiceChangesTime(menu(1)), false);
        assert.equal(practiceChangesTime(menu(0.8)), true);
        assert.equal(practiceChangesTime(menu(1, true)), true);
        const source = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'exportPreview.ts'), 'utf8');
        assert.match(source, /'LRC lyrics \(timed, for music players\)': \['lrc'\]/);
        // (a known format by its name alone; one few know with what it is for)
        assert.match(source, /'PDF document': \['pdf'\]/);
        assert.match(source, /'MusicXML file': \['xml', 'musicxml'\]/);
        assert.match(source, /'VOCALOID sequence \(for Piapro Studio\)': \['vsqx'\]/);
        assert.match(source, /if \(practiceChangesTime\(practice\)\) \{/);
        // (the dialog's types by use, the most used first in each, MusicXML beside LilyPond: owner's decision the same day)
        const types = [...(/filters: \{([\s\S]*?)\n\s*\}/.exec(source)?.[1] ?? '').matchAll(/\['(\w+)'/g)].map(m => m[1]);
        assert.deepEqual(types, ['pdf', 'png', 'svg', 'mp3', 'wav', 'mp4', 'lrc', 'vsqx', 'mid', 'xml', 'ly']);
        // (the lines alone: a lyrics card — owner's decision the same day)
        assert.match(source, /lrcWords: words\.Key, lrcTimeline: lrcTimeline\(warp, practice, beats, practised\)/);
    });
});
