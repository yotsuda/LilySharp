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
import * as os from 'node:os';
import * as path from 'node:path';
import {
    DEFAULT_FONT_LEVEL_DB, FONT_GAIN_LIMIT_DB, FONT_LEVEL_VERSION, fontGainDb, fontLevelKey, gainOfDb, referenceLevel, referenceNotes,
} from '../src/fontLevelCore';
import { fontGainFor, measureFontLevel, useFontLevelCache } from '../src/fontLevel';
import { extensionSource } from './extensionSource';

/** The default font, where the Lily# Sound Font extension is installed on this machine. */
function defaultFont(): string | undefined {
    const root = path.join(os.homedir(), '.vscode', 'extensions');
    try {
        const dir = fs.readdirSync(root).filter(d => d.startsWith('yotsuda.lilysharp-soundfont-')).sort().pop();
        const file = dir && path.join(root, dir, 'soundfont', 'MuseScore_General.sf3');
        return file && fs.existsSync(file) ? file : undefined;
    } catch { return undefined; }
}

// Owner's decision 2026-12-01: the band as loud whichever sound font plays it (the voices sank
// some 10 dB under Timbres of Heaven), the default font as it was.
describe('a sound font\'s level', () => {
    const font = defaultFont();
    it('measures the default font where DEFAULT_FONT_LEVEL_DB says: its gain 0 dB', { skip: !font && 'the Lily# Sound Font extension is not installed here' }, async () => {
        const read = fs.readFileSync(font!);
        const level = await measureFontLevel(read.buffer.slice(read.byteOffset, read.byteOffset + read.byteLength) as ArrayBuffer);
        assert.ok(Math.abs(level - DEFAULT_FONT_LEVEL_DB) < 0.05, String(level));
        assert.equal(fontGainDb(level), 0);
    });

    it('leaves the default font as it is: 0 dB', () => {
        assert.equal(fontGainDb(DEFAULT_FONT_LEVEL_DB), 0);
        assert.equal(fontGainDb(DEFAULT_FONT_LEVEL_DB + 0.04), 0, 'a rounding away: still 0');
        assert.ok(Object.is(fontGainDb(DEFAULT_FONT_LEVEL_DB + 0.01), 0), 'not -0');
        assert.equal(gainOfDb(fontGainDb(DEFAULT_FONT_LEVEL_DB)), 1);
    });

    it('brings a hotter font down and a quieter one up, by the difference, to a tenth of a dB', () => {
        assert.equal(fontGainDb(DEFAULT_FONT_LEVEL_DB + 11.84), -11.8);
        assert.equal(fontGainDb(DEFAULT_FONT_LEVEL_DB - 3.06), 3.1);
        assert.ok(Math.abs(gainOfDb(-6) - 0.5012) < 1e-4);
    });

    it('moves a font at most 18 dB either way, and not at all one it could not measure', () => {
        assert.equal(FONT_GAIN_LIMIT_DB, 18);
        assert.equal(fontGainDb(DEFAULT_FONT_LEVEL_DB + 40), -18);
        assert.equal(fontGainDb(DEFAULT_FONT_LEVEL_DB - 40), 18);
        assert.equal(fontGainDb(-Infinity), 0, 'a font that plays none of the reference');
        assert.equal(fontGainDb(NaN), 0);
    });

    it('keeps a gain under the file as it is on the disk and the reference\'s version', () => {
        const key = fontLevelKey('C:/fonts/a.sf2', 1000, 1764000000123.4);
        assert.equal(key, `${FONT_LEVEL_VERSION}|C:/fonts/a.sf2|1000|1764000000123`);
        assert.notEqual(fontLevelKey('C:/fonts/a.sf2', 1001, 1764000000123), key, 'another size');
        assert.notEqual(fontLevelKey('C:/fonts/a.sf2', 1000, 1764000000999), key, 'another time');
        assert.notEqual(fontLevelKey('C:/fonts/b.sf2', 1000, 1764000000123), key, 'another file');
    });

    it('plays a few sounds of a band, each a second alone at velocity 90 in the middle register', () => {
        const notes = referenceNotes();
        assert.deepEqual([...new Set(notes.filter(n => n.C !== 9).map(n => n.G))], [0, 4, 48, 24, 33]);
        assert.ok(notes.some(n => n.C === 9), 'the kit');
        assert.ok(notes.every(n => n.V === 90 && n.P >= 36 && n.P <= 67));
        // (each passage three seconds after the one before, so its reverb has died)
        assert.deepEqual([...new Set(notes.filter(n => n.P !== 42 && n.P !== 38 && n.P !== 43).map(n => n.T))], [0.5, 3.5, 6.5, 9.5, 12.5, 15.5]);
    });

    it('measures the passages, averaged in dB; a silent one leaves the font unmeasured', () => {
        const rate = 1000, length = 20 * rate;
        const left = new Float32Array(length), right = new Float32Array(length);
        left.fill(0.1); right.fill(0.1);
        assert.ok(Math.abs(referenceLevel(left, right, rate) - -20) < 1e-4);
        // passage 2 at 0.01 (-40 dB), the others at -20: (5 × -20 + -40) / 6
        for (let k = Math.round(6.5 * rate); k < Math.round(7.5 * rate); k++) { left[k] = 0.01; right[k] = 0.01; }
        assert.ok(Math.abs(referenceLevel(left, right, rate) - (5 * -20 + -40) / 6) < 1e-4);
        left.fill(0, Math.round(9.5 * rate), Math.round(10.5 * rate));
        right.fill(0, Math.round(9.5 * rate), Math.round(10.5 * rate));
        assert.equal(referenceLevel(left, right, rate), -Infinity);
    });

    it('takes a kept gain for a file and does not measure it again; a file not there is 0 dB', async () => {
        const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'lys-fontlevel-'));
        try { await keptGainIn(dir); } finally { fs.rmSync(dir, { recursive: true, force: true }); }
    });

    async function keptGainIn(dir: string) {
        const font = path.join(dir, 'font.sf2');
        fs.writeFileSync(font, 'not a font');      // (measured, it would fail: a kept gain is never measured)
        const stat = fs.statSync(font);
        const cache = path.join(dir, 'font-levels.json');
        fs.writeFileSync(cache, JSON.stringify({ [fontLevelKey(path.resolve(font), stat.size, stat.mtimeMs)]: -7.5 }));
        useFontLevelCache(cache);
        assert.equal(await fontGainFor(font), -7.5);
        assert.equal(await fontGainFor(path.join(dir, 'missing.sf2')), 0);
        // …and a file that is no font, not kept: 0 dB, the sound left as it is.
        const other = path.join(dir, 'other.sf2');
        fs.writeFileSync(other, 'not a font either');
        assert.equal(await fontGainFor(other), 0);
    }

    it('is the band\'s alone: the preview\'s synth, the exports\' and lysc\'s render, before the voices', () => {
        const ext = extensionSource();
        // (the extension tells the page the font's gain at each load and at a new font)
        assert.match(ext, /type: 'synthLevel', gain: gainOfDb\(db\)/);
        assert.match(ext, /case 'synthLevel':/);
        const synth = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'webview', 'previewSynth.ts'), 'utf8');
        assert.match(synth, /setLevel\(gain: number\): void \{/);
        const render = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'audioRender.ts'), 'utf8');
        assert.match(render, /const bandGain = gainOfDb\(await fontGainFor\(bankPath, buffer\)\);/);
        // (the band scaled before the voices are mixed in)
        assert.ok(render.indexOf('scaleBand(left, right, bandGain)') < render.indexOf('mixIn(left, right, decodeWav('));
    });
});
