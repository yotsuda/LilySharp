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
import { recordingHeard, wav16 } from '../src/linkRecording';
import { PracticeState, RecordingAlong } from '../src/webview/playbackCore';

// Owner's report 2026-12-03: a chart with a recording, Suonatore playing it — the recording turned on in the mixer was not
// heard, and the notes were on the score's tempo where the preview puts them on the recording's bars. The owner's decision:
// "Suonatore plays to the recording".

const bars: [number, number][] = [[0, 0.5], [4, 3.7], [8, 6.9]];
const rec = (over: Partial<RecordingAlong> = {}): RecordingAlong => ({ bars: [], sound: { octave: 0 }, level: 1, barsQ: bars, renderKey: 'k1', ...over });
const menu = (recording: RecordingAlong | null, over: Partial<PracticeState> = {}): PracticeState =>
    ({ speed: 1, muted: [], click: false, countIn: false, recording, ...over });

describe('the recording, for a player with no mixer of its own', () => {
    it('gives the bars that time the notes, and the recording heard at its fader', () => {
        const r = recordingHeard(menu(rec()), null)!;
        assert.deepEqual(r.Bars, [{ Q: 0, T: 0.5 }, { Q: 4, T: 3.7 }, { Q: 8, T: 6.9 }]);
        assert.equal(r.On, true);
        assert.equal(r.Gain, 1);
        assert.equal(r.renderKey, 'k1');
        // (its fader and place, the mix's audio row)
        const quiet = recordingHeard(menu(rec()), { recording: { gain: 0.5, pan: -0.5 } })!;
        assert.equal(quiet.Gain, 0.5);
        assert.ok(Math.abs(quiet.Volume! + 6.0206) < 1e-3);
        assert.equal(quiet.Pan, -0.5);
    });

    it('still times the music when the recording is off or silent — it is a mute — but asks for no copy of it', () => {
        for (const r of [recordingHeard(menu(rec({ level: 0, renderKey: null })), null)!, recordingHeard(menu(rec({ silent: true })), null)!]) {
            assert.equal(r.On, false);
            assert.equal(r.renderKey, null);
            assert.equal(r.Bars.length, 3);
        }
    });

    it('says nothing where the music is on the score\'s own tempo', () => {
        assert.equal(recordingHeard(menu(null), null), undefined);
        assert.equal(recordingHeard(menu(rec({ barsQ: null })), null), undefined);
        assert.equal(recordingHeard(undefined, null), undefined);
    });

    it('writes its copy as a 16-bit stereo WAV', () => {
        const w = wav16(new Float32Array([0, 1, -1]), new Float32Array([0.5, 2, -2]), 48000);
        const v = new DataView(w.buffer);
        assert.equal(String.fromCharCode(...w.slice(0, 4)), 'RIFF');
        assert.equal(v.getUint16(22, true), 2);
        assert.equal(v.getUint32(24, true), 48000);
        assert.equal(v.getUint16(34, true), 16);
        assert.equal(v.getUint32(40, true), 12);
        assert.deepEqual([v.getInt16(44, true), v.getInt16(46, true), v.getInt16(48, true), v.getInt16(50, true), v.getInt16(52, true)], [0, 16384, 32767, 32767, -32767]);
    });

    it('is the link\'s own call, the page saying the bars in quarter notes and when the copy is to be made again', () => {
        const src = (f: string) => fs.readFileSync(path.join(__dirname, '..', '..', 'src', f), 'utf8');
        assert.match(src('link.ts'), /recording\(lys: vscode\.Uri, options\?: LinkSongOptions\): Promise<LinkRecording \| undefined>;/);
        assert.match(src('extension.ts'), /renderRecording: lys => \{ const panel = previewPanels\.get\(lys\.toString\(\)\); return panel \? recordingRenderOf\(panel, 1\)/);
        const page = src('previewHtml.ts');
        assert.match(page, /barsQ: recBarsQ\(\), renderKey: along \? JSON\.stringify\(\{ sound: recSound\(\), parts: recPartMix\(\), pans: recPartPans \}\) : null/);
        assert.match(page, /const out = w\.score\.map\(\(s, i\) => \[at\(s\[0\]\), w\.rec\[i\]\[0\]\]\);/);
    });
});
