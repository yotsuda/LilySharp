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
import * as vm from 'node:vm';
import { extensionSource } from './extensionSource';

// Owner's request 2026-11-28: a fader is heard while it is dragged, at no cost — the level goes to
// what sounds (the synth's lines, the voices' gains) and nothing is planned again. The preview's
// page script (a template literal).
describe('a fader dragged while the preview plays', () => {
    const extension = extensionSource();
    const cut = (head: string) => {
        const at = extension.indexOf(head);
        assert.ok(at >= 0, head);
        let depth = 0;
        for (let i = extension.indexOf('{', at + head.length - 1); i < extension.length; i++) {
            if (extension[i] === '{') depth++;
            else if (extension[i] === '}' && --depth === 0) return extension.slice(at, i + 1);
        }
        throw new Error(head);
    };

    function page(lined = true) {
        const told: string[] = [];
        const voiceGain = { cancelled: 0, target: -1, gain: {
            cancelScheduledValues() { voiceGain.cancelled++; },
            setTargetAtTime(v: number) { voiceGain.target = v; },
        } };
        const replanned: number[] = [];
        const frames: (() => void)[] = [];
        const practice = { speed: 1, levels: {} as Record<string, number>, voiceLevels: {} as Record<string, number> };
        const context = vm.createContext({
            Math, Object, practice,
            rawParts: ['melody', 'bass', 'drums'],
            audioCtx: { currentTime: 5 },
            voiceGains: new Map([['melody', [voiceGain]]]),
            sfPlayer: { lined, setLevel: (track: number, level: number) => { told.push(track + ' ' + level); return lined; } },
            levelIn: (levels: Record<string, number> | undefined, name: string) => (levels && typeof levels[name] === 'number') ? levels[name] : 1,
            playing: true,
            showPractice: () => { /* the menu's look */ },
            practiceChanged: (speed: number) => { replanned.push(speed); },
            requestAnimationFrame: (f: () => void) => { frames.push(f); },
        });
        new vm.Script([
            'var liveLevelsDue = false; var plannedSilent = "";',
            'function eff() { return practice; }', 'function playingNow() { return playing; }',
            cut('function liveLevels()'), cut('function applyLevels()'), cut('function silentLines(e)'), cut('function levelsChanged()'),
        ].join('\n')).runInContext(context);
        const run = (code: string) => new vm.Script(code).runInContext(context);
        return { practice, told, voiceGain, replanned, frames, run, context };
    }

    it('gives the line its level once a frame, and only the line that moved', () => {
        const { practice, told, frames, run } = page();
        practice.levels.bass = 0.5;
        run('liveLevels(); liveLevels(); liveLevels();');
        assert.equal(frames.length, 1, 'three steps of a drag in one frame are one frame\'s work');
        frames.shift()!();
        assert.deepEqual(told, ['0 1', '1 0.5', '2 1'], 'the playback\'s first telling says every line');
        practice.levels.bass = 0.4;
        run('liveLevels()');
        frames.shift()!();
        assert.deepEqual(told.slice(3), ['1 0.4'], 'then the one that moved');
        run('liveLevels()');
        frames.shift()!();
        assert.equal(told.length, 4, 'and nothing when none did');
    });

    it('gives a voice singing its level, at most 1', () => {
        const { practice, voiceGain, frames, run } = page();
        practice.voiceLevels.melody = 0.3;
        run('liveLevels()');
        frames.shift()!();
        assert.equal(voiceGain.target, 0.3);
        practice.voiceLevels.melody = 1.6;
        run('liveLevels()');
        frames.shift()!();
        assert.equal(voiceGain.target, 1);
    });

    it('does nothing once the playback has stopped', () => {
        const { told, frames, run, context } = page();
        run('liveLevels()');
        context.playing = false;
        frames.shift()!();
        assert.deepEqual(told, []);
    });

    it('let go, plans nothing again where the lines sound', () => {
        const { practice, told, replanned, run } = page();
        practice.levels.bass = 0.5;
        run('levelsChanged()');
        assert.deepEqual(replanned, []);
        assert.ok(told.includes('1 0.5'));
    });

    it('let go at 0, or back from it, plans the list again: a silent part\'s notes are not in it', () => {
        const { practice, replanned, run } = page();
        practice.levels.bass = 0;
        run('levelsChanged()');
        assert.deepEqual(replanned, [1]);
        // …planned with the bass silent (practiced sets plannedSilent); the fader comes back up.
        run('plannedSilent = silentLines(eff())');
        practice.levels.bass = 0.2;
        run('levelsChanged()');
        assert.deepEqual(replanned, [1, 1]);
        // A voice at 0 leaves its part to the instrument: planned again too.
        run('plannedSilent = silentLines(eff())');
        practice.voiceLevels.melody = 0;
        run('levelsChanged()');
        assert.deepEqual(replanned, [1, 1, 1]);
    });

    it('let go, plans the list again where there are no lines (a MIDI port, the plain tones)', () => {
        const { practice, told, replanned, run } = page(false);
        practice.levels.bass = 0.5;
        run('levelsChanged()');
        assert.deepEqual(replanned, [1]);
        assert.deepEqual(told, []);
    });

    it('is what the faders call: the level while dragged, the plan\'s question when let go', () => {
        assert.match(extension, /fader\.addEventListener\('input', \(\) => \{\s*const v = Number\(fader\.value\);\s*if \(v === 100\) \{ delete levels\[levelKey\]; \} else \{ levels\[levelKey\] = v \/ 100; \}\s*sayLevel\(\);\s*liveLevels\(\);/);
        assert.match(extension, /sayLevel\(\);\s*levelsChanged\(\);/);
        assert.match(extension, /scoreLevel = Math\.min\(FADER_MAX, Math\.max\(0, Number\(scoreLevelSlider\.value\) \/ 100\)\);\s*liveLevels\(\);/);
        assert.match(extension, /if \(recPlayer\) recPlayer\.setLevel\(Math\.min\(FADER_MAX, Math\.max\(0, Number\(recLevelSlider\.value\) \/ 100\)\)\);/);
        // A playback is told the menu's levels as it starts (a list planned before a fader was let go).
        assert.match(extension, /sfPlayer = sf\.play\(played, offset, t0\);[\s\S]{0,300}applyLevels\(\);/);
        assert.match(extension, /plannedSilent = silentLines\(eff\(\)\);/);
    });
});
