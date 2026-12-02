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

import { test } from 'node:test';
import * as assert from 'node:assert/strict';
import * as fs from 'node:fs';
import * as path from 'node:path';
import { extensionSource } from './extensionSource';

// The preview's header is in extension.ts's page, which needs a VS Code to run: its shape is read
// from the source (owner's request 2026-11-02: the metronome button as the Range button is).
const source = extensionSource();
const button = (id: string) => new RegExp(`<button id="${id}"[^]*?</button>`).exec(source)?.[0] ?? '';

test('the metronome button is an icon button as the Range button is, with no arrow', () => {
    assert.match(button('rangeBtn'), /class="toggle icon"/);
    assert.match(button('practiceBtn'), /class="toggle icon practice"/);
    assert.doesNotMatch(button('practiceBtn'), /caret/);
    assert.doesNotMatch(button('practiceBtn'), /▼|▾/);
    // (2026-11-30: drawn wider than tall — its faders lie sideways — at the icons' height)
    assert.match(button('practiceBtn'), /<svg class="wide" viewBox="0 0 20 16" fill="currentColor"/);
    assert.doesNotMatch(source, /svg\.caret/);
});

// The panel is a mixer first (owner's request 2026-11-27): its button draws three faders — three
// tracks, each with its knob at its own place — not the metronome it drew before. Since 2026-11-30
// they lie sideways, as the mixer's own faders do (owner's request).
test('the mixer button draws three faders, lying sideways', () => {
    const svg = /<svg[^]*?<\/svg>/.exec(button('practiceBtn'))?.[0] ?? '';
    const rects = [...svg.matchAll(/<rect x="([\d.]+)" y="([\d.]+)" width="([\d.]+)" height="([\d.]+)"/g)].map(m => m.slice(1).map(Number));
    assert.equal(rects.length, 6);
    assert.doesNotMatch(svg, /<path/);
    // three tracks wider than tall, three knobs at three places along them
    const tracks = rects.filter(([, , w, h]) => w > h * 4);
    assert.equal(tracks.length, 3);
    assert.equal(new Set(rects.filter(r => !tracks.includes(r)).map(([x]) => x)).size, 3);
});

// Rewind, Play, Stop and the first and last page drawn as the icons beside them, centred, not as text
// glyphs that stood small, off the middle and lower than the icon buttons (owner's requests 2026-11-27).
test('rewind, play, stop and the first and last page are icons, centred in a button as tall as the icons\'', () => {
    for (const id of ['rewindBtn', 'playBtn', 'stopBtn', 'firstPageBtn', 'lastPageBtn']) {
        assert.match(button(id), /class="drawn"[^>]*aria-label="[^"]+"/, id);
        assert.match(button(id), /<svg viewBox="0 0 16 16" fill="currentColor"/, id);
        assert.doesNotMatch(button(id), /⏮|⏭|▶|⏹/, id);
    }
    assert.match(source, /\.toolbar button\.drawn \{\s*display: inline-flex; align-items: center; justify-content: center;\s*height: 28px;/);
});

// The tempo it plays at stands over the Tempo key's metronome (owner's request 2026-12-01; it was on
// the bar and time's display), only while it is not 100 %, and following the tempo's fader while it
// is dragged.
test('it looks pressed while its menu is open; the practice tempo is over the Tempo key, not on it', () => {
    assert.doesNotMatch(button('practiceBtn'), /practiceSpeed/);
    assert.match(source, /button\.practice\[aria-expanded="true"\] \{\s*background: #d6e6f8/);
    assert.match(button('tempoBtn'), /<span id="tempoTag" class="tempo-tag" hidden><\/span><svg/);
    assert.match(source, /<span id="lengthInfo"[^>]*><\/span><\/span>/);
    assert.match(source, /tag\.hidden = percent === 100;/);
    assert.match(source, /showTempoTag\(Math\.round\(practice\.speed \* 100\)\);/);
    assert.match(source, /tempoSlider\.addEventListener\('input', \(\) => \{\s*document\.getElementById\('tempoValue'\)\.textContent = tempoSlider\.value \+ '%';\s*showTempoTag\(Number\(tempoSlider\.value\)\);/);
});

test('the three panels close alike: by the × and the button, not by a click beside them or a key', () => {
    for (const panel of ['rangePanel', 'tempoPanel', 'practicePanel']) {
        assert.doesNotMatch(source, new RegExp(`document\\.addEventListener\\('(?:click|keydown)'[^\\n]*${panel}\\.hidden`), panel);
    }
    assert.doesNotMatch(source, /practicePanel\.addEventListener\('click', \(e\) => e\.stopPropagation\(\)\)/);
    assert.match(source, /getElementById\('rangeClose'\)\.addEventListener\('click'/);
    assert.match(source, /getElementById\('tempoClose'\)\.addEventListener\('click', closeTempo\)/);
    assert.match(source, /getElementById\('practiceClose'\)\.addEventListener\('click', closePractice\)/);
});

// The header's order (owner's decision 2026-12-01): the most used first, related keys together — the
// score with its Export and Ask AI, playing and where it stands, the tempo and the mixer, the pages,
// then Range; five groups, a separator between two.
test('the header holds five groups in order: the score, playing, the tempo and mixer, the pages, Range', () => {
    const deck = /<div class="toolbar" id="deck">([^]*?)\n    <\/div>/.exec(source)?.[1] ?? '';
    const parts = deck.split(/<span class="sep"><\/span>/);
    assert.equal(parts.length, 5);
    const ids = (part: string) => [...part.matchAll(/<(?:button|select|input|span) (?:id="(\w+)"|class="(where)")/g)]
        .map(m => m[1] ?? m[2])
        .filter(id => !['voiceBadge', 'voiceBar', 'vstBadge', 'vstBar', 'tempoTag', 'barNow', 'barSlash', 'barLast', 'posInfo', 'posSlash', 'lengthInfo'].includes(id));
    assert.deepEqual(parts.map(ids), [
        ['renderSelect', 'exportBtn', 'aiTransformBtn'],
        ['rewindBtn', 'playBtn', 'pauseBtn', 'stopBtn', 'loopBtn', 'where'],
        ['tempoBtn', 'practiceBtn'],
        ['firstPageBtn', 'pageInput', 'pageCount', 'lastPageBtn'],
        ['rangeBtn'],
    ]);
    // (each part one group, the Score label with its select)
    for (const part of parts) assert.equal(part.split('<span class="group">').length, 2);
    assert.match(parts[0], /<label for="renderSelect">Score:<\/label>\s*<select id="renderSelect">/);
});

// The Tempo key (owner's decision 2026-12-01): an icon key as the mixer's is, lit as it is — while
// pressed (the tempo not 100%, Count-in or Metronome on) and while its panel is open.
test('the Tempo key is an icon key as the mixer key is, with the open panel\'s look', () => {
    assert.match(button('tempoBtn'), /class="toggle icon practice"/);
    assert.match(button('tempoBtn'), /<svg viewBox="0 0 16 16" fill="currentColor" aria-hidden="true">/);
    assert.doesNotMatch(button('tempoBtn'), /caret|▼|▾/);
});
