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
import * as fs from 'node:fs';
import * as path from 'node:path';
import { extensionSource } from './extensionSource';
import { FADER_LAW, faderPlaceOfDb } from '../src/previewDeck';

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

    function page(lined = true, mix: unknown = null, midi = false) {
        const told: string[] = [];
        const posted: Record<string, unknown>[] = [];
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
            rawMix: mix, isFinite, masterLevel: 1, masterPan: 0,
            serverMix: mix, tempMix: {}, mixChoice: null, mixInfo: { name: 'stage', own: 'stage', names: ['stage'] }, MIX_DEFAULT: '(Default)',
            voicePlaces: new Map([['melody', [voicePlace]]]),
            recPlayer: rec, recLevel: () => 0.5,
            window: { LysSynth: { masterBus: () => ({ set: (gain: number, pan: number) => { master.push([gain, pan]); } }) } },
            levelIn: (levels: Record<string, number> | undefined, name: string) => (levels && typeof levels[name] === 'number') ? levels[name] : 1,
            playing: true,
            showPractice: () => { /* the menu's look */ },
            practiceChanged: (speed: number) => { replanned.push(speed); },
            requestAnimationFrame: (f: () => void) => { frames.push(f); },
            // (the MIDI output: the port named and playing, the notes' channels — melody 0, bass 1,
            // drums 9 — and what the page posts the extension)
            midiPlaying: midi, midiOutput: midi ? 'loopMIDI Port' : '', midiLevelsTold: {},
            rawNotes: [{ T: 0, P: 60, N: 0, C: 0 }, { T: 0, P: 36, N: 1, C: 1 }, { T: 0, P: 36, N: 2, C: 9 }, { T: 1, P: 62, N: 0, C: 0 }],
            vscode: { postMessage: (m: Record<string, unknown>) => { posted.push(JSON.parse(JSON.stringify(m))); } },
        });
        new vm.Script([
            'var liveLevelsDue = false; var plannedSilent = "";', cut('function midiChannels()'),
            'function eff() { return practice; }', 'function playingNow() { return playing; }',
            cut('function liveLevels()'), cut('function applyLevels()'), cut('function silentLines(e)'), cut('function levelsChanged()'),
            cut('function mixGainOf(line)'), cut('function mixPanOf(line)'), cut('function partMix(name)'), cut('function voiceMixOf(key)'),
            cut('function partLevel(e, name)'), cut('function voiceLevel(e, key)'), cut('function recHeard(fader)'),
            cut('function tellMix()'), cut('function takeMix(mix)'), cut('function mixless()'), cut('function settleMix()'),
            'function settleMixSwitches() { }',     // (the lines' on / off: mixSwitch.test.ts)
        ].join('\n')).runInContext(context);
        const run = (code: string) => new vm.Script(code).runInContext(context);
        return { practice, told, placed, master, rec, voicePlace, voiceGain, replanned, frames, run, context, posted };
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

    // Owner's decision 2026-12-01: the Score's fader and pan are the mix's `score` row, on the
    // score's bus; the Master's are the listener's, on the page's master.
    it('tells the score\'s bus the mix\'s score row, and the master the listener\'s Master', () => {
        const { run, context, master } = page(true, { score: { gain: 0.5, pan: -0.6 } });
        const score: number[][] = [];
        (context.window as { LysSynth: Record<string, unknown> }).LysSynth.scoreBus = () => ({ set: (g: number, p: number) => { score.push([g, p]); } });
        context.masterLevel = 2; context.masterPan = 0.25;
        run('tellMix()');
        assert.deepEqual(score, [[0.5, -0.6]]);
        assert.deepEqual(master.at(-1), [2, 0.25], 'the master is the listener\'s');
        run('takeMix({})');     // the row taken out of the text: the score as written again
        assert.deepEqual(score.at(-1), [1, 0]);
        assert.deepEqual(master.at(-1), [2, 0.25], 'whatever the mix says');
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

    it('let go, plans the list again where there are no lines (the plain tones)', () => {
        const { practice, told, replanned, run } = page(false);
        practice.levels.bass = 0.5;
        run('levelsChanged()');
        assert.deepEqual(replanned, [1]);
        assert.deepEqual(told, []);
    });

    // Owner's request 2026-11-28: on a MIDI port the level is the channel's CC 7 and the place its
    // CC 10, sent while the port plays — the velocity kept, nothing planned again.
    it('on a MIDI port, tells each channel its level and place now, only what moved, and plans nothing', () => {
        const { practice, posted, replanned, frames, run, context } = page(false, { parts: { bass: { gain: 0.5, pan: -0.2 } } }, true);
        run('liveLevels()');
        frames.shift()!();
        // The first telling says every channel (the drums' too); a track's channel once.
        assert.deepEqual(posted, [{ type: 'midiLevels', port: 'loopMIDI Port', lines: [
            { channel: 0, level: 1, pan: 0 }, { channel: 1, level: 0.5, pan: -0.2 }, { channel: 9, level: 1, pan: 0 }] }]);
        practice.levels.bass = 0.5;
        run('liveLevels()');
        frames.shift()!();
        assert.deepEqual(posted[1], { type: 'midiLevels', port: 'loopMIDI Port', lines: [{ channel: 1, level: 0.25 }] });
        run('liveLevels()');
        frames.shift()!();
        assert.equal(posted.length, 2, 'nothing when nothing moved');
        // Let go: the same CC, no new plan while the same lines sound.
        practice.levels.bass = 0.8;
        run('levelsChanged()');
        assert.deepEqual(replanned, []);
        assert.deepEqual(posted[2], { type: 'midiLevels', port: 'loopMIDI Port', lines: [{ channel: 1, level: 0.4 }] });
        // …but a line silenced is planned again (its notes leave the list).
        run('plannedSilent = silentLines(eff())');
        practice.levels.bass = 0;
        run('levelsChanged()');
        assert.deepEqual(replanned, [1]);
        // Not playing on the port: nothing told.
        context.midiPlaying = false;
        practice.levels.melody = 0.3;
        run('liveLevels()');
        frames.shift()!();
        assert.equal(posted.filter(m => m.type === 'midiLevels').length, 3);
    });

    it('is what the faders call: the level while dragged, the plan\'s question when let go', () => {
        // (a line's fader is the mix's since session 1418: heard through setMixLive -> liveLevels
        // while dragged, and let go it is written and the plan asked — writeMix -> levelsChanged)
        assert.match(extension, /fader\.addEventListener\('input', \(\) => \{\s*shownDb = null;\s*const db = dbOfPlace\(fader\.value\);\s*setMixLive\(kind, track, gainOfDb\(db\), null\);\s*say\(\);/);
        assert.match(extension, /if \(audioCtx && \(kind === 'score' \|\| kind === 'recording'\)\) tellMix\(\);\s*liveLevels\(\);/);
        assert.match(extension, /vscode\.postMessage\(\{ type: 'mixEdit', action: 'set', kind: kind, track: track, volume: db, pan: pan, mixName: mixChoice \}\);\s*levelsChanged\(\);/);
        // (the Score group's fader and knob are the mix's score row, owner's decision 2026-12-01 —
        // wired as the Audio group's: the head's own slider and number, the knob after them)
        assert.match(extension, /id="scoreLevelSlider" class="fader db" min="0" max="1000" step="1" value="820"/);
        assert.match(extension, /const score = mixControls\('score', '', 'Score', document\.getElementById\('scoreLevelSlider'\), document\.getElementById\('scoreLevelValue'\)\);\s*score\.num\.after\(score\.pan, score\.panNum\);/);
        assert.match(extension, /mixRefreshers\.push\(score\.refresh, rec\.refresh\);/);
        assert.doesNotMatch(extension, /scoreLevelOfPlace|scorePan|mixControls\('master'/);
        // (the group is called Audio; the strip's kind is the recording's)
        assert.match(extension, /mixControls\('recording', '', 'Audio', recLevelSlider, document\.getElementById\('recLevelValue'\)\)/);
        // The Master: the listener's — heard at once, written in no mix, told nothing to the exports.
        assert.match(extension, /const takeLevel = \(\) => \{ masterLevel = gainOfDb\(dbOfPlace\(masterFader\.value\)\); showMaster\(\); tellMix\(\); \};/);
        assert.match(extension, /const takePan = \(\) => \{ masterPan = Math\.max\(-1, Math\.min\(1, Number\(masterPanInput\.value\) \/ 100\)\); showMaster\(\); tellMix\(\); \};/);
        assert.match(extension, /masterFader\.addEventListener\('change', \(\) => \{ takeLevel\(\); showMixerHead\(\); \}\);/);
        assert.match(extension, /document\.getElementById\('masterStrip'\)\.append\(masterFader, masterNum, masterKnob, masterPanNum\);/);
        // The number says the mix's own level after the text changed, not the fader's whole percent
        // (owner's report 2026-11-28: -39dB in the text showed as -40dB, both 1 %).
        assert.match(extension, /shownDb = dbOfGain\(mixGainOf\(slot\)\);\s*fader\.value = String\(placeOfDb\(shownDb\)\);/);
        assert.match(extension, /const db = shownDb !== null \? shownDb : dbOfPlace\(fader\.value\)/);
        assert.match(extension, /fader\.max = String\(FADER_TOP\)/);
        assert.match(extension, /resetOnDoubleClick\(fader, \(\) => \{ fader\.value = String\(placeOfDb\(0\)\);/);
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
        score: { gain: 0.25, pan: 0.1 },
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
        const told: string[] = [], placed: string[] = [], master: number[][] = [], score: number[][] = [], replanned: number[] = [];
        const rec = { level: -1, pan: 0, setLevel(v: number) { rec.level = v; }, setPan(v: number) { rec.pan = v; } };
        const voicePlace = { pan: 0, set(v: number) { voicePlace.pan = v; } };
        const voiceGain = { target: -1, gain: { cancelScheduledValues() { /* */ }, setTargetAtTime(v: number) { voiceGain.target = v; } } };
        const practice = { speed: 1, levels: {} as Record<string, number>, voiceLevels: {} as Record<string, number> };
        const context = vm.createContext({
            Math, Object, Set, isFinite, practice, rawMix: m, masterLevel: 1, masterPan: 0,
            // (a named mix is heard — the score's own: the strips are the answer's)
            serverMix: m, tempMix: {}, mixChoice: null, mixInfo: { name: 'stage', own: 'stage', names: ['stage'] }, MIX_DEFAULT: '(Default)',
            rawParts: ['melody', 'bass', 'drums'],
            audioCtx: { currentTime: 5 },
            voiceGains: new Map([['melody', [voiceGain]]]), voicePlaces: new Map([['melody', [voicePlace]]]),
            sfPlayer: { lined, setLevel: (t: number, v: number) => { told.push(t + ' ' + v); }, setPlace: (t: number, v: number) => { placed.push(t + ' ' + v); } },
            recPlayer: rec, recLevel: () => 0.5,
            window: { LysSynth: {
                masterBus: () => ({ set: (g: number, p: number) => { master.push([g, p]); } }),
                scoreBus: () => ({ set: (g: number, p: number) => { score.push([g, p]); } }),
            } },
            levelIn: (levels: Record<string, number> | undefined, name: string) => (levels && typeof levels[name] === 'number') ? levels[name] : 1,
            playing: true, showPractice: () => { /* */ }, practiceChanged: (s: number) => { replanned.push(s); },
            midiPlaying: false, midiOutput: '',     // (the MIDI output: the first describe)
        });
        new vm.Script([
            'var plannedSilent = "";', 'function eff() { return practice; }', 'function playingNow() { return playing; }',
            cut('function applyLevels()'), cut('function silentLines(e)'), cut('function levelsChanged()'),
            cut('function mixGainOf(line)'), cut('function mixPanOf(line)'), cut('function partMix(name)'), cut('function voiceMixOf(key)'),
            cut('function partLevel(e, name)'), cut('function voiceLevel(e, key)'), cut('function recHeard(fader)'),
            cut('function tellMix()'), cut('function takeMix(mix)'), cut('function mixless()'), cut('function settleMix()'),
            'function settleMixSwitches() { }',     // (the lines' on / off: mixSwitch.test.ts)
        ].join('\n')).runInContext(context);
        const run = (code: string) => new vm.Script(code).runInContext(context);
        return { practice, told, placed, master, score, rec, voicePlace, voiceGain, replanned, run, context };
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

    it('gives the voice, the recording and the score theirs, the master the listener\'s', () => {
        const { practice, voiceGain, voicePlace, rec, master, score, run } = live(true, mix);
        practice.voiceLevels.melody = 1.6;   // (a voice's fader is at most 1)
        run('applyLevels()');
        assert.equal(voiceGain.target, 0.5, 'the voice\'s own row: the score\'s is on its bus, not in the voice');
        assert.equal(voicePlace.pan, 0.3);
        assert.equal(rec.level, 1, 'the recording\'s fader (50 %) times its mix (twice) — the score\'s row is not the recording\'s');
        assert.equal(rec.pan, -1);
        assert.deepEqual(score.pop(), [0.25, 0.1]);
        assert.deepEqual(master.pop(), [1, 0]);
    });

    it('a mix read again reaches what sounds, and a file with none leaves every line in the middle', () => {
        const { told, placed, score, rec, voicePlace, run } = live(true, mix);
        run('applyLevels()');
        told.length = 0; placed.length = 0;
        run('takeMix(null)');     // the mix block deleted while it plays
        assert.deepEqual(told, ['1 1'], 'the bass back at its fader');
        assert.deepEqual(placed, ['1 0', '2 0']);
        assert.equal(voicePlace.pan, 0);
        assert.equal(rec.level, 0.5);
        assert.equal(rec.pan, 0);
        assert.deepEqual(score.pop(), [1, 0]);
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

    // ---- Session 1418: the faders and the pans WRITE the mix, and the file's mixes are chosen among.
    const hand = (mix: unknown, choice: string | null = null) => {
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
        const posted: Record<string, unknown>[] = [];
        const calls: string[] = [];
        const context = vm.createContext({
            Math, Object, isFinite, rawMix: mix, serverMix: mix, tempMix: {}, mixChoice: choice, audioCtx: { currentTime: 0 },
            MIX_DEFAULT: '(Default)', MIX_MIN_DB: -60, MIX_MAX_DB: 6, midiPlaying: false,
            mixInfo: { name: null, own: null, names: [] as string[] },
            vscode: { postMessage: (m: Record<string, unknown>) => { posted.push(m); } },
            tellMix: () => { calls.push('tellMix'); }, liveLevels: () => { calls.push('liveLevels'); },
            levelsChanged: () => { calls.push('levelsChanged'); }, showMix: () => { calls.push('showMix'); },
            applyLevels: () => { calls.push('applyLevels'); }, postPracticeState: () => { calls.push('postPracticeState'); },
            document: { getElementById: () => null },
        });
        new vm.Script([
            'const MIX_QUIETEST_DB = -40, FADER_TOP = 1000;',
            'const FADER_LAW = [[-40, 0.04], [-30, 0.16], [-24, 0.26], [-18, 0.37], [-12, 0.5], [-6, 0.65], [0, 0.82], [6, 1]];',
            cut('function dbOfPlace(p)'), cut('function placeOfDb(db)'), cut('function dbOfGain(g)'), cut('function gainOfDb(db)'), cut('function sayDb(db)'),
            cut('function sayPan(p)'), cut('function voiceTrack(key)'), cut('function mixSlot(kind, track, make)'),
            cut('function setMixLive(kind, track, gain, pan)'), cut('function writeMix(kind, track, db, pan)'), cut('function takeMixInfo(info)'),
            cut('function mixless()'), cut('function settleMix()'), cut('function tempStrips()'), cut('function tempMixMoved()'),
            cut('function showMixButton()'), cut('function takeMix(mix)'),
            'var mixAsking = false, mixAskAgain = false;', cut('function askMixHeard()'),
            'function settleMixSwitches() { }', 'function switchLines() { return []; }',     // (the lines' on / off: mixSwitch.test.ts)
        ].join('\n')).runInContext(context);
        // (what the page's script made is of its own realm: read as plain data)
        const run = (code: string) => { const v = new vm.Script(code).runInContext(context); return v === undefined ? v : JSON.parse(JSON.stringify(v)); };
        return { posted, calls, run, context };
    };

    // Owner's request 2026-11-28: "フェーダーの目盛りも dB で刻む" — a notch a dB, as a step key's press.
    // Owner's request 2026-11-30: the dB marks not evenly apart — a desk's law (previewDeck.ts FADER_LAW).
    it('a fader\'s place is a level in whole dB on a desk\'s law: 0 silence, -40dB near it, 0dB at 82 %, +6dB at the top', () => {
        const { run } = hand({});
        const page = extensionSource();
        // (the constants the test's script repeats are the page's own, and the law the deck draws its scale by)
        assert.match(page, /const MIX_QUIETEST_DB = -40, FADER_TOP = 1000;/);
        assert.ok(page.includes('const FADER_LAW = [[-40, 0.04], [-30, 0.16], [-24, 0.26], [-18, 0.37], [-12, 0.5], [-6, 0.65], [0, 0.82], [6, 1]];'));
        assert.deepEqual(run('FADER_LAW'), FADER_LAW.map(p => [...p]));
        assert.equal(run('FADER_TOP'), 1000);
        assert.deepEqual(run('[0, 1, 40, 160, 500, 820, 1000, 1200].map(dbOfPlace)'), [-60, -40, -40, -30, -12, 0, 6, 6]);
        assert.deepEqual(run('[-60, -40, -30, -12, -6, 0, 6].map(placeOfDb)'), [0, 40, 160, 500, 650, 820, 1000]);
        // The marks get wider towards 0dB: -40 to -30 is 12 % of the travel, -6 to 0 is 17 %.
        assert.ok(run('placeOfDb(0) - placeOfDb(-6)') > run('(placeOfDb(-30) - placeOfDb(-40)) / 10 * 6'));
        // Every whole dB stands on a place that reads as it again (silence and the quietest included).
        assert.equal(run('(() => { for (let d = -40; d <= 6; d++) if (dbOfPlace(placeOfDb(d)) !== d) return d; return dbOfPlace(placeOfDb(-60)) === -60 ? null : -60; })()'), null);
        // …and the scale is drawn where the page puts the levels.
        for (const d of [-40, -30, -12, 0, 6]) assert.equal(Math.round(faderPlaceOfDb(d) * 1000), run(`placeOfDb(${d})`));
        // A level between notches stands on the nearest whole dB, below the quietest on the quietest.
        assert.deepEqual(run('[-3.4, -3.6, -45, -59.9, 9].map(placeOfDb)'), [735, 707, 40, 40, 1000]);
        // The recording's slider of the page's HTML is drawn on the same places before it is wired.
        assert.match(page, /id="recLevelSlider" class="fader db" min="0" max="1000" step="1" value="820">/);
        assert.deepEqual(run('[-60, -6, 0, 6].map(gainOfDb).map(g => Math.round(g * 1000) / 1000)'), [0, 0.501, 1, 1.995]);
        // The number beside a fader says the text's level, read from its gain — every tenth exactly
        // (owner's report 2026-11-28: the text's -39dB showed as -40dB).
        assert.equal(run('(() => { for (let t = -599; t <= 60; t++) { const db = t / 10; if (dbOfGain(gainOfDb(db)) !== db) return db; } return null; })()'), null);
        assert.equal(run('dbOfGain(0)'), -60);
        assert.deepEqual(run('[sayDb(-60), sayDb(-3.5), sayDb(0), sayDb(2)]'), ['silent', '-3.5dB', '0dB', '+2dB']);
        assert.deepEqual(run('[sayPan(0), sayPan(-0.2), sayPan(1), sayPan(0.004)]'), ['C', '20L', '100R', 'C']);
        assert.deepEqual(run('[voiceTrack("melody"), voiceTrack("melody#2")]'), ['melody', 'melody']);
    });

    // Owner's request 2026-11-28: a held step key spins a mix row's number, and the fader follows it
    // — not when the key is let go — with nothing more for the render to do.
    it('a step on a mix row asks for the mix heard alone, one question out at a time', () => {
        const { posted, run } = hand({ parts: { bass: { gain: 0.5 } } }, 'stage');
        run('askMixHeard()');
        assert.deepEqual(JSON.parse(JSON.stringify(posted)), [{ type: 'requestMixHeard', mixName: 'stage' }]);
        // Steps while it is out: one more question after the answer, not one each.
        run('askMixHeard(); askMixHeard(); askMixHeard()');
        assert.equal(posted.length, 1);
        assert.equal(run('mixAskAgain'), true);
        // With no mix heard there is nothing to read.
        const none = hand({}, '(Default)');
        none.run('askMixHeard()');
        assert.deepEqual(none.posted, []);

        // The page's answer: taken unless a hand is on a strip, then the waiting question goes.
        const page = extensionSource();
        assert.match(page, /case 'mixStepped':\s*askMixHeard\(\);\s*break;/);
        assert.match(page, /case 'mixHeard':\s*mixAsking = false;\s*if \(message\.mix && !mixHeld\) \{\s*takeMix\(message\.mix\);\s*takeMixInfo\(message\.mixInfo\);\s*\}\s*if \(mixAskAgain\) \{ mixAskAgain = false; askMixHeard\(\); \}/);
        // The extension: a mix step tells the page; the page's question is lilysharp/mixHeard (no
        // render, no export), and the score's own mix told is not told again by the length's answer.
        const steps = fs.readFileSync(path.join(__dirname, '..', '..', 'src', 'stepAudition.ts'), 'utf8');
        assert.match(steps, /if \(response\.Mix && response\.Edits\.length > 0\) \{\s*void deps\.getPreview\(doc\.uri\.toString\(\)\)\?\.webview\.postMessage\(\{ type: 'mixStepped' \}\);/);
        assert.match(page, /if \(message\.type === 'requestMixHeard'\) \{[\s\S]{0,400}?sendRequest<PlaybackMix \| null>\('lilysharp\/mixHeard'[\s\S]{0,300}?mixTold = uri/);
    });

    it('moved, a line sounds so at once; let go, it is written into the mix heard', () => {
        const { posted, calls, run, context } = hand({ parts: { bass: { gain: 0.5, pan: -0.2 } } }, 'stage');
        run('setMixLive("part", "bass", 0.25, null)');
        assert.deepEqual(JSON.parse(JSON.stringify(context.rawMix)), { parts: { bass: { gain: 0.25, pan: -0.2 } } });
        assert.deepEqual(calls, ['liveLevels']);
        // A line the mix had no row for; a voice; the two that are no part's.
        run('setMixLive("part", "melody", null, 0.3); setMixLive("voice", "melody", 2, null); setMixLive("score", "", 0.5, null); setMixLive("recording", "", null, -1)');
        assert.deepEqual(JSON.parse(JSON.stringify(context.rawMix)), {
            parts: { bass: { gain: 0.25, pan: -0.2 }, melody: { pan: 0.3 } }, voices: { melody: { gain: 2 } }, score: { gain: 0.5 }, recording: { pan: -1 },
        });
        assert.equal(calls.filter(c => c === 'tellMix').length, 2, 'the score and the recording are told at once, playing or not');
        assert.deepEqual(posted, []);
        // (the Score group's fader and knob write the mix's score row: owner's decision 2026-12-01)
        run('writeMix("part", "bass", -12, null); writeMix("score", "", null, 0.1)');
        assert.deepEqual(JSON.parse(JSON.stringify(posted)), [
            { type: 'mixEdit', action: 'set', kind: 'part', track: 'bass', volume: -12, pan: null, mixName: 'stage' },
            { type: 'mixEdit', action: 'set', kind: 'score', track: '', volume: null, pan: 0.1, mixName: 'stage' },
        ]);
        assert.equal(calls.filter(c => c === 'levelsChanged').length, 2, 'the plan is asked: a line at silence is planned without');
        // Before any answer came (no mix known), with a named mix chosen: the first move makes one.
        const fresh = hand(null, 'stage');
        fresh.run('setMixLive("part", "bass", 0.5, null)');
        assert.deepEqual(JSON.parse(JSON.stringify(fresh.context.rawMix)), { parts: { bass: { gain: 0.5 } } });
        assert.deepEqual(JSON.parse(JSON.stringify(fresh.context.tempMix)), {}, 'a named mix\'s strips are not the listener\'s own');
    });

    // Owner's decision 2026-11-28: every mix has a name, and "(Default)" — no mix — is not kept in
    // the file. Its strips are the page's (tempMix) until Save writes them as a mix.
    it('with no mix heard a line moved sounds at once, is written nowhere, and stays through the answers', () => {
        const { posted, calls, run, context } = hand(null);      // (no choice, and the score names none)
        assert.equal(run('mixless()'), true);
        run('setMixLive("part", "bass", 0.5, null); writeMix("part", "bass", -6, null)');
        run('setMixLive("score", "", null, 0.1); writeMix("score", "", null, 0.1)');
        assert.deepEqual(posted, [], 'nothing is asked of the server');
        assert.equal(calls.filter(c => c === 'postPracticeState').length, 2, 'the exports are told the strips (mixNow)');
        assert.equal(calls.filter(c => c === 'levelsChanged').length, 2);
        assert.deepEqual(JSON.parse(JSON.stringify(context.tempMix)), { parts: { bass: { gain: 0.5 } }, score: { pan: 0.1 } });
        // The server's answer for no mix is empty: the strips stay the listener's.
        run('takeMix({})');
        assert.deepEqual(JSON.parse(JSON.stringify(context.rawMix)), { parts: { bass: { gain: 0.5 } }, score: { pan: 0.1 } });
        // What Save sends: each line moved, its level as a row spells it.
        assert.deepEqual(run('tempStrips()'), [
            { kind: 'part', track: 'bass', volume: -6, pan: null },
            { kind: 'score', track: null, volume: null, pan: 0.1 },
        ]);
        assert.equal(run('tempMixMoved()'), true);
        // A named mix chosen: its rows are the answer's, and the listener's strips wait untouched.
        context.mixChoice = 'stage';
        run('takeMix({ parts: { bass: { gain: 2 } } })');
        assert.deepEqual(JSON.parse(JSON.stringify(context.rawMix)), { parts: { bass: { gain: 2 } } });
        run('writeMix("part", "bass", 6, null)');
        assert.equal(posted.length, 1, 'a named mix is written');
        context.mixChoice = null;
        run('settleMix()');
        assert.deepEqual(JSON.parse(JSON.stringify(context.rawMix)), { parts: { bass: { gain: 0.5 } }, score: { pan: 0.1 } });
    });

    it('"(Default)" chosen over a score\'s own mix is no mix too, and the score\'s own named mix is not', () => {
        const { run, context } = hand({ parts: { bass: { gain: 2 } } });
        context.mixInfo = { name: 'stage', own: 'stage', names: ['stage'] };
        assert.equal(run('mixless()'), false);
        context.mixChoice = '(Default)';
        assert.equal(run('mixless()'), true);
        run('settleMix()');
        assert.deepEqual(JSON.parse(JSON.stringify(context.rawMix)), {}, 'as written: the mix\'s rows are not heard');
    });

    it('a choice that is the score\'s own, or names a mix that is no more, is let go', () => {
        const { run, context } = hand({}, 'stage');
        run('takeMixInfo({ name: "stage", own: null, names: ["stage", "hall"] })');
        assert.equal(context.mixChoice, 'stage', 'a trial stands while its mix is there');
        run('takeMixInfo({ name: "stage", own: "stage", names: ["stage", "hall"] })');
        assert.equal(context.mixChoice, null, 'the score names it now: its own');
        context.mixChoice = 'hall';
        run('takeMixInfo({ name: null, own: null, names: ["stage"] })');
        assert.equal(context.mixChoice, null, 'the mix was deleted');
        context.mixChoice = '(Default)';
        run('takeMixInfo({ name: null, own: "stage", names: ["stage"] })');
        assert.equal(context.mixChoice, '(Default)', 'no mix tried over the score\'s stage');
        run('takeMixInfo({ name: null, own: null, names: ["stage"] })');
        assert.equal(context.mixChoice, null, '…and it is the score\'s own once the score names none');
    });

    it('the list, the trial and the two buttons are wired to the extension, and the extension to the server', () => {
        const extension = extensionSource();
        assert.match(extension, /function requestPlay\(\) \{ vscode\.postMessage\(\{ type: 'requestPlayback', seq: \+\+playSeq, mixName: mixChoice \}\); \}/);
        assert.match(extension, /vscode\.postMessage\(\{ type: 'requestParts', mixName: mixChoice \}\);/);
        assert.match(extension, /mixChoice = chosen === \(mixInfo\.own \|\| MIX_DEFAULT\) \? null : chosen;\s*mixChosen\(\);/);
        assert.match(extension, /if \(mixChoice\) vscode\.postMessage\(\{ type: 'mixEdit', action: 'use', mixName: mixChoice \}\);/);
        // Save (no mix heard: the strips go with it) and Duplicate (a named mix: the server copies it).
        assert.match(extension, /const none = mixless\(\);\s*vscode\.postMessage\(\{ type: 'mixEdit', action: 'save', mixName: none \? MIX_DEFAULT : mixChoice, strips: none \? tempStrips\(\) : null \}\);/);
        assert.match(extension, /btn\.textContent = none \? 'Save' : 'Duplicate';/);
        // A mix saved is the score's own where the score was made to name it, else a trial; the strips saved are let go.
        assert.match(extension, /if \(message\.action === 'save' && message\.name\) \{[\s\S]{0,300}if \(mixless\(\)\) \{ for \(const k of Object\.keys\(tempMix\)\) delete tempMix\[k\]; \}\s*mixChoice = message\.used \? null : message\.name;/);
        assert.match(extension, /if \(message\.action === 'use'\) mixChoice = null;\s*if \(message\.action !== 'set' && message\.action !== 'switch'\) mixChosen\(\);/);
        assert.match(extension, /case 'mixEditFailed':\s*flashInfo\('Mix: ' \+ \(message\.error \|\| 'not written'\), 6000\);\s*requestParts\(\);/);
        // Another score or file: its own mix, and the listener's strips are not carried over.
        assert.match(extension, /if \(lastScoreKey !== message\.scoreKey && lastScoreKey !== null && \(mixChoice \|\| tempMixMoved\(\)\)\) \{[\s\S]{0,200}mixChoice = null;\s*for \(const k of Object\.keys\(tempMix\)\) delete tempMix\[k\];\s*settleMix\(\);\s*postPracticeState\(\);/);
        assert.match(extension, /mixName: mixChoice,/);
        // The exports hear the strips of no mix (PracticeState.mixNow), and Reset All puts them back.
        assert.match(extension, /mixNow: mixless\(\) && tempMixMoved\(\) \? JSON\.parse\(JSON\.stringify\(tempMix\)\) : null,/);
        assert.match(extension, /for \(const k of Object\.keys\(tempMix\)\) delete tempMix\[k\];[\s\S]{0,160}if \(mixless\(\)\) \{ settleMix\(\); showMix\(\); \} else settleSwitches\(\);/);
        assert.match(extension, /if \(mixless\(\)\) \{ showMixButton\(\); postPracticeState\(\); \}\s*else vscode\.postMessage\(\{ type: 'mixEdit', action: 'set', /);
        // The extension: the page's choice rides with each request, and a hand on the mix is the server's edit.
        assert.match(extension, /mixName: typeof message\.mixName === 'string' \? message\.mixName : null \}\);/);
        assert.match(extension, /if \(message\.type === 'mixEdit'\) \{[\s\S]{0,300}queueWriteMix\(panel, uri, message\);/);
        assert.match(extension, /'lilysharp\/mixEdit', \{/);
        assert.match(extension, /answer\.Version !== doc\.version\) \{ fail\(/);
        assert.match(extension, /panel\.webview\.postMessage\(\{ type: 'mixEdited', action, name: answer\.Name \?\? null, used: answer\.Used === true \}\);/);
        assert.match(extension, /strips: \(action === 'save' \|\| action === 'switch'\) && Array\.isArray\(message\.strips\) \? message\.strips : null,/);
        assert.doesNotMatch(extension, /showInputBox\(\{\s*title: 'Lily#: New Mix'/, 'the name is the server\'s to choose');
        assert.match(extension, /mixName: practice\?\.mixName \?\? null,/);
        assert.match(extension, /answer\.Playbacks\.map\(p => \(\{ \.\.\.p, Mix: mixOfLevels\(practice\.mixNow\) \}\)\)/);
    });

    it('is wired: the answer\'s mix is taken, the list is planned under it, and everything goes through the master', () => {
        const extension = extensionSource();
        assert.match(extension, /if \(!message\.error && message\.notes\) \{ takeMix\(message\.mix\); if \(message\.mixInfo\) takeMixInfo\(message\.mixInfo\); \}/);
        assert.match(extension, /Object\.assign\(\{\}, eff\(\), \{ speed: playBasis\.speed, mix: rawMix \}\)/);
        assert.match(extension, /const silenced = silentLines\(eff\(\)\) !== plannedSilent;\s*if \(sounds && !silenced && /);
        assert.match(extension, /mix: mixLevels\(pb\.Mix\) \?\? \{\}, mixInfo: mixInfoOf\(pb\.Mix\) \}\);/);
        // (the voices through the score's bus — the mix's score row — which goes on to the master: masterBus.ts scoreBus)
        assert.match(extension, /limiter\.connect\(window\.LysSynth && window\.LysSynth\.scoreBus \? window\.LysSynth\.scoreBus\(ctx\)\.input : ctx\.destination\);/);
        assert.match(extension, /const score = rawMix && rawMix\.score;\s*L\.scoreBus\(audioCtx\)\.set\(mixGainOf\(score\), mixPanOf\(score\)\);/);
        assert.match(extension, /if \(L && L\.masterBus && audioCtx\) L\.masterBus\(audioCtx\)\.set\(masterLevel, masterPan\);/);
        assert.doesNotMatch(extension, /recPlayer\.setLevel\(recLevel\(\)\)/, 'the recording is told its fader times the mix (recHeard)');
    });
});
