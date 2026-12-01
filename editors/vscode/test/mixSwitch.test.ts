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
import { MixLevels, PlaybackNote, Practice, exportPlan, mixLevels, mixOfLevels, underMixSwitches } from '../src/webview/playbackCore';

// Owner's decision 2026-11-28: a mix keeps each line's on / off — "off" a line that does not
// sound, "on" one that does, a part the score does not sound too.
describe('a mix line\'s on and off', () => {
    const menu: Practice = { speed: 1, muted: [], click: false };
    const note = (track: number, t: number): PlaybackNote => ({ T: t, D: 1, P: 60, V: 80, S: 0, O: 0, I: 0, C: track, G: 0, N: track });
    const parts = ['melody', 'bass', 'extra'];
    const notes = [note(0, 0), note(1, 0), note(2, 0)];

    it('is read from the server\'s answer, and read back for a mix saved', () => {
        const levels = mixLevels({ Lines: [
            { Kind: 'part', Track: 'bass', On: false }, { Kind: 'part', Track: 'melody', Gain: 0.5, On: true },
            { Kind: 'voice', Track: 'melody', On: false }, { Kind: 'chords', Track: 'harmony (chords)', On: true },
            { Kind: 'part', Track: 'drums', Pan: 0.2 }] });
        assert.deepEqual(levels, {
            parts: { bass: { on: false }, melody: { gain: 0.5, on: true }, 'harmony (chords)': { on: true }, drums: { pan: 0.2 } },
            voices: { melody: { on: false } } });
        // (a line that only says its switch is a line of the mix: not dropped)
        assert.deepEqual(mixOfLevels(levels).Lines, [
            { Kind: 'part', Track: 'bass', Gain: null, Pan: null, On: false },
            { Kind: 'part', Track: 'melody', Gain: 0.5, Pan: null, On: true },
            { Kind: 'part', Track: 'harmony (chords)', Gain: null, Pan: null, On: true },
            { Kind: 'part', Track: 'drums', Gain: null, Pan: 0.2 },
            { Kind: 'voice', Track: 'melody', Gain: null, Pan: null, On: false }]);
        assert.equal(mixLevels({ Lines: [{ Kind: 'part', Track: 'bass' }] }), null);
    });

    it('lays the switches on the menu\'s lists: off mutes, on sounds — a part the score leaves out too', () => {
        const mix: MixLevels = { parts: { bass: { on: false }, extra: { on: true }, melody: { gain: 0.5 } } };
        const s = underMixSwitches(menu, mix, ['extra']);
        assert.deepEqual([s.muted, s.extraOn], [['bass'], ['extra']]);
        // What the lists said of a line the mix names gives way; a line it does not name is kept.
        const kept = underMixSwitches({ ...menu, muted: ['extra', 'melody'], extraOn: ['bass'] }, mix, ['extra']);
        assert.deepEqual([kept.muted, kept.extraOn], [['melody', 'bass'], ['extra']]);
        // "on" of a part the score sounds changes nothing but a mute of it; of one it only sings, its instrument too.
        const on = underMixSwitches({ ...menu, muted: ['melody'] }, { parts: { melody: { on: true } } }, []);
        assert.deepEqual([on.muted, on.extraOn ?? [], on.instrumentsOn], [[], [], ['melody']]);
        assert.deepEqual(underMixSwitches({ ...menu, instrumentsOn: ['melody'] }, { parts: { melody: { on: false } } }).instrumentsOn, []);
        // No mix, or one with no switch: the very lists.
        assert.equal(underMixSwitches(menu, null, ['extra']), menu);
        assert.equal(underMixSwitches(menu, { parts: { bass: { gain: 0.5 } } }, ['extra']), menu);
    });

    it('…the voices by their part\'s row: one the score sings off, one it does not sing on', () => {
        const voices = [{ key: 'melody', inScore: true }, { key: 'melody#2', inScore: true }, { key: 'alto', inScore: false }, { key: 'bass', inScore: true }];
        const s = underMixSwitches({ ...menu, voicesOff: ['bass'], voicesOn: [] }, { voices: { melody: { on: false }, alto: { on: true }, bass: { on: true } } }, null, voices);
        assert.deepEqual([s.voicesOff, s.voicesOn], [['melody', 'melody#2'], ['alto']]);
        const off = underMixSwitches({ ...menu, voicesOn: ['alto'] }, { voices: { alto: { on: false } } }, null, voices);
        assert.deepEqual([off.voicesOff, off.voicesOn], [['alto'], []]);
    });

    it('is what an export and lysc wav sound with no page: the mix\'s lines off left out, its extra on in', () => {
        const mix: MixLevels = { parts: { bass: { on: false }, extra: { on: true } } };
        const tracks = (played: readonly PlaybackNote[]) => played.map(n => n.N);
        assert.deepEqual(tracks(exportPlan(notes, parts, null, null, ['extra'], mix).notes), [0, 2]);
        // No mix: as written — the part the score leaves out stays out.
        assert.deepEqual(tracks(exportPlan(notes, parts, null, null, ['extra']).notes), [0, 1]);
        // A page that hears the mix has the switches in its lists already, with its solo over them:
        // they are not laid on again (the bass soloed is not silenced by the mix's word for it).
        const page = { speed: 1, muted: ['melody'], click: false, countIn: false, extraOn: [] as string[], mixSwitched: true };
        assert.deepEqual(tracks(exportPlan(notes, parts, null, page, ['extra'], mix).notes), [1]);
        // …and a page that hears NO mix while the export reads the file's: the file's switches are laid on its lists.
        assert.deepEqual(tracks(exportPlan(notes, parts, null, { ...page, muted: [], mixSwitched: false }, ['extra'], mix).notes), [0, 2]);
    });

    // (what the page's script made is of its own realm: compared as plain data)
    const plain = (v: unknown) => JSON.parse(JSON.stringify(v));
    // ---- the preview's page script (a template literal)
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
    /** The mixer of a score of melody (sung only), bass and drums, that leaves `extra` out; its
     *  voices: melody's (the score's) and alto's (not its). */
    const mixer = (mix: MixLevels | null, own: string | null = 'stage') => {
        const posted: Record<string, unknown>[] = [];
        const context = vm.createContext({
            practice: { speed: 1, click: false, muted: [] as string[], extraOn: [] as string[], instrumentsOn: [] as string[], voicesOff: [] as string[], voicesOn: [] as string[] },
            rawMix: mix, serverMix: mix, tempMix: {}, mixChoice: null, mixInfo: { name: own, own, names: own ? [own] : [] }, MIX_DEFAULT: '(Default)',
            MIX_MIN_DB: -60, MIX_MAX_DB: 6,
            lastPartsMessage: { parts: ['melody', 'bass', 'drums'], extra: ['extra'], sungOnly: ['melody'], voices: ['melody', 'alto'] },
            menuVoicesInScore: new Set(['melody']), partsKey: 'k', lastScoreKey: 'k',
            window: { LysSynth: { underMixSwitches } },
            vscode: { postMessage: (m: Record<string, unknown>) => { posted.push(m); } },
        });
        new vm.Script([
            cut('function mixless()'), cut('function voiceTrack(key)'), cut('function mixSlot(kind, track, make)'),
            cut('function dbOfGain(g)'),
            cut('function mixSaysSwitch(mix)'), cut('function switchLines()'), cut('function settleSwitches()'), cut('function writeSwitches()'),
            cut('function tempStrips()'),
        ].join('\n')).runInContext(context);
        const run = (code: string) => { const v = new vm.Script(code).runInContext(context); return v === undefined ? v : JSON.parse(JSON.stringify(v)); };
        const lists = () => run('[practice.muted, practice.extraOn, practice.instrumentsOn, practice.voicesOff, practice.voicesOn]');
        return { posted, run, lists };
    };

    it('while a mix is heard the lists ARE the mix: as scored where it says nothing', () => {
        const { run, lists } = mixer({ parts: { bass: { on: false }, extra: { on: true }, drums: { gain: 0.5 } }, voices: { melody: { on: false }, alto: { on: true } } });
        // (what the listener had turned for this score goes; another score's lines stay: the lists are by name)
        run('practice.muted = ["drums", "elsewhere"]; practice.extraOn = []; practice.voicesOn = ["tenor"];');
        assert.equal(run('settleSwitches()'), true);
        assert.deepEqual(lists(), [['elsewhere', 'bass'], ['extra'], [], ['melody'], ['tenor', 'alto']]);
        assert.equal(run('settleSwitches()'), false, 'said again, nothing changes');
        // The sung part's instrument is its line: "on" turns it on beside the voice; of a part the score plays, nothing more.
        const sung = mixer({ parts: { melody: { on: true }, bass: { on: true } } });
        sung.run('settleSwitches()');
        assert.deepEqual(sung.lists(), [[], [], ['melody'], [], []]);
        // No mix heard: the lists are the listener's, untouched. A list for another score: not yet.
        const none = mixer({ parts: { bass: { on: false } } }, null);
        none.run('practice.muted = ["drums"];');
        assert.equal(none.run('settleSwitches()'), false);
        assert.deepEqual(none.lists()[0], ['drums']);
        const other = mixer({ parts: { bass: { on: false } } });
        other.run('partsKey = "another";');
        assert.equal(other.run('settleSwitches()'), false);
        assert.equal(run('mixSaysSwitch(rawMix)'), true);
        assert.equal(run('mixSaysSwitch({ parts: { bass: { gain: 0.5 } } })'), false);
    });

    it('a button writes its line\'s word into the mix heard: off, on, or the word taken away', () => {
        const { posted, run } = mixer({ parts: { bass: { on: false }, drums: { gain: 0.5 } } });
        run('settleSwitches()');
        // drums muted (the score sounds it: "off"), extra turned on (it does not: "on"), bass back on (as scored: no word).
        run('practice.muted = ["drums"]; practice.extraOn = ["extra"]; writeSwitches();');
        assert.deepEqual(plain(posted), [{ type: 'mixEdit', action: 'switch', mixName: null, strips: [
            { kind: 'part', track: 'bass', on: null }, { kind: 'part', track: 'drums', on: false }, { kind: 'part', track: 'extra', on: true }] }]);
        // (the mix's own copy says so at once: the text's answer finds nothing to change)
        assert.deepEqual(run('rawMix.parts'), { bass: {}, drums: { gain: 0.5, on: false }, extra: { on: true } });
        run('writeSwitches()');
        assert.equal(posted.length, 1, 'nothing changed: nothing written');
        // The voices: melody's (the score's) off, alto's (not its) on; the sung part's instrument on.
        run('practice.voicesOff = ["melody"]; practice.voicesOn = ["alto"]; practice.instrumentsOn = ["melody"]; writeSwitches();');
        assert.deepEqual(plain(posted[1].strips), [{ kind: 'part', track: 'melody', on: true }, { kind: 'voice', track: 'melody', on: false }, { kind: 'voice', track: 'alto', on: true }]);
        // A word the text has for a line as the score has it ("bass on") is not swept away by another line's button.
        const kept = mixer({ parts: { bass: { on: true } } });
        kept.run('settleSwitches(); practice.muted = ["drums"]; writeSwitches();');
        assert.deepEqual(plain(kept.posted[0].strips), [{ kind: 'part', track: 'drums', on: false }]);
        // With no mix heard nothing is written: the lists are the listener's.
        const none = mixer(null, null);
        none.run('rawMix = tempMix; practice.muted = ["bass"]; writeSwitches();');
        assert.deepEqual(plain(none.posted), []);
    });

    it('Save writes the listener\'s lines turned on or off with the faders', () => {
        const { run } = mixer(null, null);
        run('rawMix = tempMix; tempMix.parts = { bass: { gain: 0.5 } }; practice.muted = ["bass"]; practice.extraOn = ["extra"]; practice.voicesOff = ["melody"];');
        assert.deepEqual(run('tempStrips()'), [
            { kind: 'part', track: 'bass', volume: -6, pan: null, on: false },
            { kind: 'part', track: 'extra', volume: null, pan: null, on: true },
            { kind: 'voice', track: 'melody', volume: null, pan: null, on: false }]);
        // A part's singer lines share its row ("voice melody"): one line of the mix, the first's word.
        run('lastPartsMessage.voices = ["melody", "melody#2", "alto"]; menuVoicesInScore.add("melody#2");');
        assert.deepEqual(run('switchLines().filter(l => l.kind === "voice").map(l => l.track)'), ['melody', 'alto']);
    });

    // Owner's request 2026-12-01: Save from (Default) writes only what differs from the score as
    // written — no "volume 0dB", no "pan C", no switch the score has already.
    it('Save from (Default) writes only what differs: a strip moved back to 0dB and C writes no row', () => {
        const { run } = mixer(null, null);
        run('rawMix = tempMix; tempMix.parts = { bass: { gain: 1, pan: 0 }, drums: { gain: 0.5, pan: 0.003 }, extra: { gain: 1.001, pan: -0.3 } };'
            + ' tempMix.voices = { melody: { gain: 1 } }; tempMix.score = { pan: 0 }; tempMix.recording = { gain: 1, pan: 0 };');
        // bass and melody back where they were, the score in the middle: nothing; drums' place rounds
        // to C (as a row spells it); extra's level to 0dB — its place is kept.
        assert.deepEqual(run('tempStrips()'), [
            { kind: 'part', track: 'drums', volume: -6, pan: null },
            { kind: 'part', track: 'extra', volume: null, pan: -0.3 }]);
        // A line back at 0dB but turned off writes its switch alone; a switch as the score has it writes nothing.
        run('practice.muted = ["bass"]; practice.extraOn = []; practice.voicesOff = [];');
        assert.deepEqual(run('tempStrips()').find((s: { track: string }) => s.track === 'bass'), { kind: 'part', track: 'bass', volume: null, pan: null, on: false });
        // Nothing moved for good and nothing switched: nothing at all.
        run('practice.muted = []; tempMix.parts = { bass: { gain: 1 } }; delete tempMix.voices;');
        assert.deepEqual(run('tempStrips()'), []);
    });

    it('is wired: the buttons, As scored and Reset Listening, the exports\' word, the extension\'s switch', () => {
        assert.match(extension, /flip\(\); writeSwitches\(\); paint\(\); showPractice\(\); practiceChanged\(practice\.speed\);/);
        assert.match(extension, /practice\.instrumentsOn = \[\];\s*writeSwitches\(\);/);
        // (Reset Listening: the lines as scored only with no mix heard after it — a named mix's are its own, settled)
        assert.match(extension, /mixChoice = null;\s*if \(mixless\(\)\) \{ practice\.muted = \[\]; practice\.extraOn = \[\]; practice\.voicesOff = \[\]; practice\.voicesOn = \[\]; practice\.instrumentsOn = \[\]; \}\s*if \(tried\) mixChosen\(\); else \{ settleMix\(\); showMix\(\); \}/);
        assert.match(extension, /mixSwitched: !mixless\(\),/);
        assert.match(extension, /if \(audioCtx \|\| midiPlaying\) applyLevels\(\);\s*settleMixSwitches\(\);/);
        assert.match(extension, /if \(!mixless\(\) && mixSaysSwitch\(rawMix\) && partsKey !== lastScoreKey && lastScoreKey !== null\) requestParts\(\);\s*if \(settleSwitches\(\)\) \{/);
        assert.match(extension, /menuVoicesInScore = inScore;/);
        assert.match(extension, /message\.action === 'use' \|\| message\.action === 'save' \|\| message\.action === 'switch' \? message\.action : 'set'/);
    });
});
