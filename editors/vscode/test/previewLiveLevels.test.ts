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

    function page(lined = true, mix: unknown = null) {
        const told: string[] = [];
        const placed: string[] = [];
        const master: number[][] = [];
        const rec = { level: -1, pan: 0, setLevel(v: number) { rec.level = v; }, setPan(v: number) { rec.pan = v; } };
        const voicePlace = { pan: 0, set(v: number) { voicePlace.pan = v; } };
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
            sfPlayer: { lined, setLevel: (track: number, level: number) => { told.push(track + ' ' + level); return lined; },
                setPlace: (track: number, pan: number) => { placed.push(track + ' ' + pan); return lined; } },
            rawMix: mix, isFinite,
            voicePlaces: new Map([['melody', [voicePlace]]]),
            recPlayer: rec, recLevel: () => 0.5,
            window: { LysSynth: { masterBus: () => ({ set: (gain: number, pan: number) => { master.push([gain, pan]); } }) } },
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
            cut('function mixGainOf(line)'), cut('function mixPanOf(line)'), cut('function partMix(name)'), cut('function voiceMixOf(key)'),
            cut('function partLevel(e, name)'), cut('function voiceLevel(e, key)'), cut('function recHeard(fader)'),
            cut('function tellMix()'), cut('function takeMix(mix)'),
        ].join('\n')).runInContext(context);
        const run = (code: string) => new vm.Script(code).runInContext(context);
        return { practice, told, placed, master, rec, voicePlace, voiceGain, replanned, frames, run, context };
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
        assert.match(extension, /if \(recPlayer\) recPlayer\.setLevel\(recHeard\(Math\.min\(FADER_MAX, Math\.max\(0, Number\(recLevelSlider\.value\) \/ 100\)\)\)\);/);
        // A playback is told the menu's levels as it starts (a list planned before a fader was let go).
        assert.match(extension, /sfPlayer = sf\.play\(played, offset, t0\);[\s\S]{0,300}applyLevels\(\);/);
        assert.match(extension, /plannedSilent = silentLines\(eff\(\)\);/);
    });
});

// docs/mix-engine-design.md §4, stage 3 step 2: the file's mix sounds UNDER the faders — a line at
// its fader times its mix gain, at the mix's place — and reaches what plays when it is read again.
describe('the file\'s mix under the preview\'s faders', () => {
    const mix = {
        parts: { bass: { gain: 0.5, pan: -0.2 }, drums: { pan: 1 } },
        voices: { melody: { gain: 0.5, pan: 0.3 } },
        recording: { gain: 2, pan: -1 },
        master: { gain: 0.25, pan: 0.1 },
    };
    const live = (lined: boolean, m: unknown) => {
        // (the first describe's page, with a mix: its helpers are that describe's, so built here again)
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
        const told: string[] = [], placed: string[] = [], master: number[][] = [], replanned: number[] = [];
        const rec = { level: -1, pan: 0, setLevel(v: number) { rec.level = v; }, setPan(v: number) { rec.pan = v; } };
        const voicePlace = { pan: 0, set(v: number) { voicePlace.pan = v; } };
        const voiceGain = { target: -1, gain: { cancelScheduledValues() { /* */ }, setTargetAtTime(v: number) { voiceGain.target = v; } } };
        const practice = { speed: 1, levels: {} as Record<string, number>, voiceLevels: {} as Record<string, number> };
        const context = vm.createContext({
            Math, Object, Set, isFinite, practice, rawMix: m,
            rawParts: ['melody', 'bass', 'drums'],
            audioCtx: { currentTime: 5 },
            voiceGains: new Map([['melody', [voiceGain]]]), voicePlaces: new Map([['melody', [voicePlace]]]),
            sfPlayer: { lined, setLevel: (t: number, v: number) => { told.push(t + ' ' + v); }, setPlace: (t: number, v: number) => { placed.push(t + ' ' + v); } },
            recPlayer: rec, recLevel: () => 0.5,
            window: { LysSynth: { masterBus: () => ({ set: (g: number, p: number) => { master.push([g, p]); } }) } },
            levelIn: (levels: Record<string, number> | undefined, name: string) => (levels && typeof levels[name] === 'number') ? levels[name] : 1,
            playing: true, showPractice: () => { /* */ }, practiceChanged: (s: number) => { replanned.push(s); },
        });
        new vm.Script([
            'var plannedSilent = "";', 'function eff() { return practice; }', 'function playingNow() { return playing; }',
            cut('function applyLevels()'), cut('function silentLines(e)'), cut('function levelsChanged()'),
            cut('function mixGainOf(line)'), cut('function mixPanOf(line)'), cut('function partMix(name)'), cut('function voiceMixOf(key)'),
            cut('function partLevel(e, name)'), cut('function voiceLevel(e, key)'), cut('function recHeard(fader)'),
            cut('function tellMix()'), cut('function takeMix(mix)'),
        ].join('\n')).runInContext(context);
        const run = (code: string) => new vm.Script(code).runInContext(context);
        return { practice, told, placed, master, rec, voicePlace, voiceGain, replanned, run, context };
    };

    it('gives each line its fader times its mix gain, and its place', () => {
        const { practice, told, placed, run } = live(true, mix);
        practice.levels.bass = 2;      // the fader at 200 % over a mix at half: as written
        practice.levels.drums = 0.5;
        run('applyLevels()');
        assert.deepEqual(told, ['0 1', '1 1', '2 0.5']);
        assert.deepEqual(placed, ['0 0', '1 -0.2', '2 1'], 'every line is placed — the middle is said too');
        run('applyLevels()');
        assert.equal(told.length + placed.length, 6, 'and told once');
    });

    it('gives the voice, the recording and the master theirs', () => {
        const { practice, voiceGain, voicePlace, rec, master, run } = live(true, mix);
        practice.voiceLevels.melody = 1.6;   // (a voice's fader is at most 1)
        run('applyLevels()');
        assert.equal(voiceGain.target, 0.5);
        assert.equal(voicePlace.pan, 0.3);
        assert.equal(rec.level, 1, 'the recording\'s fader (50 %) times its mix (twice)');
        assert.equal(rec.pan, -1);
        assert.deepEqual(master.pop(), [0.25, 0.1]);
    });

    it('a mix read again reaches what sounds, and a file with none leaves every line in the middle', () => {
        const { told, placed, master, rec, voicePlace, run } = live(true, mix);
        run('applyLevels()');
        told.length = 0; placed.length = 0;
        run('takeMix(null)');     // the mix block deleted while it plays
        assert.deepEqual(told, ['1 1'], 'the bass back at its fader');
        assert.deepEqual(placed, ['1 0', '2 0']);
        assert.equal(voicePlace.pan, 0);
        assert.equal(rec.level, 0.5);
        assert.equal(rec.pan, 0);
        assert.deepEqual(master.pop(), [1, 0]);
    });

    it('with no answer yet places nothing: the lines stand where they stood', () => {
        const { placed, run } = live(true, null);
        run('applyLevels()');
        assert.deepEqual(placed, []);
    });

    it('a mix at -60dB silences its line as a fader at 0 does: the list is planned again', () => {
        const { replanned, run, context } = live(true, {});
        run('plannedSilent = silentLines(eff())');
        context.rawMix = { parts: { bass: { gain: 0 } } };
        assert.equal(run('silentLines(eff())'), 'p:bass');
        run('levelsChanged()');
        assert.deepEqual(replanned, [1]);
        context.rawMix = { voices: { melody: { gain: 0 } } };
        assert.equal(run('silentLines(eff())'), 'v:melody');
    });

    it('is wired: the answer\'s mix is taken, the list is planned under it, and everything goes through the master', () => {
        const extension = extensionSource();
        assert.match(extension, /if \(!message\.error && message\.notes\) takeMix\(message\.mix\);/);
        assert.match(extension, /Object\.assign\(\{\}, eff\(\), \{ speed: playBasis\.speed, mix: rawMix \}\)/);
        assert.match(extension, /const silenced = silentLines\(eff\(\)\) !== plannedSilent;\s*if \(sounds && !silenced && /);
        assert.match(extension, /mix: mixLevels\(pb\.Mix\) \?\? \{\} \}\);/);
        assert.match(extension, /limiter\.connect\(window\.LysSynth && window\.LysSynth\.masterBus \? window\.LysSynth\.masterBus\(ctx\)\.input : ctx\.destination\);/);
        assert.doesNotMatch(extension, /recPlayer\.setLevel\(recLevel\(\)\)/, 'the recording is told its fader times the mix (recHeard)');
    });
});
