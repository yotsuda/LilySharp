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
import * as vm from 'node:vm';
import { extensionSource } from './extensionSource';

// The manifest's side of `lilysharp.playback.MIDIOutput` (docs/playback-design.md §6, MIDI out):
// the setting, the command that lists the machine's ports for it, and the link from the one
// to the other — a port's name is not something to type.
describe('the MIDI output setting', () => {
    const manifest = JSON.parse(fs.readFileSync(path.join(__dirname, '..', '..', 'package.json'), 'utf8'));
    // The settings come in groups (an array of configuration blocks, 2026-10-25).
    const setting = Object.assign({}, ...manifest.contributes.configuration.map((c: { properties: object }) => c.properties))['lilysharp.playback.MIDIOutput'];
    const commands = manifest.contributes.commands as { command: string; title: string }[];
    const palette = manifest.contributes.menus.commandPalette as { command: string; when?: string }[];

    it('is a machine-overridable string, empty by default (the preview\'s own synth)', () => {
        assert.equal(setting.type, 'string');
        assert.equal(setting.default, '');
        assert.equal(setting.scope, 'machine-overridable');
    });

    it('links to the picker command, which is in the palette without a language condition', () => {
        assert.match(setting.markdownDescription, /\(command:lilysharp\.chooseMidiOutput\)/);
        const command = commands.find(c => c.command === 'lilysharp.chooseMidiOutput');
        assert.ok(command, 'the command is contributed');
        assert.match(command!.title, /MIDI Output/);
        const entry = palette.find(p => p.command === 'lilysharp.chooseMidiOutput');
        assert.ok(entry, 'the command is in the palette');
        assert.equal(entry!.when, undefined);
    });
});

// The page script's side: a Play with a port named goes to the host (midiPlay) instead of
// the synth, the host's answer starts the highlight from the wall clock or, refused, plays
// the same list here; a strike goes to the host too and its release names the channel.
// The functions are lifted out of the page script as webviewScript.test.ts lifts others.
describe('the preview routes its sounds to the MIDI output', () => {
    const source = extensionSource();
    const start = source.indexOf('return `<!DOCTYPE html>') + 'return '.length;
    const end = source.indexOf('</html>`;', start) + '</html>`'.length;
    const html = new vm.Script(source.slice(start, end).replace(/\$\{[^}]*\}/g, 'X')).runInNewContext({}) as string;

    it('sends a Play to the host when a port is named, and the strike and its release too', () => {
        const play = html.indexOf('function startPlayback(');
        const playBody = html.slice(play, html.indexOf('function midiStarted(', play));
        // …when there is anything for the port: the voices alone play here (session 1164).
        assert.match(playBody, /if \(midiOutput && !here && played\.length > 0\)/);
        // The port plays the instruments' list: a part sung by its voice here leaves it
        // (docs/singing-design.md §5); the highlight keeps the whole list.
        assert.match(playBody, /midiPlayPending = \{ gen, notes, offset, goesOn \};/);
        assert.match(playBody, /type: 'midiPlay', port: midiOutput, notes: played, offset/);
        const hold = html.indexOf('function holdNotes(');
        const holdBody = html.slice(hold, html.indexOf('function auditionNote(', hold));
        assert.match(holdBody, /type: 'midiStrike', port: midiOutput/);
        assert.match(holdBody, /heldChannel = timbre === 9 \? 9 : 15/);
        const release = html.indexOf('function stopHeldNote(');
        assert.match(html.slice(release, hold), /type: 'midiRelease', channel: heldChannel, pitches: heldPitches/);
    });

    // What sounds is what is on, each on its own (session 1165): lifted out of the page script.
    it('sounds a sung-only part\'s instrument when turned on or standing in, and not when both are off', () => {
        const at = html.indexOf('function instrumentSounds(');
        let depth = 0, close = -1;
        for (let i = html.indexOf('{', at); i < html.length; i++) {
            if (html[i] === '{') depth++;
            else if (html[i] === '}' && --depth === 0) { close = i + 1; break; }
        }
        const practice = { instrumentsOn: [] as string[], voicesOff: [] as string[] };
        let listed: string[] = ['melody'];
        const levels: Record<string, number> = {};
        const sounds = new vm.Script('(' + html.slice(at, close) + ')').runInNewContext({
            rawParts: ['Tempo', 'melody', 'm2'], rawSung: ['melody'], rawPlayed: ['m2'], practice, eff: () => practice,
            menuVoicesOf: () => listed,
            voiceSilenced: (e: typeof practice, key: string) => e.voicesOff.includes(key) || (levels[key] ?? 1) <= 0,
        }) as (i: number, sung: Set<number>) => boolean;
        assert.equal(sounds(2, new Set([1])), true, 'a played part sounds');
        assert.equal(sounds(1, new Set([1])), false, 'the voice sings: its instrument is off');
        assert.equal(sounds(1, new Set()), true, 'no voice yet: the instrument stands in');
        practice.instrumentsOn = ['melody'];
        assert.equal(sounds(1, new Set([1])), true, 'turned on: both sound');
        practice.instrumentsOn = [];
        practice.voicesOff = ['melody'];
        assert.equal(sounds(1, new Set()), false, 'both switched off: silence');
        listed = ['melody', 'melody#2'];
        assert.equal(sounds(1, new Set()), true, 'one of two voices switched off: the part is not silent');
        practice.voicesOff = ['melody', 'melody#2'];
        assert.equal(sounds(1, new Set()), false, 'all its voices switched off: silence');
        // A voice's fader at 0 is as switched off (owner's report 2026-12-01: the instrument came in).
        practice.voicesOff = [];
        listed = ['melody'];
        levels.melody = 0;
        assert.equal(sounds(1, new Set()), false, 'its voice at 0: silence, not the instrument');
        practice.instrumentsOn = ['melody'];
        assert.equal(sounds(1, new Set()), true, 'its voice at 0, its instrument turned on: the instrument');
    });

    it('follows the wall clock from the server\'s zero, and plays here when the server refused', () => {
        const at = html.indexOf('function midiStarted(');
        const body = html.slice(at, html.indexOf('function followAlong(', at));
        assert.match(body, /\(Date\.now\(\) - t0Ms\) \/ 1000/);
        assert.match(body, /startPlayback\(pending\.notes, pending\.offset, false, true\)/);
        const stop = html.indexOf('function stopPlayback(');
        assert.match(html.slice(stop, html.indexOf('function startPlayback(', stop)), /type: 'midiStop'/);
    });

    // Owner's request 2026-11-02: the server plays on a thread of its own, so a closed preview's
    // Play went on sounding. Its own only: another preview may have taken the output since.
    it('stops the output when the preview that started it closes, and only then', () => {
        assert.match(source, /if \(message\.type === 'midiPlay'\) \{\s*midiPlaybackPanel = panel;[\s\S]{0,400}?const r = await midiOutRequest/);
        assert.match(source, /panel\.onDidDispose\(\(\) => \{[^}]*\}[^}]*if \(midiPlaybackPanel === panel\) \{\s*midiPlaybackPanel = undefined;\s*void midiOutRequest\('lilysharp\/midiOut\/stop', \{\}\);/);
        assert.match(source, /if \(message\.type === 'midiStop'\) \{\s*if \(midiPlaybackPanel === panel\) \{ midiPlaybackPanel = undefined; \}/);
    });

    // Owner's request 2026-11-28: a DAW follows Lily#'s place and tempo — the beats on the list's
    // time go with a play where a clock can count them, unless the setting is off; a level or a
    // place moved while the port plays is relayed at once.
    it('hands the server the clock\'s beats and the lines\' levels', () => {
        assert.match(html, /vscode\.postMessage\(\{ type: 'midiPlay', port: midiOutput, notes: played, offset, clock: midiClockMap\(origin, span\) \}\);/);
        const at = html.indexOf('function midiClockMap(');
        const body = html.slice(at, html.indexOf('\n        }', at));
        assert.match(body, /if \(loopList \|\| span \|\| lastSpan !== undefined\) return null;/);
        assert.match(body, /T: b\.T \/ speed - \(origin \|\| 0\) \+ countInFix, Q: b\.Q/);
        assert.match(source, /const clock = midiClockSetting\(\) && Array\.isArray\(message\.clock\) && message\.clock\.length >= 2 \? message\.clock : null;/);
        assert.match(source, /'lilysharp\/midiOut\/play', \{ port: message\.port, notes: message\.notes, offset: message\.offset, clock \}/);
        assert.match(source, /if \(message\.type === 'midiLevels'\) \{\s*const r = await midiOutRequest<\{ Error\?: string \| null \}>\('lilysharp\/midiOut\/levels', \{ port: message\.port, lines: message\.lines \?\? \[\] \}\);/);
        // On a port the notes keep their velocity: the faders are the lines' (A, X), sent as CCs.
        assert.match(html, /const lines = !!midiOutput \|\| !!\(sfSynth && sfSynth\.ready\);/);
    });

    it('lets a strum still to come die with its preview', () => {
        assert.match(source, /panel\.onDidDispose\(\(\) => \{\s*for \(const t of midiStrumTimers\) \{ clearTimeout\(t\); \}\s*midiStrumTimers = \[\];/);
    });
});
