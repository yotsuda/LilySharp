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
import { masterBus, scoreBus } from '../src/webview/masterBus';
import { panGains } from '../src/webview/playbackCore';

// A context that only records what is connected to what, and the gains' targets.
class FakeNode {
    readonly to: FakeNode[] = [];
    readonly gain = { value: 1, target: 1, setTargetAtTime: (v: number) => { this.gain.target = v; } };
    channelCount = 2; channelCountMode = ''; channelInterpretation = '';
    constructor(readonly kind: string) { }
    connect(n: FakeNode): FakeNode { this.to.push(n); return n; }
}
function fakeContext() {
    return {
        currentTime: 0,
        destination: new FakeNode('destination'),
        createGain: () => new FakeNode('gain'),
        createChannelSplitter: () => new FakeNode('split'),
        createChannelMerger: () => new FakeNode('merge'),
    };
}
/** Every node reachable from `n`. */
function reach(n: FakeNode, seen = new Set<FakeNode>()): Set<FakeNode> {
    if (seen.has(n)) { return seen; }
    seen.add(n);
    for (const m of n.to) { reach(m, seen); }
    return seen;
}

// Owner's decision 2026-12-01: the mix's `score` row — the score's sound set as one, its volume
// and its place (the mixer's Score fader and knob).
describe('the score\'s bus', () => {
    it('is one a context, and goes on to the master', () => {
        const ctx = fakeContext() as unknown as BaseAudioContext;
        const bus = scoreBus(ctx);
        assert.equal(scoreBus(ctx), bus);
        assert.ok(reach(bus.input as unknown as FakeNode).has(masterBus(ctx).input as unknown as FakeNode));
    });

    it('sets its volume, and scales the two channels by the synth\'s law: a balance, untouched in the middle', () => {
        const ctx = fakeContext() as unknown as BaseAudioContext;
        const bus = scoreBus(ctx);
        // (its own: the volume → the stage's input → split → left, right — the master's beyond it has more)
        const volume = bus.input as unknown as FakeNode;
        const split = volume.to[0].to.find(n => n.kind === 'split')!;
        const gains = split.to.filter(n => n.kind === 'gain');
        assert.equal(gains.length, 2);
        bus.set(0.5, -0.6);
        assert.equal(volume.gain.target, 0.5);
        assert.deepEqual(gains.map(g => g.gain.target), panGains(-0.6));
        bus.set(1, 0);
        assert.equal(volume.gain.target, 1);
        assert.deepEqual(gains.map(g => g.gain.target), [1, 1]);
    });

    it('carries the synth and the voices, not the recording', () => {
        const src = (f: string) => fs.readFileSync(path.join(__dirname, '..', '..', 'src', f), 'utf8');
        assert.match(src('webview/previewSynth.ts'), /limiter\.connect\(scoreBus\(ctx\)\.input\);/);
        assert.match(src('webview/recordingPlayer.ts'), /panStage\(ctx, masterBus\(ctx\)\.input\)/);
        assert.match(src('plainTones.ts'), /window\.LysSynth\.scoreBus\(ctx\)\.input/);
    });

    // …and an export the same: the score's row on the notes and the voices, the recording mixed in
    // after it; the server's Mix (or the strips of no mix) says it, and no master is written.
    it('is the exports\' too: on the score\'s sound, before the recording', () => {
        const src = (f: string) => fs.readFileSync(path.join(__dirname, '..', '..', 'src', f), 'utf8');
        const render = src('audioRender.ts');
        assert.match(render, /for \(const voice of job\.Voices \?\? \[\]\) \{[\s\S]*?\}\s*[\s\S]{0,200}const score = mixLevels\(job\.Mix\)\?\.score;\s*setFile\(left, right, mixGain\(score\), mixPan\(score\)\);\s*[\s\S]{0,200}if \(job\.Recording\) \{\s*\[left, right\] = mixInStereo\(/);
        assert.doesNotMatch(render, /master|ScorePan/);
        assert.match(src('videoExport.ts'), /Recording: job\.Recording, Mix: job\.Mix \}\]/);
        assert.doesNotMatch(src('exportPreview.ts'), /scorePan|ScorePan/);
    });
});
