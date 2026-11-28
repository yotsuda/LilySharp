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
import { PlaybackNote } from '../src/webview/playbackCore';
import { LyscRequest, audioJobsOf, requestProblem } from '../src/lyscRenderCore';

const note = (t: number, n: number, extra: Partial<PlaybackNote> = {}): PlaybackNote =>
    ({ T: t, D: 0.5, P: 60 + n, V: 90, S: 10 * t, O: 0, I: 0, C: n, G: 0, N: n, ...extra });

/** What lysc sends (LilySharp.Core.Audio.NodeRender.RequestJson): two parts, a mix, two voices. */
const request = (): LyscRequest => ({
    SoundFont: 'font.sf3',
    Format: 'wav',
    Jobs: [{
        OutputPath: 'out.wav',
        Notes: [note(0, 0), note(0, 1), note(1, 0), note(1, 2)],
        Parts: ['lead', 'pad', 'bass'],
        Mix: {
            Names: [], Lines: [
                { Kind: 'part', Name: 'lead', Track: 'lead', Volume: -6, Gain: 0.5, Pan: -1 },
                { Kind: 'part', Name: 'pad', Track: 'pad', Volume: -60, Gain: 0 },
                { Kind: 'voice', Name: 'lead', Track: 'lead', Pan: 0.4 },
                { Kind: 'voice', Name: 'pad', Track: 'pad', Gain: 0 },
            ],
        },
        Voices: [{ Wav: 'lead.wav', At: -0.3, Key: 'lead' }, { Wav: 'pad.wav', At: -0.3, Key: 'pad' }, { Wav: 'bass.wav', At: 0.2, Key: 'bass#2' }],
    }],
});

describe('what lysc wav asks of the editor\'s renderer', () => {
    it('plays each job\'s notes under its mix, as the editor\'s export does with no preview open', () => {
        const [job] = audioJobsOf(request());
        assert.equal(job.OutputPath, 'out.wav');
        // lead: its volume and place on its notes; pad: silent, its notes out; bass: as written.
        const byTrack = (n: number) => job.Notes.filter(x => x.N === n);
        assert.deepEqual(byTrack(0).map(x => [x.T, x.A, x.X]), [[0, 0.5, -1], [1, 0.5, -1]]);
        assert.deepEqual(byTrack(1), []);
        assert.deepEqual(byTrack(2).map(x => [x.T, x.A ?? 1, x.X ?? 0]), [[1, 1, 0]]);
    });

    it('places each voice by its line of the mix, and leaves out a voice the mix silences', () => {
        const [job] = audioJobsOf(request());
        assert.deepEqual(job.Voices, [
            { wav: 'lead.wav', at: -0.3, duration: 0, gain: 1, pan: 0.4, name: 'lead' },
            { wav: 'bass.wav', at: 0.2, duration: 0, gain: 1, pan: 0, name: 'bass#2' },
        ]);
    });

    it('renders a job with no mix and no voices as written', () => {
        const plain = request();
        plain.Jobs[0].Mix = null;
        plain.Jobs[0].Voices = null;
        const [job] = audioJobsOf(plain);
        assert.equal(job.Notes.length, 4);
        assert.ok(job.Notes.every(x => (x.A ?? 1) === 1 && (x.X ?? 0) === 0));
        assert.deepEqual(job.Voices, []);
    });

    it('says what is wrong with a request it cannot render', () => {
        assert.equal(requestProblem(request()), null);
        assert.match(requestProblem(null) ?? '', /not a JSON object/);
        assert.match(requestProblem({ Jobs: [] }) ?? '', /SoundFont/);
        assert.match(requestProblem({ SoundFont: 'a.sf2', Format: 'ogg', Jobs: [] }) ?? '', /ogg/);
        assert.match(requestProblem({ SoundFont: 'a.sf2' }) ?? '', /no Jobs/);
        assert.match(requestProblem({ SoundFont: 'a.sf2', Jobs: [{ OutputPath: '', Notes: [] }] }) ?? '', /OutputPath/);
    });
});
